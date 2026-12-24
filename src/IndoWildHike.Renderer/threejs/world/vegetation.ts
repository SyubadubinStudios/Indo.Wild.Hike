import * as THREE from 'three';
import { loadModel, loadTexture } from '../core/assets';
import type { Quality } from '../core/quality';
import { after, CANOPY_SHADE, extend, WIND } from '../core/shared';
import { PLANT, type WorldData } from './worldData';

const CELL = 50;
const TREES = ['rasamala', 'puspa', 'bamboo', 'treefern', 'banana', 'deadtree'] as const;

const PLANT_PARS = /* glsl */ `
attribute vec4 iA; attribute vec2 iB; attribute vec4 color; varying vec3 vPlant; varying float vTint;
${WIND}
vec3 yawed(vec3 v){ float c = cos(iB.x), s = sin(iB.x); return vec3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z); }
`;
const PLANT_BEGIN = /* glsl */ `
vec3 transformed = yawed(position) * iA.w + iA.xyz;
transformed += windOffset(transformed, color.r * iA.w, color.g + iB.y);
vPlant = color.rgb; vTint = iB.y;
`;

/** Give a material the packed-instance vertex path used by every plant and rock. */
function plantMaterial<T extends THREE.Material>(material: T, key: string, fragment?: (source: string) => string): T {
  return extend(material, `plant-${key}`, (shader) => {
    shader.vertexShader = shader.vertexShader.replace('#include <common>', `#include <common>\n${PLANT_PARS}`)
      .replace('#include <beginnormal_vertex>', 'vec3 objectNormal = yawed(normal);')
      .replace('#include <begin_vertex>', PLANT_BEGIN);
    shader.fragmentShader = shader.fragmentShader.replace('#include <common>', '#include <common>\nvarying vec3 vPlant; varying float vTint;');
    if (fragment) shader.fragmentShader = fragment(shader.fragmentShader);
  });
}

const SHADED = (extra = '') => (source: string) => after(source, 'lights_fragment_end', `${CANOPY_SHADE}\nreflectedLight.indirectDiffuse *= vPlant.b; reflectedLight.directDiffuse *= .45 + .55 * vPlant.b;\n${extra}`);

const TRANSLUCENT = /* glsl */ `
{ vec3 view = normalize(vFogWorld - cameraPosition);
  float through = pow(max(dot(view, uSunDir), 0.), 3.) * (1. - .75 * canopyAt(vFogWorld.xz)) * vPlant.b;
  reflectedLight.directDiffuse += diffuseColor.rgb * vec3(1.15, 1.25, .55) * uSunColor * through * 1.6; }
`;

interface Batch { mesh: THREE.Mesh; a: THREE.InstancedBufferAttribute; b: THREE.InstancedBufferAttribute }
interface Species { batches: [Batch[], Batch[]]; capacity: [number, number]; count: [number, number]; range: number; near: number; a: [Float32Array, Float32Array]; b: [Float32Array, Float32Array] }

export class Vegetation {
  readonly group = new THREE.Group();
  private readonly species = new Map<number, Species>();
  private readonly cells: number[][];
  private readonly cellsPerSide: number;
  private readonly x: Float32Array;
  private readonly y: Float32Array;
  private readonly z: Float32Array;
  private readonly yaw: Float32Array;
  private readonly scale: Float32Array;
  private readonly kind: Uint8Array;
  private readonly variant: Float32Array;
  private readonly lastPosition = new THREE.Vector3(1e9, 0, 0);
  private readonly lastDirection = new THREE.Vector3();
  private readonly direction = new THREE.Vector3();

  private constructor(private readonly world: WorldData, private readonly quality: Quality) {
    const n = world.plantCount;
    this.x = new Float32Array(n);
    this.y = new Float32Array(n);
    this.z = new Float32Array(n);
    this.yaw = new Float32Array(n);
    this.scale = new Float32Array(n);
    this.kind = new Uint8Array(n);
    this.variant = new Float32Array(n);
    this.cellsPerSide = Math.ceil(world.size / CELL);
    this.cells = Array.from({ length: this.cellsPerSide ** 2 }, () => []);
    for (let i = 0; i < n; i++) {
      const o = i * 8;
      this.x[i] = world.plants.getInt16(o, true) / 32;
      this.z[i] = world.plants.getInt16(o + 2, true) / 32;
      this.kind[i] = world.plants.getUint8(o + 4);
      this.yaw[i] = (world.plants.getUint8(o + 5) / 256) * Math.PI * 2;
      this.scale[i] = 0.5 + world.plants.getUint8(o + 6) / 128;
      this.variant[i] = world.plants.getUint8(o + 7) / 255;
      this.y[i] = world.height(this.x[i], this.z[i]);
      this.cells[this.cellIndex(this.x[i], this.z[i])].push(i);
    }
  }

  static async create(world: WorldData, quality: Quality, renderer: THREE.WebGLRenderer): Promise<Vegetation> {
    const vegetation = new Vegetation(world, quality);
    const [model, leaves, bark, rock] = await Promise.all([
      loadModel('plants'), loadTexture('leaves.png', true, quality.anisotropy), loadTexture('bark.webp', true, quality.anisotropy), loadTexture('ground_rock.webp', true, quality.anisotropy),
    ]);
    const materials = vegetation.materials(leaves, bark, rock);
    for (const [name, kind] of Object.entries(PLANT)) {
      const tree = kind < 16;
      const near = tree ? quality.treeNear : quality.undergrowth * 0.4;
      const range = tree ? quality.treeMid : quality.undergrowth * (kind === PLANT.boulder ? 2.2 : 1);
      const capacity: [number, number] = [tree ? 700 : 1100, tree ? 2600 : 2600];
      const lods = [name, `${name}_lod1`].map((node, lod) => vegetation.batches(model.scene.getObjectByName(node)!, materials, capacity[lod], lod === 0 || tree));
      vegetation.species.set(kind, {
        batches: lods as [Batch[], Batch[]], capacity, count: [0, 0], range, near,
        a: [lods[0][0].a.array as Float32Array, lods[1][0].a.array as Float32Array], b: [lods[0][0].b.array as Float32Array, lods[1][0].b.array as Float32Array],
      });
    }
    vegetation.group.add(vegetation.impostors(model.scene, materials, renderer));
    return vegetation;
  }

  /** Trunks near a point, for physics. */
  forEachTrunk(x: number, z: number, radius: number, visit: (index: number, x: number, y: number, z: number, trunk: number) => void): void {
    const trunk = [0.62, 0.32, 0.34, 0.18, 0.3, 0.36];
    this.forEachCell(x, z, radius, (cell) => {
      for (const i of cell) {
        if (Math.hypot(this.x[i] - x, this.z[i] - z) > radius) continue;
        const kind = this.kind[i];
        if (kind < 16) visit(i, this.x[i], this.y[i], this.z[i], trunk[kind] * this.scale[i]);
        else if (kind === PLANT.boulder) visit(i, this.x[i], this.y[i], this.z[i], 0.95 * this.scale[i]);
      }
    });
  }

  update(camera: THREE.PerspectiveCamera): void {
    camera.getWorldDirection(this.direction);
    if (this.lastPosition.distanceToSquared(camera.position) < 1 && this.lastDirection.dot(this.direction) > 0.9985) return;
    this.lastPosition.copy(camera.position);
    this.lastDirection.copy(this.direction);
    for (const s of this.species.values()) s.count = [0, 0];

    const { x: cx, z: cz } = camera.position, dx = this.direction.x, dz = this.direction.z, flat = Math.hypot(dx, dz) || 1;
    const halfAngle = Math.atan(Math.tan((camera.fov * Math.PI) / 360) * camera.aspect) + 0.12;
    const steep = Math.abs(this.direction.y) > 0.8;
    const sin = Math.sin(halfAngle), cos = Math.cos(halfAngle);
    const reach = Math.max(this.quality.treeMid, this.quality.undergrowth * 2.2);
    this.forEachCell(cx, cz, reach, (cell) => {
      for (const i of cell) {
        const px = this.x[i] - cx, pz = this.z[i] - cz, d2 = px * px + pz * pz;
        const s = this.species.get(this.kind[i])!;
        if (d2 > s.range * s.range) continue;
        if (!steep && d2 > this.quality.shadowRange ** 2 * 0.5) {
          // Signed distance to the two side planes of the view wedge, with slack for crown width.
          const along = (px * dx + pz * dz) / flat, across = Math.abs(px * dz - pz * dx) / flat;
          if (across * cos - along * sin > 9) continue;
        }
        const lod = d2 < s.near * s.near ? 0 : 1, k = s.count[lod];
        if (k >= s.capacity[lod]) continue;
        const a = s.a[lod], b = s.b[lod];
        a[k * 4] = this.x[i];
        a[k * 4 + 1] = this.y[i];
        a[k * 4 + 2] = this.z[i];
        a[k * 4 + 3] = this.scale[i];
        b[k * 2] = this.yaw[i];
        b[k * 2 + 1] = this.variant[i];
        s.count[lod] = k + 1;
      }
    });

    for (const s of this.species.values()) {
      for (const lod of [0, 1] as const) {
        const count = s.count[lod];
        s.batches[lod].forEach((batch, part) => {
          (batch.mesh.geometry as THREE.InstancedBufferGeometry).instanceCount = count;
          batch.mesh.visible = count > 0;
          if (part > 0 || count === 0) return;
          batch.a.clearUpdateRanges();
          batch.a.addUpdateRange(0, count * 4);
          batch.a.needsUpdate = true;
          batch.b.clearUpdateRanges();
          batch.b.addUpdateRange(0, count * 2);
          batch.b.needsUpdate = true;
        });
      }
    }
  }

  private cellIndex(x: number, z: number): number {
    const n = this.cellsPerSide, clamp = (v: number) => Math.min(n - 1, Math.max(0, Math.floor((v + this.world.size / 2) / CELL)));
    return clamp(z) * n + clamp(x);
  }

  private forEachCell(x: number, z: number, radius: number, visit: (cell: number[]) => void): void {
    const n = this.cellsPerSide, at = (v: number) => Math.floor((v + this.world.size / 2) / CELL);
    for (let cz = Math.max(0, at(z - radius)); cz <= Math.min(n - 1, at(z + radius)); cz++) {
      for (let cx = Math.max(0, at(x - radius)); cx <= Math.min(n - 1, at(x + radius)); cx++) visit(this.cells[cz * n + cx]);
    }
  }

  private materials(leaves: THREE.Texture, bark: THREE.Texture, rock: THREE.Texture): Map<string, THREE.Material[]> {
    const standard = (options: THREE.MeshStandardMaterialParameters) => new THREE.MeshStandardMaterial({ roughness: 0.9, ...options });
    // Leaf cards carry crown-shaped normals; undo three's back-face flip so both sides shade the same.
    const leafy = (tint: string) => (source: string) => SHADED(TRANSLUCENT)(after(after(source, 'normal_fragment_begin', 'normal = normalize(vNormal);'), 'map_fragment', tint));
    const pair = (surface: THREE.Material, key: string, map?: THREE.Texture) => [
      surface, plantMaterial(new THREE.MeshDepthMaterial({ depthPacking: THREE.RGBADepthPacking, map: map ?? null, alphaTest: map ? 0.4 : 0, side: map ? THREE.DoubleSide : THREE.FrontSide }), `depth-${key}`),
    ];
    return new Map([
      ['leaves', pair(plantMaterial(standard({ map: leaves, alphaTest: 0.42, side: THREE.DoubleSide, roughness: 0.62 }), 'leaves', leafy('diffuseColor.rgb *= mix(vec3(.62,.78,.55), vec3(1.05,.98,.7), vTint);')), 'leaves', leaves)],
      ['bark', pair(plantMaterial(standard({ map: bark }), 'bark', (s) => SHADED()(after(s, 'map_fragment', 'diffuseColor.rgb *= mix(.7, 1.05, vTint);'))), 'bark')],
      ['rock', pair(plantMaterial(standard({ map: null }), 'rock', (s) => SHADED()(s)), 'rock')],
      ['bamboo', pair(plantMaterial(standard({ color: 0x6d7f33, roughness: 0.45 }), 'bamboo', (s) => SHADED()(after(s, 'map_fragment', 'diffuseColor.rgb = mix(diffuseColor.rgb, vec3(.30,.24,.07), smoothstep(.55,1.,vTint)) * (.75 + .25 * smoothstep(.0,.08,abs(fract(vFogWorld.y * 2.6) - .5)));'))), 'bamboo')],
      ['bananastem', pair(plantMaterial(standard({ color: 0x6f7a3a, roughness: 0.6 }), 'bananastem', SHADED()), 'bananastem')],
      ['bananaleaf', pair(plantMaterial(standard({ color: 0x4f8a2c, roughness: 0.38, side: THREE.DoubleSide }), 'bananaleaf', (s) => SHADED(TRANSLUCENT)(after(s, 'map_fragment', 'diffuseColor.rgb *= mix(.7, 1.1, vTint);'))), 'bananaleaf')],
    ].map(([name, value]) => {
      if (name === 'rock') this.triplanar((value as THREE.Material[])[0] as THREE.MeshStandardMaterial, rock);
      return [name, value] as [string, THREE.Material[]];
    }));
  }

  /** Rocks have no UVs: project the cliff texture from world space. */
  private triplanar(material: THREE.MeshStandardMaterial, texture: THREE.Texture): void {
    const previous = material.onBeforeCompile;
    material.onBeforeCompile = (shader, renderer) => {
      previous.call(material, shader, renderer);
      shader.uniforms.uRock = { value: texture };
      shader.fragmentShader = shader.fragmentShader.replace('#include <common>', '#include <common>\nuniform sampler2D uRock;');
      shader.fragmentShader = after(shader.fragmentShader, 'normal_fragment_maps', /* glsl */ `
        { vec3 wn = abs(inverseTransformDirection(normal, viewMatrix)); wn = pow(wn, vec3(4.)); wn /= wn.x + wn.y + wn.z; vec3 p = vFogWorld * .42;
          diffuseColor.rgb = (texture2D(uRock, p.zy) * wn.x + texture2D(uRock, p.xz) * wn.y + texture2D(uRock, p.xy) * wn.z).rgb * mix(.75, 1.1, vTint);
          float moss = smoothstep(.55, .95, inverseTransformDirection(normal, viewMatrix).y) * smoothstep(.35, .7, vnoise(vFogWorld.xz * 1.7));
          diffuseColor.rgb = mix(diffuseColor.rgb, vec3(.055, .085, .022), moss * .75) * mix(1., .6, uWet); roughnessFactor = mix(roughnessFactor, .35, uWet * .7); }`);
    };
  }

  private batches(node: THREE.Object3D, materials: Map<string, THREE.Material[]>, capacity: number, shadow: boolean): Batch[] {
    const a = new THREE.InstancedBufferAttribute(new Float32Array(capacity * 4), 4).setUsage(THREE.DynamicDrawUsage);
    const b = new THREE.InstancedBufferAttribute(new Float32Array(capacity * 2), 2).setUsage(THREE.DynamicDrawUsage);
    const batches: Batch[] = [];
    node.traverse((child) => {
      if (!(child instanceof THREE.Mesh)) return;
      const geometry = new THREE.InstancedBufferGeometry();
      geometry.index = child.geometry.index;
      for (const name of ['position', 'normal', 'uv', 'color']) {
        if (child.geometry.attributes[name]) geometry.setAttribute(name, child.geometry.attributes[name]);
      }
      geometry.setAttribute('iA', a);
      geometry.setAttribute('iB', b);
      const [surface, depth] = materials.get((child.material as THREE.Material).name) ?? materials.get('bark')!;
      const mesh = new THREE.Mesh(geometry, surface);
      mesh.customDepthMaterial = depth;
      mesh.frustumCulled = false;
      mesh.castShadow = shadow;
      mesh.receiveShadow = true;
      mesh.visible = false;
      this.group.add(mesh);
      batches.push({ mesh, a, b });
    });
    return batches;
  }

  /** Photograph each tree into an atlas at load, then draw every distant tree as one camera-facing quad. */
  private impostors(scene: THREE.Object3D, materials: Map<string, THREE.Material[]>, renderer: THREE.WebGLRenderer): THREE.Mesh {
    const cell = 256, columns = 4, rows = 2;
    const target = new THREE.WebGLRenderTarget(cell * columns, cell * rows, { generateMipmaps: true, minFilter: THREE.LinearMipmapLinearFilter, magFilter: THREE.LinearFilter });
    const stage = new THREE.Scene();
    const camera = new THREE.OrthographicCamera(-1, 1, 1, -1, -40, 40);
    const extents: THREE.Vector2[] = [];
    const previousColor = renderer.getClearColor(new THREE.Color()), previousAlpha = renderer.getClearAlpha(), previousTone = renderer.toneMapping, autoClear = renderer.autoClear;
    renderer.toneMapping = THREE.NoToneMapping;
    renderer.setClearColor(0x3a4a20, 0);
    renderer.autoClear = false;
    renderer.setRenderTarget(target);
    renderer.clear();
    TREES.forEach((name, i) => {
      const source = scene.getObjectByName(name)!, box = new THREE.Box3().setFromObject(source);
      const half = Math.max(Math.abs(box.min.x), box.max.x, Math.abs(box.min.z), box.max.z), top = box.max.y;
      extents.push(new THREE.Vector2(half, top));
      source.traverse((child) => {
        if (!(child instanceof THREE.Mesh)) return;
        const surface = materials.get((child.material as THREE.Material).name)![0] as THREE.MeshStandardMaterial;
        const flat = new THREE.ShaderMaterial({
          side: THREE.DoubleSide, uniforms: { map: { value: surface.map }, tint: { value: surface.color }, cut: { value: surface.alphaTest }, useMap: { value: surface.map ? 1 : 0 } },
          vertexShader: 'attribute vec4 color; varying vec2 vUv; varying float vAo; void main(){ vUv = uv; vAo = color.b; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.); }',
          fragmentShader: 'uniform sampler2D map; uniform vec3 tint; uniform float cut, useMap; varying vec2 vUv; varying float vAo; void main(){ vec4 t = mix(vec4(1.), texture2D(map, vUv), useMap); if (t.a < cut) discard; gl_FragColor = vec4(sqrt(t.rgb * tint * vAo), 1.); }',
        });
        stage.add(new THREE.Mesh(child.geometry, flat));
      });
      Object.assign(camera, { left: -half, right: half, bottom: 0, top });
      camera.updateProjectionMatrix();
      target.viewport.set((i % columns) * cell, Math.floor(i / columns) * cell, cell, cell);
      renderer.setRenderTarget(target);
      renderer.render(stage, camera);
      stage.children.slice().forEach((mesh) => { ((mesh as THREE.Mesh).material as THREE.Material).dispose(); stage.remove(mesh); });
    });
    renderer.setRenderTarget(null);
    renderer.setClearColor(previousColor, previousAlpha);
    renderer.toneMapping = previousTone;
    renderer.autoClear = autoClear;

    const trees = this.kind.reduce((sum, kind) => sum + (kind < 16 ? 1 : 0), 0);
    const a = new Float32Array(trees * 4), b = new Float32Array(trees * 4);
    for (let i = 0, k = 0; i < this.kind.length; i++) {
      const kind = this.kind[i];
      if (kind >= 16) continue;
      a.set([this.x[i], this.y[i], this.z[i], this.scale[i]], k * 4);
      b.set([extents[kind].x, extents[kind].y, kind, this.variant[i]], k * 4);
      k++;
    }
    const geometry = new THREE.InstancedBufferGeometry();
    geometry.setAttribute('position', new THREE.Float32BufferAttribute([-1, 0, 0, 1, 0, 0, 1, 1, 0, -1, 1, 0], 3));
    geometry.setAttribute('normal', new THREE.Float32BufferAttribute([0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0], 3));
    geometry.setIndex([0, 1, 2, 0, 2, 3]);
    geometry.setAttribute('iA', new THREE.InstancedBufferAttribute(a, 4));
    geometry.setAttribute('iB', new THREE.InstancedBufferAttribute(b, 4));
    geometry.instanceCount = trees;
    const material = extend(new THREE.MeshLambertMaterial({ side: THREE.DoubleSide }), 'impostor', (shader) => {
      shader.vertexShader = shader.vertexShader.replace('#include <common>', /* glsl */ `#include <common>
        attribute vec4 iA; attribute vec4 iB; uniform float uNear; varying vec2 vAtlas; varying float vFade; varying float vTint; varying float vUp;`)
        .replace('#include <beginnormal_vertex>', /* glsl */ `
          vec3 toCamera = cameraPosition - iA.xyz; float away = length(toCamera.xz); vec3 facing = vec3(toCamera.x, 0., toCamera.z) / max(away, .01); vec3 right = vec3(facing.z, 0., -facing.x);
          vec3 objectNormal = normalize(right * position.x * .8 + facing * .5 + vec3(0., .35 + position.y * .6, 0.));`)
        .replace('#include <begin_vertex>', /* glsl */ `
          vFade = smoothstep(uNear * .86, uNear, away); float shown = vFade > 0. ? iA.w : 0.;
          vec3 transformed = iA.xyz + right * position.x * iB.x * shown * (iB.w > .5 ? 1. : -1.) + vec3(0., position.y * iB.y * shown, 0.);
          float index = iB.z; vAtlas = (vec2(position.x * .49 + .5, position.y * .985 + .005) + vec2(mod(index, 4.), floor(index / 4.))) / vec2(4., 2.); vTint = iB.w; vUp = position.y;`);
      shader.fragmentShader = shader.fragmentShader.replace('#include <common>', '#include <common>\nuniform sampler2D uAtlas; varying vec2 vAtlas; varying float vFade; varying float vTint; varying float vUp;');
      shader.fragmentShader = after(shader.fragmentShader, 'map_fragment', /* glsl */ `
        vec4 photo = texture2D(uAtlas, vAtlas);
        if (photo.a < .38 || hash12(gl_FragCoord.xy) > vFade) discard;
        diffuseColor.rgb = photo.rgb * photo.rgb / max(photo.a * photo.a, .2) * mix(vec3(.62,.78,.55), vec3(1.05,.98,.7), vTint);`);
      shader.fragmentShader = after(shader.fragmentShader, 'normal_fragment_begin', 'normal = normalize(vNormal);');
      shader.fragmentShader = after(shader.fragmentShader, 'lights_fragment_end', 'reflectedLight.indirectDiffuse *= .5 + .5 * vUp; reflectedLight.directDiffuse *= .6;');
    }, { uAtlas: { value: target.texture }, uNear: { value: this.quality.treeMid } });
    const mesh = new THREE.Mesh(geometry, material);
    mesh.frustumCulled = false;
    return mesh;
  }
}
