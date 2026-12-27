"""Builders for props: logs, planks, lashings, plates, stone, leaves, cloth, bone. Every model is a short function made of these.

Space is glTF: +Y up, +Z front, metres. A mesh (M) keeps uv per corner in metres, a texture layer per face, a tint and a wind weight per
vertex; normals, tangents, ambient occlusion and the vertex layout of Docs/ASSETS.md are made in one place, bake(), when a model is saved.
Each model runs once per level of detail: builders ask seg() how fine to be, so far versions cost no extra work.
"""
import json, struct, sys, zlib
from pathlib import Path
import numpy as np
from scipy.spatial import ConvexHull
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "creatures"))
from lib import sdf
from lib.mesh import bez, corner_tangents, frames, grid, unit
from lib.native import BVH, decimate, fbm, worley
from PIL import Image

BARK, DRIFT, END, PLANK, ROPE, ROCK, MOSS, GLASS, RUST, IRON, BONE, HIDE, CLOTH, LEAF, FLESH, HUSK = range(16)
RES = Path(__file__).resolve().parents[3] / "Assets/Chum/Resources/Chum"
TEX = {int(p.name[1:3]): p for p in (RES / "Textures/Props").glob("L*_A.png")}
X, Y, Z = np.eye(3)


class State: d = 1.0; rng = np.random.default_rng(0); k = 1.0  # detail, random numbers, uv units per metre
def far(): return State.d < 0.7
def seg(n, lo=1): return max(lo, int(round(n * State.d)))
def rnd(a=0.0, b=1.0, n=None): return State.rng.uniform(a, b, n)
def j(a, n=None): return State.rng.uniform(-a, a, n)
def aged(lo=0.62, hi=1.0): v, g = rnd(lo, hi), rnd(); return v * np.array([1, .97 + .03 * g, .84 + .16 * g])  # board to board: lighter, darker, greyer
def pick(*a): return a[State.rng.integers(len(a))]
def lin(h): c = np.array([int(h.lstrip("#")[i:i + 2], 16) / 255 for i in (0, 2, 4)]); return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def rot(x=0, y=0, z=0): return sdf.rot(x, y, z).astype(float)
def smooth(a, b, x): t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


_mean = {}
def dye(layer, colour):
    """The tint that turns a texture's average colour into this one (never brighter than the texture allows)."""
    if layer not in _mean: a = np.asarray(Image.open(TEX[layer]).convert("RGB").resize((64, 64), Image.BOX), float) / 255; _mean[layer] = (a ** 2.2).mean((0, 1))
    t = lin(colour) / _mean[layer]; return t / max(1, t.max())


class M:
    def __init__(s, V, F, U, L, crease=50, leaf=False, N=None):
        s.V = np.asarray(V, float).reshape(-1, 3); s.F = np.asarray(F, int).reshape(-1, 3); m = len(s.F); s.U = np.asarray(U, float).reshape(m, 3, 2) * State.k
        s.L = np.broadcast_to(L, m).astype(int).copy(); s.S = np.full(m, np.cos(np.radians(crease))); s.G = np.full(m, leaf); s.N = np.full((m, 3, 3), np.nan) if N is None else np.asarray(N, float)
        s.C = np.ones((len(s.V), 3)); s.W = np.zeros(len(s.V))

    def copy(s): o = M.__new__(M); o.__dict__ = {k: v.copy() for k, v in s.__dict__.items()}; return o
    def __add__(s, o): return join(s, o)
    def __radd__(s, o): return s
    def turn(s, R): R = np.asarray(R, float); s.V = s.V @ R.T; s.N = s.N @ R.T; return s
    def rot(s, x=0, y=0, z=0): return s.turn(rot(x, y, z))
    def move(s, x=0, y=0, z=0): s.V = s.V + (np.asarray(x, float) if np.ndim(x) else [x, y, z]); return s
    def size(s, k): s.V = s.V * k; s.U = s.U * (np.mean(k) if np.ndim(k) else k); return s
    def stand(s, at, up=Y, face=Z):
        """Built along +Y with its front to +Z: set it down at a point with +Y along up."""
        y = unit(np.asarray(up, float)); z = np.asarray(face, float) - y * (y @ np.asarray(face, float))
        if np.linalg.norm(z) < 1e-6: z = np.cross(y, X if abs(y[0]) < 0.9 else Z)
        z = unit(z); return s.turn(np.stack([np.cross(y, z), y, z], 1)).move(at)
    def mirror(s): s.V = s.V * [-1, 1, 1]; s.N = s.N[:, [0, 2, 1]] * [-1, 1, 1]; s.F = s.F[:, [0, 2, 1]]; s.U = s.U[:, [0, 2, 1]]; return s
    def tint(s, c, layer=None):
        c = c(s.V) if callable(c) else np.asarray(c, float); c = c[:, None] if np.ndim(c) == 1 and len(c) == len(s.V) and len(c) != 3 else c
        if layer is None: s.C = s.C * c
        else: v = np.unique(s.F[s.L == layer]); s.C[v] = s.C[v] * (c[v] if np.ndim(c) == 2 else c)
        return s
    def dye(s, colour):
        """Every layer to the same colour. Corners shared by a skin and its cap take the tint of the one that covers more."""
        ar = np.linalg.norm(np.cross(s.V[s.F[:, 1]] - s.V[s.F[:, 0]], s.V[s.F[:, 2]] - s.V[s.F[:, 0]]), axis=1); todo = np.ones(len(s.V), bool)
        for l in sorted(np.unique(s.L), key=lambda q: -ar[s.L == q].sum()): v = np.unique(s.F[s.L == l]); v = v[todo[v]]; s.C[v] = s.C[v] * dye(l, colour); todo[v] = False
        return s
    def wind(s, w): s.W = np.clip(w(s.V) if callable(w) else np.broadcast_to(w, len(s.V)).astype(float), 0, 1).copy(); return s
    def flip(s): s.F, s.U, s.N = s.F[:, ::-1].copy(), s.U[:, ::-1].copy(), -s.N[:, ::-1]; return s  # inside out: linings
    def lump(s, amp, freq=3.0, seed=None):
        """Handmade: push the surface about with slow noise. Corners that share a place stay together."""
        q = s.V * freq + (rnd(0, 99) if seed is None else seed); s.V = s.V + np.stack([fbm(q + 31 * i, 1, 2, i) for i in range(3)], 1) * amp; return s
    def bend(s, fn): s.V = fn(s.V); return s
    def box(s): return s.V.min(0), s.V.max(0)


def join(*a):
    P = []
    for p in a: P += [q for q in p if q is not None] if isinstance(p, (list, tuple)) or hasattr(p, "__next__") else [p] if p is not None else []
    P = [join(*p) if isinstance(p, (list, tuple)) else p for p in P]; o = M.__new__(M); n = np.cumsum([0] + [len(p.V) for p in P])
    for k in "V U L S G N C W".split(): setattr(o, k, np.concatenate([getattr(p, k) for p in P]))
    o.F = np.concatenate([p.F + b for p, b in zip(P, n)]); return o


# ---------------------------------------------------------------- swept shapes

def circle(r, n, rough=0.0): a = np.arange(n) * 2 * np.pi / n; q = r * (1 + rough * np.array([State.rng.uniform(-1, 1) for _ in range(24)])[(np.arange(n) * 24 // n)]) if np.ndim(rough) == 0 else r; return np.stack([np.cos(a) * q, np.sin(a) * q], 1)
def oblong(w, h, c): x, y = w / 2, h / 2; return np.array([(x, -y + c), (x, y - c), (x - c, y), (-x + c, y), (-x, y - c), (-x, -y + c), (-x + c, -y), (x - c, -y)])
def hollow(p): a, b = p - np.roll(p, 1, 0), np.roll(p, -1, 0) - p; return bool((a[:, 0] * b[:, 1] - a[:, 1] * b[:, 0] < -1e-9).any())
def shrink(p, d): e = np.roll(p, -1, 0) - p; n = unit(np.stack([e[:, 1], -e[:, 0]], 1)); m = np.roll(n, 1, 0) + n; return p - m * (d / np.maximum((m * n).sum(1), 0.5))[:, None]


def sweep(P, sec, skin=DRIFT, cap=END, up=Y, scale=1.0, twist=0.0, bevel=0.0, ends=(1, 1), crease=50, uvk=1.0, seam=0.0, tip=(0, 0)):
    """Carries a closed section (counter-clockwise seen from the far end; x to the right, y towards up) along a path. bevel rounds the ends over, ends
    says which are capped, tip pulls an end to a point. Grain runs along the path."""
    P, sec = np.asarray(P, float), np.asarray(sec, float); n, m = len(P), len(sec); T, N, _ = frames(P, up); B = np.cross(N, T); scale = np.broadcast_to(np.asarray(scale, float).reshape(-1, 1) if np.ndim(scale) < 2 else scale, (n, 2)); tw = np.broadcast_to(np.asarray(twist, float), n) if np.ndim(twist) else np.linspace(0, twist, n)
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]); rings = [(i, sec, 0.0, 0) for i in range(n)]
    if bevel:
        if ends[0]: rings = [(0, shrink(sec, bevel), 0.0, 1), (0, sec, bevel, 0)] + rings[1:]
        if ends[1]: rings = rings[:-1] + [(n - 1, sec, -bevel, 0), (n - 1, shrink(sec, bevel), 0.0, 1)]
    V, S = [], []
    for i, q, d, _ in rings:
        c, sn = np.cos(tw[i]), np.sin(tw[i]); q = q * scale[i]; q = np.stack([q[:, 0] * c - q[:, 1] * sn, q[:, 0] * sn + q[:, 1] * c], 1); V.append(P[i] + T[i] * d + q[:, :1] * B[i] + q[:, 1:] * N[i]); S.append(s[i] + d)
    V = np.concatenate(V); S = np.array(S); nr = len(rings); F = grid(m, nr); e = np.linalg.norm(np.roll(sec, -1, 0) - sec, axis=1) * scale.mean(); u = np.concatenate([[0], np.cumsum(e)]) + rnd(); v0 = rnd()
    i, r = np.tile(np.arange(m), nr - 1), np.repeat(np.arange(nr - 1), m); uv = lambda a, b: np.stack([u[a] * uvk, v0 - S[b] * uvk], 1); U = np.concatenate([np.stack([uv(i, r), uv(i + 1, r), uv(i + 1, r + 1)], 1), np.stack([uv(i, r), uv(i + 1, r + 1), uv(i, r + 1)], 1)])
    rim = np.array([rings[a][3] or rings[a + 1][3] for a in range(nr - 1)], bool)[r]; L = np.where(np.concatenate([rim, rim]), cap, skin); heart = np.array([pick(.25, .75), pick(.25, .75)]); big = np.abs(sec).max(); hk = min(1, 0.235 / max(big * scale.max() * State.k, 1e-6))
    if big > 0.02 and np.ptp(sec[:, 0]) > 2.2 * np.ptp(sec[:, 1]): heart = heart + [0, pick(-.13, .13)]; hk = min(hk, .1 / big)  # a board: cut from beside the heart
    flat = lambda ring: heart / State.k + np.concatenate([q * scale[i] for i, q, _, _ in rings])[ring] * hk
    if cap is not None:
        k = np.where(np.concatenate([rim, rim]))[0]; U[k] = flat(F[k])
        for on, base, fl in ((ends[0], 0, 1), (ends[1], (nr - 1) * m, 0)):
            if on: t = (ears(sec) if hollow(sec) else np.stack([np.zeros(m - 2, int), np.arange(1, m - 1), np.arange(2, m)], 1)) + base; t = t[:, ::-1] if fl else t; F = np.concatenate([F, t]); U = np.concatenate([U, flat(t)]); L = np.concatenate([L, np.full(m - 2, cap)])
    return M(V, F, U, L, crease)


def log(pts, r0, r1=None, n=5, sides=9, skin=DRIFT, cap=END, lump=0.06, bevel=0.16, ends=(1, 1), up=Y):
    """A bent, tapered, slightly lumpy pole with sawn, worn ends."""
    r1 = r0 if r1 is None else r1; n = seg(n, 1) + 1; P = bez(pts, n); t = np.linspace(0, 1, n); w = np.array([rnd(-1, 1) for _ in range(12)])[(np.arange(n) * 11 // max(n - 1, 1))]; r = (r0 + (r1 - r0) * t) * (1 + lump * w)
    return sweep(P, circle(1, seg(sides, 5), lump), skin, cap, up, r, 0, 0, ends) if not bevel or far() else _bev(P, r, sides, skin, cap, lump, bevel, ends, up)


def unweld(m, by=None):
    """Gives every texture (or every group in by) its own corners, shaded as before, so that a tint on one does not bleed into its neighbour."""
    m.N = np.where(np.isnan(m.N), corner_normals(m), m.N); u, i = np.unique(m.F.ravel() * 32 + np.repeat(m.L if by is None else np.asarray(by, int), 3), return_inverse=True); v = u // 32; m.V, m.C, m.W = m.V[v], m.C[v], m.W[v]; m.F = i.reshape(-1, 3); return m


BROWNS = ("#977A5B", "#876C50", "#A38360")
def barked(m, colour=None): """A bare log() with its bark on: the grain runs along it, the sawn ends stay pale."""; return unweld(m).tint(dye(DRIFT, colour or pick(*BROWNS)), DRIFT)
def knots(pts, r0, r1, count, colour=None):
    """Where branches were: a swollen collar round a dark sawn stub."""
    P = bez(pts, 17); o = []
    for i in range(0 if far() else count):
        t = (i + rnd(.1, .9)) / count * .84 + .08; x = int(t * 16); d = unit(P[x + 1] - P[x]); a = rnd(0, 2 * np.pi); u = unit(np.cross(d, [.31, .9, .17])); out = np.cos(a) * u + np.sin(a) * np.cross(d, u); r = r0 + (r1 - r0) * t; q = r * rnd(.17, .32)
        o.append(barked(lathe([(q * 2.1, -q * .75), (q * 1.3, q * .22), (q * .85, q * .42)], 7, DRIFT, 75, ends=(0, 1)), colour).tint(rnd(.62, .82), DRIFT).tint(rnd(.35, .6), END).stand(P[x] + (P[x + 1] - P[x]) * (t * 16 - x) + out * r * .955, unit(out + d * rnd(-.35, .35)), d))
    return o


def _bev(P, r, sides, skin, cap, lump, bevel, ends, up): q = r.mean(); return sweep(P, circle(q, seg(sides, 5), lump), skin, cap, up, r / q, 0, bevel * q, ends, 60)


def plank(a, b, w, t, up=Y, n=1, skin=PLANK, bow=0.0, worn=0.5, twist=0.0, ends=(1, 1), taper=1.0):
    """An adzed board from a to b, w wide and t thick (along up), edges worn round, ends sawn a little out of true."""
    a, b = np.asarray(a, float), np.asarray(b, float); n = seg(n) + 1; s = np.linspace(0, 1, n)[:, None]; P = a + (b - a) * s + np.asarray(up, float) * bow * (1 - (2 * s - 1) ** 2) if n > 2 else np.array([a, b])
    c = min(t, w) * 0.22 * (0.6 + worn); m = sweep(P, oblong(w, t, c), skin, END if skin in (PLANK, DRIFT, BARK) else skin, up, np.linspace(1, taper, n), twist, 0 if far() else c, ends, 50); d = unit(b - a); x = unit(np.cross(d, up)); h = m.V - (a + b) / 2; k = np.abs(h @ d) > np.linalg.norm(b - a) * 0.4
    m.V[k] += d * ((h[k] @ x) * j(0.10) + j(0.004))[:, None]; return m


def lathe(prof, sides=12, skin=DRIFT, crease=40, uvk=1.0, wob=0.0, ends=(0, 0), cap=END, flute=None):
    """Round things about +Y. prof: (radius, height) from the bottom up; skin may be one layer per step."""
    p = np.asarray(prof, float); n = len(p); m = seg(sides, 6); sec = circle(1, m, wob); r = p[:, 0].mean(); V = np.concatenate([np.stack([sec[:, 1] * a, np.full(m, b), sec[:, 0] * a], 1) for a, b in p]); F = grid(m, n)
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]); u = np.arange(m + 1) * 2 * np.pi * np.abs(p[:, 0]).max() / m; i, q = np.tile(np.arange(m), n - 1), np.repeat(np.arange(n - 1), m); u0, v0 = rnd(0, 1, 2)
    uv = lambda a, b: np.stack([u0 + u[a] * uvk, v0 - s[b] * uvk], 1); U = np.concatenate([np.stack([uv(i, q), uv(i + 1, q), uv(i + 1, q + 1)], 1), np.stack([uv(i, q), uv(i + 1, q + 1), uv(i, q + 1)], 1)]); L = np.broadcast_to(np.asarray(skin), n - 1)[q] if np.ndim(skin) else np.full(len(q), skin); L = np.concatenate([L, L])
    h = np.array([pick(.25, .75), pick(.25, .75)]) if cap == END else np.array([u0, v0]); k = min(1, .24 / max(r * State.k, 1e-6)) if cap == END else 1
    for on, b, fl in ((ends[0], 0, 1), (ends[1], (n - 1) * m, 0)):
        if on: t = np.stack([np.zeros(m - 2, int), np.arange(1, m - 1), np.arange(2, m)], 1) + b; t = t[:, ::-1] if fl else t; F = np.concatenate([F, t]); U = np.concatenate([U, h / State.k + V[t][..., [2, 0]] * k]); L = np.concatenate([L, np.full(m - 2, cap)])
    keep = np.linalg.norm(np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]), axis=1) > 1e-10; return M(V, F[keep], U[keep], L[keep], crease)


def slab(out, t, bevel=0.0, skin=IRON, edge=None, back=True, crease=35):
    """An outline (x, y; counter-clockwise from the front) cut from sheet or stone, front at z = +t/2, rims bevelled. edge(x, y) -> 0..1 thins it towards a cutting edge."""
    p = np.asarray(out, float); p = p if (p[:, 0] * np.roll(p[:, 1], -1) - np.roll(p[:, 0], -1) * p[:, 1]).sum() > 0 else p[::-1]; m = len(p); q = shrink(p, bevel) if bevel else p; h = t / 2; th = lambda a: h * (np.ones(len(a)) if edge is None else edge(a[:, 0], a[:, 1])); z = lambda a, k: np.concatenate([a, k[:, None]], 1)
    hp, hq = th(p), th(q); b = np.minimum(bevel, hp * 0.8); V = np.concatenate([z(q, -hq), z(p, -hp + b), z(p, hp - b), z(q, hq)]) if back else np.concatenate([z(p, -hp), z(p, hp - b), z(q, hq)]); n = len(V) // m; F = grid(m, n); T = ears(q); F = np.concatenate([F, T + (n - 1) * m] + ([T[:, ::-1]] if back else []))
    o = rnd(0, 1, 2); e = np.concatenate([[0], np.cumsum(np.linalg.norm(np.roll(p, -1, 0) - p, axis=1))]); W = V[:, :2] * [1, -1] + o; U = W[F]; side = np.abs(np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]])[:, 2]) < 0.35 * np.linalg.norm(np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]), axis=1); ei = np.where((F % m).max(1) - (F % m).min(1) > 1, 1, 0)[:, None] * ((F % m) == 0) * m + F % m
    U[side] = np.stack([e[ei], V[F][..., 2]], -1)[side]; keep = np.linalg.norm(np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]), axis=1) > 1e-11; return M(V, F[keep], U[keep], skin, crease)


def ears(p):
    """Triangles of a simple polygon."""
    i = list(range(len(p))); o = []; cr = lambda a, b, c: (p[b][0] - p[a][0]) * (p[c][1] - p[a][1]) - (p[b][1] - p[a][1]) * (p[c][0] - p[a][0])
    while len(i) > 3:
        best = None
        for k in range(len(i)):
            a, b, c = i[k - 1], i[k], i[(k + 1) % len(i)]
            if cr(a, b, c) <= 1e-14 or any(cr(a, b, q) >= 0 and cr(b, c, q) >= 0 and cr(c, a, q) >= 0 for q in i if q not in (a, b, c)): continue
            s = cr(a, b, c) / (np.linalg.norm(p[a] - p[c]) ** 2 + 1e-12)
            if best is None or s > best[0]: best = (s, k, (a, b, c))
        if best is None: best = (0, 0, (i[-1], i[0], i[1]))
        o.append(best[2]); i.pop(best[1])
    return np.array(o + [i], int)


# ---------------------------------------------------------------- rope, lashings, fastenings

def rope(pts, r, n=8, sides=5, tight=False, ends=(1, 1), up=Y):
    P = np.asarray(pts, float) if tight else bez(pts, seg(n, 2) + 1); g = 2 * np.pi * r; k = max(1, round(g * 32)); k = 3 if k == 2 or k > 3 else k; uk = min(k / 32 / g, 2.5); return sweep(P, circle(r, seg(sides, 3)), ROPE, ROPE, up, 1, 0, 0, ends, 80, uk / State.k)


def _slice(on, c, n, reach):
    V = on.V - c; d = V @ n + 1e-9; T = V[on.F]; D = d[on.F]; p = []
    for a, b in ((0, 1), (1, 2), (2, 0)): h = D[:, a] * D[:, b] < 0; t = (D[h, a] / (D[h, a] - D[h, b]))[:, None]; p.append(T[h, a] + (T[h, b] - T[h, a]) * t)
    p = np.concatenate(p); return p[np.linalg.norm(p, axis=1) < reach]


def wrap(on, c, n, r=0.012, turns=3, reach=1.0, K=14, tail=False, also=None, skin=ROPE, loose=None):
    """Turns of rope pulled tight round whatever of `on` lies in the plane through c across n."""
    loose = (also is not None or isinstance(on, (list, tuple))) if loose is None else loose; on = join(on) if isinstance(on, (list, tuple)) else on; c = np.asarray(c, float); n = unit(np.asarray(n, float) + j(0.035, 3)); a = unit(np.cross(n, [0.31, 0.95, 0.05] if abs(n[1]) < 0.9 else [1, 0.1, 0.1])); b = np.cross(n, a); p = _slice(on, c, n, reach) if on is not None else np.zeros((0, 3)); p = p if also is None else np.concatenate([p, np.asarray(also, float).reshape(-1, 3) - c])
    if len(p) < 3: raise ValueError(f"nothing to wrap at {c}")
    q = np.stack([p @ a, p @ b], 1); h = q[ConvexHull(q).vertices]; o = []
    for i in range(len(h)): # round the corners by the rope's own thickness
        e0, e1 = unit(h[i] - h[i - 1]), unit(h[(i + 1) % len(h)] - h[i]); t0, t1 = np.arctan2(-e0[0], e0[1]), np.arctan2(-e1[0], e1[1]); t1 = t0 + (t1 - t0) % (2 * np.pi); o += [h[i] + r * 0.35 * np.array([np.cos(t), np.sin(t)]) for t in np.linspace(t0, t1, 4)]
    o = np.array(o); d = np.linalg.norm(np.roll(o, -1, 0) - o, axis=1); e = np.roll(o, -1, 0) - o; an = np.arctan2(e[:, 1], e[:, 0]); tr = np.abs((np.diff(np.append(an, an[0])) + np.pi) % (2 * np.pi) - np.pi); w = d / d.sum() + np.roll(tr, 0) / (2 * np.pi) * 0.7; s = np.concatenate([[0], np.cumsum(w)]); K = seg(K, 6); g = np.linspace(0, s[-1], K, endpoint=False); L = np.stack([np.interp(g, s, np.append(o[:, i], o[0, i])) for i in (0, 1)], 1)
    m = L.mean(0); out = unit(L - m); tn = np.roll(L, -1, 0) - np.roll(L, 1, 0); nr = unit(np.stack([tn[:, 1], -tn[:, 0]], 1)); nr = np.where((nr * out).sum(1, keepdims=True) < 0, -nr, nr)
    if far(): pr = [(-turns * r, -.4 * r), (0, r), (turns * r, -.4 * r)]
    else: pr = [(-turns * r, -.4 * r)] + [q for i in range(turns) for q in (((2 * i + 1 - turns) * r, r * 1.05), ((2 * i + 2 - turns) * r, r * (.25 if i < turns - 1 else -.4)))]
    pr = np.array(pr + ([pr[0]] if loose and not far() else [])); R = len(pr); ribs = 2 * turns + 1; al = np.linspace(0, 2 * np.pi, K, endpoint=False); wob = r * 0.35 * np.sin(al * 2 + rnd(0, 6)); V = np.concatenate([c + (L[:, :1] + nr[:, :1] * hh) * a + (L[:, 1:] + nr[:, 1:] * hh) * b + (x + wob)[:, None] * n for x, hh in pr])
    F = grid(K, R); ln = np.concatenate([[0], np.cumsum(np.linalg.norm(np.roll(L, -1, 0) - L, axis=1))]); ku = 3 / 32 / 2 if far() else 1.5 / 32; kv = min(2.5, 3 / 32 / (2 * np.pi * r)); i, q = np.tile(np.arange(K), R - 1), np.repeat(np.arange(R - 1), K); uv = lambda x, y: np.stack([y * ku, ln[x] * kv], 1) / State.k
    U = np.concatenate([np.stack([uv(i, q), uv(i + 1, q), uv(i + 1, q + 1)], 1), np.stack([uv(i, q), uv(i + 1, q + 1), uv(i, q + 1)], 1)]); band = M(V, F, U, skin, 100); band.tint(np.where(np.tile(np.arange(R) % 2 == 0, (K, 1)).T.ravel(), .72, 1.0)) if not far() and turns > 1 else None
    if tail and not far(): k = int(np.argmax(L @ [a @ np.asarray(tail, float), b @ np.asarray(tail, float)])) if np.ndim(tail) else 0; at = c + L[k, 0] * a + L[k, 1] * b; band = band + knot(at, nr[k, 0] * a + nr[k, 1] * b, n, r)
    return band


def cross(on, c, a, b, r=0.012, turns=2, reach=1.0, K=12, tail=False):
    """Diagonal lashing where two poles running along a and b meet: crosses over itself on both sides."""
    a, b = unit(np.asarray(a, float)), unit(np.asarray(b, float)); b = -b if a @ b < 0 else b; return wrap(on, c, a + b, r, turns, reach, K, tail) + wrap(on, c, a - b, r * 1.12, turns, reach, K)


def ball(r=1.0, nu=8, nv=5, skin=ROCK, squash=1.0, crease=80):
    a = np.linspace(0, np.pi, seg(nv, 3) + 1); m = lathe(np.stack([np.sin(a) * r, -np.cos(a) * r * squash], 1), nu, skin, crease); return m


def knot(p, out, along, r):
    """A lump and two loose ends that hang."""
    p, out, along = (np.asarray(q, float) for q in (p, out, along)); o = [ball(r * 2.1, 6, 3, ROPE, .8).stand(p + out * r * .9, unit(out + along * .4))]
    for s in (-1, 1): L = r * rnd(5, 9); e = p + out * r * 2.2 + along * s * r * 2; o.append(rope([p + out * r, e, e + along * s * L * .45 + out * L * .15 + [0, -L * .55, 0], e + along * s * L * .5 + [0, -L, 0]], r * .8, 3, 4))
    return join(o)


def nail(p, n, r=0.008, skin=IRON): return lathe([(r, -r * .4), (r * .75, r * .35), (0, r * .55)], 5, skin, 80).stand(p, n)
def rivet(p, n, r=0.014, skin=RUST): return lathe([(r, -r * .5), (r * .95, r * .15), (r * .55, r * .6), (0, r * .72)], 6, skin, 80).stand(p, n)


def splinter(m, d, depth=0.12, pale=1.0):
    """Snaps the end that points along d into jagged splinters. Corners at the same bearing (a rim and its bevel) break together, so nothing turns inside out."""
    d = unit(np.asarray(d, float)); h = m.V @ d; s = np.where(h > h.max() - .035)[0]; a = np.arctan2(*(m.V[s] @ np.stack([np.cross(d, [.3, .9, .2]), np.cross(d, np.cross(d, [.3, .9, .2]))], 1) - (m.V[s] @ np.stack([np.cross(d, [.3, .9, .2]), np.cross(d, np.cross(d, [.3, .9, .2]))], 1)).mean(0)).T); o = np.argsort(a); s, a = s[o], a[o]
    g = np.concatenate([[0], np.cumsum(np.diff(a) > 1.2 / len(s))]); r = rnd(.5, 1, len(s)); m.V[s] -= d * (np.where(g % 2, 1, .15) * r[np.searchsorted(g, g)] * depth)[:, None]; m.S[m.L == END] = .95; return m


def sheet(G, skin=CLOTH, uv=None, thick=0.0, leaf=False, crease=60, turn_uv=False):
    """A surface through a grid of points G[row, column], facing the side from which rows go up and columns go right. thick > 0 gives it a back and a rim."""
    ny, nx = G.shape[:2]; V = G.reshape(-1, 3); q = grid(nx, ny, False)
    if uv is None: du = np.linalg.norm(np.diff(G, axis=1), axis=2).mean(0); dv = np.linalg.norm(np.diff(G, axis=0), axis=2).mean(1); a, b = np.meshgrid(np.concatenate([[0], np.cumsum(du)]), -np.concatenate([[0], np.cumsum(dv)])); uv = np.stack([b, a] if turn_uv else [a, b], -1).reshape(-1, 2) + rnd(0, 1, 2)
    if not thick: return M(V, q, uv[q], skin, crease, leaf)
    fn = np.cross(V[q[:, 1]] - V[q[:, 0]], V[q[:, 2]] - V[q[:, 0]]); N = np.zeros_like(V); [np.add.at(N, q[:, k], fn) for k in range(3)]; N = unit(N); W = np.concatenate([V + N * thick / 2, V - N * thick / 2]); k = nx * ny; e = np.concatenate([np.arange(nx - 1), np.arange(ny - 1) * nx + nx - 1, k - 1 - np.arange(nx - 1), k - 1 - np.arange(ny - 1) * nx - nx + 1]); f = np.roll(e, -1)
    R = np.concatenate([np.stack([e + k, f + k, f], 1), np.stack([e + k, f, e], 1)]); uw = np.concatenate([uv, uv + .003]); F = np.concatenate([q, q[:, ::-1] + k, R]); return M(W, F, uw[F], skin, crease, leaf)


def drape(G, fixed, load=(0, -1, 0), slack=1.0, steps=160, floor=None, puff=0.0):
    """Lets a grid of points hang like cloth from its fixed ones. slack > 1 gives it more cloth than room; puff blows it along its own normal."""
    G = np.asarray(G, float).copy(); fixed = np.asarray(fixed, bool)[..., None]; ny, nx = G.shape[:2]; L = [(0, 1, 1.0), (1, 0, 1.0), (1, 1, .5), (1, -1, .5), (0, 2, .25), (2, 0, .25)]; sl = lambda a, o: slice(max(o, 0), a + min(o, 0) if o < 0 else a)
    pair = lambda A, dy, dx: (A[:ny - dy, max(-dx, 0):nx - max(dx, 0)], A[dy:, max(dx, 0):nx + min(dx, 0)]); rest = [np.linalg.norm(np.subtract(*pair(G, a, b)), axis=-1, keepdims=True) * slack for a, b, _ in L]; h = np.linalg.norm(G[0, 1] - G[0, 0]) * .06; load = np.asarray(load, float) * h; H = G.copy()
    for s in range(steps):
        v = (G - H) * .92; H = G.copy(); f = load
        if puff: n = np.cross(np.gradient(G, axis=1), np.gradient(G, axis=0)); f = f + unit(n) * puff * h
        G = np.where(fixed, G, G + v + f * (1 - s / steps * .8))
        for _ in range(6):
            D = np.zeros_like(G); C = np.zeros((ny, nx, 1))
            for (a, b, k), r in zip(L, rest):
                p, q = pair(G, a, b); e = q - p; l = np.linalg.norm(e, axis=-1, keepdims=True); e = e * (np.maximum(l - r, 0 if k < .3 else -9) / np.maximum(l, 1e-9) * .5 * k); dp, dq = pair(D, a, b); cp, cq = pair(C, a, b); dp += e; dq -= e; cp += k; cq += k
            G = np.where(fixed, G, G + D / np.maximum(C, 1e-6) * 1.6)
            if floor is not None: G[..., 1] = np.maximum(G[..., 1], floor(G) if callable(floor) else floor)
    return G


# ---------------------------------------------------------------- stone, clay

def boxmap(V, F, N=None):
    """Straight-on uvs from the nearest side, v down the Y axis."""
    n = np.abs(np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]])); a = n.argmax(1); P = V[F]; U = np.empty((len(F), 3, 2)); s = [(2, 1, .13), (0, 2, .57), (0, 1, .37)]
    for k, (u, v, o) in enumerate(s): h = a == k; U[h] = np.stack([P[h][..., u] + o, -P[h][..., v] + o * 2], -1)
    return U


def scramble(m, sharp=.86):
    """Gives every flat patch its own piece of the texture: breaks up the tiling, and the seams fall on hard edges."""
    from scipy import sparse; from scipy.sparse import csgraph
    n = unit(np.cross(m.V[m.F[:, 1]] - m.V[m.F[:, 0]], m.V[m.F[:, 2]] - m.V[m.F[:, 0]])); e = np.sort(np.concatenate([m.F[:, [0, 1]], m.F[:, [1, 2]], m.F[:, [2, 0]]]), 1); f = np.tile(np.arange(len(m.F)), 3); o = np.lexsort(e.T); e, f = e[o], f[o]; s = (e[1:] == e[:-1]).all(1); a, b = f[:-1][s], f[1:][s]; ax = np.abs(n).argmax(1); k = ((n[a] * n[b]).sum(1) > sharp) & (ax[a] == ax[b])
    c = csgraph.connected_components(sparse.coo_matrix((np.ones(k.sum()), (a[k], b[k])), (len(m.F),) * 2), False)[1]; g = State.rng.uniform(0, 1, (c.max() + 1, 2)); fl = State.rng.integers(0, 2, (c.max() + 1, 1)) * 2 - 1; m.U = m.U * np.concatenate([fl[c], np.ones((len(c), 1))], 1)[:, None] + g[c][:, None]; return m


def _ico(sub):
    import skimage; t = (1 + 5 ** .5) / 2; V = unit(np.array([(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t), (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)], float)); F = np.array([(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)])
    for _ in range(sub): e = np.sort(np.concatenate([F[:, [0, 1]], F[:, [1, 2]], F[:, [2, 0]]]), 1); u, i = np.unique(e, axis=0, return_inverse=True); i = i.ravel().reshape(3, -1) + len(V); V = np.concatenate([V, unit(V[u].mean(1))]); a, b, c = i; F = np.concatenate([np.stack([F[:, 0], a, c], 1), np.stack([F[:, 1], b, a], 1), np.stack([F[:, 2], c, b], 1), np.stack([a, b, c], 1)])
    return V, F


_sphere = _ico(4)


def outward(m, above=True, views=110, n=120):
    """Thinning can leave a corner folded over with its back outside. The game draws no backs, so that is a pinhole: such faces are turned round."""
    V, F = m.V.astype("f4"), m.F.astype("i4"); T = BVH(V, F); nf = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]); c = (V.max(0) + V.min(0)) / 2; r = np.linalg.norm(V - c, axis=1).max(); seen = np.zeros(len(F)); g = np.linspace(-r, r, n); a, b = [q.reshape(-1, 1) for q in np.meshgrid(g, g)]
    for d in unit(np.random.default_rng(1).normal(size=(views, 3))):
        if above: d[1] = abs(d[1])
        u = unit(np.cross(d, [.2, 1, .1])); o = (c + d * 2 * r + a * u + b * np.cross(d, u)).astype("f4"); k = T.cast(o, np.broadcast_to((-d).astype("f4"), o.shape))[1]; k = k[k >= 0]; np.add.at(seen, k, np.sign(nf[k] @ d))
    q = seen < 0
    if q.any(): m.F, m.U, N = m.F.copy(), m.U.copy(), m.N.copy(); m.F[q], m.U[q], N[q] = m.F[q][:, ::-1], m.U[q][:, ::-1], N[q][:, ::-1]; N[q] *= np.where((N[q] * -nf[q][:, None]).sum(-1, keepdims=True) < 0, -1, 1); m.N = N
    return m


def settle(V, F, tris, skin, crease=38, soft=0.5, far_k=None, uv=None):
    """High resolution shape to a light mesh that keeps some of the lost shading in its normals."""
    from lib.mesh import normals
    t = max(12, int(tris * (State.d if far_k is None or not far() else far_k))); N = normals(V, F); v, f, _ = decimate(V, F, t); v = v.astype(float); B = BVH(V, F); k = B.nearest(v[f].mean(1))[0]; nf = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]]); f = f[:, ::-1].copy() if (nf * N[F[k]].mean(1)).sum() < 0 else f; m = M(v, f, boxmap(v, f) if uv is None else uv(v, f), skin, crease)
    if soft: k, b, _ = B.nearest(v); n = unit(N[F[k]].mean(1)); c = corner_normals(m); m.N = unit(c * (1 - soft) + n[f] * soft)
    return m


def stone(size, tris=120, cuts=13, skin=ROCK, chip=0.05, round_=16, soft=0.35, flat=0.0, crease=38, seed=None):
    """Broken rock: a lump struck by flat blows, edges a little worn. size = half extents."""
    V, F = _sphere; rg = State.rng if seed is None else np.random.default_rng(seed); q = unit(rg.normal(size=(cuts, 3))); hgt = rg.uniform(.68, 1.0, cuts)
    if flat: q = np.concatenate([q, [[0, -1, 0]]]); hgt = np.append(hgt, 1 - flat)
    q = np.concatenate([q, np.eye(3), -np.eye(3)]); hgt = np.append(hgt, np.full(6, 1.02)); r = (np.maximum(V @ q.T, 0) / hgt) ** round_; r = r.sum(1) ** (-1 / round_); o = rg.uniform(0, 50, 3); r = r * (1 + chip * fbm(V * 1.7 + o, 1, 3) - chip * .8 * np.maximum(0, fbm(V * 3.1 + o, 1, 2)) ** 1.0)
    return settle(V * r[:, None] * np.asarray(size, float), F, tris, skin, crease, soft)


def clay(S, tris, skin, crease=70, soft=0.85, uv=None):
    """A sculpted distance field (sdf.Sculpt) as a prop."""
    V, F = S.mesh(); return settle(V, F, tris, skin, crease, soft, uv=uv)


def sculpt(lo, hi, h, *shapes):
    """shapes: (shape, blend) to add, or (shape, blend, -1) to carve, in order."""
    S = sdf.Sculpt(lo, hi, h)
    for s in shapes: (S.sub if len(s) > 2 and s[2] < 0 else S.add)(s[0], s[1])
    return S


def bone(a, b, r, tris=130, knob=1.55, bend=0.04, skin=BONE):
    """A long bone with a double knuckle at both ends."""
    a, b = np.asarray(a, float), np.asarray(b, float); L = np.linalg.norm(b - a); k = r * knob; e = L / 2 - k; w = k * .62; P = np.array([[0, -e, 0], [L * bend, -e * .35, 0], [L * bend, e * .35, 0], [0, e, 0]]); h = max(r / 3.2, L / 90)
    S = sculpt([-k * 2.2 - L * bend, -L / 2 - k, -k * 1.6], [k * 2.2 + L * bend, L / 2 + k, k * 1.6], h, (sdf.tube(bez(P, 9), np.interp(np.linspace(-1, 1, 9), [-1, -.5, 0, .5, 1], [r * 1.25, r * .92, r * .85, r * .95, r * 1.25])), 0), *[(sdf.ell((x * w, y * e + y * k * .25, 0), (k * .86, k * .95, k * .8)), r * .7) for x in (-1, 1) for y in (-1, 1)])
    return clay(S, tris, skin).stand((a + b) / 2, b - a, [j(1), j(1), j(1) + .01])


def tooth(pts, r, tris=0, sides=7, skin=BONE, flat=.75, n=5, root=True):
    """A curved, tapering fang. pts run from the root to the point."""
    n = seg(n, 2) + 1; P = bez(pts, n); t = np.linspace(0, 1, n); w = np.clip((1 - t ** 1.7), .04, 1); s = np.stack([w, w * flat], 1); return sweep(P, circle(r, seg(sides, 4)), skin, skin, Y, s, 0, 0, (root, 1), 70)


def leaf(P, w, fold=0.25, up=Y, skin=LEAF, tint0=1.0, tint1=1.0, wind=(0, 1), strip=None, mid=True, tip=0.02, across=False, crease=80, lean=None):
    """A blade along a spine P with its width at each point; the halves fold down from the midrib. Two-sided. across lays the veins sideways, as in a banana leaf."""
    P = np.asarray(P, float); n = len(P); w = np.broadcast_to(np.asarray(w, float), n); T, N, B = frames(P, up); s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]); t = s / s[-1]; h = (w / 2)[:, None]; l, r = P - B * h - N * h * fold, P + B * h - N * h * fold; c = (np.floor(rnd(0, 16)) if strip is None else strip) / 16
    cols = [r, P, l] if mid else [r, l]; m = len(cols); V = np.stack(cols, 1).reshape(-1, 3); F = grid(m, n, False)
    if across: x = np.concatenate([[[k * hw, 0] for k in ((1, 0, 1) if mid else (1, 1))] for hw in w / 2]); uv = np.stack([np.repeat(s, m), -x[:, 0]], 1)
    else: x = np.linspace(0, 1, m); uv = np.stack([np.tile(c + x / 16, n), np.repeat(-s, m) + rnd()], 1) / State.k
    A = np.linalg.norm(np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]), axis=1); F = F[A > 1e-9]; o = M(V, F, uv[F], skin, crease, True); q = np.repeat(t, m)[:, None]; o.C = o.C * (np.asarray(tint0, float) * (1 - q) + np.asarray(tint1, float) * q); o.W = wind[0] + (wind[1] - wind[0]) * q[:, 0] ** 1.5
    return o


def puffy(m, c, k=0.5, up=0.4):
    """Bends the normals of foliage outwards from c, so a crown shades as one soft volume."""
    n = corner_normals(m); d = unit(m.V[m.F] - np.asarray(c, float)) + [0, up, 0]; g = np.where((n * d).sum(-1, keepdims=True) < 0, -n, n); m.N = unit(g * (1 - k) + unit(d) * k); return m


def hull(V, tris=60):
    V = V.V if isinstance(V, M) else np.asarray(V, float); h = ConvexHull(V); F = h.simplices.copy(); c = V[h.vertices].mean(0); n = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]); f = (n * (V[F[:, 0]] - c)).sum(1) < 0; F[f] = F[f][:, ::-1]; u, i = np.unique(F, return_inverse=True); v, f = V[u], i.reshape(-1, 3)
    if len(f) > tris: v, f, _ = decimate(v, f, tris)
    return M(v, f, boxmap(v, f), ROCK)


def crate(lo, hi): lo, hi = np.asarray(lo, float), np.asarray(hi, float); return hull(np.array([[a, b, c] for a in (0, 1) for b in (0, 1) for c in (0, 1)]) * (hi - lo) + lo)


# ---------------------------------------------------------------- finishing

def corner_normals(m):
    """Area and angle weighted, split where faces meet more sharply than their crease angle: bevels shade as round edges, flats stay flat."""
    V, F = m.V, m.F; fn = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]); ar = np.linalg.norm(fn, axis=1); n = fn / np.maximum(ar, 1e-15)[:, None]; ang = np.stack([np.arccos(np.clip((unit(V[F[:, (k + 1) % 3]] - V[F[:, k]]) * unit(V[F[:, (k + 2) % 3]] - V[F[:, k]])).sum(1), -1, 1)) for k in range(3)], 1); w = (ar[:, None] * ang).ravel()
    c = F.ravel(); o = np.argsort(c, kind="stable"); cnt = np.bincount(c, minlength=len(V)); st = np.concatenate([[0], np.cumsum(cnt)[:-1]]); d = cnt[c]; i = np.repeat(np.arange(len(c)), d); off = np.arange(len(i)) - np.repeat(np.cumsum(d) - d, d); q = o[st[c[i]] + off]; fi, fj = i // 3, q // 3
    ok = (n[fi] * n[fj]).sum(1) >= np.minimum(m.S[fi], m.S[fj]) - 1e-6; i, q, fj = i[ok], q[ok], fj[ok]; return unit(np.stack([np.bincount(i, w[q] * n[fj, k], len(c)) for k in range(3)], 1)).reshape(-1, 3, 3)


def arrays(m):
    """The vertex layout of ASSETS.md for one material: every corner that agrees on everything is shared."""
    N = np.where(np.isnan(m.N), corner_normals(m), m.N); U = m.U - np.floor(m.U.reshape(-1, 2).min(0)); T = corner_tangents(m.V, m.F, N.reshape(-1, 3), U) if False else _tangents(m.V, m.F, N, U); v = m.F.ravel(); n, u, t = N.reshape(-1, 3), U.reshape(-1, 2), T.reshape(-1, 4); l = np.repeat(m.L, 3)
    key = np.concatenate([v[:, None], np.round(n * 200), np.round(u * 4096), l[:, None], t[:, 3:] > 0], 1).astype(np.int64); _, a, b = np.unique(key, axis=0, return_index=True, return_inverse=True); return dict(V=m.V[v[a]], N=n[a], U=u[a], T=t[a], L=l[a], C=m.C[v[a]], W=m.W[v[a]], F=b.ravel().reshape(-1, 3))


def _tangents(V, F, N, U):
    e1, e2 = V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]; a, b = (U[:, 1] - U[:, 0]) * [1, -1], (U[:, 2] - U[:, 0]) * [1, -1]; det = a[:, 0] * b[:, 1] - b[:, 0] * a[:, 1]; r = np.where(np.abs(det) < 1e-14, 0, 1 / np.where(det == 0, 1, det))[:, None]
    S, B = unit((e1 * b[:, 1:] - e2 * a[:, 1:]) * r), unit((e2 * a[:, :1] - e1 * b[:, :1]) * r); ar = np.linalg.norm(np.cross(e1, e2), axis=1, keepdims=True); k = np.concatenate([F.reshape(-1, 1), np.round(N.reshape(-1, 3) * 200), np.round(U.reshape(-1, 2) * 4096), np.repeat(det > 0, 3)[:, None]], 1).astype(np.int64); _, i = np.unique(k, axis=0, return_inverse=True); i = i.ravel(); m = i.max() + 1
    s, t = (np.stack([np.bincount(i, np.repeat((q * ar)[:, c], 3), m) for c in range(3)], 1)[i] for q in (S, B)); n = N.reshape(-1, 3); x = s - n * (n * s).sum(1, keepdims=True); bad = np.linalg.norm(x, axis=1) < 1e-9; x[bad] = np.cross(n[bad], np.where(np.abs(n[bad][:, 1:2]) < .9, [[0, 1, 0]], [[1, 0, 0]])); x = unit(x)
    return np.concatenate([x, np.where((np.cross(n, x) * t).sum(1) < 0, -1, 1)[:, None]], 1).reshape(-1, 3, 4)


def shade(parts, reach, ground, strength=0.9):
    """Ambient occlusion of a whole model into the vertex colours of its parts [(arrays, offset, is_leaf)]."""
    V, F, o = [], [], 0
    for a, at, _ in parts: V.append(a["V"] + at); F.append(a["F"] + o); o += len(a["V"])
    if ground is not None: g = 30; V.append(np.array([[-g, ground, -g], [g, ground, -g], [g, ground, g], [-g, ground, g]], float)); F.append(np.array([[0, 2, 1], [0, 3, 2]]) + o)
    b = BVH(np.concatenate(V), np.concatenate(F))
    for a, at, lf in parts:
        p = a["V"] + at; e = reach * .012; q = b.ao(p + a["N"] * e, a["N"], 48, reach, 1e-4)
        if lf.any(): q2 = b.ao(p - a["N"] * e, -a["N"], 48, reach, 1e-4); q = np.where(lf, .45 + .55 * np.maximum(q, q2), q)
        a["C"] = np.clip(a["C"] * (1 - strength + strength * np.clip(q * 1.12, .12, 1))[:, None], 0, 1)


def save(path, nodes):
    """nodes: [(name, parent, offset, {material: arrays})]"""
    buf = bytearray(); views, acc, N, gm, mats, roots, ix = [], [], [], [], [], [], {}
    def put(a, comp, typ, target, mm=False, norm=False):
        while len(buf) % 4: buf.append(0)
        d = a.tobytes(); views.append(dict(buffer=0, byteOffset=len(buf), byteLength=len(d), target=target)); buf.extend(d); x = dict(bufferView=len(views) - 1, componentType=comp, count=len(a), type=typ)
        if norm: x["normalized"] = True
        if mm: x["min"], x["max"] = a.min(0).astype(float).tolist(), a.max(0).astype(float).tolist()
        acc.append(x); return len(acc) - 1
    f = np.float32
    for name, parent, at, geo in nodes:
        n = dict(name=name)
        if np.any(np.asarray(at) != 0): n["translation"] = [float(x) for x in at]
        if geo:
            pr = []
            for mat, a in geo.items():
                if mat not in mats: mats.append(mat)
                c = np.round(np.concatenate([a["C"], a["W"][:, None]], 1) * 255).astype(np.uint8); big = len(a["V"]) > 65535; pr.append(dict(attributes=dict(POSITION=put(a["V"].astype(f), 5126, "VEC3", 34962, True), NORMAL=put(a["N"].astype(f), 5126, "VEC3", 34962), TANGENT=put(a["T"].astype(f), 5126, "VEC4", 34962), TEXCOORD_0=put(a["U"].astype(f), 5126, "VEC2", 34962), TEXCOORD_1=put(np.stack([a["L"], a["L"] * 0], 1).astype(f), 5126, "VEC2", 34962), COLOR_0=put(c, 5121, "VEC4", 34962, norm=True)), indices=put(a["F"].ravel().astype(np.uint32 if big else np.uint16), 5125 if big else 5123, "SCALAR", 34963), material=mats.index(mat), mode=4))
            gm.append(dict(name=name, primitives=pr)); n["mesh"] = len(gm) - 1
        N.append(n); ix[name] = len(N) - 1; roots.append(ix[name]) if parent is None else N[ix[parent]].setdefault("children", []).append(ix[name])
    while len(buf) % 4: buf.append(0)
    G = json.dumps(dict(asset=dict(version="2.0", generator="CHUM Tools/art/world"), scene=0, scenes=[dict(nodes=roots)], nodes=N, meshes=gm, materials=[dict(name=k, doubleSided=k == "Leaf", pbrMetallicRoughness=dict(metallicFactor=0, roughnessFactor=.8)) for k in mats], buffers=[dict(byteLength=len(buf))], bufferViews=views, accessors=acc), separators=(",", ":")).encode(); G += b" " * (-len(G) % 4)
    d = struct.pack("<III", 0x46546C67, 2, 28 + len(G) + len(buf)) + struct.pack("<II", len(G), 0x4E4F534A) + G + struct.pack("<II", len(buf), 0x004E4942) + bytes(buf); p = Path(path); p.parent.mkdir(parents=True, exist_ok=True); t = p.with_suffix(".tmp"); t.write_bytes(d); t.replace(p); return len(d)


MODELS = {}
def model(name, group, lod=None, ao=0.5, ground=0.0, k=1.0, variants=1):
    """Registers a function returning a mesh, or a dict: '' the body, 'name' or 'parent/name' -> (mesh, offset) moving parts, 'col' a physics hull."""
    def deco(fn): MODELS[name] = dict(fn=fn, group=group, lod=lod, ao=ao, ground=ground, k=k); return fn
    return deco


def make(name):
    o = MODELS[name]; nodes, info = [], []
    for li, d in enumerate([1.0] + ([o["lod"]] if o["lod"] else [])):
        State.d, State.k, State.rng = d, o["k"], np.random.default_rng(zlib.crc32(name.replace("_damaged", "").encode())); r = o["fn"](); r = {"": r} if isinstance(r, M) else r; suf = f"_LOD{li}" if li else ""; parts, made = [], []
        for key, val in r.items():
            if key == "col":
                if li == 0: State.k = 1.0; a = arrays(join(val)); nodes.append((name + "_COL", None, (0, 0, 0), {"Prop": a}))
                continue
            m, at = val if isinstance(val, tuple) else (val, (0, 0, 0)); path = (key or name).split("/"); geo = {}; full = np.asarray(at, float) + sum((np.asarray(r["/".join(path[:i])][1], float) for i in range(1, len(path))), np.zeros(3))
            for mat, h in (("Prop", ~m.G), ("Leaf", m.G)):
                if h.any(): s = m.copy(); s.F, s.U, s.L, s.S, s.G, s.N = m.F[h], m.U[h], m.L[h], m.S[h], m.G[h], m.N[h]; geo[mat] = arrays(s); parts.append((geo[mat], full, np.full(len(geo[mat]["V"]), mat == "Leaf")))
            made.append((path[-1] + suf, (path[-2] + suf) if len(path) > 1 else None, at, geo))
        shade(parts, o["ao"], o["ground"]); nodes = made + nodes if li == 0 else nodes + made; info.append(sum(len(a["F"]) for a, _, _ in parts))
        if li == 0: lo = np.min([(a["V"] + t).min(0) for a, t, _ in parts], 0); hi = np.max([(a["V"] + t).max(0) for a, t, _ in parts], 0); nv = sum(len(a["V"]) for a, _, _ in parts)
    size = save(RES / f"Models/{name}.glb", nodes); return dict(name=name, tris=info, verts=nv, lo=lo, hi=hi, kb=size // 1024)
