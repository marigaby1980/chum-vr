#!/usr/bin/env python3
"""Draws the boards UiShots wrote, evaluating each vertex exactly the way the Chum/Ui shader does (see UiMeshBuilder.cs).

  python3 Tools/uiatlas/quicklook.py [--ppm 2200] [--only NAME] [--out Docs/renders/ui]

Models are drawn with a small software rasteriser and stand-in colours: good enough to judge a layout, not the art.
"""
import argparse, json, os, struct, subprocess, sys
from pathlib import Path
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
RES = ROOT / "Assets/Chum/Resources/Chum"
HALO = 0.0045
LAYERS = ["8C7355", "B7A58A", "C89A62", "B98A57", "C8A66B", "7D776C", "6C7350", "2A2833", "8A4B2B", "5B6067", "E7DCC3", "8A6A4C", "D8CDB0", "5F8F3C", "B23A3A", "6B4A2E"]

def lin(c): c = np.asarray(c, float); return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
def srgb(c): c = np.clip(c, 0, 1); return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)
def hexc(h): return lin([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)])

class Models:
    """Item GLBs as triangle soups with a colour per corner."""
    def __init__(s): s.cache = {}
    def get(s, name):
        if name in s.cache: return s.cache[name]
        p = RES / f"Models/{name}.glb"; out = None
        if p.exists():
            import pygltflib
            g = pygltflib.GLTF2().load(str(p)); blob = g.binary_blob()
            def acc(i):
                a = g.accessors[i]; v = g.bufferViews[a.bufferView]; t = {5120: "i1", 5121: "u1", 5122: "<i2", 5123: "<u2", 5125: "<u4", 5126: "<f4"}[a.componentType]
                n = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}[a.type]; off = (v.byteOffset or 0) + (a.byteOffset or 0); size = np.dtype(t).itemsize * n
                if v.byteStride and v.byteStride != size: d = np.stack([np.frombuffer(blob, t, n, off + k * v.byteStride) for k in range(a.count)])
                else: d = np.frombuffer(blob, t, a.count * n, off).reshape(a.count, n)
                d = d.astype(float); return d / np.iinfo(np.dtype(t)).max if a.normalized else d
            tris = []; cols = []
            def walk(i, m):
                nd = g.nodes[i]; l = np.eye(4)
                if nd.matrix: l = np.array(nd.matrix).reshape(4, 4).T
                else:
                    if nd.rotation: x, y, z, w = nd.rotation; l[:3, :3] = [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]
                    if nd.scale: l[:3, :3] *= np.array(nd.scale)
                    if nd.translation: l[:3, 3] = nd.translation
                m = m @ l
                if nd.mesh is not None and not any(t in (nd.name or "") for t in ("_LOD", "_COL")):
                    for pr in g.meshes[nd.mesh].primitives:
                        v = acc(pr.attributes.POSITION); v = v @ m[:3, :3].T + m[:3, 3]; idx = acc(pr.indices).astype(int).ravel() if pr.indices is not None else np.arange(len(v))
                        c = np.ones((len(v), 3)) * .6
                        if pr.attributes.TEXCOORD_1 is not None: L = np.array([hexc(h) for h in LAYERS]); c = L[np.clip(np.round(acc(pr.attributes.TEXCOORD_1)[:, 0]).astype(int), 0, 15)]
                        if pr.attributes.COLOR_0 is not None: c = c * acc(pr.attributes.COLOR_0)[:, :3]
                        tris.append(v[idx].reshape(-1, 3, 3)); cols.append(c[idx].reshape(-1, 3, 3))
                for k in nd.children or []: walk(k, m)
            for r in g.scenes[g.scene or 0].nodes: walk(r, np.eye(4))
            if tris: t = np.concatenate(tris); t[..., 0] *= -1; out = (t, np.concatenate(cols))
        s.cache[name] = out; return out

def draw_model(img, z, models, name, cx, cy, w, h, depth, spin, state, ppm, W, H):
    """Fitted into the box, tilted a little towards the reader; image is linear light, z = metres towards the reader."""
    m = models.get(name); x0 = (cx - w / 2 + W / 2) * ppm; y0 = (H / 2 - cy - h / 2) * ppm; size = w * ppm
    if m is None:
        # No model yet: a soft blob, so the layout still reads.
        ix0, iy0 = int(x0 + size * .16), int(y0 + size * .16); n = int(size * .68)
        yy, xx = np.mgrid[0:n, 0:n]; r = np.hypot(xx - n / 2, yy - n / 2) / (n / 2); a = np.clip((1 - r) * n / 2, 0, 1)[..., None]
        seed = sum(map(ord, name)); col = hexc(LAYERS[seed % 14]) * (1 - .45 * yy / n)[..., None] if not state & 4 else np.ones((n, n, 3)) * hexc("060D12")
        sl = (slice(max(iy0, 0), iy0 + n), slice(max(ix0, 0), ix0 + n)); hh, ww = img[sl].shape[:2]; img[sl] = img[sl] * (1 - a[:hh, :ww]) + col[:hh, :ww] * a[:hh, :ww]; z[sl] = np.where(a[:hh, :ww, 0] > .5, depth + w * .3, z[sl]); return
    t, c = m; t = t - (t.reshape(-1, 3).min(0) + t.reshape(-1, 3).max(0)) / 2; ext = np.ptp(t.reshape(-1, 3), axis=0)
    long_ = ext[1] > 1.9 * max(ext[0], ext[2])
    a = spin + .55; ry = np.array([[np.cos(a), 0, np.sin(a)], [0, 1, 0], [-np.sin(a), 0, np.cos(a)]]); b = .45 if not long_ else .12; rx = np.array([[1, 0, 0], [0, np.cos(b), -np.sin(b)], [0, np.sin(b), np.cos(b)]]); k = -np.pi / 4 if long_ else 0; rz = np.array([[np.cos(k), -np.sin(k), 0], [np.sin(k), np.cos(k), 0], [0, 0, 1]])
    t = t @ (rz @ rx @ ry).T; e = np.ptp(t.reshape(-1, 3)[:, :2], axis=0); f = min(w / max(e[0], 1e-6), h / max(e[1], 1e-6)); t = t * f
    n = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]); n /= np.linalg.norm(n, axis=1)[:, None] + 1e-12; n[n[:, 2] > 0] *= -1
    light = np.array([-.45, .75, -.5]); light /= np.linalg.norm(light); sh = .32 + .95 * np.clip(n @ light, 0, 1)
    px = (t[..., 0] + cx + W / 2) * ppm; py = (H / 2 - cy - t[..., 1]) * ppm; pz = depth - t[..., 2]
    for i in range(len(t)):
        ax, bx_, cx_ = px[i]; ay, by, cy_ = py[i]; lo_x, hi_x = max(int(min(px[i])), 0), min(int(max(px[i])) + 2, img.shape[1]); lo_y, hi_y = max(int(min(py[i])), 0), min(int(max(py[i])) + 2, img.shape[0])
        if lo_x >= hi_x or lo_y >= hi_y: continue
        yy, xx = np.mgrid[lo_y:hi_y, lo_x:hi_x] + .5; d = (by - cy_) * (ax - cx_) + (cx_ - bx_) * (ay - cy_)
        if abs(d) < 1e-9: continue
        u = ((by - cy_) * (xx - cx_) + (cx_ - bx_) * (yy - cy_)) / d; v = ((cy_ - ay) * (xx - cx_) + (ax - cx_) * (yy - cy_)) / d; q = 1 - u - v
        dep = u * pz[i, 0] + v * pz[i, 1] + q * pz[i, 2]; reg = z[lo_y:hi_y, lo_x:hi_x]; ok = (u >= -.002) & (v >= -.002) & (q >= -.002) & (dep > reg)
        if not ok.any(): continue
        reg[ok] = dep[ok]; col = (u[..., None] * c[i, 0] + v[..., None] * c[i, 1] + q[..., None] * c[i, 2]) * sh[i] if not state & 4 else np.broadcast_to(hexc("060D12"), u.shape + (3,))
        img[lo_y:hi_y, lo_x:hi_x][ok] = col[ok]

def sample(tex, u, v):
    h, w = tex.shape; x = np.clip(u * w - .5, 0, w - 1.001); y = np.clip((1 - v) * h - .5, 0, h - 1.001); xi = x.astype(int); yi = y.astype(int); fx = x - xi; fy = y - yi
    return (tex[yi, xi] * (1 - fx) + tex[yi, xi + 1] * fx) * (1 - fy) + (tex[yi + 1, xi] * (1 - fx) + tex[yi + 1, xi + 1] * fx) * fy

def draw(path, mips, models, ppm, border=0.03):
    f = open(path, "rb"); W, H, bg, n = struct.unpack("<ffIi", f.read(16)); v = np.frombuffer(f.read(n * 92), "<f4").reshape(-1, 4, 23)
    mod = []
    for _ in range(struct.unpack("<i", f.read(4))[0]):
        k = f.read(1)[0]; name = f.read(k).decode(); mod.append((name,) + struct.unpack("<ffffffB", f.read(25)))
    BW, BH = W + 2 * border, H + 2 * border; iw, ih = int(BW * ppm), int(BH * ppm); img = np.ones((ih, iw, 3)) * lin([(bg >> s & 255) / 255 for s in (16, 8, 0)]); z = np.full((ih, iw), -1.)
    for m in mod: draw_model(img, z, models, *m, ppm, BW, BH)
    aa = 1 / ppm
    for q in v:
        x0, y0 = q[0, 0], q[0, 1]; x1, y1 = q[2, 0], q[2, 1]; px0 = (x0 + BW / 2) * ppm; px1 = (x1 + BW / 2) * ppm; py0 = (BH / 2 - y1) * ppm; py1 = (BH / 2 - y0) * ppm
        a0, a1, b0, b1 = max(int(px0), 0), min(int(np.ceil(px1)), iw), max(int(py0), 0), min(int(np.ceil(py1)), ih)
        if a0 >= a1 or b0 >= b1: continue
        yy, xx = np.mgrid[b0:b1, a0:a1] + .5; s = (xx - px0) / (px1 - px0); t = 1 - (yy - py0) / (py1 - py0); inside = (s >= 0) & (s <= 1) & (t >= 0) & (t <= 1)
        def at(o, k): c = q[:, o:o + k]; return ((c[0] * (1 - s[..., None]) + c[1] * s[..., None]) * (1 - t[..., None]) + (c[3] * (1 - s[..., None]) + c[2] * s[..., None]) * t[..., None])
        loc = at(3, 2); half = q[0, 5:7]; rad, bor, glow, shape = q[0, 7:11]; val = q[0, 13]; fill = at(15, 4); edge = q[0, 19:23]
        if shape in (1, 2):
            uv = at(11, 2); scale = abs(q[1, 11] - q[0, 11]) * 2048 / max(px1 - px0, 1e-6); lvl = min(max(np.log2(max(scale, 1e-6)), 0), len(mips) - 1.001); l = int(lvl); tx = sample(mips[l], uv[..., 0], uv[..., 1]) * (1 - (lvl - l)) + sample(mips[l + 1], uv[..., 0], uv[..., 1]) * (lvl - l)
            fw = max(scale / 14, 1e-4); cov = np.clip((tx - .5) / fw + .5, 0, 1); al = cov * fill[..., 3]; col = fill[..., :3]
            if glow > 0: g = np.clip((tx - .05) / .4, 0, 1); g = g * g * (3 - 2 * g) * glow * edge[3]; out = al + g * (1 - al); col = (col * al[..., None] + edge[:3] * (g * (1 - al))[..., None]) / np.maximum(out, 1e-6)[..., None]; al = out
        elif shape == 3:
            r = np.hypot(loc[..., 0], loc[..., 1]); d = abs(r - (half[0] - bor / 2)) - bor / 2; ang = np.mod(np.arctan2(loc[..., 0], loc[..., 1]) / (2 * np.pi), 1); e = np.clip((val - ang) * 2 * np.pi * np.maximum(r, 1e-4) / aa + .5, 0, 1) if 0 < val < 1 else np.full(r.shape, float(val >= 1)); 
            if 0 < val < 1: e = np.where(ang > .5 + val / 2, np.clip((ang - 1) * 2 * np.pi * r / aa + .5, 0, 1), e)
            c4 = fill * e[..., None] + edge * (1 - e[..., None]); al = c4[..., 3] * np.clip(.5 - d / aa, 0, 1); col = c4[..., :3]
        else:
            rr = min(rad, half[0], half[1]); qx = abs(loc[..., 0]) - half[0] + rr; qy = abs(loc[..., 1]) - half[1] + rr; d = np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - rr; ins = np.clip(.5 - d / aa, 0, 1)
            if shape == 4: e = np.clip((val * 2 * half[0] - half[0] - loc[..., 0]) / aa + .5, 0, 1); c4 = fill * e[..., None] + edge * (1 - e[..., None]); al = c4[..., 3] * ins; col = c4[..., :3]
            else:
                b = np.clip(.5 + (d + bor) / aa, 0, 1) * (bor > 0) * edge[3]; col = fill[..., :3] * (1 - b[..., None]) + edge[:3] * b[..., None]; al = ins * (fill[..., 3] * (1 - b) + b)
                if glow > 0: g = glow * np.exp(-np.maximum(d, 0) / HALO) * edge[3] * (1 - ins); out = al + g; col = (col * al[..., None] + edge[:3] * g[..., None]) / np.maximum(out, 1e-6)[..., None]; al = out
        reg = z[b0:b1, a0:a1]; al = al * inside * (-q[0, 2] >= reg - 1e-6); img[b0:b1, a0:a1] = img[b0:b1, a0:a1] * (1 - al[..., None]) + col * al[..., None]
    return Image.fromarray((srgb(img) * 255 + .5).astype(np.uint8))

def main():
    ap = argparse.ArgumentParser(); ap.add_argument("--ppm", type=float, default=2000); ap.add_argument("--only", default=""); ap.add_argument("--out", default=str(ROOT / "Docs/renders/ui")); ap.add_argument("--atlas", default=str(RES / "Textures/Ui")); ap.add_argument("--work", default="/tmp/chum-ui-shots"); o = ap.parse_args()
    work = Path(o.work); work.mkdir(parents=True, exist_ok=True)
    for f in work.glob("*.ui"): f.unlink()
    r = subprocess.run(["dotnet", "run", "--project", str(ROOT / "Tools/uiatlas/shots"), "--", str(Path(o.atlas) / "ui_metrics.bytes"), str(work), o.only], capture_output=True, text=True)
    if r.returncode: sys.exit(r.stdout + r.stderr)
    print(r.stdout.strip()); im = Image.open(Path(o.atlas) / "ui_atlas.png").convert("L"); mips = [np.asarray(im, np.float32) / 255]
    while im.size[0] > 128: im = im.resize((im.size[0] // 2, im.size[1] // 2), Image.BOX); mips.append(np.asarray(im, np.float32) / 255)
    models = Models(); out = Path(o.out); out.mkdir(parents=True, exist_ok=True)
    for f in sorted(work.glob("*.ui")): draw(f, mips, models, o.ppm).save(out / f"{f.stem}.png", optimize=True)

if __name__ == "__main__": main()
