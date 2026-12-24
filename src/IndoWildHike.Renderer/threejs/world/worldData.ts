import * as THREE from 'three';
import { G } from '../core/shared';

export const PLANT = { rasamala: 0, puspa: 1, bamboo: 2, treefern: 3, banana: 4, deadtree: 5, fernbush: 16, shrub: 17, alangalang: 18, boulder: 19, stone: 20, log: 21 } as const;

export interface Poi { id: string; kind: string; x: number; z: number; y: number; radius: number; camp: boolean }
export interface Region { size: number; lake: { x: number; z: number; radius: number; level: number; depth: number }; pois: Poi[] }
export interface RiverPoint { x: number; z: number; y: number; width: number }

const MAX_HEIGHT = 640;
const CANOPY = 256;

/** The baked region as sent by C#. The same bytes drive the simulation, so both sides agree on every height. */
export class WorldData {
  readonly resolution: number;
  readonly size: number;
  readonly heights: Float32Array;
  readonly river: RiverPoint[] = [];
  readonly plants: DataView;
  readonly plantCount: number;

  constructor(readonly region: Region, heights: Uint8Array, splat: Uint8Array, plants: Uint8Array, river: Uint8Array) {
    this.size = region.size;
    this.resolution = Math.round(Math.sqrt(heights.byteLength / 2));
    const raw = new DataView(heights.buffer, heights.byteOffset, heights.byteLength);
    this.heights = new Float32Array(this.resolution ** 2);
    for (let i = 0; i < this.heights.length; i++) this.heights[i] = raw.getUint16(i * 2, true) * (MAX_HEIGHT / 65535);
    this.plants = new DataView(plants.buffer, plants.byteOffset, plants.byteLength);
    this.plantCount = plants.byteLength / 8;
    const r = new DataView(river.buffer, river.byteOffset, river.byteLength);
    for (let i = 0; i < river.byteLength; i += 16) {
      this.river.push({ x: r.getFloat32(i, true), z: r.getFloat32(i + 4, true), y: r.getFloat32(i + 8, true), width: r.getFloat32(i + 12, true) });
    }

    G.uHeightMap.value = this.heightTexture();
    G.uGroundNormal.value = this.normalTexture();
    G.uSplat.value = this.splatTexture(splat);
    G.uCanopy.value = this.canopyTexture();
    G.uWorldSize.value = this.size;
    G.uHeightRes.value = this.resolution;
  }

  height(x: number, z: number): number {
    const n = this.resolution;
    const max = n - 1.001;
    const fx = Math.min(Math.max((x / this.size + 0.5) * (n - 1), 0), max);
    const fz = Math.min(Math.max((z / this.size + 0.5) * (n - 1), 0), max);
    const xi = fx | 0, zi = fz | 0, u = fx - xi, v = fz - zi, i = zi * n + xi, h = this.heights;
    return (h[i] * (1 - u) + h[i + 1] * u) * (1 - v) + (h[i + n] * (1 - u) + h[i + n + 1] * u) * v;
  }

  /** Water surface at a position, or -Infinity on land. Mirrors WorldData.WaterLevel in C#. */
  waterLevel(x: number, z: number): number {
    const ground = this.height(x, z);
    const { lake } = this.region;
    if ((x - lake.x) ** 2 + (z - lake.z) ** 2 < lake.radius ** 2 * 1.9 && ground < lake.level) return lake.level;
    for (let i = 1; i < this.river.length; i++) {
      const a = this.river[i - 1], b = this.river[i];
      if (Math.abs(x - a.x) > 24 || Math.abs(z - a.z) > 24) continue;
      const dx = b.x - a.x, dz = b.z - a.z;
      const t = Math.min(1, Math.max(0, ((x - a.x) * dx + (z - a.z) * dz) / (dx * dx + dz * dz)));
      if (Math.hypot(a.x + dx * t - x, a.z + dz * t - z) > (a.width + (b.width - a.width) * t) * 0.75) continue;
      const level = a.y + (b.y - a.y) * t;
      if (ground < level) return level;
    }
    return -Infinity;
  }

  private heightTexture(): THREE.DataTexture {
    const texture = new THREE.DataTexture(this.heights, this.resolution, this.resolution, THREE.RedFormat, THREE.FloatType);
    texture.minFilter = texture.magFilter = THREE.NearestFilter;
    texture.needsUpdate = true;
    return texture;
  }

  private normalTexture(): THREE.DataTexture {
    const n = this.resolution, h = this.heights, cell = this.size / (n - 1);
    const data = new Uint8Array(n * n * 4);
    for (let z = 0; z < n; z++) {
      const up = Math.max(z - 1, 0) * n, down = Math.min(z + 1, n - 1) * n;
      for (let x = 0; x < n; x++) {
        const dx = h[z * n + Math.max(x - 1, 0)] - h[z * n + Math.min(x + 1, n - 1)];
        const dz = h[up + x] - h[down + x];
        const k = 1 / Math.hypot(dx, 2 * cell, dz), i = (z * n + x) * 4;
        data[i] = (dx * k * 0.5 + 0.5) * 255;
        data[i + 1] = 2 * cell * k * 255;
        data[i + 2] = (dz * k * 0.5 + 0.5) * 255;
        data[i + 3] = 255;
      }
    }
    return smooth(new THREE.DataTexture(data, n, n, THREE.RGBAFormat));
  }

  private splatTexture(splat: Uint8Array): THREE.DataTexture {
    const n = Math.sqrt(splat.byteLength / 4);
    return smooth(new THREE.DataTexture(new Uint8Array(splat), n, n, THREE.RGBAFormat));
  }

  private canopyTexture(): THREE.DataTexture {
    const cover = new Float32Array(CANOPY * CANOPY);
    const cell = this.size / CANOPY;
    for (let i = 0; i < this.plantCount; i++) {
      const kind = this.plants.getUint8(i * 8 + 4);
      if (kind > 4) continue;
      const cx = (this.plants.getInt16(i * 8, true) / 32 / this.size + 0.5) * CANOPY, cz = (this.plants.getInt16(i * 8 + 2, true) / 32 / this.size + 0.5) * CANOPY;
      const radius = [6.5, 4.5, 3, 2, 1.5][kind] / cell;
      for (let z = Math.floor(cz - radius); z <= cz + radius; z++) {
        for (let x = Math.floor(cx - radius); x <= cx + radius; x++) {
          if (x < 0 || z < 0 || x >= CANOPY || z >= CANOPY) continue;
          cover[z * CANOPY + x] += 0.55 * Math.max(0.25, 1 - Math.hypot(x + 0.5 - cx, z + 0.5 - cz) / (radius + 0.7));
        }
      }
    }
    return smooth(new THREE.DataTexture(Uint8Array.from(cover, (v) => Math.min(1, v) * 255), CANOPY, CANOPY, THREE.RedFormat));
  }
}

function smooth(texture: THREE.DataTexture): THREE.DataTexture {
  texture.minFilter = texture.magFilter = THREE.LinearFilter;
  texture.needsUpdate = true;
  return texture;
}
