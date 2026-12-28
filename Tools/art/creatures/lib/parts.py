"""Pieces shared by several creatures: teeth, spined fins, eyes, limb and body tubes fitted to a sculpt."""
import numpy as np
from . import mesh
from .mesh import bez, unit
from .native import BVH, fbm
from .sdf import frame

f = np.float32


def tooth(base, dirn, length, radius, bend=0.15, side=None, sides=5, segs=3, broken=0.0, rng=None, squash=1.0):
    """A curved, slightly flattened cone. Row 0 sits in the gum, the last vertex is the tip. side: which way it hooks.
    Every tooth with the same sides and segs has the same faces, so they can share a texture."""
    base, d = np.asarray(base, float), unit(np.asarray(dirn, float)); side = np.asarray((0, 0, -1) if side is None else side, float); s = side - d * (side @ d); s = s / max(np.linalg.norm(s), 1e-6); b = np.cross(d, s)
    t = np.linspace(0, 1, segs + 1)[:-1] ** 0.9; keep = 1 - broken; V = []; rj = lambda k: 1 + (0 if rng is None else rng.uniform(-k, k))
    c = lambda q: base + d * length * q + s * length * bend * q * q
    prof = lambda q: radius * (1 - q) ** 0.75 * (1 + 0.25 * np.exp(-q * 14))
    a = np.linspace(0, 2 * np.pi, sides, endpoint=False)
    for q in t: V += [c(q * keep) + (s * np.cos(x) * squash + b * np.sin(x)) * prof(q * keep) for x in a]
    tip = c(keep) if broken == 0 else c(keep - 0.06) + s * radius * 0.35 * rj(0.9); V.append(tip); V = np.array(V)
    if broken: V[-1 - sides:-1] += np.outer(np.array([rj(1) - 1 for _ in range(sides)]) * length * 0.07, d) # jagged rim
    F = mesh.grid(sides, segs); e = len(V) - 1; k = np.arange(sides); last = (segs - 1) * sides; F = np.concatenate([F, np.stack([last + k, last + (k + 1) % sides, np.full(sides, e)], 1)]); return V.astype(f), F.astype(np.int32)


def tooth_uv(sides, segs, w, h):
    """uv in metres for tooth(): a strip w wide and h tall."""
    t = np.append(np.linspace(0, 1, segs + 1)[:-1] ** 0.9, 1.0); F = mesh.grid(sides, segs); i = np.arange(sides); j = np.arange(segs - 1); I, J = np.meshgrid(i, j); I, J = I.ravel(), J.ravel(); q = lambda i, j: np.stack([i / sides * w * (1 - 0.45 * t[j]) + w * 0.225 * t[j], -t[j] * h], -1)
    U = np.concatenate([np.stack([q(I, J), q(I + 1, J), q(I + 1, J + 1)], 1), np.stack([q(I, J), q(I + 1, J + 1), q(I, J + 1)], 1), np.stack([q(i, np.full(sides, segs - 1)), q(i + 1, np.full(sides, segs - 1)), q(i + 0.5, np.full(sides, segs))], 1)]); return U.astype(f)


class Fan:
    """A fin: spines (each a bent line from root to tip) with skin stretched between them.
    dips[g][k]: how far the skin's edge falls back at the in-between column k of gap g, 0..1: this is where it is torn."""
    def __init__(self, roots, tips, bends, radius, dips, thick=0.0015, billow=0.0, seed=1):
        self.S = np.stack([np.asarray(roots, float), np.asarray(tips, float)]); self.b = np.asarray(bends, float); self.r = np.broadcast_to(np.asarray(radius, float), len(self.S[0])); self.d = [np.asarray(x, float) for x in dips]; self.th, self.bil, self.seed = thick, billow, seed
        q = self.S[0]; n = np.cross(np.gradient(q, axis=0).mean(0), (self.S[1] - q).mean(0)); self.n = n / np.linalg.norm(n)

    def spine(self, i, t): t = np.asarray(t)[..., None]; a, c = self.S[0][i], self.S[1][i]; return a + (c - a) * t + self.b[i] * (t * (1 - t) * 4 * 0.5)

    def at(self, c, t):
        """c: 0..spines-1 across, t: 0..1 from root to edge. Returns point, half thickness, how much of a spine this is."""
        c, t = np.broadcast_arrays(np.asarray(c, float), np.asarray(t, float)); n = len(self.r); i = np.clip(np.floor(c).astype(int), 0, n - 2); u = c - i
        e = np.ones_like(c)
        for g in range(n - 1): m = i == g; k = len(self.d[g]); xs = np.concatenate([[0], (np.arange(k) + 1) / (k + 1), [1]]); e[m] = 1 - np.interp(u[m], xs, np.concatenate([[0], self.d[g], [0]]))
        tt = t * e; P = self.spine(i, tt) * (1 - u)[..., None] + self.spine(i + 1, tt) * u[..., None]; near = np.minimum(u, 1 - u); P = P + self.n * (self.bil * np.sin(np.pi * u) * np.sin(np.pi * np.clip(tt, 0, 1) ** 0.8) * np.where(i % 2, 1, -1))[..., None]
        R = np.where(u < 0.5, self.r[i], self.r[i + 1]) * (1 - tt * 0.93); return P, R, near, tt

    def sheet(self, cols, rows, side, sharp=True):
        """One face of the fin as a grid. cols, rows: parameter values. side: +1 or -1."""
        C, T = np.meshgrid(cols, rows); P, R, near, tt = self.at(C, T); w = np.maximum(1 - near / 0.16, 0) if not sharp else (near < 1e-6).astype(float); h = self.th * (1 - T ** 6) + R * (np.sqrt(np.clip(1 - (1 - w) ** 2, 0, 1)) if not sharp else w * 0.8)
        V = P + self.n * (side * h)[..., None]; F = mesh.grid(len(cols), len(rows), False); g = np.cross(V[0, 1] - V[0, 0], V[1, 0] - V[0, 0]) @ self.n
        if g * side < 0: F = F[:, ::-1]
        return V.reshape(-1, 3).astype(f), F, np.stack([near.ravel(), T.ravel(), tt.ravel(), C.ravel()], 1).astype(f)

    def laid_flat(self, P, like):
        """uv in metres: the fin as it lies in its own plane, so that a swept fin is not squashed. like: another uv of the same grid whose handedness it keeps."""
        c = (self.S[1] - self.S[0]).mean(0); up = unit(c - self.n * (c @ self.n)); q = P.reshape(-1, 3) - self.S[0].mean(0); uv = np.stack([q @ np.cross(self.n, up), q @ up], 1); g = lambda w: (lambda a, b: a[0] * b[1] - a[1] * b[0])(w[1] - w[0], w[P.shape[1]] - w[0])
        if g(uv) * g(like) < 0: uv[:, 0] *= -1
        return uv.astype(f)

    def build(self, rows, mids=None, dense=(14, 40), wrinkle=0.002, plane=False):
        """Low mesh (front sheet, back sheet) that share faces and uv, plus the detailed front sheet for baking."""
        n = len(self.r); cols = [0.0]
        for g in range(n - 1): k = len(self.d[g]); cols += [g + (j + 1) / (k + 1) for j in range(k)] + [g + 1.0]
        A, F, a = self.sheet(cols, rows, 1); B, _, _ = self.sheet(cols, rows, -1); dc = np.unique(np.concatenate([np.linspace(0, n - 1, (n - 1) * dense[0] + 1), cols])); dr = np.unique(np.concatenate([np.linspace(0, 1, dense[1]), rows])); H, G, at = self.sheet(dc, dr, 1, sharp=False)
        # skin puckers between the spines, streaks run from root to edge
        w = fbm(np.stack([at[:, 3] * 5, at[:, 2] * 1.4, at[:, 3] * 0 + self.seed], 1), 1.0, 4, self.seed, "ridged") - 0.4; web = np.clip(at[:, 0] / 0.2, 0, 1); H = H + self.n.astype(f) * f(w * web * wrinkle)[:, None]
        uv = flat_grid(A.reshape(len(rows), len(cols), 3)); uv = self.laid_flat(A.reshape(len(rows), len(cols), 3), uv) if plane else uv; return dict(A=A, B=B, F=F, uv=uv[F], hi=dict(V=H, F=G, attr=dict(fin=np.stack([at[:, 0], at[:, 2], at[:, 1]], 1))), at=a)


def flat_grid(P):
    """uv in metres for a grid of points: rows laid straight, widths kept."""
    nr, nc, _ = P.shape; s = np.concatenate([np.zeros((nr, 1)), np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=2), 1)], 1); s = s - s[:, -1:] / 2; v = np.concatenate([np.zeros((1, nc)), np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=2), 0)], 0); m = v.mean(1, keepdims=True); v = m * 0.35 + v * 0.65; return np.stack([s, v], 2).reshape(-1, 2).astype(f)


def eye(c, r, axis, nu=12, nv=6, cover=0.62):
    """Front part of an eyeball; uv is a disc in metres."""
    V, F, uv = mesh.ball(c, r, nu, nv, axis); d = (V - np.asarray(c, f)) @ unit(np.asarray(axis, float)).astype(f) / r; k = (d[F].mean(1) > np.cos(np.pi * cover)); F, uv = F[k], uv[k]; u, i = np.unique(F, return_inverse=True); return V[u], i.reshape(-1, 3).astype(np.int32), (uv * r * 2.6).astype(f)


def rings(hiV, hiF, centres, sides, up=(0, 1, 0), power=1.0, start=0.0, far=None):
    """Tube fitted round a sculpt: at each centre, cast rays inwards at the sculpt and space the hits evenly along the outline.
    centres: polyline inside the body. Returns grid of points (rings, sides, 3); column 0 starts at angle 'start' from up."""
    bvh = BVH(hiV, hiF); C = np.asarray(centres, float); T, N, B = mesh.frames(C, up); n = 160; a = start + np.linspace(0, 2 * np.pi, n, endpoint=False); far = far or float(np.linalg.norm(hiV.max(0) - hiV.min(0))); out = []
    for c, u, b in zip(C, N, B):
        D = np.cos(a)[:, None] * u + np.sin(a)[:, None] * b; t, k, _ = bvh.cast(c + D * far, -D, far * 0.9999); hit = k >= 0; r = far - t; r[~hit] = np.interp(np.where(~hit)[0], np.where(hit)[0], r[hit]) if hit.any() else 1e-3; P = c + D * r[:, None]
        L = np.linalg.norm(np.roll(P, -1, 0) - P, axis=1); s = np.concatenate([[0], np.cumsum(L ** power)]); q = np.linspace(0, s[-1], sides, endpoint=False); Pc = np.concatenate([P, P[:1]]); out.append(np.stack([np.interp(q, s, Pc[:, k]) for k in range(3)], 1))
    return np.array(out)


def ring_mesh(G, split=None):
    """Faces and uv (metres) for a grid from rings(). split: columns where the chart is cut (default: one cut at column 0)."""
    nr, ns, _ = G.shape; F = mesh.grid(ns, nr); i = np.arange(ns); j = np.arange(nr - 1); I, J = np.meshgrid(i, j); I, J = I.ravel(), J.ravel(); cuts = sorted(split or [0]); W = np.concatenate([G, G[:, :1]], 1); seg = np.linalg.norm(np.diff(W, axis=1), axis=2); acc = np.concatenate([np.zeros((nr, 1)), np.cumsum(seg, 1)], 1)
    c = G.mean(1); v = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(c, axis=0), axis=1))]); ch = np.searchsorted(cuts, I, side="right") - 1; ext = cuts[1:] + [ns + cuts[0]]; U = np.zeros((nr, ns + 1, len(cuts)))
    for k, (a, b) in enumerate(zip(cuts, ext)): mid = (np.take(acc, min(a, ns), 1) + np.take(acc, min(b, ns), 1)) / 2; U[:, :, k] = acc - mid[:, None]
    q = lambda i, j: np.stack([U[j, i, ch], v[j]], -1); return F, np.concatenate([np.stack([q(I, J), q(I + 1, J), q(I + 1, J + 1)], 1), np.stack([q(I, J), q(I + 1, J + 1), q(I, J + 1)], 1)]).astype(f), np.concatenate([ch, ch])


def outward(V, F, centre=None):
    """Flip a closed or tube-like mesh if it is inside out."""
    c = V.mean(0) if centre is None else centre; n = mesh.face_normals(V, F, False); return F if (n * (V[F].mean(1) - c)).sum() > 0 else F[:, ::-1].copy()


def visible(V, F, others, depth):
    """Drop faces whose three corners are buried deeper than depth inside another closed mesh (others: list of (V, F))."""
    hid = np.zeros(len(V), bool)
    for v, t in others:
        b = BVH(v, t); d = np.tile(f([.123, .987, .101]), (len(V), 1)); hits = np.zeros(len(V), int); o = V.copy()
        for _ in range(8): # parity test
            q, k, _ = b.cast(o, d); m = k >= 0
            if not m.any(): break
            hits += m; o = np.where(m[:, None], o + d * (q[:, None] + 1e-5), o + 1e6)
        hid |= (hits % 2 == 1) & (b.nearest(V)[2] > depth)
    k = ~hid[F].all(1); return mesh.compact(V, F[k])
