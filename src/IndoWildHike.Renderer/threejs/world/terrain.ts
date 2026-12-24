import * as THREE from 'three';
import { loadTextureArray } from '../core/assets';
import type { Quality } from '../core/quality';
import { after, CANOPY_SHADE, extend, HEIGHT_PARS } from '../core/shared';
import type { WorldData } from './worldData';

const CHUNKS = 16;
const LODS = [1, 2, 4, 8];
const LOD_DISTANCE = [150, 320, 640, Infinity];
const LAYERS = ['ground_forest', 'ground_grass', 'ground_rock', 'ground_trail', 'ground_river'];

const VERTEX = /* glsl */ `
attribute vec2 aChunk; varying vec3 vGround;
uniform sampler2D uGroundNormal;
${HEIGHT_PARS}`;

const FRAGMENT_PARS = /* glsl */ `
varying vec3 vGround;
uniform sampler2D uSplat; uniform sampler2D uGroundNormal;
uniform mediump sampler2DArray uAlbedo; uniform mediump sampler2DArray uSurface;
float layerWeight[5]; vec4 groundSurface; vec3 groundNormal;
`;

const ALBEDO = /* glsl */ `
{
  vec2 mapUv = vGround.xz / uWorldSize + .5;
  vec3 baked = texture2D(uGroundNormal, mapUv).xyz; groundNormal = normalize(vec3(baked.x * 2. - 1., baked.y, baked.z * 2. - 1.));
  vec4 splat = texture2D(uSplat, mapUv);
  float dist = distance(vGround, cameraPosition);
  float breakup = fbm2(vGround.xz * .11);
  layerWeight[1] = splat.r; layerWeight[2] = splat.g; layerWeight[3] = splat.b; layerWeight[4] = splat.a;
  layerWeight[0] = max(0., 1. - splat.r - splat.g - splat.b - splat.a);
  vec3 tri = pow(abs(groundNormal), vec3(5.)); tri /= tri.x + tri.y + tri.z;
  vec3 color = vec3(0.); vec4 surface = vec4(0.); float total = 0.;
  // Blend by height so pebbles poke through mud and leaves gather in cracks, rather than cross-fading.
  // Explicit gradients: inside a data-dependent loop the driver would otherwise drop to the top mip.
  vec3 gx = dFdx(vGround), gy = dFdy(vGround); bool steep = tri.y < .8;
  for (int i = 0; i < 5; i++) {
    float w = layerWeight[i];
    if (w < .07) continue;
    float layer = float(i), size = i == 2 ? .14 : i == 4 ? .24 : .30; vec2 uv = vGround.xz * size;
    vec3 a; vec4 s = vec4(.5, .5, .9, .55);
    if (i == 2 && steep) {
      vec3 p = vGround * size, px = gx * size, py = gy * size;
      a = textureGrad(uAlbedo, vec3(p.zy, layer), px.zy, py.zy).rgb * tri.x + textureGrad(uAlbedo, vec3(p.xz, layer), px.xz, py.xz).rgb * tri.y + textureGrad(uAlbedo, vec3(p.xy, layer), px.xy, py.xy).rgb * tri.z;
      if (dist < 110.) s = textureGrad(uSurface, vec3(tri.x > tri.z ? p.zy : p.xy, layer), tri.x > tri.z ? px.zy : px.xy, tri.x > tri.z ? py.zy : py.xy);
    } else {
      a = textureGrad(uAlbedo, vec3(uv, layer), gx.xz * size, gy.xz * size).rgb;
      if (dist < 110.) s = textureGrad(uSurface, vec3(uv, layer), gx.xz * size, gy.xz * size);
      // A second, rotated and larger copy hides tiling at distance.
      if (dist > 8.) { mat2 turn = mat2(.31, .19, -.19, .31) * .6 * size; a = mix(a, textureGrad(uAlbedo, vec3(turn * vGround.xz, layer), turn * gx.xz, turn * gy.xz).rgb, smoothstep(8., 45., dist) * .65); }
    }
    float h = w * (.35 + s.a) ; h = h * h * h;
    color += a * h; surface += s * h; total += h;
  }
  color /= total; surface /= total;
  color *= mix(.78, 1.16, breakup);
  float mossy = smoothstep(.45, .8, fbm2(vGround.xz * .045 + 9.)) * layerWeight[2] * smoothstep(.55, .85, groundNormal.y);
  color = mix(color, color * vec3(.55, .82, .35), mossy * .7);
  float puddle = smoothstep(.62, .75, fbm2(vGround.xz * .5)) * smoothstep(.93, .99, groundNormal.y) * (layerWeight[3] + .3 * layerWeight[0]) * uWet;
  color *= mix(1., .58, uWet * (1. - .4 * layerWeight[1])) * mix(1., .7, puddle);
  groundSurface = vec4(surface.xy * 2. - 1., mix(surface.z, .32, uWet * .6), surface.a);
  groundSurface.xy *= 1. - puddle; groundSurface.z = mix(groundSurface.z, .05, puddle);
  diffuseColor.rgb = color;
}
`;

const NORMAL = /* glsl */ `
{
  float fade = 1. - smoothstep(25., 110., distance(vGround, cameraPosition));
  vec3 world = normalize(groundNormal + vec3(groundSurface.x, 0., -groundSurface.y) * fade * .9);
  normal = normalize((viewMatrix * vec4(world, 0.)).xyz);
}
`;

/** Chunked heightmap terrain: geometry is a shared flat grid per LOD, displaced on the GPU. */
export class Terrain {
  readonly group = new THREE.Group();
  private readonly meshes: THREE.Mesh<THREE.InstancedBufferGeometry>[] = [];
  private readonly boxes: THREE.Box3[] = [];
  private readonly chunkSize: number;
  private readonly frustum = new THREE.Frustum();
  private readonly matrix = new THREE.Matrix4();

  private constructor(private readonly world: WorldData, albedo: THREE.DataArrayTexture, surface: THREE.DataArrayTexture) {
    this.chunkSize = world.size / CHUNKS;
    const material = extend(new THREE.MeshStandardMaterial({ roughness: 1 }), 'terrain', (shader) => {
      shader.vertexShader = shader.vertexShader.replace('#include <common>', `#include <common>\n${VERTEX}`)
        .replace('#include <beginnormal_vertex>', `vec2 groundXz = position.xz * ${this.chunkSize.toFixed(4)} + aChunk;
          vec3 bakedNormal = texture2D(uGroundNormal, groundXz / uWorldSize + .5).xyz;
          vec3 objectNormal = normalize(vec3(bakedNormal.x * 2. - 1., bakedNormal.y, bakedNormal.z * 2. - 1.));`)
        .replace('#include <begin_vertex>', `vec3 transformed = vec3(groundXz.x, heightAt(groundXz) - position.y, groundXz.y); vGround = transformed;`);
      shader.fragmentShader = shader.fragmentShader.replace('#include <common>', `#include <common>\n${FRAGMENT_PARS}`);
      shader.fragmentShader = after(shader.fragmentShader, 'map_fragment', ALBEDO);
      shader.fragmentShader = after(shader.fragmentShader, 'roughnessmap_fragment', 'roughnessFactor = groundSurface.z;');
      shader.fragmentShader = after(shader.fragmentShader, 'normal_fragment_maps', NORMAL);
      shader.fragmentShader = after(shader.fragmentShader, 'lights_fragment_end', `${CANOPY_SHADE}\nreflectedLight.indirectDiffuse *= mix(.55, 1.1, groundSurface.a);`);
    }, { uAlbedo: { value: albedo }, uSurface: { value: surface } });

    for (const step of LODS) {
      const mesh = new THREE.Mesh(gridGeometry(64 / step), material);
      mesh.geometry.setAttribute('aChunk', new THREE.InstancedBufferAttribute(new Float32Array(CHUNKS * CHUNKS * 2), 2).setUsage(THREE.DynamicDrawUsage));
      mesh.frustumCulled = false;
      mesh.receiveShadow = true;
      mesh.renderOrder = 5; // after everything that can hide it: this is the most expensive pixel shader
      this.meshes.push(mesh as THREE.Mesh<THREE.InstancedBufferGeometry>);
      this.group.add(mesh);
    }
    this.measureChunks();
    this.group.add(this.backdrop());
  }

  static async create(world: WorldData, quality: Quality): Promise<Terrain> {
    const [albedo, surface] = await Promise.all([
      loadTextureArray(LAYERS.map((l) => `${l}.webp`), quality.textureSize, true, quality.anisotropy),
      loadTextureArray(LAYERS.map((l) => `${l}_s.png`), 512, false, quality.anisotropy),
    ]);
    return new Terrain(world, albedo, surface);
  }

  update(camera: THREE.Camera): void {
    this.frustum.setFromProjectionMatrix(this.matrix.multiplyMatrices(camera.projectionMatrix, camera.matrixWorldInverse));
    const counts = LODS.map(() => 0);
    for (let i = 0; i < this.boxes.length; i++) {
      const box = this.boxes[i];
      if (!this.frustum.intersectsBox(box)) continue;
      const distance = box.distanceToPoint(camera.position);
      const lod = LOD_DISTANCE.findIndex((limit) => distance < limit);
      const attribute = this.meshes[lod].geometry.getAttribute('aChunk') as THREE.InstancedBufferAttribute;
      attribute.setXY(counts[lod]++, box.min.x, box.min.z);
    }
    this.meshes.forEach((mesh, lod) => {
      mesh.geometry.instanceCount = counts[lod];
      mesh.visible = counts[lod] > 0;
      (mesh.geometry.getAttribute('aChunk') as THREE.InstancedBufferAttribute).needsUpdate = true;
    });
  }

  private measureChunks(): void {
    const { resolution, heights, size } = this.world;
    const cells = (resolution - 1) / CHUNKS;
    for (let cz = 0; cz < CHUNKS; cz++) {
      for (let cx = 0; cx < CHUNKS; cx++) {
        let low = Infinity, high = -Infinity;
        for (let z = cz * cells; z <= (cz + 1) * cells; z += 2) {
          for (let x = cx * cells; x <= (cx + 1) * cells; x += 2) {
            const h = heights[z * resolution + x];
            low = Math.min(low, h);
            high = Math.max(high, h);
          }
        }
        const x = cx * this.chunkSize - size / 2, z = cz * this.chunkSize - size / 2;
        this.boxes.push(new THREE.Box3(new THREE.Vector3(x, low - 2, z), new THREE.Vector3(x + this.chunkSize, high + 2, z + this.chunkSize)));
      }
    }
  }

  /** Low-detail mountains beyond the playable square, so summits look out over ranges and not an edge. */
  private backdrop(): THREE.Mesh {
    const segments = 96, rings = 14, half = this.world.size / 2;
    const positions: number[] = [], colors: number[] = [], index: number[] = [];
    const wave = (a: number, r: number) => Math.sin(a * 5 + r * 3) * 0.5 + Math.sin(a * 11 - r * 7) * 0.3 + Math.sin(a * 23 + r * 13) * 0.2;
    for (let r = 0; r <= rings; r++) {
      for (let s = 0; s <= segments; s++) {
        const a = (s / segments) * Math.PI * 2, c = Math.cos(a), z = Math.sin(a);
        const square = half / Math.max(Math.abs(c), Math.abs(z)), t = r / rings;
        const radius = square * (1 - t) + t * 6500 + (r ? 60 * r : -6);
        const x = c * radius, zz = z * radius;
        const edge = this.world.height(c * square * 0.995, z * square * 0.995);
        const y = r === 0 ? edge - 1 : edge * (1 - t) + 220 * t + wave(a, t * 4) * 260 * Math.sin(Math.min(1, t * 1.6) * Math.PI * 0.6) - 60 * t;
        positions.push(x, Math.max(-40, y), zz);
        colors.push(0.045 + 0.02 * wave(a * 3, t), 0.075 + 0.02 * wave(a * 2, t), 0.04);
        if (r < rings && s < segments) {
          const i = r * (segments + 1) + s;
          index.push(i, i + 1, i + segments + 1, i + 1, i + segments + 2, i + segments + 1);
        }
      }
    }
    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
    geometry.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
    geometry.setIndex(index);
    geometry.computeVertexNormals();
    const mesh = new THREE.Mesh(geometry, extend(new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 1, side: THREE.DoubleSide }), 'backdrop'));
    mesh.frustumCulled = false;
    return mesh;
  }
}

/** Unit grid with a skirt; position.y holds how far a vertex drops, hiding cracks between LODs. */
function gridGeometry(cells: number): THREE.InstancedBufferGeometry {
  const row = cells + 3, positions = new Float32Array(row * row * 3), index: number[] = [];
  for (let z = 0; z < row; z++) {
    for (let x = 0; x < row; x++) {
      const skirt = x === 0 || z === 0 || x === row - 1 || z === row - 1;
      const i = (z * row + x) * 3;
      positions[i] = Math.min(Math.max(x - 1, 0), cells) / cells;
      positions[i + 1] = skirt ? 14 : 0;
      positions[i + 2] = Math.min(Math.max(z - 1, 0), cells) / cells;
      if (x < row - 1 && z < row - 1) {
        const a = z * row + x;
        index.push(a, a + row, a + 1, a + 1, a + row, a + row + 1);
      }
    }
  }
  const geometry = new THREE.InstancedBufferGeometry();
  geometry.setAttribute('position', new THREE.BufferAttribute(positions, 3));
  geometry.setIndex(index);
  return geometry;
}
