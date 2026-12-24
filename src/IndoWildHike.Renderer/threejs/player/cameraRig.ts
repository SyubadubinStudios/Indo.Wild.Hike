import * as THREE from 'three';
import type { WorldData } from '../world/worldData';
import type { Input } from './input';
import type { Physics } from './physics';
import type { Player } from './player';

export type CameraMode = 'menu' | 'follow' | 'photo' | 'talk';

type Point = [number, number, number];

/** Cinematic framing for the title screen: slow drifts over landmarks. */
const MENU_SHOTS: { from: Point; to: Point; look: Point }[] = [
  { from: [196, 104, 208], to: [120, 108, 196], look: [40, 96, -40] },
  { from: [-560, 82, 640], to: [-596, 74, 668], look: [-640, 66, 706] },
  { from: [196, 140, -322], to: [214, 138, -330], look: [256, 142, -392] },
];

export class CameraRig {
  readonly camera = new THREE.PerspectiveCamera(58, 16 / 9, 0.12, 9000);
  yaw = 0;
  pitch = -0.12;
  mode: CameraMode = 'menu';
  baseFov = 58;
  photoFov = 45;
  shake = 0;
  private distance = 3.6;
  private shown = 3.6;
  private readonly target = new THREE.Vector3();
  private readonly talk = new THREE.Vector3();
  private readonly free = new THREE.Vector3();
  private readonly offset = new THREE.Vector3();
  private menuTime = 0;

  constructor(private readonly world: WorldData) {}

  setMode(mode: CameraMode, player: Player, subject?: THREE.Vector3): void {
    this.mode = mode;
    if (mode === 'photo') {
      this.free.copy(player.position).y += 1.62;
      this.photoFov = 45;
    }
    if (subject) this.talk.copy(subject);
  }

  update(dt: number, input: Input, player: Player, shownPlayer: THREE.Vector3, physics: Physics, time: number): void {
    const { camera } = this;
    if (this.mode === 'menu') {
      this.menu(dt);
      return;
    }
    const [lx, ly] = input.takeLook(), zoom = input.takeZoom();
    if (input.enabled) {
      const scale = this.mode === 'photo' ? this.photoFov / 58 : 1;
      this.yaw -= lx * scale;
      this.pitch = THREE.MathUtils.clamp(this.pitch - ly * scale, -1.35, 1.35);
    }
    let fov = this.baseFov;
    const direction = this.offset.set(Math.sin(this.yaw) * Math.cos(this.pitch), Math.sin(this.pitch), Math.cos(this.yaw) * Math.cos(this.pitch));

    if (this.mode === 'photo') {
      this.photoFov = THREE.MathUtils.clamp(this.photoFov + zoom * 3, 12, 75);
      fov = this.photoFov;
      const right = new THREE.Vector3(-Math.cos(this.yaw), 0, Math.sin(this.yaw));
      this.free.addScaledVector(direction, input.moveY * dt * 1.2).addScaledVector(right, input.moveX * dt * 1.2);
      const eye = new THREE.Vector3(player.position.x, player.position.y + 1.62, player.position.z);
      const leash = this.free.clone().sub(eye);
      if (leash.length() > 2.2) this.free.copy(eye).add(leash.setLength(2.2));
      this.free.y = Math.max(this.free.y, this.world.height(this.free.x, this.free.z) + 0.25);
      camera.position.copy(this.free);
      camera.lookAt(this.target.copy(this.free).add(direction));
    } else if (this.mode === 'talk') {
      // Over-the-shoulder two-shot toward whoever is speaking.
      const eye = this.target.copy(shownPlayer);
      eye.y += 1.55;
      const side = new THREE.Vector3(this.talk.z - eye.z, 0, eye.x - this.talk.x).normalize();
      const back = eye.clone().sub(this.talk).setY(0).normalize();
      const goal = eye.clone().addScaledVector(back, 0.85).addScaledVector(side, 0.62);
      goal.y = Math.max(goal.y + 0.1, this.world.height(goal.x, goal.z) + 0.4);
      camera.position.lerp(goal, 1 - Math.exp(-5 * dt));
      const look = this.talk.clone();
      look.y += 1.45;
      camera.lookAt(look);
      fov = 42;
    } else if (player.firstPerson) {
      camera.position.copy(shownPlayer).y += 1.6;
      camera.lookAt(this.target.copy(camera.position).add(direction));
    } else {
      this.distance = THREE.MathUtils.clamp(this.distance + zoom * 0.4, 1.7, 7.5);
      const pivot = this.target.copy(shownPlayer);
      pivot.y += 1.5;
      const shoulder = 0.42;
      pivot.x += -Math.cos(this.yaw) * shoulder;
      pivot.z += Math.sin(this.yaw) * shoulder;
      const back = direction.clone().negate();
      const free = physics.cast(pivot, back, this.distance + 0.25) - 0.25;
      // Snap in when blocked, ease out when clear, so the camera never shows the inside of a tree.
      this.shown = free < this.shown ? Math.max(0.5, free) : THREE.MathUtils.damp(this.shown, Math.max(0.5, free), 4, dt);
      camera.position.copy(pivot).addScaledVector(back, this.shown);
      camera.position.y = Math.max(camera.position.y, this.world.height(camera.position.x, camera.position.z) + 0.3);
      camera.lookAt(pivot.add(direction));
      fov += Math.min(7, Math.hypot(player.velocity.x, player.velocity.z) * 1.1);
    }

    this.shake = Math.max(0, this.shake - dt * 1.4);
    if (this.shake > 0.001) {
      camera.rotateZ(Math.sin(time * 41) * this.shake * 0.02);
      camera.rotateX(Math.sin(time * 37 + 2) * this.shake * 0.016);
    }
    const smooth = THREE.MathUtils.damp(camera.fov, fov, 8, dt);
    if (Math.abs(smooth - camera.fov) > 0.01) {
      camera.fov = smooth;
      camera.updateProjectionMatrix();
    }
    camera.updateMatrixWorld();
  }

  private menu(dt: number): void {
    this.menuTime += dt;
    const length = 26, shot = MENU_SHOTS[Math.floor(this.menuTime / length) % MENU_SHOTS.length], t = (this.menuTime % length) / length;
    const p = this.camera.position.set(...shot.from).lerp(this.target.set(...shot.to), t);
    p.y = Math.max(p.y, this.world.height(p.x, p.z) + 1.6);
    this.camera.lookAt(this.target.set(...shot.look));
    if (this.camera.fov !== 46) {
      this.camera.fov = 46;
      this.camera.updateProjectionMatrix();
    }
    this.camera.updateMatrixWorld();
  }
}
