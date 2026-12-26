"""Charts: cut a mesh into patches, flatten them with little stretch (LSCM then ARAP), pack them into the unit square."""
import numpy as np
from scipy import sparse
from scipy.fft import irfft2, rfft2
from scipy.sparse.linalg import splu
from .mesh import cross2, face_normals

f = np.float32


def face_adjacency(F):
    e = np.sort(np.concatenate([F[:, [0, 1]], F[:, [1, 2]], F[:, [2, 0]]]), 1); t = np.tile(np.arange(len(F)), 3); o = np.lexsort((e[:, 1], e[:, 0])); e, t = e[o], t[o]
    s = (e[1:] == e[:-1]).all(1); return np.stack([t[:-1][s], t[1:][s]], 1), e[:-1][s]


def label_components(F, lab):
    """Connected patches of equal label."""
    A, _ = face_adjacency(F); A = A[lab[A[:, 0]] == lab[A[:, 1]]]; n = len(F)
    return sparse.csgraph.connected_components(sparse.coo_matrix((np.ones(len(A)), (A[:, 0], A[:, 1])), (n, n)), False)[1]


def segment(V, F, lab, min_area=0.02, smooth=3):
    """Clean a per-face labelling: majority smoothing, then absorb crumbs smaller than min_area of the total."""
    lab = np.unique(lab, return_inverse=True)[1].ravel(); A, E = face_adjacency(F); L = np.linalg.norm(V[E[:, 0]] - V[E[:, 1]], axis=1); ar = np.linalg.norm(face_normals(V, F, False), axis=1) / 2; k = lab.max() + 1
    for _ in range(smooth):
        S = np.zeros((len(F), k)); np.add.at(S, (A[:, 0], lab[A[:, 1]]), L); np.add.at(S, (A[:, 1], lab[A[:, 0]]), L); S[np.arange(len(F)), lab] += 0.6 * S.sum(1); lab = S.argmax(1)
    for _ in range(60):
        c = label_components(F, lab); a = np.bincount(c, ar); small = np.where(a < min_area * ar.sum())[0]
        if len(small) == 0 or len(a) == 1: break
        q = small[a[small].argmin()]; m = c == q; side = (m[A[:, 0]] != m[A[:, 1]])
        if not side.any(): # an island of its own: leave it alone from now on
            ar = ar.copy(); ar[m] *= 1e6; continue
        other = np.where(m[A[side, 0]], A[side, 1], A[side, 0]); w = np.bincount(lab[other], L[side], k); lab = lab.copy(); lab[m] = w.argmax()
    return label_components(F, lab)


def flatten(V, F, it=12):
    """One chart to the plane in metres. Returns uv per local vertex and the vertex list."""
    vs, G = np.unique(F, return_inverse=True); G = G.reshape(-1, 3); P = V[vs].astype(np.float64); n = len(vs); m = len(G)
    e1, e2 = P[G[:, 1]] - P[G[:, 0]], P[G[:, 2]] - P[G[:, 0]]; l1 = np.maximum(np.linalg.norm(e1, axis=1), 1e-9); x2 = (e1 * e2).sum(1) / l1; y2 = np.maximum(np.linalg.norm(np.cross(e1, e2), axis=1) / l1, 1e-9)
    X = np.stack([np.zeros((m, 2)), np.stack([l1, np.zeros(m)], 1), np.stack([x2, y2], 1)], 1); area = l1 * y2 / 2
    # start: spectral-free LSCM, pinning the two vertices furthest apart
    W = np.stack([X[:, 2] - X[:, 1], X[:, 0] - X[:, 2], X[:, 1] - X[:, 0]], 1) / np.sqrt(2 * area)[:, None, None]
    r = np.repeat(np.arange(m), 3); c = G.ravel(); wr, wi = W[..., 0].ravel(), W[..., 1].ravel()
    M = sparse.coo_matrix((np.concatenate([wr, -wi, wi, wr]), (np.concatenate([r, r, r + m, r + m]), np.concatenate([c, c + n, c, c + n]))), (2 * m, 2 * n)).tocsc()
    q = P - P.mean(0); d = np.linalg.svd(q, full_matrices=False)[2][0]; a, b = int((q @ d).argmin()), int((q @ d).argmax()); pin = np.array([a, b, a + n, b + n]); val = np.array([0, np.linalg.norm(P[a] - P[b]), 0, 0.0]); free = np.setdiff1d(np.arange(2 * n), pin)
    A = M[:, free]; rhs = -M[:, pin] @ val; x = np.empty(2 * n); x[pin] = val; x[free] = splu((A.T @ A + 1e-12 * sparse.eye(len(free))).tocsc()).solve(A.T @ rhs); U = np.stack([x[:n], x[n:]], 1)
    # ARAP: rotate each flat triangle to fit, then solve for positions
    cot = np.empty((m, 3))
    for k in range(3): p, q_ = X[:, (k + 1) % 3] - X[:, k], X[:, (k + 2) % 3] - X[:, k]; cot[:, k] = np.clip((p * q_).sum(1) / np.maximum(p[:, 0] * q_[:, 1] - p[:, 1] * q_[:, 0], 1e-12), 0.02, 50)
    I, J, C = [], [], []
    for k in range(3): i, j, w = G[:, (k + 1) % 3], G[:, (k + 2) % 3], cot[:, k]; I += [i, j, i, j]; J += [j, i, i, j]; C += [-w, -w, w, w]
    L = sparse.coo_matrix((np.concatenate(C), (np.concatenate(I), np.concatenate(J))), (n, n)).tocsc(); lu = splu((L + 1e-9 * sparse.eye(n)).tocsc())
    D = X[:, 1:] - X[:, :1]; iD = np.linalg.inv(np.transpose(D, (0, 2, 1)))
    for _ in range(it):
        E = np.transpose(U[G[:, 1:]] - U[G[:, :1]], (0, 2, 1)) @ iD; u, _, vt = np.linalg.svd(E); s = np.sign(np.linalg.det(u @ vt)); u[:, :, 1] *= s[:, None]; R = u @ vt; B = np.zeros((n, 2))
        for k in range(3):
            i, j = (k + 1) % 3, (k + 2) % 3; g = cot[:, k, None] * np.einsum("nab,nb->na", R, X[:, i] - X[:, j])
            for a_ in range(2): B[:, a_] += np.bincount(G[:, i], g[:, a_], n) - np.bincount(G[:, j], g[:, a_], n)
        U = lu.solve(B)
    det = cross2(U[G[:, 1]] - U[G[:, 0]], U[G[:, 2]] - U[G[:, 0]])
    if det.sum() < 0: U[:, 0] *= -1
    return U, vs, G


def unwrap(V, F, charts):
    """uv per corner in metres and v downwards, every chart upright along its own long axis."""
    out = np.zeros((len(F), 3, 2), f)
    for c in np.unique(charts):
        m = charts == c; U, vs, G = flatten(V, F[m]); q = U - U.mean(0); ax = np.linalg.svd(q, full_matrices=False)[2][0]; R = np.array([[-ax[1], ax[0]], ax]) ; q = q @ R.T
        if np.linalg.det(R) < 0: q[:, 0] *= -1
        out[m] = (q * [1, -1])[G]
    return out


def pack(uvc, charts, weight=None, res=512, margin=2, target=None):
    """Pack charts (uv in metres) into 0..1. weight: density factor per chart. Bitmap nesting with quarter turns.
    Returns new uvs and texels-per-metre for a unit texture (multiply by the resolution)."""
    ids = np.unique(charts); weight = {} if weight is None else weight; items = []
    from .native import uv_raster
    for c in ids:
        m = np.where(charts == c)[0]; q = uvc[m] * weight.get(c, 1.0); q = q - q.reshape(-1, 2).min(0); items.append([c, m, q, q.reshape(-1, 2).max(0)])
    area = sum(np.abs(cross2(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0])).sum() / 2 for _, _, q, _ in items); items.sort(key=lambda i: -max(i[3]) * 2 - min(i[3]))
    def attempt(s):
        occ = np.zeros((res, res), np.float32); place = []
        for c, m, q, sz in items:
            best = None; Fo = rfft2(occ, (2 * res, 2 * res))
            for r in range(4):
                p = q * s
                for _ in range(r): p = np.stack([-p[..., 1], p[..., 0]], -1); p = p - p.reshape(-1, 2).min(0)
                w, h = np.ceil(p.reshape(-1, 2).max(0) * res).astype(int) + 1 + 2 * margin
                if w > res or h > res: continue
                t, _ = uv_raster(p + (margin + 0.5) / res, res, pad=margin + 0.8); M = (t[:h, :w] >= 0).astype(np.float32)
                hit = irfft2(Fo * np.conj(rfft2(M, (2 * res, 2 * res))), (2 * res, 2 * res))[:res - h + 1, :res - w + 1]; ok = hit < 0.5
                if not ok.any(): continue
                y = ok.any(1).argmax(); x = ok[y].argmax(); score = (y + h) * res + x + 0.2 * w
                if best is None or score < best[0]: best = (score, x, y, p, M)
            if best is None: return None
            _, x, y, p, M = best; occ[y:y + M.shape[0], x:x + M.shape[1]] = np.maximum(occ[y:y + M.shape[0], x:x + M.shape[1]], M); place.append((m, p + (np.array([x, y]) + margin + 0.5) / res))
        return place
    s = np.sqrt(0.80 / area); best = None; lo = 0
    for step in (0.93, 0.93, 0.95, 0.95, 0.95, 0.96, 0.96, 0.96, 0.96, 0.96, 0.96, 0.96, 0.96, 0.96, 0.96, 0.96, 0.96, 0.96, 0.96, 0.96):
        best = attempt(s)
        if best is not None: break
        s *= step
    if best is None: raise RuntimeError("charts do not fit")
    for g in (1.03, 1.015): # try to win back what the coarse steps gave away
        b = attempt(s * g)
        if b is not None: best, s = b, s * g
    out = np.empty_like(uvc, dtype=f)
    for m, p in best: out[m] = p
    return out, s
