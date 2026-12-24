import RAPIER from '@dimforge/rapier3d-compat';
import * as THREE from 'three';
import type { BoxCollider } from '../world/structures';
import type { Vegetation } from '../world/vegetation';
import type { WorldData } from '../world/worldData';

export const BODY = { radius: 0.3, half: 0.55 };
const TRUNK_RANGE = 22;

/** Static world collision. The player is kinematic, so no dynamics step is needed beyond updating queries. */
export class Physics {
  readonly world: RAPIER.World;
  readonly body: RAPIER.RigidBody;
  readonly collider: RAPIER.Collider;
  readonly controller: RAPIER.KinematicCharacterController;
  private readonly climbable = new Set<number>();
  private readonly props = new Map<string, RAPIER.Collider[]>();
  private readonly trunks = new Map<number, RAPIER.Collider>();
  private readonly trunkCenter = new THREE.Vector2(Infinity, 0);

  private constructor(data: WorldData, private readonly vegetation: Vegetation) {
    this.world = new RAPIER.World({ x: 0, y: -9.81, z: 0 });
    const n = data.resolution, columns = new Float32Array(n * n);
    // Rapier stores heightfields column-major along z.
    for (let x = 0; x < n; x++) for (let z = 0; z < n; z++) columns[x * n + z] = data.heights[z * n + x];
    this.world.createCollider(RAPIER.ColliderDesc.heightfield(n - 1, n - 1, columns, { x: data.size, y: 1, z: data.size }).setFriction(1));
    this.body = this.world.createRigidBody(RAPIER.RigidBodyDesc.kinematicPositionBased());
    this.collider = this.world.createCollider(RAPIER.ColliderDesc.capsule(BODY.half, BODY.radius), this.body);
    this.controller = this.world.createCharacterController(0.03);
    this.controller.enableAutostep(0.42, 0.18, false);
    this.controller.enableSnapToGround(0.45);
    this.controller.setMaxSlopeClimbAngle((52 * Math.PI) / 180);
    this.controller.setMinSlopeSlideAngle((56 * Math.PI) / 180);
    this.controller.setApplyImpulsesToDynamicBodies(false);
  }

  static async create(data: WorldData, vegetation: Vegetation, boxes: BoxCollider[]): Promise<Physics> {
    await RAPIER.init();
    const physics = new Physics(data, vegetation);
    boxes.forEach((box) => physics.addBox(box));
    return physics;
  }

  setProp(id: string, boxes: BoxCollider[]): void {
    this.removeProp(id);
    if (boxes.length) this.props.set(id, boxes.map((box) => this.addBox(box)));
  }

  removeProp(id: string): void {
    this.props.get(id)?.forEach((c) => this.world.removeCollider(c, false));
    this.props.delete(id);
  }

  /** Only trees around the player get colliders. */
  updateTrunks(x: number, z: number): void {
    if (this.trunkCenter.distanceToSquared(new THREE.Vector2(x, z)) < 36) return;
    this.trunkCenter.set(x, z);
    const wanted = new Set<number>();
    this.vegetation.forEachTrunk(x, z, TRUNK_RANGE, (index, tx, ty, tz, radius) => {
      wanted.add(index);
      if (this.trunks.has(index)) return;
      this.trunks.set(index, this.world.createCollider(RAPIER.ColliderDesc.cylinder(1.8, radius).setTranslation(tx, ty + 1.5, tz)));
    });
    for (const [index, collider] of this.trunks) {
      if (wanted.has(index)) continue;
      this.world.removeCollider(collider, false);
      this.trunks.delete(index);
    }
  }

  /** Distance to the first obstacle, or `max`. Ignores the player. */
  cast(origin: THREE.Vector3, direction: THREE.Vector3, max: number): number {
    const hit = this.world.castRay(new RAPIER.Ray(origin, direction), max, true, undefined, undefined, this.collider);
    return hit ? hit.timeOfImpact : max;
  }

  /** Normal of a climbable wall in front of the player, if one is within reach. */
  climbSurface(origin: THREE.Vector3, direction: THREE.Vector3, reach: number): { normal: THREE.Vector3; distance: number } | null {
    const hit = this.world.castRayAndGetNormal(new RAPIER.Ray(origin, direction), reach, true, undefined, undefined, this.collider);
    if (!hit || !this.climbable.has(hit.collider.handle)) return null;
    return { normal: new THREE.Vector3(hit.normal.x, hit.normal.y, hit.normal.z), distance: hit.timeOfImpact };
  }

  dispose(): void {
    this.world.free();
  }

  private addBox(box: BoxCollider): RAPIER.Collider {
    const collider = this.world.createCollider(RAPIER.ColliderDesc.cuboid(Math.max(0.02, box.half.x), Math.max(0.02, box.half.y), Math.max(0.02, box.half.z))
      .setTranslation(box.position.x, box.position.y, box.position.z).setRotation(box.rotation));
    if (box.climbable) this.climbable.add(collider.handle);
    return collider;
  }
}
