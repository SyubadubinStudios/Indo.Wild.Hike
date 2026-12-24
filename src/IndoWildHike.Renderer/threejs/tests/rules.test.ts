import * as THREE from 'three';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { outOfTheWay } from '../actors/crowd';
import { QUALITY, qualityFor } from '../core/quality';
import { Input } from '../player/input';

const v = (x: number, y: number, z: number) => new THREE.Vector3(x, y, z);

describe('people in front of the camera', () => {
  const eye = v(0, 1.8, -4), player = v(0, 0, 0);
  it('dissolves someone between the lens and the player', () => expect(outOfTheWay(v(0, 0, -2), eye, player)).toBeLessThan(0.2));
  it('leaves someone beside the player alone', () => expect(outOfTheWay(v(2.2, 0, 0), eye, player)).toBe(1));
  it('leaves someone beyond the player alone', () => expect(outOfTheWay(v(0, 0, 6), eye, player)).toBe(1));
  it('never hides a subject from the photo camera, which is where the player is', () => expect(outOfTheWay(v(0, 0, 9), v(0, 1.6, 0), v(0, 0, 0))).toBe(1));
});

describe('graphics quality', () => {
  it.each([
    ['ANGLE (Intel, Intel(R) UHD Graphics 620 Direct3D11)', 'medium'], ['ANGLE (Intel, Intel(R) HD Graphics 4000 Direct3D11)', 'low'],
    ['ANGLE (NVIDIA, NVIDIA GeForce RTX 3060)', 'high'], ['ANGLE (NVIDIA, NVIDIA GeForce RTX 4080)', 'ultra'],
    ['ANGLE (Apple, Apple M1)', 'high'], ['llvmpipe (LLVM 19)', 'low'], ['', 'medium'],
  ])('%s starts at %s', (adapter, preset) => expect(qualityFor(adapter)).toBe(preset));

  it('never gets cheaper as presets go up', () => {
    const order = [QUALITY.low, QUALITY.medium, QUALITY.high, QUALITY.ultra];
    for (const key of ['pixelRatio', 'shadowSize', 'treeNear', 'treeMid', 'grassCount', 'rain', 'anisotropy'] as const)
      for (let i = 1; i < order.length; i++) expect(order[i][key], key).toBeGreaterThanOrEqual(order[i - 1][key]);
  });
});

describe('input', () => {
  let page: EventTarget & { pointerLockElement: object | null; exitPointerLock(): void };
  let input: Input, commands: string[];
  const key = (type: string, code: string, repeat = false) => window.dispatchEvent(Object.assign(new Event(type), { code, repeat }));

  beforeEach(() => {
    page = Object.assign(new EventTarget(), { pointerLockElement: null, exitPointerLock() { page.pointerLockElement = null; } });
    vi.stubGlobal('window', new EventTarget());
    vi.stubGlobal('document', page);
    vi.stubGlobal('navigator', {});
    vi.stubGlobal('HTMLInputElement', class {});
    vi.stubGlobal('HTMLTextAreaElement', class {});
    commands = [];
    input = new Input(Object.assign(new EventTarget(), { requestPointerLock: () => { page.pointerLockElement = {}; } }) as unknown as HTMLElement, (command, pressed) => { if (pressed) commands.push(command); });
  });
  afterEach(() => vi.unstubAllGlobals());

  it('turns held keys into movement and forgets them when the window loses focus', () => {
    key('keydown', 'KeyW');
    key('keydown', 'KeyD');
    input.poll();
    expect([input.moveX, input.moveY]).toEqual([1, 1]);
    window.dispatchEvent(new Event('blur'));
    input.poll();
    expect([input.moveX, input.moveY]).toEqual([0, 0]);
  });

  it('sends one command per press, however long the key is held', () => {
    key('keydown', 'KeyE');
    key('keydown', 'KeyE', true);
    expect(commands).toEqual(['interact']);
  });

  it('pauses once when Escape releases the mouse, not twice', () => {
    input.setEnabled(true);
    page.pointerLockElement = null;
    page.dispatchEvent(new Event('pointerlockchange'));
    key('keydown', 'Escape');
    expect(commands).toEqual(['pause']);
  });

  it('stops listening after dispose', () => {
    input.dispose();
    key('keydown', 'KeyE');
    expect(commands).toEqual([]);
  });
});
