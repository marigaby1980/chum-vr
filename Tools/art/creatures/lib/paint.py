"""Painter's helpers that work on baked rows."""
import numpy as np
from .bake import lerp, smoothstep, srgb
from .native import fbm, worley

f = np.float32


def ramp(t, *stops):
    """Colour along t through (position, colour) stops with soft transitions. Colours are hex or linear triples."""
    c = [srgb(k) if isinstance(k, str) else np.asarray(k, f) for _, k in stops]; x = [p for p, _ in stops]; out = np.tile(c[0], (len(t), 1))
    for i in range(1, len(c)): out = lerp(out, np.tile(c[i], (len(t), 1)), smoothstep(x[i - 1], x[i], t))
    return out.astype(f)


def tint(c, colour, amount):
    """Multiply towards a colour."""
    k = srgb(colour) if isinstance(colour, str) else np.asarray(colour, f); return c * (1 + (k - 1) * np.asarray(amount, f).reshape(-1, 1))


def over(c, colour, amount):
    k = srgb(colour) if isinstance(colour, str) else np.asarray(colour, f); a = np.clip(np.asarray(amount, f), 0, 1).reshape(-1, 1); return c * (1 - a) + k * a


def mottle(P, size, seed, sharp=.5, octaves=4):
    """Blotches 0..1 of about the given size in metres."""
    n = fbm(P + np.stack([fbm(P, 1.7 / size, 2, seed + 50 + i) for i in range(3)], 1) * f(size * .35), 1 / size, octaves, seed); return smoothstep(-.35 * (1 - sharp) - .02, .35 * (1 - sharp) + .02, n)


def spots(P, size, seed, density=.5):
    a, _, i = worley(P, 1 / size, 1, seed); return smoothstep(size * .42 * (.4 + .6 * i), size * .18 * (.4 + .6 * i), a) * (i > 1 - density)


def hsv_jitter(c, h, s, v):
    """Shift hue (as a warm/cool balance), saturation and value by signed row arrays."""
    g = c.mean(1, keepdims=True); c = g + (c - g) * (1 + np.asarray(s, f).reshape(-1, 1)); w = np.asarray(h, f).reshape(-1, 1) * np.array([.10, .01, -.10], f); return np.clip(c * (1 + w) * (1 + np.asarray(v, f).reshape(-1, 1)), 0, 1)


def blood(c, amount, smooth, seed_noise):
    """Wet blood over colour c: thin edges are bright, thick parts nearly black-red. Returns colour and smoothness."""
    a = np.clip(np.asarray(amount, f), 0, 1); k = ramp(a, (0, "#a3161a"), (.5, "#7d0c10"), (1, "#3a0406")); return lerp(c, c * srgb("#c4302a") * 1.6, smoothstep(0, .25, a)) * (1 - smoothstep(.15, .7, a))[:, None] + k * smoothstep(.15, .7, a)[:, None], smooth + (.86 - smooth) * smoothstep(.1, .5, a)
