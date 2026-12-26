"""Sculpting with distance fields on a voxel grid: smooth unions, carving, soft inflation, then marching cubes.

Shapes are (function(x, y, z) -> distance, low corner, high corner); the arrays broadcast, so axis-aligned shapes stay cheap.
"""
import numpy as np
from skimage.measure import marching_cubes

f = np.float32


def _v(a): return np.asarray(a, f)


def rot(ax=0.0, ay=0.0, az=0.0):
    """Rotation matrix from degrees about x, then y, then z."""
    a, b, c = np.radians([ax, ay, az]); X = np.array([[1, 0, 0], [0, np.cos(a), -np.sin(a)], [0, np.sin(a), np.cos(a)]])
    Y = np.array([[np.cos(b), 0, np.sin(b)], [0, 1, 0], [-np.sin(b), 0, np.cos(b)]]); Z = np.array([[np.cos(c), -np.sin(c), 0], [np.sin(c), np.cos(c), 0], [0, 0, 1]])
    return (Z @ Y @ X).astype(f)


def frame(z, up=(0, 1, 0)):
    """Rotation whose third column is z and whose second leans towards up."""
    z = _v(z) / np.linalg.norm(z); x = np.cross(up, z); n = np.linalg.norm(x)
    x = x / n if n > 1e-5 else _v([1, 0, 0]); return np.stack([x, np.cross(z, x), z], 1).astype(f)


def ell(c, r, R=None):
    c, r = _v(c), _v(np.broadcast_to(r, 3)); R = np.eye(3, dtype=f) if R is None else np.asarray(R, f); e = np.sqrt((R * R) @ (r * r))
    def d(x, y, z):
        x, y, z = x - c[0], y - c[1], z - c[2]
        if not np.allclose(R, np.eye(3)): x, y, z = R[0, 0] * x + R[1, 0] * y + R[2, 0] * z, R[0, 1] * x + R[1, 1] * y + R[2, 1] * z, R[0, 2] * x + R[1, 2] * y + R[2, 2] * z
        k0 = np.sqrt((x / r[0]) ** 2 + (y / r[1]) ** 2 + (z / r[2]) ** 2); k1 = np.sqrt((x / r[0] ** 2) ** 2 + (y / r[1] ** 2) ** 2 + (z / r[2] ** 2) ** 2)
        return k0 * (k0 - 1) / np.maximum(k1, 1e-9)
    return d, c - e, c + e


def tube(pts, rad, flat=None, up=(0, 1, 0)):
    """Sausage chain through pts with a radius at each. flat < 1 squashes it along 'up'."""
    pts = _v(pts); rad = _v(np.broadcast_to(rad, len(pts))); up = _v(up) / np.linalg.norm(up)
    s = None if flat is None else f(1 / flat - 1)
    def d(x, y, z):
        best = None
        for a, b, ra, rb in zip(pts[:-1], pts[1:], rad[:-1], rad[1:]):
            e = b - a; ee = max(float(e @ e), 1e-12); px, py, pz = x - a[0], y - a[1], z - a[2]
            h = np.clip((px * e[0] + py * e[1] + pz * e[2]) / ee, 0, 1); px, py, pz = px - h * e[0], py - h * e[1], pz - h * e[2]
            if s is not None: u = (px * up[0] + py * up[1] + pz * up[2]) * s; px, py, pz = px + u * up[0], py + u * up[1], pz + u * up[2]
            q = np.sqrt(px * px + py * py + pz * pz) - (ra + (rb - ra) * h)
            best = q if best is None else np.minimum(best, q)
        return best if flat is None else best * f(min(1, flat) ** 0.5)
    return d, (pts - rad[:, None]).min(0), (pts + rad[:, None]).max(0)


def box(c, h, R=None, r=0.0):
    c, h = _v(c), _v(h); R = np.eye(3, dtype=f) if R is None else np.asarray(R, f); e = np.abs(R) @ h
    def d(x, y, z):
        x, y, z = x - c[0], y - c[1], z - c[2]; x, y, z = R[0, 0] * x + R[1, 0] * y + R[2, 0] * z, R[0, 1] * x + R[1, 1] * y + R[2, 1] * z, R[0, 2] * x + R[1, 2] * y + R[2, 2] * z
        x, y, z = np.abs(x) - (h[0] - r), np.abs(y) - (h[1] - r), np.abs(z) - (h[2] - r)
        return np.sqrt(np.maximum(x, 0) ** 2 + np.maximum(y, 0) ** 2 + np.maximum(z, 0) ** 2) + np.minimum(np.maximum(x, np.maximum(y, z)), 0) - r
    return d, c - e, c + e


def smooth(xs, ys):
    """Monotone cubic through control points: the curves that describe profiles."""
    from scipy.interpolate import PchipInterpolator
    p = PchipInterpolator(np.asarray(xs, float), np.asarray(ys, float), extrapolate=False); lo, hi = ys[0], ys[-1]; x0, x1 = xs[0], xs[-1]
    return lambda t: np.where(np.asarray(t) <= x0, lo, np.where(np.asarray(t) >= x1, hi, np.nan_to_num(p(np.clip(t, x0, x1))))).astype(f)


def loft(keys, axis=2):
    """Body along an axis. keys: rows of (s, centre_u, centre_v, half_width, up, down, power[, taper]) where u, v are the other
    two axes (x, y for axis 2). power 2 is an ellipse, higher is boxier; taper > 0 narrows the top."""
    K = np.array([list(k) + [0] * (8 - len(k)) for k in keys], float); K = K[np.argsort(K[:, 0])]; c = [smooth(K[:, 0], K[:, i]) for i in range(1, 8)]
    r = K[:, 3:6].max(0); lo = np.zeros(3, f); hi = np.zeros(3, f); u, v = [a for a in range(3) if a != axis]
    lo[axis], hi[axis] = K[0, 0], K[-1, 0]; lo[u], hi[u] = (K[:, 1] - K[:, 3]).min() * 1.02, (K[:, 1] + K[:, 3]).max() * 1.02; lo[v], hi[v] = (K[:, 2] - K[:, 5]).min(), (K[:, 2] + K[:, 4]).max()
    def d(x, y, z):
        q = [x, y, z]; s = q[axis]; cu, cv, w, up, dn, n, tp = (g(s) for g in c); a, b = q[u] - cu, q[v] - cv
        h = np.where(b > 0, up, dn); h = np.maximum(h, 1e-4); t = np.clip(b / h, -1.2, 1.2); w = np.maximum(w * (1 - tp * t), 1e-4)
        A, B = np.abs(a) / w, np.abs(b) / h; A, B = np.maximum(A, 1e-5), np.maximum(B, 1e-5)
        S = A ** n + B ** n; F = S ** (1 / n); g = F ** (1 - n) * np.sqrt((A ** (n - 1) / w) ** 2 + (B ** (n - 1) / h) ** 2)
        e = np.maximum(np.maximum(s - f(K[-1, 0]), f(K[0, 0]) - s), -1e3)
        return np.maximum((F - 1) / np.maximum(g, 1e-6), e).astype(f)
    return d, lo, hi


def smin(a, b, k):
    if k <= 0: return np.minimum(a, b)
    h = np.maximum(k - np.abs(a - b), 0) / f(k); return np.minimum(a, b) - h * h * f(k * 0.25)


def fall(d, r):
    """Smooth bump: 1 at distance 0, 0 at r."""
    t = np.clip(1 - d / r, 0, 1); return t * t * (3 - 2 * t)


class Sculpt:
    """half=True works on x >= 0 only and mirrors at the end; shapes given for the left side also act on the right."""
    def __init__(self, lo, hi, h, half=False):
        lo, hi = np.array(lo, float), np.array(hi, float); self.half = half
        if half: lo[0] = 0
        self.h = float(h); n = np.ceil((hi - lo) / h).astype(int) + 1; self.lo = lo.astype(f)
        self.ax = [(lo[i] + h * np.arange(n[i])).astype(f) for i in range(3)]; self.D = np.full(n, 10.0, f)

    def part(self, lo, hi):
        """An empty sculpt on a piece of the same grid: shape something there on its own, then melt it in."""
        q = object.__new__(Sculpt); q.half, q.h, q.cut = self.half, self.h, self._cut(np.maximum(lo, self.lo) if self.half else np.asarray(lo, float), np.asarray(hi, float), 0); q.ax = [a[c] for a, c in zip(self.ax, q.cut)]; q.lo = np.array([a[0] for a in q.ax], f); q.D = np.full([len(a) for a in q.ax], 10.0, f); return q

    def melt(self, other, k=0.0): self.D[other.cut] = smin(self.D[other.cut], other.D, k); return self

    def _cut(self, lo, hi, m):
        s = []
        for i in range(3):
            a = int(np.floor((lo[i] - m - self.lo[i]) / self.h)); b = int(np.ceil((hi[i] + m - self.lo[i]) / self.h)) + 1; s.append(slice(max(a, 0), max(min(b, len(self.ax[i])), 0)))
        return tuple(s)

    def _xyz(self, s): return self.ax[0][s[0]][:, None, None], self.ax[1][s[1]][None, :, None], self.ax[2][s[2]][None, None, :]

    @staticmethod
    def _mirror(shape):
        d, lo, hi = shape; return (lambda x, y, z: d(-x, y, z)), _v([-hi[0], lo[1], lo[2]]), _v([-lo[0], hi[1], hi[2]])

    def _each(self, shape, both):
        yield shape
        if both: yield self._mirror(shape)

    def add(self, shape, k=0.0, both=False):
        for d, lo, hi in self._each(shape, both):
            s = self._cut(lo, hi, k + 3 * self.h)
            if all(q.stop > q.start for q in s): self.D[s] = smin(self.D[s], d(*self._xyz(s)), k)
        return self

    def sub(self, shape, k=0.0, both=False):
        for d, lo, hi in self._each(shape, both):
            s = self._cut(lo, hi, k + 3 * self.h)
            if all(q.stop > q.start for q in s): self.D[s] = -smin(-self.D[s], d(*self._xyz(s)), k)
        return self

    def keep(self, shape, k=0.0):
        d, _, _ = shape; s = tuple(slice(0, n) for n in self.D.shape); self.D = -smin(-self.D, -d(*self._xyz(s)), k); return self

    def puff(self, pts, r, amount, both=False):
        """Swell (or dent, amount < 0) the surface softly near a point or along a curve."""
        pts = np.atleast_2d(_v(pts)); rr = _v(np.broadcast_to(r, len(pts)))
        shapes = [pts] + ([pts * _v([-1, 1, 1])] if both else [])
        for q in shapes:
            m = float(rr.max()); s = self._cut(q.min(0), q.max(0), m)
            if not all(a.stop > a.start for a in s): continue
            x, y, z = self._xyz(s); best = None
            if len(q) == 1: best = fall(np.sqrt((x - q[0, 0]) ** 2 + (y - q[0, 1]) ** 2 + (z - q[0, 2]) ** 2), rr[0])
            for a, b, ra, rb in zip(q[:-1], q[1:], rr[:-1], rr[1:]):
                e = b - a; h = np.clip(((x - a[0]) * e[0] + (y - a[1]) * e[1] + (z - a[2]) * e[2]) / max(float(e @ e), 1e-12), 0, 1)
                w = fall(np.sqrt((x - a[0] - h * e[0]) ** 2 + (y - a[1] - h * e[1]) ** 2 + (z - a[2] - h * e[2]) ** 2), ra + (rb - ra) * h); best = w if best is None else np.maximum(best, w)
            self.D[s] -= f(amount) * best
        return self

    def mesh(self):
        D = np.concatenate([self.D[:0:-1], self.D]) if self.half else self.D; lo = self.lo.copy()
        if self.half: lo[0] = -(len(self.ax[0]) - 1) * self.h
        D = np.pad(D, 1, constant_values=1.0) # so shapes cut by the box edge still close
        V, F, _, _ = marching_cubes(D, 0.0, spacing=(self.h,) * 3, gradient_direction="descent", allow_degenerate=False)
        return (V + lo - self.h).astype(f), F.astype(np.int32)
