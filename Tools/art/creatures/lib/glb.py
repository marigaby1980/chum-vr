"""Writes (and reads back) the .glb files described in Docs/ASSETS.md."""
import json, struct
from pathlib import Path
import numpy as np
from .mesh import corner_tangents, normals

f = np.float32


def explode(V, F, uvc=None, N=None, T=None, W=None, C=None):
    """Per-corner data to a vertex list: corners that agree on everything are shared."""
    N = normals(V, F) if N is None else N; uvc = np.zeros((len(F), 3, 2), f) if uvc is None else uvc; T = corner_tangents(V, F, N, uvc) if T is None else T
    v = F.ravel(); uv = uvc.reshape(-1, 2); t = T.reshape(-1, 4); key = np.concatenate([v[:, None], np.round(uv * 65536).astype(np.int64), (t[:, 3:] > 0)], 1).astype(np.int64)
    _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); vi = v[first]
    return dict(V=V[vi].astype(f), N=N[vi].astype(f), UV=uv[first].astype(f), T=t[first].astype(f), F=inv.reshape(-1, 3).astype(np.uint32), W=None if W is None else W[vi], C=None if C is None else C[vi], src=vi)


def top4(W):
    """Dense weights to four joints per vertex that sum to one."""
    j = np.argsort(-W, 1)[:, :4]; w = np.take_along_axis(W, j, 1); w[w < 0.004] = 0; w = w / w.sum(1, keepdims=True); j[w == 0] = 0; return j.astype(np.uint8), w.astype(f)


def write(path, meshes, bones=None, nodes=None):
    """meshes: dicts from explode() plus name, material, optional at (translation), parent (node name).
    bones: [(name, parent name or None, position)] parents first. nodes: extra empty nodes [(name, parent, translation)]."""
    buf = bytearray(); views, acc = [], []
    def put(a, comp, typ, target=None, mm=False):
        while len(buf) % 4: buf.append(0)
        d = a.tobytes(); v = dict(buffer=0, byteOffset=len(buf), byteLength=len(d)); buf.extend(d)
        if target: v["target"] = target
        views.append(v); x = dict(bufferView=len(views) - 1, componentType=comp, count=len(a), type=typ)
        if mm: x["min"], x["max"] = a.min(0).astype(float).tolist(), a.max(0).astype(float).tolist()
        acc.append(x); return len(acc) - 1
    N, roots, mats, gm = [], [], [], []; index = {}
    def node(name, parent, **kw):
        N.append(dict(name=name, **kw)); i = len(N) - 1; index[name] = i
        if parent is None: roots.append(i)
        else: N[index[parent]].setdefault("children", []).append(i)
        return i
    skins = []
    if bones:
        pos = {n: np.asarray(p, float) for n, _, p in bones}; J = [node(n, par, translation=(pos[n] - (pos[par] if par else 0)).tolist()) for n, par, _ in bones]
        ib = np.tile(np.eye(4, dtype=f), (len(bones), 1, 1)); ib[:, 3, :3] = -np.array([p for _, _, p in bones], f); skins = [dict(joints=J, inverseBindMatrices=put(ib.reshape(-1, 16), 5126, "MAT4"), skeleton=J[0])]
    for n, par, t in nodes or []: node(n, par, translation=list(map(float, t)))
    for m in meshes:
        if m["material"] not in mats: mats.append(m["material"])
        at = dict(POSITION=put(m["V"], 5126, "VEC3", 34962, True), NORMAL=put(m["N"], 5126, "VEC3", 34962), TEXCOORD_0=put(m["UV"], 5126, "VEC2", 34962), TANGENT=put(m["T"], 5126, "VEC4", 34962))
        if m.get("C") is not None: at["COLOR_0"] = put(m["C"].astype(f), 5126, "VEC4", 34962)
        if m.get("W") is not None: j, w = top4(m["W"]); at["JOINTS_0"] = put(j, 5121, "VEC4", 34962); at["WEIGHTS_0"] = put(w, 5126, "VEC4", 34962)
        big = len(m["V"]) > 65535; gm.append(dict(name=m["name"], primitives=[dict(attributes=at, indices=put(m["F"].ravel().astype(np.uint32 if big else np.uint16), 5125 if big else 5123, "SCALAR", 34963), material=mats.index(m["material"]), mode=4)]))
        kw = dict(mesh=len(gm) - 1)
        if m.get("W") is not None: kw["skin"] = 0
        if m.get("at") is not None: kw["translation"] = list(map(float, m["at"]))
        node(m["name"], m.get("parent"), **kw)
    while len(buf) % 4: buf.append(0)
    G = dict(asset=dict(version="2.0", generator="CHUM Tools/art/creatures"), scene=0, scenes=[dict(nodes=roots)], nodes=N, meshes=gm, materials=[dict(name=k, pbrMetallicRoughness=dict(metallicFactor=0, roughnessFactor=0.6)) for k in mats], buffers=[dict(byteLength=len(buf))], bufferViews=views, accessors=acc)
    if skins: G["skins"] = skins
    j = json.dumps(G, separators=(",", ":")).encode(); j += b" " * (-len(j) % 4); path = Path(path); path.parent.mkdir(parents=True, exist_ok=True)
    data = struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(j) + 8 + len(buf)) + struct.pack("<II", len(j), 0x4E4F534A) + j + struct.pack("<II", len(buf), 0x004E4942) + bytes(buf)
    tmp = path.with_suffix(".tmp"); tmp.write_bytes(data); tmp.replace(path) # others may be reading


def read(path):
    """Back into numpy: {'bones': [...], 'meshes': [...], 'nodes': [...]}, glTF space."""
    d = Path(path).read_bytes(); n = struct.unpack_from("<I", d, 12)[0]; G = json.loads(d[20:20 + n]); B = d[28 + n:]; ct = {5126: (f, 4), 5121: (np.uint8, 1), 5123: (np.uint16, 2), 5125: (np.uint32, 4)}; w = dict(SCALAR=1, VEC2=2, VEC3=3, VEC4=4, MAT4=16)
    def get(i): a = G["accessors"][i]; v = G["bufferViews"][a["bufferView"]]; t, _ = ct[a["componentType"]]; k = w[a["type"]]; return np.frombuffer(B, t, a["count"] * k, v.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(a["count"], k)
    par = {c: i for i, q in enumerate(G["nodes"]) for c in q.get("children", [])}
    out = dict(nodes=G["nodes"], meshes=[], bones=[], gltf=G); pos = {}
    def wp(i):
        if i not in pos: pos[i] = np.array(G["nodes"][i].get("translation", [0, 0, 0]), float) + (wp(par[i]) if i in par else 0)
        return pos[i]
    if G.get("skins"):
        js = G["skins"][0]["joints"]; out["bones"] = [(G["nodes"][j]["name"], G["nodes"][par[j]]["name"] if j in par else None, wp(j)) for j in js]
    for i, q in enumerate(G["nodes"]):
        if "mesh" not in q: continue
        p = G["meshes"][q["mesh"]]["primitives"][0]; a = p["attributes"]; m = dict(name=q["name"], at=wp(i), material=G["materials"][p["material"]]["name"], V=get(a["POSITION"]), N=get(a["NORMAL"]), UV=get(a["TEXCOORD_0"]), T=get(a["TANGENT"]) if "TANGENT" in a else None, F=get(p["indices"]).reshape(-1, 3).astype(np.int32))
        if "JOINTS_0" in a: m["J"], m["Wt"] = get(a["JOINTS_0"]), get(a["WEIGHTS_0"])
        out["meshes"].append(m)
    return out
