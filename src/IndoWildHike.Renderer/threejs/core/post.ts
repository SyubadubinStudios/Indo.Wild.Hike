import { N8AOPostPass } from 'n8ao';
import { BlendFunction, BloomEffect, DepthOfFieldEffect, Effect, EffectComposer, EffectPass, RenderPass, SMAAEffect, ToneMappingEffect, ToneMappingMode } from 'postprocessing';
import * as THREE from 'three';
import type { Quality } from './quality';

export type Filter = 'natural' | 'nila' | 'senja' | 'arsip';

const GRADE = /* glsl */ `
uniform float uFear, uVignette, uExposure, uTime; uniform vec4 uFilter;
void mainUv(inout vec2 uv){ if (uFear > .01) { vec2 c = uv - .5; uv += c * sin(length(c) * 22. - uTime * 2.6) * uFear * .010 * dot(c, c) * 4.; } }
void mainImage(const in vec4 inputColor, const in vec2 uv, out vec4 outputColor){
  vec3 c = clamp(inputColor.rgb * uExposure, 0., 1.);
  // AgX rolls highlights off beautifully but leaves midtones flat; this restores the punch.
  c = mix(c, c * c * (3. - 2. * c), .62); float luma = dot(c, vec3(.2126, .7152, .0722));
  // Cool shadows against warm light: indigo and rice-yellow, the palette of the interface.
  c = mix(c, c * vec3(.90, .98, 1.12), (1. - smoothstep(.0, .35, luma)) * .55);
  c = mix(c, c * vec3(1.06, 1.01, .92), smoothstep(.4, .95, luma) * .5);
  c = mix(vec3(luma), c, 1.24 - uFear * .7);
  c = mix(c, vec3(dot(c, vec3(.3, .59, .11))), uFilter.w) * mix(vec3(1.), uFilter.rgb, step(.001, dot(uFilter.rgb, vec3(1.))));
  vec2 d = uv - .5; c *= 1. - smoothstep(.25, .95, length(d) * 1.25) * (uVignette + uFear * .5);
  outputColor = vec4(c, inputColor.a);
}`;

const FILTERS: Record<Filter, [number, number, number, number]> = { natural: [1, 1, 1, 0], nila: [0.82, 0.95, 1.22, 0.55], senja: [1.18, 0.98, 0.78, 0.12], arsip: [1.12, 1.0, 0.82, 0.85] };

class GradeEffect extends Effect {
  constructor() {
    super('GradeEffect', GRADE, {
      blendFunction: BlendFunction.NORMAL,
      uniforms: new Map<string, THREE.Uniform>([['uFear', new THREE.Uniform(0)], ['uVignette', new THREE.Uniform(0.38)], ['uExposure', new THREE.Uniform(1)], ['uTime', new THREE.Uniform(0)], ['uFilter', new THREE.Uniform(new THREE.Vector4(1, 1, 1, 0))]]),
    });
  }
}

/** The high-quality image path. Low quality skips it and lets the renderer tone-map directly. */
export class Post {
  readonly composer: EffectComposer;
  private readonly grade = new GradeEffect();
  private readonly bloom: BloomEffect | null;
  private readonly dof: DepthOfFieldEffect;
  private readonly dofPass: EffectPass;

  constructor(renderer: THREE.WebGLRenderer, scene: THREE.Scene, camera: THREE.PerspectiveCamera, quality: Quality) {
    this.composer = new EffectComposer(renderer, { frameBufferType: THREE.HalfFloatType });
    this.composer.addPass(new RenderPass(scene, camera));
    if (quality.ambientOcclusion) {
      const size = renderer.getSize(new THREE.Vector2());
      const ao = new N8AOPostPass(scene, camera, size.x, size.y);
      Object.assign(ao.configuration, { aoRadius: 1.6, distanceFalloff: 1.2, intensity: 1.7, halfRes: true, gammaCorrection: false });
      ao.setQualityMode('Medium');
      this.composer.addPass(ao);
    }
    this.dof = new DepthOfFieldEffect(camera, { worldFocusDistance: 6, worldFocusRange: 5, bokehScale: 3.4, resolutionScale: 0.6 });
    this.dofPass = new EffectPass(camera, this.dof);
    this.dofPass.enabled = false;
    this.composer.addPass(this.dofPass);
    this.bloom = quality.bloom ? new BloomEffect({ mipmapBlur: true, intensity: 0.55, luminanceThreshold: 1.0, luminanceSmoothing: 0.3, radius: 0.72 }) : null;
    this.composer.addPass(new EffectPass(camera, ...(this.bloom ? [this.bloom] : []), new ToneMappingEffect({ mode: ToneMappingMode.AGX }), this.grade));
    this.composer.addPass(new EffectPass(camera, new SMAAEffect()));
  }

  set(name: 'uFear' | 'uVignette' | 'uExposure' | 'uTime', value: number): void {
    this.grade.uniforms.get(name)!.value = value;
  }

  photo(on: boolean, focus: number, blur: number, filter: Filter): void {
    this.dofPass.enabled = on && blur > 0.05;
    this.dof.cocMaterial.worldFocusDistance = focus;
    this.dof.cocMaterial.worldFocusRange = Math.max(0.8, focus * 0.45);
    this.dof.bokehScale = blur * 6;
    (this.grade.uniforms.get('uFilter')!.value as THREE.Vector4).set(...FILTERS[filter]);
  }

  dispose(): void {
    this.composer.dispose();
  }
}
