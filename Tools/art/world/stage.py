"""Contact sheets of finished props, straight from the .glb files and the texture layers, shaded like the game: sun with shadows, sky light,
baked occlusion only. Reuses the ray caster and tone mapping of the creature viewer."""
import json, struct
import numpy as np
from PIL import Image, ImageDraw
import kit
from lib import look
from lib.bake import srgb
from lib.mesh import cross2, unit
from lib.native import BVH, interp, interp_corner

f = np.float32
_tex = {}


class Wrap(look.Tex):
    @staticmethod
    def _bil(a, uv):
        h, w = a.shape[:2]; x, y = uv[:, 0] * w - .5, uv[:, 1] * h - .5; x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int); fx, fy = (x - x0)[:, None], (y - y0)[:, None]; X0, X1, Y0, Y1 = x0 % w, (x0 + 1) % w, y0 % h, (y0 + 1) % h
        return (a[Y0, X0] * (1 - fx) + a[Y0, X1] * fx) * (1 - fy) + (a[Y1, X0] * (1 - fx) + a[Y1, X1] * fx) * fy


def tex(layer, s):
    if (layer, s) not in _tex: _tex[layer, s] = Wrap(str(kit.TEX[layer]).replace("_A.png", f"_{s}.png").__str__() and np.asarray(Image.open(str(kit.TEX[layer]).replace("_A.png", f"_{s}.png")), f) / 255, linear=s != "A")
    return _tex[layer, s]


def load(name, lod=0, R=None, at=(0, 0, 0), pose=None, k=1.0, col=False):
    """Triangles of a model in glTF space. pose: node name -> extra rotation about its own origin."""
    d = (kit.RES / f"Models/{name}.glb").read_bytes(); n = struct.unpack_from("<I", d, 12)[0]; G = json.loads(d[20:20 + n]); B = d[28 + n:]; o = []
    def get(i): a = G["accessors"][i]; v = G["bufferViews"][a["bufferView"]]; t = {5126: f, 5121: np.uint8, 5123: np.uint16, 5125: np.uint32}[a["componentType"]]; w = dict(SCALAR=1, VEC2=2, VEC3=3, VEC4=4)[a["type"]]; q = np.frombuffer(B, t, a["count"] * w, v["byteOffset"]).reshape(a["count"], w); return q.astype(f) / 255 if a.get("normalized") else q
    have = any("_LOD1" in q["name"] for q in G["nodes"])
    def walk(i, M, t):
        q = G["nodes"][i]; t = t + M @ np.array(q.get("translation", (0, 0, 0)), float); base = q["name"].split("_LOD")[0]; M = M @ pose[base] if pose and base in pose else M
        want = q["name"].endswith("_COL") if col else not q["name"].endswith("_COL") and ("_LOD1" in q["name"]) == bool(lod and have)
        if "mesh" in q and want:
            for p in G["meshes"][q["mesh"]]["primitives"]: a = p["attributes"]; T = get(a["TANGENT"]); o.append(dict(V=get(a["POSITION"]) @ M.T.astype(f) + t.astype(f), N=get(a["NORMAL"]) @ M.T.astype(f), U=get(a["TEXCOORD_0"]), T=np.concatenate([T[:, :3] @ M.T.astype(f), T[:, 3:]], 1), L=get(a["TEXCOORD_1"])[:, 0], C=get(a["COLOR_0"]), F=get(p["indices"]).reshape(-1, 3).astype(np.int32), G=G["materials"][p["material"]]["name"] == "Leaf"))
        for c in q.get("children", []): walk(c, M, t)
    R = np.eye(3) * k if R is None else np.asarray(R, float) * k
    for i in G["scenes"][0]["nodes"]: walk(i, R, np.asarray(at, float))
    for m in o: m["N"], m["T"][:, :3] = unit(m["N"]), unit(m["T"][:, :3])
    return o


def shot(parts, cam, size=(400, 400), light=look.DAY, ss=2, ground=None, exposure=1.0, clay=False, shadow=3, back=None):
    W, H = int(size[0] * ss), int(size[1] * ss); b = np.cumsum([0] + [len(p["V"]) for p in parts]); cat = lambda k: np.concatenate([p[k] for p in parts]); V, N, U, T, L, C = (cat(k) for k in "VNUTLC"); F = np.concatenate([p["F"] + o for p, o in zip(parts, b)]); leaf = np.concatenate([np.full(len(p["F"]), p["G"]) for p in parts]); bvh = BVH(V, F)
    eye, tgt = np.asarray(cam["eye"], float), np.asarray(cam["target"], float); fw = unit(tgt - eye); rt = unit(np.cross(fw, cam.get("up", (0, 1, 0)))); up = np.cross(rt, fw); t = np.tan(np.radians(cam["fov"]) / 2); x, y = np.meshgrid((np.arange(W) + .5) / W * 2 - 1, 1 - (np.arange(H) + .5) / H * 2); D = unit(fw + (x * t * W / H)[..., None] * rt + (y * t)[..., None] * up).reshape(-1, 3).astype(f); O = np.broadcast_to(eye.astype(f), D.shape)
    d, k, ba = bvh.cast(O, D); S = unit(np.asarray(light["sun"], float)).astype(f); sc = np.asarray(light["sun_color"], f); top, mid, low = [srgb(c) * light["sky_gain"] for c in light["sky"]]; img = np.empty((W * H, 3), f); img[:] = srgb(back or light["back"]) * (.8 + .4 * np.repeat(np.linspace(1, 0, H), W)[:, None])
    if ground is not None:
        gy, gc = ground; tg = np.where(D[:, 1] < -1e-4, (gy - eye[1]) / np.minimum(D[:, 1], -1e-4), 1e9); i = np.where((tg > 0) & (tg < np.where(k >= 0, d, 1e8)))[0]; p = O[i] + D[i] * tg[i, None]; n = np.tile(f([0, 1, 0]), (len(i), 1)); s = look.shade_sun(bvh, p, n, S, shadow, .02); r = np.linalg.norm(eye - tgt); fade = np.exp(-np.maximum(np.linalg.norm(p - tgt, axis=1) - r * .9, 0) / r * 1.2)[:, None]; a = bvh.ao(p, n, 10, float(r) * .12, 1e-3)[:, None]
        img[i] = srgb(gc) * (sc * S[1] * s[:, None] / np.pi * 1.2 + top * a) * fade + img[i] * (1 - fade); k[i] = -1
    h = np.where(k >= 0)[0]; tri, bb = k[h], ba[h]; P = O[h] + D[h] * d[h, None]; view = -D[h]; ng = unit(np.cross(V[F[tri, 1]] - V[F[tri, 0]], V[F[tri, 2]] - V[F[tri, 0]])); n = unit(interp(N, F, tri, bb)); bk = (ng * view).sum(1) < 0; lf = leaf[tri]; wrong = bk & ~lf; n[bk] *= -1; ng[bk] *= -1
    vc = interp(C, F, tri, bb); lay = L[F[tri, 0]].astype(int); uv = interp(U, F, tri, bb); tn = interp(T, F, tri, bb); m = len(h); alb, nm, mr = np.full((m, 3), .5, f), np.tile(f([0, 0, 1]), (m, 1)), np.tile(f([0, 1, .5, .3]), (m, 1)); q = U[F[tri]]; ar = np.abs(cross2(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0])); wa = np.linalg.norm(np.cross(V[F[tri, 1]] - V[F[tri, 0]], V[F[tri, 2]] - V[F[tri, 0]]), axis=1); px = d[h] * 2 * t / H / np.maximum((ng * view).sum(1), .2) ** .5; lod = np.log2(np.maximum(px * np.sqrt(ar / np.maximum(wa, 1e-12)) * 1024, 1e-3))
    for l in np.unique(lay): s = lay == l; a = tex(l, "A").at(uv[s], lod[s]); alb[s] = a[:, :3]; nm[s] = tex(l, "N").at(uv[s], lod[s])[:, :3] * 2 - 1; mr[s] = tex(l, "M").at(uv[s], lod[s])
    if clay: alb[:] = .55; mr[:] = [0, 1, .5, .3]
    alb = alb * vc[:, :3] if not clay else alb * vc[:, :3].mean(1, keepdims=True) ; Bt = np.cross(n * np.where(bk, -1, 1)[:, None], tn[:, :3]) * tn[:, 3:4]; ns = unit(nm[:, :1] * tn[:, :3] + nm[:, 1:2] * Bt + nm[:, 2:] * n); nv = (ns * view).sum(1); ns = unit(ns + view * np.maximum(.03 - nv, 0)[:, None])
    met, occ, rough = mr[:, 0], mr[:, 1], np.clip(1 - mr[:, 3], .08, 1); a2 = rough ** 4; F0 = .04 * (1 - met[:, None]) + alb * met[:, None]; dif = alb * (1 - met[:, None]); sh = look.shade_sun(bvh, P + ng * d[h][:, None] * 4e-4 + ng * 2e-4, ng, S, shadow, .015); nl = np.clip((ns * S).sum(1), 0, 1); Hh = unit(view + S); nh = np.clip((ns * Hh).sum(1), 0, 1); nv = np.clip((ns * view).sum(1), .03, 1); vh = np.clip((view * Hh).sum(1), 0, 1); Dg = a2 / (np.pi * (nh * nh * (a2 - 1) + 1) ** 2); kk = (rough + 1) ** 2 / 8; Gg = 1 / (4 * (nv * (1 - kk) + kk) * (nl * (1 - kk) + kk)); Fr = F0 + (1 - F0) * ((1 - vh) ** 5)[:, None]
    out = (dif / np.pi + np.minimum(Dg * Gg, 40)[:, None] * Fr) * sc * np.pi * .55 * (nl * sh)[:, None]; out += np.where(lf, np.clip(-(n * S).sum(1), 0, 1) * sh, 0)[:, None] * alb * sc * f([.6, .75, .25]) * .55
    env = lambda q: np.where(q[:, 1:2] > 0, mid + (top - mid) * np.clip(q[:, 1:2], 0, 1), mid + (low - mid) * np.clip(-q[:, 1:2] * 1.5, 0, 1)); ao = vc[:, :3].max(1) if clay else np.clip(vc[:, :3].max(1) * 1.3, 0, 1); out += dif * env(ns) * occ[:, None]; R = unit(2 * nv[:, None] * ns - view); fres = F0 * (1 - rough * .35)[:, None] + (np.maximum(1 - rough, .04)[:, None] - .04) * ((1 - nv) ** 5)[:, None]; out += env(unit(R * (1 - rough[:, None] ** 2) + ns * rough[:, None] ** 2)) * fres * (occ * ao)[:, None] * np.where(lf, np.where(bk, .12, .5), 1)[:, None]
    out[wrong] = [3, 0, 3]  # a hole or a flipped face shouts
    if "rim" in light: out += dif * np.clip((ns @ unit(np.asarray(light["rim"][0], float)).astype(f)), 0, 1)[:, None] * f(light["rim"][1]) * .5
    img[h] = out; return look.finish(img * exposure, W, H, size)


def frame(parts, yaw=35, pitch=18, fov=28, zoom=1.0, aspect=1.0):
    """A camera that just holds the model."""
    V = np.concatenate([p["V"] for p in parts]); c = (V.min(0) + V.max(0)) / 2; cam = look.camera(c, yaw, pitch, 1, fov); fw = unit(cam["target"] - cam["eye"]); r = unit(np.cross(fw, [0, 1, 0])); u = np.cross(r, fw); q = V - c; t = np.tan(np.radians(fov) / 2); dist = np.max([np.abs(q @ r) / t / aspect - q @ fw, np.abs(q @ u) / t - q @ fw]) * 1.06 / zoom
    return look.camera(c, yaw, pitch, dist, fov)


def sheet(names, out, cols=6, cell=266, yaw=35, pitch=18, ground=True, lod=0, light=None, ss=2, back=None, pack=False, zoom=1.0, clay=False):
    """names: model names, or (name, dict of overrides: yaw, pitch, lod, pose, R, zoom, clay)."""
    ims = []
    for n in names:
        n, o = n if isinstance(n, tuple) else (n, {}); g = dict(yaw=yaw, pitch=pitch, lod=lod, pose=None, R=None, zoom=zoom, clay=clay); g.update(o); p = load(n, g["lod"], R=g["R"], pose=g["pose"]); lo = min(q["V"][:, 1].min() for q in p); gy = (0.0 if ground is True and kit.MODELS.get(n, {}).get("ground") == 0 else lo) if ground else None
        kw = dict(light=light or look.DAY, back=back, clay=g["clay"]); im = shot(p, frame(p, g["yaw"], g["pitch"], zoom=g["zoom"]), (cell, cell), ss=ss, ground=None if gy is None else (gy, "#E2CDA0"), **kw); d = ImageDraw.Draw(im); d.text((5, 3), f"{n}{' LOD1' if g['lod'] else ''} {sum(len(q['F']) for q in p)}", fill=(20, 20, 20) if ground else (235, 235, 235))
        if pack: s = 46; im.paste(shot(p, frame(p, g["yaw"], g["pitch"]), (s, s), light=light or look.DAY, ss=3, back="#1C3340"), (cell - s - 3, cell - s - 3))
        ims.append(im)
    look.sheet(ims, cols, out)


def scene(items, cam, size=(1200, 700), light=None, ground=None, ss=1.5, back=None, exposure=1.0):
    """items: (model, x, y, z, yaw degrees[, scale[, lod[, pose]]])"""
    p = []
    for i in items: n, x, y, z, a, k, lod, pose = (list(i) + [0, 1.0, 0, None][len(i) - 4:])[:8] if len(i) < 8 else i; p += load(n, lod, kit.rot(0, a), (x, y, z), pose, k)
    return shot(p, cam, size, light or look.DAY, ss, ground, exposure, back=back)
