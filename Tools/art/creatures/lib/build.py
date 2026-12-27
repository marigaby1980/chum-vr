"""Puts a creature together: parts with weights, charts packed into one texture, baking, LODs, the .glb."""
from pathlib import Path
import numpy as np
from . import glb, mesh, uv
from .bake import Bake
from .native import decimate_uv

f = np.float32
ROOT = Path(__file__).resolve().parents[4]
MODELS = ROOT / "Assets/Chum/Resources/Chum/Models"
TEXTURES = ROOT / "Assets/Chum/Resources/Chum/Textures/Creatures"


def chain(s, joints, names, all_names, soft=1.0):
    """Weights along a chain of bones. s: position of each vertex along the chain; joints: where each bone starts, in the same
    measure and increasing. Each bone rules the stretch up to the next joint and hands over smoothly."""
    s = np.asarray(s, float); j = np.asarray(joints, float); end = j[-1] + (j[-1] - j[-2]); c = (j + np.append(j[1:], end)) / 2; W = np.zeros((len(s), len(all_names)), f)
    k = np.clip(np.searchsorted(c, s) - 1, 0, len(c) - 2); t = np.clip((s - c[k]) / (c[k + 1] - c[k]), 0, 1); t = np.clip((t - 0.5) / soft + 0.5, 0, 1); t = t * t * (3 - 2 * t); ix = np.array([all_names.index(n) for n in names]); r = np.arange(len(s))
    W[r, ix[k]] += 1 - t; W[r, ix[k + 1]] += t; return W


def rigid(n, name, all_names): W = np.zeros((n, len(all_names)), f); W[:, all_names.index(name)] = 1; return W


class Part:
    """One piece of the low-poly model.
    uv: per corner in metres, or None to cut and flatten automatically. charts: patch id per face (uv given) or labels to cut by.
    copies: further placements [(V, W, mirrored[, normals])] that reuse this part's texture. hi: sculpt meshes that bake onto it."""
    def __init__(self, name, V, F, W, uv=None, charts=None, density=1.0, cage=0.02, hi=None, mirror=False, copies=(), lod=1.0, sees=(), ao_dist=None, importance=None, chart_min=0.02):
        self.name, self.V, self.F, self.W = name, np.asarray(V, f), np.asarray(F, np.int32), np.asarray(W, f); self.uv, self.charts, self.density, self.cage, self.hi, self.mirror = uv, charts, density, cage, hi, mirror
        self.copies, self.lod, self.sees, self.ao_dist, self.importance, self.chart_min = list(copies), lod, sees, ao_dist, importance, chart_min
        self.key = None                       # parts with the same key see the same sculpts (None = the part's name)
        self.node, self.template = None, False # node: mesh node this part goes to (None = the model's own name)
        self.posed = None                     # vertices as stored in the file, when the sculpt was baked in another pose


class Named(dict):
    """Texels per part name. A part that is not in this model simply has none, so a painter also works on a piece of its animal."""
    def __init__(self, n): super().__init__(); self.n = n
    def __missing__(self, k): return np.zeros(self.n, bool)


class Model:
    def __init__(self, name, material, bones):
        self.name, self.material, self.bones, self.parts, self.mask = name, material, bones, [], None; self.names = [b[0] for b in bones]
        self.swap = [self.names.index(n[:-2] + {"_l": "_r", "_r": "_l"}[n[-2:]]) if n[-2:] in ("_l", "_r") else (self.names.index({"l": "r", "r": "l"}[n[-2]].join([n[:-2], n[-1]])) if n[-3:-1] in ("_l", "_r") else i) for i, n in enumerate(self.names)]

    def add(self, *a, **k): p = Part(*a, **k); self.parts.append(p); return p
    def pos(self, bone): return np.array(self.bones[self.names.index(bone)][2], f)

    def charts(self, log=print, res=512, margin=2):
        U, C, D, base = [], [], {}, 0
        for p in self.parts:
            if p.uv is None: p.charts = uv.segment(p.V, p.F, p.charts if p.charts is not None else np.concatenate([mesh.face_normals(p.V, p.F)] * 2, 1)[:, :3].argmax(1), p.chart_min); p.uv = uv.unwrap(p.V, p.F, p.charts)
            elif p.charts is None: p.charts = np.zeros(len(p.F), int)
            c = np.unique(p.charts, return_inverse=True)[1].ravel() + base; base = c.max() + 1; U.append(p.uv); C.append(c); D.update({i: p.density for i in np.unique(c)})
        q, s = uv.pack(np.concatenate(U), np.concatenate(C), D, res, margin); o = 0
        for p in self.parts: p.uvc = q[o:o + len(p.F)]; o += len(p.F)
        self.texels = s; log(f"{self.name}: {base} charts, {s * 2048:.0f} texels/m at 2048"); return self

    def low(self):
        """The mesh that gets baked: every part once."""
        V, F, G, A, D, C, U, o = [], [], [], [], [], [], [], 0; keys = list(dict.fromkeys(p.key or p.name for p in self.parts)); bit = {k: 1 << (i % 31) for i, k in enumerate(keys)}
        for p in self.parts:
            V.append(p.V); F.append(p.F + o); o += len(p.V); m = bit[p.key or p.name]; G.append(np.full(len(p.F), m))
            for s in p.sees: m |= bit.get(s, 0)
            A.append(np.full(len(p.F), m)); D.append(np.full(len(p.F), p.ao_dist or 0)); C.append(np.broadcast_to(np.asarray(p.cage, f), len(p.V))); U.append(p.uvc)
        return dict(V=np.concatenate(V), F=np.concatenate(F), uvc=np.concatenate(U), group=np.concatenate(G), ao_mask=np.concatenate(A), ao_part=np.concatenate(D), cage=np.concatenate(C)), bit

    def bake(self, res, ao_dist, samples=4, ao_rays=48, log=print):
        low, bit = self.low(); low["ao_dist"] = np.where(low["ao_part"] > 0, low["ao_part"], ao_dist); keys = {}; his, seen = [], set()
        for p in self.parts: # pieces cut from the same part share its sculpt
            for h in p.hi or [dict(V=p.V, F=p.F)]:
                if (id(h), p.key or p.name) not in seen or not p.hi: seen.add((id(h), p.key or p.name)); his.append((bit[p.key or p.name], h))
        for _, h in his:
            for k, a in (h.get("attr") or {}).items(): keys[k] = 1 if np.ndim(a) == 1 else np.shape(a)[1]
        V, F, N, G, o = [], [], [], [], 0; At = {k: [] for k in keys}
        for g, h in his:
            n = len(h["V"]); V.append(h["V"]); F.append(h["F"] + o); o += n; N.append(h["N"] if "N" in h else mesh.fast_normals(h["V"], h["F"])); G.append(np.full(len(h["F"]), g)); at = h.get("attr") or {}
            for k, w in keys.items(): At[k].append(np.asarray(at[k], f).reshape(n, w) if k in at else np.zeros((n, w), f))
        high = dict(V=np.concatenate(V), F=np.concatenate(F), N=np.concatenate(N), group=np.concatenate(G), attr={k: (np.concatenate(v)[:, 0] if keys[k] == 1 else np.concatenate(v)) for k, v in At.items()})
        b = Bake(low, high, res, samples, ao_rays, ao_dist, log=log); fb = np.cumsum([0] + [len(p.F) for p in self.parts]); b.part = np.searchsorted(fb, b.face, side="right") - 1; b.is_part = Named(len(b.idx)); self.high = high
        for i, p in enumerate(self.parts): b.is_part[p.name] = b.is_part[p.name] | (b.part == i)
        return b

    def _placed(self, lod, node=None):
        out = []
        for p in self.parts:
            if p.node != node: continue
            Fp, U = p.F, p.uvc
            if lod and p.lod <= 0: continue
            if lod and p.lod < 1: Fp, U = decimate_uv(p.V, p.F, p.uvc, max(4, int(len(p.F) * p.lod)), p.importance)
            if not p.template: v = p.V if p.posed is None else np.asarray(p.posed, f); out.append((v, Fp, U, p.W, v, p.F)) # templates only lend their texture to the copies
            for V, W, flip, *given in list(p.copies) + ([(p.V * f([-1, 1, 1]), p.W[:, self.swap], True)] if p.mirror else []):
                if p.mirror and flip == "both": continue
                Fq, Uq, Fn = (Fp[:, ::-1], U[:, ::-1], p.F[:, ::-1]) if flip else (Fp, U, p.F); out.append((np.asarray(V, f), Fq, Uq, W, given[0], None) if given else (np.asarray(V, f), Fq, Uq, W, np.asarray(V, f), Fn)) # given normals keep copies that touch free of a seam
        return out

    def vertex_mask(self, albedo):
        """COLOR_0 = (1, 1, 1, fur mask), read back from the painted picture, for shaders that cannot afford the texture's alpha."""
        from PIL import Image
        self.mask = np.asarray(Image.open(albedo), f)[..., 3] / 255

    def assemble(self, lod=0, node=None):
        V, F, U, W, N, o = [], [], [], [], [], 0
        for v, t, u, w, vn, fn in self._placed(lod, node): V.append(v); F.append(t + o); U.append(u); W.append(w); N.append(vn if fn is None else mesh.normals(vn, fn)); o += len(v)
        return dict(V=np.concatenate(V), F=np.concatenate(F), uvc=np.concatenate(U), W=np.concatenate(W), N=np.concatenate(N))

    def write(self, lods=1, log=print, extra=()):
        ms = []
        for node in dict.fromkeys([None] + [p.node for p in self.parts]):
            for l in range(lods):
                a = self.assemble(l, node); m = glb.explode(a["V"], a["F"], a["uvc"], a["N"], None, a["W"]); m.update(name=(node or self.name) + (f"_LOD{l}" if l else ""), material=self.material)
                if self.mask is not None: h, w = self.mask.shape; q = self.mask[np.clip((m["UV"][:, 1] * h).astype(int), 0, h - 1), np.clip((m["UV"][:, 0] * w).astype(int), 0, w - 1)]; m["C"] = np.concatenate([np.ones((len(q), 3), f), q[:, None]], 1).astype(f)
                ms.append(m); log(f"  {m['name']}: {len(m['F'])} triangles, {len(m['V'])} vertices")
        glb.write(MODELS / f"{self.name}.glb", ms + list(extra), self.bones)
