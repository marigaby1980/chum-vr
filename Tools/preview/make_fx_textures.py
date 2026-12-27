#!/usr/bin/env python3
"""
Makes the small tiling textures the shaders need: noise, sea ripples, caustics, foam, cloud noise.
Everything is synthesised here, nothing is downloaded. Output: Assets/Chum/Resources/Chum/Materials/Fx/
  make_fx_textures.py [name ...]
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image
from scipy import ndimage

OUT = Path(__file__).resolve().parents[2] / "Assets/Chum/Resources/Chum/Materials/Fx"


def save(name, a):
    """a: rows bottom first, 0..1 floats; PNG wants the top row first."""
    a = np.clip(a, 0, 1)
    if a.ndim == 2:
        a = a[..., None]
    u = np.rint(a * 255).astype("u1")[::-1]
    mode = {1: "L", 3: "RGB", 4: "RGBA"}[u.shape[2]]
    Image.fromarray(u[..., 0] if mode == "L" else u, mode).save(OUT / name, optimize=True)
    print(name, u.shape)


def spectrum_field(n, tile, weight, seed):
    """Random periodic field whose power at wave vector k is weight(kx, ky)."""
    r = np.random.default_rng(seed)
    f = np.fft.fftfreq(n, d=tile / n) * 2 * np.pi
    kx, ky = np.meshgrid(f, f)
    z = (r.normal(size=(n, n)) + 1j * r.normal(size=(n, n))) * np.sqrt(np.maximum(weight(kx, ky), 0))
    z[0, 0] = 0
    return z, kx, ky


def real(z):
    return np.fft.ifft2(z).real


def fbm(n, lo, hi, slope, seed):
    def w(kx, ky):
        k = np.hypot(kx, ky) / (2 * np.pi)          # cycles per tile
        return np.where((k >= lo) & (k <= hi), np.maximum(k, 1e-6) ** -slope, 0)
    z, _, _ = spectrum_field(n, 1.0, w, seed)
    v = real(z)
    return (v - v.mean()) / v.std()


def worley(n, cells, seed, k=2):
    """Distances to the nearest k points, wrapping round. Unit = one cell."""
    r = np.random.default_rng(seed)
    g = np.stack(np.meshgrid(np.arange(cells), np.arange(cells)), -1).reshape(-1, 2) + r.random((cells * cells, 2))
    from scipy.spatial import cKDTree
    t = cKDTree(g, boxsize=cells)
    c = (np.arange(n) + 0.5) * cells / n
    x, y = np.meshgrid(c, c)
    d, _ = t.query(np.stack([x.ravel(), y.ravel()], 1), k=k)
    return d.reshape(n, n, k) if k > 1 else d.reshape(n, n, 1)


def norm01(v, lo=0.5, hi=99.5):
    a, b = np.percentile(v, [lo, hi])
    return np.clip((v - a) / (b - a), 0, 1)


# ------------------------------------------------------------------ noise
def noise():
    n = 256
    r = norm01(fbm(n, 2, 64, 3.2, 1))
    g = norm01(fbm(n, 2, 64, 3.2, 2))
    w = worley(n, 12, 3)
    w2 = worley(n, 27, 4)
    b = norm01(1 - 0.7 * w[..., 0] - 0.3 * w2[..., 0])
    a = norm01(fbm(n, 24, 120, 1.0, 5))
    save("noise.png", np.dstack([r, g, b, a]))


# ------------------------------------------------------------------ sea ripples
def chop(h, z, kx, ky, tile, amount):
    """Tessendorf's choppy waves: pull the surface towards its crests, then resample it on the grid."""
    n = h.shape[0]
    k = np.hypot(kx, ky)
    k[0, 0] = 1
    dx, dy = real(1j * kx / k * z), real(1j * ky / k * z)
    s = amount / max(np.abs(np.gradient(dx, tile / n)[1]).max(), 1e-6)
    y, x = np.mgrid[0:n, 0:n].astype(float)
    px, py = x.copy(), y.copy()
    cell = n / tile
    for _ in range(12):
        ox = ndimage.map_coordinates(dx, [py, px], order=1, mode="grid-wrap") * s * cell
        oy = ndimage.map_coordinates(dy, [py, px], order=1, mode="grid-wrap") * s * cell
        px, py = x - ox, y - oy
    return ndimage.map_coordinates(h, [py, px], order=3, mode="grid-wrap")


def ripple_height(n, tile, lo, hi, seed, spread=0.55, slope=3.6):
    def w(kx, ky):
        k = np.hypot(kx, ky)
        lam = 2 * np.pi / np.maximum(k, 1e-6)
        c2 = (ky / np.maximum(k, 1e-6)) ** 2                    # mostly travelling along +v
        return np.where((lam > lo) & (lam < hi), np.maximum(k, 1e-6) ** -slope * (1 - spread + spread * c2) * np.exp(-(lo * 1.3 / lam) ** 2), 0)
    z, kx, ky = spectrum_field(n, tile, w, seed)
    h = real(z)
    return chop(h, z, kx, ky, tile, 0.62)


SLOPE_RANGE = 0.8       # the shader multiplies by this


def ripples():
    n, tile = 512, 6.0
    h = ripple_height(n, tile, 0.05, 2.4, 11)
    d = tile / n
    sx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) / (2 * d)
    sy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) / (2 * d)
    k = 0.17 / np.sqrt((sx ** 2 + sy ** 2).mean())              # rms slope of a light breeze
    sx, sy, h = sx * k, sy * k, h * k
    m2 = sx ** 2 + sy ** 2
    save("ripples.png", np.dstack([sx / SLOPE_RANGE * 0.5 + 0.5, sy / SLOPE_RANGE * 0.5 + 0.5, np.sqrt(np.clip(m2, 0, 1) / 1.0), norm01(h)]))
    print("  rms slope", np.sqrt(m2.mean()), "max", np.sqrt(m2.max()))


# ------------------------------------------------------------------ caustics: light through a rippled surface, photon by photon
def caustics():
    n, up, tile = 512, 4, 4.0
    m = n * up
    out = []

    def w(kx, ky):
        lam = 2 * np.pi / np.maximum(np.hypot(kx, ky), 1e-6)
        return np.exp(-(np.log(lam / 0.72) / 0.45) ** 2) * np.maximum(np.hypot(kx, ky), 1e-6) ** -2.0 * (lam > 0.25) * (lam < 3)
    z, kx, ky = spectrum_field(m, tile, w, 23)
    h = real(z)
    d = tile / m
    sx, sy = real(1j * kx * z), real(1j * ky * z)
    lap = real(-(kx ** 2 + ky ** 2) * z)
    focus = 1.05 / lap.std()
    y, x = np.mgrid[0:m, 0:m].astype(float)
    for bend in (0.97, 1.0, 1.035):                             # a touch of dispersion
        px, py = (x + sx * focus * bend / d) % m, (y + sy * focus * bend / d) % m
        xi, yi = np.floor(px).astype(int), np.floor(py).astype(int)
        fx, fy = px - xi, py - yi
        acc = np.zeros(m * m)
        for ox, oy, wt in ((0, 0, (1 - fx) * (1 - fy)), (1, 0, fx * (1 - fy)), (0, 1, (1 - fx) * fy), (1, 1, fx * fy)):
            acc += np.bincount((((yi + oy) % m) * m + (xi + ox) % m).ravel(), weights=wt.ravel(), minlength=m * m)
        a = ndimage.gaussian_filter(acc.reshape(m, m), up * 0.8, mode="wrap")
        out.append(a.reshape(n, up, n, up).mean((1, 3)))
    a = np.dstack(out)
    a /= a.mean()
    a = np.minimum(a, 6.0)
    a /= a.mean()
    save("caustics.png", np.clip(a / 6.5, 0, 1) ** 0.5)           # shader: c = t * t * 6.5, mean 1
    print("  mean", (np.clip(a / 6.5, 0, 1) * 6.5).mean(), "max", a.max())


# ------------------------------------------------------------------ foam
def foam():
    n = 512
    warp = [fbm(n, 2, 12, 3.0, s) for s in (31, 32)]
    y, x = np.mgrid[0:n, 0:n].astype(float)

    def cells(c, seed, amount):
        w = worley(n, c, seed)
        e = w[..., 1] - w[..., 0]
        return ndimage.map_coordinates(e, [y + warp[0] * amount, x + warp[1] * amount], order=1, mode="grid-wrap")
    a, b, c = cells(9, 41, 9), cells(21, 42, 6), cells(47, 43, 3)
    lace = np.maximum.reduce([1 - a / 0.42, 0.86 * (1 - b / 0.40), 0.66 * (1 - c / 0.42)])
    body = norm01(fbm(n, 3, 40, 2.6, 44))
    lace = np.clip(lace, 0, 1) * (0.55 + 0.45 * body)
    bub = worley(n, 90, 45)[..., 0]
    bubbles = np.clip(1 - bub / 0.62, 0, 1) * (0.5 + 0.5 * norm01(fbm(n, 8, 120, 1.6, 46)))
    save("foam.png", np.dstack([norm01(lace, 1, 99.5), norm01(bubbles, 1, 99), body]))


# ------------------------------------------------------------------ clouds: Perlin-Worley in 3D, 64 cubed, two channels
def cloud():
    from scipy.spatial import cKDTree
    n = 64
    f = np.fft.fftfreq(n) * n
    kz, ky, kx = np.meshgrid(f, f, f, indexing="ij")
    k = np.sqrt(kx ** 2 + ky ** 2 + kz ** 2)

    def perlin(lo, hi, slope, seed):
        r = np.random.default_rng(seed)
        z = (r.normal(size=k.shape) + 1j * r.normal(size=k.shape)) * np.where((k >= lo) & (k <= hi), np.maximum(k, 1e-6) ** (-slope / 2), 0)
        v = np.fft.ifftn(z).real
        return (v - v.mean()) / v.std()

    def cells(c, seed):
        r = np.random.default_rng(seed)
        g = np.stack(np.meshgrid(*[np.arange(c)] * 3), -1).reshape(-1, 3) + r.random((c ** 3, 3))
        t = cKDTree(g, boxsize=c)
        a = (np.arange(n) + 0.5) * c / n
        q = np.stack(np.meshgrid(a, a, a, indexing="ij"), -1).reshape(-1, 3)
        return 1 - np.clip(t.query(q)[0].reshape(n, n, n), 0, 1)
    w1, w2, w3, w4 = cells(4, 51), cells(8, 52), cells(14, 53), cells(22, 54)
    p = norm01(perlin(1.5, 14, 4.2, 55), 1, 99)
    base_w = w1 * 0.62 + w2 * 0.26 + w3 * 0.12
    base = norm01(np.clip((p - (1 - base_w)) / np.maximum(base_w, 1e-3), 0, 1) * 0.55 + base_w * 0.45, 1, 99.5)
    detail = norm01(w2 * 0.5 + w3 * 0.3 + w4 * 0.2, 1, 99)
    a = np.stack([base, detail], -1)
    (OUT / "cloud_noise.bytes").write_bytes(np.rint(np.clip(a, 0, 1) * 255).astype("u1").tobytes())
    print("cloud_noise.bytes", a.shape)


# ------------------------------------------------------------------ landed blood
def splats():
    """4 x 2 shapes: three pools, two spatters thrown towards +v, runs towards +v, a smear along v, specks.
    R thickness, G distance to the edge (0.5 = edge), B and A slope of the surface."""
    n = 256
    sheet = np.zeros((2 * n, 4 * n, 4))
    y, x = (np.mgrid[0:n, 0:n] + 0.5) / n * 2 - 1

    def soft(seed, lo, hi, slope):
        return ndimage.zoom(fbm(n, lo, hi, slope, seed), 1)

    def disc(cx, cy, r):
        return r - np.hypot(x - cx, y - cy)

    def tear(cx, cy, r, a, length):
        """A drop that slid along a: round in front, drawn out behind."""
        u, v = (x - cx) * np.cos(a) - (y - cy) * np.sin(a), (x - cx) * np.sin(a) + (y - cy) * np.cos(a)
        w = r * np.clip(1 + v / length, 0, 1) ** 0.8
        return np.where(v > 0, r - np.hypot(u, v), np.where(v > -length, w - np.abs(u), -1))
    for k in range(8):
        r = np.random.default_rng(700 + k)
        wob, fine = soft(800 + k, 2, 7, 2.5), soft(820 + k, 6, 40, 2.0)
        d = np.full((n, n), -1.0)
        body = 0.11
        if k < 3:
            m = sum((q ** 2 / ((x - cx) ** 2 + (y - cy) ** 2 + 1e-4)) ** 1.6 for cx, cy, q in zip(r.normal(0, [0.26, 0.20, 0.30][k], 8), r.normal(0, [0.16, 0.27, 0.21][k], 8), r.uniform(0.12, 0.25, 8)))
            d = (np.sqrt(m) - 1) * 0.12 + 0.05 * wob + 0.012 * fine
            d = np.where(np.hypot(x, y) > 0.82, np.minimum(d, 0.82 - np.hypot(x, y)), d)
            for _ in range(20):
                a, q = r.uniform(0, 6.283), r.uniform(0.45, 0.88)
                d = np.maximum(d, tear(q * np.sin(a), q * np.cos(a), r.uniform(0.008, 0.035), a, r.uniform(0.03, 0.12)))
        elif k < 5:
            d = tear(0, -0.42, 0.20, 0.1, 0.36) + 0.030 * wob + 0.010 * fine
            for _ in range(70):
                q, a = r.uniform(0.15, 1) ** 0.8 * 1.32, r.normal(0, 0.26 if k == 3 else 0.42)
                cx, cy = q * np.sin(a), -0.55 + q * np.cos(a)
                if np.hypot(cx, cy) < 0.9:
                    s = 0.008 + 0.045 * r.random() ** 2.5
                    d = np.maximum(d, tear(cx, cy, s, a, s * (1.5 + 5 * r.random())))
        elif k == 5:
            d = 0.27 - np.hypot(x * 0.8, y + 0.56) + 0.05 * wob
            for i in range(6):
                cx, w, end = -0.20 + 0.08 * i + r.uniform(-0.02, 0.02), r.uniform(0.022, 0.05), r.uniform(-0.1, 0.85)
                bend = cx * (1.25 + 0.9 * y) + 0.05 * np.sin(y * 3.1 + i) + 0.012 * wob
                run = np.where((y > -0.62) & (y < end), w * (0.8 + 0.25 * np.sin(y * 9 + i * 2)) - np.abs(x - bend), -1)
                d = np.maximum(d, np.maximum(run, disc(cx * (1.25 + 0.9 * end) + 0.05 * np.sin(end * 3.1 + i), end, w * 1.7)))
            body = 0.05
        elif k == 6:
            hair = ndimage.gaussian_filter1d(r.normal(size=(n, n)), 34, axis=0)
            hair = ndimage.gaussian_filter1d(hair, 1.6, axis=1)
            hair /= hair.std()
            edge = 0.42 + 0.05 * wob - np.abs(x + 0.10 * np.sin(y * 2)) - 0.20 * np.clip(y, 0, 1)
            d = np.minimum(np.minimum(edge, 0.74 - np.abs(y) + 0.09 * wob + 0.02 * fine), 0.10 + 0.075 * hair - 0.17 * (y + 0.35))
            body = 0.09
        else:
            for _ in range(75):
                a, q, s = r.uniform(0, 6.283), 0.86 * np.sqrt(r.random()), 0.010 + 0.055 * r.random() ** 3
                d = np.maximum(d, disc(q * np.sin(a), q * np.cos(a), s) + 0.006 * fine)
            body = 0.035
        inside = d > 0
        near = (ndimage.distance_transform_edt(inside) - ndimage.distance_transform_edt(~inside)) / (n / 2)
        thick = 1 - np.exp(-np.maximum(near, 0) / body)
        thick = ndimage.gaussian_filter(thick * (0.80 + 0.13 * wob), 1.3) if k != 6 else ndimage.gaussian_filter(np.where(inside, 0.22 + 0.16 * hair, 0), 1.2)
        gy, gx = np.gradient(ndimage.gaussian_filter(thick, 1.2), 2 / n)
        sheet[(k // 4) * n:(k // 4 + 1) * n, (k % 4) * n:(k % 4 + 1) * n] = np.dstack([thick, 0.5 + near * 6, 0.5 - gx * 0.05, 0.5 - gy * 0.05])
    save("splats.png", sheet)


def hide():
    """Scales of a dead monster for Chum/Carcass, lying over each other towards +v. R, G slope, B how open to the light, A tone."""
    from scipy.ndimage import gaussian_filter
    n, rows, cols = 512, 16, 12; v, u = (np.mgrid[0:n, 0:n] + 0.5) / n; r = np.random.default_rng(12)
    u = u * cols + 0.55 * (norm01(fbm(n, 2, 12, 2.6, 21)) - 0.5); v = v * rows + 0.60 * (norm01(fbm(n, 2, 12, 2.6, 22)) - 0.5)
    size, tone, lift, bent = (r.uniform(a, b, (rows, cols)) for a, b in ((0.86, 1.10), (0.0, 1.0), (0.75, 1.25), (-0.10, 0.10)))
    high, shade, edge, done = np.zeros((n, n)), np.zeros((n, n)), np.zeros((n, n)), np.zeros((n, n), bool)
    for dr in range(-2, 2):                                       # the scale nearest the head lies on top
        row = np.floor(v).astype(int) + dr
        for dc in (0, 1, -1):
            x0 = u - 0.5 * (row % 2); col = np.floor(x0).astype(int) + dc; i, k = row % rows, col % cols; x = (x0 - col - 0.5) / (0.66 * size[i, k]) + bent[i, k]; y = v - row
            rim = 1.28 * size[i, k] * np.sqrt(np.clip(1 - np.abs(x) ** 2.4, 0, 1)); on = (np.abs(x) < 1) & (y < rim) & ~done; q = np.clip(rim - y, 0, 3)
            h = lift[i, k] * (0.95 - 0.42 * q) - 0.20 * x * x + 0.018 * np.sin(q * 34 + 3 * x * x) * np.clip(q * 3, 0, 1) - 0.25 * np.exp(-(q / 0.07) ** 2)
            high[on], shade[on], edge[on] = h[on], tone[i, k][on], np.exp(-q[on] / 0.10); done |= on
    fine = fbm(n, 24, 200, 1.4, 23); pores = worley(n, 40, 24)[..., 0]; high += 0.10 * (norm01(fine) - 0.5) - 0.16 * np.clip(1 - norm01(pores) * 5, 0, 1); high = gaussian_filter(high, 0.7, mode="wrap")
    gx, gy = ((np.roll(high, -1, a) - np.roll(high, 1, a)) * 0.5 for a in (1, 0)); open_ = np.clip(0.80 + 2.1 * (high - gaussian_filter(high, 9, mode="wrap")), 0, 1)
    save("hide.png", np.dstack([np.clip(0.5 - gx * 3.2, 0, 1), np.clip(0.5 - gy * 3.2, 0, 1), open_, np.clip(0.30 + 0.34 * shade + 0.22 * edge + 0.22 * (norm01(fine) - 0.5), 0, 1)]))


# ------------------------------------------------------------------ dry sand, seen from a hand's breadth
def grains():
    """Single grains: red how bright each one is, green and blue its slope, alpha the shade between grains and crumbs."""
    from scipy.spatial import cKDTree
    n, c = 512, 190; rng = np.random.default_rng(31); gy, gx = np.mgrid[0:c, 0:c]
    pts = np.stack([(g + 0.5 + rng.uniform(-0.5, 0.5, g.shape)) / c for g in (gx, gy)], -1).reshape(-1, 2) % 1
    y, x = (np.mgrid[0:n, 0:n] + 0.5) / n; at = np.stack([x, y], -1).reshape(-1, 2); d, i = cKDTree(pts, boxsize=1).query(at, k=2)
    gap = np.clip((d[:, 1] - d[:, 0]) * c / 0.45, 0, 1).reshape(n, n); own = i[:, 0]; v = ((at - pts[own] + 0.5) % 1 - 0.5) * c
    m = len(pts); kind = rng.uniform(0, 1, m); tone = np.clip(rng.normal(0.5, 0.15, m), 0.15, 0.85); tone = np.where(kind < 0.055, rng.uniform(0.02, 0.22, m), np.where(kind > 0.93, rng.uniform(0.82, 1.0, m), tone))
    crumb = norm01(fbm(n, 16, 56, 0.7, 32)); slope = (v * 0.55 + rng.normal(0, 0.30, (m, 2))[own]).reshape(n, n, 2)
    for a in (0, 1): slope[..., a] -= (np.roll(crumb, -1, 1 - a) - np.roll(crumb, 1, 1 - a)) * 1.7
    bright = tone[own].reshape(n, n) * (0.74 + 0.26 * gap) * (0.88 + 0.24 * crumb); bright *= 0.5 / bright.mean()
    save("grains_N.png", np.dstack([np.clip(q, 0, 1) for q in (bright, 0.5 + 0.42 * (slope[..., 0] - slope[..., 0].mean()), 0.5 + 0.42 * (slope[..., 1] - slope[..., 1].mean()), (0.45 + 0.55 * gap) * (0.60 + 0.40 * crumb))]))


ALL = dict(grains=grains, hide=hide, splats=splats, noise=noise, ripples=ripples, caustics=caustics, foam=foam, cloud=cloud)
if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    for name in sys.argv[1:] or ALL:
        ALL[name]()
