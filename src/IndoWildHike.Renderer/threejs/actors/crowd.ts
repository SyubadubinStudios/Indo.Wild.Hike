import * as THREE from 'three';
import { FLAG, type EntityState, type Protocol } from '../core/protocol';
import type { Structures } from '../world/structures';
import { Actor } from './actor';

interface Tracked { actor: Actor | null; previous: EntityState; next: EntityState; since: number; fade: number; gone: boolean; held: Map<number, THREE.Object3D> }

/** Every simulated person and animal. Snapshots arrive at 10 Hz and are interpolated one interval behind. */
export class Crowd {
  readonly group = new THREE.Group();
  private readonly tracked = new Map<number, Tracked>();
  private readonly frustum = new THREE.Frustum();
  private readonly matrix = new THREE.Matrix4();
  private readonly sphere = new THREE.Sphere(new THREE.Vector3(), 2.4);

  constructor(private readonly protocol: Protocol, private readonly structures: Structures, private readonly lodDistance: number) {}

  apply(entities: EntityState[]): void {
    const seen = new Set<number>();
    for (const state of entities) {
      seen.add(state.id);
      let entry = this.tracked.get(state.id);
      if (entry && entry.next.model !== state.model) {
        // Another expedition was loaded and the same id now belongs to someone else.
        entry.actor?.dispose();
        this.tracked.delete(state.id);
        entry = undefined;
      }
      if (entry) {
        const jumped = Math.hypot(state.x - entry.next.x, state.z - entry.next.z) > 12;
        entry.previous = jumped ? state : entry.next;
        entry.next = state;
        entry.since = 0;
        entry.gone = false;
        continue;
      }
      const created: Tracked = { actor: null, previous: state, next: state, since: 0, fade: 0, gone: false, held: new Map() };
      this.tracked.set(state.id, created);
      void Actor.create(this.protocol.models[state.model], (state.flags & FLAG.spirit) !== 0).then((actor) => {
        if (this.tracked.get(state.id) !== created) return actor.dispose();
        created.actor = actor;
        this.group.add(actor.root);
      });
    }
    for (const [id, entry] of this.tracked) if (!seen.has(id)) entry.gone = true;
  }

  update(dt: number, camera: THREE.Camera, player: THREE.Vector3, clearView: boolean): void {
    this.frustum.setFromProjectionMatrix(this.matrix.multiplyMatrices(camera.projectionMatrix, camera.matrixWorldInverse));
    for (const [id, entry] of this.tracked) {
      const { actor, previous, next } = entry;
      entry.since += dt;
      const spirit = (next.flags & FLAG.spirit) !== 0;
      const target = entry.gone ? 0 : next.flags & FLAG.faded ? 0.62 : 1;
      entry.fade = THREE.MathUtils.damp(entry.fade, target, spirit ? 1.6 : 6, dt);
      if (!actor) continue;
      if (entry.gone && entry.fade < 0.02) {
        actor.dispose();
        this.tracked.delete(id);
        continue;
      }
      const t = Math.min(1.15, entry.since / 0.1);
      const { root } = actor;
      root.position.set(previous.x + (next.x - previous.x) * t, previous.y + (next.y - previous.y) * t, previous.z + (next.z - previous.z) * t);
      const turn = Math.atan2(Math.sin(next.yaw - previous.yaw), Math.cos(next.yaw - previous.yaw));
      root.rotation.y = previous.yaw + turn * t;
      actor.uniforms.uFade.value = entry.fade * (clearView ? outOfTheWay(root.position, camera.position, player) : 1);
      actor.play(this.protocol.clips[next.clip], next.speed, spirit ? 0.8 : 0.3);
      this.equip(entry, actor);
      this.sphere.center.copy(root.position).y += 1;
      actor.update(dt, root.position.distanceTo(camera.position), this.lodDistance, this.frustum.intersectsSphere(this.sphere) || root.position.distanceToSquared(camera.position) < 100,
        Math.sin(root.rotation.y) * (camera.position.x - root.position.x) + Math.cos(root.rotation.y) * (camera.position.z - root.position.z) > 0);
    }
  }

  /** World positions for photo scoring. */
  *subjects(): Iterable<{ id: number; model: string; position: THREE.Vector3; yaw: number; height: number }> {
    for (const [id, { actor, next, gone }] of this.tracked) {
      if (!actor || gone) continue;
      const height = actor.model === 'genderuwo' ? 2.5 : { kijang: 0.8, macan: 0.7, babi: 0.7, luwak: 0.3, trenggiling: 0.3, elang: 0.3, merak: 0.9, owa: 0.9 }[actor.model] ?? 1.7;
      yield { id, model: actor.model, position: actor.root.position, yaw: next.yaw, height };
    }
  }

  private equip(entry: Tracked, actor: Actor): void {
    for (const [flag, model, bone] of [[FLAG.lantern, 'lantern', 'hand.L'], [FLAG.rod, 'fishingrod', 'hand.R']] as const) {
      const wanted = (entry.next.flags & flag) !== 0, held = entry.held.get(flag);
      if (wanted === !!held) continue;
      if (held) {
        held.removeFromParent();
        entry.held.delete(flag);
      } else {
        const item = holdItem(this.structures, model);
        actor.bone(bone)?.add(item);
        entry.held.set(flag, item);
      }
    }
  }
}

/** 0..1: people dissolve while they stand on the lens or between the lens and the player. */
export function outOfTheWay(p: THREE.Vector3, eye: THREE.Vector3, player: THREE.Vector3): number {
  const lens = THREE.MathUtils.smoothstep(Math.hypot(p.x - eye.x, p.y + 1.2 - eye.y, p.z - eye.z), 0.7, 1.9);
  const x = player.x - eye.x, z = player.z - eye.z, length = Math.hypot(x, z);
  // First person and photographs look out of the player's own head: nobody stands in between.
  if (length < 0.5) return lens;
  const along = ((p.x - eye.x) * x + (p.z - eye.z) * z) / length, across = Math.abs((p.x - eye.x) * z - (p.z - eye.z) * x) / length;
  if (along < 0 || along > length - 0.3) return lens;
  return Math.min(lens, THREE.MathUtils.lerp(0.12, 1, THREE.MathUtils.smoothstep(across, 0.35, 0.8)));
}

/** Orient a prop for a hand bone, whose +Y runs from the wrist to the knuckles. */
export function holdItem(structures: Structures, model: string): THREE.Object3D {
  const item = structures.instance(model);
  const pivot = new THREE.Group();
  if (model === 'lantern') {
    item.position.set(0, 0.1, -0.02);
    item.rotation.x = Math.PI * 0.72;
    item.scale.setScalar(1.15);
    const light = new THREE.PointLight(0xffb056, 7, 13, 1.6);
    light.position.set(0, 0.32, 0.1);
    pivot.add(light);
  } else {
    item.position.set(0, 0.08, 0.02);
    item.rotation.x = Math.PI * 0.42;
  }
  pivot.add(item);
  return pivot;
}
