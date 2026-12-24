import * as THREE from 'three';
import { Crowd } from './actors/crowd';
import { Audio } from './audio/audio';
import { Post, type Filter } from './core/post';
import { decodeSnapshot, encodeReport, type GameEvent, type Protocol, type Snapshot } from './core/protocol';
import { QUALITY, type Quality, type QualityName } from './core/quality';
import { G } from './core/shared';
import { CameraRig, type CameraMode } from './player/cameraRig';
import { Input, type Command } from './player/input';
import { Physics } from './player/physics';
import { Player } from './player/player';
import { createMistCloud, Fire, WeatherParticles } from './vfx/particles';
import { createGrass } from './world/grass';
import { drawMap } from './world/map';
import { Sky, type SkyState } from './world/sky';
import { Structures, type Placement } from './world/structures';
import { Terrain } from './world/terrain';
import { Vegetation } from './world/vegetation';
import { Water } from './world/water';
import { WorldData, type Region } from './world/worldData';

interface DotNet { invokeMethodAsync<T>(method: string, ...args: unknown[]): Promise<T> }
interface Settings { quality: QualityName; fov: number; sensitivity: number; invertY: boolean; master: number; music: number; effects: number; brightness: number; shake: boolean }
interface PhotoSettings { aperture: number; focus: number; exposure: number; filter: Filter; hour: number | null }
type Screen = 'menu' | 'play' | 'panel' | 'photo' | 'talk';

const STEP = 1 / 60;
const TICK = 0.1;

class Game {
  private readonly renderer: THREE.WebGLRenderer;
  private readonly scene = new THREE.Scene();
  private readonly sky = new Sky();
  private readonly audio = new Audio();
  private readonly quality: Quality;
  private readonly fires = new Map<string, { fire: Fire; position: THREE.Vector3; power: number; shown: number }>();
  private readonly clock = new THREE.Timer();
  private readonly pmrem: THREE.PMREMGenerator;
  private readonly glint: THREE.Sprite;
  private readonly ghost = new THREE.Group();
  private readonly observer: ResizeObserver;
  private post: Post | null = null;
  private world!: WorldData;
  private terrain!: Terrain;
  private vegetation!: Vegetation;
  private structures!: Structures;
  private water!: Water;
  private weather!: WeatherParticles;
  private physics!: Physics;
  private player!: Player;
  private rig!: CameraRig;
  private crowd!: Crowd;
  private input!: Input;
  private snapshot: Snapshot | null = null;
  private screen: Screen = 'menu';
  private photo: PhotoSettings = { aperture: 0, focus: 6, exposure: 1, filter: 'natural', hour: null };
  private protocol!: Protocol;
  private accumulator = 0;
  private sinceTick = 0;
  private ticking = false;
  private running = true;
  private time = 0;
  private scale = 1;
  private frameAverage = 16;
  private frames = 0;
  private readonly shownSky: SkyState = { hour: 6.4, cloud: 0.35, rain: 0, fog: 0.45, surge: 0, wind: 0.25 };
  private shownWet = 0;
  private fear = 0;
  private capture: ((image: Promise<Blob | null>) => void) | null = null;

  constructor(private readonly host: HTMLElement, private readonly dotnet: DotNet, private settings: Settings) {
    this.quality = QUALITY[settings.quality];
    this.renderer = new THREE.WebGLRenderer({ antialias: !this.quality.post, powerPreference: 'high-performance', stencil: false });
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;
    this.renderer.toneMapping = this.quality.post ? THREE.NoToneMapping : THREE.CustomToneMapping;
    this.renderer.info.autoReset = false;
    host.append(this.renderer.domElement);
    this.pmrem = new THREE.PMREMGenerator(this.renderer);
    this.sky.configureShadows(this.quality.shadowSize, this.quality.shadowRange);
    this.scene.fog = this.sky.fog;
    this.scene.add(this.sky.dome, this.sky.light, this.sky.light.target, this.sky.ambient);
    this.glint = createGlint();
    this.scene.add(this.glint, this.ghost);
    this.observer = new ResizeObserver(() => this.resize());
  }

  async load(regionJson: string, protocolJson: string, heights: Uint8Array, splat: Uint8Array, plants: Uint8Array, river: Uint8Array): Promise<void> {
    const region = JSON.parse(regionJson) as Region & { structures: Placement[] };
    this.protocol = JSON.parse(protocolJson) as Protocol;
    const progress = (value: number) => void this.dotnet.invokeMethodAsync('OnLoadProgress', value);
    this.world = new WorldData(region, heights, splat, plants, river);
    progress(0.15);
    this.terrain = await Terrain.create(this.world, this.quality);
    progress(0.4);
    [this.vegetation, this.structures] = await Promise.all([Vegetation.create(this.world, this.quality, this.renderer), Structures.create(this.world, region.structures, this.quality)]);
    progress(0.65);
    this.water = new Water(this.world, this.sky.fog);
    this.weather = new WeatherParticles(this.quality);
    this.physics = await Physics.create(this.world, this.vegetation, this.structures.colliders);
    this.player = new Player(this.physics, this.world, this.structures, this.scene);
    this.player.onStep = (surface) => this.audio.play(surface === 'water' ? `splash${1 + Math.floor(Math.random() * 2)}` : `step${1 + Math.floor(Math.random() * 3)}`, undefined, surface === 'water' ? 0.4 : 0.22, 0.88 + Math.random() * 0.25);
    this.rig = new CameraRig(this.world);
    this.crowd = new Crowd(this.protocol, this.structures, this.quality.characterLod);
    this.scene.add(this.terrain.group, this.vegetation.group, this.structures.group, createGrass(this.quality), this.water.group, this.weather.group, this.crowd.group);
    this.scene.add(createMistCloud(this.water.fallBase, 26, 6, 7, 1.4, 0.3));
    if (this.quality.post) this.post = new Post(this.renderer, this.scene, this.rig.camera, this.quality);
    this.input = new Input(this.renderer.domElement, (command, pressed) => this.command(command, pressed));
    this.applySettings(this.settings);
    progress(0.8);
    await this.audio.load();
    this.observer.observe(this.host);
    this.resize();
    // Compile and upload everything now; a hitch behind the loading screen is better than one on the trail.
    this.sky.update(this.shownSky, this.rig.camera.position, 0);
    this.terrain.update(this.rig.camera);
    await this.renderer.compileAsync(this.scene, this.rig.camera);
    progress(1);
    this.renderer.setAnimationLoop((now) => this.frame(now));
  }

  async start(character: string, x: number, y: number, z: number, yaw: number): Promise<void> {
    await this.player.setCharacter(character);
    this.player.teleport(x, y, z, yaw);
    this.rig.yaw = yaw;
    this.rig.pitch = -0.1;
    this.sinceTick = TICK;
  }

  /** Forget the running session: props, fires and actors come back from the next session's events. */
  reset(): void {
    this.snapshot = null;
    this.crowd.apply([]);
    for (const { fire } of this.fires.values()) fire.dispose();
    this.fires.clear();
    this.ghost.clear();
    this.glint.visible = false;
  }

  setScreen(screen: Screen, x = 0, y = 0, z = 0): void {
    this.screen = screen;
    const camera: Record<Screen, CameraMode> = { menu: 'menu', play: 'follow', panel: 'follow', photo: 'photo', talk: 'talk' };
    this.rig.setMode(camera[screen], this.player, new THREE.Vector3(x, y, z));
    this.input.setEnabled(screen === 'play' || screen === 'photo');
    if (this.player.actor) this.player.actor.root.visible = screen !== 'menu';
    this.audio.resume();
    this.post?.photo(screen === 'photo', this.photo.focus, this.photo.aperture, screen === 'photo' ? this.photo.filter : 'natural');
  }

  /** Release the pointer while keeping the current camera, so photo settings can be clicked. */
  setInput(enabled: boolean): void {
    this.input.setEnabled(enabled);
  }

  setPhoto(photo: PhotoSettings): void {
    this.photo = photo;
    this.post?.photo(true, photo.focus, photo.aperture, photo.filter);
  }

  applySettings(settings: Settings): void {
    this.settings = settings;
    this.input.sensitivity = settings.sensitivity;
    this.input.invertY = settings.invertY;
    this.rig.baseFov = settings.fov;
    this.audio.setVolumes(settings.master, settings.music, settings.effects);
  }

  sound(name: string, volume: number): void {
    this.audio.play(name, undefined, volume);
  }

  /** Take the picture, and describe what is in frame so C# can score it. */
  async shoot(): Promise<{ image: Uint8Array; subjects: string; x: number; y: number; z: number; yaw: number; pitch: number; fov: number }> {
    const { camera } = this.rig;
    const image = new Promise<Blob | null>((resolve, reject) => { this.capture = (blob) => void blob.then(resolve, reject); });
    const subjects = this.framedSubjects();
    this.audio.play('shutter', undefined, 0.7);
    const blob = await image;
    return { image: blob ? new Uint8Array(await blob.arrayBuffer()) : new Uint8Array(), subjects: JSON.stringify(subjects), x: camera.position.x, y: camera.position.y, z: camera.position.z, yaw: this.rig.yaw, pitch: this.rig.pitch, fov: camera.fov };
  }

  map(canvas: HTMLCanvasElement): void {
    drawMap(canvas, this.world);
  }

  stats(): { fps: number; calls: number; triangles: number; scale: number } {
    const { calls, triangles } = this.renderer.info.render;
    return { fps: 1000 / this.frameAverage, calls, triangles, scale: this.scale };
  }

  dispose(): void {
    this.running = false;
    this.renderer.setAnimationLoop(null);
    this.observer.disconnect();
    this.input.dispose();
    this.audio.dispose();
    this.post?.dispose();
    this.physics.dispose();
    this.pmrem.dispose();
    this.renderer.dispose();
    this.renderer.domElement.remove();
  }

  /** Test hook: place the camera and player without playing there. */
  debugView(x: number, z: number, yaw: number, pitch: number, height = 0): void {
    this.player.teleport(x, this.world.height(x, z) + height, z, yaw);
    this.rig.yaw = yaw;
    this.rig.pitch = pitch;
  }

  private command(command: Command, pressed: boolean): void {
    this.audio.resume();
    if (pressed && this.screen === 'play') {
      if (command === 'jump') this.player.jump();
      if (command === 'view') this.player.firstPerson = !this.player.firstPerson;
      if (command === 'lamp') {
        this.player.lamp = !this.player.lamp;
        this.audio.play('confirm', undefined, 0.2);
      }
    }
    void this.dotnet.invokeMethodAsync('OnCommand', command, pressed);
  }

  private frame(now: number): void {
    if (!this.running) return;
    this.clock.update(now);
    const raw = this.clock.getDelta(), dt = Math.min(raw, 0.1);
    this.time += dt;
    G.uTime.value = this.time;
    this.adaptResolution(raw * 1000);
    this.input.poll();

    const playing = this.screen === 'play';
    if (this.screen !== 'menu' && this.player.actor) {
      this.accumulator = Math.min(this.accumulator + dt, STEP * 6);
      while (this.accumulator >= STEP) {
        if (playing) this.player.step(STEP, this.input, this.rig.yaw);
        this.accumulator -= STEP;
      }
      this.sinceTick += dt;
      if (this.sinceTick >= TICK && !this.ticking) void this.tick();
    }
    const alpha = playing ? this.accumulator / STEP : 1;
    const shown = this.player.actor ? this.player.render(dt, alpha, this.rig.camera, this.rig.yaw, this.quality.characterLod) : this.player.position;
    if (this.screen === 'photo' && this.player.actor) this.player.actor.root.visible = false;
    const focusPoint = shown.clone();
    this.rig.update(dt, this.input, this.player, focusPoint, this.physics, this.time);
    if (!this.settings.shake) this.rig.shake = 0;
    this.environment(dt, this.screen === 'menu' ? this.rig.camera.position : focusPoint);
    this.crowd.update(dt, this.rig.camera, focusPoint, this.screen === 'play' || this.screen === 'photo');
    this.terrain.update(this.rig.camera);
    this.vegetation.update(this.rig.camera);
    this.audio.listen(this.rig.camera);
    this.compass();

    this.renderer.info.reset();
    if (this.post) this.post.composer.render(dt);
    else this.renderer.render(this.scene, this.rig.camera);
    if (this.capture) {
      const done = this.capture;
      this.capture = null;
      done(this.grab());
    }
  }

  private async tick(): Promise<void> {
    this.ticking = true;
    const elapsed = Math.min(this.sinceTick, 0.5);
    this.sinceTick = 0;
    try {
      const bytes = await this.dotnet.invokeMethodAsync<Uint8Array | null>('Tick', encodeReport(this.player.report(elapsed, this.rig.yaw, this.rig.pitch)));
      if (bytes && bytes.length && this.screen !== 'menu') this.apply(decodeSnapshot(bytes));
    } finally {
      this.ticking = false;
    }
  }

  private apply(snapshot: Snapshot): void {
    if (!this.snapshot) Object.assign(this.shownSky, snapshot.sky);
    this.snapshot = snapshot;
    this.player.speedFactor = snapshot.speedFactor;
    this.player.canSprint = snapshot.canSprint;
    this.player.canClimb = snapshot.canClimb;
    this.player.heldClip = snapshot.playerClip < 0 ? '' : this.protocol.clips[snapshot.playerClip];
    this.crowd.apply(snapshot.entities);
    snapshot.events.forEach((event) => this.handle(event));
  }

  private handle(event: GameEvent): void {
    switch (event.type) {
      case 'prop': this.physics.setProp(event.id, this.structures.setProp(event.id, event.model, event.x, event.y, event.z, event.yaw)); break;
      case 'removeProp':
        this.structures.removeProp(event.id);
        this.physics.removeProp(event.id);
        break;
      case 'fire': {
        const existing = this.fires.get(event.id);
        if (existing) existing.power = event.power;
        else if (event.power > 0) {
          const position = new THREE.Vector3(event.x, event.y, event.z), fire = new Fire(position);
          this.scene.add(fire.group);
          this.fires.set(event.id, { fire, position, power: event.power, shown: 0 });
        }
        break;
      }
      case 'sound': this.audio.play(event.name, event.x === undefined ? undefined : new THREE.Vector3(event.x, event.y, event.z), event.volume ?? 1); break;
      case 'thunder':
        this.sky.flash = Math.max(0.35, 1.2 - event.distance / 3000);
        setTimeout(() => this.audio.play('thunder', undefined, Math.max(0.25, 1 - event.distance / 3500), 0.85 + Math.random() * 0.3), (event.distance / 343) * 1000);
        break;
      case 'teleport':
        this.player.teleport(event.x, event.y, event.z, event.yaw);
        this.rig.yaw = event.yaw;
        break;
      case 'shake': this.rig.shake = Math.max(this.rig.shake, event.amount); break;
      case 'light': this.player.lamp = event.on; break;
      case 'focus':
        this.glint.visible = event.on;
        this.glint.position.set(event.x, event.y, event.z);
        break;
      case 'ghostFrame': this.showGhost(event); break;
    }
  }

  private environment(dt: number, focus: THREE.Vector3): void {
    const target = this.screen === 'menu' ? { hour: 6.3, cloud: 0.42, rain: 0, fog: 0.5, surge: 0, wind: 0.25 } : (this.snapshot?.sky ?? this.shownSky);
    const s = this.shownSky, k = 1 - Math.exp(-3 * dt);
    let hours = target.hour - s.hour;
    if (hours < -12) hours += 24;
    if (hours > 12) hours -= 24;
    // Sleeping skips hours: sweep the sky through them rather than cutting.
    s.hour = (s.hour + THREE.MathUtils.clamp(hours, -dt * 5, Math.abs(hours) < 0.05 ? hours : dt * 5) + 24) % 24;
    for (const key of ['cloud', 'rain', 'fog', 'surge', 'wind'] as const) s[key] += (target[key] - s[key]) * k;
    const sky = this.screen === 'photo' && this.photo.hour !== null ? { ...s, hour: this.photo.hour } : s;
    this.shownWet += ((this.screen === 'menu' ? 0.15 : (this.snapshot?.wetness ?? 0)) - this.shownWet) * k;
    G.uWet.value = this.shownWet;
    G.uWind.value.z = s.wind;
    G.uPlayer.value.copy(focus);
    this.sky.update(sky, focus, dt);
    if (this.quality.environmentMap) this.sky.bakeEnvironment(this.pmrem, this.scene, sky);
    this.water.update(s.rain);
    this.weather.update(s.rain, this.sky.night, s.wind);

    let fireLevel = 0;
    for (const [id, entry] of this.fires) {
      entry.shown += (entry.power - entry.shown) * (1 - Math.exp(-1.5 * dt));
      entry.fire.update(this.time, entry.shown);
      fireLevel = Math.max(fireLevel, entry.shown * THREE.MathUtils.clamp(1.2 - entry.position.distanceTo(focus) / 14, 0, 1));
      if (entry.power === 0 && entry.shown < 0.01) {
        entry.fire.dispose();
        this.fires.delete(id);
      }
    }

    const tension = this.screen === 'menu' ? 0 : (this.snapshot?.tension ?? 0);
    this.fear += ((this.screen === 'menu' ? 0 : (this.snapshot?.fear ?? 0)) - this.fear) * k;
    // Eyes adapt: nights are readable but still dark.
    const exposure = (1.35 + this.sky.night * 0.9) * this.settings.brightness * (this.screen === 'photo' ? this.photo.exposure : 1);
    if (this.post) {
      this.post.set('uExposure', 1);
      this.post.set('uFear', this.fear);
      this.post.set('uTime', this.time);
    }
    this.renderer.toneMappingExposure = exposure;
    this.audio.update({
      sky: s, night: this.sky.night, tension, fear: this.fear, canopy: this.canopyAt(focus), river: this.nearRiver(focus),
      falls: THREE.MathUtils.clamp(1.15 - focus.distanceTo(this.water.fallBase) / 95, 0, 1) ** 2, fire: fireLevel,
      village: this.screen === 'menu' ? 0 : THREE.MathUtils.clamp(1.4 - Math.hypot(focus.x + 620, focus.z - 700) / 110, 0, 1), menu: this.screen === 'menu',
    });
    if (this.glint.visible) this.glint.material.opacity = 0.45 + 0.3 * Math.sin(this.time * 3);
  }

  private canopyAt(p: THREE.Vector3): number {
    const { data, width } = (G.uCanopy.value as THREE.DataTexture).image, at = (v: number) => THREE.MathUtils.clamp(Math.floor((v / this.world.size + 0.5) * width), 0, width - 1);
    return (data as Uint8Array)[at(p.z) * width + at(p.x)] / 255;
  }

  private nearRiver(p: THREE.Vector3): number {
    let best = 1e9;
    for (const r of this.world.river) best = Math.min(best, (r.x - p.x) ** 2 + (r.z - p.z) ** 2);
    return THREE.MathUtils.clamp(1.1 - Math.sqrt(best) / 42, 0, 1);
  }

  /** The compass must turn with the camera every frame, so it bypasses Blazor and moves one transform. */
  private compass(): void {
    const strip = document.getElementById('compass-strip');
    if (!strip) return;
    const degrees = ((180 - (this.rig.yaw * 180) / Math.PI) % 360 + 360) % 360;
    strip.style.transform = `translate3d(${(-degrees * 3).toFixed(1)}px,0,0)`;
  }

  private framedSubjects(): object[] {
    const { camera } = this.rig, result: object[] = [], center = new THREE.Vector3(), projected = new THREE.Vector3(), top = new THREE.Vector3();
    for (const subject of this.crowd.subjects()) {
      center.copy(subject.position).y += subject.height * 0.5;
      projected.copy(center).project(camera);
      const distance = center.distanceTo(camera.position);
      if (projected.z > 1 || Math.abs(projected.x) > 1.05 || Math.abs(projected.y) > 1.05 || distance > 140) continue;
      const direction = center.clone().sub(camera.position).normalize();
      if (this.physics.cast(camera.position, direction, distance) < distance - subject.height) continue;
      const size = Math.abs(top.copy(center).setY(center.y + subject.height * 0.5).project(camera).y - projected.y);
      const toCamera = Math.atan2(camera.position.x - center.x, camera.position.z - center.z);
      result.push({ id: subject.id, model: subject.model, x: projected.x, y: projected.y, size, distance, facing: Math.cos(toCamera - subject.yaw) });
    }
    return result;
  }

  private grab(): Promise<Blob | null> {
    const source = this.renderer.domElement, canvas = new OffscreenCanvas(960, 540), context = canvas.getContext('2d')!;
    const ratio = Math.min(source.width / 960, source.height / 540), w = 960 * ratio, h = 540 * ratio;
    context.drawImage(source, (source.width - w) / 2, (source.height - h) / 2, w, h, 0, 0, 960, 540);
    return canvas.convertToBlob({ type: 'image/jpeg', quality: 0.86 });
  }

  /** Echo photo marker: where the lost photographer stood, shown as a faint tripod and frame. */
  private showGhost(event: Extract<GameEvent, { type: 'ghostFrame' }>): void {
    this.ghost.clear();
    if (!event.on) return;
    const tripod = this.structures.instance('tripod');
    const material = new THREE.MeshBasicMaterial({ color: 0x9fd0ff, transparent: true, opacity: 0.35, depthWrite: false });
    tripod.traverse((node) => { if (node instanceof THREE.Mesh) { node.material = material; node.castShadow = false; } });
    tripod.position.set(event.x, event.y, event.z);
    tripod.rotation.y = event.yaw;
    this.ghost.add(tripod);
  }

  /** Hold frame rate by lowering resolution before the player notices a stutter. */
  private adaptResolution(ms: number): void {
    if (ms > 250) return;
    this.frameAverage += (ms - this.frameAverage) * 0.05;
    if (++this.frames % 45) return;
    const slow = this.frameAverage > 36, fast = this.frameAverage < 20;
    const next = THREE.MathUtils.clamp(this.scale + (slow ? -0.08 : fast ? 0.04 : 0), 0.6, 1);
    if (Math.abs(next - this.scale) > 0.01) {
      this.scale = next;
      this.resize();
    }
  }

  private resize(): void {
    const width = Math.max(1, this.host.clientWidth), height = Math.max(1, this.host.clientHeight);
    const ratio = Math.min(this.quality.pixelRatio, Math.max(this.quality.pixelRatio >= 1 ? 1 : this.quality.pixelRatio, window.devicePixelRatio)) * this.scale;
    this.renderer.setPixelRatio(ratio);
    this.renderer.setSize(width, height);
    this.post?.composer.setSize(width, height);
    this.rig.camera.aspect = width / height;
    this.rig.camera.updateProjectionMatrix();
  }
}

function createGlint(): THREE.Sprite {
  const canvas = new OffscreenCanvas(64, 64), context = canvas.getContext('2d')!;
  const gradient = context.createRadialGradient(32, 32, 0, 32, 32, 32);
  gradient.addColorStop(0, 'rgba(255,236,170,1)');
  gradient.addColorStop(0.25, 'rgba(238,184,74,.55)');
  gradient.addColorStop(1, 'rgba(238,184,74,0)');
  context.fillStyle = gradient;
  context.fillRect(0, 0, 64, 64);
  const sprite = new THREE.Sprite(new THREE.SpriteMaterial({ map: new THREE.CanvasTexture(canvas), transparent: true, depthTest: false, blending: THREE.AdditiveBlending, fog: false }));
  sprite.scale.setScalar(0.28);
  sprite.visible = false;
  sprite.renderOrder = 50;
  return sprite;
}

// Without post-processing the same grade as post.ts runs inside every material: no extra pass, close to the same look.
THREE.ShaderChunk.tonemapping_pars_fragment = THREE.ShaderChunk.tonemapping_pars_fragment.replace('vec3 CustomToneMapping( vec3 color ) { return color; }', /* glsl */ `vec3 CustomToneMapping( vec3 color ) {
  vec3 c = AgXToneMapping(color); c = mix(c, c * c * (3. - 2. * c), .62); float luma = dot(c, vec3(.2126, .7152, .0722));
  c *= mix(vec3(1.), vec3(.94, .99, 1.07), 1. - smoothstep(0., .35, luma)); return clamp(mix(vec3(luma), c, 1.24), 0., 1.); }`);

let game: Game | null = null;
const current = (): Game => { if (!game) throw new Error('The renderer has not been created.'); return game; };

// The surface C# calls through GameBridge. Everything else in this bundle is private.
export function create(host: HTMLElement, dotnet: DotNet, settings: Settings): void { game?.dispose(); game = new Game(host, dotnet, settings); (globalThis as { iwh?: Game }).iwh = game; }
export const load = (...args: Parameters<Game['load']>) => current().load(...args);
export const start = (...args: Parameters<Game['start']>) => current().start(...args);
export const reset = () => current().reset();
export const setScreen = (...args: Parameters<Game['setScreen']>) => current().setScreen(...args);
export const setInput = (enabled: boolean) => current().setInput(enabled);
export const setPhoto = (photo: PhotoSettings) => current().setPhoto(photo);
export const applySettings = (settings: Settings) => current().applySettings(settings);
export const sound = (name: string, volume: number) => current().sound(name, volume);
export const shoot = () => current().shoot();
export const map = (canvas: HTMLCanvasElement) => current().map(canvas);
export const stats = () => current().stats();
export { recommendQuality } from './core/quality';
export function dispose(): void { game?.dispose(); game = null; }
