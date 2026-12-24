"""Small synthesis toolkit. Every loop is built on a circular buffer, so it repeats without a seam."""
import numpy as np

RATE = 44100
rng = np.random.default_rng(19790817)


def seconds(n):
    return np.arange(int(n * RATE)) / RATE


def noise(length, shape, stereo=True):
    """Periodic noise whose spectrum follows shape(frequency)."""
    n = int(length * RATE)
    f = np.fft.rfftfreq(n, 1 / RATE)
    gain = np.nan_to_num(shape(np.maximum(f, 1)), nan=0, posinf=0)
    out = []
    for _ in range(2 if stereo else 1):
        spectrum = gain * np.exp(2j * np.pi * rng.random(len(f)))
        x = np.fft.irfft(spectrum, n)
        out.append(x / (np.abs(x).max() + 1e-9))
    return np.stack(out, 1) if stereo else out[0]


def band(low, high, tilt=0.0):
    """Smooth band-pass curve; tilt is the exponent of a 1/f slope inside the band."""
    return lambda f: (f / low) ** 2 / (1 + (f / low) ** 2) / (1 + (f / high) ** 4) * f ** -tilt


def lfo(length, cycles, depth=1.0):
    """Slow periodic movement, 0..1, from a few whole-number cycles."""
    t = np.arange(int(length * RATE)) / (length * RATE)
    x = sum(np.sin(2 * np.pi * (c * t + rng.random())) / (i + 1) for i, c in enumerate(cycles))
    x = (x - x.min()) / (x.max() - x.min())
    return 1 - depth + depth * x


def envelope(n, attack, release, sustain=1.0):
    e = np.full(n, sustain)
    a, r = min(n, int(attack * RATE)), min(n, int(release * RATE))
    if a: e[:a] *= np.sin(np.linspace(0, np.pi / 2, a)) ** 2
    if r: e[-r:] *= np.cos(np.linspace(0, np.pi / 2, r)) ** 2
    return e


def filtered(x, shape):
    n = len(x) + RATE // 4
    return np.fft.irfft(np.fft.rfft(x, n) * shape(np.maximum(np.fft.rfftfreq(n, 1 / RATE), 1)), n)[:len(x)]


class Mix:
    def __init__(self, length):
        self.length, self.n = length, int(length * RATE)
        self.dry, self.wet = np.zeros((self.n, 2)), np.zeros((self.n, 2))

    def add(self, at, x, gain=1.0, pan=0.0, send=0.25):
        """Add a mono sound at a time in seconds, wrapping past the end."""
        left, right = np.cos((pan + 1) * np.pi / 4), np.sin((pan + 1) * np.pi / 4)
        stereo = np.stack([x * left, x * right], 1) * gain
        start, done = int(at * RATE) % self.n, 0
        while done < len(stereo):
            part = stereo[done:done + self.n - start]
            self.dry[start:start + len(part)] += part * (1 - send * 0.5)
            self.wet[start:start + len(part)] += part * send
            start, done = 0, done + len(part)

    def bed(self, x, gain=1.0):
        self.dry += (x if x.ndim == 2 else np.stack([x, x], 1)) * gain

    def render(self, room=2.8, level=0.9, damp=3800, wet=1.0):
        """Mix down through a circular convolution reverb."""
        if self.wet.any():
            t = np.arange(min(self.n, int(room * 1.6 * RATE))) / RATE
            for c in range(2):
                tail = rng.standard_normal(len(t)) * np.exp(-6.9 * t / room) * np.minimum(1, t / 0.012)
                tail = filtered(tail, lambda f: 1 / (1 + (f / damp) ** 2) * (f / 160) ** 2 / (1 + (f / 160) ** 2))
                tail /= np.sqrt((tail ** 2).sum())
                self.dry[:, c] += wet * np.fft.irfft(np.fft.rfft(self.wet[:, c]) * np.fft.rfft(tail, self.n), self.n)
        return normal(self.dry, level)


def normal(x, level=0.9):
    x = x - x.mean(0)
    x = x / (np.percentile(np.abs(x), 99.95) + 1e-9)
    return np.tanh(x * 0.92) / np.tanh(0.92) * level


# ---- instruments ------------------------------------------------------------------------------------------------

def note(name):
    """Pelog degung on E: E F G B C, close to da-mi-na-ti-la."""
    pitch = {'C': 0, 'D': 2, 'E': 4, 'F': 5, 'G': 7, 'A': 9, 'B': 11}[name[0]]
    return 440 * 2 ** ((pitch + 12 * (int(name[1:]) + 1) - 69) / 12)


def bronze(f, length, partials, attack=0.002, beat=0.0):
    """Struck metal: each partial has its own ratio, strength and decay. beat detunes a twin for the gong's ombak."""
    t = seconds(length)
    x = np.zeros_like(t)
    for ratio, strength, decay in partials:
        if f * ratio > 16000: continue
        x += strength * np.exp(-t / decay) * np.sin(2 * np.pi * f * ratio * t)
        if beat: x += strength * 0.8 * np.exp(-t / decay) * np.sin(2 * np.pi * (f * ratio + beat) * t)
    return x * np.minimum(1, t / attack) * envelope(len(t), 0, 0.05)


def saron(f, length=2.4):
    strike = filtered(rng.standard_normal(int(0.02 * RATE)), band(900, 5200)) * np.linspace(1, 0, int(0.02 * RATE)) ** 2 * 0.25
    x = bronze(f, length, [(1, 1, 0.9), (2.76, 0.32, 0.35), (5.4, 0.16, 0.14), (8.9, 0.06, 0.06)])
    x[:len(strike)] += strike
    return x * 0.6


def bonang(f, length=1.8):
    return bronze(f, length, [(1, 1, 0.55), (1.52, 0.35, 0.3), (2.43, 0.25, 0.22), (3.9, 0.1, 0.1)], 0.003) * 0.6


def jenglong(f, length=5):
    return bronze(f, length, [(1, 1, 1.9), (2.02, 0.4, 1.1), (3.01, 0.16, 0.5), (4.6, 0.08, 0.25)], 0.008, 0.7) * 0.42


def gong(f=65.4, length=11):
    x = bronze(f, length, [(1, 1, 4.6), (1.49, 0.34, 2.6), (2.01, 0.55, 3), (2.74, 0.2, 1.6), (3.42, 0.14, 1.1), (4.8, 0.09, 0.6)], 0.02, 1.15)
    return x * 0.42


def suling(f, length, slide=0.0, breath=0.16, vibrato=0.012):
    """Bamboo flute: near-sine tone, late vibrato, breath noise that follows the pitch."""
    t = seconds(length)
    pitch = f * 2 ** (slide / 12 * np.exp(-t / 0.05)) * (1 + vibrato * np.sin(2 * np.pi * 5.1 * t) * np.clip((t - 0.25) * 2.2, 0, 1))
    phase = 2 * np.pi * np.cumsum(pitch) / RATE
    tone = np.sin(phase) + 0.22 * np.sin(2 * phase + 0.4) + 0.09 * np.sin(3 * phase)
    air = filtered(rng.standard_normal(len(t)), band(f * 0.9, f * 3)) * breath
    swell = envelope(len(t), 0.07, min(0.22, length * 0.4)) * (0.82 + 0.18 * np.sin(np.pi * np.clip(t / length, 0, 1)))
    return (tone + air / (np.abs(air).max() + 1e-9) * breath) * swell * 0.45


def kendang(kind='dung'):
    base, drop, decay, slap = {'dung': (82, 60, 0.22, 0.12), 'dong': (120, 50, 0.17, 0.15), 'pak': (300, 160, 0.06, 0.9), 'tak': (520, 120, 0.035, 0.7), 'taiko': (52, 46, 0.55, 0.22)}[kind]
    t = seconds(1.4 if kind == 'taiko' else 0.6)
    phase = 2 * np.pi * np.cumsum(base + drop * np.exp(-t / 0.028)) / RATE
    skin = filtered(rng.standard_normal(len(t)), band(500, 3600)) * np.exp(-t / 0.018)
    return np.sin(phase) * np.exp(-t / decay) + skin / np.abs(skin).max() * slap


def kacapi(f, length=2.6):
    """Zither string, Karplus-Strong."""
    period, n = int(RATE / f), int(length * RATE)
    x = np.zeros(n + period)
    x[:period] = filtered(rng.standard_normal(period), band(120, 3600))
    for start in range(period, n, period):
        previous = x[start - period:start]
        x[start:start + period] = (0.5 * previous + 0.5 * np.roll(previous, 1)) * 0.996
    x = x[:n]
    return x / np.abs(x).max() * envelope(n, 0.001, 0.2) * 0.6


def strings(f, length, attack=1.2, release=1.6, bright=1100, voices=7):
    """An ensemble pad: detuned saws, each slightly early or late, softened as it swells."""
    t = seconds(length)
    x = np.zeros_like(t)
    for _ in range(voices):
        detuned = f * 2 ** (rng.normal(0, 7) / 1200) * (1 + 0.0028 * np.sin(2 * np.pi * (rng.uniform(4.6, 5.8) * t + rng.random())))
        phase = np.cumsum(detuned) / RATE + rng.random()
        x += 2 * (phase % 1) - 1
    x = filtered(x / voices, lambda q: 1 / (1 + (q / bright) ** 2.4))
    return x * envelope(len(t), attack, release)


def horn(f, length, attack=0.18):
    """Brass section: harmonics open up with loudness."""
    t = seconds(length)
    swell = envelope(len(t), attack, min(0.7, length * 0.45))
    phase = 2 * np.pi * np.cumsum(f * (1 + 0.002 * np.sin(2 * np.pi * 4.8 * t))) / RATE
    return sum(np.sin(k * phase + k) * swell ** (1 + 0.35 * k) / k ** 1.1 for k in range(1, 11)) * 0.32


def choir(f, length):
    t = seconds(length)
    x = np.zeros_like(t)
    for _ in range(6):
        phase = 2 * np.pi * (np.cumsum(f * 2 ** (rng.normal(0, 9) / 1200) * (1 + 0.005 * np.sin(2 * np.pi * (5.2 * t + rng.random())))) / RATE + rng.random())
        x += sum(np.sin(k * phase) / k for k in range(1, 13))
    formants = lambda q: sum(g * np.exp(-((q - c) / w) ** 2) for c, w, g in ((520, 130, 1), (980, 160, 0.55), (2600, 300, 0.16)))
    x = filtered(x, formants)
    return x / np.abs(x).max() * envelope(len(t), 1.0, 1.4)
