import * as THREE from 'three';
import { assetUrl } from '../core/assets';
import type { SkyState } from '../world/sky';

/** Loops carry a little extra signal at both ends, so any window of the true length loops without a click. */
const LOOPS = { wind: 8, rain: 8, river: 6, falls: 6, birds: 24, insects: 16, night: 24, fire: 6, fog: 20, heartbeat: 2.4, calm: 48, tension: 32, chase: 16, village: 32, theme: 64 } as const;
const PADDING = 0.25;
type Loop = keyof typeof LOOPS;
const ONE_SHOTS = ['step1', 'step2', 'step3', 'splash1', 'splash2', 'thunder', 'shutter', 'whistle', 'gong', 'pickup', 'page', 'confirm', 'laugh', 'growl', 'gibbon', 'eagle', 'kijang', 'cast', 'reel', 'bite', 'sizzle', 'build', 'success', 'fail', 'whisper'] as const;

interface Channel { gain: GainNode; pan?: PannerNode; target: number }

export interface AudioState { sky: SkyState; night: number; tension: number; fear: number; canopy: number; river: number; falls: number; fire: number; village: number; menu: boolean }

export class Audio {
  private readonly context = new AudioContext();
  private readonly master = this.context.createGain();
  private readonly buses: Record<'music' | 'ambience' | 'effects', GainNode>;
  private readonly channels = new Map<Loop, Channel>();
  private readonly shots = new Map<string, AudioBuffer>();
  private ready = false;

  constructor() {
    const limiter = this.context.createDynamicsCompressor();
    limiter.threshold.value = -8;
    this.master.connect(limiter).connect(this.context.destination);
    const bus = () => { const gain = this.context.createGain(); gain.connect(this.master); return gain; };
    this.buses = { music: bus(), ambience: bus(), effects: bus() };
  }

  async load(): Promise<void> {
    const fetchBuffer = async (name: string) => this.context.decodeAudioData(await (await fetch(assetUrl(`audio/${name}.mp3`))).arrayBuffer());
    await Promise.all([
      ...(Object.keys(LOOPS) as Loop[]).map(async (name) => {
        const source = this.context.createBufferSource();
        source.buffer = await fetchBuffer(name);
        source.loop = true;
        source.loopStart = PADDING;
        source.loopEnd = PADDING + LOOPS[name];
        const gain = this.context.createGain();
        gain.gain.value = 0;
        const music = ['calm', 'tension', 'chase', 'village', 'theme', 'heartbeat'].includes(name);
        source.connect(gain).connect(music ? this.buses.music : this.buses.ambience);
        // All music stems share a start time, so their bars stay aligned when faded.
        source.start(0, PADDING);
        this.channels.set(name, { gain, target: 0 });
      }),
      ...ONE_SHOTS.map(async (name) => { this.shots.set(name, await fetchBuffer(name)); }),
    ]);
    this.ready = true;
  }

  /** Browsers hold audio until the first input event. */
  resume(): void {
    if (this.context.state === 'suspended') void this.context.resume();
  }

  setVolumes(master: number, music: number, effects: number): void {
    this.master.gain.value = master;
    this.buses.music.gain.value = music;
    this.buses.ambience.gain.value = effects;
    this.buses.effects.gain.value = effects;
  }

  listen(camera: THREE.Camera): void {
    const { listener } = this.context, p = camera.position, f = camera.getWorldDirection(new THREE.Vector3());
    if (listener.positionX) {
      listener.positionX.value = p.x; listener.positionY.value = p.y; listener.positionZ.value = p.z;
      listener.forwardX.value = f.x; listener.forwardY.value = f.y; listener.forwardZ.value = f.z;
    } else {
      listener.setPosition(p.x, p.y, p.z);
      listener.setOrientation(f.x, f.y, f.z, 0, 1, 0);
    }
  }

  update(s: AudioState): void {
    if (!this.ready) return;
    const quiet = 1 - Math.min(1, s.tension * 1.3), rain = s.sky.rain, hush = 1 - s.sky.surge * 0.95;
    const set = (name: Loop, value: number, seconds: number) => {
      const channel = this.channels.get(name)!;
      if (Math.abs(channel.target - value) < 0.004) return;
      channel.target = value;
      channel.gain.gain.setTargetAtTime(value, this.context.currentTime, seconds / 3);
    };
    set('wind', 0.12 + s.sky.wind * 0.55 + (1 - s.canopy) * 0.1, 2);
    set('rain', rain * (0.75 + s.canopy * 0.2), 2.5);
    set('river', s.river * 0.6, 0.6);
    set('falls', s.falls * 0.85, 0.6);
    // Wildlife falls silent when something is wrong: the first warning a player gets.
    set('birds', (1 - s.night) * (1 - rain * 0.85) * (0.25 + s.canopy * 0.4) * hush * quiet, 2);
    set('insects', (0.12 + 0.28 * s.canopy) * (1 - rain * 0.6) * hush * quiet, 2);
    set('night', s.night * (1 - rain * 0.7) * 0.5 * hush * quiet, 2);
    set('fire', s.fire * 0.7, 0.5);
    set('fog', s.sky.surge * 0.6, 3);
    set('heartbeat', Math.max(0, s.fear - 0.35) * 1.2, 1);
    set('theme', s.menu ? 0.6 : 0, 4);
    set('calm', s.menu ? 0 : 0.24 * quiet * (1 - s.village), 5);
    set('village', s.village * 0.34 * quiet, 4);
    set('tension', Math.min(1, s.tension * 1.5) * 0.42 * (s.tension > 0.12 ? 1 : 0), 3);
    set('chase', Math.max(0, s.tension - 0.62) * 1.5, 1);
  }

  play(name: string, at?: THREE.Vector3, volume = 1, rate = 1): void {
    const buffer = this.shots.get(name);
    if (!buffer) return;
    const source = this.context.createBufferSource(), gain = this.context.createGain();
    source.buffer = buffer;
    source.playbackRate.value = rate;
    gain.gain.value = volume;
    source.connect(gain);
    if (at) {
      const pan = new PannerNode(this.context, { panningModel: 'HRTF', distanceModel: 'inverse', refDistance: 6, rolloffFactor: 1.1, positionX: at.x, positionY: at.y, positionZ: at.z });
      gain.connect(pan).connect(this.buses.effects);
    } else gain.connect(this.buses.effects);
    source.start();
  }

  dispose(): void {
    void this.context.close();
  }
}
