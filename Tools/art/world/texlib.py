"""Seamless texture toolkit: every operation here wraps at the tile edge, so nothing downstream can introduce a seam."""
import os
import tempfile
import numpy as np
from PIL import Image
from scipy import ndimage
from scipy.spatial import cKDTree

N = 1024
SRC = os.environ.get('CHUM_TEX_SRC', os.path.join(tempfile.gettempdir(), 'chum-texture-sources'))
_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..'))
OUT = os.path.join(_ROOT, 'Assets/Chum/Resources/Chum/Textures')

# ---------------------------------------------------------------- colour

def hexrgb(h):
    h = h.lstrip('#')
    return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)], dtype=np.float32)

def to_lin(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)

def to_srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)

_M1 = np.array([[0.4122214708, 0.5363325363, 0.0514459929], [0.2119034982, 0.6806995451, 0.1073969566], [0.0883024619, 0.2817188376, 0.6299787005]])
_M2 = np.array([[0.2104542553, 0.7936177850, -0.0040720468], [1.9779984951, -2.4285922050, 0.4505937099], [0.0259040371, 0.7827717662, -0.8086757660]])
_M1i, _M2i = np.linalg.inv(_M1), np.linalg.inv(_M2)

def oklab(srgb):
    return np.cbrt(np.maximum(to_lin(srgb) @ _M1.T, 0)) @ _M2.T

def from_oklab(lab):
    return to_srgb(((lab @ _M2i.T) ** 3) @ _M1i.T)

def ramp(v, stops):
    """Colour a value field through palette stops, interpolated in OKLab so the in-betweens stay clean."""
    p = np.array([s[0] for s in stops], dtype=np.float64)
    c = np.stack([oklab(hexrgb(s[1])) for s in stops])
    v = np.clip(v, p[0], p[-1])
    return np.stack([np.interp(v, p, c[:, k]) for k in range(3)], -1)

def mix(a, b, t):
    t = np.asarray(t)
    if t.ndim == a.ndim - 1:
        t = t[..., None]
    return a * (1 - t) + b * t

def lum(rgb):
    return to_lin(rgb) @ np.array([0.2126, 0.7152, 0.0722])

# ---------------------------------------------------------------- filters

def gb(x, s):
    if s <= 0:
        return x
    if x.ndim == 3:
        return ndimage.gaussian_filter(x, (s, s, 0), mode='wrap')
    return ndimage.gaussian_filter(x, s if np.ndim(s) == 0 else s, mode='wrap')

def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)

def n01(x, lo=0.5, hi=99.5):
    a, b = np.percentile(x, [lo, hi])
    return np.clip((x - a) / (b - a + 1e-9), 0, 1)

def _kernel_coords():
    f = np.fft.fftfreq(N) * N
    return np.meshgrid(f, f)  # x, y

def kuwahara(img, r, q=8.0, k=None, sectors=8):
    """Painterly edge-preserving smoothing: flattens photo noise into deliberate patches, keeps the edges that carry shape."""
    x, y = _kernel_coords()
    im = img[..., None] if img.ndim == 2 else img
    fi = np.fft.rfft2(im, axes=(0, 1))
    fi2 = np.fft.rfft2((im ** 2).sum(-1))
    g = np.exp(-(x * x + y * y) / (2 * (r / 2.0) ** 2))
    ang = np.arctan2(y, x)
    if k is None:
        k = 6.0 / (np.std(im) + 1e-6)
    num, den = 0, 0
    for s in range(sectors):
        w = np.clip(np.cos(ang - 2 * np.pi * s / sectors), 0, 1) ** 3
        w[0, 0] = 1
        K = g * w
        K /= K.sum()
        fk = np.fft.rfft2(K)
        m = np.fft.irfft2(fi * fk[..., None], s=(N, N), axes=(0, 1))
        v = np.maximum(np.fft.irfft2(fi2 * fk, s=(N, N)) - (m ** 2).sum(-1), 0)
        a = 1.0 / (1.0 + (k * np.sqrt(v)) ** q)
        num = num + m * a[..., None]
        den = den + a
    out = num / den[..., None]
    return out[..., 0] if img.ndim == 2 else out

def warp(img, dx, dy, order=1):
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    c = [(yy + dy) % N, (xx + dx) % N]
    if img.ndim == 2:
        return ndimage.map_coordinates(img, c, order=order, mode='grid-wrap')
    return np.stack([ndimage.map_coordinates(img[..., i], c, order=order, mode='grid-wrap') for i in range(img.shape[-1])], -1)

# ---------------------------------------------------------------- noise

def fbm(seed, freq, octaves=4, gain=0.5, ax=1, ay=1):
    """Periodic gradient noise, about -1..1. ax/ay stretch the lattice (integers keep it periodic): ax > ay gives streaks along V."""
    rng = np.random.default_rng(seed)
    out, amp, tot = 0, 1.0, 0
    for o in range(octaves):
        fx, fy = max(1, int(freq * ax * 2 ** o)), max(1, int(freq * ay * 2 ** o))
        if fx > N // 3 or fy > N // 3:
            break
        a = rng.uniform(0, 2 * np.pi, (fy, fx))
        gx, gy = np.cos(a), np.sin(a)
        u, v = np.arange(N) * fx / N, np.arange(N) * fy / N
        iu, iv = u.astype(int), v.astype(int)
        fu, fv = (u - iu)[None, :], (v - iv)[:, None]
        su, sv = fu ** 3 * (fu * (fu * 6 - 15) + 10), fv ** 3 * (fv * (fv * 6 - 15) + 10)
        def d(ox, oy):
            jx, jy = (iu + ox) % fx, (iv + oy) % fy
            return gx[np.ix_(jy, jx)] * (fu - ox) + gy[np.ix_(jy, jx)] * (fv - oy)
        top = d(0, 0) * (1 - su) + d(1, 0) * su
        bot = d(0, 1) * (1 - su) + d(1, 1) * su
        out = out + amp * (top * (1 - sv) + bot * sv)
        tot += amp
        amp *= gain
    return out / tot * 1.6

def voronoi(seed, cells, jitter=1.0, sx=1.0, k=2, pts=None):
    """Periodic Voronoi: distances to the k nearest seeds, their indices, and the seeds (in 0..1). sx > 1 squeezes cells across U."""
    rng = np.random.default_rng(seed)
    if pts is None:
        c = int(cells)
        gy, gx = np.mgrid[0:c, 0:c]
        pts = np.stack([(gx + 0.5 + jitter * rng.uniform(-0.5, 0.5, gx.shape)) / c, (gy + 0.5 + jitter * rng.uniform(-0.5, 0.5, gx.shape)) / c], -1).reshape(-1, 2)
    m = len(pts)
    off = np.array([(i, j) for j in (-1, 0, 1) for i in (-1, 0, 1)])
    allp = (pts[None] + off[:, None]).reshape(-1, 2)
    t = cKDTree(allp * [sx, 1])
    yy, xx = np.mgrid[0:N, 0:N]
    q = np.stack([(xx + 0.5) / N * sx, (yy + 0.5) / N], -1).reshape(-1, 2)
    d, i = t.query(q, k=k, workers=2)
    d, i = d.reshape(-1, k), i.reshape(-1, k)      # k = 1 comes back without its last axis
    vec = (q[:, None, :] / [sx, 1] - allp[i]).reshape(N, N, k, 2)
    return d.reshape(N, N, k), (i % m).reshape(N, N, k), pts, vec

def strokes(seed, count, length, width, along='v', curl=0.15, taper=True, vary=0.0):
    """Short tapered marks (cracks, fibres, scratches) splatted with wrap-around. Returns 0..1 coverage, strongest wins.
    vary: 0 = all marks equally strong, 1 = anywhere from faint to full."""
    rng = np.random.default_rng(seed)
    img = np.zeros((N, N), np.float32)
    for _ in range(count):
        L = length * rng.uniform(0.45, 1.5)
        w = width * rng.uniform(0.6, 1.4)
        power = 1 - vary * rng.uniform(0, 1) ** 0.7
        n = max(6, int(L / 0.7))
        t = np.linspace(0, 1, n)
        x0, y0 = rng.uniform(0, N, 2)
        a = rng.normal(0, curl)
        bend = rng.normal(0, curl) * L * 0.5
        s = (t - 0.5) * L
        off = np.sin(t * np.pi) * bend + np.cumsum(rng.normal(0, 0.55 * curl, n))
        px, py = (x0 + s * np.sin(a) + off, y0 + s * np.cos(a)) if along == 'v' else (x0 + s * np.cos(a), y0 + s * np.sin(a) + off)
        rad = w * (np.sin(np.pi * t) ** 0.6 if taper else np.ones(n))
        R = int(np.ceil(w)) + 2
        oy, ox = np.mgrid[-R:R + 1, -R:R + 1]
        ix, iy = np.floor(px).astype(int), np.floor(py).astype(int)
        for i in range(n):
            d = np.hypot(ox + ix[i] - px[i], oy + iy[i] - py[i])
            v = np.clip(rad[i] + 0.75 - d, 0, 1) * min(1.0, 0.45 + 0.55 * rad[i]) * power
            yy, xx = (oy + iy[i]) % N, (ox + ix[i]) % N
            img[yy, xx] = np.maximum(img[yy, xx], v)
    return img

# ---------------------------------------------------------------- scans

def load(src, tag):
    im = Image.open(f'{SRC}/{src}/{tag}.jpg')
    a = np.asarray(im.convert('RGB') if tag in 'AN' else im, dtype=np.float32)
    if tag not in 'AN' and a.ndim == 3:
        a = a[..., 0]
    a = a / (65535.0 if a.max() > 255 else 255.0)
    if a.shape[0] != N:
        a = np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype('uint8')).resize((N, N), Image.LANCZOS), np.float32) / 255
    return a

def flat_lum(src, big=110):
    """Scan brightness with the photographer's lighting gradient taken out."""
    l = load(src, 'A') @ np.array([0.3, 0.59, 0.11], np.float32)
    return l - gb(l, big) + l.mean()

def slopes(src, pre=0.8):
    """Slope field (rise over run, +y up the image) from an OpenGL normal map."""
    n = load(src, 'N') * 2 - 1
    z = np.maximum(n[..., 2], 0.2)
    sx, sy = -n[..., 0] / z, -n[..., 1] / z
    return gb(sx - sx.mean(), pre), gb(sy - sy.mean(), pre)

def integrate(sx, sy):
    """Height field from slopes (Frankot-Chellappa). Float precision, periodic: none of the banding of 8-bit displacement maps. Units: pixels."""
    fx = np.fft.fftfreq(N) * 2 * np.pi
    wx, wy = np.meshgrid(fx, fx)
    a, b = np.fft.fft2(sx), np.fft.fft2(-sy)
    d = wx ** 2 + wy ** 2
    d[0, 0] = 1
    z = (-1j * wx * a - 1j * wy * b) / d
    z[0, 0] = 0
    return np.real(np.fft.ifft2(z))

def scan_height(src, pre=0.8, hp=0):
    h = integrate(*slopes(src, pre))
    return h - gb(h, hp) if hp else h

def rot90(x):
    return np.rot90(x, axes=(0, 1)).copy()

# ---------------------------------------------------------------- outputs

def normal_from(h_px, strength=1.0):
    """h in pixels of relief."""
    dx = (np.roll(h_px, -1, 1) - np.roll(h_px, 1, 1)) * 0.5 * strength
    dy = (np.roll(h_px, -1, 0) - np.roll(h_px, 1, 0)) * 0.5 * strength
    n = np.stack([-dx, dy, np.ones_like(dx)], -1)  # image rows run down, so +dy already means "up is higher" flipped
    return n / np.linalg.norm(n, axis=-1, keepdims=True)

def occlusion(h_px, scales=((3, 0.5), (9, 0.35), (28, 0.22)), k=1.0):
    ao = np.ones((N, N))
    for s, w in scales:
        d = (gb(h_px, s) - h_px) / s
        ao *= np.exp(-np.maximum(d, 0) * w * 3.0 * k)
    return np.clip(ao, 0, 1)

def cavity(h_px, s):
    """-1..1: negative in creases, positive on exposed edges."""
    c = h_px - gb(h_px, s)
    return np.clip(c / (np.percentile(np.abs(c), 97) + 1e-6), -1, 1)

def dither8(x, seed=0, step=1):
    """8-bit quantise. step 2 drops the noisiest bit, which is what makes the PNGs small."""
    q = 255.0 / step
    return np.clip(np.round(np.clip(x, 0, 1) * q) * step, 0, 255).astype('uint8')

def save_set(path, albedo_srgb, normal, metallic, ao, height, smooth_):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    def b(x):
        return np.broadcast_to(np.asarray(x, np.float32), (N, N))
    Image.fromarray(dither8(albedo_srgb, step=2)).save(path + '_A.png', optimize=True)
    Image.fromarray(dither8(normal * 0.5 + 0.5, step=2)).save(path + '_N.png', optimize=True)
    m = np.stack([b(metallic), b(ao), b(height), b(smooth_)], -1)
    Image.fromarray(dither8(m, step=4), 'RGBA').save(path + '_M.png', optimize=True)
    return sum(os.path.getsize(path + s) for s in ('_A.png', '_N.png', '_M.png'))
