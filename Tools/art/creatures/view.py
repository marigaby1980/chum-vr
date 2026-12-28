"""Pictures of finished models straight from the .glb and its textures.
view.py <model> <out.jpg> [day|sea|dark|clay] [--pose file.npz] [--views a,b,c]"""
import argparse, json
from pathlib import Path
import numpy as np
from lib import glb, look
from lib.build import MODELS, TEXTURES

f = np.float32
VIEWS = {
    "leviathan": dict(head=((0, .2, .4), 38, 8, 15, 32), front=((0, 0, 1.0), 6, 2, 13, 32), neck=((0, .3, -4.0), 62, 14, 24, 32), side=((0, 0, -17), 90, 4, 74, 32), low=((0, 0, 1.0), 30, -24, 13, 32), top=((0, 0, -9), 40, 52, 44, 32), sail=((0, 2.4, -8), 90, 6, 12, 32), tail=((0, .2, -37.4), 90, 4, 12, 32)),
    "hookmaw": dict(threequarter=((0, .1, -.6), 42, 8, 15, 32), side=((0, .1, -2.4), 90, 2, 18, 32), head=((0, .1, .7), 38, 4, 6.6, 34), front=((0, .1, .8), 6, -4, 6.6, 34), low=((0, -.1, .6), 28, -26, 6.6, 34), blind=((0, .2, .7), -62, 8, 6.0, 32), top=((0, 0, -2), 60, 60, 16, 32), tail=((0, .2, -6.1), 82, 6, 7.0, 34), tailroot=((0, .0, -5.9), 122, 14, 3.6, 34), sail=((0, 1.4, -2.4), 74, 8, 7.0, 34)),
    "ape": dict(front=((.0, .36, 0), 12, 5, 2.7, 44), face=((0, .555, .05), 22, 3, .95, 28), back=((0, .40, 0), 160, 14, 2.0, 40), side=((0, .37, 0), 90, 4, 1.8, 32), handtop=((.93, .14, 0), 45, 58, .60, 32), handpalm=((.93, .14, 0), 60, -40, .60, 32), arm=((.55, .28, 0), 10, 25, 1.4, 40), down=((0, .30, .12), 0, 75, .85, 45)),
    "ripjaw": dict(threequarter=((0, 0, -.65), 50, 12, 5.0, 32), side=((0, .02, -.72), 90, 2, 5.4, 32), head=((0, -.01, .20), 48, 8, 1.55, 32), front=((0, 0, .2), 8, 4, 2.0, 30), face=((.06, .02, .28), 72, 6, .95, 32), top=((0, 0, -.7), 90, 70, 5.4, 32), back=((0, 0, -1.2), 150, 12, 3.2, 34), below=((0, 0, .1), 30, -28, 2.2, 32), tail=((0, .06, -1.90), 82, 6, 1.75, 34), tailroot=((0, .0, -1.86), 118, 14, .85, 34), sail=((0, .24, -.55), 74, 8, 1.8, 34)),
}


FUR = np.where(np.array([0x8A, 0x5A, 0x35]) / 255 <= .04045, 0, ((np.array([0x8A, 0x5A, 0x35]) / 255 + .055) / 1.055) ** 2.4)
FUR = FUR * 2.1 # what Chum/Creature does: the fur is painted as a pattern around linear 0.47
TINT = {"ape": dict(tint=FUR), "ape_stumps": dict(tint=FUR)}


def tex(name, suffix=("A", "N", "M", "E")):
    d = {}
    for s in suffix:
        p = TEXTURES / f"{name}_{s}.png"
        if p.exists(): d[s] = look.Tex(p, linear=s not in "AE")
    return d


def skin(g, m, pose):
    """Linear blend skinning in glTF space. pose: dict bone -> (position, 3x3 rotation from bind, scale)."""
    names = [b[0] for b in g["bones"]]; bind = np.array([b[2] for b in g["bones"]], f); M = np.tile(np.eye(3, dtype=f), (len(names), 1, 1)); T = np.zeros((len(names), 3), f)
    for i, n in enumerate(names):
        if n in pose: p, R, s = pose[n]; M[i] = np.asarray(R, f) * s; T[i] = np.asarray(p, f) - M[i] @ bind[i]
    J, W = m["J"], m["Wt"][..., None]; V = (np.einsum("nkab,nb->nka", M[J], m["V"]) + T[J]) * W; N = np.einsum("nkab,nb->nka", M[J], m["N"]) * W; Tn = np.einsum("nkab,nb->nka", M[J], m["T"][:, :3]) * W
    u = lambda a: a / np.maximum(np.linalg.norm(a, axis=1, keepdims=True), 1e-9); return V.sum(1).astype(f), u(N.sum(1)), np.concatenate([u(Tn.sum(1)), m["T"][:, 3:]], 1).astype(f)


def objects(model, pose=None, lod=0, textures=None, root=None, only=None, **kw):
    g = glb.read(MODELS / f"{model}.glb"); out = []; tx = textures or tex(model)
    for m in g["meshes"]:
        l = int(m["name"][-1]) if "_LOD" in m["name"] else 0
        if l != lod or (only and m["name"] not in only): continue
        V, N, T = skin(g, m, pose) if pose is not None and "J" in m else (m["V"] + m["at"].astype(f), m["N"], m["T"])
        if root is not None: R, t = np.asarray(root[0], f), np.asarray(root[1], f); V, N, T = V @ R.T + t, N @ R.T, np.concatenate([T[:, :3] @ R.T, T[:, 3:]], 1)
        keep = np.linalg.norm(np.cross(V[m["F"][:, 1]] - V[m["F"][:, 0]], V[m["F"][:, 2]] - V[m["F"][:, 0]]), axis=1) > 1e-12; F = m["F"][keep]
        out.append(look.Obj(V, F, N, uvc=m["UV"][F] * f([1, 1]), T=T[F], tex=tx, **{**TINT.get(model, {}), **kw}))
    return out


def rotation(axis, deg): a = np.asarray(axis, float); a = a / np.linalg.norm(a); t = np.radians(deg); K = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]]); return np.eye(3) + np.sin(t) * K + (1 - np.cos(t)) * K @ K


LIGHTS = dict(day=look.DAY, sea=look.SEA, dark=look.DARK, clay=look.CLAY)
if __name__ == "__main__":
    ap = argparse.ArgumentParser(); ap.add_argument("model"); ap.add_argument("out"); ap.add_argument("light", nargs="?", default="day"); ap.add_argument("--views"); ap.add_argument("--size", default="800x600"); ap.add_argument("--cols", type=int, default=2); ap.add_argument("--jaw", type=float, default=0); ap.add_argument("--lod", type=int, default=0); ap.add_argument("--wet", type=float, default=0); ap.add_argument("--ss", type=float, default=2)
    o = ap.parse_args(); size = tuple(map(int, o.size.split("x"))); g = glb.read(MODELS / f"{o.model}.glb"); pose = {}
    p = {b[0]: b[2] for b in g["bones"]}
    if o.jaw and "jaw" in p: pose = {"jaw": (p["jaw"], rotation([1, 0, 0], o.jaw), 1.0)}
    ob = objects(o.model, pose, o.lod, wet=o.wet); v = VIEWS[o.model]; names = o.views.split(",") if o.views else list(v)[:4]; ims = [look.render(ob, look.camera(*v[k]), size, LIGHTS[o.light], ss=o.ss) for k in names]; look.sheet(ims, o.cols, o.out, names, 92)
