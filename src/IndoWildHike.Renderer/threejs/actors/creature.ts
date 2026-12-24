import * as THREE from 'three';
import { after, CANOPY_SHADE, extend } from '../core/shared';

const PATTERN: Record<string, string> = {
  // Rosettes: rings around jittered cell centres on the unrolled body surface.
  macan: /* glsl */ `{ vec2 q = vec2(vRest.z, atan(vRest.y - .5, abs(vRest.x) + .02) * .2) * 19.; vec2 c = floor(q); float ring = 0.;
    for (int k = 0; k < 9; k++) { int i = k % 3 - 1, j = k / 3 - 1; vec2 g = c + vec2(i, j); vec2 o = g + .5 + (vec2(hash12(g), hash12(g + 9.)) - .5) * .6; float d = length(q - o) + (vnoise(q * 3.) - .5) * .22; ring = max(ring, smoothstep(.10, .03, abs(d - .33))); }
    float spots = smoothstep(.62, .72, vnoise(vRest.zy * 42.)); float leg = smoothstep(.42, .3, vRest.y); diffuseColor.rgb = mix(diffuseColor.rgb, vec3(.018, .012, .008), mix(ring, spots, leg) * .92); }`,
  trenggiling: /* glsl */ `{ vec2 q = vec2(vRest.z * 26., atan(vRest.x, vRest.y - .08) * 5.5); float row = floor(q.x); q.y += mod(row, 2.) * .5; vec2 f = fract(q) - .5; float edge = smoothstep(.30, .52, length(vec2(f.x + .25, f.y * .95)));
    diffuseColor.rgb *= mix(1.25, .38, edge) * (.8 + .4 * hash12(vec2(row, floor(q.y)))); roughnessFactor = mix(.42, .8, edge); }`,
  babi: 'diffuseColor.rgb *= .6 + .9 * vnoise(vec2(vRest.z * 14., vRest.y * 120.));',
  kijang: 'diffuseColor.rgb *= .82 + .3 * vnoise(vec2(vRest.z * 60., vRest.y * 160.));',
  owa: 'diffuseColor.rgb *= .7 + .6 * vnoise(vec2(vRest.x * 90., vRest.y * 45.));',
  luwak: 'diffuseColor.rgb *= mix(.75 + .5 * vnoise(vec2(vRest.z * 60., vRest.y * 160.)), .3, smoothstep(.66, .74, vnoise(vRest.zy * 34.)) * step(.12, vRest.y));',
  merak: 'diffuseColor.rgb *= .55 + 1.1 * smoothstep(.2, .5, length(fract(vec2(vRest.z * 40. + floor(vRest.y * 46.) * .5, vRest.y * 46.)) - .5));',
  genderuwo: 'diffuseColor.rgb *= .6 + .8 * vnoise(vec2(vRest.x * 50. + vRest.z * 50., vRest.y * 9.));',
};
// Woven cloth and skin pores for people, from the bind pose so it sticks to the body.
const PEOPLE = /* glsl */ `{ float weave = sin(vRest.x * 900.) * sin(vRest.y * 900.); float grain = vnoise(vRest.xy * 60. + vRest.z * 40.); diffuseColor.rgb *= .92 + .12 * grain + .035 * weave * step(.7, roughnessFactor); }`;

export interface CreatureUniforms { uFade: { value: number }; uGhost: { value: number } }

/** One material per actor: albedo and roughness come from vertex colour, coats from procedural patterns. */
export function creatureMaterial(model: string, spirit: boolean): { material: THREE.MeshStandardMaterial; uniforms: CreatureUniforms } {
  const uniforms: CreatureUniforms = { uFade: { value: 1 }, uGhost: { value: spirit && model === 'kuntilanak' ? 1 : 0 } };
  const pattern = PATTERN[model] ?? (model === 'kuntilanak' || model === 'elang' ? '' : PEOPLE);
  const material = extend(new THREE.MeshStandardMaterial({ side: THREE.DoubleSide, roughness: 0.8 }), `creature-${pattern ? model in PATTERN ? model : 'person' : 'plain'}`, (shader) => {
    shader.vertexShader = shader.vertexShader.replace('#include <common>', '#include <common>\nattribute vec4 color; varying vec4 vCoat; varying vec3 vRest; uniform float uGhost;')
      .replace('#include <begin_vertex>', /* glsl */ `#include <begin_vertex>
        vCoat = color; vRest = position;
        float hem = uGhost * smoothstep(1.1, 0., position.y); transformed += vec3(sin(uTime * 2.1 + position.y * 5. + position.x * 4.), 0., cos(uTime * 1.7 + position.y * 4.)) * hem * .09;`);
    shader.fragmentShader = shader.fragmentShader.replace('#include <common>', '#include <common>\nvarying vec4 vCoat; varying vec3 vRest; uniform float uFade; uniform float uGhost;');
    shader.fragmentShader = after(shader.fragmentShader, 'map_fragment', 'if (uFade < .999 && hash12(gl_FragCoord.xy + fract(uTime) * 60.) > uFade) discard; diffuseColor.rgb = vCoat.rgb;');
    shader.fragmentShader = after(shader.fragmentShader, 'roughnessmap_fragment', `roughnessFactor = vCoat.a; ${pattern}\nroughnessFactor = mix(roughnessFactor, .28, uWet * .5); diffuseColor.rgb *= mix(1., .72, uWet * step(.5, vCoat.a));`);
    shader.fragmentShader = after(shader.fragmentShader, 'lights_fragment_end', `${CANOPY_SHADE}
      { vec3 toEye = normalize(cameraPosition - vFogWorld); float rim = pow(1. - abs(dot(normal, normalize(vViewPosition))), 3.);
        reflectedLight.indirectDiffuse += uSkyColor * rim * .10 * (1. - .6 * canopyAt(vFogWorld.xz)); reflectedLight.indirectDiffuse += vec3(.30, .38, .46) * uGhost * (1.1 + rim * 1.6) * vCoat.rgb; }`);
  }, uniforms as unknown as Record<string, THREE.IUniform>);
  return { material, uniforms };
}

function haloTexture(size = 32): THREE.DataTexture {
  const data = new Uint8Array(size * size * 4);
  for (let i = 0; i < size * size; i++) {
    const r = Math.min(1, Math.hypot((i % size) + 0.5 - size / 2, Math.floor(i / size) + 0.5 - size / 2) / (size / 2));
    data.set([255, 255, 255, 255 * (1 - r) ** 2.6], i * 4);
  }
  const texture = new THREE.DataTexture(data, size, size);
  texture.magFilter = THREE.LinearFilter;
  texture.needsUpdate = true;
  return texture;
}
export const eyeMaterial = new THREE.SpriteMaterial({ map: haloTexture(), color: new THREE.Color(2.4, 0.7, 0.09), transparent: true, fog: false, depthWrite: false, blending: THREE.AdditiveBlending });
eyeMaterial.onBeforeCompile = (shader) => {
  // Pulled 40 cm toward the lens, or the brow around the eye cuts a hole in its halo.
  shader.vertexShader = shader.vertexShader.replace('mvPosition.xy += rotatedPosition;', 'mvPosition.xy += rotatedPosition; mvPosition.xyz *= 1. - .4 / max(length(mvPosition.xyz), 1.);');
};
export const glowMaterial = new THREE.MeshBasicMaterial({ color: new THREE.Color(5, 1.7, 0.25) });
