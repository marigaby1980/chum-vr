"""The workbench that sounds.py builds with: sources, filters, and the wet, cracking, creaking and roaring that most sounds here are layered from.

Everything takes a numpy random generator first where chance is involved, so that a sound is the same every time it is made.
Times are in seconds, frequencies in Hz. Nothing here is normalised; finish() does that once at the end."""
import numpy as np
from scipy.signal import butter, fftconvolve, sosfilt

SR = 44100
TAU = 2 * np.pi

# ---------------------------------------------------------------- time

def count(d): return max(1, int(round(d * SR)))
def clock(d): return np.arange(count(d)) / SR
def fade(d, tau, attack=.0015):
    """Quick linear attack, exponential decay."""
    t = clock(d)
    return np.minimum(1, t / attack) * np.exp(-np.maximum(0, t - attack) / tau)
def curve(d, *points):
    """Straight lines through (time as a share of d, value)."""
    x, y = zip(*points)
    return np.interp(clock(d) / d, x, y)
def swell(d, *points):
    """Like curve but rounded, for things that breathe."""
    c = curve(d, *points); k = max(3, count(d) // 24)
    w = np.hanning(k); return fftconvolve(np.pad(c, k, 'edge'), w / w.sum(), 'same')[k:-k]
def wander(r, d, rate, lo=0., hi=1.):
    """Smooth random movement, changing direction about rate times a second."""
    n = max(4, int(d * rate) + 3); p = r.uniform(lo, hi, n); x = np.linspace(0, n - 1.001, count(d)); i = x.astype(int); f = x - i
    f = f * f * (3 - 2 * f)
    return p[i] * (1 - f) + p[np.minimum(i + 1, n - 1)] * f

def mix(*layers):
    """Each layer is (sound, gain) or (sound, gain, start)."""
    end = max(len(l[0]) + count(l[2] if len(l) > 2 else 0) for l in layers); out = np.zeros(end + 1)
    for l in layers:
        at = int((l[2] if len(l) > 2 else 0) * SR); out[at:at + len(l[0])] += l[0] * l[1]
    return out
def unit(x): return x / (np.abs(x).max() + 1e-9)

# ---------------------------------------------------------------- sources and filters

def noise(r, d): return r.standard_normal(count(d)) * .35
def low(x, f, order=2): return sosfilt(butter(order, min(f, SR * .49), 'low', fs=SR, output='sos'), x)
def high(x, f, order=2): return sosfilt(butter(order, f, 'high', fs=SR, output='sos'), x)
def band(x, a, b, order=2): return sosfilt(butter(order, [a, min(b, SR * .49)], 'band', fs=SR, output='sos'), x)
def drive(x, k): return np.tanh(x * k) / np.tanh(k)

def ring(x, modes):
    """Lets something resonate: modes are (Hz, seconds to die away, strength). Wood, bone, metal and throats are all lists of modes."""
    d = max(m[1] for m in modes) * 6; t = clock(d); ir = np.zeros(len(t))
    for f, tau, a in modes: ir += a * np.sin(TAU * f * t) * np.exp(-t / tau) * min(1., .004 / tau) ** .5
    return fftconvolve(x, ir)

def shaped(x, gain, size=1024):
    """Filters that move: gain(frequencies, times) gives a table, one row per time."""
    hop = size // 4; w = np.hanning(size + 1)[:-1]; pad = np.concatenate([np.zeros(size), x, np.zeros(size * 2)]); n = (len(pad) - size) // hop
    frames = np.lib.stride_tricks.sliding_window_view(pad, size)[::hop][:n] * w
    f = np.fft.rfftfreq(size, 1 / SR); t = (np.arange(n) * hop + size / 2 - size) / SR
    y = np.fft.irfft(np.fft.rfft(frames) * gain(np.maximum(f, 10)[None], t[:, None]), size) * w
    out = np.zeros(len(pad))
    for k in range(4):
        part = y[k::4].reshape(-1); at = k * hop; out[at:at + len(part)] += part
    return out[size:size + len(x)] / 1.5
def along(c, t):
    """Reads a curve (or constant) at the times shaped() asks for."""
    return c if np.isscalar(c) else np.interp(t, np.arange(len(c)) / SR, c)
def moving(x, centre, octaves=.6): return shaped(x, lambda f, t: np.exp(-.5 * (np.log2(f / along(centre, t)) / octaves) ** 2))
def closing(x, cut, steep=4): return shaped(x, lambda f, t: 1 / (1 + (f / along(cut, t)) ** steep))
def throat(x, *formants, floor=.02, size=2048):
    """Formants (Hz or curve, width in octaves, strength): shapes a buzz into a voice, however big the mouth."""
    return shaped(x, lambda f, t: floor + sum(a * np.exp(-.5 * (np.log2(f / along(c, t)) / w) ** 2) for c, w, a in formants), size)

def tone(f, d=None):
    f = np.full(count(d), float(f)) if np.isscalar(f) else f
    return np.sin(TAU * np.cumsum(f) / SR)
def buzz(r, f, sharp=20, rough=.02, sub=0., shimmer=.15):
    """Vocal folds: one smooth pulse per cycle. sub makes every other pulse weaker, which is what turns a voice into a growl."""
    f = f * (1 + rough * wander(r, len(f) / SR, 45, -1, 1)); p = np.cumsum(f) / SR; k = p.astype(int)
    a = (1 - shimmer * r.random(k[-1] + 2)[k]) * (1 - sub * (k % 2))
    x = (.5 + .5 * np.cos(TAU * p)) ** sharp * a
    return high(x, 15, 1) * (sharp ** .25)

def thump(f0, f1, tau, click=.15, warm=1.6):
    """A body hitting something: a sine that falls in pitch, bent so that small speakers still have something to play."""
    d = tau * 6; t = clock(d); f = f1 + (f0 - f1) * np.exp(-t / (tau * .45))
    x = drive(np.sin(TAU * np.cumsum(f) / SR) * fade(d, tau, .001), warm); k = min(len(x), 90)
    x[:k] += click * np.hanning(2 * k)[k:] * np.sin(np.arange(k) * .9); return x

def pops(r, d, rate, tau=.001, spread=1.):
    """Many tiny impacts: rate is per second, a number or a curve. Sand, sparks, fibres and fat all sound like this at different sizes."""
    n = count(d); p = (np.full(n, rate) if np.isscalar(rate) else rate) / SR; hits = r.random(n) < p
    x = hits * r.standard_normal(n) * np.exp(spread * r.standard_normal(n) * .6); g = r.standard_normal(count(tau * 6)) * fade(tau * 6, tau, .0001)
    return fftconvolve(x, g)[:n]

def scatter(r, d, n, make, when=None):
    """n small sounds from make(), at random moments; when maps 0..1 to a share of d (bend it to crowd one end)."""
    out = np.zeros(count(d) + SR)
    for _ in range(n):
        u = r.random(); at = int((when(u) if when else u) * d * SR); g = make(); g = g[:len(out) - at]; out[at:at + len(g)] += g
    return out[:count(d)]

# ---------------------------------------------------------------- recurring materials

def bubble(r, f, tau, rise=.6):
    """Air under water rings like a small bell that slides upwards."""
    d = tau * 5; t = clock(d); return np.sin(TAU * f * (t + rise * t * t / (2 * d))) * fade(d, tau, min(.004, tau / 4)) * r.uniform(.4, 1)
def bubbles(r, d, n, lo, hi, when=None): return scatter(r, d, n, lambda: bubble(r, lo * (hi / lo) ** r.random(), r.uniform(.006, .03) * (600 / lo) ** .4, r.uniform(.2, 1.2)), when)
def drops(r, d, n, when=lambda u: u ** 1.8, lo=1300, hi=5200): return scatter(r, d, n, lambda: bubble(r, lo * (hi / lo) ** r.random(), r.uniform(.0025, .009), r.uniform(.3, 1.5)) * r.uniform(.2, 1), when)

def crack(r, size=1.):
    """Something hard giving way: a handful of impulses within a hundredth of a second, ringing briefly in the bone."""
    x = np.zeros(count(.03)); x[(r.uniform(0, .011, 5) * SR).astype(int)] = r.uniform(.4, 1, 5) * r.choice([-1, 1], 5); x[0] = 1.3
    x[:44] += r.standard_normal(44) * .5
    modes = [(r.uniform(700, 1500) / size, .011 * size, .8), (r.uniform(1700, 2600) / size, .008 * size, .9), (r.uniform(3000, 4600), .005, .7), (r.uniform(5200, 7500), .003, .5)]
    return mix((unit(ring(x, modes)), .8), (thump(330 / size, 150 / size, .016 * size, 0), .55), (unit(high(x, 2500)), .35))
def splinters(r, d, n, size=1., when=lambda u: u ** 1.7): return scatter(r, d, n, lambda: crack(r, size * r.uniform(.4, .8)) * r.uniform(.08, .5), when)

def rip(r, d, f, start=90, end=420, wet=.5):
    """Tearing: fibres letting go one after another, faster and faster, with the wet sheet between them."""
    c = curve(d, (0, start), (1, end)); snaps = pops(r, d, c, .0018, 1.3); grip = np.abs(low(pops(r, d, c * .5, .0006, 1.), 90)); grip /= grip.max() + 1e-9
    return unit(moving(snaps, f, .8)) * .8 + unit(moving(noise(r, d) * grip, along_wobble(r, d, f), .5)) * wet
def along_wobble(r, d, f): return f * 2 ** wander(r, d, 24, -.7, .7)

def squelch(r, d, lo=220, hi=1500, n=9):
    """Meat, mud and mucus: narrow noise chasing its own pitch about, broken up by sucking bubbles."""
    beat = wander(r, d, 38, -.35, 1).clip(0) ** 1.5; path = lo * (hi / lo) ** wander(r, d, 30)
    return unit(moving(noise(r, d) * beat, path, .28)) * .8 + unit(bubbles(r, d, n, lo, hi * .8) + 1e-6 * noise(r, d)) * .55

def creak(r, d, rate, modes, grow=1.4):
    """Stick and slip: a slow irregular buzz that the timber or rope turns into a groan."""
    f = rate * np.linspace(1, grow, count(d)) * wander(r, d, 7, .75, 1.3); return unit(ring(buzz(r, f, 60, .12, .3, .5), modes))
WOOD = [(210, .03, 1), (390, .024, .9), (640, .018, .8), (1020, .012, .6), (1650, .008, .45), (2600, .005, .3)]
ROPE = [(420, .012, 1), (760, .01, .9), (1300, .007, .8), (2100, .005, .6)]
def tuned(modes, k, r=None, spread=.06): return [(f * k * (1 + (r.uniform(-spread, spread) if r else 0)), t / k ** .5, a) for f, t, a in modes]

def splash(r, size):
    """size 0 is a pebble, 1 an ape."""
    d = .45 + 1.3 * size; s = size
    slap = band(noise(r, .3), 350, 5200 - 2000 * s) * fade(.3, .012 + .03 * s, .0008)
    sheet = closing(high(noise(r, d), 500), curve(d, (0, 9000), (.25, 5500), (1, 1800))) * swell(d, (0, 0), (.03 + .04 * s, 1), (.22, .5), (.5, .13), (1, 0))
    cavity = sum(np.pad(bubble(r, f, .05 + .09 * s, .9), (count(at), count(d))) [:count(d)] for f, at in [((620 - 480 * s) * r.uniform(.9, 1.1), .02 + .07 * s), ((820 - 580 * s) * r.uniform(.9, 1.1), .05 + .1 * s)])
    return mix((unit(slap), .75), (thump(420 - 240 * s, 170 - 112 * s, .02 + .075 * s, .1, 2), .25 + .7 * s), (unit(sheet), .3 + .35 * s), (unit(cavity), .5 + .1 * s),
               (drops(r, d, int(10 + 55 * s)), .3, .05 + .12 * s), (high(noise(r, d), 4500) * fade(d, .12 + .4 * s, .05), .1))

def space(r, x, t60, wet, bright=4000, before=.012):
    """The place it happens in: an echo that dies away, dull ones for caves of water."""
    d = t60 * 1.05; t = clock(d); ir = low(r.standard_normal(len(t)), bright, 1) * 10 ** (-3 * t / t60) * np.minimum(1, t / before)
    ir /= np.sqrt((ir ** 2).sum()); y = fftconvolve(x, ir); y[:len(x)] = y[:len(x)] * wet + x; y[len(x):] *= wet
    return y

# ---------------------------------------------------------------- loops: everything wraps round, so there is no seam to hide

def rnoise(r, n, shape):
    """Noise that is its own continuation, with any spectrum."""
    f = np.fft.rfftfreq(n, 1 / SR); x = np.fft.irfft((r.standard_normal(len(f)) + 1j * r.standard_normal(len(f))) * shape(np.maximum(f, 1)), n)
    return x / x.std()
def hump(lo, hi, steep=2):
    """A spectrum between two corners."""
    return lambda f: 1 / np.sqrt((1 + (lo / f) ** (2 * steep)) * (1 + (f / hi) ** (2 * steep)))
def pink(lo, hi): h = hump(lo, hi); return lambda f: h(f) / np.sqrt(f)
def tide(r, n, most, lo=0., hi=1.):
    """Slow random movement that ends where it began; most is how many times it may rise and fall."""
    t = np.arange(n) / n; x = sum(np.cos(TAU * (k * t + r.random())) * r.uniform(.4, 1) / k ** .35 for k in range(1, most + 1)); x = (x - x.min()) / (x.max() - x.min())
    return lo + (hi - lo) * x
def fit(f, d): return round(f * d) / d      # nearest pitch that fits a whole number of times into the loop

class Loop:
    def __init__(self, d, channels=2): self.d = d; self.n = count(d); self.x = np.zeros((self.n, channels))
    def bed(self, x, gain): self.x += (x if x.ndim == 2 else x[:, None]) * gain; return self
    def add(self, x, at, gain=1., pan=0.):
        """pan -1..1; the sound may run over the end and carries on at the beginning."""
        if self.x.shape[1] == 2: x = x[:, None] * [np.cos((pan + 1) * np.pi / 4), np.sin((pan + 1) * np.pi / 4)]
        elif x.ndim == 1: x = x[:, None]
        i = int(at * SR) % self.n
        while len(x): k = min(len(x), self.n - i); self.x[i:i + k] += x[:k] * gain; x = x[k:]; i = 0
        return self
    def echo(self, r, t60, wet, bright=3000):
        t = np.arange(self.n) / SR
        for c in range(self.x.shape[1]):
            ir = low(r.standard_normal(self.n), bright, 1) * 10 ** (-3 * t / t60) * (t < min(t60 * 1.1, self.d)); ir /= np.sqrt((ir ** 2).sum())
            self.x[:, c] += wet * np.fft.irfft(np.fft.rfft(self.x[:, c]) * np.fft.rfft(ir), self.n)
        return self

# ---------------------------------------------------------------- the last step

def ear(x):
    """Roughly how the ear weighs frequencies (BS.1770: no deep bass, a little more presence)."""
    y = high(x, 55); return y + .55 * high(y, 1700)
def loudness(x, window=.1):
    """The loudest tenth of a second, in dB."""
    p = np.convolve(ear(x) ** 2, np.ones(count(window)) / count(window)); return 10 * np.log10(p.max() + 1e-12)
def limit(x, top=.89, knee=.6):
    a = np.abs(x); over = a > knee; y = x.copy(); y[over] = np.sign(x[over]) * (knee + (top - knee) * np.tanh((a[over] - knee) / (top - knee))); return y

def finish(x, level, tail=.02):
    """Cuts silence off both ends, brings the sound to its level in dB and keeps the peaks below full scale."""
    x = high(np.concatenate([x, np.zeros(200)]), 24); loud = np.abs(x) > np.abs(x).max() * .0045; a, b = np.argmax(loud), len(x) - np.argmax(loud[::-1])
    x = x[max(0, a - 20):b].copy()
    for _ in range(3): x = limit(x * 10 ** ((level - loudness(x)) / 20))
    k = min(count(tail), len(x) // 4); x[-k:] *= np.cos(np.linspace(0, np.pi / 2, k)); x[:20] *= np.linspace(0, 1, 20)
    return x
