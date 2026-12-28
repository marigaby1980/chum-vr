"""GORE: what flies off, what stays behind on the ape, and what a carcass looks like when there is nothing left to cut. One atlas.

Pieces of an animal are cut out of its finished low mesh and baked from the same sculpt, so the arm that lands on the deck is the arm
you just lost, down to the scars. Only the torn ends are made here. Meat, organs and loose bones are sculpted from nothing.

    python3 gore.py [size]           every model, and gore_atlas_{A,N,M}
    python3 gore.py sheet <out.jpg>  contact sheet
"""
import copy
import sys
import time
import numpy as np
from scipy.interpolate import CubicSpline, PchipInterpolator
import ape
import hookmaw
import insides
import ripjaw
from lib import bake as bk, glb, mesh, parts, sdf
from lib.bake import blend_normals, lerp, smoothstep, srgb
from lib.build import MODELS, TEXTURES, Model, rigid
from lib.detail import displace, warts
from lib.mesh import unit
from lib.native import BVH, decimate, fbm, worley
from lib.paint import blood, mottle, over, ramp
from lib.sdf import box, ell, loft, rot, tube

f, TAU = np.float32, 2 * np.pi
V3 = lambda *a: np.array(a, float)
X, Y, Z = np.eye(3)

# How much of the picture each piece gets. Real size would give it all to the Hookmaw's fin.
SHARE = dict(gib_ape_head=9, gib_ape_arm=8, gib_ape_hand=5, gib_ape_leg=5, gib_ape_foot=3.5, gib_ape_torso=9, gib_ape_pelvis=7, gib_ape_upper=12, gib_ape_lower=8, gib_ape_left=16, gib_ape_fullarm_l=6.8, gib_ape_tornarm_l=3.2, gib_ape_fullleg_l=4.6, gib_ape_tornleg_l=2.4, stump_neck=1.6, stump_arm_l=1.4, stump_leg_l=1.4, stump_torso=2.4, gib_ripjaw_head=11, gib_ripjaw_tail=6,
             gib_ripjaw_fin=2.5, gib_monster_fin=5, gib_monster_tooth=1.8, gib_meat_a=2, gib_meat_b=1.6, gib_meat_c=2.2, gib_meat_d=1.4, gib_bone_a=1.5, gib_bone_b=1.2, gib_rib=1.1, gib_skull_shard=1.3, gib_heart=1.8, gib_eye=1.1,
             gib_liver=1.8, gib_fur_scrap=1.8, bonevert=1.6, boneriblong=2, meatrag=1, boneskull=4)
CUTS = {} # group name -> [(piece, centre, normal, radius, mirrored)] of every torn end, so that the skin round it can be soaked


# ---------------------------------------------------------------- cutting
def cut(V, F, U, C, W, K, o, n):
    """Throw away what lies on the side of the plane the normal points to. Also returns the points of the open edge."""
    d = (V - np.asarray(o, f)) @ unit(np.asarray(n, float)).astype(f); inn = d <= 0; V, W, K = list(V), list(W), list(K); new = {}; T, Q, R = [], [], []
    def mid(i, j):
        i, j = min(i, j), max(i, j)
        if (i, j) not in new: t = d[i] / (d[i] - d[j]); new[i, j] = len(V); V.append(V[i] + (V[j] - V[i]) * t); W.append(W[i] + (W[j] - W[i]) * t); K.append(K[i] + (K[j] - K[i]) * t)
        return new[i, j]
    for t, u, c in zip(F, U, C):
        s = inn[t]
        if s.all(): T.append(t); Q.append(u); R.append(c); continue
        if not s.any(): continue
        P, q = [], []
        for a in range(3):
            b = (a + 1) % 3; i, j = int(t[a]), int(t[b])
            if s[a]: P.append(i); q.append(u[a])
            if s[a] != s[b]: P.append(mid(i, j)); q.append(u[a] + (u[b] - u[a]) * (d[i] / (d[i] - d[j])))
        for k in range(1, len(P) - 1): T.append([P[0], P[k], P[k + 1]]); Q.append([q[0], q[k], q[k + 1]]); R.append(c)
    return np.array(V, f), np.array(T, np.int32).reshape(-1, 3), np.array(Q, f).reshape(-1, 3, 2), np.array(R, int), np.array(W, f), np.array(K, f), np.array([V[i] for i in new.values()]).reshape(-1, 3)


def take(G, src, names, node, planes=(), mirror=None, grow=None, bone=None):
    """Parts of a finished animal for one piece, cut along planes (point, normal). Returns the open edge of every plane.
    grow: metres the skin is lifted at the last cut, for the stumps that sit over the ape's own collapsing limb."""
    loops = [[] for _ in planes]
    for p in src.parts:
        if p.name not in names: continue
        q = copy.copy(p); q.node, q.importance, q.key = node, None, p.name; q.mirror = p.mirror if mirror is None else mirror; G.parts.append(q)
        if p.template or p.copies: continue
        m = (p.V, p.F, p.uv, p.charts, p.W, np.broadcast_to(np.asarray(p.cage, f), len(p.V)))
        for i, (o, n) in enumerate(planes): *m, L = cut(*m, o, n); loops[i].append(L)
        V, F, U, C, W, K = m; V, F, W, K = mesh.compact(V, F, W, K)
        if grow: V = V + mesh.normals(V, F) * (grow * np.clip(-((V - planes[0][0]) @ planes[0][1]) / .02, .15, 1))[:, None]
        q.V, q.F, q.uv, q.charts, q.W, q.cage = V.astype(f), F, U, C, W if bone is None else rigid(len(V), bone, G.names), K + (grow or 0)
        if not len(F): G.parts.pop()
    return [np.concatenate(L) for L in loops]


# ---------------------------------------------------------------- surfaces that exist coarse and fine
def shell(S, na, v, uv=None):
    """Grid over S(angle, v), closed round the angle. uv(angle, v, k): where it lies in the picture, in metres, for the band after row k."""
    a = np.arange(na) * TAU / na; A, B = np.tile(a, len(v)), np.repeat(v, na); V = S(A, B).astype(f); i = np.arange(na); j = (i + 1) % na; F, U = [], []
    for k in range(len(v) - 1):
        p, q = k * na, k * na + na; F += [np.stack([p + i, p + j, q + j], 1), np.stack([p + i, q + j, q + i], 1)]
        if uv: b = a + TAU / na; s, t = np.full(na, v[k]), np.full(na, v[k + 1]); U += [np.stack([uv(a, s, k), uv(b, s, k), uv(b, t, k)], 1), np.stack([uv(a, s, k), uv(b, t, k), uv(a, t, k)], 1)]
    return V, np.concatenate(F).astype(np.int32), np.concatenate(U).astype(f) if uv else None, A, B


def periodic(r): return CubicSpline(np.linspace(0, TAU, len(r) + 1), np.append(r, r[0]), bc_type="periodic")
def weights(W, V, G): return W(V) if callable(W) else rigid(len(V), W, G.names)


def fibres(V, axis, cell, seed):
    """Muscle bundles that run along an axis: how far inside its bundle a point is (0 = the white seam), and the bundle's number."""
    q = V / cell; q = q - np.outer(q @ axis, axis) * .88; a, b, i = worley(q.astype(f), 1, .9, seed); return smoothstep(0, .35, b - a), i


def outline(L, n):
    """The open edge of a cut as centre, two axes in its plane and the radius over the angle."""
    n = unit(np.asarray(n, float)); e = unit(np.cross(Y if abs(n[1]) < .9 else Z, n)); g = np.cross(n, e); c = (L.min(0) + L.max(0)) / 2; x, y = (L - c) @ e, (L - c) @ g; a = np.arctan2(y, x); o = np.argsort(a); r = np.interp(np.arange(24) * TAU / 24, a[o], np.hypot(x, y)[o], period=TAU); return c, e, g, periodic(r)


def outer(L, n, bins=30, c=None):
    """Like outline, but of a cut with holes in it (a head has a mouth): the farthest edge in every direction, seen from c."""
    n = unit(np.asarray(n, float)); e = unit(np.cross(Y if abs(n[1]) < .9 else Z, n)); g = np.cross(n, e); c = (L.min(0) + L.max(0)) / 2 if c is None else np.asarray(c, float); x, y = (L - c) @ e, (L - c) @ g
    a, d = np.arctan2(y, x) % TAU, np.hypot(x, y); k = (a / TAU * bins).astype(int) % bins; far = np.zeros(bins); np.maximum.at(far, k, d); at = (np.arange(bins) + .5) * TAU / bins; full = far > 0
    k = max(24, bins); r = np.interp(np.arange(k) * TAU / k, at[full], far[full], period=TAU); return c, e, g, periodic(r)


def coil(G, node, key, P, seed, r=.0125, tone=2, bone="spine"):
    """A loop of gut hanging out of an opening."""
    q = np.linspace(0, 1, 13); w = 1 + .07 * np.sin(q * 23 + seed); w[-1] = .12; limb(G, "organ", node, key, P, [(s, r * k, 0, 0) for s, k in zip(q, w)], 7, bone, seed, tone=tone, density=.8)


# A half body is a trunk, and arms and legs that hang from it by the shoulder and the hip: each is a model of its own, stored about the joint it turns on,
# the way it stood in the whole ape. Elbows and knees bend in the shader (ChumBend). Every piece of the right side is a mirror image. HalfBody.cs has the same numbers.
ABOUT = dict(gib_ape_upper=V3(0, .400, 0), gib_ape_lower=V3(0, .225, 0), gib_ape_left=V3(.070, .400, 0), gib_ape_fullarm_l=ape.SH, gib_ape_tornarm_l=ape.SH, gib_ape_fullleg_l=ape.B["thigh_l"], gib_ape_tornleg_l=ape.B["thigh_l"])
MIRRORED = {k: k[:-2] + "_r" for k in ABOUT if k.endswith("_l")}; MIRRORED["gib_ape_left"] = "gib_ape_right"


def oval(c, n, rx, ry): n = unit(np.asarray(n, float)); e = unit(np.cross(Y if abs(n[1]) < .9 else Z, n)); a = np.arange(24) * TAU / 24; return np.asarray(c, float), e, np.cross(n, e), periodic(1 / np.hypot(np.cos(a) / rx, np.sin(a) / ry))


# v, share of the radius, height in radii, how much of the raggedness: skin outside, lip, fat, muscle, middle
ROWS = np.array([(0, 1.0, -.30, 0), (.10, 1.08, -.03, .5), (.20, 1.10, .13, 1), (.30, .93, .02, .3), (.50, .74, .17, 0), (.78, .40, .25, 0), (1, .05, .12, 0)])


def torn(G, node, key, o, W, sides=12, seed=0, depth=1.0, base=None, lift=.0012, density=1.0, ribs=None, mirror=False, lod=.6):
    """A torn end: skin peeled back over the edge, a rim of fat, muscle in bundles round the bone, a few open vessels."""
    c, e, g, rad = o; n = np.cross(e, g); r = np.random.default_rng(seed + 900); R = float(rad(np.linspace(0, TAU, 60)).mean()); rag = periodic(r.uniform(0, 1, sides) ** 1.4); wid, hgt, wild = (PchipInterpolator(ROWS[:, 0], ROWS[:, i]) for i in (1, 2, 3)); base = base or (lambda x, y: c + x[:, None] * e + y[:, None] * g)
    def S(a, v): k = wild(v) * (rag(a) - .35); q = rad(a) * wid(v) * (1 + .12 * k) + lift; return base(q * np.cos(a), q * np.sin(a)) + n * ((hgt(v) + .45 * k) * R * depth)[:, None]
    v = ROWS[:, 0]; ds = np.hypot(np.diff(ROWS[:, 1]), np.diff(ROWS[:, 2]) * depth) * R; arc = np.append(np.cumsum(ds[::-1])[::-1], 0) + ROWS[-1, 1] * R; uv = lambda a, t, _: np.stack([np.cos(a), np.sin(a)], 1) * np.interp(t, v, arc)[:, None]
    V, F, U, _, _ = shell(S, sides, v, uv); H, Q, _, _, t = shell(S, 200, np.linspace(0, 1, 120)); t = t.astype(f)
    if (np.cross(H[Q[:, 1]] - H[Q[:, 0]], H[Q[:, 2]] - H[Q[:, 0]]) @ n)[-6000:].mean() < 0: F, U, Q = F[:, ::-1], U[:, ::-1], Q[:, ::-1]
    x, y = (H - c) @ e, (H - c) @ g; cell = max(R * .19, .0065); bun, idn = fibres(H, n, cell, seed); mus = smoothstep(.38, .50, t); fat = smoothstep(.22, .30, t) * smoothstep(.48, .38, t); fa, fb, _ = worley(H, 2.2 / cell, 1, seed + 3); hole = np.zeros(len(H), f)
    for k in range(4): a, q = r.uniform(0, TAU), rad(0) * r.uniform(.42, .66); hole = np.maximum(hole, smoothstep(R * .10, R * .055, np.hypot(x - q * np.cos(a), y - q * np.sin(a))))
    h = mus * cell * (.42 * bun - .10) + fat * cell * .22 * smoothstep(0, .3 * cell, fb - fa) + R * .030 * fbm(H, 2.5 / R, 3, seed + 4) + R * .012 * fbm(H, 11 / R, 3, seed + 5) - R * .16 * hole * mus; at = dict()
    if ribs is not None: # curved bars under the torn chest, relief only
        d = np.min([np.abs(y - q - .55 * x * x / R) for q in ribs], 0); b = smoothstep(.0085, .0045, d) * smoothstep(.40, .52, t) * smoothstep(.006, .016, np.abs(x)); h = h * (1 - b) + .0085 * np.sqrt(np.clip(b, 0, 1)); at["bone"] = np.stack([b * .9, 0 * b], 1)
    at["cut"] = np.stack([t, idn, bun, hole * mus], 1); at["mine"] = np.ones(len(H), f); CUTS.setdefault(G.name, []).append((node, c, n, R, mirror))
    p = G.add("cap", V, F, weights(W, V, G), U, density=density, cage=R * .16 + .001, hi=[dict(V=displace(H, Q, h), F=Q, attr=at)], mirror=mirror, lod=lod, sees=("bone" + key, "meat" + key, "organ" + key), ao_dist=R * .9); p.node, p.key = node, "cap" + key; return c, e, g, n, R


# Over the edge of a wide tear: what the painter goes by, how far in from the outline and how far out of it in metres, share of a tongue's length and of its lean.
RIM = np.array([(0, 0, -.0140, 0, 0), (.05, 0, -.0030, .04, 0), (.10, 0, 0, .55, .35), (.16, .0015, 0, 1, 1), (.24, .0060, -.0010, .52, .35), (.33, .0095, -.0030, .04, 0)])


def rip(G, node, key, o, W, inside, skin, sides=30, seed=0, tongues=(.008, .055), lean=.35, thick=1.0, deep=0.0, density=1.5, wide=None, lod=.6):
    """A wide tear through the trunk: hide and flesh in tongues of every length round the edge, and everything that was in there laid open.
    o: the outline from outer(). inside: 0 lengthwise, 1 the upper half's hollow, 2 the lower half's. skin: (V, F) of the hide it starts on. wide: radius of what it soaks."""
    c, e, g, rad = o; n = np.cross(e, g); r = np.random.default_rng(seed + 900); th = np.linspace(0, TAU, 1441); ring = rad(th)[:, None] * np.stack([np.cos(th), np.sin(th)], 1); run = np.append(0, np.cumsum(np.hypot(*np.diff(ring, axis=0).T))); R = float(rad(th).mean())
    turn = lambda a: np.interp((np.asarray(a, float) % TAU) / TAU * run[-1], run, th); cols = np.arange(sides) * TAU / sides   # even steps along the outline, whatever its shape
    # strips of three to six columns, each with a length, a lean and a ragged end of its own, and a slit between it and the next
    ln, le, k = np.zeros(sides), np.zeros(sides), 0
    while k < sides:
        w = min(r.integers(3, 7), sides - k); far = r.uniform(0, 1) ** 1.5; ln[k:k + w] = tongues[0] + (tongues[1] - tongues[0]) * far * r.uniform(.62, 1.08, w); ln[k] = tongues[0] * r.uniform(.2, .9); le[k:k + w] = lean * r.uniform(-.15, 1.1) + r.uniform(-.06, .06, w); k += w
    tongue, tilt = (lambda a: np.interp(a, cols, ln, period=TAU)), (lambda a: np.interp(a, cols, le, period=TAU)); hug = BVH(*(np.ascontiguousarray(q) for q in skin)); sN = mesh.normals(*skin)
    look = (insides.middle, lambda P: insides.waist(P, True), lambda P: insides.waist(P, False))[inside]; ins = [q * k for q, k in zip(RIM[:, 1:3].T, (thick, 1))]
    def rim(a, t):
        q = turn(a); d = np.cos(q)[:, None] * e + np.sin(q)[:, None] * g; m = lambda i: np.interp(t, RIM[:, 0], RIM[:, i]); out = rad(q) - m(1) * thick + m(4) * tilt(a) * tongue(a); P = c + d * out[:, None] + n * (m(2) + m(3) * tongue(a))[:, None]
        k, bb, _ = hug.nearest(P.astype(f), .2, -1); b3 = np.concatenate([1 - bb.sum(1, keepdims=True), bb], 1); on = (skin[0][skin[1][k]] * b3[..., None]).sum(1); up = unit((sN[skin[1][k]] * b3[..., None]).sum(1)); w = smoothstep(.055, .020, t)[:, None]; return P + (on + up * np.interp(t, [0, .02, .05], [-.0018, .0002, .0012])[:, None] - P) * w
    def floor(P):
        """Height of the opened inside over the plane of the cut, how far in from the edge that is, and its regions."""
        x, y = (P - c) @ e, (P - c) @ g; din = np.maximum(rad(np.arctan2(y, x) % TAU) - np.hypot(x, y), 0); k = look(P.astype(f)); see = smoothstep(.0125 * thick, .0165 * thick, din); return -.0030 - deep * smoothstep(.010 * thick, .046, din) + .0022 * smoothstep(.009 * thick, .014 * thick, din) + k.h * see, din, see
    rows = np.append(RIM[:, 0], [.44, .56, .70, .84, 1.0]); flat = len(RIM) - 1; arc = np.append(0, np.cumsum(np.hypot(np.diff(RIM[:, 1] * thick), np.diff(RIM[:, 2] + RIM[:, 3] * ln.mean())))); shrink = lambda t: np.interp(t, [.33, .44, 1], [.0095 * thick, .022 * thick, 0])
    def place(a, t): q = turn(a); far = rad(q); d = np.where(t <= .44, shrink(t), .022 * thick + (far * .97 - .022 * thick) * np.clip((t - .44) / .56, 0, 1)); return c + (np.cos(q)[:, None] * e + np.sin(q)[:, None] * g) * (far - d)[:, None]
    def S(a, t):
        P = place(a, t); j = np.random.default_rng(3); h = np.mean([floor(P + (e * u + g * v) * .0065)[0] for u, v in j.normal(size=(10, 2)) * .6], 0); return np.where((t <= .33)[:, None], rim(a, np.minimum(t, .33)), P + n * h[:, None])
    def uv(a, t, k):
        if k < flat: return np.stack([a / TAU * run[-1], np.interp(t, RIM[:, 0], arc)], 1)
        P = place(a, t); return np.stack([(P - c) @ e + 3, (P - c) @ g], 1)
    V, F, U, _, _ = shell(S, sides, rows, uv); ch = np.repeat(np.arange(len(rows) - 1) >= flat, 2 * sides).astype(int)
    # the sculpt: the rim as a band, the rest as a level sheet pushed in and out
    H, Q, _, _, t = shell(rim, 420, np.linspace(0, .33, 56)); cell = .0095; bun, idn = fibres(H, n if inside else unit(V3(0, 1, .12)), cell, seed); h = .0010 * fbm(H, 60, 3, seed + 4) + .0006 * fbm(H, 240, 3, seed + 5) * smoothstep(.12, .2, t); raw = smoothstep(.135, .165, t).astype(f); h = h * raw; band = dict(cut=np.stack([t.astype(f), idn, bun, 0 * bun], 1), sec=np.zeros((len(H), 3), f), mine=raw, under=1 - raw)
    hair = lambda V, F: ape.locks(V, F, lambda P, N: (t[F].mean(1) < .145).astype(float), lambda P, N: np.where((P[:, 1] > .46)[:, None], ape.head_flow(P, N), ape.torso_flow(P, N)), int(run[-1] * 1100), (.018, .034), (.0052, .0084), lift=(.0010, .0042), seed=seed + 7)
    step = .0013; lo, hi = ring.min(0), ring.max(0); nu, nv = (np.ceil((hi - lo) / step).astype(int) + 1); gv, gu = np.meshgrid(np.arange(nv) * step + lo[1], np.arange(nu) * step + lo[0], indexing="ij"); P = c + gu.ravel()[:, None] * e + gv.ravel()[:, None] * g; T = mesh.grid(nu, nv, False)
    x, y = gu.ravel(), gv.ravel(); keep = rad(np.arctan2(y, x) % TAU) - np.hypot(x, y) > .0080 * thick; P, T = mesh.compact(P, T[keep[T].all(1)]); z, din, see = floor(P); bun2, idn2 = fibres(P, n if inside else unit(V3(0, 1, .12)), .0068 if inside else cell, seed); t2 = np.interp(din, np.array([.0080, .0110, .0145, .0200, .060]) * thick, [.31, .37, .45, .52, .66])
    z = z + (cell * (.30 * bun2 - .10) + .0012 * fbm(P, 90, 3, seed + 6)) * smoothstep(.40, .50, t2) * (1 - see); P = P + n * z[:, None]; sec = np.zeros((len(P), 3), f); sec[:, inside] = see; sheet_ = dict(cut=np.stack([t2.astype(f), idn2, .5 + .5 * bun2, 0 * bun2], 1), sec=sec, mine=np.ones(len(P), f))
    if (mesh.face_normals(P.astype(f), T) @ n).mean() < 0: T = T[:, ::-1]
    if (mesh.face_normals(V, F)[ch > 0] @ n).mean() < 0: F, U, Q = F[:, ::-1], U[:, ::-1], Q[:, ::-1]
    CUTS.setdefault(G.name, []).append((node, c, n, wide or R, False))
    p = G.add("rip", V, F, weights(W, V, G), U, ch, density=density, cage=.0125, hi=[dict(V=displace(H, Q, h), F=Q, attr=band), hair(H.astype(f), Q), dict(V=P.astype(f), F=T, attr=sheet_)], lod=lod, sees=("bone" + key, "meat" + key, "organ" + key), ao_dist=.035); p.node, p.key = node, "rip" + key; return c, e, g, n, R


def joint(G, node, L, c, n, W, locks_, grow=1.035, sides=12):
    """The root of a limb: a furry ball about the joint c, so that it can turn there and no gap shows. L: the open edge, n: away from the limb."""
    c = np.asarray(c, float); c0, e, g, rad = outline(L, n); n = np.cross(e, g); R = float(np.percentile(rad(np.linspace(0, TAU, 60)), 80)); off = c0 - c
    def S(a, v): u = np.maximum(v, 0) * np.pi / 2; q = (rad(a) + (R - rad(a)) * smoothstep(0, .5, v)) * grow * (1 + .7 * np.minimum(v + .12, 0)); return c + ((e * np.cos(a)[:, None] + g * np.sin(a)[:, None]) * q[:, None] + off) * np.cos(u)[:, None] + n * (R * np.sin(u) + .22 * R * np.minimum(v, 0))[:, None]
    v = np.array([-.34, -.12, .22, .60, .995]); V, F, U, _, _ = shell(S, sides, v, lambda a, t, _: np.stack([np.cos(a), np.sin(a)], 1) * ((1 - t) * np.pi / 2 * R)[:, None]); H, Q, _, _, _ = shell(S, 160, np.linspace(-.34, 1, 76))
    if (mesh.face_normals(V, F) @ n)[-sides:].mean() < 0: F, U, Q = F[:, ::-1], U[:, ::-1], Q[:, ::-1]
    H = H.astype(f); p = G.add("joint", V, F, weights(W, V, G), U, density=.9, cage=.0090, hi=[dict(V=H, F=Q, attr=dict(under=np.ones(len(H), f))), locks_(H, Q)], lod=.5, ao_dist=.02); p.node, p.key = node, "joint"; return p


def scrap(G, node, size, seed, locks_):
    """A rag of hide: torn all round, fur outside, curled up over its wet side the way skin does that nothing holds flat any more."""
    n = 28; r = np.random.default_rng(seed); a = np.arange(n) * TAU / n; whole = lambda a: 1 + .16 * np.sin(2 * a + .6) + .09 * np.sin(3 * a + 2)
    deep = np.isin(np.arange(n), (1, 4, 8, 9, 13, 16, 20, 23)); rim = periodic(whole(a) * np.where(deep, r.uniform(.60, .80, n), r.uniform(.92, 1.12, n))); skew = periodic(r.uniform(-.075, .075, n)); lean = rot(0, 0, 24).astype(float)
    def S(a, v):
        a = a + skew(a) * v; q = v * (whole(a) * .8 + (rim(a) - whole(a) * .8) * smoothstep(.45, 1, v)) * size; x, y = q * np.cos(a) * 1.22, q * np.sin(a); R = .052 + .16 * y; t = x / R
        return np.stack([R * np.sin(t), y, R * np.cos(t) - .052 + .0035 * np.sin(5 * a + 1) * v ** 3], 1) @ lean.T
    v = np.array([.003, .42, .74, 1.0]); flat = lambda a, t, _: np.stack([np.cos(a) * 1.22, np.sin(a)], 1) * (t * size)[:, None]
    V, F, U, _, _ = shell(S, n, v, flat); H, Q, _, _, _ = shell(S, 280, np.linspace(.002, 1.03, 90)); up = lean @ Z
    if (mesh.face_normals(V, F) @ up).mean() < 0: F, U = F[:, ::-1], U[:, ::-1]
    if (mesh.face_normals(H, Q) @ up).mean() < 0: Q = Q[:, ::-1]
    V, H = V.astype(f), H.astype(f); W = rigid(len(V), "chest", G.names); p = G.add("joint", V, F, W, U, density=1.0, cage=.0090, hi=[dict(V=H, F=Q, attr=dict(under=np.ones(len(H), f))), locks_(H, Q)], ao_dist=.02); p.node, p.key = node, "joint"
    N, hn = mesh.normals(V, F), mesh.fast_normals(H, Q); N[:n] = unit(N[:n].mean(0)); hn[:280] = unit(hn[280:560].mean(0)); sunk = np.where(np.arange(len(V)) >= n * (len(v) - 1), .0004, .0040)[:, None]; b, i = fibres(H, unit(V3(.5, 1, 0)), .011, 5); h = H - hn * (.0040 + .0016 * b + .0016 * fbm(H, 60, 3, 6))[:, None]
    q = G.add("meatunder", V - N * sunk, F[:, ::-1], W, U[:, ::-1], density=1.0, cage=.006, hi=[dict(V=h.astype(f), F=Q[:, ::-1], attr=dict(meat=np.stack([0 * b, .25 + .55 * smoothstep(-.1, .5, fbm(h, 28, 3, 7)), i, b], 1), mine=np.ones(len(h), f)))], ao_dist=.02); q.node = node
    CUTS.setdefault(G.name, []).extend((node, P, Y, .004, False) for P in S(a[::2], np.full(n // 2, .97)))


def limb(G, kind, node, key, P, rows, sides, W, seed=0, flat=1.0, jag=0.0, tone=0.0, density=1.0, mirror=False, lod=.6, name=None):
    """Something round along a curve: bone, gut, cord. rows: (place 0..1, radius, share of the jagged edge, 1 = inside the bone)."""
    P = np.asarray(P, float); t = np.append(0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))); q = CubicSpline(t / t[-1], P)(np.linspace(0, 1, 240)) if len(P) > 2 else P[0] + (P[1] - P[0]) * np.linspace(0, 1, 240)[:, None]
    A = np.append(0, np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))); L = A[-1]; T = unit(np.gradient(q, axis=0)); E = np.empty_like(q); e = np.cross(T[0], Y if abs(T[0, 1]) < .8 else X)
    for i in range(240): e = unit(e - T[i] * (e @ T[i])); E[i] = e
    B = np.cross(T, E); rows = np.asarray(rows, float); k = np.linspace(0, 1, len(rows)); fs = [PchipInterpolator(k, rows[:, i]) for i in range(4)]; r = np.random.default_rng(seed + 300); J = periodic(r.uniform(-1, 1, sides)); at = lambda M, s: np.stack([np.interp(s * L, A, M[:, i]) for i in range(3)], 1)
    def S(a, v): s, w, j = np.clip(fs[0](v), 0, 1), fs[1](v), fs[2](v); return at(q, s) + (np.cos(a)[:, None] * at(E, s) + np.sin(a)[:, None] * at(B, s) * flat) * w[:, None] + at(T, s) * (J(a) * j * jag)[:, None]
    ln = np.append(0, np.cumsum(np.hypot(np.diff(rows[:, 0]) * L, np.diff(rows[:, 1])))); rm = rows[:, 1].max() * (.5 + .5 * flat); uv = lambda a, v, _: np.stack([a * rm, np.interp(v, k, ln)], 1)
    V, F, U, _, _ = shell(S, sides, k, uv); H, Q, _, a, v = shell(S, 80, np.linspace(0, 1, 220)); s, ins = fs[0](v).astype(f), np.clip(fs[3](v), 0, 1).astype(f); w = rows[:, 1].max()
    vol = lambda V, F: np.einsum("ij,ij->", V[F[:, 0]] - V.mean(0), np.cross(V[F[:, 1]] - V.mean(0), V[F[:, 2]] - V.mean(0)))
    if vol(V, F) < 0: F, U = F[:, ::-1], U[:, ::-1]
    if vol(H, Q) < 0: Q = Q[:, ::-1]
    if kind == "bone": h = w * (.05 * fbm(H, 1.4 / w, 4, seed) - .10 * smoothstep(.75, .95, fbm(H - np.outer(H @ T[120], T[120]) * .8, 1.3 / w, 3, seed + 1, "ridged")) * (1 - ins) - .25 * ins * smoothstep(.1, .5, fbm(H, 3 / w, 2, seed + 2))); hi = dict(bone=np.stack([s, ins], 1))
    elif kind == "organ": z = np.sin(s * L / w * 2.6 + fbm(H, .6 / w, 2, seed) * 1.5); h = w * (.16 * z + .05 * fbm(H, 1.5 / w, 3, seed + 1)); hi = dict(organ=np.stack([np.full(len(H), tone, f), z * .5 + .5], 1))
    else: b, i = fibres(H, T[120], w * .7, seed); h = w * (.16 * b + .14 * fbm(H, 1.5 / w, 3, seed)); hi = dict(meat=np.stack([0 * s, .25 + .5 * s, i, b], 1))
    hi["mine"] = np.ones(len(H), f); p = G.add(name or kind, V, F, weights(W, V, G), U, density=density, cage=w * .30 + .0008, hi=[dict(V=displace(H, Q, h), F=Q, attr=hi)], mirror=mirror, lod=lod, sees=("cap" + key, "meat" + key), ao_dist=w * 2.2); p.node, p.key = node, (name or kind) + key; return p


def broken(r, L): return [(1 - 1.8 * r / L, r, 0, 0), (1 - .5 * r / L, r * 1.03, .6, 0), (1, r * .92, 1, 0), (1 - .2 * r / L, r * .60, .8, 1), (1 - 1.1 * r / L, r * .42, .1, 1), (1 - 1.5 * r / L, r * .05, 0, 1)]
def knob(r, L): return [(1 - 5 * r / L, r, 0, 0), (1 - 2.8 * r / L, r * 1.35, 0, 0), (1 - 1.4 * r / L, r * 1.95, 0, 0), (1 - .45 * r / L, r * 1.6, 0, 0), (1, r * .85, 0, 0), (1, r * .05, 0, 0)]
def back(rows): return [(1 - s, r, j, i) for s, r, j, i in rows[::-1]]
def tip(r): return [(0, r, 0, 0), (.35, r * .85, 0, 0), (.75, r * .5, 0, 0), (1, r * .06, 0, 0)]


def end(G, node, key, L, n, W, bones=(), cords=3, seed=0, sides=12, mirror=False, o=None, thin=7, **kw):
    """The whole of a severed end: torn(), broken bones (x, y in radii, radius, how far they stick out) and cords that still hang from it."""
    c, e, g, n, R = torn(G, node, key, o or outline(L, n), W, sides, seed, mirror=mirror, **kw); r = np.random.default_rng(seed + 50); q = R / .045; up = kw.get("depth", 1) * R * .2; base = kw.get("base")
    root = lambda x, y: (base(np.array([x * R]), np.array([y * R]))[0] if base else c + (e * x + g * y) * R)
    for i, (x, y, w, out) in enumerate(bones): a = root(x, y); m = unit(n + e * r.uniform(-.16, .16) + g * r.uniform(-.16, .16)); ln = out + up + w; limb(G, "bone", node, key, [a - n * w * .6, a + m * (ln - w * .6)], [(0, w * 1.1, 0, 0), (.35, w * .96, 0, 0)] + broken(w, ln), thin, W, seed + i, jag=w * 1.0, mirror=mirror)
    for i in range(cords):
        a = r.uniform(0, TAU); s = r.uniform(.45, .82); p0 = root(s * np.cos(a), s * np.sin(a)) + n * up * .4; d = unit(n * r.uniform(.5, 1) + (e * np.cos(a) + g * np.sin(a)) * r.uniform(.1, .5) + V3(0, -.45, 0)); ln = r.uniform(.020, .044) * q; k = V3(*r.uniform(-1, 1, 3)) * ln * .30
        limb(G, "meat", node, key, [p0 - n * .1 * R, p0 + d * ln * .45 + k, p0 + d * ln + k * .3 + V3(0, -.35 * ln, 0)], tip(r.uniform(.0070, .0125) * q), 5, W, seed + 20 + i, flat=r.uniform(.28, .6), mirror=mirror, density=.7)


# ---------------------------------------------------------------- the animals, cut up
def ape_pieces(h):
    A = ape.build(h); A.charts(log=lambda *_: 0, res=256); G = Model("gore_ape", "Gore", ape.BONES); B = ape.B; S, E, W = ape.SH, ape.EL, ape.WR; d1, d2, hf = unit(E - S), unit(W - E), ape.HF; hip, kn, an = B["thigh_l"], B["shin_l"], B["foot_l"]; t1, t2 = unit(kn - hip), unit(an - kn); l1 = np.linalg.norm(kn - hip); hand = ("palm", "thumb", "finger1", "finger2", "finger3", "finger4")
    L = take(G, A, ("head", "eye", "lid", "teethup", "teethlow", "tongue", "tuftape_head"), "gib_ape_head", [(V3(0, .405, 0), -Y)]); end(G, "gib_ape_head", "A", L[0], -Y, "head", [(0, -.15, .014, .040)], 4, 1, 14)
    L = take(G, A, ("arm",) + hand, "gib_ape_arm", [(E + d2 * .016, -d2)], mirror=False); end(G, "gib_ape_arm", "A", L[0], -d2, "forearm_l", [(.24, .12, .0115, .046), (-.36, -.14, .0085, .026)], 3, 2)
    L = take(G, A, ("arm",) + hand, "gib_ape_hand", [(W - hf * .046, -hf)], mirror=False); end(G, "gib_ape_hand", "A", L[0], -hf, "hand_l", [(.30, 0, .0095, .030), (-.32, .05, .008, .042)], 3, 3)
    L = take(G, A, ("leg", "foot"), "gib_ape_leg", [(kn + t2 * .010, -t2)], mirror=False); end(G, "gib_ape_leg", "A", L[0], -t2, "shin_l", [(.05, .05, .0145, .046)], 3, 4)
    take(G, A, ("foot",), "gib_ape_foot", mirror=False); L = take(G, A, ("leg",), "gib_ape_foot", [(an - t2 * .034, -t2)], mirror=False); end(G, "gib_ape_foot", "B", L[0], -t2, "foot_l", [(.15, 0, .0125, .032), (-.40, .1, .007, .020)], 2, 5)
    # torso: neck, waist and both shoulders are open
    hull = BVH(A.parts[[p.name for p in A.parts].index("torso")].hi[0]["V"], A.parts[[p.name for p in A.parts].index("torso")].hi[0]["F"])
    def onto(o):
        c, e, g, _ = o; n = np.cross(e, g)
        def base(x, y): P = c + n * .12 + x[:, None] * e + y[:, None] * g; t, k, _ = hull.cast(P.astype(f), np.tile(-n.astype(f), (len(P), 1)), .30); t = np.where(k >= 0, t, .12); return P - n * t[:, None]
        return base
    def hide(*names): ps = [q for q in A.parts if q.name in names]; o = np.cumsum([0] + [len(q.V) for q in ps]); return np.concatenate([q.V for q in ps]).astype(f), np.concatenate([q.F + k for q, k in zip(ps, o)]).astype(np.int32)
    spine = [(s_, .0165 * w, 0, 0) for s_, w in ((0, 1.0), (.10, 1.12), (.20, .78), (.30, 1.10), (.40, .76), (.50, 1.06), (.60, .74), (.70, 1.0))]; back_ = lambda a, b: [V3(0, a, -.068), V3(.002, (a + b) / 2, -.066), V3(-.003, b, -.060)]
    L = take(G, A, ("torso",), "gib_ape_torso", [(V3(0, .285, 0), -Y), (V3(0, .447, 0), Y)]); take(G, A, ("scarfband", "scarfflap"), "gib_ape_torso"); rip(G, "gib_ape_torso", "A", outer(L[0], -Y, 48), "spine", 1, hide("torso"), 26, 6, (.008, .046), deep=.012); limb(G, "bone", "gib_ape_torso", "A", back_(.292, .242), spine + broken(.0165, .05), 8, "spine", 6, flat=.8, jag=.016)
    end(G, "gib_ape_torso", "B", L[1], Y, "neck", [(0, .10, .015, .030)], 2, 7, 14, depth=.6)
    o = oval(S + d1 * .045 + V3(0, -.012, 0), unit(d1 + V3(.5, 0, 0)), .050, .056); end(G, "gib_ape_torso", "C", None, None, "chest", [(0, .1, .0145, .026)], 2, 8, 12, mirror=True, o=o, base=onto(o))
    for i, P in enumerate(([[.055, .300, .010], [.058, .255, .030], [.030, .228, .052], [-.012, .238, .062], [-.040, .266, .050], [-.050, .305, .030]], [[-.060, .300, -.020], [-.064, .250, -.012], [-.034, .222, .004], [.004, .232, .012], [.030, .262, -.006], [.036, .305, -.020]])): coil(G, "gib_ape_torso", "A", P, 30 + i)
    L = take(G, A, ("torso", "hem"), "gib_ape_pelvis", [(V3(0, .262, 0), Y)]); take(G, A, ("belt", "ropeend0", "ropeend1"), "gib_ape_pelvis"); rip(G, "gib_ape_pelvis", "B", outer(L[0], Y, 48), "pelvis", 2, hide("torso", "hem"), 26, 9, (.008, .046), lean=.8, deep=.016); limb(G, "bone", "gib_ape_pelvis", "B", back_(.250, .312), spine + broken(.0165, .06), 8, "pelvis", 9, flat=.8, jag=.018); o = hip + t1 * l1 * .60
    L = take(G, A, ("leg",), "gib_ape_pelvis", [(o, t1)], mirror=True); end(G, "gib_ape_pelvis", "C", L[0], t1, "thigh_l", [(.05, 0, .0150, .034)], 2, 10, 12, mirror=True)
    # ------------------------------ ripped in two, across the waist or down the middle: a trunk each. Their arms and legs are pieces of their own that
    # hang loose by the shoulder and the hip, and end torn at the elbow or the knee when the ape had lost the rest before.
    neck = ("head", "eye", "lid", "teethup", "teethlow", "tongue", "tuftape_head", "scarfband", "scarfflap"); belt = ("belt", "ropeend0", "ropeend1"); elbow, knee = S + d1 * .392, hip + t1 * l1 * .955
    L = take(G, A, ("torso",), "gib_ape_upper", [(V3(0, .268, 0), -Y)]); take(G, A, neck, "gib_ape_upper"); rip(G, "gib_ape_upper", "A", outer(L[0], -Y, 48), "spine", 1, hide("torso"), 34, 16, (.008, .066), lean=.30, deep=.016)
    limb(G, "bone", "gib_ape_upper", "A", back_(.275, .205), spine + broken(.0165, .07), 9, "spine", 16, flat=.8, jag=.018)
    for i, (x, z, k) in enumerate(((.098, .030, 1), (.100, -.020, .8), (-.099, .018, .9), (-.094, -.034, 1.1), (.060, .098, .7), (-.052, .100, .9))): limb(G, "bone", "gib_ape_upper", "A", [V3(x, .290, z), V3(x * 1.01, .268, z), V3(x * .93, .268 - .030 * k, z * .95)], [(0, .0062, 0, 0), (.4, .0064, 0, 0)] + broken(.0062, .052), 5, "spine", 60 + i, flat=.62, jag=.008)
    for i, P in enumerate(([[.055, .285, .010], [.058, .238, .030], [.030, .212, .052], [-.012, .222, .062], [-.040, .250, .050], [-.050, .290, .030]], [[-.060, .285, -.020], [-.064, .232, -.012], [-.034, .206, .004], [.004, .216, .012], [.030, .246, -.006], [.036, .290, -.020]],
                           [[.010, .285, .070], [.016, .246, .084], [.046, .232, .072], [.066, .250, .050], [.070, .290, .040]])): coil(G, "gib_ape_upper", "A", P, 70 + i)
    for i, (x, z, l) in enumerate(((.075, -.060, .085), (-.080, .055, .070), (.020, .105, .060), (-.045, -.080, .095))): limb(G, "meat", "gib_ape_upper", "A", [V3(x, .272, z), V3(x * 1.03, .272 - l * .5, z * 1.05), V3(x * .92, .272 - l, z * .90)], [(0, .013, 0, 0), (.3, .012, 0, 0), (.7, .008, 0, 0), (.9, .0055, .3, 0), (1, .0006, 0, 0)], 5, "spine", 66 + i, flat=.32, jag=.006)
    L = take(G, A, ("torso", "hem"), "gib_ape_lower", [(V3(0, .262, 0), Y)]); take(G, A, belt, "gib_ape_lower"); rip(G, "gib_ape_lower", "B", outer(L[0], Y, 48), "pelvis", 2, hide("torso", "hem"), 34, 19, (.008, .060), lean=.85, deep=.020)
    limb(G, "bone", "gib_ape_lower", "B", back_(.250, .335), spine + broken(.0165, .085), 9, "pelvis", 19, flat=.8, jag=.020)
    for i, P in enumerate(([[.02, .250, .01], [.05, .295, .035], [.095, .290, .065], [.118, .235, .09], [.105, .175, .10]], [[-.03, .250, -.01], [-.06, .285, .02], [-.10, .272, .03], [-.122, .215, .045], [-.112, .160, .055]], [[.055, .250, -.03], [.040, .282, .000], [.000, .290, .045], [-.045, .272, .060], [-.050, .248, .030]])): coil(G, "gib_ape_lower", "B", P, 80 + i, bone="pelvis")
    # down the middle one half is built, and the other is its mirror image (see write)
    middle = (V3(0, 0, 0), -X); first = len(G.parts); headL = take(G, A, ("head",), "gib_ape_left", [middle], mirror=False)[0]; bodyL = take(G, A, ("torso", "hem"), "gib_ape_left", [middle], mirror=False)[0]; take(G, A, neck[1:] + belt, "gib_ape_left", [middle], mirror=False)
    for q in G.parts[first:]:
        if q.copies: q.copies = [c for c in q.copies if np.asarray(c[0])[:, 0].mean() >= 0]
    rip(G, "gib_ape_left", "A", outer(np.concatenate([headL, bodyL]), -X, 72, (0, .450, 0)), "spine", 0, hide("head", "torso", "hem"), 52, 40, (.004, .034), lean=.35, thick=.62, wide=9)
    for i, (y, z, k) in enumerate(((.405, .072, 1), (.378, .083, .8), (.350, .088, 1.15), (.322, .088, .7))): limb(G, "bone", "gib_ape_left", "A", [V3(.030, y + .004, z - .012), V3(.006, y, z), V3(-.020 * k, y - .006, z + .006)], [(0, .0056, 0, 0), (.4, .0058, 0, 0)] + broken(.0056, .05), 5, "chest", 90 + i, flat=.62, jag=.008)
    for i, P in enumerate(([[.006, .262, .060], [-.022, .250, .082], [-.030, .215, .088], [-.026, .176, .072], [-.024, .150, .044], [.004, .150, .024]], [[.006, .250, -.018], [-.022, .236, -.006], [-.030, .206, .008], [-.034, .186, .034], [-.024, .206, .056], [.006, .214, .060]])): coil(G, "gib_ape_left", "A", P, 94 + i)
    # arms and legs
    arms = ("arm",) + hand; tuft = lambda flow, count, l, w, **k: lambda V, F: ape.locks(V, F, lambda P, N: np.ones(len(P)), flow, count, l, w, **k); wool = tuft(ape.arm_flow, 2600, lambda P: np.full(len(P), .030), (.0019, .0033), lift=(.0008, .0062), jitter=13, clump=ape.arm_clump, seed=17); shag = tuft(ape.leg_flow, 1500, (.020, .034), (.0050, .0078), seed=18)
    for node, parts, at, n, bone, locks_, sides in (("fullarm", arms, S, d1, "upperarm_l", wool, 12), ("fullleg", ("leg", "foot"), hip, t1, "thigh_l", shag, 10)):
        L = take(G, A, parts, f"gib_ape_{node}_l", [(at, -n)], mirror=False); joint(G, f"gib_ape_{node}_l", L[0], at, -n, bone, locks_, sides=sides)
    for node, part, at, o, n, bone, locks_, sides, bones, seed in (("tornarm", "arm", S, elbow, d1, "upperarm_l", wool, 12, [(.08, 0, .0125, .040)], 114), ("tornleg", "leg", hip, knee, t1, "thigh_l", shag, 10, [(.05, 0, .0145, .032)], 115)):
        L = take(G, A, (part,), f"gib_ape_{node}_l", [(at, -n), (o, n)], mirror=False); joint(G, f"gib_ape_{node}_l", L[0], at, -n, bone, locks_, sides=sides); end(G, f"gib_ape_{node}_l", "A", L[1], n, bone, bones, 2, seed, 9, thin=5)
    scrap(G, "gib_fur_scrap", .062, 4, shag)
    # ------------------------------ stumps, worn over the ape's own limb where the animator lets it end
    L = take(G, A, ("arm",), "stump_arm_l", [(S + d1 * .352, -d1), (S + d1 * .392, d1)], mirror=False, grow=.0035, bone="upperarm_l"); end(G, "stump_arm_l", "D", L[1], d1, "upperarm_l", [(.08, 0, .0125, .040)], 0, 11, 7, thin=5)
    L = take(G, A, ("leg",), "stump_leg_l", [(hip + t1 * l1 * .80, -t1), (hip + t1 * l1 * .955, t1)], mirror=False, grow=.0035, bone="thigh_l"); end(G, "stump_leg_l", "D", L[1], t1, "thigh_l", [(.05, 0, .0145, .032)], 0, 12, 7, thin=5)
    L = take(G, A, ("torso",), "stump_neck", [(V3(0, .4455, 0), -Y), (V3(0, .4612, 0), Y)], grow=.0025, bone="neck"); c, *q = outline(L[1], Y); end(G, "stump_neck", "D", None, None, "neck", [(0, .25, .0150, .034)], 0, 13, 8, thin=5, o=(c + Y * .004, *q), depth=.55); limb(G, "organ", "stump_neck", "D", [[0, .455, .020], [.002, .478, .024], [.004, .494, .032]], [(0, .0115, 0, 0), (.5, .0112, 0, 0), (1, .0118, .5, 0), (.98, .0080, .5, 0), (.6, .0070, 0, 0)], 5, "neck", 14, tone=2, jag=.004)
    o = oval(V3(0, .298, .10), unit(V3(0, .10, 1)), .076, .070); end(G, "stump_torso", "E", None, None, ape.torso_weights, [], 0, 15, 13, o=o, base=onto(o), depth=.75, ribs=(-.012, .012, .036), lift=.002)
    for i, P in enumerate(([[-.035, .262, .10], [-.040, .250, .135], [-.012, .236, .142], [.006, .254, .136], [.004, .262, .105]], [[.01, .262, .10], [.016, .244, .138], [.040, .222, .140], [.046, .250, .128], [.034, .262, .10]])): limb(G, "organ", "stump_torso", "E", P, [(s, .0115 * w, 0, 0) for s, w in ((0, 1), (.2, 1.05), (.4, 1), (.6, 1.05), (.8, 1), (1, .9))], 4, "spine", 34 + i, tone=2, density=.8)
    return G


def ripjaw_pieces(h):
    R = ripjaw.build(h); R.charts(log=lambda *_: 0, res=256); G = Model("gore_ripjaw", "Gore", ripjaw.BONES); names = [p.name for p in R.parts]; fins = ("sail", "pectoral", "dorsal2", "anal", "pelvic", "tailfin")
    L = take(G, R, [n for n in names if n not in fins], "gib_ripjaw_head", [(V3(0, 0, -.315), -Z)]); end(G, "gib_ripjaw_head", "A", L[0], -Z, "head", [(0, .30, .026, .085)], 5, 101, 16, depth=.55)
    L = take(G, R, ("body",), "gib_ripjaw_tail", [(V3(0, 0, -1.115), Z)]); take(G, R, ("dorsal2", "anal", "tailfin"), "gib_ripjaw_tail"); end(G, "gib_ripjaw_tail", "B", L[0], Z, "spine5", [(0, .30, .022, .070)], 4, 102, 14, depth=.7)
    take(G, R, ("pectoral",), "gib_ripjaw_fin"); p = G.parts[-1]; p.copies = p.copies[:1]; q = p.V[p.V[:, 0] < .135]; c = q.mean(0); d = unit(p.V.mean(0) - c); e = unit(q[q[:, 2].argmax()] - q[q[:, 2].argmin()]); e = unit(e - d * (e @ d)); a = np.arange(24) * TAU / 24; w = np.ptp(q @ e) * .60; end(G, "gib_ripjaw_fin", "C", None, None, "fin_l", [(.35, 0, .011, .035), (-.30, 0, .009, .022)], 4, 103, 12, o=(c + d * .012, e, np.cross(-d, e), periodic(1 / np.hypot(np.cos(a) / w, np.sin(a) / (w * .42))))); return G


def hookmaw_pieces(h):
    H = hookmaw.build(h); H.charts(log=lambda *_: 0, res=256); G = Model("gore_hookmaw", "Gore", hookmaw.BONES); a, b = hookmaw.POS["fin_l1"], hookmaw.POS["fin_l2"]; d = unit(b - a)
    L = take(G, H, ("flipper",), "gib_monster_fin", [(a + d * .16, -d)], mirror=False); end(G, "gib_monster_fin", "A", L[0], -d, "fin_l1", [(.12, .05, .085, .26)], 5, 201, 14)
    take(G, H, ("hook",), "gib_monster_tooth"); p = G.parts[-1]; p.template, p.copies = False, []; end(G, "gib_monster_tooth", "B", None, None, "root", [], 4, 202, 10, o=oval(V3(0, .055, 0), -Y, .092, .092)); return G


# ---------------------------------------------------------------- made from nothing
def lump(G, kind, node, S, target, attr, relief, density=1.0, cage=.004, template=False, name=None, lod=.5):
    V, F = S.mesh(); V = mesh.relax(V, F, 3); V, F = mesh.biggest(V, F); at = {**attr(V), "mine": np.ones(len(V), f)}; lv, lt, _ = decimate(V, F, target); p = G.add(name or kind, lv, lt, rigid(len(lv), "root", G.names), charts=ape.six(lv, lt), density=density, cage=cage, hi=[dict(V=displace(V, F, relief(V, at)), F=F, attr=at)], sees=("bone", "meat", "organ"), ao_dist=cage * 9, lod=lod); p.node, p.template = node, template; return p


def flesh(axis, cell, seed, skin=None, fat=.25):
    """Attributes and relief of a lump of muscle; skin(V) marks the side that still has its hide on."""
    axis = unit(np.asarray(axis, float))
    def attr(V): b, i = fibres(V, axis, cell, seed); s = skin(V).astype(f) if skin else np.zeros(len(V), f); g = np.clip(smoothstep(.02, .30, s) * smoothstep(.75, .45, s) * 2 + smoothstep(.76 - fat * .5, .90 - fat * .5, fbm(V, .45 / cell, 3, seed + 1) * .5 + .5), 0, 1); return dict(meat=np.stack([smoothstep(.5, .7, s), g, i, b], 1))
    return attr, lambda V, a: cell * (.36 * a["meat"][:, 3] * (1 - a["meat"][:, 0]) + .35 * fbm(V, .5 / cell, 3, seed + 2) + .12 * fbm(V, 3 / cell, 3, seed + 3))


def loose_pieces():
    G = Model("gore_loose", "Gore", [("root", None, (0, 0, 0))]); I = np.eye(3)
    S = sdf.Sculpt([-.08, -.04, -.06], [.08, .06, .06], .0016); S.add(ell([0, 0, 0], [.056, .036, .042])); S.add(ell([.034, .012, .012], [.030, .026, .030]), .018); S.add(ell([-.036, .006, -.016], [.028, .022, .026]), .014); S.sub(box([0, -.052, 0], [.2, .030, .2], I, .004), .008); S.sub(ell([-.012, .046, .022], [.026, .018, .022]), .012); lump(G, "meat", "gib_meat_a", S, 240, *flesh([1, .2, .3], .0105, 41, lambda V: smoothstep(-.006, -.023, V[:, 1])))
    S = sdf.Sculpt([-.11, -.04, -.04], [.11, .045, .04], .0016); S.add(tube([[-.095, .012, 0], [-.05, .004, .008], [0, -.008, .004], [.05, .006, -.006], [.092, -.012, 0]], [.004, .019, .026, .021, .005], flat=.62)); S.add(tube([[-.03, -.004, .012], [.03, -.012, .018], [.075, .006, .012]], [.013, .015, .004]), .010); S.add(tube([[-.06, .008, -.004], [-.085, -.012, -.010], [-.10, -.028, -.004]], [.010, .006, .003]), .006); lump(G, "meat", "gib_meat_b", S, 220, *flesh([1, 0, 0], .0088, 42, None, .30))
    S = sdf.Sculpt([-.08, -.06, -.06], [.08, .06, .06], .0017); S.add(tube([[-.046, 0, 0], [-.010, .003, 0], [.030, 0, 0], [.050, -.002, 0]], [.026, .040, .035, .020])); S.sub(ell([.036, .034, .018], [.026, .014, .022]), .010); lump(G, "meat", "gib_meat_c", S, 220, *flesh([1, 0, 0], .0105, 43, lambda V: smoothstep(.40, .75, fbm(V, 16, 2, 9) * .5 + .5) * smoothstep(-.02, .02, V[:, 1]), .30)); r, L = .0125, .205; limb(G, "bone", "gib_meat_c", "", [[-.108, .002, 0], [0, 0, .002], [.095, -.002, 0]], back(knob(r, L)) + [(.5, r * .95, 0, 0)] + broken(r, L), 7, "root", 44, jag=r)
    S = sdf.Sculpt([-.055, -.04, -.045], [.055, .045, .045], .0013); S.add(ell([0, 0, 0], [.028, .020, .024])); S.add(ell([.022, .012, .008], [.018, .015, .016]), .010); S.add(tube([[-.010, .004, 0], [-.034, .014, .010], [-.045, .006, .016]], [.012, .008, .003]), .008); S.add(tube([[.004, -.010, -.010], [.012, -.026, -.024]], [.010, .004]), .008); S.sub(ell([-.004, .022, .012], [.012, .010, .010]), .006); lump(G, "meat", "gib_meat_d", S, 170, *flesh([.4, 1, .2], .0078, 45, None, .42))
    r, L = .0125, .225; limb(G, "bone", "gib_bone_a", "", [[-.115, 0, 0], [-.02, .009, .002], [.108, 0, 0]], back(knob(r, L)) + [(.45, r * .92, 0, 0), (.65, r * .95, 0, 0)] + broken(r, L), 8, "root", 46, jag=r * 1.5); r, L = .0105, .13; limb(G, "bone", "gib_bone_b", "", [[-.065, 0, 0], [0, .004, 0], [.065, .001, .003]], back(broken(r, L)) + [(.5, r * .9, 0, 0)] + broken(r, L), 7, "root", 47, jag=r * 1.6)
    a = np.radians(np.linspace(25, 158, 7)); r, L = .0085, .21; limb(G, "bone", "gib_rib", "", np.stack([.09 * np.cos(a), .09 * np.sin(a) - .055, .010 * np.sin(a * 2)], 1), back(knob(r, L)) + [(.4, r, 0, 0), (.6, r * 1.05, 0, 0)] + broken(r, L), 6, "root", 48, flat=.62, jag=r * 1.8); limb(G, "meat", "gib_rib", "", [[-.030, .032, 0], [-.045, .010, .010], [-.040, -.030, .008], [-.052, -.060, .012]], tip(.0085), 5, "root", 49, flat=.4)
    S = sdf.Sculpt([-.08, -.03, -.09], [.08, .10, .09], .0016); S.add(ell([0, 0, 0], [.064, .082, .074])); S.sub(ell([0, -.002, 0], [.054, .071, .063]), .002); S.sub(box([0, -.055, 0], [.2, .082, .2], rot(8, 0, 12), 0), .002); S.sub(ell([.058, .040, .046], [.026, .030, .030]), .004); S.sub(ell([-.062, .062, -.050], [.036, .040, .034]), .003); S.sub(box([-.055, .07, .06], [.03, .05, .012], rot(0, 40, 25), 0), .002); lump(G, "bone", "gib_skull_shard", S, 240, lambda V: dict(bone=np.stack([np.full(len(V), .55, f), smoothstep(1.10, 1.02, np.linalg.norm(V / f([.054, .071, .063]), axis=1))], 1)), lambda V, a: .0009 * fbm(V, 60, 4, 50) - .0012 * smoothstep(.86, .97, fbm(V, 24, 3, 51, "ridged")), cage=.0035)
    S = sdf.Sculpt([-.06, -.07, -.05], [.06, .085, .05], .0014); S.add(ell([.004, -.010, 0], [.036, .047, .033], rot(0, 0, 18))); S.add(ell([.022, .026, .004], [.022, .020, .022]), .012); S.add(ell([-.020, .028, 0], [.020, .019, .021]), .012); S.add(tube([[-.002, .020, 0], [-.006, .052, 0], [.010, .072, .002]], [.013, .0112, .0105]), .006); S.add(tube([[.010, .030, .012], [.024, .056, .016]], [.010, .0085]), .005); S.add(tube([[-.022, .034, -.006], [-.034, .058, -.008]], [.008, .007]), .005); S.sub(tube([[-.005, .048, 0], [.012, .076, .002]], [.0055, .0075]), .001); S.sub(tube([[.019, .046, .0145], [.026, .062, .017]], [.004, .006]), .001); S.sub(tube([[-.030, .050, -.0075], [-.037, .064, -.009]], [.003, .005]), .001)
    lump(G, "organ", "gib_heart", S, 260, lambda V: dict(organ=np.stack([np.zeros(len(V), f), smoothstep(.80, .95, fbm(V, 26, 3, 52, "ridged"))], 1)), lambda V, a: .0018 * a["organ"][:, 1] + .0012 * fbm(V, 45, 3, 53))
    S = sdf.Sculpt([-.10, -.045, -.07], [.10, .045, .07], .0018); S.add(ell([-.010, 0, 0], [.074, .023, .050], rot(0, 8, 4))); S.add(ell([.050, .004, .012], [.042, .020, .034]), .016); S.sub(tube([[.020, .036, -.06], [.016, .014, 0], [.024, .030, .06]], [.009, .009, .009]), .008); S.add(ell([-.012, -.022, .022], [.012, .010, .021]), .003); lump(G, "organ", "gib_liver", S, 200, lambda V: dict(organ=np.stack([1 + 2 * smoothstep(1.25, 1.0, np.linalg.norm((V - f([-.012, -.022, .022])) / f([.012, .010, .021]), axis=1)), .5 + .5 * fbm(V, 30, 3, 54)], 1)), lambda V, a: .0014 * fbm(V, 32, 4, 55) + .0008 * warts(V, .010, 56, .6))
    V, F, U = mesh.ball((0, 0, 0), .026, 14, 9, (0, 0, 1)); ch = (V[F].mean(1)[:, 2] < 0).astype(int); hv, hf, _ = mesh.ball((0, 0, 0), .026, 140, 90, (0, 0, 1)); p = G.add("gibeye", V, F, rigid(len(V), "root", G.names), U * .026 * np.pi + ch[:, None, None] * f([.2, 0]), ch, cage=.003, hi=[dict(V=hv, F=hf, N=unit(hv).astype(f), attr=dict(ball=unit(hv).astype(f), mine=np.ones(len(hv), f)))], ao_dist=.004); p.node = "gib_eye"
    limb(G, "meat", "gib_eye", "", [[0, 0, -.018], [.004, -.004, -.045], [-.006, -.022, -.070], [.004, -.042, -.082]], [(0, .0098, 0, 0), (.18, .0055, 0, 0), (.6, .0048, 0, 0), (.95, .0060, .5, 0), (1, .0008, 0, 0)], 6, "root", 57, jag=.004)
    for i, a in enumerate((.4, 2.3, 4.4)): d = V3(np.cos(a), np.sin(a), 0); limb(G, "meat", "gib_eye", "", [d * .022 - Z * .012, d * .030 - Z * .030, d * .022 - Z * .052], tip(.0058), 4, "root", 58 + i, flat=.4)
    # ------------------------------ patterns the carcasses are built from; their texture is shared by every copy
    S = sdf.Sculpt([-.10, -.05, -.05], [.10, .15, .05], .0020); S.add(tube([[0, 0, -.040], [0, 0, 0], [0, 0, .040]], [.036, .026, .036])); S.add(tube([[0, .02, .006], [0, .07, -.010], [0, .135, -.030]], [.017, .013, .008], flat=.5), .012); S.add(tube([[-.085, .010, -.010], [0, .012, 0], [.085, .010, -.010]], [.008, .016, .008], flat=.6), .012); S.sub(ell([0, 0, .050], [.024, .024, .014]), .004); S.sub(ell([0, 0, -.050], [.024, .024, .014]), .004); lump(G, "bone", None, S, 110, lambda V: dict(bone=np.stack([.35 + V[:, 1] * 3.5, np.zeros(len(V), f)], 1)), lambda V, a: .0014 * fbm(V, 34, 4, 60) - .0016 * smoothstep(.84, .97, fbm(V, 15, 3, 61, "ridged")), cage=.007, template=True, name="bonevert", lod=.55)
    a = np.radians(np.linspace(3, 150, 9)); limb(G, "bone", None, "", np.stack([.2 * np.sin(a), .2 * np.cos(a), 0 * a], 1), [(0, .0165, 0, 0), (.06, .0175, 0, 0), (.16, .0120, 0, 0), (.34, .0122, 0, 0), (.52, .0125, 0, 0), (.70, .0115, 0, 0), (.86, .0090, 0, 0), (.97, .0062, 0, 0), (1, .0008, 0, 0)], 6, "root", 62, flat=.75, name="boneriblong", lod=.45).template = True
    limb(G, "meat", None, "", [[0, .012, 0], [.012, -.03, .004], [-.006, -.075, 0], [.010, -.125, .006]], [(0, .010, 0, 0), (.22, .024, 0, 0), (.52, .017, 0, 0), (.80, .010, .4, 0), (1, .001, 0, 0)], 5, "root", 63, flat=.28, jag=.01, name="meatrag", lod=0).template = True
    # the Hookmaw's skull: what is left once the lips are gone
    hm = hookmaw; z = np.linspace(.2, 1.90, 14); zl = np.linspace(.0, 2.16, 16); S = sdf.Sculpt([0, -1.25, -.95], [1.45, 1.45, 2.4], .026, half=True); S.add(ell([0, .42, .05], [.78, .56, .82])); S.add(loft([(.2, 0, .30, .74, .46, .30, 2.2), (.9, 0, .36, .60, .34, .24, 2.3), (1.45, 0, .36, .46, .20, .16, 2.3), (1.86, 0, .30, .18, .08, .08, 2)]), .14); S.add(tube(hm.lip_curve(hm.UX, hm.UY, z, -.05, .02), .085), .06, both=True); S.add(tube([[.80, .86, -.1], [.92, .86, .5], [.80, .76, 1.0], [.50, .62, 1.4]], [.09, .13, .12, .07]), .09, both=True); S.add(tube([[.94, -.20, .22], [1.02, .10, .0], [.98, .30, -.3], [.70, .40, -.6]], [.10, .10, .11, .10]), .08, both=True)
    S.sub(ell([.74, .54, .92], [.42, .25, .34], rot(0, 30, 0)), .04, both=True); S.sub(ell([.98, .34, .26], [.34, .24, .38]), .05, both=True); S.sub(ell([.46, .98, -.20], [.17, .20, .34], rot(0, 0, -30)), .05, both=True); S.sub(ell([.15, .56, 1.62], [.07, .07, .16]), .03, both=True); S.sub(ell([0, -.12, .62], [.62, .30, .95]), .06); S.sub(ell([0, 1.0, .70], [.06, .10, .07]), .03); S.add(tube(hm.lip_curve(hm.LX, hm.LY, zl, -.05, -.07), np.interp(zl, [0, .5, 1.6, 2.2], [.15, .15, .115, .12])), .03, both=True); S.add(ell([0, -.10, 2.02], [.26, .24, .16]), .08); S.add(tube([[1.0, -.42, .02], [1.02, -.12, -.16]], [.15, .10]), .06, both=True)
    lump(G, "bone", "carcass_ribs_hookmaw", S, 1500, lambda V: dict(bone=np.stack([np.full(len(V), .6, f), np.zeros(len(V), f)], 1)), lambda V, a: .016 * fbm(V, 3, 4, 64) - .020 * smoothstep(.86, .97, fbm(V, 1.7, 3, 65, "ridged")), cage=.07, name="boneskull", lod=.4)
    for i, node in enumerate(dict.fromkeys(p.node or p.name for p in G.parts)): # far apart while they are baked, so that no piece shades another
        for p in G.parts:
            if (p.node or p.name) == node: o = f([3.0 * (i + 1), 0, 0]); p.posed = p.V; p.V = p.V + o; p.hi = [{**h, "V": h["V"] + o} for h in p.hi]
    return G


def carcass(G, node, prof, zs, ribs, size, seed, lost=()):
    """Spine, ribs and a few rags in the animal's bind pose. prof: rows (z, _, middle, half width, up, down, _) of the living body."""
    by = {p.name: p for p in G.parts}; r = np.random.default_rng(seed); q = np.array(prof, float); q = q[np.argsort(q[:, 0])]; at = lambda z: [np.interp(z, q[:, 0], q[:, i]) for i in (2, 3, 4, 5)]; vert, rib, rag = [], [], []; one = np.ones((1, 1), f)
    def put(L, V, flip=False): L.append((V.astype(f), np.tile(one, (len(V), 1)), flip))
    for i, z in enumerate(zs):
        m, w, u, d = at(z); s = size * np.clip(u / (size * .20), .42, 1.15); top = m + u * .42; put(vert, (by["bonevert"].posed * s * [1, 1.0, 1]) @ rot(r.uniform(-4, 4), r.uniform(-4, 4), r.uniform(-5, 5)).T + [r.uniform(-.004, .004) * size, top, z])
        if not ribs[0] >= z >= ribs[1]: continue
        for side in (1, -1):
            if (i, side) in lost: continue
            b = (top - (m - .92 * d)) / 1.866; V = by["boneriblong"].posed * [w * 1.0 / .2, b / .2, size * 1.05]; V = V @ rot(0, side * r.uniform(-3, 7), 0).T; V[:, 2] -= (b - V[:, 1]) * r.uniform(.22, .38); V += [0, top - b, z]; put(rib, V * [side, 1, 1], side < 0)
            if r.random() < .55: k = rib[-1][0]; c = k[int(len(k) * r.uniform(.12, .75))]; put(rag, (by["meatrag"].posed * size * r.uniform(.8, 1.9)) @ rot(r.uniform(-25, 25), r.uniform(0, 360), r.uniform(-20, 20)).T + c)
    for n, L in (("bonevert", vert), ("boneriblong", rib), ("meatrag", rag)): p = copy.copy(by[n]); p.node, p.copies, p.template = node, L, True; G.parts.append(p)


# ---------------------------------------------------------------- paint
def theirs(module, b):
    """Run an animal's own painter on these texels and keep what it would have saved."""
    out, keep = [], module.write_set; module.write_set = lambda b, folder, name, c, nts, metal, occ, thin, sm, *a, **k: out.extend([c, nts, occ, thin, sm])
    try: module.paint(b)
    finally: module.write_set = keep
    return out


def paint(b, rows, group, hide, nodes):
    """Raw flesh, bone and organs over the animal's own paint. hide: colours of the skin round a cut, or None for fur that takes the ape's tint.
    nodes: the piece every texel belongs to. Pieces lie on top of each other in the bind pose, and a cut must only soak its own."""
    P, a = b.P, b.a; n = len(P); z0 = np.zeros(n, f); get = lambda k, w: a[k] if k in a else np.zeros((n, w), f); c, nts, occ, thin, sm, mask = [np.broadcast_to(np.asarray(q, f), (n, 3) if i < 2 else (n,)).copy() for i, q in enumerate(rows)]; mine = np.clip(get("mine", 1).reshape(-1), 0, 1) > .5; cav = 1 - b.ao; k = .4 if group == "gore_hookmaw" else 1.0; own = P * np.where(b.is_part["boneskull"], .11, np.where(b.is_part["boneriblong"], .6, k)).astype(f)[:, None]
    fine, mid, big = fbm(own, 230, 4, 70), fbm(own, 70, 4, 71), fbm(own, 24, 3, 72); wet = mottle(own, .030, 73, .45) * smoothstep(-.35, .15, big); vein = smoothstep(.84, .96, fbm(own, 60, 4, 74, "ridged")); crack = smoothstep(.80, .93, fbm(own + .004 * np.stack([mid, big, fine], 1), 17, 4, 78, "ridged"))
    def muscle(idn, bun): q = ramp(idn * .8 + .35 * mid + .2 * fine, (0, "#430a0d"), (.45, "#7a1719"), (.9, "#a8362e")); q = lerp(q, srgb("#c98a74"), (1 - bun) * (.38 + .5 * mid)); return q * (1 + .22 * fine)[:, None]
    fatc = over(ramp(mid + fine * .5, (-.6, "#a8743c"), (0, "#d3b27a"), (.6, "#e6cfa0")), "#8c1f1c", vein * .8 + .45 * wet)
    # the hide round every cut is soaked, and loses its tint where it is
    near = np.full(n, 9, f)
    for node, q, m, R, mir in CUTS.get(group, []):
        for side in (1, -1) if mir else (1,): e = P - (q * [side, 1, 1]).astype(f); e[nodes != node] = 99; al = e @ (m * [side, 1, 1]).astype(f); near = np.minimum(near, np.hypot(al, np.maximum(np.linalg.norm(e - np.outer(al, m * [side, 1, 1]), axis=1) - R, 0)) / np.clip(R * .62, .022, .046 if k == 1 and group == "gore_ape" else 9))
    # Soaked hide keeps its hair, and most of the tint that goes with it: the pattern turns red under it, and only where blood lies thick is it all that shows.
    soak = smoothstep(1.25, .45, near + .55 * mid + .5 * big + .60 * fbm(P * f([1, .22, 1]), 62, 3, 79)) * ~mine; thick = soak * smoothstep(.35, .85, wet + .25 * mid); red = c * f([.66, .062, .050]) * (1 + .4 * fine)[:, None]; c = np.where(mine[:, None], c, lerp(lerp(c, red, smoothstep(.05, .60, soak) * .94), lerp(srgb("#5c0b0c"), srgb("#2c0406"), smoothstep(-.3, .4, mid)), thick * .85)); sm = np.where(mine, sm, lerp(sm, np.full(n, .80, f), smoothstep(.2, .9, soak) * (.45 + .55 * wet))); mask = mask * (1 - thick * .85)
    # ------------------------------ torn ends
    v, idn, bun, hole = get("cut", 4).T; on = (v > 1e-4) & mine; t = v + .045 * mid * smoothstep(0, .2, v); skin = smoothstep(.17, .11, t); m = muscle(idn, bun) * (1.12 - .55 * smoothstep(.55, 1.0, t))[:, None]; q = lerp(m, fatc, smoothstep(.45, .37, t)); q = lerp(q, ramp(fine, (-.5, "#5d2a22"), (.5, "#a5604c")), smoothstep(.31, .25, t)); out = ramp(mid + fine, (-.6, hide[0]), (.6, hide[1])) if hide else np.tile(f([.46, .46, .46]), (n, 1)) * (1 + .5 * fine)[:, None]; q = lerp(q, out, skin); q = over(q, "#160203", hole); red = np.clip(smoothstep(.30, .85, cav) * .8 + wet * .72 * smoothstep(.15, .3, t) + skin * (.35 + .5 * wet), 0, .95); q, s = blood(q, red, np.full(n, .74, f), None); c = np.where(on[:, None], q, c); sm = np.where(on, s, sm); thin = np.where(on, .75, thin); mask = np.where(on, skin * (1 - smoothstep(.1, .6, red)) * (hide is None), mask)
    # ------------------------------ what lies open in a wide tear
    small = np.zeros(n, f)
    for i, look in enumerate((insides.middle, lambda P: insides.waist(P, True), lambda P: insides.waist(P, False))):
        k_ = np.where(get("sec", 3)[:, i] > .02)[0]
        if not len(k_): continue
        r = look(P[k_]); q, s, t, h = insides.colour(r, P[k_]); w = get("sec", 3)[k_, i] * r.all; q, s = blood(q, np.clip(smoothstep(.30, .85, cav[k_]) * .6 + wet[k_] * .60, 0, .88), s, None); c[k_] = lerp(c[k_], q, w); sm[k_] = lerp(sm[k_], s, w); thin[k_] = lerp(thin[k_], t, w); small[k_] = h * w
    # ------------------------------ meat with, now and then, its hide still on
    sk, ft, idn, bun = get("meat", 4).T; on = np.logical_or.reduce([w for k_, w in b.is_part.items() if k_.startswith("meat")] + [np.zeros(n, bool)]); q = lerp(muscle(idn, bun), fatc, smoothstep(.45, .75, ft)); q = lerp(q, np.tile(f([.46, .46, .46]), (n, 1)) * (1 + .45 * fbm(P * f([1, .25, 1]), 420, 3, 75))[:, None], sk); red = np.clip(smoothstep(.30, .85, cav) * .8 + wet * .74 * (1 - sk * .3), 0, .95); q, s = blood(q, red, np.full(n, .78, f), None); c = np.where(on[:, None], q, c); sm = np.where(on, lerp(s, np.full(n, .42, f), sk), sm); thin = np.where(on, .7, thin); mask = np.where(on, sk * (1 - smoothstep(.15, .6, red)), mask)
    # ------------------------------ bone: ivory, stained where meat was, spongy red inside
    bv, ins = get("bone", 2).T; on = np.logical_or.reduce([w for k_, w in b.is_part.items() if k_.startswith("bone")] + [np.zeros(n, bool)]); rib = np.where(on, 1, smoothstep(.25, .6, bv)); q = ramp(big * .7 + .4 * mid + .2 * fine, (-.6, "#8f7446"), (0, "#c4ad80"), (.6, "#dccba2")); q = over(q, "#3f2016", crack * .85); q = over(q, "#8f2a20", smoothstep(.55, .05, bv + .30 * mid) * .85 * on); q = over(q, "#9c3a2c", smoothstep(.12, .6, cav) * .85 + wet * .35); q = lerp(q, ramp(mid + fine, (-.6, "#3d0808"), (0, "#8c1d18"), (.6, "#c2523e")), smoothstep(.3, .7, ins)); q, s = blood(q, np.clip(wet * smoothstep(-.1, .4, big) * .85 + .3 * rib * (~on), 0, .9), np.full(n, .58, f), None); w = rib if "cut" in a or on.any() else z0; c = lerp(c, q, w); sm = lerp(sm, s, w); thin = lerp(thin, np.full(n, .3, f), w)
    # ------------------------------ organs: 0 heart, 1 liver, 2 gut, 3 gall
    tone, det = get("organ", 2).T; on = np.logical_or.reduce([w for k_, w in b.is_part.items() if k_.startswith("organ")] + [np.zeros(n, bool)])
    if on.any():
        q0 = lerp(ramp(big + mid * .5, (-.6, "#4c0c12"), (0, "#8a1c22"), (.6, "#b8403a")), fatc, smoothstep(.02, .40, mid + .3 * big) * smoothstep(-.02, .03, P[:, 1]) * .85); q0 = over(q0, "#3a0a1c", det * .8); q1 = ramp(mid + big, (-.7, "#2f0b0a"), (0, "#5e1a14"), (.7, "#8b3324")); q2 = over(ramp(det + .5 * mid, (-.2, "#8f4a44"), (.4, "#c98577"), (1, "#e6b3a0")), "#7a1420", vein * .8 + wet * .25); q3 = ramp(mid, (-.6, "#2f3a10"), (.6, "#71801f"))
        q = np.where((tone < .5)[:, None], q0, np.where((tone < 1.5)[:, None], q1, np.where((tone < 2.4)[:, None], q2, q3))); q, s = blood(q, np.clip(smoothstep(.35, .9, cav) * .7 + wet * .28, 0, .85), np.full(n, .88, f), None); c = np.where(on[:, None], q, c); sm = np.where(on, s, sm); thin = np.where(on, .7, thin)
    on = b.is_part["gibeye"]
    if on.any():
        d = unit(get("ball", 3)); r = np.arccos(np.clip(d[:, 2], -1, 1)); an = np.arctan2(d[:, 1], d[:, 0]); fib = fbm(np.stack([np.cos(an) * 6, np.sin(an) * 6, r * 3], 1), 1.6, 3, 76); wh = over(ramp(r, (.5, "#efe6d6"), (1.6, "#e0c8b4"), (2.4, "#b5695c")), "#a3161a", smoothstep(.70, .92, fbm(np.stack([np.cos(an) * 4, np.sin(an) * 4, r * 1.5], 1), 1.7, 4, 77, "ridged")) * smoothstep(.5, 1.2, r)); ir = ramp(r / .52 + .22 * fib, (.35, "#c98a3c"), (.7, "#8a5220"), (1, "#2c1709")); ir = lerp(ir, srgb("#040203"), smoothstep(.22, .19, r)); q = lerp(ir, wh, smoothstep(.49, .54, r)); c = np.where(on[:, None], q, c); sm = np.where(on, .96, sm); thin = np.where(on, .5, thin)
    grain = blend_normals(b.nts, b.slope((.00028 * fine / k + .0003 * mid / k) * ~on + small)); nts = np.where(mine[:, None], grain, nts); occ = np.where(mine, np.clip(b.ao * 1.05, 0, 1), occ); mask = np.where(mine & (v < 1e-4) & (sk < .05), 0, mask); return np.clip(c, 0, 1), nts, occ, np.clip(thin, 0, 1), np.clip(sm, .05, .97), np.clip(mask, 0, 1)


class Together:
    """Several bakes that share one picture."""
    def __init__(self, bs): self.res = bs[0].res; self.idx = np.concatenate([b.idx for b in bs]); self.mask = np.logical_or.reduce([b.mask for b in bs])
    image = bk.Bake.image


def write(groups):
    from PIL import Image
    fur = np.asarray(Image.open(TEXTURES / "gore_atlas_A.png"), f)[..., 3] / 255; size = fur.shape[0]; G = {g.name: g for g in groups}; files = {}
    for g in groups:
        for p in g.parts:
            if p.node: files.setdefault(p.node, [(g, p.node)]); files[p.node] += [(g, p.node)] if (g, p.node) not in files[p.node] else []
    if "carcass_ribs_ripjaw" in files: files["carcass_ribs_ripjaw"] += [(G["gore_ripjaw"], "gib_ripjaw_head"), (G["gore_ripjaw"], "gib_ripjaw_tail")]
    stumps = []; total = 0
    def made(name, src, lod, W, at, mir=None):
        ps = [q for g, node in src for q in g._placed(lod, node)]; o, V, F, U, N, w = 0, [], [], [], [], []
        for v, t, u, x, vn, fn in ps:
            V.append(v - at); F.append(np.asarray(t) + o); U.append(u); N.append(mesh.normals(vn, fn)); w.append(x); o += len(v)
        V, F, U, N = np.concatenate(V).astype(f), np.concatenate(F), np.concatenate(U), np.concatenate(N); w = np.concatenate(w) if W else None
        if mir is not None: V, N, F, U, w = V * f([-1, 1, 1]), N * f([-1, 1, 1]), F[:, ::-1], U[:, ::-1], w[:, mir] if W else None
        m = glb.explode(V, F, U, N, None, w); m.update(name=name + ("_LOD1" if lod else ""), material="Gore"); uv = m["UV"]; m["C"] = np.concatenate([np.ones((len(uv), 3), f), fur[np.clip((uv[:, 1] * size).astype(int), 0, size - 1), np.clip((uv[:, 0] * size).astype(int), 0, size - 1)][:, None]], 1).astype(f); return m
    for name, src in files.items():
        if name.startswith("stump"): stumps.append(made(name, src, 0, True, 0)); stumps += [made(name[:-1] + "r", src, 0, True, 0, src[0][0].swap)] if name.endswith("_l") else []; continue
        ps = [q for g, node in src for q in g._placed(0, node)]; V = np.concatenate([q[0][q[1]].mean(1) for q in ps]); A = np.concatenate([np.linalg.norm(np.cross(q[0][q[1][:, 1]] - q[0][q[1][:, 0]], q[0][q[1][:, 2]] - q[0][q[1][:, 0]]), axis=1) for q in ps]); at = (V * A[:, None]).sum(0) / A.sum() if name.startswith("gib") else np.zeros(3) # loose pieces tumble round their middle, a carcass lies in the bind pose
        at = ABOUT.get(name, at)
        ms = [made(name, src, 0, False, at.astype(f))]; ms += [made(name, src, 1, False, at.astype(f))] if len(ms[0]["F"]) > 700 else []; glb.write(MODELS / f"{name}.glb", ms); total += len(ms[0]["F"]); print("  " + name, " / ".join(str(len(m["F"])) for m in ms), "triangles")
        if name in MIRRORED:   # the same picture, turned over
            twin = MIRRORED[name]; other = [made(twin, src, lod, False, at.astype(f), mir=slice(None)) for lod in range(len(ms))]; glb.write(MODELS / f"{twin}.glb", other); total += len(other[0]["F"]); print("  " + twin, len(other[0]["F"]), "triangles")
    glb.write(MODELS / "ape_stumps.glb", stumps, ape.BONES); print("  ape_stumps", ", ".join(f"{m['name']} {len(m['F'])}" for m in stumps), "=", sum(len(m["F"]) for m in stumps), "\n  total", total)


def sheet(path, names=None, cell=(240, 210), cols=7):
    import json, re
    import view
    from lib import look
    src = (MODELS.parents[4] / "Assets/Chum/Presentation/Contracts/Gore.cs").read_text(); names = names or list(dict.fromkeys(re.findall(r'"(gib_\w+)"', src))) + ["ape_stumps", "carcass_ribs_ripjaw", "carcass_ribs_hookmaw"]; tx = view.tex("gore_atlas"); ims = []
    for n in names: ob = view.objects(n, textures=tx, tint=view.FUR * 2.1); V = np.concatenate([o.V for o in ob]); c = (V.min(0) + V.max(0)) / 2; R = np.linalg.norm(V - c, axis=1).max(); ims.append(look.render(ob, look.camera(c, 215 if n in ("gib_fur_scrap",) else 38, 16, R * 3.7, 30), cell, look.DAY, ao_dist=float(R * .4)))
    look.sheet(ims, cols, path, names)


if __name__ == "__main__":
    if len(sys.argv) > 2 and sys.argv[1] == "sheet": sheet(sys.argv[2], sys.argv[3].split(",") if len(sys.argv) > 3 else None, *(((560, 420), 3) if len(sys.argv) > 3 else ())); sys.exit()
    res = int(sys.argv[1]) if len(sys.argv) > 1 else 2048; full = res >= 2048; t0 = time.time(); say = lambda *a: print(f"{time.time() - t0:6.1f}", *a, flush=True)
    groups = [ape_pieces(.0024 if full else .0040), ripjaw_pieces(.0020 if full else .0040), hookmaw_pieces(.026), loose_pieces()]; say("sculpted"); every = [p for g in groups for p in g.parts]; area = {}
    size = lambda p: float(np.linalg.norm(np.cross(p.V[p.F[:, 1]] - p.V[p.F[:, 0]], p.V[p.F[:, 2]] - p.V[p.F[:, 0]]), axis=1).sum() / 2) * p.density ** 2
    for p in every: area[p.node or p.name] = area.get(p.node or p.name, 0) + size(p)
    area["boneskull"] = area.pop("carcass_ribs_hookmaw")
    for p in every: k = "boneskull" if p.name == "boneskull" else p.node or p.name; p.density *= (SHARE[k] / area[k]) ** .5
    J = Model("gore_atlas", "Gore", ape.BONES); J.parts = every; J.charts(res=512, margin=1); say("packed"); bs, rows = [], []
    for g, dist, look_, hide in zip(groups, (.05, .16, .55, .04), (lambda b: ape.paint_rows(b), lambda b: theirs(ripjaw, b) + [0], lambda b: theirs(hookmaw, b) + [0], lambda b: [np.zeros((len(b.idx), 3), f), b.nts, b.ao, 0, .5, 0]), (None, ("#141d20", "#3b4a48"), ("#2c222b", "#6d5a58"), None)): b = g.bake(res, dist, 4 if full else 1); rows.append(paint(b, look_(b), g.name, hide, np.array([str(p.node) for p in g.parts])[b.part])); g.high = None; bs.append(b); say(g.name)
    c, nts, occ, thin, sm, mask = (np.concatenate(q) for q in zip(*rows)); bk.write_set(Together(bs), TEXTURES, "gore_atlas", c, nts, 0, occ, thin, sm, alpha=mask); say("textures")
    carcass(groups[3], "carcass_ribs_ripjaw", ripjaw.BODY, np.arange(-.40, -1.10, -.083), (-.39, -1.06), 1.0, 5, lost=((2, -1), (6, 1))); carcass(groups[3], "carcass_ribs_hookmaw", hookmaw.TRUNK, np.arange(-1.0, -6.0, -.33), (-.95, -4.3), 4.1, 6, lost=((3, 1), (4, 1), (8, -1)))
    hook = next(p for p in groups[2].parts if p.name == "hook"); q = copy.copy(hook); q.node, q.template, r = "carcass_ribs_hookmaw", True, np.random.default_rng(8); big = sorted((t for t in hookmaw.teeth() if t[0] is not hookmaw.NEEDLE), key=lambda t: -t[3])[:26]; q.copies = [(parts.tooth(b, d, L, R, bend, side, *hookmaw.HOOK, broken=br, rng=r)[0], rigid(len(q.V), "root", groups[2].names), False) for _, b, d, L, R, bend, side, br, _ in big]; groups[2].parts.append(q); write(groups); say("done")
