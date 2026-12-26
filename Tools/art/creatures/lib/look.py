"""A small ray-traced look-dev renderer: sun with soft shadows, sky light with occlusion, GGX highlights, water fog.
Fast enough (a few seconds a picture) to look at every change."""
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage
from .bake import srgb, to_srgb
from .mesh import cross2, normals, unit
from .native import BVH, interp, interp_corner

f = np.float32


class Tex:
    """Picture pyramid with bilinear lookup."""
    def __init__(self, img, linear=True):
        a = np.asarray(img, f) if not isinstance(img, (str,)) and not hasattr(img, "read_bytes") else np.asarray(Image.open(img), f) / 255
        if a.ndim == 2: a = a[..., None]
        if not linear: a = a.copy(); c = a[..., :3]; a[..., :3] = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
        self.m = [a]
        while self.m[-1].shape[0] > 8: b = self.m[-1]; self.m.append((b[::2, ::2] + b[1::2, ::2] + b[::2, 1::2] + b[1::2, 1::2]) / 4)

    def at(self, uv, lod=0.0):
        lod = np.clip(lod, 0, len(self.m) - 1.001); l0 = np.floor(lod).astype(int); fr = (lod - l0)[:, None]; out = np.zeros((len(uv), self.m[0].shape[2]), f)
        for l in np.unique(l0):
            s = l0 == l; out[s] = self._bil(self.m[l], uv[s]) * (1 - fr[s]) + self._bil(self.m[l + 1], uv[s]) * fr[s]
        return out

    @staticmethod
    def _bil(a, uv):
        h, w = a.shape[:2]; x, y = uv[:, 0] * w - 0.5, uv[:, 1] * h - 0.5; x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int); fx, fy = (x - x0)[:, None], (y - y0)[:, None]
        X0, X1, Y0, Y1 = np.clip(x0, 0, w - 1), np.clip(x0 + 1, 0, w - 1), np.clip(y0, 0, h - 1), np.clip(y0 + 1, 0, h - 1)
        return (a[Y0, X0] * (1 - fx) + a[Y0, X1] * fx) * (1 - fy) + (a[Y1, X0] * (1 - fx) + a[Y1, X1] * fx) * fy


class Obj:
    def __init__(self, V, F, N=None, color=(0.5, 0.5, 0.5), rough=0.5, uvc=None, T=None, tex=None, metal=0.0, vcol=None, normal_scale=1.0, tint=None, glow=1.0, sss=0.0, wet=0.0, vrough=None):
        self.V, self.F = np.asarray(V, f), np.asarray(F, np.int32); self.N = normals(self.V, self.F) if N is None else np.asarray(N, f); self.color, self.rough, self.metal = np.asarray(color, f), rough, metal
        self.uvc, self.T, self.tex, self.vcol, self.tint, self.glow, self.sss, self.wet, self.vrough = uvc, T, tex or {}, vcol, tint, glow, sss, wet, vrough


DAY = dict(sun=(0.45, 0.75, 0.55), sun_color=(3.6, 3.15, 2.5), sky=("#5d93c9", "#a9c3cf", "#8a7a5c"), sky_gain=0.95, fog=None, back="#9fb9c4")
SEA = dict(sun=(0.15, 1.0, 0.1), sun_color=(0.35, 1.05, 1.0), sky=("#3fb0ae", "#12485a", "#03141c"), sky_gain=0.75, fog=("#0c3a47", 0.10), back="#0f4654", rim=((-0.6, 0.35, -0.75), (0.25, 0.9, 1.0)))
DARK = dict(sun=(0.1, 1.0, -0.2), sun_color=(0.10, 0.34, 0.36), sky=("#17555e", "#08242e", "#01070a"), sky_gain=0.6, fog=("#06222b", 0.10), back="#08303a", rim=((0.5, 0.5, -0.8), (0.12, 0.5, 0.55)))
CLAY = dict(sun=(0.5, 0.75, 0.45), sun_color=(2.2, 2.05, 1.85), sky=("#7f95ad", "#59626c", "#352f2a"), sky_gain=0.5, fog=None, back="#3a3f45", rim=((-0.7, 0.3, -0.6), (0.7, 0.8, 1.0)))


def aces(x): return np.clip((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14), 0, 1)


def camera(center, yaw, pitch, dist, fov=30):
    """Orbit: yaw 0 looks at the front (+Z side), 90 at the creature's left."""
    y, p = np.radians(yaw), np.radians(pitch); return dict(eye=np.asarray(center, float) + dist * np.array([np.sin(y) * np.cos(p), np.sin(p), np.cos(y) * np.cos(p)]), target=np.asarray(center, float), fov=fov)


def render(objs, cam, size=(960, 720), light=DAY, ss=2, ao_rays=20, ao_dist=0.6, shadow=4, soft=0.03, ground=None, exposure=1.0, silhouette=False):
    objs = list(objs); W, H = int(size[0] * ss), int(size[1] * ss)
    V = np.concatenate([o.V for o in objs]); base = np.cumsum([0] + [len(o.V) for o in objs]); F = np.concatenate([o.F + b for o, b in zip(objs, base)]); fb = np.cumsum([0] + [len(o.F) for o in objs]); N = np.concatenate([o.N for o in objs]); bvh = BVH(V, F)
    eye, tgt = np.asarray(cam["eye"], float), np.asarray(cam["target"], float); fw = unit(tgt - eye); up = np.asarray(cam.get("up", (0, 1, 0)), float); rt = unit(np.cross(fw, up)); u = np.cross(rt, fw); t = np.tan(np.radians(cam["fov"]) / 2)
    x, y = np.meshgrid((np.arange(W) + 0.5) / W * 2 - 1, 1 - (np.arange(H) + 0.5) / H * 2); D = unit(fw + (x * t * W / H)[..., None] * rt + (y * t)[..., None] * u).reshape(-1, 3).astype(f); O = np.broadcast_to(eye.astype(f), D.shape)
    d, k, b = bvh.cast(O, D); L = unit(np.asarray(light["sun"], float)).astype(f); sc = np.asarray(light["sun_color"], f); top, mid, low = [srgb(c) * light["sky_gain"] for c in light["sky"]]
    def env(q, r=0.0):
        h = q[:, 1:2]; e = np.where(h > 0, mid + (top - mid) * np.clip(h, 0, 1) ** 0.6, mid + (low - mid) * np.clip(-h * 2.2, 0, 1)); s = np.clip(q @ L, 0, 1)[:, None]; return e + sc * 0.06 * s ** 8 * (1 - r)
    img = np.empty((W * H, 3), f); yy = np.repeat(np.linspace(1, 0, H), W)[:, None]; bk = srgb(light["back"]); img[:] = bk * (0.75 + 0.5 * yy); dist = np.full(W * H, 1e3, f)
    if ground is not None: # a plain floor that takes shadow
        gy, gc = ground; tg = np.where(D[:, 1] < -1e-4, (gy - eye[1]) / np.minimum(D[:, 1], -1e-4), 1e9); g = (tg > 0) & (tg < np.where(k >= 0, d, 1e8)) & (tg < 60)
        i = np.where(g)[0]; p = O[i] + D[i] * tg[i, None]; n = np.tile(f([0, 1, 0]), (len(i), 1)); s = shade_sun(bvh, p, n, L, shadow, soft); a = bvh.ao(p, n, ao_rays, ao_dist, 1e-3); fade = np.exp(-np.maximum(tg[i] - 6, 0) * 0.08)[:, None]
        c = srgb(gc) * (sc * L[1] * s[:, None] / np.pi * 1.2 + top * a[:, None]); img[i] = c * fade + img[i] * (1 - fade); dist[i] = tg[i]; k = np.where(g, -1, k)
    hit = np.where(k >= 0)[0]
    if silhouette: img[hit] = 0.0; return finish(img, W, H, size)
    tri, ba = k[hit], b[hit]; P = O[hit] + D[hit] * d[hit, None]; n = unit(interp(N, F, tri, ba)); view = -D[hit]; ng = unit(np.cross(V[F[tri, 1]] - V[F[tri, 0]], V[F[tri, 2]] - V[F[tri, 0]])); back = (ng * view).sum(1) < 0; n[back] *= -1; ng[back] *= -1
    m = len(hit); alb, rough, metal, occ, emi, sss = np.empty((m, 3), f), np.empty(m, f), np.zeros(m, f), np.ones(m, f), np.zeros((m, 3), f), np.zeros(m, f); which = np.searchsorted(fb, tri, side="right") - 1; ns = n.copy()
    for j, o in enumerate(objs):
        s = np.where(which == j)[0]
        if len(s) == 0: continue
        tl = tri[s] - fb[j]; bb = ba[s]; alb[s] = o.color if o.vcol is None else interp(np.asarray(o.vcol, f), o.F, tl, bb); rough[s] = o.rough if o.vrough is None else interp(np.asarray(o.vrough, f), o.F, tl, bb); metal[s] = o.metal; sss[s] = o.sss
        if o.uvc is not None and o.tex:
            uv = interp_corner(np.asarray(o.uvc, f), tl, bb); e1, e2 = o.V[o.F[tl, 1]] - o.V[o.F[tl, 0]], o.V[o.F[tl, 2]] - o.V[o.F[tl, 0]]; q = o.uvc[tl]; ar = np.abs(cross2(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0])); wa = np.linalg.norm(np.cross(e1, e2), axis=1)
            px = d[hit][s] * 2 * t / H / np.maximum((ng[s] * view[s]).sum(1), 0.15) ** 0.5; tpm = np.sqrt(ar / np.maximum(wa, 1e-12))
            def look(key): tx = o.tex[key]; return tx.at(uv, np.log2(np.maximum(px * tpm * tx.m[0].shape[0], 1e-3)))
            if "A" in o.tex:
                a = look("A"); c = a[:, :3]
                if o.tint is not None and a.shape[1] > 3: c = c * (1 + (np.asarray(o.tint, f) - 1) * a[:, 3:4])
                alb[s] = c
            if "M" in o.tex: q = look("M"); metal[s] = q[:, 0]; occ[s] = q[:, 1]; rough[s] = 1 - q[:, 3]; sss[s] = np.maximum(sss[s], q[:, 2] * 0.35)
            if "E" in o.tex: emi[s] = look("E")[:, :3] * o.glow
            if "N" in o.tex and o.T is not None: q = look("N")[:, :3] * 2 - 1; TT = interp_corner(np.asarray(o.T, f), tl, bb); nn = n[s] * np.where(back[s], -1, 1)[:, None]; B = np.cross(nn, TT[:, :3]) * TT[:, 3:4]; w = unit(q[:, :1] * TT[:, :3] + q[:, 1:2] * B + q[:, 2:3] * nn); w[back[s]] *= -1; ns[s] = w
        if o.wet: rough[s] = rough[s] * (1 - o.wet) + 0.12 * o.wet; alb[s] *= 1 - 0.25 * o.wet
    nv0 = (ns * view).sum(1); ns = unit(ns + view * np.maximum(0.02 - nv0, 0)[:, None]); eps = d[hit][:, None] * 2e-4; Q = P + ng * eps
    sh = shade_sun(bvh, Q, ng, L, shadow, soft); ao = bvh.ao(Q, ns, ao_rays, ao_dist, 1e-5); amb = np.minimum(ao, occ * 0.35 + ao * 0.65) * (0.25 + 0.75 * occ)
    rough = np.clip(rough, 0.06, 1); a2 = rough ** 4; F0 = 0.04 * (1 - metal[:, None]) + alb * metal[:, None]; dif = alb * (1 - metal[:, None])
    def direct(Ld, col, vis):
        nl = (ns * Ld).sum(1); wrap = np.clip((nl + sss * 0.5) / (1 + sss * 0.5), 0, 1); Hh = unit(view + Ld); nh = np.clip((ns * Hh).sum(1), 0, 1); nv = np.clip((ns * view).sum(1), 0.02, 1); lc = np.clip(nl, 0, 1); vh = np.clip((view * Hh).sum(1), 0, 1)
        Dg = a2 / (np.pi * (nh * nh * (a2 - 1) + 1) ** 2); kk = (rough + 1) ** 2 / 8; G = 1 / (4 * (nv * (1 - kk) + kk) * (lc * (1 - kk) + kk)); Fr = F0 + (1 - F0) * ((1 - vh) ** 5)[:, None]
        bleed = np.asarray([1.0, 0.45, 0.35], f) * (sss * 0.35 * np.clip(0.5 - np.abs(nl), 0, 1))[:, None]
        return (dif / np.pi * (wrap[:, None] + bleed) + np.minimum(Dg * G, 60)[:, None] * Fr * lc[:, None]) * np.asarray(col, f) * np.pi * vis[:, None] / 1.0
    out = direct(L, sc, sh) / 1.0 * 0.55
    if "rim" in light: out += direct(unit(np.asarray(light["rim"][0], float)).astype(f), light["rim"][1], ao) * 0.6
    up_ = ns[:, 1:2]; irr = np.where(up_ > 0, mid + (top - mid) * up_, mid + (low - mid) * -up_); out += dif * irr * amb[:, None]
    nv = np.clip((ns * view).sum(1), 0.02, 1); R = unit(2 * nv[:, None] * ns - view); hr = bvh.cast(Q, R.astype(f), 3.0)[1] >= 0; c = -rough * np.array([1]) + 1; a004 = np.minimum(c * c, 2 ** (-9.28 * nv)) * c + (-0.0275 * rough + 0.0425); A_, B_ = -1.04 * a004 + 1.04 * -0.572 * rough * 0 - 0.0 + (-0.022 * rough + 1.04), 1.04 * a004 + (0.022 * rough - 0.04)
    fres = (F0 * np.clip(1 - rough * 0.35, 0, 1)[:, None] + (np.maximum(1 - rough, 0.04)[:, None] - 0.04) * ((1 - nv) ** 5)[:, None]); out += env(unit(R * (1 - rough[:, None] ** 2) + ns * rough[:, None] ** 2), rough[:, None]) * fres * (np.where(hr, 0.25, 1) * np.clip(amb * 1.2, 0, 1))[:, None]
    out += emi
    img[hit] = out; dist[hit] = d[hit]
    if light.get("fog"):
        fc, dens = srgb(light["fog"][0]), light["fog"][1]; fc = fc * (0.6 + 0.9 * np.clip(D[:, 1:2] * 0.5 + 0.5, 0, 1) ** 1.5); a = np.exp(-np.minimum(dist, 200)[:, None] * dens * np.array([1.5, 1.0, 0.95])); bgk = dist > 900; img = np.where(bgk[:, None], img, img * a + fc * (1 - a)).astype(f)
    return finish(img * exposure, W, H, size)


def shade_sun(bvh, P, n, L, count, soft):
    if count == 0: return np.ones(len(P), f)
    r = np.random.default_rng(5); s = np.zeros(len(P), f)
    for i in range(count):
        q = unit(L + (r.random((len(P), 3)) - 0.5) * 2 * soft).astype(f); s += bvh.cast(P, q, 1e3)[1] < 0
    return s / count


def finish(img, W, H, size):
    I = to_srgb(aces(img * 0.9)).reshape(H, W, 3); im = Image.fromarray((np.clip(I, 0, 1) * 255 + 0.5).astype(np.uint8)); return im.resize(size, Image.LANCZOS) if im.size != tuple(size) else im


def sheet(ims, cols, path, labels=None, quality=90):
    w, h = ims[0].size; rows = (len(ims) + cols - 1) // cols; S = Image.new("RGB", (w * cols, h * rows), (20, 20, 20))
    for i, im in enumerate(ims):
        S.paste(im, ((i % cols) * w, (i // cols) * h))
        if labels: ImageDraw.Draw(S).text(((i % cols) * w + 8, (i // cols) * h + 6), labels[i], fill=(255, 255, 255))
    S.save(path, quality=quality); return S
