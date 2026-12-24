import * as THREE from 'three';
import { Actor } from '../actors/actor';
import { holdItem } from '../actors/crowd';
import { MODE, REPORT_FLAG, type PlayerReport } from '../core/protocol';
import type { Structures } from '../world/structures';
import type { WorldData } from '../world/worldData';
import type { Input } from './input';
import { BODY, type Physics } from './physics';

const SPEED = { walk: 2.5, sprint: 5.2, crouch: 1.15, swim: 1.35, climb: 0.85 };
const GRAVITY = 17;
const JUMP = 5.6;
const SWIM_DEPTH = 1.25;
const FEET = BODY.half + BODY.radius;

export class Player {
  readonly position = new THREE.Vector3();
  readonly velocity = new THREE.Vector3();
  yaw = 0;
  mode: number = MODE.ground;
  lamp = false;
  firstPerson = false;
  /** Set by the simulation each tick: load, stamina, terrain and weather all fold into these. */
  speedFactor = 1;
  canSprint = true;
  canClimb = true;
  heldClip = '';
  onStep: (surface: 'ground' | 'water') => void = () => undefined;
  actor: Actor | null = null;
  readonly headlamp = new THREE.SpotLight(0xfff0d4, 0, 46, 0.52, 0.55, 1.3);
  private readonly previous = new THREE.Vector3();
  private readonly planar = new THREE.Vector3();
  private readonly wish = new THREE.Vector3();
  private readonly probe = new THREE.Vector3();
  private readonly forward = new THREE.Vector3();
  private airborne = 0;
  private impact = 0;
  private jumpQueued = false;
  private stride = 0;
  private depth = 0;
  private sprinting = false;
  private crouching = false;
  private vault = 0;
  private held: THREE.Object3D | null = null;
  private heldModel = '';

  constructor(private readonly physics: Physics, private readonly world: WorldData, private readonly structures: Structures, private readonly scene: THREE.Scene) {
    scene.add(this.headlamp, this.headlamp.target);
  }

  async setCharacter(model: string): Promise<void> {
    const actor = await Actor.create(model);
    this.actor?.dispose();
    this.actor = actor;
    this.heldModel = '';
    this.scene.add(actor.root);
  }

  teleport(x: number, y: number, z: number, yaw: number): void {
    this.position.set(x, Math.max(y, this.world.height(x, z)) + 0.05, z);
    this.previous.copy(this.position);
    this.velocity.set(0, 0, 0);
    this.planar.set(0, 0, 0);
    this.yaw = yaw;
    this.mode = MODE.ground;
    this.airborne = 0;
    this.physics.updateTrunks(x, z);
  }

  jump(): void {
    this.jumpQueued = true;
  }

  /** One fixed physics step. */
  step(dt: number, input: Input, cameraYaw: number): void {
    this.previous.copy(this.position);
    const active = input.enabled && !this.heldClip;
    const sin = Math.sin(cameraYaw), cos = Math.cos(cameraYaw);
    this.wish.set(0, 0, 0);
    if (active) this.wish.set(sin * input.moveY - cos * input.moveX, 0, cos * input.moveY + sin * input.moveX);
    const effort = Math.min(1, this.wish.length());
    if (effort > 0) this.wish.normalize();

    const water = this.world.waterLevel(this.position.x, this.position.z);
    this.depth = Math.max(0, water - this.position.y);
    this.crouching = active && input.crouch && this.mode === MODE.ground;
    this.sprinting = active && input.sprint && this.canSprint && effort > 0.5 && !this.crouching && this.mode === MODE.ground;

    if (this.mode === MODE.climb) this.climb(dt, input, active);
    else {
      if (this.mode !== MODE.swim && this.depth > SWIM_DEPTH) this.mode = MODE.swim;
      if (this.mode === MODE.swim) this.swim(dt, effort, water);
      else this.walk(dt, effort, active);
      if (active) this.tryClimb(effort);
    }
    this.jumpQueued = false;
    this.position.x = THREE.MathUtils.clamp(this.position.x, -985, 985);
    this.position.z = THREE.MathUtils.clamp(this.position.z, -985, 985);
    this.physics.body.setTranslation({ x: this.position.x, y: this.position.y + FEET, z: this.position.z }, false);
    this.physics.updateTrunks(this.position.x, this.position.z);
    this.physics.world.step();
  }

  /** Interpolate the visible body between physics steps and choose its animation. */
  render(dt: number, alpha: number, camera: THREE.Camera, cameraYaw: number, lodDistance: number): THREE.Vector3 {
    const shown = this.probe.copy(this.previous).lerp(this.position, alpha);
    const speed = Math.hypot(this.velocity.x, this.velocity.z);
    if (this.firstPerson) this.yaw = cameraYaw;
    this.headlamp.intensity = THREE.MathUtils.damp(this.headlamp.intensity, this.lamp ? 90 : 0, 14, dt);
    this.headlamp.visible = this.headlamp.intensity > 0.5;
    this.headlamp.position.copy(shown).y += this.crouching ? 1.15 : 1.62;
    camera.getWorldDirection(this.forward);
    this.headlamp.position.addScaledVector(this.forward, 0.3);
    this.headlamp.target.position.copy(this.headlamp.position).addScaledVector(this.forward, 10);
    if (this.actor) {
      const { root } = this.actor;
      root.position.copy(shown);
      if (this.mode === MODE.swim) root.position.y -= 0.55;
      root.rotation.y = this.yaw;
      this.actor.play(this.heldClip || this.clip(speed), this.mode === MODE.climb ? 1 : speed);
      this.actor.update(dt, 0, Math.max(1, lodDistance), !this.firstPerson);
      this.hold(this.heldClip === 'fish' ? 'fishingrod' : this.heldClip === 'photo' ? 'camera' : '');
    }
    return shown;
  }

  report(dt: number, cameraYaw: number, cameraPitch: number): PlayerReport {
    const { x, y, z } = this.position, impact = this.impact;
    this.impact = 0;
    const flags = (this.sprinting ? REPORT_FLAG.sprinting : 0) | (this.crouching ? REPORT_FLAG.crouching : 0) | (this.lamp ? REPORT_FLAG.lamp : 0) | (this.firstPerson ? REPORT_FLAG.firstPerson : 0);
    return { x, y, z, yaw: this.yaw, cameraYaw, cameraPitch, speed: this.mode === MODE.climb ? this.velocity.length() : Math.hypot(this.velocity.x, this.velocity.z), depth: this.depth, impact, dt, mode: this.mode, flags };
  }

  private walk(dt: number, effort: number, active: boolean): void {
    const base = this.crouching ? SPEED.crouch : this.sprinting ? SPEED.sprint : SPEED.walk;
    const wading = 1 - 0.55 * THREE.MathUtils.smoothstep(this.depth, 0.15, SWIM_DEPTH);
    const target = base * effort * this.speedFactor * wading * this.grade();
    const response = this.mode === MODE.air ? 1.6 : effort > 0 ? 9 : 12;
    const k = 1 - Math.exp(-response * dt);
    this.planar.x += (this.wish.x * target - this.planar.x) * k;
    this.planar.z += (this.wish.z * target - this.planar.z) * k;
    if (effort > 0) this.turnToward(Math.atan2(this.wish.x, this.wish.z), dt, this.sprinting ? 9 : 12);
    if (this.mode === MODE.ground && this.jumpQueued && active && this.canSprint) {
      this.velocity.y = JUMP;
      this.mode = MODE.air;
    }
    this.velocity.y = this.mode === MODE.ground ? -2 : this.velocity.y - GRAVITY * dt;
    const falling = this.velocity.y;
    const push = this.depth > 0.35 ? this.current() : null;
    const grounded = this.move(dt, this.planar.x + (push?.x ?? 0), this.velocity.y, this.planar.z + (push?.z ?? 0));
    if (grounded && falling <= 0) {
      if (this.airborne > 0.15) this.impact = Math.max(this.impact, -falling);
      this.airborne = 0;
      this.mode = MODE.ground;
    } else {
      this.airborne += dt;
      // Brief contact loss on bumps is not a fall.
      if (this.airborne > 0.12 && this.mode === MODE.ground) {
        this.mode = MODE.air;
        this.velocity.y = -1;
      }
    }
    if (this.mode === MODE.ground) {
      this.stride += Math.hypot(this.velocity.x, this.velocity.z) * dt;
      if (this.stride > (this.sprinting ? 1.65 : this.crouching ? 0.75 : 1.0)) {
        this.stride = 0;
        this.onStep(this.depth > 0.08 ? 'water' : 'ground');
      }
    }
  }

  private swim(dt: number, effort: number, water: number): void {
    const current = this.current(), k = 1 - Math.exp(-2.6 * dt), speed = SPEED.swim * effort * this.speedFactor;
    this.planar.x += (this.wish.x * speed + current.x - this.planar.x) * k;
    this.planar.z += (this.wish.z * speed + current.z - this.planar.z) * k;
    if (effort > 0) this.turnToward(Math.atan2(this.wish.x, this.wish.z), dt, 4);
    const surface = water - 1.32;
    this.velocity.y = THREE.MathUtils.clamp((surface - this.position.y) * 4, -2.5, 2.5);
    this.move(dt, this.planar.x, this.velocity.y, this.planar.z);
    if (this.depth < SWIM_DEPTH - 0.15) this.mode = MODE.ground;
  }

  private tryClimb(effort: number): void {
    if (!this.canClimb || effort < 0.5 || this.mode === MODE.swim) return;
    this.probe.copy(this.position).y += 1.1;
    const hit = this.physics.climbSurface(this.probe, this.wish, 0.75);
    if (!hit || hit.normal.dot(this.wish) > -0.55) return;
    this.mode = MODE.climb;
    this.planar.set(0, 0, 0);
    this.vault = 0;
    this.yaw = Math.atan2(-hit.normal.x, -hit.normal.z);
  }

  private climb(dt: number, input: Input, active: boolean): void {
    this.forward.set(Math.sin(this.yaw), 0, Math.cos(this.yaw));
    this.probe.copy(this.position).y += 1.1;
    const chest = this.physics.climbSurface(this.probe, this.forward, 1.3);
    this.probe.y += 0.75;
    const head = this.physics.climbSurface(this.probe, this.forward, 1.3);
    if (!this.canClimb || (this.jumpQueued && !this.vault)) {
      this.mode = MODE.air;
      this.velocity.set(-this.forward.x * 1.5, 0.5, -this.forward.z * 1.5);
      this.planar.set(this.velocity.x, 0, this.velocity.z);
      return;
    }
    if (this.vault > 0 || (!head && input.moveY > 0)) {
      // Pull over the edge: up until clear, then forward onto the ledge.
      this.vault += dt;
      const clear = !chest;
      const grounded = this.move(dt, clear ? this.forward.x * 1.8 : 0, clear ? -0.2 : 1.7, clear ? this.forward.z * 1.8 : 0);
      if ((clear && grounded) || this.vault > 2.2) {
        this.mode = grounded ? MODE.ground : MODE.air;
        this.vault = 0;
      }
      return;
    }
    if (!chest) {
      this.mode = MODE.air;
      return;
    }
    const up = active ? input.moveY * SPEED.climb * this.speedFactor : 0, side = active ? input.moveX * SPEED.climb * 0.8 * this.speedFactor : 0;
    const hold = (chest.distance - 0.42) * 3;
    const grounded = this.move(dt, this.forward.x * hold - this.forward.z * side, up, this.forward.z * hold + this.forward.x * side);
    if (grounded && up < 0) this.mode = MODE.ground;
  }

  /** Slower uphill, slightly faster on a gentle descent. */
  private grade(): number {
    const { x, z } = this.position;
    const rise = (this.world.height(x + this.wish.x, z + this.wish.z) - this.world.height(x, z));
    return rise > 0 ? 1 / (1 + rise * 1.25) : 1 + Math.min(0.12, -rise * 0.3) - Math.max(0, -rise - 0.6) * 0.5;
  }

  private current(): THREE.Vector3 {
    const { river, region } = this.world, { x, z } = this.position;
    const flow = new THREE.Vector3();
    if (Math.hypot(x - region.lake.x, z - region.lake.z) < region.lake.radius) return flow;
    let best = 400;
    for (let i = 1; i < river.length; i++) {
      const d = (river[i].x - x) ** 2 + (river[i].z - z) ** 2;
      if (d >= best) continue;
      best = d;
      flow.set(river[i].x - river[i - 1].x, 0, river[i].z - river[i - 1].z).normalize().multiplyScalar(0.9 * Math.min(1, this.depth));
    }
    return flow;
  }

  private move(dt: number, vx: number, vy: number, vz: number): boolean {
    const { controller, collider } = this.physics;
    controller.computeColliderMovement(collider, { x: vx * dt, y: vy * dt, z: vz * dt });
    const m = controller.computedMovement();
    this.position.x += m.x;
    this.position.y += m.y;
    this.position.z += m.z;
    this.velocity.set(m.x / dt, vy, m.z / dt);
    const floor = this.world.height(this.position.x, this.position.z);
    if (this.position.y < floor - 0.6) this.position.y = floor + 0.02;
    return controller.computedGrounded();
  }

  private turnToward(target: number, dt: number, rate: number): void {
    const delta = Math.atan2(Math.sin(target - this.yaw), Math.cos(target - this.yaw));
    this.yaw += delta * (1 - Math.exp(-rate * dt));
  }

  private clip(speed: number): string {
    if (this.mode === MODE.climb) return 'climb';
    if (this.mode === MODE.swim) return 'swim';
    if (this.mode === MODE.air) return this.airborne > 0.18 || this.velocity.y > 1 ? 'air' : speed > 0.3 ? 'walk' : 'idle';
    if (this.crouching) return speed > 0.2 ? 'crouch_walk' : 'crouch_idle';
    return speed > 3.1 ? 'run' : speed > 0.25 ? 'walk' : 'idle';
  }

  private hold(model: string): void {
    if (model === this.heldModel) return;
    this.heldModel = model;
    this.held?.removeFromParent();
    this.held = model ? holdItem(this.structures, model) : null;
    if (this.held) this.actor?.bone('hand.R')?.add(this.held);
  }
}
