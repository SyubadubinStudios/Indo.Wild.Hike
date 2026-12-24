import * as THREE from 'three';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';
import { loadModel, loadTexture } from '../core/assets';
import type { Quality } from '../core/quality';
import { after, CANOPY_SHADE, extend } from '../core/shared';
import type { WorldData } from './worldData';

export interface Placement { model: string; x: number; z: number; yaw: number }
export interface BoxCollider { position: THREE.Vector3; rotation: THREE.Quaternion; half: THREE.Vector3; climbable: boolean }

const CLUSTER = 160;

/** Buildings and props. Static ones are merged per area and material; quest props stay separate so they can change. */
export class Structures {
  readonly group = new THREE.Group();
  readonly colliders: BoxCollider[] = [];
  private readonly props = new Map<string, THREE.Object3D>();
  private readonly materials: Map<string, THREE.Material>;

  private constructor(private readonly library: THREE.Object3D, private readonly plants: THREE.Object3D, textures: Record<string, THREE.Texture>) {
    const lit = (key: string, options: THREE.MeshStandardMaterialParameters) => [key, extend(new THREE.MeshStandardMaterial({ vertexColors: true, ...options }), `structure-${key}`, (shader) => {
      shader.fragmentShader = after(shader.fragmentShader, 'roughnessmap_fragment', 'roughnessFactor = mix(roughnessFactor, .35, uWet * .55); diffuseColor.rgb *= mix(1., .68, uWet);');
      shader.fragmentShader = after(shader.fragmentShader, 'lights_fragment_end', CANOPY_SHADE);
    })] as const;
    const surface = (name: string) => ({ map: textures[name], bumpMap: textures[name], bumpScale: 1.6 });
    this.materials = new Map<string, THREE.Material>([
      lit('bilik', { ...surface('bilik'), roughness: 0.82 }), lit('planks', { ...surface('planks'), roughness: 0.86 }), lit('ijuk', { ...surface('ijuk'), roughness: 0.98 }),
      lit('rock', { ...surface('ground_rock'), roughness: 0.9 }), lit('bark', { ...surface('bark'), roughness: 0.95 }), lit('bamboo', { roughness: 0.55, color: 0xb89a62 }), lit('ceramic', { roughness: 0.35 }),
      lit('canvas', { roughness: 0.78, side: THREE.DoubleSide }), lit('rope', { roughness: 0.95 }), lit('metal', { roughness: 0.38, metalness: 0.75 }), lit('bronze', { roughness: 0.3, metalness: 1 }), lit('paint', { roughness: 0.7 }),
      ['lampglass', new THREE.MeshBasicMaterial({ color: new THREE.Color(4, 2.3, 0.8) })],
      ['leaves', extend(new THREE.MeshStandardMaterial({ map: textures.leaves, alphaTest: 0.42, side: THREE.DoubleSide, roughness: 0.7 }), 'structure-leaves', (shader) => {
        shader.fragmentShader = after(shader.fragmentShader, 'normal_fragment_begin', 'normal = normalize(vNormal);');
        shader.fragmentShader = after(shader.fragmentShader, 'map_fragment', 'diffuseColor.rgb *= vec3(.62, .74, .5);');
      })],
    ]);
    const wood = new THREE.MeshStandardMaterial({ map: textures.bark, roughness: 0.95 });
    this.materials.set('trunk', extend(wood, 'structure-trunk', (shader) => { shader.fragmentShader = after(shader.fragmentShader, 'lights_fragment_end', CANOPY_SHADE); }));
  }

  static async create(world: WorldData, placements: Placement[], quality: Quality): Promise<Structures> {
    const names = ['bilik', 'planks', 'ijuk', 'ground_rock', 'bark'];
    const [library, plants, leaves, ...maps] = await Promise.all([loadModel('structures'), loadModel('plants'), loadTexture('leaves.png', true, quality.anisotropy), ...names.map((n) => loadTexture(`${n}.webp`, true, quality.anisotropy))]);
    const structures = new Structures(library.scene, plants.scene, { leaves, ...Object.fromEntries(names.map((n, i) => [n, maps[i]])) });
    structures.placeStatic(world, placements);
    return structures;
  }

  setProp(id: string, model: string, x: number, y: number, z: number, yaw: number): BoxCollider[] {
    this.removeProp(id);
    const object = this.instance(model);
    object.position.set(x, y, z);
    object.rotation.y = yaw;
    object.updateMatrixWorld(true);
    this.group.add(object);
    this.props.set(id, object);
    return this.collidersOf(model, object.matrixWorld);
  }

  removeProp(id: string): void {
    this.props.get(id)?.removeFromParent();
    this.props.delete(id);
  }

  /** A model with game materials, for props and items held in the hand. */
  instance(model: string): THREE.Group {
    const group = new THREE.Group();
    const { node, prefix } = this.source(model);
    node.updateMatrixWorld(true);
    node.traverse((child) => {
      if (!(child instanceof THREE.Mesh)) return;
      const mesh = new THREE.Mesh(child.geometry, this.materialFor(child, prefix));
      mesh.castShadow = mesh.receiveShadow = true;
      group.add(mesh);
    });
    return group;
  }

  private source(model: string): { node: THREE.Object3D; prefix: boolean } {
    const node = this.library.getObjectByName(model);
    const plant = node ? undefined : this.plants.getObjectByName(model);
    if (!node && !plant) throw new Error(`Unknown structure model '${model}'.`);
    return { node: (node ?? plant)!, prefix: !node };
  }

  private materialFor(mesh: THREE.Mesh, plant: boolean): THREE.Material {
    const name = (mesh.material as THREE.Material).name;
    // Plant vertex colours carry wind data, not colour, so the banyan's bark needs its own material.
    return this.materials.get(plant && name === 'bark' ? 'trunk' : name) ?? this.materials.get('paint')!;
  }

  private placeStatic(world: WorldData, placements: Placement[]): void {
    const buckets = new Map<string, { material: THREE.Material; geometries: THREE.BufferGeometry[] }>();
    for (const p of placements) {
      const matrix = new THREE.Matrix4().compose(new THREE.Vector3(p.x, world.height(p.x, p.z), p.z), new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 1, 0), (p.yaw * Math.PI) / 180), new THREE.Vector3(1, 1, 1));
      const { node, prefix } = this.source(p.model);
      node.traverse((child) => {
        if (!(child instanceof THREE.Mesh)) return;
        const material = this.materialFor(child, prefix);
        const key = `${Math.floor(p.x / CLUSTER)},${Math.floor(p.z / CLUSTER)},${material.uuid}`;
        const geometry = new THREE.BufferGeometry();
        geometry.index = child.geometry.index!.clone();
        for (const name of ['position', 'normal', 'uv', 'color']) geometry.setAttribute(name, floats(child.geometry.attributes[name] as THREE.BufferAttribute));
        geometry.applyMatrix4(matrix);
        let bucket = buckets.get(key);
        if (!bucket) buckets.set(key, (bucket = { material, geometries: [] }));
        bucket.geometries.push(geometry);
      });
      this.colliders.push(...this.collidersOf(p.model, matrix));
    }
    for (const { material, geometries } of buckets.values()) {
      const mesh = new THREE.Mesh(mergeGeometries(geometries), material);
      mesh.castShadow = mesh.receiveShadow = true;
      this.group.add(mesh);
    }
  }

  private collidersOf(model: string, matrix: THREE.Matrix4): BoxCollider[] {
    const models = this.library.children.map((c) => c.name).filter((n) => !n.startsWith('col_'));
    const result: BoxCollider[] = [];
    for (const node of this.library.children) {
      if (!node.name.startsWith('col_') || !(node instanceof THREE.Mesh)) continue;
      const name = node.name.slice(4);
      const owner = name === 'climb' ? 'cliff' : models.filter((m) => name === m || name.startsWith(`${m}_`)).sort((a, b) => b.length - a.length)[0];
      if (owner !== model) continue;
      node.geometry.computeBoundingBox();
      const box = node.geometry.boundingBox!;
      const position = box.getCenter(new THREE.Vector3()).applyMatrix4(matrix), rotation = new THREE.Quaternion().setFromRotationMatrix(matrix);
      result.push({ position, rotation, half: box.getSize(new THREE.Vector3()).multiplyScalar(0.5), climbable: name === 'climb' });
    }
    if (model === 'banyan') result.push({ position: new THREE.Vector3(0, 4, 0).applyMatrix4(matrix), rotation: new THREE.Quaternion(), half: new THREE.Vector3(1.7, 5, 1.7), climbable: false });
    return result;
  }
}

/** Compressed attributes can be quantised integers; expand them so differently encoded parts can merge. */
function floats(attribute: THREE.BufferAttribute | undefined): THREE.BufferAttribute {
  if (!attribute) throw new Error('Structure geometry is missing an attribute.');
  const out = new Float32Array(attribute.count * attribute.itemSize);
  for (let i = 0; i < attribute.count; i++) for (let k = 0; k < attribute.itemSize; k++) out[i * attribute.itemSize + k] = attribute.getComponent(i, k);
  return new THREE.BufferAttribute(out, attribute.itemSize);
}
