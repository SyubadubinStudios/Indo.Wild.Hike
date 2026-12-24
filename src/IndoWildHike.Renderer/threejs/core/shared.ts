import * as THREE from 'three';

/** Uniforms every material reads. One object, so weather and wind change everywhere in the same frame. */
export const G = {
  uTime: { value: 0 },
  /** xy = direction, z = strength 0..1, w = gust phase */
  uWind: { value: new THREE.Vector4(0.8, 0.6, 0.3, 0) },
  uWet: { value: 0 },
  uSunDir: { value: new THREE.Vector3(0.4, 0.8, 0.2) },
  uSunColor: { value: new THREE.Color(1, 0.9, 0.7) },
  uSkyColor: { value: new THREE.Color(0.5, 0.6, 0.8) },
  /** x = mist base height, y = falloff per metre, z = mist density, w = patchiness */
  uMist: { value: new THREE.Vector4(84, 0.03, 0.004, 0.6) },
  uPlayer: { value: new THREE.Vector3() },
  uHeightMap: { value: null as THREE.Texture | null },
  uGroundNormal: { value: null as THREE.Texture | null },
  uSplat: { value: null as THREE.Texture | null },
  /** Canopy cover, so the forest floor stays dark beyond the shadow map. */
  uCanopy: { value: null as THREE.Texture | null },
  /** Random texels. One bilinear fetch replaces four hashes, which matters on integrated GPUs. */
  uNoise: { value: noiseTexture() },
  uWorldSize: { value: 2000 },
  uHeightRes: { value: 1025 },
};

function noiseTexture(): THREE.DataTexture {
  const texture = new THREE.DataTexture(crypto.getRandomValues(new Uint8Array(65536)), 256, 256, THREE.RedFormat);
  texture.wrapS = texture.wrapT = THREE.RepeatWrapping;
  texture.minFilter = texture.magFilter = THREE.LinearFilter;
  texture.needsUpdate = true;
  return texture;
}

const NOISE = /* glsl */ `
float hash12(vec2 p){ vec3 q = fract(vec3(p.xyx) * .1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float vnoise(vec2 p){ vec2 i = floor(p), f = fract(p); f = f*f*(3.-2.*f); return textureLod(uNoise, (i + f + .5) / 256., 0.).r; }
float fbm2(vec2 p){ return vnoise(p)*.55 + vnoise(p*2.13+7.1)*.29 + vnoise(p*4.31-3.7)*.16; }
`;

export const SHARED_PARS = /* glsl */ `
uniform float uTime; uniform vec4 uWind; uniform float uWet; uniform vec3 uSunDir; uniform vec3 uSunColor; uniform vec3 uSkyColor;
uniform vec4 uMist; uniform vec3 uPlayer; uniform sampler2D uNoise; uniform sampler2D uCanopy; uniform float uWorldSize;
${NOISE}
float canopyAt(vec2 xz){ return texture2D(uCanopy, xz / uWorldSize + .5).r; }
`;

export const HEIGHT_PARS = /* glsl */ `
uniform highp sampler2D uHeightMap; uniform float uHeightRes;
float heightTexel(ivec2 c){ return texelFetch(uHeightMap, clamp(c, ivec2(0), ivec2(int(uHeightRes) - 1)), 0).r; }
float heightAt(vec2 xz){ vec2 p = (xz / uWorldSize + .5) * (uHeightRes - 1.); vec2 i = floor(p), f = p - i; ivec2 c = ivec2(i);
  return mix(mix(heightTexel(c), heightTexel(c + ivec2(1,0)), f.x), mix(heightTexel(c + ivec2(0,1)), heightTexel(c + ivec2(1,1)), f.x), f.y); }
`;

/** Wind sway shared by trees, undergrowth and grass. flex comes from vertex colour. */
export const WIND = /* glsl */ `
vec3 windOffset(vec3 world, float flex, float phase){
  float gust = vnoise(world.xz * .018 - uWind.xy * uTime * .55) * 1.4;
  float s = uWind.z * (.35 + gust);
  float sway = sin(uTime * 1.3 + world.x * .12 + world.z * .1 + phase * 6.283) * .5 + .5;
  float flutter = sin(uTime * (5. + phase * 4.) + phase * 40. + world.y * 2.) * .16;
  vec2 push = uWind.xy * (sway * 1.1 + .35) + vec2(flutter, -flutter);
  return vec3(push.x, -.18 * sway, push.y) * s * flex * 1.6;
}
`;

const FOG_PARS_FRAGMENT = /* glsl */ `
#ifdef USE_FOG
varying vec3 vFogWorld; uniform vec3 fogColor; uniform float fogDensity;
vec4 mistAt(vec3 world){
  vec3 ray = world - cameraPosition; float d = max(length(ray), .001); vec3 dir = ray / d;
  float b = uMist.y, start = exp(-b * clamp(cameraPosition.y - uMist.x, -30., 900.)), k = dir.y * b * d;
  float layer = uMist.z * start * d * (abs(k) < .001 ? 1. : (1. - exp(-k)) / k);
  float patchy = fbm2(world.xz * .006 + uWind.xy * uTime * .012 + world.y * .01);
  layer *= mix(1., smoothstep(.25, .8, patchy) * 2., uMist.w);
  float amount = 1. - exp(-min(layer + fogDensity * d, 12.));
  float glow = pow(max(dot(dir, uSunDir), 0.), 6.);
  return vec4(fogColor + uSunColor * glow * .22, amount);
}
#endif
`;

/**
 * Attach shared uniforms, valley mist and an optional shader edit to a built-in material.
 * Using the built-in PBR path keeps lights, shadows, skinning and tone mapping working for free.
 */
export function extend<T extends THREE.Material>(material: T, key: string, edit?: (shader: THREE.WebGLProgramParametersWithUniforms) => void, uniforms: Record<string, THREE.IUniform> = {}): T {
  material.onBeforeCompile = (shader) => {
    Object.assign(shader.uniforms, G, uniforms);
    shader.vertexShader = shader.vertexShader
      .replace('#include <common>', `${SHARED_PARS}\n#include <common>`)
      .replace('#include <fog_pars_vertex>', '#ifdef USE_FOG\nvarying vec3 vFogWorld;\n#endif')
      .replace('#include <fog_vertex>', '#ifdef USE_FOG\nvFogWorld = (modelMatrix * vec4(transformed, 1.)).xyz;\n#endif');
    shader.fragmentShader = shader.fragmentShader
      .replace('#include <common>', `${SHARED_PARS}\n#include <common>`)
      .replace('#include <fog_pars_fragment>', FOG_PARS_FRAGMENT)
      .replace('#include <fog_fragment>', '#ifdef USE_FOG\nvec4 mist = mistAt(vFogWorld);\ngl_FragColor.rgb = mix(gl_FragColor.rgb, mist.rgb, mist.a);\n#endif');
    edit?.(shader);
  };
  material.customProgramCacheKey = () => key;
  return material;
}

/** Insert code after a shader chunk, failing loudly if a three.js upgrade renames it. */
export function after(source: string, chunk: string, code: string): string {
  const marker = `#include <${chunk}>`;
  if (!source.includes(marker)) throw new Error(`Shader chunk '${chunk}' not found; three.js internals changed.`);
  return source.replace(marker, `${marker}\n${code}`);
}

/** Forest ambient: indirect light is reduced under the canopy. Goes after lights_fragment_end. */
export const CANOPY_SHADE = /* glsl */ `
{ float cover = canopyAt(vFogWorld.xz); float shade = mix(1., .42, cover);
  reflectedLight.indirectDiffuse *= shade; reflectedLight.indirectSpecular *= shade; }
`;
