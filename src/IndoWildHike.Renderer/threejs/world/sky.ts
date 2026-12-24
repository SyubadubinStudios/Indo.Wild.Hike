import * as THREE from 'three';
import { G } from '../core/shared';

const FRAGMENT = /* glsl */ `
varying vec3 vDir;
uniform float uTime, uCloud, uFlash; uniform vec3 uSunDir, uMoonDir, uZenith, uHorizon, uGlow, uCloudLit, uCloudDark; uniform float uStars; uniform vec2 uDrift; uniform float uBake;
float hash12(vec2 p){ vec3 q = fract(vec3(p.xyx) * .1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float vnoise(vec2 p){ vec2 i = floor(p), f = fract(p); f = f*f*(3.-2.*f); return mix(mix(hash12(i), hash12(i+vec2(1,0)), f.x), mix(hash12(i+vec2(0,1)), hash12(i+vec2(1,1)), f.x), f.y); }
float fbm(vec2 p){ float a = .5, s = 0.; for (int i = 0; i < 5; i++) { s += a * vnoise(p); p = mat2(1.6, 1.2, -1.2, 1.6) * p + 3.1; a *= .5; } return s; }
void main(){
  vec3 d = normalize(vDir); float up = max(d.y, 0.);
  vec3 color = mix(uHorizon, uZenith, pow(up, .48));
  float sun = max(dot(d, uSunDir), 0.);
  color += uGlow * (pow(sun, 6.) * .28 + pow(sun, 48.) * .5) * (1. - up * .4);
  if (uBake < .5) color += uGlow * smoothstep(.99955, .99985, sun) * 22. * (1. - uCloud * .92);
  if (uStars > .01 && d.y > 0.) {
    vec3 a = abs(d); vec2 uv = (a.x > a.y && a.x > a.z ? d.yz / d.x : a.y > a.z ? d.xz / d.y : d.xy / d.z) * 130.;
    vec2 cell = floor(uv); float h = hash12(cell + 11.3);
    float star = smoothstep(.13, .0, length(fract(uv) - .5 - (vec2(hash12(cell), hash12(cell + 5.)) - .5) * .6)) * step(.955, h);
    float band = smoothstep(.35, .0, abs(dot(d, normalize(vec3(.4, .35, -.85))))) * fbm(d.xz * 5.);
    color += (star * (.5 + .8 * fract(h * 91.)) * (.75 + .25 * sin(uTime * 2.4 + h * 400.)) + band * .035) * uStars * vec3(.85, .92, 1.) * smoothstep(0., .2, d.y);
    float moon = dot(d, uMoonDir);
    vec3 disc = vec3(.95, .93, .85) * smoothstep(.99965, .9998, moon) * (.7 + .3 * vnoise(d.xy * 90.));
    color += (disc * 2.2 + vec3(.25, .3, .42) * pow(max(moon, 0.), 90.) * .5) * uStars * (1. - uCloud * .85);
  }
  if (d.y > .015) {
    vec2 uv = d.xz / (d.y + .09) * .85 + uDrift;
    float shape = fbm(uv), detail = fbm(uv * 3.1 + 4.);
    float cover = smoothstep(mix(.70, .18, uCloud), mix(.95, .55, uCloud), shape + detail * .16);
    float shade = fbm(uv + uSunDir.xz * .09);
    vec3 cloud = mix(uCloudLit, uCloudDark, smoothstep(.25, .85, shape * .6 + shade * .55 + uCloud * .25));
    cloud += uGlow * pow(sun, 10.) * .35 * (1. - cover);
    color = mix(color, cloud + uFlash * vec3(.55, .6, .8), cover * smoothstep(.015, .16, d.y) * .96);
  }
  gl_FragColor = vec4(color + uFlash * .12, 1.);
  #include <tonemapping_fragment>
  #include <colorspace_fragment>
}`;

interface Key { hour: number; zenith: number; horizon: number; glow: number; light: number; intensity: number; ambient: number }

/** Sky colours through an equatorial day: dawn is quick, noon is high, blue hour lingers in the valley. */
const KEYS: Key[] = [
  { hour: 0, zenith: 0x050a1a, horizon: 0x111b33, glow: 0x0a1020, light: 0x8fa8d8, intensity: 0.32, ambient: 0.34 },
  { hour: 4.7, zenith: 0x0a1430, horizon: 0x2a3a5c, glow: 0x3a3040, light: 0x8fa8d8, intensity: 0.28, ambient: 0.36 },
  { hour: 5.7, zenith: 0x294a80, horizon: 0xe8a878, glow: 0xff8a48, light: 0xffa468, intensity: 1.1, ambient: 0.55 },
  { hour: 6.8, zenith: 0x3d74b4, horizon: 0xe4d2b4, glow: 0xffbe7c, light: 0xffd2a0, intensity: 2.7, ambient: 0.85 },
  { hour: 9.5, zenith: 0x2f6cb4, horizon: 0xbcd4e2, glow: 0xfff0d2, light: 0xfff0da, intensity: 3.9, ambient: 1.0 },
  { hour: 15, zenith: 0x2f6ab0, horizon: 0xc2d4da, glow: 0xffeccc, light: 0xffecd0, intensity: 3.7, ambient: 1.0 },
  { hour: 17, zenith: 0x3a66a0, horizon: 0xeec48c, glow: 0xffa858, light: 0xffc284, intensity: 2.6, ambient: 0.8 },
  { hour: 18, zenith: 0x263c6e, horizon: 0xe07c50, glow: 0xff6630, light: 0xff8c50, intensity: 0.9, ambient: 0.55 },
  { hour: 18.8, zenith: 0x101c3e, horizon: 0x3c4668, glow: 0x402c38, light: 0x8fa8d8, intensity: 0.26, ambient: 0.38 },
  { hour: 24, zenith: 0x050a1a, horizon: 0x111b33, glow: 0x0a1020, light: 0x8fa8d8, intensity: 0.32, ambient: 0.34 },
];

export interface SkyState { hour: number; cloud: number; fog: number; surge: number; rain: number; wind: number }

export class Sky {
  readonly dome: THREE.Mesh<THREE.SphereGeometry, THREE.ShaderMaterial>;
  readonly light = new THREE.DirectionalLight(0xffffff, 3);
  readonly ambient = new THREE.HemisphereLight(0xffffff, 0x445533, 1);
  readonly fog = new THREE.FogExp2(0xaabbcc, 0.0006);
  readonly lightDirection = new THREE.Vector3();
  flash = 0;
  /** 0 by day, 1 at night; other systems (fireflies, exposure) follow it. */
  night = 0;
  private readonly bakeScene = new THREE.Scene();
  private bakedAt = -1;
  private bakedCloud = -1;
  private environment: THREE.WebGLRenderTarget | null = null;
  private readonly a = new THREE.Color();
  private readonly b = new THREE.Color();

  constructor() {
    const color = () => ({ value: new THREE.Color() });
    const material = new THREE.ShaderMaterial({
      side: THREE.BackSide, depthWrite: false, fog: false,
      uniforms: { uTime: G.uTime, uSunDir: { value: new THREE.Vector3() }, uMoonDir: { value: new THREE.Vector3() }, uZenith: color(), uHorizon: color(), uGlow: color(), uCloudLit: color(), uCloudDark: color(), uCloud: { value: 0.3 }, uStars: { value: 0 }, uFlash: { value: 0 }, uDrift: { value: new THREE.Vector2() }, uBake: { value: 0 } },
      vertexShader: 'varying vec3 vDir; void main(){ vDir = position; vec4 p = projectionMatrix * mat4(mat3(viewMatrix)) * vec4(position, 1.); gl_Position = p.xyww; }',
      fragmentShader: FRAGMENT,
    });
    this.dome = new THREE.Mesh(new THREE.SphereGeometry(1, 48, 24), material);
    this.dome.frustumCulled = false;
    this.dome.renderOrder = 10; // after opaque geometry, so hidden sky pixels cost nothing
    this.light.castShadow = true;
    this.light.shadow.bias = -0.0004;
    this.light.shadow.normalBias = 0.06;
  }

  configureShadows(size: number, range: number): void {
    const { shadow } = this.light;
    shadow.mapSize.set(size, size);
    shadow.map?.dispose();
    shadow.map = null;
    Object.assign(shadow.camera, { left: -range, right: range, top: range, bottom: -range, near: 1, far: 420 });
    shadow.camera.updateProjectionMatrix();
  }

  update(state: SkyState, focus: THREE.Vector3, dt: number): void {
    const u = this.dome.material.uniforms;
    const next = KEYS.findIndex((k) => k.hour > state.hour);
    const k1 = KEYS[next < 0 ? KEYS.length - 1 : next], k0 = KEYS[Math.max(0, (next < 0 ? KEYS.length : next) - 1)];
    const t = (state.hour - k0.hour) / Math.max(0.001, k1.hour - k0.hour);
    const blend = (key: 'zenith' | 'horizon' | 'glow' | 'light', out: THREE.Color) => out.copy(this.a.set(k0[key])).lerp(this.b.set(k1[key]), t);

    const angle = ((state.hour - 6) / 12) * Math.PI;
    const sun = u.uSunDir.value.set(Math.cos(angle) * 0.92, Math.sin(angle), 0.32).normalize();
    u.uMoonDir.value.set(-Math.cos(angle) * 0.8, Math.max(0.25, -Math.sin(angle) * 0.8), 0.45).normalize();
    this.night = THREE.MathUtils.clamp(-sun.y * 5 + 0.25, 0, 1);
    const overcast = THREE.MathUtils.smoothstep(state.cloud, 0.45, 1);
    const grey = this.b.clone();
    blend('zenith', u.uZenith.value);
    blend('horizon', u.uHorizon.value);
    blend('glow', u.uGlow.value).multiplyScalar(1 - overcast * 0.85);
    const luma = u.uHorizon.value.r * 0.3 + u.uHorizon.value.g * 0.59 + u.uHorizon.value.b * 0.11;
    grey.setRGB(luma * 0.82, luma * 0.9, luma);
    u.uZenith.value.lerp(this.a.copy(grey).multiplyScalar(0.75), overcast * 0.85);
    u.uHorizon.value.lerp(grey, overcast * 0.8);
    blend('light', G.uSunColor.value);
    u.uCloudLit.value.copy(G.uSunColor.value).multiplyScalar(0.18 + 0.75 * (1 - this.night)).lerp(u.uHorizon.value, 0.35 + overcast * 0.4);
    u.uCloudDark.value.copy(u.uZenith.value).lerp(u.uHorizon.value, 0.5).multiplyScalar(0.72 - overcast * 0.25);
    u.uCloud.value = state.cloud;
    u.uStars.value = this.night * (1 - overcast);
    u.uDrift.value.x += dt * (0.002 + state.wind * 0.012);
    this.flash = Math.max(0, this.flash - dt * 3.2);
    u.uFlash.value = this.flash;

    const intensity = THREE.MathUtils.lerp(k0.intensity, k1.intensity, t) * (1 - overcast * 0.8) * (1 - state.surge * 0.5);
    this.lightDirection.copy(this.night > 0.6 ? u.uMoonDir.value : sun);
    this.lightDirection.y = Math.max(this.lightDirection.y, 0.13);
    this.lightDirection.normalize();
    this.light.color.copy(G.uSunColor.value);
    this.light.intensity = intensity + this.flash * 5;
    this.snapShadow(focus);
    this.ambient.color.copy(u.uZenith.value).lerp(u.uHorizon.value, 0.45);
    const peak = Math.max(this.ambient.color.r, this.ambient.color.g, this.ambient.color.b, 0.02);
    this.ambient.color.multiplyScalar(1 / peak);
    this.ambient.groundColor.setRGB(0.22, 0.2, 0.13);
    this.ambient.intensity = THREE.MathUtils.lerp(k0.ambient, k1.ambient, t) * (1.35 - overcast * 0.15) + this.flash * 2;

    G.uSunDir.value.copy(this.lightDirection);
    G.uSkyColor.value.copy(u.uHorizon.value).lerp(u.uZenith.value, 0.4);
    G.uSunColor.value.multiplyScalar(Math.min(1, intensity / 3));
    this.fog.color.copy(u.uHorizon.value).lerp(u.uZenith.value, 0.22).addScalar(this.flash * 0.15);
    this.fog.density = 0.00028 + state.cloud * 0.00025 + state.rain * 0.0011 + state.fog * 0.0026 + state.surge ** 2 * 0.07;
    G.uMist.value.set(80 + state.fog * 26 + state.surge * 60, 0.042 - state.fog * 0.018, 0.0006 + state.fog * 0.0105 + state.surge * 0.03, 0.75 - state.surge * 0.4);
  }

  /** Re-render the sky into a small prefiltered cube when light has changed enough to notice. */
  bakeEnvironment(pmrem: THREE.PMREMGenerator, scene: THREE.Scene, state: SkyState): void {
    if (Math.abs(state.hour - this.bakedAt) < 0.35 && Math.abs(state.cloud - this.bakedCloud) < 0.15) return;
    this.bakedAt = state.hour;
    this.bakedCloud = state.cloud;
    const parent = this.dome.parent;
    this.bakeScene.add(this.dome);
    this.dome.material.uniforms.uBake.value = 1;
    const target = pmrem.fromScene(this.bakeScene, 0, 0.1, 10, { size: 64 });
    this.dome.material.uniforms.uBake.value = 0;
    parent?.add(this.dome);
    this.environment?.dispose();
    this.environment = target;
    scene.environment = target.texture;
    scene.environmentIntensity = 0.55;
  }

  /** Move the shadow frustum in whole texels, otherwise shadow edges crawl as the player walks. */
  private snapShadow(focus: THREE.Vector3): void {
    const { shadow } = this.light;
    const texel = (shadow.camera.right * 2) / shadow.mapSize.x;
    const right = new THREE.Vector3(0, 1, 0).cross(this.lightDirection).normalize();
    const up = this.lightDirection.clone().cross(right);
    const x = Math.round(focus.dot(right) / texel) * texel, y = Math.round(focus.dot(up) / texel) * texel;
    this.light.target.position.copy(right).multiplyScalar(x).addScaledVector(up, y).addScaledVector(this.lightDirection, focus.dot(this.lightDirection));
    this.light.position.copy(this.light.target.position).addScaledVector(this.lightDirection, 200);
    this.light.target.updateMatrixWorld();
  }
}
