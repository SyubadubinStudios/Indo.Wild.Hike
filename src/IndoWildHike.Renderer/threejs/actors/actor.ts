import * as THREE from 'three';
import { clone } from 'three/addons/utils/SkeletonUtils.js';
import { loadModel } from '../core/assets';
import { creatureMaterial, eyeMaterial, glowMaterial, type CreatureUniforms } from './creature';

export const PEOPLE_MODELS = ['arga', 'kirana', 'karta', 'rini', 'imas', 'dadang', 'asep', 'togar', 'laras', 'suhro', 'made', 'ojo', 'dimas', 'kuntilanak', 'genderuwo'];
const LOOP_ONCE = new Set(['roar', 'wave']);
/** Ground speed in m/s at which each gait's feet do not slide. */
const STRIDE: Record<string, number> = { walk: 1.45, run: 4.4, crouch_walk: 1.05, brute_walk: 2.1 };
const ANIMAL_STRIDE: Record<string, Record<string, number>> = { kijang: { walk: 1.1, run: 6.5 }, macan: { walk: 1.2, run: 7.5 }, babi: { walk: 1.0, run: 5 }, luwak: { walk: 0.55, run: 2.8 }, trenggiling: { walk: 0.4, run: 1.2 }, merak: { walk: 0.7, run: 2.4 } };

/** A skinned character: two mesh LODs, cross-faded clips, and gait speed matched to real movement. */
export class Actor {
  readonly root = new THREE.Group();
  readonly uniforms: CreatureUniforms;
  private readonly mixer: THREE.AnimationMixer;
  private readonly actions = new Map<string, THREE.AnimationAction>();
  private readonly near: THREE.Object3D[] = [];
  private readonly far: THREE.Object3D[] = [];
  private readonly eyes: THREE.Sprite[] = [];
  private current = '';
  private pending = 0;

  private constructor(readonly model: string, scene: THREE.Object3D, clips: THREE.AnimationClip[], spirit: boolean) {
    const body = clone(scene);
    const { material, uniforms } = creatureMaterial(model, spirit);
    this.uniforms = uniforms;
    body.traverse((node) => {
      if (!(node instanceof THREE.SkinnedMesh)) return;
      const lod1 = node.name.startsWith('LOD1') || node.parent?.name.startsWith('LOD1');
      node.material = (node.material as THREE.Material).name === 'glow' ? glowMaterial : material;
      node.castShadow = node.receiveShadow = true;
      node.frustumCulled = false;
      (lod1 ? this.far : this.near).push(node);
    });
    this.root.add(body);
    this.lightEyes();
    this.mixer = new THREE.AnimationMixer(body);
    for (const clip of clips) this.actions.set(clip.name, this.mixer.clipAction(clip));
  }

  static async create(model: string, spirit = false): Promise<Actor> {
    const person = PEOPLE_MODELS.includes(model);
    const [body, library] = await Promise.all([loadModel(`${person ? 'characters' : 'animals'}/${model}`), person ? loadModel('characters/clips') : null]);
    return new Actor(model, body.scene, library?.animations ?? body.animations, spirit);
  }

  /** A halo on each glowing eye. The eyes themselves are smaller than a pixel at the distance where they should worry you. */
  private lightEyes(): void {
    const mesh = this.near.find((node) => (node as THREE.SkinnedMesh).material === glowMaterial) as THREE.SkinnedMesh | undefined;
    const head = mesh && this.bone('head') as THREE.Bone | undefined;
    if (!mesh || !head) return;
    const position = mesh.geometry.getAttribute('position'), point = new THREE.Vector3();
    const toBone = mesh.skeleton.boneInverses[mesh.skeleton.bones.indexOf(head)];
    for (const side of [1, -1]) {
      const centre = new THREE.Vector3();
      let count = 0;
      for (let i = 0; i < position.count; i++) if (point.fromBufferAttribute(position, i).x * side > 0) { centre.add(point); count++; }
      const eye = new THREE.Sprite(eyeMaterial);
      eye.position.copy(centre.divideScalar(count)).applyMatrix4(mesh.bindMatrix).applyMatrix4(toBone);
      head.add(eye);
      this.eyes.push(eye);
    }
  }

  bone(name: string): THREE.Object3D | undefined {
    return this.root.getObjectByName(THREE.PropertyBinding.sanitizeNodeName(name));
  }

  play(name: string, speed = 0, fade = 0.25): void {
    const action = this.actions.get(name) ?? this.actions.get('idle') ?? this.actions.values().next().value;
    if (!action) return;
    const stride = ANIMAL_STRIDE[this.model]?.[name] ?? STRIDE[name];
    if (stride) action.timeScale = THREE.MathUtils.clamp(speed / stride / this.root.scale.x, 0.35, 2.4);
    if (this.current === name) return;
    const previous = this.actions.get(this.current);
    this.current = name;
    action.reset();
    action.setLoop(LOOP_ONCE.has(name) ? THREE.LoopOnce : THREE.LoopRepeat, Infinity);
    action.clampWhenFinished = true;
    // Offset loops so a group of villagers does not breathe in unison.
    if (!previous) action.time = Math.random() * action.getClip().duration;
    action.play();
    if (previous) action.crossFadeFrom(previous, fade, false);
  }

  /** Distant actors animate at a lower rate; nobody can see the difference and skinning is not free. */
  update(dt: number, distance: number, lodDistance: number, visible: boolean, facesCamera = true): void {
    const near = distance < lodDistance;
    for (const mesh of this.near) mesh.visible = near;
    for (const mesh of this.far) mesh.visible = !near;
    this.root.visible = visible && this.uniforms.uFade.value > 0.01;
    for (const eye of this.eyes) {
      eye.visible = facesCamera;
      eye.scale.setScalar(Math.max(0.11, distance * 0.0085) / this.root.scale.x);
    }
    this.pending += dt;
    const interval = distance < 18 ? 0 : distance < 45 ? 1 / 30 : 1 / 12;
    if (this.pending >= interval && this.root.visible) {
      this.mixer.update(this.pending);
      this.pending = 0;
    }
  }

  dispose(): void {
    this.mixer.stopAllAction();
    this.root.removeFromParent();
    this.root.traverse((node) => { if (node instanceof THREE.SkinnedMesh && node.material !== glowMaterial) (node.material as THREE.Material).dispose(); });
  }
}
