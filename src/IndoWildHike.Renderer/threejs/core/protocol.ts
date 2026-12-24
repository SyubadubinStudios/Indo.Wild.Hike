import type { SkyState } from '../world/sky';

/** Names behind the numeric ids in snapshots. C# sends this once, so the enums live in one place. */
export interface Protocol { models: string[]; clips: string[] }

export interface EntityState { id: number; model: number; clip: number; flags: number; x: number; y: number; z: number; yaw: number; speed: number }

export const FLAG = { lantern: 1, spirit: 2, faded: 4, rod: 8, companion: 16 } as const;

export interface Snapshot {
  sky: SkyState;
  wetness: number;
  tension: number;
  fear: number;
  speedFactor: number;
  canSprint: boolean;
  canClimb: boolean;
  /** Clip the player's body is held in (sitting, cooking, sleeping), or -1 for free movement. */
  playerClip: number;
  entities: EntityState[];
  events: GameEvent[];
}

export type GameEvent =
  | { type: 'prop'; id: string; model: string; x: number; y: number; z: number; yaw: number }
  | { type: 'removeProp'; id: string }
  | { type: 'fire'; id: string; x: number; y: number; z: number; power: number }
  | { type: 'sound'; name: string; x?: number; y?: number; z?: number; volume?: number }
  | { type: 'thunder'; distance: number }
  | { type: 'teleport'; x: number; y: number; z: number; yaw: number }
  | { type: 'shake'; amount: number }
  | { type: 'focus'; x: number; y: number; z: number; on: boolean }
  | { type: 'light'; on: boolean }
  | { type: 'ghostFrame'; x: number; y: number; z: number; yaw: number; on: boolean };

export function decodeSnapshot(bytes: Uint8Array): Snapshot {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  let o = 0;
  const f = () => { const v = view.getFloat32(o, true); o += 4; return v; };
  const sky: SkyState = { hour: f(), cloud: f(), rain: f(), fog: f(), surge: f(), wind: f() };
  const wetness = f(), tension = f(), fear = f(), speedFactor = f();
  const flags = view.getUint8(o++), playerClip = view.getInt8(o++), count = view.getUint16(o, true);
  o += 2;
  const entities: EntityState[] = [];
  for (let i = 0; i < count; i++) {
    const id = view.getUint16(o, true), model = view.getUint8(o + 2), clip = view.getUint8(o + 3), entityFlags = view.getUint32(o + 4, true);
    o += 8;
    entities.push({ id, model, clip, flags: entityFlags, x: f(), y: f(), z: f(), yaw: f(), speed: f() });
  }
  const length = view.getInt32(o, true);
  o += 4;
  const events = length ? (JSON.parse(new TextDecoder().decode(bytes.subarray(o, o + length))) as GameEvent[]) : [];
  return { sky, wetness, tension, fear, speedFactor, canSprint: (flags & 1) !== 0, canClimb: (flags & 2) !== 0, playerClip, entities, events };
}

export interface PlayerReport { x: number; y: number; z: number; yaw: number; cameraYaw: number; cameraPitch: number; speed: number; depth: number; impact: number; dt: number; mode: number; flags: number }

export const MODE = { ground: 0, air: 1, swim: 2, climb: 3 } as const;
export const REPORT_FLAG = { sprinting: 1, crouching: 2, lamp: 4, firstPerson: 8 } as const;

export function encodeReport(r: PlayerReport): Uint8Array {
  const view = new DataView(new ArrayBuffer(48));
  [r.x, r.y, r.z, r.yaw, r.cameraYaw, r.cameraPitch, r.speed, r.depth, r.impact, r.dt].forEach((v, i) => view.setFloat32(i * 4, v, true));
  view.setInt32(40, r.mode, true);
  view.setInt32(44, r.flags, true);
  return new Uint8Array(view.buffer);
}
