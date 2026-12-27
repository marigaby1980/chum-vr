"""CUTS: the carcass a butcher works on. Reads a finished monster and writes carcass_cut_<monster>.glb: the same bones and skin, but the
dead weight sags, and at every stage real pieces are missing. Openings are geometry and not paint, because the job is done at arm's length:
both eyes see round the edge, a hand reaches in, the outline breaks, and a Quest pays for triangles instead of rays.

    python3 cuts.py [ripjaw hookmaw leviathan]        seconds; run it again after a monster has been rebuilt

Nodes: rest (head, fins, tail: always shown) and cut0..cut3 (the trunk at butcher stage 0..3; stage 4 is carcass_ribs_<monster>).
COLOR_0: r what it is (0 hide; .10 cut skin, .16-.38 fat, .44-.62 muscle; .75 bone; .85 gut; 1 blood), g light that gets in, b blood, a 1 = scales.
TEXCOORD_0: hide: the monster's own picture; everything else: metres, y across the fibres.
"""
import sys
import numpy as np
from scipy.ndimage import gaussian_filter1d, map_coordinates
from lib import glb, mesh
from lib.build import MODELS
from lib.mesh import unit
from lib.native import BVH, decimate_uv, fbm

f, PI = np.float32, np.pi
REST = 1.9          # how far a dead monster rolls over, ServerWorld.Monsters.Drift: one flank looks up. Blood runs away from there.
UP, SIDE = np.array([-np.sin(REST), np.cos(REST)]), np.array([np.cos(REST), np.sin(REST)])
step = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((np.asarray(x, float) - a) / (b - a), 0, 1))
wave = lambda a, freq, seed: fbm(np.stack([np.cos(a), np.sin(a), 0 * a + seed * 3.7], 1), freq, 3, seed)
along = lambda x, freq, seed: fbm(np.stack([x, 0 * x + seed * 1.9, 0 * x], 1), freq, 3, seed)

# k: thickness of skin and fat against the ripjaw's. stages: openings as (z, angle from the back, half length, half width, depth, ribs, flaps at).
KINDS = dict(
    ripjaw=dict(k=1.0, cap=9, near=.022, far=.060, ribs=(-.40, -.083, -1.06, .0118), stages=(
        [], [(-.47, 1.50, .105, .082, .046, 0, (3.9,)), (-.86, 1.30, .085, .066, .038, 0, (2.4,))],
        [(-.48, 1.92, .185, .150, .072, 1, (3.9, 5.7)), (-.88, 1.34, .135, .098, .056, 1, (5.2,)), (-1.19, 1.95, .100, .088, .046, 0, (4.0,))],
        [(-.62, 1.62, .325, .150, .072, 1, (3.5, 4.9, .3)), (-1.16, 1.55, .150, .108, .044, 0, (4.0,)), (-1.47, 1.62, .095, .056, .026, 0, (5.3,))])),
    hookmaw=dict(k=2.6, cap=-.85, near=.085, far=.26, ribs=(-1.0, -.33, -4.4, .046), stages=(
        [], [(-2.0, 1.50, .42, .48, .14, 0, (3.9,)), (-3.3, 1.30, .34, .40, .12, 0, (2.4,))],
        [(-2.0, 1.90, .66, .80, .21, 1, (3.9, 5.7)), (-3.35, 1.34, .50, .58, .17, 1, (5.2,)), (-4.45, 1.95, .36, .42, .13, 0, (4.0,))],
        [(-2.5, 1.62, 1.15, .86, .22, 1, (3.5, 4.9, .3)), (-4.35, 1.55, .52, .52, .14, 0, (4.0,))])),
    leviathan=dict(most=(13500, 20500), k=3.0, cap=9, near=.13, far=.60, ribs=(-3.0, -.40, -33.0, .052), stages=(
        [], [(-5.5, 1.50, .55, .60, .16, 0, (3.9,)), (-10.5, 1.30, .50, .55, .15, 0, (2.4,)), (-16.0, 1.6, .5, .5, .14, 0, (4.4,))],
        [(-5.5, 1.62, .95, .85, .24, 1, (3.6, 5.6)), (-10.5, 1.32, .85, .75, .22, 1, (4.3,)), (-16.0, 1.62, .80, .66, .20, 1, (2.2,)), (-22.0, 1.45, .60, .55, .16, 0, (3.9,))],
        [(-6.0, 1.62, 1.7, .95, .26, 1, (3.5, 4.9, .3)), (-11.0, 1.40, 1.5, .90, .25, 1, (4.3, 2.6)), (-16.5, 1.62, 1.3, .80, .22, 1, (2.2, 5.2)), (-22.0, 1.45, 1.1, .68, .18, 1, (3.9,)), (-28.0, 1.55, .7, .5, .14, 0, (4.6,))])))


class Tube:
    """The trunk as a smooth surface over (z, angle from the back towards the flank that ends up on top)."""
    def __init__(s, V, F, z1, z0):
        s.z1, s.z0, nz, nt, bvh = z1, z0, 150, 96, BVH(V, F); s.zs = np.linspace(z1, z0, nz); edge = .006 * (z0 - z1); big = 2.5 * np.abs(V[:, :2]).max(); s.nt = nt
        o = lambda x, y, z: np.stack([x + 0 * z, y + 0 * z, np.clip(z, z1 + edge, z0 - edge)], 1); top = big - bvh.cast(o(.001, big, s.zs), np.tile([0., -1, 0], (nz, 1)))[0]; low = bvh.cast(o(.001, -big, s.zs), np.tile([0., 1, 0], (nz, 1)))[0] - big
        mid = np.where((top < big) & (top > -big) & (low > -big) & (low < big), (top + low) / 2, np.nan); ok = np.isfinite(mid); s.mid = gaussian_filter1d(np.interp(s.zs, s.zs[ok], mid[ok]), 2)
        th = -PI + 2 * PI * np.arange(nt) / nt; Z, T = (q.ravel() for q in np.meshgrid(s.zs, th, indexing="ij")); D = np.stack([-np.sin(T), np.cos(T), 0 * T], 1); C = o(0 * Z, np.interp(Z, s.zs, s.mid), Z)
        t, k, _ = bvh.cast(C + D * big, -D); R = np.where(k >= 0, big - t, np.nan).reshape(nz, nt); bad = ~np.isfinite(R).any(1); R[bad] = 0; R = np.where(np.isfinite(R), R, np.nanmedian(R, 1, keepdims=True)); R = gaussian_filter1d(gaussian_filter1d(R, .8, 0), 1.0, 1, mode="wrap")
        s.R = np.pad(R, ((0, 0), (6, 6)), mode="wrap"); full = np.linspace(-PI, PI, 361); P = np.stack([s.S(np.full(361, z), full) for z in s.zs]); L = np.concatenate([np.zeros((nz, 1)), np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=2), 1)], 1); s.A = L - L[:, 180:181]
    def r(s, z, t): return map_coordinates(s.R, [np.clip((z - s.z1) / (s.z0 - s.z1), 0, 1) * (len(s.zs) - 1), (np.mod(t + PI, 2 * PI)) / (2 * PI) * s.nt + 6], order=2, mode="nearest")
    def axis(s, z): return np.stack([0 * z, np.interp(z, s.zs, s.mid)], 1)
    def S(s, z, t, d=0): q = s.r(z, t) - d; return np.stack([-np.sin(t) * q, np.cos(t) * q + np.interp(z, s.zs, s.mid), z], 1)
    def n(s, z, t): e = .004 * (s.z0 - s.z1); return unit(np.cross(s.S(z, t + .03) - s.S(z, t - .03), s.S(z + e, t) - s.S(z - e, t)))
    def arc(s, z, t): return map_coordinates(s.A, [np.clip((z - s.z1) / (s.z0 - s.z1), 0, 1) * (len(s.zs) - 1), (np.clip(t, -PI, PI) + PI) / (2 * PI) * 360], order=1, mode="nearest")
    def angle(s, z, a):
        lo, hi = np.full(len(z), -PI), np.full(len(z), PI)
        for _ in range(22): m = (lo + hi) / 2; k = s.arc(z, m) < a; lo, hi = np.where(k, m, lo), np.where(k, hi, m)
        return (lo + hi) / 2
    def at(s, z, a, d=0): t = s.angle(z, a); return s.S(z, t) - s.n(z, t) * np.broadcast_to(d, z.shape)[:, None]


class Cut:
    """One opening: a wandering outline round a middle, in metres along the body (z) and round it (a)."""
    def __init__(s, tube, spec, seed, k): s.z, th, s.hl, s.ha, s.D, s.ribs, s.flaps = spec; s.a = float(tube.arc(np.array([s.z]), np.array([th]))[0]); s.seed, s.k = seed, k
    def rad(s, p):
        n = 2.7; r = (np.abs(np.cos(p) / s.hl) ** n + np.abs(np.sin(p) / s.ha) ** n) ** (-1 / n); m = min(s.hl, s.ha)
        return r * (1 + .10 * wave(p, 1.1, s.seed)) + m * (.07 * wave(p, 4.5, s.seed + 9) + .05 * np.maximum(wave(p, 9, s.seed + 17) - .25, 0) * 2)
    def polar(s, z, a): u, v = z - s.z + (a - s.a) * .22, a - s.a; return np.hypot(u, v), np.arctan2(v, u)
    def field(s, z, a): r, p = s.polar(z, a); return s.rad(p) - r
    def place(s, r, p): u, v = r * np.cos(p), r * np.sin(p); return s.z + u - v * .22, s.a + v
    def lift(s, p): return s.k * .011 * np.maximum(wave(p, 2.6, s.seed + 31) + .15, 0)


def smooth(P, F):
    _, i = np.unique(np.round(P * 2e4).astype(np.int64), axis=0, return_inverse=True); i = i.ravel(); N = np.zeros((i.max() + 1, 3)); c = np.cross(P[F[:, 1]] - P[F[:, 0]], P[F[:, 2]] - P[F[:, 0]])
    for q in range(3): np.add.at(N, i[F[:, q]], c)
    return unit(N[i])


def refine(M, F, pos, want):
    """Splits every edge that is too long, so that neighbours always agree and nothing cracks."""
    for _ in range(9):
        E = np.sort(np.concatenate([F[:, [0, 1]], F[:, [1, 2]], F[:, [2, 0]]]), 1); E, inv = np.unique(E, axis=0, return_inverse=True); P = pos(M); L = np.linalg.norm(P[E[:, 0]] - P[E[:, 1]], axis=1); m = (M[E[:, 0]] + M[E[:, 1]]) / 2
        m[:, :2] = unit(m[:, :2]); k = L > want(m) * 1.35
        if not k.any(): break
        new = np.full(len(E), -1); new[k] = len(M) + np.arange(k.sum()); M = np.concatenate([M, m[k]]); C = new[inv.reshape(3, -1).T]; out = []
        for (a, b, c), (x, y, z) in zip(F.tolist(), C.tolist()):
            if x < 0 and y < 0 and z < 0: out.append((a, b, c)); continue
            if x >= 0 and y >= 0 and z >= 0: out += [(a, x, z), (x, b, y), (z, y, c), (x, y, z)]; continue
            while x < 0 or (z >= 0): a, b, c, x, y, z = b, c, a, y, z, x          # the first edge is split, the last one is not
            out += [(a, x, c), (x, b, c)] if y < 0 else [(x, b, y), (a, x, y), (a, y, c)]
        F = np.array(out)
    return M, F


def clip(M, F, h):
    """Keeps what lies where h <= 0."""
    M, h, out, new = list(M), list(h), [], {}
    def mid(i, j):
        i, j = min(i, j), max(i, j)
        if (i, j) not in new: t = h[i] / (h[i] - h[j]); q = M[i] + (M[j] - M[i]) * t; q[:2] = unit(q[:2]); new[i, j] = len(M); M.append(q); h.append(0)
        return new[i, j]
    for t in F.tolist():
        P = []
        for a in range(3):
            i, j = t[a], t[(a + 1) % 3]
            if h[i] <= 0: P.append(i)
            if (h[i] <= 0) != (h[j] <= 0): P.append(mid(i, j))
        for q in range(1, len(P) - 1): out.append((P[0], P[q], P[q + 1]))
    return np.array(M), np.array(out)


class Flesh:
    """Grids of flesh, collected as (positions, metres, colour) and turned the right way round."""
    def __init__(s): s.P, s.UV, s.C, s.F, s.n = [], [], [], [], 0
    def grid(s, P, uv, layer, blood, out, close=False):
        """P: rows x columns x 3. out: where the outside is, per vertex or one for all."""
        a, b = P.shape[:2]; i = np.arange(a * b).reshape(a, b); F = np.concatenate([np.stack([i[:-1, :-1], i[1:, :-1], i[1:, 1:]], -1).reshape(-1, 3), np.stack([i[:-1, :-1], i[1:, 1:], i[:-1, 1:]], -1).reshape(-1, 3)]); P = P.reshape(-1, 3)
        c = np.cross(P[F[:, 1]] - P[F[:, 0]], P[F[:, 2]] - P[F[:, 0]]); F = F[np.linalg.norm(c, axis=1) > 1e-10]; o = np.broadcast_to(out, (a, b, 3)).reshape(-1, 3); c = np.cross(P[F[:, 1]] - P[F[:, 0]], P[F[:, 2]] - P[F[:, 0]])
        if (c * o[F[:, 0]]).sum() < 0: F = F[:, ::-1]
        full = lambda q: np.broadcast_to(q, (a, b)).reshape(-1); s.P.append(P); s.UV.append(np.asarray(uv).reshape(-1, 2)); s.C.append(np.stack([full(layer), np.ones(a * b), np.clip(full(blood), 0, 1), np.zeros(a * b)], 1)); s.F.append(F + s.n); s.n += a * b
    def pipe(s, path, r, layer, blood, up, sides=8, flat=1.0):
        """up: one direction per point that is never along the path."""
        T = unit(np.gradient(path, axis=0)); B = unit(np.cross(T, up)); N = np.cross(B, T); w = np.linspace(0, 2 * PI, sides + 1); r = np.broadcast_to(r, (len(path),))
        O = B[:, None] * np.cos(w)[None, :, None] + N[:, None] * (np.sin(w) * flat)[None, :, None]; L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))])
        s.grid(path[:, None] + O * r[:, None, None], np.stack(np.broadcast_arrays(w[None] * r.mean(), L[:, None]), -1), layer, np.asarray(blood)[:, None] if np.ndim(blood) else blood, O)


def opening(G, T, c, seed, ribs, k, stage):
    """Wall, floor, ribs, flaps, runs and what falls out of one opening."""
    r = np.random.default_rng(seed); fine = np.linspace(0, 2 * PI, 721); R = c.rad(fine); z, a = c.place(R, fine); L = np.concatenate([[0], np.cumsum(np.hypot(np.diff(z), np.diff(a)))])
    n = int(np.clip(L[-1] / (.024 * k), 26, 60)); p = np.interp(np.linspace(0, L[-1], n + 1), L, fine); p[-1] = 2 * PI; R = c.rad(p); U = np.linspace(0, L[-1], n + 1); lift, m = c.lift(p), min(c.hl, c.ha)
    # A knife went in here steeply and there at a slant; fat is thicker towards the belly.
    fat = k * .017 * (1 + .30 * np.sin(p) + 1.5 * wave(p, 1.9, seed + 3)).clip(.12, 2.0); wide = np.minimum(c.D * (.24 + .62 * step(-.3, .7, wave(p, 1.6, seed + 5))), .40 * m); rest = np.maximum(c.D - fat, .3 * c.D); bulge = k * .004 * wave(p, 7, seed + 7)
    rows = [(-.006 * k, .002 * k - .6 * lift, .10, .5), (.0008 * k, .0025 * k - lift, .10, .6), (.0022 * k, .0060 * k - .8 * lift, .145, .55), (.10 * wide - bulge, .0060 * k + .20 * fat - .4 * lift, .18, .22), (.22 * wide - bulge * 1.6, .55 * fat + .003 * k, .26, .38),
            (.42 * wide - bulge, .85 * fat + .003 * k, .33, .62), (.55 * wide, fat + .003 * k, .385, .80), (.62 * wide + .004 * k, fat + .004 * k, .45, .45), (.78 * wide + bulge, fat + .40 * rest, .50, .3), (.92 * wide + bulge * 2, fat + .78 * rest, .55, .35), (wide + .010 * k, c.D * (1 + 0 * p), .60, .5)]
    grid, uv, cum = [], [], 0 * p
    for i, (e, d, lay, bl) in enumerate(rows):
        z, a = c.place(np.maximum(R - e, .1 * m), p); q = T.at(z, a, d); cum = cum + (np.linalg.norm(q - grid[-1], axis=1) if grid else 0); grid.append(q); uv.append(np.stack([cum, U], 1))
    lay, bl = (np.array([w[j] for w in rows])[:, None] for j in (2, 3)); mz, ma = c.place(np.zeros(1), np.zeros(1)); middle = T.at(mz, ma, -.3 * m)[0]; grid = np.array(grid)
    G.grid(grid, np.array(uv), lay, bl + 1.5 * np.maximum(wave(p, 2.2, seed + 11) - .08, 0)[None] * (lay < .43), middle - grid)
    inner = np.maximum(R - wide - .010 * k, .1 * m); F = np.array([1, .8, .6, .4, .2, 0])[:, None]; z, a = c.place((inner[None] * F).ravel(), np.tile(p, len(F))); q = np.stack([z, a], 1)
    # Cut meat is never level: slabs with a step between them, and between the ribs some of it is left.
    slab = np.mod((z * .8 + (a - c.a) * .55) / (.052 * k) + .5 * fbm(np.stack([z, a, 0 * z], 1), 6 / k, 2, seed), 1); deep = c.D * (1 + .13 * fbm(np.stack([z, a, 0 * z], 1), 11 / k, 3, seed + 21)) - .010 * k * slab * step(1.0, .7, np.repeat(F, n + 1, 1).ravel()) - (.020 * k * step(.05, .45, fbm(np.stack([z, a, 0 * z], 1), 13 / k, 2, seed + 23)) if c.ribs else 0) * step(1, .75, np.repeat(F, n + 1, 1).ravel())
    P = T.at(z, a, deep).reshape(len(F), n + 1, 3); G.grid(P, q @ np.array([[.86, -.5], [.5, .86]]).T, .60 + .02 * (1 - F), .45, middle - P)
    if c.ribs:
        z0, dz, z1, rr = ribs; w = np.linspace(c.a - 1.6 * c.ha, c.a + 1.6 * c.ha, 90)
        for j, zr in enumerate(np.arange(z0, z1, dz)):
            zz = zr - .16 * (w - c.a) + .004 * k * along(w / k, 9, seed + j); inside = c.field(zz, w) > -.022 * k
            if inside.sum() < 12: continue
            w_ = np.linspace(w[inside][0], w[inside][-1], 15); zz = np.interp(w_, w, zz); t = np.linspace(-1, 1, 15); q = T.at(zz, w_, .0345 * k + rr * .5 + .004 * k * t * t); up = T.at(zz, w_, 0) - q; size = rr * (1 + .10 * along(w_ / k, 14, seed + 40 + j)) * (1 + .22 * t ** 6)
            stain = .20 + .75 * step(.55, 1, np.abs(t)) + .45 * np.maximum(along(w_ / k, 12, seed + 60 + j), 0)
            if stage == 3 and j % 4 == 2:      # one is snapped, and its ends do not meet
                for part, sgn in ((slice(0, 7), -1), (slice(8, 15), 1)): m_ = q[part].copy(); m_ += unit(up[part]) * (.012 * k * step(.7, 0, np.abs(t[part])))[:, None]; G.pipe(m_, size[part] * (1 - .55 * step(.22, .08, np.abs(t[part]))), .75, stain[part], up[part], 8, .8)
            else: G.pipe(q, size, .75, stain, up, 8, .8)
    taken = []
    for j, pf in enumerate(c.flaps):
        # The hide was pulled back here: it curls out of the opening and lies on the skin with its pale side up.
        half, long = k * r.uniform(.034, .052), k * r.uniform(.050, .085); s = np.linspace(-1, 1, 9); mid = np.interp(pf, p, U); pp = np.interp(np.mod(mid + s * half, U[-1]), U, p); Rf = c.rad(pp); lf = long * (1 - .55 * np.abs(s) ** 3) * (1 + .55 * along(s, 3.1, seed + 70 + j)); taken.append((mid, half))
        rows, uvs, lays, bls = [], [], [], []; rc = .0085 * k; lz, la = c.place(Rf, pp); mz, ma = c.place(np.array([c.rad(np.array([pf]))[0]]), np.array([pf])); dirz, dira = mz[0] - c.z, ma[0] - c.a; h_ = np.hypot(dirz, dira); dirz, dira = dirz / h_, dira / h_
        for v in np.linspace(0, 1, 9):
            e = v * lf + .001; ph = np.minimum(e / rc, PI * .56); x = rc * (1 - np.cos(ph)) + np.maximum(e - rc * PI * .56, 0); hgt = rc * np.sin(ph) + np.maximum(.0062 * k - rc * np.sin(PI * .56), -1) * step(PI * .56, PI * .56 + 1.6, e / rc) + .0065 * k * fbm(np.stack([s * 1.3 + j, 0 * s + v * 2.2, 0 * s], 1), 1.7, 2, seed + 80) * v
            hgt = hgt + .012 * k * step(.78, 1.0, v) * np.maximum(along(s, 1.7, seed + 90 + j), 0); edge = np.maximum(np.abs(s) ** 14, step(.97, 1, v)); hgt = np.where(edge > .9, -.0008 * k, hgt)
            rows.append(T.at(lz + dirz * (x - .001 * k), la + dira * (x - .001 * k), -hgt - lift.mean() * .5 * (1 - v))); uvs.append(np.stack([e, s * half], 1)); lays.append(np.where((edge > .9) | (v > .93), .13, .20 + .10 * step(-.3, .5, along(s + v, 2.0, seed + j)))); bls.append(.42 + .8 * np.maximum(along(s * 2 + v * 3, 1.3, seed + 95), 0) + .5 * (v < .12))
        P = np.array(rows); G.grid(P, np.array(uvs), np.array(lays), np.array(bls), P - T.S(P.reshape(-1, 3)[:, 2].astype(float), np.arctan2(-P[..., 0], P[..., 1] - T.axis(P[..., 2].ravel())[:, 1].reshape(P.shape[:2])).ravel(), .5 * m).reshape(P.shape))
    # Blood: over the rim and down the hide in strings of different length, each with a drop at its end.
    top = float(T.arc(np.array([c.z]), np.array([REST]))[0]); want, tries = int(r.integers(8, 12)), 0
    while want > 0 and tries < 90:
        tries += 1; g = r.uniform(0, U[-1]); pr = np.interp(g, U, p); z, a = c.place(c.rad(np.array([pr])), np.array([pr])); down = -1 if a[0] < top else 1; out = np.sin(pr) * down
        if out < .35 or abs(a[0] - top) < .05 * k or any(abs((g - q + U[-1] / 2) % U[-1] - U[-1] / 2) < h * 1.05 for q, h in taken): continue
        want -= 1; taken.append((g, .0045 * k)); length = k * min(.035 + r.exponential(.065), .24); w0 = k * r.uniform(.0030, .0062); m_ = max(9, int(length / (.0085 * k))); v = np.linspace(0, 1, m_ + 5)[1:-1]; x = np.concatenate([[-.006 * k, -.001 * k], v * length, [length + .3 * w0]]); u = np.clip(x / length, 0, 1)
        wander = k * .010 * along(x / k, 9, int(g * 1e4) % 997) * step(0, .03 * k, x); width = w0 * (1.25 - .85 * step(0, .75, u)); drop = np.exp(-((x - length + 1.1 * w0) / (1.25 * w0)) ** 2) * .95 * w0; width = np.maximum(width * step(length + .3 * w0, length - .5 * w0, x), 0) + drop * step(length + .32 * w0, length - .2 * w0, x); width[-1] = .0002
        zz, aa = z[0] + wander, a[0] + down * x; high = np.where(x < 0, -.0028 * k + .6 * float(np.interp(pr, p, lift)), .0003 * k) + float(np.interp(pr, p, lift)) * np.exp(-np.maximum(x, 0) / (.012 * k)); tilt = np.gradient(wander, x); P = []
        for o, hh in ((-1, 0), (-.45, .80), (.45, .80), (1, 0)): P.append(T.at(zz + o * width, aa - down * o * width * tilt, -(high + hh * width * .62 - (.0009 * k if hh == 0 else 0))))
        P = np.array(P).transpose(1, 0, 2); G.grid(P, np.stack(np.broadcast_arrays(x[:, None], width[:, None] * np.array([-1, -.45, .45, 1])), -1), 1.0, 1.0, T.n(zz, T.angle(zz, aa))[:, None])
    if c.ribs and c is not None and stage >= 2:
        # Something was holding this in.
        from scipy.interpolate import CubicSpline
        e = -1; q0, side = c.ha, c.hl; h = np.array([(.25, .05, -.8), (.16, .55, -.55), (.02, .92, -.10), (-.13, 1.10, .16), (-.30, 1.28, .10), (-.36, 1.52, .09), (-.20, 1.66, .09), (-.02, 1.50, .11), (.10, 1.24, .15), (.24, 1.02, .02), (.34, .70, -.5), (.40, .25, -.8)]) if stage == 2 else np.array(
            [(.45, .0, -.8), (.36, .5, -.55), (.25, .92, -.05), (.10, 1.14, .16), (-.06, 1.36, .10), (.02, 1.62, .09), (.18, 1.74, .10), (.26, 1.52, .12), (.10, 1.40, .30), (-.10, 1.55, .12), (-.24, 1.42, .10), (-.30, 1.12, .16), (-.38, .85, -.10), (-.45, .4, -.7), (-.5, .05, -.8)])
        t = np.linspace(0, len(h) - 1, 15 * (3 if stage == 2 else 4)); q = CubicSpline(np.arange(len(h)), h)(t); rad = .0155 * k * (1 + .14 * np.sin(t * 5.2) + .12 * along(t, .8, seed + 50)); path = T.at(c.z + q[:, 0] * min(c.hl, .19 * k), c.a + e * q[:, 1] * c.ha, np.where(q[:, 2] < 0, -q[:, 2] * c.D, -q[:, 2] * .10 * k)); ang = T.angle(path[:, 2].astype(float), c.a + e * q[:, 1] * c.ha)
        n_ = T.n(path[:, 2].astype(float), ang); path = path + n_ * np.where(q[:, 2] > 0, rad * .25, 0)[:, None]; G.pipe(path, rad, .85, .25 + .4 * np.maximum(along(t, .9, seed + 51), 0), n_, 9)


def lighter(m, want, name=None):
    """The same piece with fewer triangles. No corner is invented: each keeps its place in its picture, its weights and its colour."""
    from scipy.spatial import cKDTree
    F, V = m["F"].reshape(-1, 3).astype(int), m["V"]; _, first, weld = np.unique(np.round(V * 2e4).astype(np.int64), axis=0, return_index=True, return_inverse=True); weld = weld.ravel(); Fw = weld[F]; ok = (Fw[:, 0] != Fw[:, 1]) & (Fw[:, 1] != Fw[:, 2]) & (Fw[:, 2] != Fw[:, 0]); F, Fw = F[ok], Fw[ok]
    if want < len(F):
        q, U = decimate_uv(V[first], Fw.astype(np.int32), m["UV"][F], int(want)); q = q.reshape(-1, 3); key = lambda w, uv: np.concatenate([w[:, None] * 100., uv], 1)
        F = cKDTree(key(weld, m["UV"])).query(key(q.ravel(), U.reshape(-1, 2)))[1].reshape(-1, 3)
    u, i = np.unique(F, return_inverse=True); return {**{k: m[k][u] for k in ("V", "N", "UV", "T", "W", "C")}, "F": i.reshape(-1, 3).astype(np.uint32), "material": m["material"], "name": name or m["name"]}


def carcass(kind, K):
    src = glb.read(MODELS / f"{kind}.glb"); m = src["meshes"][0]; V, N, UV, TG, F = (np.asarray(m["V"], float), np.asarray(m["N"], float), np.asarray(m["UV"], float), np.asarray(m["T"], float), m["F"].reshape(-1, 3).astype(int))
    nb = len(src["bones"]); W = np.zeros((len(V), nb)); np.add.at(W, (np.repeat(np.arange(len(V)), 4), m["J"].ravel().astype(int)), m["Wt"].ravel()); k = K["k"]
    _, weld = np.unique(np.round(V * 2e4).astype(np.int64), axis=0, return_inverse=True); weld = weld.ravel(); lab = mesh.components(weld.max() + 1, weld[F]); lab = np.asarray(lab[0] if isinstance(lab, tuple) else lab)[weld]
    trunk = max(np.unique(lab), key=lambda i: np.ptp(V[lab == i, 2])); hide = (lab[F[:, 0]] == trunk) & (V[F][:, :, 2] < K["cap"]).all(1); used = np.unique(F[hide]); z1, z0 = V[used, 2].min(), V[used, 2].max(); T = Tube(V, F[hide], z1, z0)
    th = np.arctan2(-V[:, 0], V[:, 1] - T.axis(V[:, 2])[:, 1]); d = V[:, :2] - T.axis(V[:, 2]); near = np.linalg.norm(d, axis=1) / np.maximum(T.r(V[:, 2], th), 1e-4); hide &= ((near > .72) & (near < 1.35))[F].all(1); old = BVH(V, F[hide]); own = F[hide]
    span = z0 - z1; g = lambda z: step(z0 - .02 * span, z0 - .16 * span, z) * step(z1 + .05 * span, z1 + .30 * span, z)
    def sag(P):
        """Dead weight: flat underneath, wide where it rests, uneven all over."""
        z = P[:, 2]; c = T.axis(z); e = P[:, :2] - c; h, w = e @ UP, e @ SIDE; H, S_ = T.r(z, np.full(len(z), REST)), T.r(z, np.full(len(z), REST - PI / 2)); a = g(z); low = step(.35, -.75, h / H)
        lump = 1 + a * (.12 * fbm(P / k, 3.1, 2, 5) + .045 * fbm(P / k, 9, 2, 6)); fold = a * low * .020 * k * np.abs(fbm(P / k * [1, 1, 2.2], 7, 2, 8)); w2 = w * (1 + a * low * .34) * lump - np.sign(w) * fold; h2 = np.where(h < 0, h * (1 - .22 * a), h * (1 - .06 * a)) * lump; h2 = np.maximum(h2, -H * (1 - .30 * a) - np.maximum(-h - 1.05 * H, 0) * 1.0)
        return np.concatenate([c + h2[:, None] * UP + w2[:, None] * SIDE, z[:, None]], 1)
    tone = lambda n: np.tile([0, 1, 0, n], (1, 1)).astype(float); meshes = []; name = "carcass_" + kind
    def add(node, P, N_, uv, T4, F_, W_, C): T4 = np.concatenate([unit(T4[:, :3] - N_ * (T4[:, :3] * N_).sum(1, keepdims=True)), np.where(T4[:, 3:] < 0, -1., 1.)], 1); meshes.append(dict(name=node, material=name, V=P.astype(f), N=N_.astype(f), UV=uv.astype(f), T=T4.astype(f), F=F_.astype(np.uint32), W=W_.astype(f), C=np.clip(C, 0, 1).astype(f)))
    rest = F[~hide]; q, inv = np.unique(rest, return_inverse=True); add("rest", sag(V)[q], N[q], UV[q], TG[q], inv.reshape(-1, 3), W[q], np.repeat(tone(0), len(q), 0))
    lone = np.zeros(len(V), bool); lone[own.ravel()] = True; dirs = unit(d); base = np.concatenate([dirs, V[:, 2:3], near[:, None], UV, TG, N, W], 1)
    def pos(M): t = np.arctan2(-M[:, 0], M[:, 1]); c = T.axis(M[:, 2]); return np.concatenate([c + M[:, :2] * (T.r(M[:, 2], t) * M[:, 3])[:, None], M[:, 2:3]], 1)
    for stage, specs in enumerate(K["stages"]):
        cuts = [Cut(T, s, 11 * stage + 5 * i + 3, k) for i, s in enumerate(specs)]; q, inv = np.unique(own, return_inverse=True); M, Fs = base[q], inv.reshape(-1, 3)
        ang = lambda M: np.arctan2(-M[:, 0], M[:, 1]); fields = lambda M: np.max([c.field(M[:, 2], T.arc(M[:, 2], ang(M))) for c in cuts], 0) if cuts else np.full(len(M), -9.0)
        M, Fs = refine(M, Fs, pos, lambda M: np.clip(.45 * np.abs(fields(M)), K["near"], K["far"])); M, Fs = clip(M, Fs, fields(M)) if cuts else (M, Fs); q, inv = np.unique(Fs, return_inverse=True); M, Fs = M[q], inv.reshape(-1, 3); P, t = pos(M), ang(M); a, dist = T.arc(M[:, 2], t), np.maximum(-fields(M), 0); soak = np.zeros(len(M))
        for c in cuts:
            r_, ph = c.polar(M[:, 2], a); e = np.maximum(r_ - c.rad(ph), 0); P += T.n(M[:, 2], t) * (c.lift(ph) * np.exp(-e / (.012 * k)))[:, None]; below = np.where(a < c.a, -np.sin(ph), 0 * ph); soak = np.maximum(soak, np.exp(-e / (k * (.007 + .016 * np.clip(below, 0, 1)))))
        P = sag(P); near_n = smooth(P, Fs); mix = g(M[:, 2])[:, None]; Nh = unit(near_n * step(0, .25, mix) + unit(M[:, 10:13]) * (1 - step(0, .25, mix))); Ch = np.stack([0 * soak, 1 + 0 * soak, soak, 1 + 0 * soak], 1)
        G = Flesh()
        for i, c in enumerate(cuts): opening(G, T, c, 100 * stage + 17 * i + 7, K["ribs"], k, stage)
        if cuts:
            Pf, Ff, Cf, Uf = np.concatenate(G.P), np.concatenate(G.F), np.concatenate(G.C), np.concatenate(G.UV); tri, bary, _ = old.nearest(Pf.astype(f))[:3]; b = np.concatenate([1 - bary.sum(1, keepdims=True), bary], 1); Wf = (W[own[tri]] * b[..., None]).sum(1); Pf = sag(Pf); Nf = smooth(Pf, Ff)
            both = BVH(np.concatenate([P, Pf]).astype(f), np.concatenate([Fs, Ff + len(P)])); solid = Cf[:, 0] < .95; ao = both.ao((Pf + Nf * .0015 * k).astype(f), Nf.astype(f), 64, .15 * k); Cf[:, 1] = np.where(solid, np.clip(ao * 1.15, .03, 1), 1)
            Th = np.concatenate([unit(np.cross(Nf, np.cross([0, 0, 1.], Nf)) + 1e-6), np.ones((len(Pf), 1))], 1); n0 = len(P); P, Nh, Ch, Fs = np.concatenate([P, Pf]), np.concatenate([Nh, Nf]), np.concatenate([Ch, Cf]), np.concatenate([Fs, Ff + n0]); add(f"cut{stage}", P, Nh, np.concatenate([M[:, 4:6], Uf]), np.concatenate([M[:, 6:10], Th]), Fs, np.concatenate([M[:, 13:], Wf]), Ch)
        else: add(f"cut{stage}", P, Nh, M[:, 4:6], M[:, 6:10], Fs, M[:, 13:], Ch)
    if "most" in K: meshes = [lighter(q, K["most"][q["name"] != "rest"]) for q in meshes]
    meshes += [lighter(q, len(q["F"]) / 3, q["name"] + "_LOD1") for q in meshes]
    path = MODELS / f"carcass_cut_{kind}.glb"; glb.write(path, meshes, src["bones"]); print(path.name, f"{path.stat().st_size / 1e6:.2f} MB", ", ".join(f"{q['name']} {len(q['F'])}" for q in meshes))


if __name__ == "__main__":
    for kind in sys.argv[1:] or KINDS: carcass(kind, KINDS[kind])
