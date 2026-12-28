"""LEVIATHAN: forty metres of armoured eel with a crown of horns and a mouth that opens four ways.

Head and jaws have a texture of their own. The body is one stretch of hide that tiles along the spine and is laid end to end, and the
plates, sail, horns and gill sacs are patterns as well: that is what keeps the hide sharp when it slides past the raft at arm's length.
"""
import sys
import numpy as np
from lib import mesh, parts, sdf
from lib.bake import blend_normals, lerp, smoothstep, srgb, write_set
from lib.build import TEXTURES, Model, chain, rigid
from lib.detail import displace, pits, warts
from lib.mesh import unit
from lib.native import decimate, fbm, worley
from lib.paint import blood, hsv_jitter, over, ramp, tint
from lib.sdf import ell, loft, rot, tube

f = np.float32; V3 = lambda *a: np.array(a, float)
NECK, SPINE, TAIL = [-1.4, -2.9, -4.4, -5.9], [-7.3 - 1.03 * i for i in range(28)], -36.1
BONES = [("root", None, (0, 0, 0)), ("head", "root", (0, 0, 0)), ("jaw_top", "head", (0, .62, .80)), ("jaw_bottom", "head", (0, -.62, .70)), ("jaw_l", "head", (.98, -.02, .75)), ("jaw_r", "head", (-.98, -.02, .75)), ("eye_l", "head", (1.15, .75, 1.50)), ("eye_r", "head", (-1.15, .75, 1.50)), ("horn_l", "head", (.72, 1.20, -.55)), ("horn_r", "head", (-.72, 1.20, -.55))] + \
        [(f"neck{i + 1}", f"neck{i}" if i else "root", (0, 0, z)) for i, z in enumerate(NECK)] + [(f"spine{i + 1}", f"spine{i}" if i else "neck4", (0, 0, z)) for i, z in enumerate(SPINE)] + [("tail", "spine28", (0, 0, TAIL))]
NAMES = [b[0] for b in BONES]; POS = {b[0]: V3(*b[2]) for b in BONES}
LINK = 7.14 # length of the stretch of hide that repeats
girth = lambda z: np.interp(-np.asarray(z, float), [0, 1.5, 5, 12, 20, 28, 33, 35.6, 36.45, 37.0], [1.40, 1.43, 1.50, 1.34, 1.10, .84, .62, .43, .27, .02])
spine = lambda z: chain(-np.asarray(z, float), [0] + [-q for q in NECK + SPINE + [TAIL]], ["head"] + [f"neck{i + 1}" for i in range(4)] + [f"spine{i + 1}" for i in range(28)] + ["tail"], NAMES, .95)

# the closed muzzle: z, middle, half width, up, down. Four planes cut it into petals.
MUZZLE = np.array([(.55, .0, 1.28, 1.12, 1.06), (1.2, .02, 1.20, 1.03, 1.00), (1.9, .05, 1.01, .88, .90), (2.6, .05, .76, .67, .70), (3.2, .01, .47, .43, .46), (3.52, -.04, .22, .22, .22), (3.64, -.05, .05, .05, .05)])
SPLIT = np.radians(36); mid = lambda z: np.interp(z, MUZZLE[:, 0], MUZZLE[:, 1]).astype(f)
def muzzle(k=1.0, z1=9): return loft([(z, 0, c, w * k, u * k, d * k, 2.2) for z, c, w, u, d in MUZZLE if z < z1])
def on_muzzle(z, a, k=1.0): c, w, u, d = (np.interp(z, MUZZLE[:, 0], MUZZLE[:, i]) for i in range(1, 5)); return V3(np.cos(a) * w * k, c + np.sin(a) * (u if np.sin(a) > 0 else d) * k, z)
MOUTH = muzzle(.70, 3.3); GULLET = loft([(-1.15, 0, 0, .05, .05, .05, 2), (-1.0, 0, 0, .34, .34, .34, 2), (-.4, 0, 0, .60, .58, .58, 2), (.3, 0, 0, .82, .74, .74, 2.1), (.75, 0, 0, 1.05, .91, .89, 2.2), (1.2, 0, .02, 1.20, 1.04, 1.01, 2.2), (1.7, 0, .03, 1.24, 1.08, 1.06, 2.2)])
HORN, FANG = (8, 8), (6, 4)


def skull(h):
    S = sdf.Sculpt([0, -1.75, -2.0], [2.05, 1.95, 2.15], h, half=True); S.add(loft([(-1.85, 0, 0, 1.38, 1.40, 1.36, 2.1), (-1.70, 0, 0, 1.52, 1.54, 1.48, 2.1), (-1.0, 0, .02, 1.50, 1.50, 1.42, 2.1), (-.2, 0, .04, 1.56, 1.50, 1.38, 2.1), (.6, 0, .04, 1.48, 1.36, 1.28, 2.2), (1.15, 0, .03, 1.34, 1.18, 1.14, 2.2), (1.42, 0, .03, 1.27, 1.11, 1.08, 2.2)]))
    S.add(ell([1.02, .74, 1.20], [.46, .44, .74], rot(-6, 14, 0)), .14, both=True); S.add(tube([[.30, 1.12, 1.62], [.72, 1.22, 1.72], [1.16, 1.16, 1.60], [1.46, 1.06, 1.05], [1.60, .98, .30], [1.52, .92, -.6]], [.10, .17, .21, .25, .22, .12]), .12, both=True); S.add(tube([[0, 1.13, 1.40], [0, 1.42, .75], [0, 1.60, -.1], [0, 1.55, -1.1]], [.10, .20, .24, .16]), .20)
    S.add(tube([[1.12, .34, 1.72], [1.40, .28, 1.20], [1.56, .12, .45], [1.52, -.10, -.4]], [.10, .15, .20, .16]), .12, both=True); S.add(ell([1.24, -.52, .30], [.40, .46, .95]), .18, both=True); S.add(tube([[.45, -1.10, 1.25], [.62, -1.24, .5], [.60, -1.30, -.5]], [.10, .16, .14]), .14, both=True)
    S.sub(ell([1.30, .77, 1.60], [.30, .215, .36], rot(0, 42, 0)), .05, both=True); S.sub(ell([1.62, .52, .35], [.24, .20, .50]), .12, both=True); S.sub(ell([1.60, -.06, -.95], [.18, .30, .34]), .14, both=True); S.sub(ell([.62, 1.40, .55], [.30, .16, .60]), .20, both=True); S.sub(GULLET, .05); return S.mesh()


def petal(kind, h):
    """top, bottom or side (left): a wedge of the muzzle, hollowed out, with a hooked tip."""
    s, c = np.float32(np.sin(SPLIT)), np.float32(np.cos(SPLIT)); side = kind == "side"; S = sdf.Sculpt([0, -1.35, .45], [1.45, 1.45, 4.0], h, half=not side); S.add(muzzle()); up = 1 if kind == "top" else -1
    if side: S.puff([[1.2, 0, 1.1], [1.0, 0, 1.8], [.7, 0, 2.6]], [.35, .3, .2], .07)
    else: S.add(tube([[0, up * 1.00, .9], [0, up * .95, 1.9], [0, up * .66, 2.8], [0, up * .30, 3.42]], [.16, .15, .13, .12]), .12); S.puff([[.62, up * .85, 1.2], [.50, up * .70, 2.1]], [.28, .2], .06, both=True)
    S.sub(MOUTH, .05); lo, hi = f([-9] * 3), f([9] * 3)
    if side: S.sub((lambda x, y, z: x * s - np.abs(y - mid(z)) * c - f(.022), lo, hi), .035)
    else: S.sub((lambda x, y, z: (y - mid(z)) * f(up) * c - np.abs(x) * s, lo, hi), .035)
    if kind == "top": S.add(tube([[0, .16, 3.36], [0, .02, 3.70], [0, -.24, 3.86], [0, -.52, 3.80]], [.17, .15, .10, .02]), .08); S.sub(tube([[.17, .62, 2.96], [.20, .52, 3.16], [.15, .38, 3.30]], [.03, .06, .03]), .03, both=True)
    elif kind == "bottom": S.add(tube([[.13, -.20, 3.30], [.17, -.12, 3.62], [.16, .10, 3.72]], [.12, .08, .015]), .06, both=True)
    else: S.add(tube([[.36, 0, 3.10], [.36, .0, 3.42], [.24, 0, 3.62], [.10, 0, 3.66]], [.12, .11, .07, .015]), .07)
    return S.mesh()


def armour(V, F, seed, inner, cell=.52):
    """Fused plates with worn rims, pits and cracks outside, ribbed wet flesh inside. inner: 0..1."""
    q = V + .10 * np.stack([fbm(V, 1.6, 3, seed + 20 + i) for i in range(3)], 1); a, b, i = worley(q.astype(f), 1 / cell, 1, seed); rim = smoothstep(0, .10, b - a); a, b, j = worley(V, 1 / .125, 1, seed + 1); sc = smoothstep(0, .05, b - a); crack = smoothstep(.84, .96, fbm(V, 1.1, 4, seed + 2, "ridged")); out = 1 - inner
    h = out * (.060 * rim * (.5 + .5 * i) + .013 * sc + .035 * fbm(V, 1.5, 4, seed + 3) + .009 * fbm(V, 9, 4, seed + 4) - .040 * crack - .022 * pits(V, 3.2, .10, seed + 5) + .020 * smoothstep(.6, .9, fbm(V * f([1, 1, .4]), 4, 3, seed + 6, "ridged"))) + inner * (.024 * np.sin((V[:, 2] + .25 * fbm(V, 1.4, 2, seed + 7)) * 2 * np.pi / .17) + .014 * fbm(V, 8, 3, seed + 8))
    return displace(V, F, h), np.stack([i, rim, inner, crack], 1)


def scales(u, z, pu, pz):
    """Overlapping scales, free edge towards the tail. Returns height, how far inside its scale a point is, and the scale's number."""
    r = np.floor(z / pz + 1e-6); k = np.floor(u / pu + (r % 2) * .5); a, b = u / pu + (r % 2) * .5 - k - .5, z / pz - r; e = 1 - smoothstep(.36, .50, np.hypot(a, np.maximum(b - .52, 0) * 1.04)); n = np.sin(k * 12.9898 + (r % round(LINK / pz)) * 78.233) * 43758.5; return e * (.30 + .70 * b), e, n - np.floor(n)


def tiled(P, fn, on=True):
    """A pattern that meets itself again after LINK metres."""
    w = smoothstep(.70, 1.0, -P[:, 2] / LINK) * on; q = fn(P); k = w > 0
    if k.any(): q = np.array(q); q[k] = q[k] * (1 - w[k]) + fn(P[k] + f([0, 0, LINK])) * w[k]
    return q


def build(h=.022):
    m = Model("leviathan", "Leviathan", BONES); n = NAMES; r = np.random.default_rng(12)
    # ------------------------------ head: skull and four petals
    for name, (V, F), bone, target, seed in (("skull", skull(h), "head", 3700, 1), ("jawtop", petal("top", h * .9), "jaw_top", 1250, 40), ("jawbot", petal("bottom", h * .9), "jaw_bottom", 1200, 70), ("jawside", petal("side", h * .9), "jaw_l", 900, 100)):
        V = mesh.relax(V, F, 3); V, F = mesh.biggest(V, F); x, y, z = V.T; yy = y - mid(z); wedge = np.abs(np.abs(yy) * np.cos(SPLIT) - np.abs(x) * np.sin(SPLIT)); inn = smoothstep(.055, .012, GULLET[0](x, y, z)) if name == "skull" else np.maximum(smoothstep(.055, .012, MOUTH[0](x, y, z)), smoothstep(.055, .03, wedge) * (muzzle(.985)[0](x, y, z) < 0) * .8); inn = np.clip(inn, 0, 1).astype(f); H, A = armour(V, F, seed, inn)
        eye = np.exp(-(np.linalg.norm(np.stack([np.abs(x), y, z], 1) - POS["eye_l"], axis=1) / .5) ** 2) if name == "skull" else 0; lv, lt, _ = decimate(V, F, target, (1 + 1.6 * smoothstep(-.8, 1.2, z) + 2.0 * eye) * (1 - .5 * inn)); N = mesh.face_normals(lv, lt); c = lv[lt].mean(1); ins = (GULLET if name == "skull" else MOUTH)[0](*c.T) < .05; lab = np.abs(N).argmax(1) * 2 + (np.take_along_axis(N, np.abs(N).argmax(1)[:, None], 1)[:, 0] > 0)
        m.add(name, lv, lt, rigid(len(lv), bone, n), charts=np.where(ins, lab + 6, lab), cage=.11, density=.95 if name == "skull" else 1.1, hi=[dict(V=H, F=F, attr=dict(head=A))], mirror=name == "jawside", lod=.25, ao_dist=.55)
    V, F, U = parts.eye(POS["eye_l"] + [.02, 0, 0], .235, (.80, .05, .62), 14, 7); m.add("eye", V, F, rigid(len(V), "eye_l", n), U, mirror=True, density=2.0, cage=.015, hi=[dict(V=V, F=F, N=unit(V - POS["eye_l"] - [.02, 0, 0]).astype(f), attr=dict(eye=np.ones(len(V), f)))], lod=.4)
    # ------------------------------ patterns: horns and fangs
    def cone(name, kind, L, R, places, lod, density, rings):
        V1, F1 = parts.tooth([0, 0, 0], [0, 1, 0], L, R, .28, [0, 0, 1], *kind); F2 = parts.outward(V1, F1, V1.mean(0)); U = parts.tooth_uv(*kind, 2 * np.pi * R, L); U = U if F2 is F1 else U[:, ::-1]; v, t = parts.tooth([0, 0, 0], [0, 1, 0], L, R, .28, [0, 0, 1], 64, 110); g = np.append(np.repeat(np.linspace(0, 1, 111)[:-1] ** .9, 64), 1).astype(f); q = v * f([1, .15, 1])
        d = R * (.10 * fbm(q, 2.2 / R, 4, 5) + .05 * fbm(v, 1.5 / R, 3, 6)) + (R * .13 * (1 - g) ** .7 * np.abs(np.sin(g * 34 + fbm(v, .8 / R, 2, 7))) ** .6 if rings else 0); cp = []
        for b, dr, ln, rad, bend, sd, bone, br in places: cp.append((parts.tooth(b, dr, ln, rad, bend, sd, *kind, broken=br, rng=r)[0], rigid(len(V1), bone, n), False))
        p = m.add(name, V1, F2, rigid(len(V1), "head", n), U, copies=cp, density=density, cage=R * .5, hi=[dict(V=displace(v, t, d), F=t, attr={name: g})], lod=lod, ao_dist=R); p.template = True
    H = []
    for sg in (1, -1):
        q = lambda x, y, z: V3(sg * x, y, z); h_ = "horn_l" if sg > 0 else "horn_r"
        H += [(q(.72, 1.10, -.45), q(.34, .42, -1), 3.7, .33, .30, V3(0, 1, 0), h_, 0), (q(1.16, .80, -.62), q(.72, .20, -1), 2.6, .25, .34, V3(0, 1, 0), "head", 0 if sg > 0 else .35), (q(1.38, .16, -.70), q(.90, -.04, -1), 1.9, .21, .34, q(-.3, .5, 0), "head", 0), (q(1.24, -.55, -.62), q(.72, -.42, -1), 1.5, .18, .30, V3(0, 1, 0), "head", 0), (q(.26, 1.42, -.70), q(.10, .62, -1), 1.9, .20, .32, V3(0, 1, 0), "head", 0),
              (q(1.10, 1.24, 1.42), q(.32, .85, -.75), .75, .13, .3, V3(0, .3, -1), "head", 0), (q(1.52, 1.02, .75), q(.70, .60, -.9), .95, .15, .3, V3(0, 1, 0), "head", 0), (q(.34, -.80, 2.35), q(.12, -1, -.45), .62, .11, .3, V3(0, 0, -1), "jaw_bottom", 0), (q(.52, -.94, 1.60), q(.22, -1, -.5), .85, .14, .3, V3(0, 0, -1), "jaw_bottom", 0), (q(1.06, .0, 1.75), q(1, .05, -.75), .62, .12, .3, V3(0, 0, -1), "jaw_l" if sg > 0 else "jaw_r", 0)]
    cone("horn", HORN, 1.9, .20, H, .2, 1.0, True); T = []
    for sg in (1, -1):
        for up, bone in ((1, "jaw_top"), (-1, "jaw_bottom")):
            for i, z in enumerate(np.linspace(1.42, 3.22, 8)): z = z + r.uniform(-.06, .06); a = up * (SPLIT + .05); b = on_muzzle(z, a, .95) * [sg, 1, 1]; L = (1.05 if i in (3, 6) else np.interp(z, [1.4, 3.3], [.40, .62])) * r.uniform(.85, 1.15); T.append((b, V3(sg * np.sin(SPLIT) * .85, -up * np.cos(SPLIT), .10) + r.uniform(-.1, .1, 3), L, L * .125 + .015, .26, V3(-sg, 0, -.3), bone, .4 if r.random() < .1 else 0))
        for e in (1, -1):
            for z in np.linspace(1.35, 3.1, 6): b = on_muzzle(z + r.uniform(-.06, .06), e * (SPLIT - .17), .74) * [sg, 1, 1]; L = r.uniform(.30, .46); T.append((b, V3(-sg, -e * .35, .25) + r.uniform(-.15, .15, 3), L, L * .13 + .012, .3, V3(0, 0, -1), "jaw_l" if sg > 0 else "jaw_r", 0))
    for z, R0, k, L in ((1.02, .98, 15, .50), (.38, .76, 13, .42)): # two rings of teeth down the throat
        for a in np.arange(k) * 2 * np.pi / k + r.uniform(0, 1): d = V3(np.cos(a), np.sin(a) * .88, 0); T.append((d * R0 + [0, .01, z], -d + V3(0, 0, .42), L * r.uniform(.8, 1.2), .062, .35, V3(0, 0, -1), "head", 0))
    cone("fang", FANG, .62, .085, T, .12, 1.25, False)
    # ------------------------------ body: one tile of hide, half the girth, laid end to end and mirrored
    A, Zs = np.radians(np.linspace(-90, 90, 11)), np.linspace(0, LINK, 14); R0 = 1.42; at = lambda t, z: np.stack([np.cos(t) * R0, np.sin(t) * R0, -z], 1); g = lambda a, z: [q.ravel() for q in np.meshgrid(a, z)]; t, z = g(A, Zs); V = at(t, z).astype(f); F = mesh.grid(11, 14, False); F = F if (mesh.face_normals(V, F) * V[F].mean(1) * [1, 1, 0]).sum() > 0 else F[:, ::-1]; U = np.stack([t * R0, z], 1)[F].astype(f)
    a, s = g(np.radians(np.linspace(-90, 90, 330)), np.linspace(0, LINK, 640)); hv = at(a, s).astype(f); hf = mesh.grid(330, 640, False); hf = hf if (mesh.face_normals(hv, hf) * hv[hf].mean(1) * [1, 1, 0]).sum() > 0 else hf[:, ::-1]; wob = tiled(hv, lambda P: fbm(P, .9, 3, 131)) * .16; d = np.degrees(a) + wob * 40
    back, belly = smoothstep(30, 44, d), smoothstep(-34, -46, d); h1, e1, i1 = scales(a * R0, s, .46, LINK / 14); h2, e2, i2 = scales(a * R0, s, .235, LINK / 26); b = (s / (LINK / 18)) % 1; h3, e3 = b * smoothstep(1, .88, b), smoothstep(1, .86, b) * smoothstep(0, .05, b); mix = lambda p, q, w: lerp(lerp(q, p, back), w, belly); e, i = mix(e1, e2, e3), mix(i1, i2, i2 * .3 + .35)
    rel = mix(h1 * .085, h2 * .042, h3 * .055) + tiled(hv, lambda P: fbm(P, 1.4, 4, 132)) * .035 + tiled(hv, lambda P: fbm(P, 11, 3, 133)) * .006; p = m.add("trunk", V, F, rigid(len(V), "root", n), U, density=.66, cage=.13, hi=[dict(V=displace(hv, hf, rel), F=hf, N=None, attr=dict(hide=np.stack([e, i, back, belly], 1)))], lod=.36, ao_dist=.16); del p.hi[0]["N"]; p.template = True
    def tube_at(t, z): q = girth(z); return np.stack([np.cos(t) * q * .95, np.sin(t) * q * np.where(np.sin(t) > 0, 1.0, .94), z], 1)
    for k in range(5): zz = -1.30 - k * LINK - z; P = tube_at(t, zz); N = np.cross(tube_at(t + 1e-3, zz) - P, tube_at(t, zz + 1e-3) - P); N = unit(N * np.sign((N * P * [1, 1, 0]).sum(1))[:, None]).astype(f); P = P.astype(f); W = spine(zz); p.copies += [(P, W, False, N), (P * f([-1, 1, 1]), W, True, N * f([-1, 1, 1]))]
    # ------------------------------ plates: overlapping, in two rows on each side of the sail, and a ruff behind the skull
    S = sdf.Sculpt([-.75, -.25, -1.3], [.75, .75, .95], .02); S.add(loft([(-1.0, 0, .30, .05, .03, .03, 2), (-.72, 0, .22, .28, .08, .06, 2), (-.2, 0, .11, .54, .11, .07, 2.2), (.3, 0, .02, .60, .10, .07, 2.2), (.7, 0, -.05, .42, .06, .06, 2), (.82, 0, -.07, .10, .03, .03, 2)])); S.add(tube([[0, .02, .70], [0, .19, .05], [0, .36, -.6], [0, .56, -1.16]], [.03, .085, .08, .012]), .07); V, F = S.mesh(); V = mesh.relax(V, F, 3); lv, lt, _ = decimate(V, F, 44); w = np.abs(V[:, 0]) / np.interp(V[:, 2], [-1, -.72, -.2, .3, .7, .82], [.08, .28, .54, .60, .42, .10])
    N = mesh.face_normals(lv, lt); hv = displace(V, F, .022 * fbm(V * f([1, 1, .35]), 5, 4, 140) + .010 * fbm(V, 16, 3, 141) - .030 * smoothstep(.86, .97, fbm(V, 2.6, 3, 142, "ridged")) - .02 * pits(V, 7, .06, 143)); C = []
    def lay(ang, z, s, bone=None, r_=None, tilt=0): R = rot(0, 0, -ang) @ rot(tilt, 0, 0); q = girth(z) * .97 if r_ is None else r_; v = (lv * s) @ R.T + [np.sin(np.radians(ang)) * q, np.cos(np.radians(ang)) * q, z]; C.append((v.astype(f), spine(np.full(len(v), z)) if bone is None else rigid(len(v), bone, n), False))
    for sg in (1, -1):
        for i in range(31): z = -2.6 - 1.08 * i; lay(sg * 25, z, girth(z) / 1.45 * r.uniform(.92, 1.08) * 1.02)
        for i in range(21): z = -2.1 - 1.08 * i; lay(sg * 61, z, girth(z) / 1.45 * r.uniform(.80, .98) * .92)
        for i in range(4): lay(sg * 96, -1.35 - 1.9 * i, .72, tilt=8) # hoods over the gill sacs
        for a in (0, 34, 66, 98, 130)[(sg < 0):]: lay(sg * a, -1.42, 1.12, "head", 1.44, 14)
    p = m.add("plate", lv, lt, rigid(len(lv), "root", n), charts=(N[:, 1] > -.15).astype(int), density=.95, cage=.07, hi=[dict(V=hv, F=F, attr=dict(plate=np.stack([np.ones(len(V)), np.clip(w, 0, 1)], 1)))], copies=C, lod=.2, ao_dist=.2); p.template = True
    # ------------------------------ gill sacs
    V, F, U = mesh.ball((0, 0, 0), 1.0, 12, 8, (1, 0, 0)); sz = f([.40, .47, .66]); V = V * sz; ch = (V[F].mean(1)[:, 0] < 0).astype(int); v2, f2, _ = mesh.ball((0, 0, 0), 1.0, 150, 100, (1, 0, 0)); v2 = v2 * sz; vn = smoothstep(.76, .95, fbm(v2, 2.6, 4, 150, "ridged")); p = m.add("sac", V, F, rigid(len(V), "root", n), U * .5 * np.pi + ch[:, None, None] * f([2.4, 0]), ch, density=1.0, cage=.06, hi=[dict(V=displace(v2, f2, .022 * vn + .020 * fbm(v2, 3.5, 3, 151) + .012 * warts(v2, .10, 152, .5)), F=f2, attr=dict(sac=np.stack([np.ones(len(v2)), vn], 1)))], lod=.25, ao_dist=.05); p.template = True
    for i in range(4): c = V3(1.20, -.12, -1.95 - 1.9 * i); s = 1.05 - .07 * i; W = spine(V[:, 2] * s + c[2]); p.copies += [((V * s + c).astype(f), W, False), ((V * s + c).astype(f) * f([-1, 1, 1]), W, True)]
    # ------------------------------ sail in torn stretches, paddle tail
    z = np.linspace(0, -5.4, 6); L = np.array([1.5, 2.2, 2.5, 2.35, 2.0, 1.4]); an = np.radians([24, 30, 35, 40, 45, 52]); roots = np.stack([z * 0, z * 0 - .15, z], 1); fan = parts.Fan(roots, roots + np.stack([r.uniform(-.14, .14, 6), np.cos(an) * L, -np.sin(an) * L], 1), [[0, .10, .28]] * 6, [.085, .095, .095, .09, .08, .07], [(.40, .58), (.30, .66, .42), (.55, .35), (.70, .45), (.38, .60)], billow=.07, seed=5); q = fan.build([0, .35, .7, 1], wrinkle=.014, plane=True); cp = []
    for z0, sy, sz_ in ((-5.2, 1.0, 1.0), (-11.3, 1.08, 1.0), (-17.4, .92, 1.0), (-23.5, .72, .95), (-29.2, .50, .85)):
        for k in ("A", "B"): v = q[k] * f([1, sy, sz_]) + f([0, 0, z0]); v[:, 1] += girth(v[:, 2]) * .98; cp.append((v.astype(f), spine(v[:, 2]), k == "B"))
    p = m.add("sail", q["A"], q["F"], rigid(len(q["A"]), "root", n), q["uv"], cage=.08, copies=cp, hi=[q["hi"]], lod=.5, density=.5, ao_dist=.2); p.template = True
    # The fluke: a swept crescent, torn between the spines.
    roots = np.array([[0, .40, -35.1], [0, .36, -35.6], [0, .27, -36.1], [0, .15, -36.6], [0, .0, -36.9], [0, -.13, -36.6], [0, -.24, -36.1], [0, -.33, -35.6], [0, -.38, -35.1]]); tips = np.array([[0, 2.55, -38.0], [.06, 2.15, -38.75], [-.05, 1.50, -38.70], [.04, .82, -38.40], [0, .15, -38.20], [-.04, -.46, -38.32], [.05, -1.08, -38.55], [0, -1.62, -38.65], [0, -2.00, -37.95]])
    bend = [[0, .36, .30], [0, .24, .14], [0, .10, .04], [0, .03, 0], [0, 0, 0], [0, -.03, 0], [0, -.09, .04], [0, -.20, .11], [0, -.29, .24]]
    q = parts.Fan(roots, tips, bend, [.100, .064, .050, .045, .042, .045, .048, .060, .084], [(.12, .30, .10), (.22, .46, .18), (.14, .24, .40), (.34, .17, .12), (.13, .21, .38), (.17, .48, .22), (.27, .15, .13), (.12, .36, .15)], billow=.05, seed=6).build([0, .24, .50, .77, 1], wrinkle=.012, plane=True); W = spine(np.maximum(q["A"][:, 2], -37)); m.add("fluke", q["A"], q["F"], W, q["uv"], cage=.07, copies=[(q["B"], W, True)], hi=[q["hi"]], lod=.5, density=.5, ao_dist=.2)
    return m


def paint(b, name="leviathan", folder=TEXTURES):
    P, a, is_ = b.P, b.a, b.is_part; n = len(P); z0 = np.zeros(n, f); get = lambda k, w=1: a[k] if k in a else (np.zeros((n, w), f) if w > 1 else z0); ao = b.ao; cav = 1 - ao; cur = b.curvature(2); any_ = lambda *k: np.logical_or.reduce([is_[i] for i in k]); tr = is_["trunk"]; z = P[:, 2]
    N_ = lambda fr, o, s, mode="fbm": tiled(P, lambda q: fbm(q, fr, o, s, mode), tr); lo, md, hi_, gr = N_(.8, 4, 31), N_(2.6, 4, 32), N_(9, 4, 33), N_(26, 3, 34); vein = smoothstep(.84, .96, N_(2.2, 4, 35, "ridged"))
    # ------------------------------ hide: blue-black back, slate plates worn pale on their rims, dirty bone belly
    dark = ramp(lo * .7 + md * .5, (-.6, "#070c11"), (0, "#14202b"), (.6, "#24383f")); slate = ramp(md * .7 + hi_ * .5, (-.6, "#16262e"), (0, "#2c4450"), (.6, "#4d6a6e")); pale = ramp(md * .6 + hi_ * .4 + lo * .3, (-.6, "#5f6a5f"), (0, "#8e9a8f"), (.6, "#bfc4ae")); moss = srgb("#4a5a33")
    e, i, bk, bl = get("hide", 4).T; q = lerp(lerp(dark, slate, .30 + .5 * smoothstep(.2, .9, i)), slate, bk * .7); q = lerp(q, pale, bl); q = q * (.72 + .56 * i)[:, None]; q = lerp(q, q * .28, (1 - smoothstep(.05, .6, e)) * .9); q = lerp(q, srgb("#93a7a0"), smoothstep(.35, 1.1, cur) * .42 * (1 - bl * .5)); c = q; sm = .60 + .14 * md - .20 * (1 - e); thin = np.full(n, .10, f) + .2 * bl
    i, rim, ins, crack = get("head", 4).T; hd = any_("skull", "jawtop", "jawbot", "jawside"); q = lerp(dark, slate, smoothstep(.15, .85, i)) * (.75 + .5 * i)[:, None]; under = smoothstep(.1, -.55, b.N[:, 1]) * hd; q = lerp(q, pale, under * .65); q = lerp(q, q * .25, (1 - rim) * .75); q = lerp(q, srgb("#a7b3a4"), smoothstep(.25, 1.1, cur) * .60); q = over(q, "#05080b", crack * .8); c = np.where(hd[:, None], q, c); sm = np.where(hd, .56 + .14 * md + .1 * rim, sm)
    v, w = get("plate", 2).T; pl = is_["plate"]; q = lerp(slate, dark, np.full(n, .35, f)) * (1 + .5 * hi_)[:, None]; q = lerp(q, srgb("#b4bca6"), np.clip(smoothstep(.72, 1.0, w) * .75 + smoothstep(.2, 1.0, cur) * .5 + smoothstep(-.7, -1.1, z) * .7, 0, 1)); c = np.where(pl[:, None], q, c); sm = np.where(pl, .52 + .16 * md, sm)
    skin = tr | hd | pl; c = lerp(c, moss * (1 + .8 * hi_)[:, None], smoothstep(.18, .62, lo + .5 * hi_) * .45 * skin * (1 - ins)); c = lerp(c, srgb("#c9c6b0"), smoothstep(.52, .64, md + .30 * gr) * np.where(hd, .18, .40) * skin * (1 - ins)); c = np.where(skin[:, None], hsv_jitter(c, md * 1.5, lo * .4, gr * .30), c)
    # ------------------------------ mouth: liver red at the lips, and an ember glow far down the throat
    deep = smoothstep(2.2, -.4, z); fl = ramp(md * .7 + .3 * cur - deep * .9, (-1.0, "#100304"), (-.4, "#3d0c12"), (0, "#7a1f27"), (.45, "#b4544a")); fl = lerp(fl, srgb("#24060c"), vein * .7); c = lerp(c, fl, smoothstep(.25, .7, ins)); sm = lerp(sm, np.full(n, .86, f), ins); thin = np.maximum(thin, ins * .9); E = srgb("#ff6a2b") * (ins * smoothstep(1.3, -.7, z) * (.35 + .65 * smoothstep(-.3, .5, cur + md)) * (1 - vein * .8) * .85)[:, None]; gland = ins * smoothstep(1.6, 1.2, z)
    # ------------------------------ sacs
    v, vn = get("sac", 2).T; on = is_["sac"]; core = smoothstep(-.10, .42, P[:, 0]); q = ramp(core + .35 * md - .25 * vn, (-.2, "#3a0d08"), (.35, "#a8330f"), (.8, "#ff7a35"), (1.2, "#ffc47a")); q = lerp(q, srgb("#240806"), vn * .75); c = np.where(on[:, None], q, c); E = np.where(on[:, None], q * (.45 + .75 * core)[:, None], E); gland = np.where(on, 1, gland); sm = np.where(on, .90, sm); thin = np.where(on, 1, thin)
    # ------------------------------ horn, fang, fins
    u = get("horn"); on = is_["horn"]; st = fbm(P * f([16, 1.6, 16]), 1, 3, 57); q = ramp(u + .12 * st, (0, "#14110f"), (.35, "#3a322a"), (.75, "#8a7a5e"), (1, "#d6c7a2")) * (1 + .35 * st)[:, None]; q = lerp(q, q * .35, smoothstep(.2, .8, cav)); q = lerp(q, srgb("#a99a7c"), smoothstep(.3, 1.1, cur) * .4); c = np.where(on[:, None], q, c); sm = np.where(on, .58, sm); thin = np.where(on, .1 * u, thin)
    u = get("fang"); on = is_["fang"]; st = fbm(P * f([40, 4, 40]), 1, 3, 58); q = ramp(u + .12 * st, (0, "#4a1712"), (.10, "#6d5030"), (.4, "#b39a68"), (.75, "#ddd0a8"), (1, "#f0e9d6")) * (1 + .25 * st)[:, None]; q = over(q, "#6e0d10", smoothstep(.34, 0, u + st * .2) * .6); c = np.where(on[:, None], q, c); sm = np.where(on, .74 + .12 * u, sm); thin = np.where(on, .25 * u, thin)
    fn = any_("sail", "fluke"); nr, al, ed = a["fin"].T if "fin" in a else (z0,) * 3; ray = fbm(np.stack([P[:, 0] * 3, nr * 22, al * 2], 1), 1, 3, 51); q = ramp(al + .25 * ray + .3 * md, (0, "#0f181e"), (.5, "#2a3a40"), (.85, "#5a4038"), (1.05, "#a3603c")) * (1 + .4 * ray)[:, None]; q = over(q, "#5b1a12", vein * .55); wob = nr + .012 * fbm(np.stack([nr * 6, al * 3, z * .5], 1), 1, 2, 55); fork = smoothstep(.40, .60, al + .10 * md); comb = lambda k: .5 + .5 * np.cos(2 * np.pi * wob * k)
    soft = lerp(smoothstep(.55, .95, comb(4)), smoothstep(.45, .92, comb(8)), fork) * smoothstep(.06, .14, nr) * (.5 + .5 * smoothstep(-.4, .3, hi_)) * fn; q = q * (1 - .32 * smoothstep(.45, .05, soft) * smoothstep(.06, .14, nr))[:, None]; q = lerp(q, ramp(al, (0, "#2a383d"), (.55, "#5f6656"), (1, "#ab9a74")), soft * .42) # soft rays that fork on their way out
    sp = smoothstep(.12, .04, nr); q = lerp(q, ramp(al + .3 * hi_, (0, "#1b2226"), (.5, "#6b6a58"), (1, "#c9bb98")), sp * .9); c = np.where(fn[:, None], q, c); sm = np.where(fn, .58, sm); thin = np.where(fn, 1 - sp * .8, thin)
    c = np.where((skin & ~on)[:, None], tint(c, "#1d2a33", smoothstep(.25, .9, cav) * .85), c); red = hd * smoothstep(.02, .30, ins) * smoothstep(.75, .25, ins) * smoothstep(-.2, .4, md) + hd * smoothstep(.35, .75, md + .4 * hi_) * smoothstep(1.6, 2.6, z) * .7; c, sm = blood(c, np.clip(red, 0, 1) * .7, sm, None)
    # ------------------------------ eyes: a slit in a furnace door
    on = is_["eye"]; ctr = POS["eye_l"] + [.02, 0, 0]; D = (P - ctr.astype(f)) / f(.235); ax = unit(V3(.80, .05, .62)).astype(f); sd = unit(np.cross([0, 1, 0], ax)).astype(f); up = np.cross(ax, sd); X_, Y_ = D @ sd, D @ up; rr = np.hypot(X_, Y_); an = np.arctan2(Y_, X_); fib = fbm(np.stack([np.cos(an) * 7, np.sin(an) * 7, rr * 2.4], 1), 1.6, 3, 60); ir = ramp(rr / .78 + .25 * fib, (0, "#fff0b0"), (.35, "#ffc84a"), (.75, "#d9641a"), (1, "#3a0f06")); ir = lerp(ir, srgb("#020101"), smoothstep(.05, .0, np.abs(X_) - .15 * np.sqrt(np.clip(1 - (Y_ / .66) ** 2, 0, 1)))); q = lerp(ir, srgb("#1a0a08"), smoothstep(.76, .86, rr)); c = np.where(on[:, None], q, c); E = np.where(on[:, None], lerp(ir, 0 * ir, smoothstep(.70, .82, rr)), E); gland = np.where(on, 0, gland); sm = np.where(on, .95, sm); thin = np.where(on, .5, thin)
    micro = np.where(fn, .0060 * soft, np.where(ins > .5, .0020 * hi_, .0022 * hi_ + .0012 * gr)) * (~on) * (~is_["fang"]); nts = np.where(on[:, None], b.nts, blend_normals(b.nts, b.slope(micro.astype(f)))); occ = np.clip(np.where(on, .85 + .15 * ao, np.where(is_["fang"], .6 + .4 * smoothstep(0, .35, u), ao)), 0, 1)
    write_set(b, folder, name, np.clip(c, 0, 1), nts, 0, occ, np.clip(thin, 0, 1), np.clip(sm, .05, .97), np.clip(E, 0, 1), gland=np.clip(gland, 0, 1))


if __name__ == "__main__":
    import time
    res = int(sys.argv[1]) if len(sys.argv) > 1 else 2048; t = time.time(); m = build(.034 if res < 2048 else .020); print("sculpt", round(time.time() - t, 1), flush=True); m.charts(); b = m.bake(res, .55, 4 if res >= 2048 else 1); print("bake", round(time.time() - t, 1), flush=True); paint(b); m.write(2); print("done", round(time.time() - t, 1))
