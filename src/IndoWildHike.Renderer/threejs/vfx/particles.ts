import * as THREE from 'three';
import type { Quality } from '../core/quality';
import { G, HEIGHT_PARS, SHARED_PARS } from '../core/shared';

/** All motion is a function of time and a per-particle seed, so thousands of particles need no per-frame uploads. */
function field(count: number, vertex: string, fragment: string, uniforms: Record<string, THREE.IUniform>, blending: THREE.Blending = THREE.NormalBlending): THREE.Mesh {
  const seeds = new Float32Array(count * 4);
  for (let i = 0; i < seeds.length; i++) seeds[i] = Math.random();
  const geometry = new THREE.InstancedBufferGeometry();
  geometry.setAttribute('position', new THREE.Float32BufferAttribute([-0.5, -0.5, 0, 0.5, -0.5, 0, 0.5, 0.5, 0, -0.5, 0.5, 0], 3));
  geometry.setIndex([0, 1, 2, 0, 2, 3]);
  geometry.setAttribute('aSeed', new THREE.InstancedBufferAttribute(seeds, 4));
  geometry.instanceCount = count;
  const declared = Object.entries(uniforms).map(([name, { value }]) => `uniform ${value instanceof THREE.Vector3 ? 'vec3' : 'float'} ${name};`).join(' ');
  const material = new THREE.ShaderMaterial({
    uniforms: { ...G, ...uniforms }, transparent: true, depthWrite: false, blending, side: THREE.DoubleSide,
    vertexShader: `attribute vec4 aSeed; varying vec2 vUv; varying float vAlpha; varying vec4 vSeed; ${declared}\n${SHARED_PARS}${HEIGHT_PARS}
      vec3 cameraRight(){ return vec3(viewMatrix[0][0], viewMatrix[1][0], viewMatrix[2][0]); } vec3 cameraUp(){ return vec3(viewMatrix[0][1], viewMatrix[1][1], viewMatrix[2][1]); }
      void main(){ vUv = position.xy + .5; vSeed = aSeed; vec3 world; ${vertex} gl_Position = projectionMatrix * viewMatrix * vec4(world, 1.); }`,
    fragmentShader: `varying vec2 vUv; varying float vAlpha; varying vec4 vSeed; ${declared}\n${SHARED_PARS}
      void main(){ vec4 color; ${fragment} gl_FragColor = color;
      #include <tonemapping_fragment>
      #include <colorspace_fragment>
      }`,
  });
  const mesh = new THREE.Mesh(geometry, material);
  mesh.frustumCulled = false;
  mesh.renderOrder = 30;
  return mesh;
}

const WRAP = 'vec3 box = uBox; vec3 local = aSeed.xyz * box; vec3 center = cameraPosition;';

export class WeatherParticles {
  readonly group = new THREE.Group();
  private readonly rainAmount = { value: 0 };
  private readonly night = { value: 0 };
  private readonly leafAmount = { value: 0 };
  private readonly rain: THREE.Mesh;
  private readonly splash: THREE.Mesh;
  private readonly fireflies: THREE.Mesh;
  private readonly leaves: THREE.Mesh;

  constructor(quality: Quality) {
    this.rain = field(quality.rain, /* glsl */ `${WRAP}
      float speed = 15. + aSeed.w * 5.; vec3 fall = vec3(uWind.x * uWind.z * 5., -speed, uWind.y * uWind.z * 5.);
      vec3 p = local + fall * uTime; p = mod(p - center, box) - box * .5 + center;
      vec3 axis = normalize(fall); vec3 side = normalize(cross(axis, p - cameraPosition));
      world = p + side * position.x * .012 + axis * position.y * (.5 + aSeed.w * .35);
      vAlpha = step(aSeed.w, uAmount) * (1. - .65 * canopyAt(p.xz)) * smoothstep(1.2, 3., distance(p, cameraPosition)) * step(heightAt(p.xz), p.y);`,
      'color = vec4(uSkyColor * .8 + uSunColor * .25 + .06, .26 * vAlpha * smoothstep(0., .3, vUv.y) * smoothstep(1., .6, vUv.y)); if (color.a < .004) discard;',
      { uBox: { value: new THREE.Vector3(26, 18, 26) }, uAmount: this.rainAmount });
    this.splash = field(Math.floor(quality.rain / 8), /* glsl */ `
      float age = fract(uTime * 1.7 + aSeed.w), turn = floor(uTime * 1.7 + aSeed.w);
      vec2 at = cameraPosition.xz + (vec2(hash12(aSeed.xy * 91. + turn), hash12(aSeed.zy * 57. - turn)) - .5) * 22.;
      float size = .05 + age * .15; world = vec3(at.x + position.x * size, heightAt(at) + .02 + (1. - abs(position.x * 2.)) * .0, at.y + position.y * size);
      vAlpha = (1. - age) * step(aSeed.x, uAmount) * (1. - .6 * canopyAt(at));`,
      'float d = length(vUv - .5) * 2.; color = vec4(uSkyColor + .1, smoothstep(.55, .85, d) * smoothstep(1., .9, d) * vAlpha * .55); if (color.a < .01) discard;',
      { uAmount: this.rainAmount });
    this.fireflies = field(140, /* glsl */ `${WRAP}
      vec2 at = mod(local.xz - center.xz, box.xz) - box.xz * .5 + center.xz; at += vec2(sin(uTime * .4 + aSeed.w * 30.), cos(uTime * .33 + aSeed.x * 40.)) * 1.6;
      vec3 p = vec3(at.x, heightAt(at) + .4 + aSeed.y * 2.2 + sin(uTime * .7 + aSeed.w * 20.) * .3, at.y);
      float blink = smoothstep(.45, 1., sin(uTime * (1.2 + aSeed.x) + aSeed.w * 50.)); vAlpha = blink * uNight * smoothstep(.1, .5, canopyAt(at));
      world = p + (cameraRight() * position.x + cameraUp() * position.y) * .22;`,
      'float d = length(vUv - .5) * 2.; color = vec4(vec3(.75, 1., .25) * (exp(-d * d * 9.) * .5 + smoothstep(.14, .0, d) * 3.), vAlpha * smoothstep(1., .6, d)); if (color.a < .01) discard;',
      { uBox: { value: new THREE.Vector3(38, 8, 38) }, uNight: this.night }, THREE.AdditiveBlending);
    this.leaves = field(70, /* glsl */ `${WRAP}
      vec3 p = local + vec3(uWind.x * (1. + uWind.z * 5.), -.75 - aSeed.w * .4, uWind.y * (1. + uWind.z * 5.)) * uTime; p = mod(p - center, box) - box * .5 + center;
      p.xz += vec2(sin(uTime * 1.6 + aSeed.w * 30.), cos(uTime * 1.3 + aSeed.x * 30.)) * .5; float spin = uTime * (1.5 + aSeed.x * 2.) + aSeed.w * 20.;
      vec3 u = vec3(cos(spin), sin(spin * .7) * .6, sin(spin)), v = normalize(cross(u, vec3(.3, 1., .2)));
      world = p + (u * position.x * .055 + v * position.y * .11); vAlpha = step(aSeed.w, uAmount) * smoothstep(.25, .6, canopyAt(p.xz)) * step(heightAt(p.xz), p.y);`,
      'vec2 q = vUv - .5; float leaf = smoothstep(.5, .44, abs(q.x) * 2. / max(.05, 1. - 4. * q.y * q.y) * .5); if (leaf * vAlpha < .5) discard; color = vec4(mix(vec3(.30, .22, .05), vec3(.16, .24, .05), vSeed.x) * (uSunColor * .7 + uSkyColor * .5), 1.);',
      { uBox: { value: new THREE.Vector3(30, 14, 30) }, uAmount: this.leafAmount });
    this.group.add(this.rain, this.splash, this.fireflies, this.leaves);
  }

  update(rain: number, night: number, wind: number): void {
    this.rainAmount.value = rain;
    this.night.value = night * (1 - rain);
    this.leafAmount.value = 0.3 + wind * 0.7;
    this.rain.visible = this.splash.visible = rain > 0.02;
    this.fireflies.visible = this.night.value > 0.05;
  }
}

/** Spray at the foot of the falls, or low ground fog around a point. */
export function createMistCloud(center: THREE.Vector3, count: number, spread: number, size: number, rise: number, opacity: number): THREE.Mesh {
  const mesh = field(count, /* glsl */ `
    float age = fract(uTime * uRise * .12 + aSeed.w); float a = aSeed.x * 6.283; float r = sqrt(aSeed.y) * uSpread * (.4 + age);
    vec3 p = uCenter + vec3(cos(a) * r, age * uRise * 5. + aSeed.z * .6, sin(a) * r) + vec3(uWind.x, 0., uWind.y) * age * 3.;
    float s = uSize * (.5 + age); world = p + (cameraRight() * position.x + cameraUp() * position.y) * s;
    vAlpha = sin(age * 3.1416) * uOpacity * smoothstep(1., 4., distance(p, cameraPosition));`,
    'float d = length(vUv - .5) * 2.; float n = fbm2(vUv * 3. + vSeed.xy * 20. + uTime * .1); color = vec4(uSkyColor * .75 + uSunColor * .3, smoothstep(1., .1, d) * vAlpha * smoothstep(.15, .7, n)); if (color.a < .004) discard;',
    { uCenter: { value: center }, uSpread: { value: spread }, uSize: { value: size }, uRise: { value: rise }, uOpacity: { value: opacity } });
  return mesh;
}

/** Campfire: flame cards, embers, smoke and a flickering light. */
export class Fire {
  readonly group = new THREE.Group();
  readonly light = new THREE.PointLight(0xff8a3a, 0, 16, 1.7);
  private readonly power = { value: 1 };

  constructor(position: THREE.Vector3, scale = 1) {
    const center = { value: position.clone() };
    const uniforms = { uCenter: center, uPower: this.power, uScale: { value: scale } };
    const flames = field(14, /* glsl */ `
      float age = fract(uTime * (1.1 + aSeed.x * .5) + aSeed.w); float a = aSeed.y * 6.283; vec3 p = uCenter + vec3(cos(a), 0., sin(a)) * .17 * uScale * (1. - age * .7);
      p += vec3(uWind.x, 0., uWind.y) * uWind.z * age * age * .5; p.y += (.08 + age * .72) * uScale * uPower; float s = (.46 - .30 * age) * uScale * (.5 + .5 * uPower);
      world = p + (cameraRight() * position.x + vec3(0., 1., 0.) * position.y * 1.7) * s; vAlpha = smoothstep(0., .12, age) * smoothstep(1., .4, age) * uPower;`,
      'vec2 q = vUv - vec2(.5, .3); q.x *= 1.4 + vUv.y * 1.6; float n = vnoise(vec2(vUv.x * 4. + vSeed.x * 40., vUv.y * 3. - uTime * 3.)); float body = smoothstep(.45, .05, length(q) + (n - .5) * .28); color = vec4(mix(vec3(1.6, .28, .03), vec3(3.2, 1.8, .55), body * body) * body, body * vAlpha); if (color.a < .01) discard;', uniforms, THREE.AdditiveBlending);
    const embers = field(26, /* glsl */ `
      float age = fract(uTime * (.28 + aSeed.x * .22) + aSeed.w); float a = aSeed.y * 6.283; vec3 p = uCenter + vec3(cos(a), 0., sin(a)) * .15 + vec3(sin(uTime * 2. + aSeed.w * 30.), 0., cos(uTime * 1.7 + aSeed.z * 30.)) * age * .35 + vec3(uWind.x, 0., uWind.y) * age * uWind.z * 2.5;
      p.y += age * 3.; world = p + (cameraRight() * position.x + cameraUp() * position.y) * .035; vAlpha = (1. - age) * uPower;`,
      'color = vec4(vec3(3., 1.1, .25), smoothstep(.5, .1, length(vUv - .5)) * vAlpha); if (color.a < .02) discard;', uniforms, THREE.AdditiveBlending);
    const smoke = field(12, /* glsl */ `
      float age = fract(uTime * .11 + aSeed.w); vec3 p = uCenter + vec3(uWind.x, 0., uWind.y) * age * (1. + uWind.z * 6.) + vec3(aSeed.x - .5, 0., aSeed.y - .5) * age * 1.4; p.y += .7 + age * 4.5;
      world = p + (cameraRight() * position.x + cameraUp() * position.y) * (.4 + age * 2.); vAlpha = sin(age * 3.14) * .13 * uPower;`,
      'float d = length(vUv - .5) * 2.; color = vec4(uSkyColor * .5 + vec3(.05), smoothstep(1., 0., d) * smoothstep(.2, .7, fbm2(vUv * 2.5 + vSeed.xy * 9. + uTime * .08)) * vAlpha); if (color.a < .004) discard;', uniforms);
    this.light.position.copy(position).y += 0.7;
    this.group.add(flames, embers, smoke, this.light);
  }

  update(time: number, power: number): void {
    this.power.value = power;
    this.light.intensity = power * (26 + Math.sin(time * 11) * 3 + Math.sin(time * 23.7) * 2.4 + Math.sin(time * 5.3) * 2);
  }

  dispose(): void {
    this.group.traverse((o) => { if (o instanceof THREE.Mesh) { o.geometry.dispose(); (o.material as THREE.Material).dispose(); } });
    this.group.removeFromParent();
    this.light.dispose();
  }
}
