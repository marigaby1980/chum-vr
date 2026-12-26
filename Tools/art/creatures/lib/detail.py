"""Sculpting passes on dense meshes: gouges, pores, wrinkles, barnacles. All return displacements or finished geometry."""
import numpy as np
from . import mesh
from .bake import smoothstep
from .native import BVH, fbm, polyline, worley

f = np.float32


def displace(V, F, d): N = mesh.fast_normals(V, F); return V + N * np.asarray(d, f)[:, None]


def warp(V, amount=.006, freq=3.5, seed=5):
    """Nothing grows perfectly symmetrical."""
    return V + np.stack([fbm(V, freq, 2, seed + i) for i in range(3)], 1) * f(amount)


def pits(V, freq, size, seed): a, _, i = worley(V, freq, 1, seed); return smoothstep(size * (.35 + .65 * i), 0, a) * (i > .35)


def gash(V, curves, width, depth, lip=.35):
    """Old wounds: a sunken line with a raised rim, tapering at both ends. Returns displacement and how scarred each point is."""
    h = np.zeros(len(V), f); s = np.zeros(len(V), f)
    for c in curves:
        d, t = polyline(V, mesh.bez(c, 14)); w = width * (.35 + .65 * np.sin(np.pi * np.clip(t * .96 + .02, 0, 1)) ** .6); q = d / w; h += -depth * np.exp(-q * q * 2.2) + depth * lip * np.exp(-(q - 1.35) ** 2 * 5); s = np.maximum(s, np.exp(-q * q * .9))
    return h, s


def warts(V, size, seed, keep=.5, where=None):
    """Rounded lumps of mixed size, 0..1, only where the mask allows."""
    a, _, i = worley(V, 1 / size, 1, seed); r = size * (.16 + .30 * i); h = np.sqrt(np.clip(1 - (a / r) ** 2, 0, 1)) * (i > 1 - keep) * (.35 + .65 * i); return h if where is None else h * where


def wrinkles(V, along, spacing, seed, wobble=.35):
    """Skin folds that run across a direction: along is a coordinate in metres, folds sit every 'spacing'. 0 on top, 1 in the crease."""
    p = along / spacing + fbm(V, .35 / spacing, 3, seed) * wobble * 2; return np.exp(-((p - np.round(p)) / .16) ** 2) * smoothstep(-.45, .15, fbm(V, .5 / spacing, 2, seed + 9))


def barnacles(V, F, spots, rng, size=(.02, .05)):
    """Volcano-shaped shells on the surface. spots: (centre, spread, count). Returns one mesh and a per-vertex shell coordinate
    (0 at the skin, 1 at the rim, 2 down in the opening)."""
    b = BVH(V, F); N = mesh.fast_normals(V, F); out, at = [], []; placed = []
    for c, spread, count in spots:
        for _ in range(count):
            p = np.asarray(c, f) + rng.normal(0, spread, 3).astype(f) * .6; k, bb, d = b.nearest(p[None]); t = F[k[0]]; w = f([1 - bb[0].sum(), bb[0][0], bb[0][1]]); q = (V[t] * w[:, None]).sum(0); n = mesh.unit((N[t] * w[:, None]).sum(0)); r = rng.uniform(*size) * (.6 + .4 * rng.random())
            if any(np.linalg.norm(q - a) < (r + s) * .72 for a, s in placed): continue
            placed.append((q, r)); m = 14; prof = [(1.12, -.25, 0), (1.0, .10, .15), (.80, .48, .5), (.60, .82, .9), (.52, .90, 1.0), (.42, .84, 1.15), (.34, .45, 1.6), (.0, .30, 2.0)]; h = r * rng.uniform(.75, 1.25); a = np.arange(m) * 2 * np.pi / m + rng.random(); x = mesh.unit(np.cross(n, [0.3, .9, .2])); y = np.cross(n, x); lean = (x * rng.uniform(-.3, .3) + y * rng.uniform(-.3, .3)) * h; ridge = 1 + .16 * np.cos(a * (m // 2) + rng.random()) * rng.uniform(.5, 1)
            G = np.array([q + n * h * z + lean * max(z, 0) + (np.cos(a) * ridge * (1 if j < 5 else .9))[:, None] * x * r * s + (np.sin(a) * ridge)[:, None] * y * r * s for j, (s, z, _) in enumerate(prof)]); out.append((G.reshape(-1, 3).astype(f), mesh.grid(m, len(prof)))); at.append(np.repeat([p_[2] for p_ in prof], m))
    if not out: return None
    v, t = mesh.merge(out); t = t if (mesh.face_normals(*out[0]) * (out[0][0][out[0][1]].mean(1) - placed[0][0])).sum() > 0 else t[:, ::-1]; return v, t, np.concatenate(at).astype(f)
