import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { WorldData, type Region } from '../world/worldData';

const read = (name: string) => new Uint8Array(readFileSync(new URL(`../../../../tests/Contracts/${name}`, import.meta.url)));
const { region, samples } = JSON.parse(new TextDecoder().decode(read('terrain-samples.json'))) as { region: Region; samples: [number, number, number, number][] };
const world = new WorldData({ ...region, pois: [] }, read('heights.bin'), new Uint8Array(4 * 16), new Uint8Array(0), read('river.bin'));

describe('terrain', () => {
  it('has the same ground as the simulation, so nobody floats or sinks', () => {
    for (const [x, z, ground] of samples) expect(world.height(x, z)).toBeCloseTo(ground, 1);
  });

  it('agrees with the simulation about where the water is', () => {
    const wet = samples.filter(([, , , depth]) => depth > 0.05);
    expect(wet.length).toBeGreaterThan(0);
    for (const [x, z, ground, depth] of samples) {
      const level = world.waterLevel(x, z);
      if (depth > 0.05) expect(level - ground).toBeCloseTo(depth, 1);
      else expect(level - ground).toBeLessThan(0.1);
    }
  });

  it('clamps outside the valley instead of reading past the grid', () => {
    expect(world.height(-99999, 99999)).toBeCloseTo(world.height(-region.size / 2, region.size / 2), 0);
  });
});
