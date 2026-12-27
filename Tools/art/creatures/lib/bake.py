"""High to low baking by ray casting, and painting on the baked texels.

A Bake holds one row per covered texel: where it is on the sculpt (P), which way that points (N), the tangent-space normal,
ambient occlusion, and any per-vertex attributes of the sculpt. Paint code works on those rows with numpy and 3D noise, so
nothing ever shows a UV seam.
"""
import numpy as np
from PIL import Image
from scipy import ndimage
from .mesh import corner_tangents, normals, unit
from .native import BVH, interp, interp_corner, uv_raster

f = np.float32


def srgb(h):
    """'#rrggbb' to linear."""
    c = np.array([int(h.lstrip("#")[i:i + 2], 16) for i in (0, 2, 4)]) / 255; return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4).astype(f)


def to_srgb(a): a = np.clip(a, 0, 1); return np.where(a <= 0.0031308, a * 12.92, 1.055 * a ** (1 / 2.4) - 0.055)
def smoothstep(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def lerp(a, b, t): t = t[:, None] if np.ndim(t) == 1 and (np.ndim(a) == 2 or np.ndim(b) == 2 or (np.ndim(a) == 1 and len(a) == 3 and len(t) != 3)) else t; return a + (b - a) * t


def fill(img, mask):
    """Spread covered texels over the empty ones (push-pull), so mip levels never pick up background."""
    a = (img * mask[..., None]).astype(f); w = mask.astype(f); st = []
    while min(w.shape) > 1:
        st.append((a, w)); h, k = w.shape[0] // 2 * 2, w.shape[1] // 2 * 2
        a = a[:h, :k].reshape(h // 2, 2, k // 2, 2, -1).sum((1, 3)); w = w[:h, :k].reshape(h // 2, 2, k // 2, 2).sum((1, 3)); s = np.maximum(w, 1)[..., None]; a, w = a / s, np.minimum(w, 1)
    c = a / np.maximum(w, 1e-6)[..., None]
    for a, w in reversed(st):
        c = np.repeat(np.repeat(c, 2, 0), 2, 1)[:w.shape[0], :w.shape[1]]
        if c.shape[0] > 8: c = ndimage.uniform_filter(c, (3, 3, 1), mode="nearest")
        c = a + c * (1 - w)[..., None] if w.max() <= 1 else a
    return c


class Bake:
    def __init__(self, low, high, res, samples=4, ao_rays=48, ao_dist=0.25, ao_with=None, log=print):
        """low: dict V F uvc cage group [N]; high: dict V F N group [attr {name: per-vertex array}]. group: bit mask per face; a texel
        only sees sculpt faces that share a bit. cage: metres, how far outside the low mesh rays start (per vertex or a number)."""
        V, F, uvc = low["V"], low["F"], low["uvc"]; self.res = res; self.low = low
        N = low["N"] if "N" in low else normals(V, F); low["N"] = N; T = low["T"] if "T" in low else corner_tangents(V, F, N, uvc); low["T"] = T
        cage = np.broadcast_to(np.asarray(low["cage"], f), len(V)).astype(f); grp = np.broadcast_to(low.get("group", 1), len(F)).astype(np.int32)
        hv, hf, hn = high["V"], high["F"], high["N"]; bvh = high.setdefault("bvh", BVH(hv, hf, high.get("group"))); attr = high.get("attr", {}); names = list(attr); widths = [1 if attr[k].ndim == 1 else attr[k].shape[1] for k in names]
        A = np.concatenate([np.asarray(attr[k], f).reshape(len(hv), -1) for k in names], 1) if names else np.zeros((len(hv), 0), f)
        off = {1: [(0, 0)], 2: [(-.25, -.25), (.25, .25)], 4: [(-.125, -.375), (.375, -.125), (.125, .375), (-.375, .125)]}[samples]
        n = res * res; acc = np.zeros((n, 3 + 3 + 3 + A.shape[1]), f); cnt = np.zeros(n, f); miss = 0; tot = 0; self.tri = None
        for k, (ox, oy) in enumerate(off):
            tri, ba = uv_raster(uvc + np.array([ox, oy], f) / res, res, pad=1.5); t = tri.ravel(); idx = np.where(t >= 0)[0]
            if k == 0: self.tri_img = tri
            for s in range(0, len(idx), 1 << 20):
                i = idx[s:s + (1 << 20)]; tr = t[i]; b = ba.reshape(-1, 2)[i]; P = interp(V, F, tr, b); Nl = interp(N, F, tr, b); Tl = interp_corner(T, tr, b); c = interp(cage, F, tr, b); D = -unit(Nl)
                d, ht, huv = bvh.cast(P - D * c[:, None], D, c * 2.2, grp[tr], cull=True); bad = np.where(ht < 0)[0]
                if len(bad): # rim texels can look past the sculpt: take the closest point instead
                    kk, bb, _ = bvh.nearest(P[bad], float(c.max()) * 4, int(np.bitwise_or.reduce(np.unique(grp[tr[bad]])))); ht[bad] = kk; huv[bad] = bb
                ok = ht >= 0; miss += (~ok).sum(); tot += len(ok); ht = np.maximum(ht, 0); hP = interp(hv, hf, ht, huv); hN = unit(interp(hn, hf, ht, huv)); hP[~ok] = P[~ok]; hN[~ok] = -D[~ok]
                flip = (hN * -D).sum(1) < 0.02; hN[flip] = unit(hN[flip] - D[flip] * 0.3 - D[flip] * np.abs((hN[flip] * D[flip]).sum(1, keepdims=True)))
                B = np.cross(Nl, Tl[:, :3]) * np.sign(Tl[:, 3:4]) # same reconstruction the shader does: unnormalised interpolated frame
                M = np.stack([Tl[:, :3], B, Nl], 2); det = np.linalg.det(M); M[np.abs(det) < 1e-5] = np.eye(3); q = np.linalg.solve(M, hN[..., None])[..., 0]; q[:, 2] = np.maximum(q[:, 2], 0.05); q = unit(q)
                acc[i] += np.concatenate([hP, hN, q, interp(A, hf, ht, huv)], 1); cnt[i] += 1
        self.idx = np.where(cnt > 0)[0]; c = cnt[self.idx, None]; acc = acc[self.idx] / c; self.P = acc[:, :3]; self.N = unit(acc[:, 3:6]); self.nts = unit(acc[:, 6:9]); o = 9
        self.a = {}
        for k, w in zip(names, widths): self.a[k] = acc[:, o] if w == 1 else acc[:, o:o + w]; o += w
        self.mask = np.zeros(n, bool); self.mask[self.idx] = True; self.mask = self.mask.reshape(res, res); self.x, self.y = self.idx % res, self.idx // res
        # metres per texel along u and v, for turning painted heights into slopes
        tri = self.tri_img.ravel()[self.idx]; e1, e2 = V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]; u1, u2 = uvc[:, 1] - uvc[:, 0], uvc[:, 2] - uvc[:, 0]; det = u1[:, 0] * u2[:, 1] - u2[:, 0] * u1[:, 1]; det = np.where(np.abs(det) < 1e-14, 1e-14, det)[:, None]
        self.su = (np.linalg.norm((e1 * u2[:, 1:2] - e2 * u1[:, 1:2]) / det, axis=1) / res)[np.maximum(tri, 0)].astype(f); self.sv = (np.linalg.norm((e2 * u1[:, 0:1] - e1 * u2[:, 0:1]) / det, axis=1) / res)[np.maximum(tri, 0)].astype(f)
        self.face = tri
        occ = bvh if ao_with is None else BVH(*ao_with); h = (self.x % 2 == 0) & (self.y % 2 == 0) if res >= 1024 else np.ones(len(self.idx), bool); diag = float(np.linalg.norm(hv.max(0) - hv.min(0)))
        am = np.broadcast_to(low.get("ao_mask", -1), len(F)).astype(np.int32)[np.maximum(tri, 0)][h]; dist = np.broadcast_to(np.asarray(low.get("ao_dist", ao_dist), f), len(F))[np.maximum(tri, 0)][h]; val = np.empty(h.sum(), f)
        for m in np.unique(am): # each part says what may shade it, so a closed mouth does not black out its own lining
            for dd in np.unique(dist[am == m]): q = (am == m) & (dist == dd); val[q] = occ.ao(self.P[h][q], self.N[h][q], ao_rays, float(dd), diag * 2e-4, int(m))
        if h.all(): self.ao = val
        else: # computed on every fourth texel, spread with a masked blur
            I = np.zeros((res // 2, res // 2), f); W = np.zeros_like(I); I[self.y[h] // 2, self.x[h] // 2] = val; W[self.y[h] // 2, self.x[h] // 2] = 1; I, W = ndimage.gaussian_filter(I, 0.8), ndimage.gaussian_filter(W, 0.8); g = fill((I / np.maximum(W, 1e-3))[..., None], W > 0.05)[..., 0]
            self.ao = ndimage.map_coordinates(g, [(self.y - 0.5) / 2 + 0.0, (self.x - 0.5) / 2 + 0.0], order=1, mode="nearest").astype(f)
        log(f"  bake {res}: {len(self.idx) / n:.0%} covered, {miss / max(tot, 1):.2%} rays missed")

    def image(self, a):
        """Rows to a full picture with the gaps filled."""
        a = np.asarray(a, f); a = a[:, None] if a.ndim == 1 else a; I = np.zeros((self.res * self.res, a.shape[1]), f); I[self.idx] = a; return fill(I.reshape(self.res, self.res, -1), self.mask)

    def rows(self, img): return img.reshape(self.res * self.res, -1)[self.idx]

    def blur(self, a, texels):
        a = np.asarray(a, f); one = a.ndim == 1; a = a[:, None] if one else a; I = np.zeros((self.res * self.res, a.shape[1] + 1), f); I[self.idx, :-1] = a; I[self.idx, -1] = 1; I = I.reshape(self.res, self.res, -1)
        I = np.stack([ndimage.gaussian_filter(I[..., k], texels, truncate=3) for k in range(I.shape[2])], 2); r = self.rows(I[..., :-1] / np.maximum(I[..., -1:], 1e-4)); return r[:, 0] if one else r

    def slope(self, h):
        """Tangent-space normal of a painted height field in metres."""
        I = self.image(h)[..., 0]; dx = self.rows(np.gradient(I, axis=1))[:, 0] / np.maximum(self.su, 1e-9); dy = self.rows(np.gradient(I, axis=0))[:, 0] / np.maximum(self.sv, 1e-9); return unit(np.stack([-dx, dy, np.ones_like(dx)], 1))

    def curvature(self, texels=2.0):
        """Convexity of the baked relief: positive on edges, negative in creases, roughly -1..1."""
        I = self.image(self.nts); c = ndimage.gaussian_filter(np.gradient(I[..., 0], axis=1) - np.gradient(I[..., 1], axis=0), texels); r = self.rows(c)[:, 0]; return np.clip(r / (np.percentile(np.abs(r), 97) + 1e-6), -1.5, 1.5)


def blend_normals(a, b):
    """Lay detail b over base a (both tangent space)."""
    return unit(np.stack([a[:, 0] * b[:, 2] + b[:, 0] * a[:, 2], a[:, 1] * b[:, 2] + b[:, 1] * a[:, 2], a[:, 2] * b[:, 2]], 1))


def save(path, img, size=None):
    img = np.clip(img, 0, 1)
    if size and size != img.shape[1]:
        # Every channel by itself. An image library takes the fourth one for opacity and wipes the colour wherever it is 0: that once put out every lure.
        k = img.shape[1] // size; assert k * size == img.shape[1] == img.shape[0]; img = img.reshape(size, k, size, k, -1).mean((1, 3))
    im = Image.fromarray((img * 255 + 0.5).astype(np.uint8), {3: "RGB", 4: "RGBA"}[img.shape[2]])
    im.save(path, optimize=False, compress_level=9)


def write_set(b, folder, name, albedo, nts, metal, occlusion, thin, smooth, emission=None, alpha=None, emission_size=1024, gland=None):
    """The four textures of ASSETS.md. albedo and emission are linear rows, the rest 0..1 rows."""
    folder.mkdir(parents=True, exist_ok=True); n = len(b.idx); col = lambda a: np.broadcast_to(np.asarray(a, f).reshape(-1, 1), (n, 1))
    A = b.image(np.concatenate([to_srgb(albedo)] + ([col(alpha)] if alpha is not None else []), 1)); save(folder / f"{name}_A.png", A)
    I = b.image(nts); I = unit(I); save(folder / f"{name}_N.png", I * 0.5 + 0.5)
    save(folder / f"{name}_M.png", b.image(np.concatenate([col(metal), col(occlusion), col(thin), col(smooth)], 1)))
    if emission is not None: # with gland rows (1 = lure, gill sacs) the picture gets an alpha: 255 follows EyeGlow, 0 follows GlandGlow
        E = b.image(np.concatenate([to_srgb(emission)] + ([1 - col(gland)] if gland is not None else []), 1)); save(folder / f"{name}_E.png", E, emission_size)
