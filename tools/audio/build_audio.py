"""Synthesises every sound in the game: nature, creatures, interface and a gamelan degung score.

    python tools/audio/build_audio.py [name ...]

Needs numpy and ffmpeg. Output: src/IndoWildHike.Renderer/wwwroot/assets/audio/*.mp3
"""
import subprocess
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

import synth
from synth import (RATE, Mix, band, bonang, bronze, choir, envelope, filtered, gong, horn, jenglong, kacapi, kendang, lfo, noise, normal,
                   note, saron, seconds, strings, suling)

OUT = Path(__file__).parents[2] / 'src/IndoWildHike.Renderer/wwwroot/assets/audio'
PADDING = 0.25


def rng():
    return synth.rng


def sweep(start, end, length, curve=1.0, vibrato=0.0, rate=30):
    t = seconds(length)
    f = start + (end - start) * (t / length) ** curve + vibrato * np.sin(2 * np.pi * rate * t)
    return np.sin(2 * np.pi * np.cumsum(f) / RATE)


# ---- nature -----------------------------------------------------------------------------------------------------

def wind():
    low = noise(8, band(60, 420, 0.5)) * lfo(8, (1, 2, 3), 0.7)[:, None]
    leaves = noise(8, band(1600, 6500, 0.3)) * (lfo(8, (1, 3, 5), 0.9) ** 2)[:, None]
    return normal(low + leaves * 0.22, 0.7)


def rain():
    m = Mix(8)
    m.bed(noise(8, band(900, 9000, 0.25)), 0.5)
    m.bed(noise(8, band(180, 900, 0.4)), 0.22)
    for _ in range(700):  # drops landing on broad leaves
        f, n = rng().uniform(900, 3800), 0.012 + rng().random() * 0.02
        m.add(rng().random() * 8, sweep(f * 1.3, f, n) * envelope(int(n * RATE), 0.001, n * 0.8), rng().random() ** 3 * 0.55, rng().uniform(-1, 1), 0.1)
    return m.render(0.6, 0.7)


def water(length, low, high, bubbles, size):
    m = Mix(length)
    m.bed(noise(length, band(low, high, 0.5)) * lfo(length, (1, 2, 5), 0.35)[:, None], 0.6)
    for _ in range(bubbles):
        f, n = rng().uniform(*size), rng().uniform(0.03, 0.11)
        m.add(rng().random() * length, sweep(f, f * rng().uniform(1.2, 1.9), n) * envelope(int(n * RATE), 0.004, n * 0.7), rng().random() ** 2 * 0.3, rng().uniform(-0.8, 0.8), 0.15)
    return m.render(0.8, 0.7)


def river(): return water(6, 260, 2600, 420, (300, 1200))


def falls():
    return normal(noise(6, band(70, 1500, 0.45)) + noise(6, band(1200, 9000, 0.3)) * 0.35 * lfo(6, (1, 2, 3), 0.25)[:, None], 0.75)


def birds():
    m = Mix(24)
    def whistle(at, notes, pan, gain):  # cucak: rich two-tone phrases
        for start, a, b, n in notes:
            x = sweep(a, b, n, 0.7, 60, 22)
            m.add(at + start, (x + 0.2 * np.sin(2 * np.arcsin(np.clip(x, -1, 1)))) * envelope(len(x), 0.012, n * 0.4), gain, pan, 0.5)
    for _ in range(9):
        at, base, pan = rng().random() * 24, rng().uniform(1700, 2600), rng().uniform(-0.9, 0.9)
        whistle(at, [(0, base, base * 1.25, 0.16), (0.2, base * 1.3, base * 0.95, 0.22), (0.5, base * 1.1, base * 1.5, 0.12)], pan, rng().uniform(0.1, 0.34))
    for _ in range(12):  # small warblers: fast trills far off
        at, base, pan, count = rng().random() * 24, rng().uniform(3800, 5600), rng().uniform(-1, 1), rng().integers(5, 14)
        for i in range(count):
            m.add(at + i * 0.085, sweep(base * 1.12, base * 0.9, 0.05) * envelope(int(0.05 * RATE), 0.006, 0.03), 0.1, pan, 0.55)
    for at in (3.1, 15.4):  # a dove, low and slow
        for i in range(4):
            m.add(at + i * 0.62, sweep(520, 470, 0.4, 1, 6, 9) * envelope(int(0.4 * RATE), 0.06, 0.2), 0.22, -0.5 if at < 10 else 0.6, 0.6)
    return m.render(2.2, 0.6, 5200)


def insects():
    """Tonggeret: a cicada chorus that swells and stops."""
    m = Mix(16)
    for i, (f, rate) in enumerate(((4300, 92), (4720, 104), (5350, 87))):
        t = seconds(16)
        f, rate = round(f * 16) / 16, round(rate * 16) / 16
        buzz = np.sin(2 * np.pi * f * t) * (0.5 + 0.5 * np.sin(2 * np.pi * rate * t)) ** 2 * lfo(16, (1 + i, 2, 3), 0.95) ** 2
        m.add(0, buzz, 0.3, (-0.7, 0.1, 0.8)[i], 0.2)
    m.bed(noise(16, band(5200, 9000)), 0.05)
    return m.render(1.2, 0.5, 8000)


def night():
    m = Mix(24)
    for f, period, pulses, pan, gain in ((4150, 0.8, 3, -0.6, 0.22), (4620, 1.0, 2, 0.5, 0.18), (3720, 1.5, 5, 0.9, 0.12), (5100, 0.6, 1, -0.9, 0.08)):
        for at in np.arange(0, 24, period):
            for p in range(pulses):
                m.add(at + p * 0.042, sweep(f, f * 0.99, 0.032) * envelope(int(0.032 * RATE), 0.006, 0.014), gain * rng().uniform(0.7, 1), pan, 0.3)
    for _ in range(26):  # tree frogs
        at, pan, f = rng().random() * 24, rng().uniform(-0.9, 0.9), rng().uniform(620, 1050)
        for i in range(rng().integers(2, 5)):
            x = sweep(f, f * 1.35, 0.09) * envelope(int(0.09 * RATE), 0.01, 0.05)
            m.add(at + i * 0.17, x * (1 + 0.6 * np.sin(2 * np.pi * 70 * seconds(0.09))), 0.13, pan, 0.45)
    for at in (6.5, 18.2):  # an owl, once or twice a loop
        for d, n in ((0, 0.35), (0.6, 0.7)):
            m.add(at + d, sweep(390, 350, n, 1, 5, 6) * envelope(int(n * RATE), 0.09, n * 0.5), 0.3, 0.3 if at > 10 else -0.4, 0.8)
    m.bed(noise(24, band(120, 500, 0.5)), 0.03)
    return m.render(2.4, 0.6, 5200)


def fire():
    m = Mix(6)
    m.bed(noise(6, band(50, 380, 0.4)) * lfo(6, (2, 5, 9), 0.5)[:, None], 0.35)
    for _ in range(230):
        n = rng().uniform(0.002, 0.012)
        m.add(rng().random() * 6, filtered(rng().standard_normal(int(n * RATE)), band(700, 7500)) * np.linspace(1, 0, int(n * RATE)) ** 2, rng().random() ** 4 * 5, rng().uniform(-0.5, 0.5), 0.12)
    return m.render(0.5, 0.75)


def fog():
    """Napas Kabut: breath, a rubbed gong and voices just below hearing."""
    m = Mix(20)
    for i in range(4):
        n = 4.4
        breath = filtered(rng().standard_normal(int(n * RATE)), band(260 + 60 * i, 1100)) * envelope(int(n * RATE), 1.9, 2.2)
        m.add(i * 5, breath / np.abs(breath).max(), 0.5, (-0.7, 0.7)[i % 2], 0.6)
    for at, f in ((0, note('E2')), (10, note('F2'))):
        m.add(at, strings(f, 12, 4, 5, 420), 0.5, 0, 0.7)
        m.add(at + 2, choir(f * 4, 8), 0.16, 0.3, 0.9)
    return m.render(4.5, 0.6)


def heartbeat():
    m = Mix(2.4)
    for i in range(3):
        for delay, gain in ((0, 1), (0.2, 0.7)):
            t = seconds(0.22)
            m.add(0.05 + i * 0.8 + delay, np.sin(2 * np.pi * np.cumsum(44 + 38 * np.exp(-t / 0.03)) / RATE) * np.exp(-t / 0.055), gain, 0, 0.05)
    return m.render(0.3, 0.85)


# ---- score: gamelan degung with orchestra -------------------------------------------------------------------------

SULING = [  # (beat, note, beats, slide) over 16 beats
    [(0, 'B5', 2.5, -2), (2.5, 'C6', .5, 0), (3, 'B5', 1, 0), (4, 'G5', 3, 1), (8, 'F5', 1, -1), (9, 'G5', 1, 0), (10, 'B5', 3.5, -2)],
    [(1, 'E6', 2.5, -4), (3.5, 'C6', .5, 0), (4, 'B5', 3, 1), (8, 'C6', 1, 0), (9, 'B5', 1, 0), (10, 'G5', 1.5, 0), (11.5, 'F5', .5, 0), (12, 'E5', 3.5, 1)],
    [(0, 'G5', 1.5, -2), (1.5, 'F5', .5, 0), (2, 'E5', 3, 1), (6, 'F5', 1, 0), (7, 'G5', 1, 0), (8, 'B5', 2, -2), (10, 'C6', 1, 0), (11, 'B5', 4, 1)],
]


def colotomy(m, beat, bars, melody, saron_gain, reverb=0.5, every=2):
    """The gamelan skeleton: gong closes each 16-beat cycle, jenglong marks fours, saron carries the tune, bonang fills."""
    for bar in range(bars):
        start = bar * 16 * beat
        m.add(start, gong(note('C2')), 0.9, 0, 0.5)
        m.add(start + 8 * beat, gong(note('G2'), 7), 0.35, 0.2, 0.5)
        for i, name in enumerate(('E3', 'G3', 'F3', 'B2')):
            m.add(start + i * 4 * beat, jenglong(note(name)), 0.55, -0.3 + 0.2 * i, reverb)
        line = melody[bar % len(melody)]
        for i, name in enumerate(line):
            if name == '-': continue
            m.add(start + i * every * beat + rng().normal(0, 0.006), saron(note(name)), saron_gain, 0.35, reverb)
            m.add(start + (i + 0.5) * every * beat + rng().normal(0, 0.006), bonang(note(name[0] + str(int(name[1:]) + 1))), saron_gain * 0.42, -0.45, reverb)


def play_suling(m, beat, start, phrase, gain, octave=0, pan=-0.1):
    for at, name, length, slide in phrase:
        m.add(start + at * beat, suling(note(name) * 2 ** octave, length * beat + 0.12, slide), gain, pan, 0.7)


def calm():
    m = Mix(48)
    colotomy(m, 1, 3, [('E5', 'G5', 'B5', 'G5', 'F5', 'E5', 'F5', 'G5'), ('C6', 'B5', 'G5', 'B5', 'C6', 'B5', 'G5', 'E5'), ('G5', 'F5', 'E5', 'F5', 'G5', 'B5', 'C6', 'B5')], 0.2)
    for i, chord in enumerate((('E3', 'B3', 'G4'), ('C3', 'G3', 'E4'), ('F3', 'C4', 'G4'), ('C3', 'G3', 'B3'), ('E3', 'G3', 'B3'), ('G2', 'B3', 'E4'))):
        for j, name in enumerate(chord): m.add(i * 8 - 1, strings(note(name), 10.5, 3, 3.5, 900), 0.15, -0.5 + 0.5 * j, 0.6)
    for i, phrase in enumerate(SULING):
        play_suling(m, 1, i * 16, phrase, 0.3, -1 if i == 2 else 0)
    return m.render(3.6, 0.72)


def village():
    m = Mix(32)
    pattern = ('E4', 'B4', 'G4', 'B4', 'F4', 'C5', 'G4', 'C5')
    roots = ('E3', 'C3', 'F3', 'G3', 'E3', 'C3', 'F3', 'E3')
    for bar in range(8):
        m.add(bar * 4, kacapi(note(roots[bar]), 3.6), 0.5, -0.2, 0.3)
        for i in range(8):
            name = pattern[(i + bar * 2) % 8]
            m.add(bar * 4 + i * 0.5 + rng().normal(0, 0.008), kacapi(note(name), 2), 0.3 + 0.1 * (i % 2 == 0), 0.25, 0.35)
        for at, kind, gain in ((0, 'dung', 0.4), (1.5, 'tak', 0.12), (2, 'dong', 0.3), (3, 'pak', 0.1), (3.5, 'dung', 0.25)):
            m.add(bar * 4 + at, kendang(kind), gain, 0.1, 0.25)
    for bar in range(2): m.add(bar * 16, gong(note('C2')), 0.5, 0, 0.5)
    play_suling(m, 1, 0, SULING[0], 0.32, 0, 0.1)
    play_suling(m, 1, 16, SULING[1], 0.32, 0, 0.1)
    return m.render(1.9, 0.7)


def tension():
    m = Mix(32)
    for at, f in ((0, 'E2'), (8, 'F2'), (16, 'E2'), (24, 'B1')):
        m.add(at - 1, strings(note(f), 11, 3.5, 3.5, 380, 9), 0.6, 0, 0.4)
        m.add(at + 1, strings(note(f) * 2 ** (13 / 12), 8, 4, 3, 520), 0.2, 0.6, 0.7)  # a semitone rub
    for at, name in ((3, 'F6'), (11, 'E6'), (19, 'C6'), (22, 'B5'), (28, 'F6')):  # bowed metal, played backwards
        m.add(at, bronze(note(name), 3, [(1, 1, 1.1), (2.76, 0.3, 0.6)])[::-1], 0.14, rng().uniform(-0.9, 0.9), 0.9)
    for beat in range(16):
        m.add(beat * 2, kendang('taiko'), 0.5 if beat % 4 == 0 else 0.22, 0, 0.45)
        m.add(beat * 2 + 0.36, kendang('taiko'), 0.16, 0, 0.45)
    for at in (6, 21): m.add(at, choir(note('E4'), 6), 0.12, -0.4, 0.95)
    m.add(0, gong(note('E1') * 1.5, 12), 0.7, 0, 0.6)
    return m.render(4.2, 0.72)


def chase():
    beat = 0.5  # 120 bpm, 32 beats
    m = Mix(16)
    kotekan = ('E5', 'F5', 'B4', 'F5', 'E5', 'C5', 'B4', 'C5')
    for step in range(128):
        at, accent = step * beat / 4, step % 4 == 0
        kind = {0: 'dung', 3: 'dung', 6: 'dong', 8: 'pak', 10: 'dung', 12: 'dong', 14: 'tak'}.get(step % 16)
        if kind: m.add(at, kendang(kind), 0.55 if accent else 0.38, 0.15, 0.2)
        if step % 2 == 0: m.add(at, saron(note(kotekan[(step // 2) % 8]), 0.7), 0.16, 0.5, 0.25)
        else: m.add(at, bonang(note(kotekan[(step // 2 + 3) % 8]) * 2, 0.6), 0.09, -0.5, 0.25)
    for bar in range(8):
        m.add(bar * 2, kendang('taiko'), 1, 0, 0.35)
        m.add(bar * 2 + 1.25, kendang('taiko'), 0.7, 0, 0.35)
        root = ('E2', 'E2', 'F2', 'E2', 'E2', 'G2', 'F2', 'B1')[bar]
        for i in range(8): m.add(bar * 2 + i * 0.25, strings(note(root) * 2, 0.24, 0.01, 0.1, 1500), 0.3 if i % 4 else 0.42, -0.4, 0.2)
        if bar % 2 == 0:
            for name in (root, root[0] + str(int(root[1]) + 1)): m.add(bar * 2, horn(note(name), 1.7), 0.4, 0.2, 0.45)
    for at in (0, 8): m.add(at, gong(note('E2'), 8), 0.7, 0, 0.4)
    return m.render(1.8, 0.8)


def theme():
    """The title music: suling alone in the mist, then the whole valley. 64 seconds, 75 bpm."""
    beat = 0.8
    m = Mix(64)
    chords = [('E2', 'B3', 'E4', 'G4'), ('C2', 'G3', 'E4', 'C5'), ('F2', 'C4', 'F4', 'G4'), ('G2', 'B3', 'E4', 'B4'), ('C2', 'G3', 'C4', 'E5'), ('E2', 'B3', 'G4', 'B4'), ('F2', 'C4', 'G4', 'C5'), ('E2', 'B3', 'E4', 'B4'),
              ('C2', 'G3', 'E4', 'C5'), ('E2', 'B3', 'G4', 'E5')]
    size = 8 * beat
    for i, chord in enumerate(chords):
        power = (0.4, 0.5, 0.6, 0.75, 1, 1, 1, 1, 0.7, 0.45)[i]
        for j, name in enumerate(chord):
            m.add(i * size - 0.4, strings(note(name), size + 1.6, 1.1, 1.8, 700 + 1100 * power), 0.17 * power, -0.6 + 0.4 * j, 0.5)
        if 3 <= i <= 7:
            m.add(i * size, choir(note(chord[2]), size + 0.8), 0.2 * power, 0.2, 0.7)
            m.add(i * size, horn(note(chord[0]) * 2, size * 0.85, 0.5), 0.2 * power, -0.2, 0.5)
            for b, kind, gain in ((0, 'taiko', 1), (3, 'taiko', 0.5), (4, 'taiko', 0.8), (6, 'taiko', 0.45), (7, 'taiko', 0.6), (7.5, 'taiko', 0.7)):
                m.add(i * size + b * beat, kendang(kind), gain * 0.62 * power, 0, 0.4)
            for step in range(16):
                m.add(i * size + step * beat / 2, kendang(('dung', 'tak', 'tak', 'dong', 'tak', 'dung', 'tak', 'pak')[step % 8]), 0.2, 0.3, 0.25)
                m.add(i * size + step * beat / 2, saron(note(('E5', 'G5', 'B5', 'C6', 'B5', 'G5', 'F5', 'G5')[(step + i) % 8]), 1.4), 0.12, 0.45, 0.4)
        if i % 2 == 0: m.add(i * size, gong(note('C2')), 0.9 * max(power, 0.6), 0, 0.5)
        for b in (0, 4): m.add(i * size + b * beat, jenglong(note(chord[0]) * 2), 0.3, -0.3, 0.5)
    melody = [(0, 'E5', 3, -2), (3, 'G5', 1, 0), (4, 'B5', 4, -1), (8, 'C6', 2, 0), (10, 'B5', 2, 0), (12, 'G5', 4, 1), (17, 'F5', 1, 0), (18, 'G5', 2, 0), (20, 'B5', 4, -2), (24, 'E6', 4, -3), (28, 'C6', 2, 0), (30, 'B5', 2, 0)]
    play_suling(m, beat, 0, melody, 0.34)
    for at, name, length, slide in melody:  # the tune returns in full orchestra
        start = 32 * beat + at * beat
        m.add(start, strings(note(name), length * beat + 0.7, 0.14, 0.6, 3000, 11), 0.2, 0.1, 0.5)
        m.add(start, horn(note(name) / 2, length * beat + 0.3, 0.1), 0.24, -0.1, 0.45)
    play_suling(m, beat, 64 * beat, SULING[1], 0.3)
    return m.render(3.4, 0.85, 4600)


# ---- one-shots ----------------------------------------------------------------------------------------------------

def burst(length, shape, decay, gain=1.0):
    t = seconds(length)
    x = filtered(rng().standard_normal(len(t)), shape)
    return x / np.abs(x).max() * np.exp(-t / decay) * np.minimum(1, t / 0.003) * gain


def join(length, *parts):
    out = np.zeros(int(length * RATE))
    for at, x in parts:
        start = int(at * RATE)
        x = x[:len(out) - start]
        out[start:start + len(x)] += x
    return normal(out, 0.8)


def room(x, tail=1.6, length=None, wet=0.5):
    """Reverb for a single sound, with silence after it so nothing wraps."""
    m = Mix((length or len(x) / RATE) + tail * 1.3)
    m.add(0, x, 1, 0, wet)
    return m.render(tail, 0.85)


def step(i):
    return lambda: join(0.32, (0, burst(0.2, band(90, 600), 0.035)), (0.03 + 0.01 * i, burst(0.26, band(1100 + 300 * i, 5200), 0.05, 0.4)), (0.09, burst(0.2, band(600, 3000), 0.03, 0.25)))


def splash(i):
    drops = [(0.08 + rng().random() * 0.4, sweep(f := rng().uniform(500, 1500), f * 1.5, 0.05) * envelope(int(0.05 * RATE), 0.005, 0.035) * 0.3) for _ in range(9)]
    return join(0.7, (0, burst(0.7, band(300 + 150 * i, 3200), 0.12)), *drops)


def thunder():
    t = seconds(7)
    roll = filtered(rng().standard_normal(len(t)), band(28, 170, 0.4))
    swell = sum(g * np.exp(-np.maximum(t - a, 0) / d) * (t > a) for a, g, d in ((0, 1, 0.5), (0.5, 0.8, 0.9), (1.4, 0.65, 1.1), (2.7, 0.4, 1.4)))
    crack = burst(7, band(300, 4500), 0.13, 0.45)
    x = roll / np.abs(roll).max() * swell * np.minimum(1, t / 0.02) + crack
    return normal(x * envelope(len(t), 0, 2), 0.95)


def shutter():
    return join(0.22, (0, burst(0.05, band(1800, 8000), 0.006)), (0.008, burst(0.08, band(300, 1400), 0.012, 0.5)), (0.085, burst(0.05, band(1500, 7000), 0.008, 0.8)))


def whistle():
    parts = [(0, sweep(1500, 2350, 0.28, 0.5) * envelope(int(0.28 * RATE), 0.03, 0.08)), (0.34, sweep(2350, 1750, 0.5, 1.4, 18, 6) * envelope(int(0.5 * RATE), 0.03, 0.25))]
    return room(join(0.9, *parts), 2.2)


def gong_hit(): return room(gong(note('C2'), 8), 3, wet=0.4)


def pickup(): return join(0.35, (0, burst(0.12, band(700, 4200), 0.03, 0.6)), (0.05, bonang(note('E6'), 0.3) * 0.5))


def page(): return join(0.42, (0, burst(0.3, band(1200, 7000), 0.09, 0.7) * np.linspace(0.2, 1, int(0.3 * RATE))), (0.2, burst(0.2, band(700, 5200), 0.04)))


def confirm(): return room(bonang(note('B5'), 0.6) + np.pad(bonang(note('E6'), 0.5), (int(0.1 * RATE), 0)), 0.9, wet=0.3)


def success():
    return room(join(2.4, *[(i * 0.13, saron(note(n), 1.6)) for i, n in enumerate(('E5', 'G5', 'B5', 'C6', 'E6'))], (0.65, gong(note('C3'), 1.7) * 0.6)), 1.8, wet=0.4)


def fail(): return room(join(1.4, (0, saron(note('F5'), 1.2)), (0.18, saron(note('E5'), 1.2)), (0.4, jenglong(note('B2'), 1))), 1.4, wet=0.4)


def laugh():
    """Kuntilanak: a rising, breathy laugh that starts close and ends far away."""
    parts, at = [], 0.0
    for i in range(11):
        n = 0.15 + 0.012 * i
        t = seconds(n)
        f = (560 + 46 * i) * (1.25 - 0.4 * t / n) * (1 + 0.02 * np.sin(2 * np.pi * 27 * t))
        phase = 2 * np.pi * np.cumsum(f) / RATE
        voice = filtered(sum(np.sin(k * phase) / k for k in range(1, 9)), lambda q: np.exp(-((q - 1100) / 520) ** 2) + 0.4 * np.exp(-((q - 2900) / 500) ** 2) + 0.12)
        air = burst(n, band(1500, 6500), 0.2, 0.18)
        parts.append((at, (voice / np.abs(voice).max() + air) * envelope(len(t), 0.02, n * 0.5) * (1 - i * 0.055)))
        at += n + 0.035 + 0.006 * i
    return room(join(at + 0.2, *parts), 4.2, wet=1.0)


def growl():
    t = seconds(2.6)
    wobble = np.cumsum(47 + 9 * np.sin(2 * np.pi * 1.3 * t) + rng().normal(0, 5, len(t))) / RATE
    x = np.tanh(3 * (2 * (wobble % 1) - 1)) * (0.6 + 0.4 * np.sin(2 * np.pi * 23 * t))
    x = filtered(x, lambda q: np.exp(-((q - 190) / 130) ** 2) + 0.6 * np.exp(-((q - 460) / 150) ** 2) + 0.12 * np.exp(-((q - 1300) / 500) ** 2))
    return room((x / np.abs(x).max() + burst(2.6, band(200, 1500), 1.2, 0.2)) * envelope(len(t), 0.25, 1.2), 1.4, wet=0.35)


def gibbon():
    """The female Javan gibbon's great call: long rising notes that quicken into a trill."""
    parts, at = [], 0.0
    for i in range(13):
        n = max(0.12, 0.8 - 0.065 * i)
        peak = 1350 + 45 * min(i, 7)
        x = sweep(620 + 25 * i, peak, n, 1.6)
        parts.append((at, (x + 0.18 * np.sin(2 * np.arcsin(np.clip(x, -1, 1)))) * envelope(len(x), n * 0.3, n * 0.25) * (0.5 + 0.5 * min(1, i / 5))))
        at += n + max(0.03, 0.3 - 0.03 * i)
    return room(join(at + 0.2, *parts), 3.4, wet=0.9)


def eagle():
    parts = [(i * 0.42, sweep(2500, 3500, 0.34, 0.35, 45, 38) * envelope(int(0.34 * RATE), 0.02, 0.16) * (1 - 0.18 * i)) for i in range(3)]
    return room(join(1.5, *parts), 3, wet=0.8)


def kijang():
    """Muntjac: a hoarse single bark."""
    t = seconds(0.34)
    phase = 2 * np.pi * np.cumsum(620 - 700 * t) / RATE
    x = np.tanh(2.5 * sum(np.sin(k * phase) / k for k in range(1, 7))) + burst(0.34, band(600, 3000), 0.12, 0.8)
    return room(filtered(x, band(350, 2300)) * envelope(len(t), 0.012, 0.2), 1.8, wet=0.6)


def cast(): return join(0.9, (0, burst(0.35, band(900, 5200), 0.12, 0.6) * np.sin(np.linspace(0, np.pi, int(0.35 * RATE)))), (0.6, burst(0.3, band(350, 2600), 0.05)))


def reel(): return join(0.7, *[(i * 0.045, burst(0.02, band(1800, 6500), 0.004, 0.7 + 0.3 * (i % 2))) for i in range(14)])


def bite(): return join(0.6, (0, burst(0.3, band(300, 2600), 0.06)), (0.12, sweep(900, 500, 0.12) * envelope(int(0.12 * RATE), 0.005, 0.08) * 0.6), (0.2, bonang(note('B5'), 0.4) * 0.5))


def sizzle(): return normal(burst(1.6, band(2200, 9500), 0.7) * (0.6 + 0.4 * rng().random(int(1.6 * RATE))), 0.6)


def build(): return join(1.1, *[(at, burst(0.2, band(180, 1500), 0.03, g) + burst(0.2, band(1500, 5000), 0.012, 0.35 * g)) for at, g in ((0, 0.8), (0.28, 1), (0.52, 0.7), (0.76, 1))])


def whisper():
    """Consonants without words, crossing from ear to ear."""
    m = Mix(4.5)
    for i in range(16):
        n, c = rng().uniform(0.07, 0.22), rng().uniform(1400, 4200)
        x = filtered(rng().standard_normal(int(n * RATE)), lambda q: np.exp(-((q - c) / 700) ** 2))
        m.add(0.12 + i * 0.16, x / np.abs(x).max() * envelope(len(x), n * 0.3, n * 0.5), 0.5, np.sin(i * 0.7), 0.6)
    return m.render(1.5, 0.6)


LOOPS = {f.__name__: f for f in (wind, rain, river, falls, birds, insects, night, fire, fog, heartbeat, calm, tension, chase, village, theme)}
ONE_SHOTS = {'step1': step(0), 'step2': step(1), 'step3': step(2), 'splash1': lambda: splash(0), 'splash2': lambda: splash(1), 'gong': gong_hit,
             **{f.__name__: f for f in (thunder, shutter, whistle, pickup, page, confirm, success, fail, laugh, growl, gibbon, eagle, kijang, cast, reel, bite, sizzle, build, whisper)}}


def make(name):
    # Seed by name so rebuilding one sound never changes another.
    synth.rng = np.random.default_rng([ord(c) for c in name])
    if name in LOOPS:
        x, pad = LOOPS[name](), int(PADDING * RATE)
        x = np.concatenate([x[-pad:], x, x[:pad]])
    else:
        x = ONE_SHOTS[name]()
    music = name in ('calm', 'tension', 'chase', 'village', 'theme')
    data = (np.clip(x, -1, 1) * 32767).astype('<i2')
    channels = data.shape[1] if data.ndim == 2 else 1
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 's16le', '-ar', str(RATE), '-ac', str(channels), '-i', '-', '-c:a', 'libmp3lame', '-b:a', '128k' if music else '80k', str(OUT / f'{name}.mp3')],
                   input=data.tobytes(), check=True)
    return name, len(x) / RATE, float(np.sqrt((x ** 2).mean()))


if __name__ == '__main__':
    OUT.mkdir(parents=True, exist_ok=True)
    names = sys.argv[1:] or [*LOOPS, *ONE_SHOTS]
    with ProcessPoolExecutor(3) as pool:
        for name, length, level in pool.map(make, names):
            print(f'{name:10} {length:6.2f}s  rms {level:.3f}', flush=True)
