import * as THREE from 'three';
import { G, HEIGHT_PARS, SHARED_PARS } from '../core/shared';
import type { WorldData } from './worldData';

const MIST = /* glsl */ `
vec4 mistAt(vec3 world){
  vec3 ray = world - cameraPosition; float d = max(length(ray), .001); vec3 dir = ray / d;
  float b = uMist.y, start = exp(-b * clamp(cameraPosition.y - uMist.x, -30., 900.)), k = dir.y * b * d;
  float layer = uMist.z * start * d * (abs(k) < .001 ? 1. : (1. - exp(-k)) / k);
  return vec4(fogColor + uSunColor * pow(max(dot(dir, uSunDir), 0.), 6.) * .22, 1. - exp(-min(layer + fogDensity * d, 12.)));
}`;

const VERTEX = /* glsl */ `
attribute vec2 aFlow; attribute float aEdge; varying vec3 vWorld; varying vec2 vFlow; varying float vEdge;
void main(){ vWorld = (modelMatrix * vec4(position, 1.)).xyz; vFlow = aFlow; vEdge = aEdge; gl_Position = projectionMatrix * viewMatrix * vec4(vWorld, 1.); }`;

const FRAGMENT = /* glsl */ `
#ifndef saturate
#define saturate(v) clamp(v, 0., 1.)
#endif
uniform vec3 fogColor; uniform float fogDensity; uniform float uRain; uniform vec3 uShallow, uDeep;
varying vec3 vWorld; varying vec2 vFlow; varying float vEdge;
${SHARED_PARS}${HEIGHT_PARS}${MIST}
vec2 slopeOf(vec2 p){ float e = .09; float c = fbm2(p); return vec2(fbm2(p + vec2(e, 0.)) - c, fbm2(p + vec2(0., e)) - c) / e; }
void main(){
  float depth = vWorld.y - heightAt(vWorld.xz);
  if (depth < -.12) discard;
  float speed = length(vFlow); vec3 view = normalize(cameraPosition - vWorld); float dist = distance(cameraPosition, vWorld);
  // Two copies of the pattern slide along the flow and swap while invisible, so it never stretches.
  float t0 = fract(uTime * .22), t1 = fract(uTime * .22 + .5), mixT = abs(t0 * 2. - 1.);
  vec2 p = vWorld.xz * (speed > .1 ? .75 : .42); vec2 drift = uWind.xy * uTime * .10;
  vec2 slope = mix(slopeOf(p - vFlow * t0 * 3.2 + drift), slopeOf(p - vFlow * t1 * 3.2 + drift + 17.), mixT) * (.32 + speed * .34 + uWind.z * .25);
  slope += slopeOf(vWorld.xz * 2.3 - vFlow * uTime * .7 + drift * 2.) * .10;
  if (uRain > .02 && dist < 45.) {
    vec2 cell = floor(vWorld.xz * 2.6), f = fract(vWorld.xz * 2.6) - .5; float h = hash12(cell + floor(uTime * 1.6 + hash12(cell) * 9.)), age = fract(uTime * 1.6 + hash12(cell) * 9.);
    float ring = sin((length(f) - age * .5) * 42.) * smoothstep(.09, 0., abs(length(f) - age * .5)) * (1. - age) * step(h, uRain * .9);
    slope += normalize(f + .001) * ring * .55;
  }
  slope *= 1. - smoothstep(30., 260., dist) * .75;
  vec3 n = normalize(vec3(-slope.x, 1., -slope.y));
  float fresnel = .02 + .98 * pow(1. - saturate(dot(n, view)), 5.);
  vec3 r = reflect(-view, n); r.y = abs(r.y);
  vec3 sky = mix(fogColor, uSkyColor, saturate(r.y * 2.2));
  // The forested shore, mirrored: dark and broken up near the horizon line.
  float bank = smoothstep(.34, .04, r.y - .10 * vnoise(vWorld.xz * .05 + r.xz * 6.)) * smoothstep(300., 30., dist);
  sky = mix(sky, sky * vec3(.16, .22, .17), bank * .8);
  float canopy = canopyAt(vWorld.xz);
  vec3 light = uSunColor * .9 + uSkyColor * .55;
  float murk = 1. - exp(-max(depth, 0.) * .62);
  vec3 body = mix(uShallow, uDeep, murk) * light * mix(1., .5, canopy);
  vec3 h = normalize(uSunDir + view);
  float glint = pow(saturate(dot(n, h)), 380.) * 9. + pow(saturate(dot(n, h)), 60.) * .25;
  float churn = fbm2(vWorld.xz * 2.6 - vFlow * uTime * 1.6);
  float foam = smoothstep(.42, .0, depth + churn * .32 - .12) * .55 + smoothstep(1.1, 2.6, speed) * smoothstep(.42, .72, churn) * .95 + smoothstep(.82, 1., vEdge) * smoothstep(.45, .7, churn) * .35 * step(.1, speed);
  vec3 color = mix(body, sky, fresnel) + uSunColor * glint * (1. - canopy * .8);
  color = mix(color, vec3(.82, .88, .9) * light * .75, saturate(foam) * .85);
  float alpha = saturate(max(mix(.25, .97, murk), fresnel) + foam) * smoothstep(-.02, .10, depth);
  vec4 mist = mistAt(vWorld);
  gl_FragColor = vec4(mix(color, mist.rgb, mist.a), alpha);
  #include <tonemapping_fragment>
  #include <colorspace_fragment>
}`;

const FALL_FRAGMENT = /* glsl */ `
#ifndef saturate
#define saturate(v) clamp(v, 0., 1.)
#endif
uniform vec3 fogColor; uniform float fogDensity; varying vec3 vWorld; varying vec2 vFlow; varying float vEdge;
${SHARED_PARS}${MIST}
void main(){
  float along = vFlow.y, side = vFlow.x;
  float fall = along * 7. - uTime * (2.6 + vEdge * .8);
  float strands = vnoise(vec2(side * 26. + vnoise(vec2(side * 7., fall * .4)) * 2., fall * .9)) * .6 + vnoise(vec2(side * 60., fall * 2.2)) * .4;
  float body = smoothstep(.22, .75, strands + .28 * (1. - abs(side * 2. - 1.)) + along * .12);
  float edge = smoothstep(0., .16, side) * smoothstep(1., .84, side);
  vec3 light = uSunColor * .8 + uSkyColor * .7;
  vec3 color = mix(vec3(.28, .38, .40), vec3(.92, .96, .98), body) * light * .85;
  vec4 mist = mistAt(vWorld);
  gl_FragColor = vec4(mix(color, mist.rgb, mist.a), saturate(edge * (.45 + body * .7)) * smoothstep(1.02, .93, along));
  #include <tonemapping_fragment>
  #include <colorspace_fragment>
}`;

export class Water {
  readonly group = new THREE.Group();
  /** Foot of the waterfall, for spray and sound. */
  readonly fallBase = new THREE.Vector3();
  readonly fallTop = new THREE.Vector3();
  private readonly rain = { value: 0 };

  constructor(private readonly world: WorldData, fog: THREE.FogExp2) {
    const uniforms = { ...G, uRain: this.rain, fogColor: { value: fog.color }, fogDensity: { value: 0 }, uShallow: { value: new THREE.Color(0.13, 0.16, 0.09) }, uDeep: { value: new THREE.Color(0.008, 0.032, 0.036) } };
    const material = new THREE.ShaderMaterial({ uniforms, vertexShader: VERTEX, fragmentShader: FRAGMENT, transparent: true, depthWrite: false });
    material.onBeforeRender = () => { uniforms.fogDensity.value = fog.density; };
    this.group.add(this.lake(material), ...this.river(material));
    const fall = this.waterfall(new THREE.ShaderMaterial({ uniforms, vertexShader: VERTEX, fragmentShader: FALL_FRAGMENT, transparent: true, depthWrite: false, side: THREE.DoubleSide }));
    if (fall) this.group.add(fall);
    this.group.traverse((o) => { o.renderOrder = 20; });
  }

  update(rain: number): void {
    this.rain.value = rain;
  }

  private lake(material: THREE.Material): THREE.Mesh {
    const { lake } = this.world.region;
    const geometry = new THREE.CircleGeometry(lake.radius * 1.32, 64).rotateX(-Math.PI / 2);
    const count = geometry.attributes.position.count;
    geometry.setAttribute('aFlow', new THREE.BufferAttribute(new Float32Array(count * 2), 2));
    geometry.setAttribute('aEdge', new THREE.BufferAttribute(new Float32Array(count), 1));
    const mesh = new THREE.Mesh(geometry, material);
    mesh.position.set(lake.x, lake.level, lake.z);
    return mesh;
  }

  /** One ribbon upstream and one downstream of the lake, skipping the waterfall drop. */
  private river(material: THREE.Material): THREE.Mesh[] {
    const { lake } = this.world.region, points = this.world.river, meshes: THREE.Mesh[] = [];
    let run: number[] = [];
    const flush = () => {
      if (run.length > 1) meshes.push(new THREE.Mesh(this.ribbon(run), material));
      run = [];
    };
    points.forEach((p, i) => {
      const inLake = Math.hypot(p.x - lake.x, p.z - lake.z) < lake.radius * 0.9;
      const steep = i > 0 && (points[i - 1].y - p.y) / Math.max(0.1, Math.hypot(p.x - points[i - 1].x, p.z - points[i - 1].z)) > 0.8;
      if (inLake || steep) flush();
      if (!inLake) run.push(i);
    });
    flush();
    return meshes;
  }

  private ribbon(run: number[]): THREE.BufferGeometry {
    const points = this.world.river, position: number[] = [], flow: number[] = [], edge: number[] = [], index: number[] = [];
    const across = 6;
    run.forEach((i, row) => {
      const p = points[i], a = points[Math.max(run[0], i - 1)], b = points[Math.min(run[run.length - 1], i + 1)];
      const dx = b.x - a.x, dz = b.z - a.z, length = Math.hypot(dx, dz) || 1;
      const speed = 0.7 + Math.min(3, ((a.y - b.y) / length) * 9);
      for (let k = 0; k <= across; k++) {
        const s = (k / across) * 2 - 1, w = p.width * 0.78;
        position.push(p.x - (dz / length) * s * w, p.y - 0.03, p.z + (dx / length) * s * w);
        flow.push((dx / length) * speed, (dz / length) * speed);
        edge.push(Math.abs(s) / 0.78);
        if (row && k) {
          const c = row * (across + 1) + k;
          index.push(c - 1, c, c - across - 2, c, c - across - 1, c - across - 2);
        }
      }
    });
    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.Float32BufferAttribute(position, 3));
    geometry.setAttribute('aFlow', new THREE.Float32BufferAttribute(flow, 2));
    geometry.setAttribute('aEdge', new THREE.Float32BufferAttribute(edge, 1));
    geometry.setIndex(index);
    geometry.computeVertexNormals();
    // Rows can wind either way depending on flow direction; make every ribbon face up.
    if (geometry.attributes.normal.getY(0) < 0) geometry.setIndex(index.map((_, i) => index[i - (i % 3) + 2 - (i % 3)]));
    return geometry;
  }

  private waterfall(material: THREE.Material): THREE.Mesh | null {
    const points = this.world.river;
    let first = -1, last = -1;
    for (let i = 1; i < points.length; i++) {
      const drop = points[i - 1].y - points[i].y, run = Math.hypot(points[i].x - points[i - 1].x, points[i].z - points[i - 1].z);
      if (drop / Math.max(run, 0.1) > 0.8) {
        if (first < 0) first = i - 1;
        last = i;
      }
    }
    if (first < 0) return null;
    const top = points[first], foot = points[last];
    this.fallTop.set(top.x, top.y, top.z);
    this.fallBase.set(foot.x, foot.y, foot.z);
    const dir = new THREE.Vector2(foot.x - top.x, foot.z - top.z).normalize(), rows = 20, columns = 8, reach = Math.hypot(foot.x - top.x, foot.z - top.z);
    const position: number[] = [], flow: number[] = [], edge: number[] = [], index: number[] = [];
    for (let layer = 0; layer < 2; layer++) {
      const base = position.length / 3;
      for (let r = 0; r <= rows; r++) {
        const t = r / rows, out = reach * (0.25 + 0.8 * Math.sqrt(t)) + layer * 0.7, y = top.y + 0.1 - (top.y - foot.y) * t;
        for (let c = 0; c <= columns; c++) {
          const s = c / columns - 0.5, w = top.width * (0.85 + 0.45 * t) * (1 - layer * 0.35);
          position.push(top.x + dir.x * out - dir.y * s * w, y, top.z + dir.y * out + dir.x * s * w);
          flow.push(c / columns, t);
          edge.push(layer);
          if (r && c) {
            const i = base + r * (columns + 1) + c;
            index.push(i - columns - 2, i - columns - 1, i, i - columns - 2, i, i - 1);
          }
        }
      }
    }
    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.Float32BufferAttribute(position, 3));
    geometry.setAttribute('aFlow', new THREE.Float32BufferAttribute(flow, 2));
    geometry.setAttribute('aEdge', new THREE.Float32BufferAttribute(edge, 1));
    geometry.setIndex(index);
    return new THREE.Mesh(geometry, material);
  }
}
