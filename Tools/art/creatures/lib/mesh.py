"""Mesh helpers in glTF space: +X is the creature's left, +Y up, +Z front, counter-clockwise faces."""
import numpy as np
from scipy import sparse
from scipy.sparse import csgraph

f = np.float32


def cross2(a, b): return a[..., 0] * b[..., 1] - a[..., 1] * b[..., 0]
def unit(a, axis=-1): return a / np.maximum(np.linalg.norm(a, axis=axis, keepdims=True), 1e-12)


def face_normals(V, F, normalise=True):
    n = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]); return unit(n) if normalise else n


def normals(V, F):
    """Angle-weighted vertex normals."""
    V = np.asarray(V, np.float64); n = face_normals(V, F); out = np.zeros_like(V)
    for k in range(3):
        a, b = unit(V[F[:, (k + 1) % 3]] - V[F[:, k]]), unit(V[F[:, (k + 2) % 3]] - V[F[:, k]]); w = np.arccos(np.clip((a * b).sum(1), -1, 1))[:, None]
        for c in range(3): out[:, c] += np.bincount(F[:, k], n[:, c] * w[:, 0], len(V))
    return unit(out).astype(f)


def fast_normals(V, F):
    """Area-weighted, for meshes with millions of faces."""
    n = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]); out = np.empty((len(V), 3), np.float64)
    for c in range(3): out[:, c] = np.bincount(F.ravel(), np.repeat(n[:, c], 3), len(V))
    return unit(out).astype(f)


def edges(F):
    e = np.sort(np.concatenate([F[:, [0, 1]], F[:, [1, 2]], F[:, [2, 0]]]), 1); return np.unique(e, axis=0)


def laplacian(n, F):
    e = edges(F); A = sparse.coo_matrix((np.ones(len(e)), (e[:, 0], e[:, 1])), (n, n)); A = (A + A.T).tocsr(); d = np.asarray(A.sum(1)).ravel()
    return sparse.diags(1 / np.maximum(d, 1)) @ A


def relax(V, F, it=5, lam=0.5, mu=-0.52, fixed=None):
    """Taubin smoothing: removes voxel steps without shrinking."""
    A = laplacian(len(V), F).astype(f); V = V.astype(f).copy()
    for i in range(it):
        for s in (lam, mu):
            d = A @ V - V
            if fixed is not None: d[fixed] = 0
            V += f(s) * d
    return V


def blur(A, V, F, it=5):
    L = laplacian(len(V), F).astype(f)
    for _ in range(it): A = 0.5 * A + 0.5 * (L @ A)
    return A


def merge(parts):
    V, F, o = [], [], 0
    for v, t in parts: V.append(v); F.append(t + o); o += len(v)
    return np.concatenate(V).astype(f), np.concatenate(F).astype(np.int32)


def compact(V, F, *extra):
    u, i = np.unique(F, return_inverse=True); return (V[u], i.reshape(-1, 3).astype(np.int32)) + tuple(e[u] for e in extra)


def components(n, F):
    e = np.concatenate([F[:, [0, 1]], F[:, [1, 2]]]); return csgraph.connected_components(sparse.coo_matrix((np.ones(len(e)), (e[:, 0], e[:, 1])), (n, n)), False)[1]


def biggest(V, F):
    c = components(len(V), F); k = np.bincount(c[F[:, 0]]).argmax(); return compact(V, F[c[F[:, 0]] == k])


def drop_small(V, F, faces=200):
    c = components(len(V), F); n = np.bincount(c[F[:, 0]]); return compact(V, F[n[c[F[:, 0]]] >= faces])


def grid(nu, nv, wrap_u=True):
    """Triangles of a (nv rows) x (nu columns) vertex grid; row j, column i is vertex j * nu + i. Rows run along the tube."""
    i = np.arange(nu if wrap_u else nu - 1); j = np.arange(nv - 1); I, J = np.meshgrid(i, j); I, J = I.ravel(), J.ravel(); I2 = (I + 1) % nu
    a, b, c, d = J * nu + I, J * nu + I2, (J + 1) * nu + I2, (J + 1) * nu + I
    return np.concatenate([np.stack([a, b, c], 1), np.stack([a, c, d], 1)]).astype(np.int32)


def frames(P, up=(0, 1, 0)):
    """Rotation-minimising frames along a polyline: tangent, normal, binormal."""
    P = np.asarray(P, float); T = unit(np.gradient(P, axis=0)); up = np.asarray(up, float); n = up - T[0] * (up @ T[0])
    if np.linalg.norm(n) < 1e-3: n = np.cross(T[0], [1, 0, 0])
    N = [n / np.linalg.norm(n)]
    for i in range(1, len(P)):
        v = N[-1] - T[i] * (N[-1] @ T[i]); N.append(v / max(np.linalg.norm(v), 1e-9))
    N = np.array(N); return T, N, np.cross(T, N)


def bez(p, n):
    """Smooth curve through control points (Catmull-Rom, centripetal), resampled evenly."""
    from scipy.interpolate import CubicSpline
    p = np.asarray(p, float)
    if len(p) == 2: return p[0] + (p[1] - p[0]) * np.linspace(0, 1, n)[:, None]
    t = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1) ** 0.5)]); c = CubicSpline(t, p); q = c(np.linspace(0, t[-1], n * 16))
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]); return np.stack([np.interp(np.linspace(0, s[-1], n), s, q[:, k]) for k in range(q.shape[1])], 1)


def tube(P, r, sides=8, up=(0, 1, 0), flat=1.0, cap0=True, cap1=True, twist=0.0, phase=0.0):
    """Tube along P. r: radius per point; flat scales it along the frame normal. Returns V, F, uv per corner in metres (u round, v along)."""
    P = np.asarray(P, float); n = len(P); r = np.broadcast_to(np.asarray(r, float), n); flat = np.broadcast_to(np.asarray(flat, float), n); T, N, B = frames(P, up)
    a = phase + np.linspace(0, 2 * np.pi, sides, endpoint=False)[None] + np.linspace(0, twist, n)[:, None]
    V = P[:, None] + (np.cos(a) * r[:, None] * flat[:, None])[..., None] * N[:, None] + (np.sin(a) * r[:, None])[..., None] * B[:, None]; V = V.reshape(-1, 3)
    F = grid(sides, n); s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]); rm = 2 * np.pi * r * (1 + flat) / 2
    i = np.arange(sides); j = np.arange(n - 1); I, J = np.meshgrid(i, j); I, J = I.ravel(), J.ravel()
    def uv(i, j): return np.stack([(i / sides - 0.5) * rm[j], s[j]], -1)
    A, Bq, C, D = uv(I, J), uv(I + 1, J), uv(I + 1, J + 1), uv(I, J + 1); U = np.concatenate([np.stack([A, Bq, C], 1), np.stack([A, C, D], 1)])
    extraV, extraF, extraU = [], [], []; k = len(V)
    for on, j, flip in ((cap0, 0, True), (cap1, n - 1, False)):
        if not on: continue
        extraV.append(P[j]); q = j * sides + i; q2 = j * sides + (i + 1) % sides; t = np.stack([q2, q, np.full(sides, k)], 1) if flip else np.stack([q, q2, np.full(sides, k)], 1)
        d = r[j] * (-1 if flip else 1); c = np.stack([np.zeros(sides), np.full(sides, s[j] + d)], 1)
        e0, e1 = uv(i, np.full(sides, j)), uv(i + 1, np.full(sides, j)); extraF.append(t); extraU.append(np.stack([e1, e0, c], 1) if flip else np.stack([e0, e1, c], 1)); k += 1
    if extraV: V = np.concatenate([V, np.array(extraV)]); F = np.concatenate([F] + extraF); U = np.concatenate([U] + extraU)
    # grid() winds for a frame whose angle runs N -> B about T, which faces outwards when T points away from row 0
    return V.astype(f), F.astype(np.int32), U.astype(f)


def ball(c, r, nu=12, nv=8, axis=(0, 0, 1)):
    """UV sphere with its pole along axis. uv per corner: azimuthal picture of the front half and the back half (0..1)."""
    from .sdf import frame
    c = np.asarray(c, float); R = frame(axis); th = np.linspace(0, np.pi, nv + 1); ph = np.linspace(0, 2 * np.pi, nu, endpoint=False)
    V = [[0, 0, 1]] + [[np.sin(t) * np.cos(p), np.sin(t) * np.sin(p), np.cos(t)] for t in th[1:-1] for p in ph] + [[0, 0, -1]]; V = np.array(V)
    F = [[0, 1 + i, 1 + (i + 1) % nu] for i in range(nu)]
    for j in range(nv - 2):
        for i in range(nu): a, b = 1 + j * nu + i, 1 + j * nu + (i + 1) % nu; F += [[a, a + nu, b + nu], [a, b + nu, b]]
    e = len(V) - 1; F += [[e, e - nu + (i + 1) % nu, e - nu + i] for i in range(nu)]
    F = np.array(F, np.int32); t = np.arccos(np.clip(V[:, 2], -1, 1)) / np.pi; ang = np.arctan2(V[:, 1], V[:, 0]); uv = np.stack([0.5 + 0.5 * t * np.cos(ang), 0.5 - 0.5 * t * np.sin(ang)], 1)
    return (V * r @ R.T + c).astype(f), F, uv[F].astype(f)


def corner_tangents(V, F, N, uvc):
    """Per-corner glTF tangents (xyzw) averaged over corners that share a vertex and a uv, so mirrored halves stay apart."""
    e1, e2 = V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]; u1, u2 = uvc[:, 1] - uvc[:, 0], uvc[:, 2] - uvc[:, 0]
    u1, u2 = u1 * [1, -1], u2 * [1, -1] # v grows downwards in the file, the bitangent points up the picture
    det = u1[:, 0] * u2[:, 1] - u2[:, 0] * u1[:, 1]; r = np.where(np.abs(det) < 1e-14, 0, 1 / np.where(det == 0, 1, det))[:, None]
    S, T = (e1 * u2[:, 1:2] - e2 * u1[:, 1:2]) * r, (e2 * u1[:, 0:1] - e1 * u2[:, 0:1]) * r; ar = np.linalg.norm(np.cross(e1, e2), axis=1, keepdims=True); S, T = unit(S) * ar, unit(T) * ar
    sg = det > 0; key = np.concatenate([F.reshape(-1, 1), np.round(uvc.reshape(-1, 2) * 65536).astype(np.int64), np.repeat(sg, 3)[:, None]], 1); _, inv = np.unique(key, axis=0, return_inverse=True); inv = inv.ravel(); m = inv.max() + 1
    s = np.stack([np.bincount(inv, np.repeat(S[:, c], 3), m) for c in range(3)], 1)[inv]; t = np.stack([np.bincount(inv, np.repeat(T[:, c], 3), m) for c in range(3)], 1)[inv]
    n = N[F.ravel()]; x = s - n * (n * s).sum(1, keepdims=True); bad = np.linalg.norm(x, axis=1) < 1e-9; x[bad] = np.cross(n[bad], np.where(np.abs(n[bad][:, 1:2]) < 0.9, [[0, 1, 0]], [[1, 0, 0]])); x = unit(x)
    w = np.where((np.cross(n, x) * t).sum(1) < 0, -1, 1); return np.concatenate([x, w[:, None]], 1).reshape(-1, 3, 4).astype(f)
