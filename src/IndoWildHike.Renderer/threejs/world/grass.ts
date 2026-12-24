import * as THREE from 'three';
import type { Quality } from '../core/quality';
import { after, CANOPY_SHADE, extend, G, HEIGHT_PARS, WIND } from '../core/shared';

const BLADES = 5;

/**
 * Grass that costs no CPU: each clump has a fixed slot in a tile, and the vertex shader wraps that tile around the player,
 * then reads height and density from the baked maps.
 */
export function createGrass(quality: Quality): THREE.Mesh {
  const positions: number[] = [], sway: number[] = [], index: number[] = [];
  for (let b = 0; b < BLADES; b++) {
    const a = b * 2.399, r = 0.05 + 0.045 * b, lean = 0.18 + 0.07 * (b % 3), height = 0.42 + 0.13 * ((b * 7) % 4), w = 0.017;
    const c = Math.cos(a), s = Math.sin(a), base = positions.length / 3;
    for (const [t, width] of [[0, 1], [0.55, 0.8], [1, 0]] as const) {
      for (const side of width ? [-1, 1] : [0]) {
        positions.push(c * (r + lean * t * t) - s * side * w * width, height * t, s * (r + lean * t * t) + c * side * w * width);
        sway.push(t);
      }
    }
    index.push(base, base + 1, base + 2, base + 1, base + 3, base + 2, base + 2, base + 3, base + 4);
  }
  const slots = new Float32Array(quality.grassCount * 3);
  for (let i = 0; i < quality.grassCount; i++) {
    // R2 low-discrepancy sequence: even cover without visible rows.
    slots[i * 3] = (0.5 + i * 0.7548776662466927) % 1;
    slots[i * 3 + 1] = (0.5 + i * 0.5698402909980532) % 1;
    slots[i * 3 + 2] = (i * 0.6180339887498949) % 1;
  }
  const geometry = new THREE.InstancedBufferGeometry();
  geometry.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
  geometry.setAttribute('normal', new THREE.Float32BufferAttribute(new Float32Array(positions.length).fill(0).map((_, i) => (i % 3 === 1 ? 1 : 0)), 3));
  geometry.setAttribute('aSway', new THREE.Float32BufferAttribute(sway, 1));
  geometry.setAttribute('aSlot', new THREE.InstancedBufferAttribute(slots, 3));
  geometry.setIndex(index);
  geometry.instanceCount = quality.grassCount;

  const material = extend(new THREE.MeshLambertMaterial({ side: THREE.DoubleSide }), 'grass', (shader) => {
    shader.vertexShader = shader.vertexShader.replace('#include <common>', /* glsl */ `#include <common>
      attribute vec3 aSlot; attribute float aSway; uniform float uRange; uniform sampler2D uSplat; uniform sampler2D uGroundNormal; varying float vBlade; varying vec3 vHue;
      ${HEIGHT_PARS}${WIND}`)
      .replace('#include <beginnormal_vertex>', /* glsl */ `
        float tile = uRange * 2.; vec2 slot = aSlot.xy * tile; vec2 at = slot + floor((uPlayer.xz - slot) / tile + .5) * tile;
        vec2 mapUv = at / uWorldSize + .5; vec4 cover = textureLod(uSplat, mapUv, 0.); vec3 gn = textureLod(uGroundNormal, mapUv, 0.).xyz; gn = normalize(vec3(gn.x * 2. - 1., gn.y, gn.z * 2. - 1.));
        vec3 objectNormal = normalize(gn + vec3(0., .4, 0.));`)
      .replace('#include <begin_vertex>', /* glsl */ `
        float bare = max(max(cover.g, cover.b), cover.a); float patchy = vnoise(at * .35);
        float density = max(cover.r, (1. - bare) * .55 * smoothstep(.35, .7, patchy)) * (1. - smoothstep(.15, .45, bare));
        float size = step(aSlot.z, density * 1.15) * (.45 + .55 * patchy) * mix(.6, 1., cover.r) * (1. - smoothstep(uRange * .7, uRange, distance(at, uPlayer.xz)));
        float turn = aSlot.z * 40.; mat2 spin = mat2(cos(turn), sin(turn), -sin(turn), cos(turn));
        vec3 transformed = vec3(at.x, heightAt(at) - .02, at.y) + vec3(spin * position.xz * size * 1.5, position.y * size).xzy;
        transformed += windOffset(transformed, aSway * aSway * .34 * size, aSlot.z);
        vec2 away = transformed.xz - uPlayer.xz; float press = (1. - smoothstep(.15, .75, length(away))) * aSway * step(abs(transformed.y - uPlayer.y), 1.4);
        transformed.xz += normalize(away + .001) * press * .32; transformed.y -= press * size * .3;
        vBlade = aSway; vHue = mix(vec3(.050, .085, .018), vec3(.20, .19, .055), clamp(cover.r * .55 + patchy * .5 - .15 + aSlot.z * .15, 0., 1.));`);
    shader.fragmentShader = shader.fragmentShader.replace('#include <common>', '#include <common>\nvarying float vBlade; varying vec3 vHue;');
    shader.fragmentShader = after(shader.fragmentShader, 'map_fragment', 'diffuseColor.rgb = vHue * mix(.35, 1.45, vBlade);');
    shader.fragmentShader = after(shader.fragmentShader, 'normal_fragment_begin', 'normal = normalize(vNormal);');
    shader.fragmentShader = after(shader.fragmentShader, 'lights_fragment_end', `${CANOPY_SHADE}
      { vec3 view = normalize(vFogWorld - cameraPosition); reflectedLight.directDiffuse += diffuseColor.rgb * uSunColor * pow(max(dot(view, uSunDir), 0.), 4.) * vBlade * 1.4 * (1. - .7 * canopyAt(vFogWorld.xz)); }`);
  }, { uRange: { value: quality.grassRange }, uSplat: G.uSplat, uGroundNormal: G.uGroundNormal });
  const mesh = new THREE.Mesh(geometry, material);
  mesh.frustumCulled = false;
  mesh.receiveShadow = true;
  return mesh;
}
