import { readFileSync, writeFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { decodeSnapshot, encodeReport, FLAG, MODE } from '../core/protocol';

const contract = (name: string) => new URL(`../../../../tests/Contracts/${name}`, import.meta.url);

describe('the bytes shared with C#', () => {
  const golden = new Uint8Array(readFileSync(contract('snapshot.bin')));

  it('decodes the committed snapshot', () => {
    const s = decodeSnapshot(golden);
    expect(s.sky).toEqual({ hour: 17.5, cloud: 0.25, rain: 0.5, fog: 0.75, surge: 0.125, wind: 0.375 });
    expect([s.wetness, s.tension, s.fear, s.speedFactor, s.canSprint, s.canClimb, s.playerClip]).toEqual([0.5, 0.25, 0.75, 0.875, true, false, 8]);
    expect(s.entities).toEqual([
      { id: 1, model: 3, clip: 1, flags: FLAG.lantern | FLAG.companion, x: 10.5, y: 64, z: -20.25, yaw: 1.5, speed: 1.25 },
      { id: 230, model: 14, clip: 21, flags: FLAG.spirit, x: -300, y: 128.5, z: 512, yaw: -3, speed: 0 },
    ]);
    expect(s.events).toEqual([{ type: 'sound', name: 'gong', volume: 0.5 }, { type: 'teleport', x: 1, y: 2, z: 3, yaw: 0.5 }]);
  });

  it('decodes from the middle of a larger, unaligned buffer', () => {
    const shifted = new Uint8Array(golden.length + 7);
    shifted.set(golden, 3);
    expect(decodeSnapshot(shifted.subarray(3, 3 + golden.length))).toEqual(decodeSnapshot(golden));
  });

  it('encodes a report exactly as committed', () => {
    const bytes = encodeReport({ x: 12.5, y: 90, z: -300.25, yaw: 1.5, cameraYaw: -1, cameraPitch: 0.25, speed: 3.5, depth: 0.5, impact: 6, dt: 0.125, mode: MODE.climb, flags: 5 });
    if (process.env.IWH_UPDATE_CONTRACTS === '1') writeFileSync(contract('report.bin'), bytes);
    expect([...bytes]).toEqual([...readFileSync(contract('report.bin'))]);
  });
});
