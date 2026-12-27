"""HOOKMAW: nine metres of blubber built round a mouth. Anglerfish crossed with a great white and a crocodile.

The head is sculpted with the jaw dropped by OPEN degrees, as one continuous skin; the closed bind pose is worked out by
undoing the skinning, so when the animator drops the jaw again it lands exactly on the sculpt.
"""
import sys
import numpy as np
from lib import mesh, native, parts, sdf
from lib.bake import blend_normals, lerp, smoothstep, srgb, write_set
from lib.build import TEXTURES, Model, chain, rigid
from lib.detail import barnacles, displace, gash, pits, warp, warts, wrinkles
from lib.mesh import unit
from lib.native import BVH, decimate, fbm, polyline, worley
from lib.paint import blood, hsv_jitter, mottle, over, ramp, spots, tint
from lib.sdf import ell, loft, rot, smooth, tube

f = np.float32
SPINE = [-.7, -1.5, -2.3, -3.1, -3.9, -4.7, -5.4]
BONES = [("root", None, (0, 0, 0)), ("head", "root", (0, 0, 0)), ("jaw_hinge", "head", (0, -.12, .02)), ("jaw", "jaw_hinge", (0, -.34, .24)), ("lure1", "head", (0, 1.05, .70)), ("lure2", "lure1", (0, 1.58, .98)), ("lure3", "lure2", (0, 1.86, 1.50)), ("lure_tip", "lure3", (0, 1.78, 2.10)),
         ("eye_l", "head", (.80, .56, .98)), ("eye_r", "head", (-.80, .56, .98))] + [(f"spine{i + 1}", "root" if i == 0 else f"spine{i}", (0, 0, z)) for i, z in enumerate(SPINE)] + \
        [("tail", "spine7", (0, 0, -6.0)), ("fin_l1", "spine1", (.92, -.50, -.80)), ("fin_l2", "fin_l1", (1.48, -.60, -1.36)), ("fin_r1", "spine1", (-.92, -.50, -.80)), ("fin_r2", "fin_r1", (-1.48, -.60, -1.36))]
NAMES = [b[0] for b in BONES]; POS = {b[0]: np.array(b[2], float) for b in BONES}
OPEN = (24.0, 40.0) # degrees taken by the hinge, then by the jaw on top of it

# (z, centre x, centre y, half width, up, down, power)
TRUNK = [(-6.35, 0, .02, .03, .05, .05, 2), (-6.0, 0, .02, .12, .22, .22, 2.1), (-5.4, 0, .02, .22, .36, .33, 2.1), (-4.6, 0, .02, .40, .55, .50, 2.1), (-3.8, 0, .02, .62, .78, .74, 2.1), (-3.0, 0, .02, .85, .98, .98, 2.1), (-2.2, 0, .01, 1.02, 1.14, 1.17, 2.1), (-1.4, 0, 0, 1.12, 1.22, 1.25, 2.1), (-.7, 0, 0, 1.16, 1.20, 1.18, 2.1),
         (0, 0, .05, 1.13, 1.13, 1.05, 2.2), (.55, 0, .14, 1.05, .99, .74, 2.3), (1.05, 0, .22, .92, .74, .52, 2.4), (1.5, 0, .29, .73, .46, .32, 2.4), (1.76, 0, .31, .51, .30, .20, 2.2), (1.90, 0, .29, .25, .16, .12, 2), (1.95, 0, .27, .04, .03, .03, 2)]
JAW = [(-.35, 0, -.55, .98, .28, .62, 2.2), (.2, 0, -.55, 1.08, .34, .70, 2.3), (.7, 0, -.48, 1.08, .34, .74, 2.4), (1.2, 0, -.35, 1.00, .34, .74, 2.4), (1.65, 0, -.19, .83, .32, .68, 2.3), (2.0, 0, -.03, .57, .28, .56, 2.2), (2.18, 0, .07, .29, .18, .36, 2), (2.24, 0, .11, .05, .04, .06, 2)]
# lip lines in the closed pose: half width and height along z. The chin juts out past the snout and the mouth slants up.
UX, UY = smooth([.15, .55, 1.05, 1.5, 1.76, 1.89, 1.94], [1.02, 1.00, .88, .70, .48, .23, .02]), smooth([.15, .6, 1.1, 1.55, 1.94], [-.35, -.30, -.15, .03, .17])
LX, LY = smooth([.15, .7, 1.2, 1.65, 2.0, 2.16, 2.21], [1.04, 1.045, .97, .80, .53, .25, .02]), smooth([.15, .7, 1.2, 1.65, 2.21], [-.37, -.27, -.13, .03, .21])


def rx(deg): a = np.radians(deg); return np.array([[1, 0, 0], [0, np.cos(a), -np.sin(a)], [0, np.sin(a), np.cos(a)]])


def drop(share=1.0):
    """Closed to open transforms of the hinge and the jaw: (R, t) pairs for p' = R p + t."""
    a, b = OPEN[0] * share, OPEN[1] * share; H, J = POS["jaw_hinge"], POS["jaw"]; Rh = rx(a); slip = np.array([0, -.10, .10]) * share; th = H - Rh @ H + slip; Rj = rx(a + b); return (Rh, th), (Rj, Rh @ J + th - Rj @ J)


HINGE, DROP = drop()


def moved(shape, M=DROP):
    d, lo, hi = shape; R, t = M; c = np.array([[(lo, hi)[i][0], (lo, hi)[j][1], (lo, hi)[k][2]] for i in (0, 1) for j in (0, 1) for k in (0, 1)]) @ R.T + t; r = R.astype(f); t = t.astype(f)
    def g(x, y, z): x, y, z = x - t[0], y - t[1], z - t[2]; return d(r[0, 0] * x + r[1, 0] * y + r[2, 0] * z, r[0, 1] * x + r[1, 1] * y + r[2, 1] * z, r[0, 2] * x + r[1, 2] * y + r[2, 2] * z)
    return g, c.min(0).astype(f), c.max(0).astype(f)


def jaw_weights(V):
    """How much each point of the open sculpt follows head, hinge and jaw. Measured as an angle round the hinge, so the cheeks
    share the opening evenly, and fading out into the throat."""
    P = POS["jaw_hinge"] + [0, -.02, -.25]; y, z = V[:, 1] - P[1], V[:, 2] - P[2]; ang = np.degrees(np.arctan2(-y, z)); r = np.hypot(y, z); side = smoothstep(.55, 1.0, np.abs(V[:, 0])) * smoothstep(1.4, .6, r)
    a0, a1 = 4 - 4 * side, 52 + 6 * side; t = np.clip((ang - a0) / (a1 - a0), 0, 1); t = np.where(ang < -120, 0, t); under = smoothstep(-1.15, -.10, V[:, 2] + np.maximum(-V[:, 1] - .5, 0) * .45); t = t * np.where(ang > 60, under, 1) * np.where((ang > 60) & (z < 0), under, 1)
    W = np.zeros((len(V), len(NAMES)), f); h = np.clip(np.minimum(t * 2, 2 - t * 2), 0, 1); j = smoothstep(.45, 1, t); h = np.clip(1 - np.abs(t - .45) / .45, 0, 1) * (1 - j); o = 1 - h - j; back = smoothstep(-.15, -1.05, V[:, 2]); body = chain(-V[:, 2], [0] + [-q for q in SPINE] + [6.0], ["head"] + [f"spine{i + 1}" for i in range(7)] + ["tail"], NAMES, .95)
    W += body * o[:, None]; W[:, NAMES.index("jaw_hinge")] += h; W[:, NAMES.index("jaw")] += j; return W / W.sum(1, keepdims=True)


def skin_weights(V, F, h, reach=.11):
    """The jaw weights let run along the skin for about `reach` metres. Neighbours always end up with similar weights, also where the
    formula above has a corner, and the two lips stay apart because the way from one to the other goes round the corner of the mouth."""
    W = jaw_weights(V); A = mesh.laplacian(len(V), F).astype(f)
    for _ in range(int(1.5 * (reach / h) ** 2)): W = A @ W
    return W / W.sum(1, keepdims=True)


def close(V, W):
    """Undo the opening: the pose the model is stored in."""
    M = np.tile(np.eye(3), (len(V), 1, 1)) * (1 - W[:, NAMES.index("jaw")] - W[:, NAMES.index("jaw_hinge")])[:, None, None]; T = np.zeros((len(V), 3))
    for n, (R, t) in (("jaw_hinge", HINGE), ("jaw", DROP)): w = W[:, NAMES.index(n)]; M += w[:, None, None] * R; T += w[:, None] * t
    return np.linalg.solve(M, (V - T)[..., None])[..., 0].astype(f)


def lip_curve(X, Y, z, dx=0.0, dy=0.0): return np.stack([X(z) + dx, Y(z) + dy, z], 1)


def caverns():
    """What is carved out for the mouth: roof, floor (swung open with the jaw) and gullet."""
    return [(loft([(-.55, 0, -.50, .60, .42, .45, 2.2), (.0, 0, -.46, .84, .50, .55, 2.3), (.5, 0, -.36, .86, .42, .6, 2.4), (1.0, 0, -.20, .75, .33, .6, 2.4), (1.45, 0, -.01, .57, .26, .5, 2.3), (1.70, 0, .10, .38, .17, .4, 2.2), (1.83, 0, .15, .12, .06, .2, 2)]), .06),
            (moved(loft([(-.35, 0, -.42, .80, .5, .50, 2.2), (.2, 0, -.42, .90, .9, .60, 2.3), (.7, 0, -.32, .90, .9, .66, 2.4), (1.2, 0, -.18, .82, .9, .64, 2.4), (1.65, 0, -.02, .64, .9, .54, 2.3), (1.95, 0, .10, .40, .9, .38, 2.2), (2.10, 0, .16, .14, .9, .16, 2)])), .06),
            (tube([[0, -.46, .30], [0, -.42, -.35], [0, -.30, -.95], [0, -.2, -1.6]], [.74, .62, .44, .14]), .12)]


def tongue_shape(): return moved(loft([(-.35, 0, -.84, .38, .16, .2, 2.1), (.1, 0, -.84, .45, .18, .2, 2.2), (.6, 0, -.78, .43, .17, .2, 2.2), (1.05, 0, -.62, .35, .14, .16, 2.1), (1.42, 0, -.42, .23, .11, .12, 2), (1.62, 0, -.30, .08, .05, .06, 2)]))


def gape():
    """The slot between the two lip lines once the jaw is down."""
    z = np.linspace(.15, 2.2, 60).astype(f); q = lip_curve(LX, LY, z) @ DROP[0].T + DROP[1]; lz, ly = q[:, 2], q[:, 1]
    def d(x, y, z): lo = np.interp(z, lz, ly, right=-3.0).astype(f); return np.maximum(np.maximum(y - UY(z), lo - y), f(.21) - z) * f(.75) + x * 0
    return d, f([-1.6, -3, .15]), f([1.6, .25, 2.4])


GILLS = [[[.86, .42, z], [1.13, .02, z - .10], [.98, -.52, z + .02]] for z in (-.42, -.58, -.74, -.90)]


def hide(h):
    """The whole animal in one skin, jaw dropped."""
    S = sdf.Sculpt([0, -2.75, -6.45], [1.65, 1.65, 2.35], h, half=True); S.add(loft(TRUNK)); z = np.linspace(.18, 1.935, 22); q = lip_curve(UX, UY, z); zl = np.linspace(.18, 2.205, 24)
    # skull: a stepped, scowling brow that runs down into the snout, a dome that carries the lure, heavy cheeks
    S.add(ell([0, .84, .50], [.60, .40, .66], rot(-22, 0, 0)), .30); S.add(tube([[.86, .84, .10], [.95, .88, .55], [.86, .80, .98], [.62, .66, 1.36], [.34, .58, 1.64]], [.13, .20, .185, .14, .09]), .16, both=True); S.add(tube([[0, .96, .36], [0, 1.12, .64], [0, 1.24, .72]], [.26, .17, .10]), .18)
    S.add(ell([1.0, .06, .50], [.18, .36, .46]), .20, both=True); S.puff([[.26, .66, 1.60], [.18, .56, 1.80]], [.16, .12], .06, both=True); S.sub(tube([[.30, .74, 1.50], [.21, .66, 1.70], [.13, .53, 1.84]], [.015, .045, .025], flat=.6), .03, both=True); S.sub(ell([1.10, .20, 1.02], [.17, .15, .36], rot(0, 14, 0)), .12, both=True); S.sub(ell([.66, 1.10, -.10], [.26, .15, .46]), .18, both=True)
    for a, b, c, r in (([.93, .92, .66], [1.07, 1.10, .44], [1.13, 1.17, .16], .125), ([.90, .90, .20], [1.05, 1.02, -.02], [1.12, 1.05, -.28], .10), ([1.10, .10, .30], [1.27, .12, .08], [1.36, .13, -.18], .10), ([1.10, -.30, .22], [1.25, -.36, .00], [1.33, -.42, -.24], .09)): S.add(tube([a, b, c], [r, r * .55, .012]), .07, both=True); S.add(tube([[.0, 1.16, -.3], [0, 1.24, -1.2], [0, 1.12, -2.2], [0, .84, -3.4]], [.12, .16, .15, .10]), .20)
    J = S.part([0, -2.75, -1.60], [1.65, 1.65, 2.35]); J.add(moved(loft(JAW))); J.add(moved(ell([0, -.36, 1.98], [.32, .36, .27])), .20); J.add(moved(tube([[.98, -.62, .0], [1.0, -.78, .55], [.90, -.88, 1.05], [.66, -.76, 1.55], [.34, -.50, 1.98]], [.22, .21, .19, .16, .13])), .16, both=True); J.add(moved(tube([[0, -.56, 1.98], [0, -.80, 2.16], [0, -.94, 2.40]], [.17, .08, .012])), .08)
    for zz, yy, rr in ((.55, -.98, .10), (1.05, -.92, .10), (1.5, -.76, .09)): xx = .62 - .18 * (zz > 1.2); J.add(moved(tube([[xx, yy, zz], [xx + .08, yy - .20, zz - .06], [xx + .10, yy - .33, zz - .20]], [rr, rr * .5, .01])), .06, both=True)
    S.melt(J, .30); S.add(ell([.98, -.55, -.10], [.26, .52, .60]), .30, both=True); S.add(ell([0, -1.05, -.45], [.80, .36, .75]), .40)
    for c, k in caverns(): S.sub(c, k)
    S.sub(gape(), .05)
    S.add(tube(q, np.interp(z, [.18, 1.0, 1.94], [.060, .056, .052])), .07, both=True); S.add(tube(lip_curve(UX, UY, z, -.105, .035), .058), .05, both=True); S.add(moved(tube(lip_curve(LX, LY, zl), np.linspace(.064, .060, 24))), .07, both=True); S.add(moved(tube(lip_curve(LX, LY, zl, -.12, -.03), .062)), .05, both=True)
    S.add(tongue_shape(), .05); S.sub(moved(tube([[0, -.64, -.2], [0, -.60, .7], [0, -.40, 1.25], [0, -.22, 1.72]], [.03, .035, .045, .07])), .05)
    # eyes sit deep under the brow with sagging bags beneath
    S.sub(ell([.93, .56, 1.02], [.18, .135, .18], rot(0, 40, 0)), .06, both=True); S.add(tube([[.99, .46, .78], [1.0, .40, .98], [.86, .43, 1.20]], [.055, .065, .05]), .05, both=True); S.add(tube([[1.02, .33, .70], [1.02, .27, .95], [.88, .30, 1.22]], [.045, .055, .04]), .07, both=True); S.add(tube([[1.0, .70, .78], [.99, .715, 1.00], [.82, .655, 1.21]], [.075, .085, .065]), .05, both=True)
    for i in range(13): z0 = -.55 - i * .40; S.add(ell([0, float(np.interp(-z0, [0, 1.4, 3, 4.6, 6], [1.20, 1.36, 1.02, .58, .25])), z0], [.10, .13, .15], rot(-18, 0, 0)), .09) # knuckles of the spine
    for g in GILLS: S.sub(tube(mesh.bez(g, 9), [.012, .03, .04, .045, .045, .045, .04, .03, .012]), .03, both=True)
    S.puff([[1.0, -.75, -1.6], [.85, -.75, -2.6], [.6, -.6, -3.6]], [.7, .65, .5], .07, both=True); S.puff([[1.0, .5, -1.0], [.95, .45, -2.0]], [.5, .5], .05, both=True)
    return S.mesh()


HOOK, FANG, NEEDLE = (6, 6), (5, 3), (4, 2)


def teeth():
    """Placed in the closed pose. Entries: kind, base, direction, length, radius, bend, hook side, broken, bone."""
    r = np.random.default_rng(31); out = []
    def row(z0, z1, step, X, Y, up, bone, lens, inset, fangs, kind, flare):
        for side in (1, -1):
            z = z0 + r.uniform(0, step)
            while z < z1:
                big = next((l for a, l in fangs if abs(a - z) < step * .5), 0); L = big * r.uniform(.88, 1.1) if big else np.interp(z, [z0, z1], lens) * r.uniform(.55, 1.4); e = .03; dX = (float(X(z + e)) - float(X(z - e))) / (2 * e); nrm = unit(np.array([1, 0, -dX])); fr = nrm[2]
                b = [side * (float(X(z)) - inset * nrm[0]), float(Y(z)) - up * .02, z - inset * fr]; d = np.array([side * nrm[0] * flare, up, fr * flare]) + r.uniform(-.17, .17, 3) * [1, 0, 1]; broken = r.uniform(.25, .6) if r.random() < .13 else 0
                out.append((kind, b, d, L, L * r.uniform(.075, .105) + .013, r.uniform(.12, .34), [-side * nrm[0], 0, -fr - .5], broken, bone)); z += step * r.uniform(.72, 1.35) * max(nrm[0], .35)
    row(.34, 1.92, .135, UX, UY, -1, "head", (.17, .34), .015, [(1.45, .58), (.95, .44), (1.80, .52), (1.18, .40)], FANG, .26); row(.34, 2.19, .145, LX, LY, 1, "jaw", (.19, .38), .010, [(2.05, .70), (1.55, .60), (1.05, .46), (1.80, .50)], FANG, .34)
    row(.50, 1.75, .125, UX, UY, -1, "head", (.11, .19), .135, [], NEEDLE, -.05); row(.50, 2.00, .13, LX, LY, 1, "jaw", (.12, .20), .15, [], NEEDLE, -.05)
    for side in (1, -1): out.append((HOOK, [side * .40, .10, 1.50], [side * .10, -1, .42], .78, .070, .62, [-side * .12, -.1, -1], 0 if side > 0 else .22, "head"))
    return out


def flipper(h):
    """A heavy forelimb: half fin, half hauling hook."""
    S = sdf.Sculpt([.55, -1.35, -2.75], [2.45, .05, -.35], h); A, B, C = [.86, -.46, -.78], [1.46, -.57, -1.34], [1.76, -.64, -1.72]; S.add(ell([.95, -.50, -.86], [.42, .34, .46], rot(0, 45, 0))); S.add(tube([A, B, C], [.34, .25, .20], flat=.72), .16); T = np.array([[2.22, -.60, -1.70], [2.30, -.68, -2.00], [2.20, -.76, -2.27], [1.98, -.82, -2.46], [1.72, -.84, -2.52]]); K = np.array([1.70, -.63, -1.66])
    for i, t in enumerate(T): m = (K + t) / 2 + [0, .05, 0]; S.add(tube([K, m, t], [.13, .095, .055], flat=.85), .06)
    for a, b in zip(T[:-1], T[1:]): c = (a + b) / 2; g = K + (c - K) * .72; S.add(tube([K, (K + g) / 2, g], [.16, .15, .10], flat=.22), .05)
    S.puff([[1.10, -.40, -1.0], [1.45, -.45, -1.30]], .22, .035); return S.mesh(), T, K


def tooth_meshes(T, seed=5):
    r = np.random.default_rng(seed); return [(parts.tooth(b, d, L, R, bend, side, *kind, broken=br, rng=r), kind, bone) for kind, b, d, L, R, bend, side, br, bone in T]


# ---------------------------------------------------------------- the small stuff that makes it an animal
CUTS = [[[.95, 1.05, .95], [1.02, .75, 1.06], [1.00, .40, 1.10], [.98, .10, 1.00]], [[-.62, .98, .55], [-.90, .72, 1.00], [-.98, .30, 1.12], [-.95, .02, 1.02]], [[-.40, .92, 1.0], [-.60, .72, 1.25], [-.72, .42, 1.35]]] + \
       [[[1.05, .75 - i * .22, -1.7 - i * .10], [1.10, .45 - i * .24, -2.05 - i * .1], [1.02, .10 - i * .25, -2.45 - i * .06]] for i in range(4)] + [[[-1.0, .55, -2.5], [-1.0, .1, -2.75], [-.88, -.45, -2.8]], [[-.98, .60, -2.8], [-.95, .1, -3.02], [-.82, -.45, -3.1]], [[-1.12, .1, -1.35], [-1.15, -.25, -1.6], [-1.02, -.65, -1.7]]]
LURE = [POS["lure1"] - [0, .16, .10], POS["lure1"], POS["lure2"], (POS["lure2"] + POS["lure3"]) / 2 + [0, .09, -.02], POS["lure3"], (POS["lure3"] + POS["lure_tip"]) / 2 + [0, .06, .02], POS["lure_tip"] - [0, -.02, .10]]
BULB = POS["lure_tip"] + [0, -.10, .10]; EYE_R = .155


def hide_detail(V, F, W):
    """Blubber: pleats under the throat, folds behind the jaw, warts, old wounds, a ribbed palate and gullet."""
    x, y, z = V.T; cav = np.minimum.reduce([s[0](x, y, z) for s, _ in caverns()]); tng = tongue_shape()[0](x, y, z); mouth = smoothstep(.055, .012, cav); tongue = smoothstep(.05, .015, tng); out = 1 - np.maximum(mouth, tongue); N = mesh.fast_normals(V, F)
    pl = np.abs(((np.abs(x) + fbm(V * f([1, 1, .25]), 1.6, 2, 3) * .05) / .115) % 1 - .5) * 2; throat = smoothstep(-.1, -.6, N[:, 1]) * smoothstep(-3.6, -2.4, z) * out; h = -.034 * np.exp(-(pl / .30) ** 2) * throat; fold = wrinkles(V, z * .9 + y * .35, .17, 5, .5) * smoothstep(-.15, -.55, z) * smoothstep(-2.6, -1.1, z) * out; h -= .030 * fold * (1 - throat)
    c = POS["jaw_hinge"] + [0, 0, -.2]; ang = np.arctan2(y - c[1], z - c[2]); web = wrinkles(V, ang * .75, .085, 8, .35) * smoothstep(.70, .95, np.abs(x)) * smoothstep(1.3, .5, np.hypot(y - c[1], z - c[2])) * out; h -= .022 * web
    head = smoothstep(-1.4, .2, z); wm = smoothstep(-.05, .35, fbm(V, 1.3, 3, 11) + .25 * head) * smoothstep(-.5, .2, N[:, 1] + .3) * out; wt = np.maximum(warts(V, .12, 12, .45, wm), warts(V, .055, 13, .5, wm) * .55); h += .034 * wt; h += (.020 * fbm(V, 3.2, 4, 14) + .008 * fbm(V, 14, 3, 15)) * out + .010 * smoothstep(.55, .9, fbm(V * f([1, 1, .5]), 5, 3, 16, "ridged")) * out
    pal = np.sin((z * 1.0 + np.abs(x) * .55) * 2 * np.pi / .15 + fbm(V, 3, 2, 17) * 2); h += mouth * (.016 * pal * smoothstep(1.6, .8, z) + .010 * fbm(V, 9, 3, 18)); h += tongue * (.012 * warts(V, .06, 19, .7) + .008 * fbm(V, 8, 3, 20)); g, sc = gash(V, [mesh.bez(q, 14) for q in CUTS], .060, .045); h += g * out
    return displace(V, F, h), dict(near=smoothstep(.17, .03, cav), mouth=np.clip(mouth * (1 - tongue), 0, 1), tongue=tongue, wart=wt, scar=sc * out, fold=np.clip(np.exp(-(pl / .30) ** 2) * throat + fold * (1 - throat) + web, 0, 1), belly=throat)


def dense(kind, L, R):
    V, F = parts.tooth([0, 0, 0], [0, 1, 0], L, R, .22, [0, 0, 1], 48, 60); t = np.append(np.repeat(np.linspace(0, 1, 61)[:-1] ** .9, 48), 1).astype(f); q = V * f([1, .12, 1]); return dict(V=displace(V, F, R * (.12 * fbm(q, 2.0 / R, 3, 5) + .05 * fbm(V, 1.2 / R, 3, 6))), F=F, attr=dict(tooth=t))


def ribbon(L, w):
    """A ragged flap of skin that hangs from the jaw."""
    V, F = parts.tooth([0, 0, 0], [0, 1, 0], L, w, .35, [0, 0, 1], 48, 50, squash=.30); t = np.append(np.repeat(np.linspace(0, 1, 51)[:-1] ** .9, 48), 1).astype(f); return dict(V=displace(V, F, w * .25 * fbm(V * f([1, .3, 1]), 3 / w, 3, 7)), F=F, attr=dict(flap=t + .02))


def build(h=.016):
    m = Model("hookmaw", "Hookmaw", BONES); n = NAMES; V, F = hide(h); V = mesh.relax(V, F, 3); V = warp(V, .035, .8, 5); V, F = mesh.biggest(V, F); W = skin_weights(V, F, h); r = np.random.default_rng(6); spine = lambda V: chain(-V[:, 2], [0] + [-z for z in SPINE] + [6.0], ["head"] + [f"spine{i + 1}" for i in range(7)] + ["tail"], n, .9)
    H, A = hide_detail(V, F, W); x, y, z = V.T; q = np.stack([np.abs(x), y, z], 1); eye = np.exp(-(np.linalg.norm(q - POS["eye_l"], axis=1) / .32) ** 2); lipz = lip_curve(LX, LY, np.linspace(.15, 2.2, 40)) @ DROP[0].T + DROP[1]; up = lip_curve(UX, UY, np.linspace(.15, 1.93, 40)); lip = np.exp(-(np.minimum(polyline(q, lipz)[0], polyline(q, up)[0]) / .16) ** 2)
    imp = (.75 + 1.1 * smoothstep(-1.0, .4, z) + 1.0 * smoothstep(-.5, -1.0, y) * smoothstep(-1.6, -.6, z) + 2.2 * lip + 2.4 * eye) * (1 - .55 * A["mouth"]); lv, lt, _ = decimate(V, F, 9300, imp); N = mesh.face_normals(lv, lt); c = lv[lt].mean(1); inside = np.minimum.reduce([s[0](*c.T) for s, _ in caverns()] + [tongue_shape()[0](*c.T) + .02]) < .035; side = np.where(np.abs(N[:, 1]) > .82, 2 + (N[:, 1] > 0), (N[:, 0] > 0).astype(int)); side = np.where((np.abs(N[:, 2]) > .8) & (c[:, 2] > .9), 8, side); lab = np.where(inside, 4 + (N[:, 1] > 0), side)
    spots_ = [((.80, 1.02, .30), .30, 26), ((-.55, 1.10, .62), .26, 22), ((-1.02, .25, -.55), .34, 24), ((.55, 1.15, -1.5), .40, 26), ((-.80, .75, -2.4), .40, 20), ((.2, -.95, 1.35), .28, 14), ((-.2, 1.2, -2.6), .35, 14)]; bv, bt, ba = barnacles(H, F, spots_, np.random.default_rng(14), (.030, .075)); k_, b_, _ = BVH(V, F).nearest(lv); Wl = native.interp(W, F, k_, b_); Wl = Wl / Wl.sum(1, keepdims=True)
    p = m.add("hide", lv, lt, Wl, charts=lab, cage=.075, hi=[dict(V=H, F=F, attr=A), dict(V=bv, F=bt, attr=dict(barn=ba + .01))], lod=.20, density=1.0, ao_dist=.55, importance=1 + 2 * np.exp(-(np.minimum(polyline(np.abs(lv) * f([1, 0, 0]) + lv * f([0, 1, 1]), lipz)[0], polyline(np.abs(lv) * f([1, 0, 0]) + lv * f([0, 1, 1]), up)[0]) / .2) ** 2)); p.posed = close(lv, Wl)
    # ------------------------------ hauling flippers with real claws
    (P, Q), T, K = flipper(h * .8); P = mesh.relax(P, Q, 2); hv = displace(P, Q, .020 * fbm(P, 5, 4, 21) + .020 * warts(P, .10, 22, .4) - .016 * wrinkles(P, P[:, 0] - P[:, 2] * .6, .11, 23) * smoothstep(1.9, 1.3, P[:, 0])); lv, lt, _ = decimate(P, Q, 620); d0 = unit(POS["fin_l2"] - POS["fin_l1"]); s = (lv - POS["fin_l1"]) @ d0; L0 = np.linalg.norm(POS["fin_l2"] - POS["fin_l1"]); t = smoothstep(L0 - .22, L0 + .22, s); root = smoothstep(.22, -.22, s)
    Wf = (spine(lv) * root[:, None] + rigid(len(lv), "fin_l1", n) * (1 - root)[:, None]) * (1 - t)[:, None] + rigid(len(lv), "fin_l2", n) * t[:, None]; m.add("flipper", lv, lt, Wf, charts=(mesh.face_normals(lv, lt)[:, 1] > 0).astype(int), cage=.05, hi=[dict(V=hv, F=Q, attr=dict(fin3=np.linalg.norm(P - K, axis=1)))], mirror=True, lod=.25, density=.85, ao_dist=.3)
    # ------------------------------ eyes: one that sees and one that does not
    for nm, sg in (("eye_good", 1), ("eye_blind", -1)): c0 = POS["eye_l"] * [sg, 1, 1]; V1, F1, U = parts.eye(c0, EYE_R, (sg * .85, .08, .55), 14, 7); m.add(nm, V1, F1, rigid(len(V1), "eye_l" if sg > 0 else "eye_r", n), U, density=2.0, cage=.012, hi=[dict(V=V1, F=F1, N=unit(V1 - c0).astype(f), attr=dict(eye=np.ones(len(V1), f)))], lod=.4)
    # ------------------------------ the lure
    P1 = mesh.bez(LURE, 15); rad = np.interp(np.linspace(0, 1, 15), [0, .12, .35, .8, 1], [.150, .095, .062, .040, .050]); V1, F1, U = mesh.tube(P1, rad, 6, up=(1, 0, 0), cap0=False); P2 = mesh.bez(LURE, 160); v2, f2, _ = mesh.tube(P2, np.interp(np.linspace(0, 1, 160), [0, .12, .35, .8, 1], [.152, .097, .064, .042, .052]), 48, up=(1, 0, 0), cap0=False); L = np.linalg.norm(np.diff(np.array([POS[b] for b in ("lure1", "lure2", "lure3", "lure_tip")]), axis=0), axis=1).cumsum(); s = np.array([np.interp(a, np.linspace(0, 1, 15), np.append(0, np.linalg.norm(np.diff(P1, axis=0), axis=1).cumsum())) for a in np.append(np.repeat(np.linspace(0, 1, 15), 6), 1)]) - .19
    Wl_ = chain(s, [-.30, 0, L[0], L[1], L[2]], ["head", "lure1", "lure2", "lure3", "lure_tip"], n, .7); g = np.append(np.repeat(np.linspace(0, 1, 160), 48), 1); v2 = displace(v2, f2, .010 * np.sin(g * 95 + fbm(v2, 6, 2, 24) * 3) * smoothstep(0, .2, g) + .010 * fbm(v2, 14, 3, 25)); m.add("stalk", V1, parts.outward(V1, F1), Wl_, U if parts.outward(V1, F1) is F1 else U[:, ::-1], cage=.03, hi=[dict(V=v2, F=parts.outward(v2, f2), attr=dict(stalk=g + .01))], lod=.5, density=1.0, ao_dist=.2)
    V1, F1, U = mesh.ball(BULB, .165, 10, 7, (0, -.2, 1)); V1[:, 1] += -.10 * np.clip(BULB[1] - V1[:, 1], 0, 1); U = U * .165 * np.pi; ch = (V1[F1].mean(1)[:, 2] < BULB[2]).astype(int); U = U + ch[:, None, None] * f([.7, 0]); v2, f2, _ = mesh.ball(BULB, .168, 90, 60, (0, -.2, 1)); v2[:, 1] += -.10 * np.clip(BULB[1] - v2[:, 1], 0, 1); m.add("bulb", V1, F1, rigid(len(V1), "lure_tip", n), U, ch, cage=.03, hi=[dict(V=displace(v2, f2, .014 * fbm(v2, 9, 3, 26) + .012 * warts(v2, .06, 27, .6)), F=f2, attr=dict(bulb=np.ones(len(v2), f)))], density=1.3, lod=.5, ao_dist=.05)
    # ------------------------------ teeth and rags of skin
    T = teeth(); rr = np.random.default_rng(5)
    for kind, nm, L, R in ((HOOK, "hook", .78, .070), (FANG, "fang", .42, .045), (NEEDLE, "needle", .16, .026)):
        V1, F1 = parts.tooth([0, 0, 0], [0, 1, 0], L, R, .22, [0, 0, 1], *kind); F2 = parts.outward(V1, F1, V1.mean(0)); U = parts.tooth_uv(*kind, 2 * np.pi * R, L); U = U if F2 is F1 else U[:, ::-1]; cp = []
        for k_, b, d, ln, rad_, bend, sd, br, bone in T:
            if k_ is kind: v, _ = parts.tooth(b, d, ln, rad_, bend, sd, *kind, broken=br, rng=rr); cp.append((v, rigid(len(v), bone, n), False))
        p = m.add(nm, V1, F2, rigid(len(V1), "head", n), U, copies=cp, density=1.1, cage=R * .6, hi=[dense(kind, L, R)], lod=1 if nm == "hook" else .5 if nm == "fang" else 0, ao_dist=.02); p.template = True
    L, w = .34, .060; V1, F1 = parts.tooth([0, 0, 0], [0, 1, 0], L, w, .35, [0, 0, 1], 4, 3, squash=.30); F2 = parts.outward(V1, F1, V1.mean(0)); U = parts.tooth_uv(4, 3, 2 * np.pi * w * .7, L); U = U if F2 is F1 else U[:, ::-1]; cp = []; jb = parts.BVH(close(V, W), F)
    for sg in (1, -1):
        for z0 in np.linspace(.45, 2.0, 7): z1 = z0 + r.uniform(-.06, .06); yy = float(LY(z1)) - r.uniform(.30, .52); O = f([[sg * 2.5, yy, z1]]); t0, k0, _ = jb.cast(O, f([[-sg, 0, 0]])); x0 = 2.5 - float(t0[0]) if k0[0] >= 0 else .3; ln = r.uniform(.34, .72); v, _ = parts.tooth([sg * (x0 - .03), yy, z1], [sg * .55, -1, -.35 + r.uniform(-.2, .2)], ln, r.uniform(.026, .042), .8, [0, 0, -1], 4, 3, squash=.6); cp.append((v, rigid(len(v), "jaw", n) if z1 > .3 else rigid(len(v), "jaw_hinge", n), False))
    p = m.add("rag", V1, F2, rigid(len(V1), "jaw", n), U, copies=cp, density=.8, cage=.03, hi=[ribbon(L, w)], lod=0, ao_dist=.03); p.template = True
    # ------------------------------ a torn sail of spines, tail fluke
    top = lambda z: np.interp(-z, [.3, 1.4, 3, 4.6, 6], [1.10, 1.22, .90, .50, .20])
    def fin(name, fan, rows, bone, mix, lod, density=.8, **k): q = fan.build(rows, **k); w_ = smoothstep(.0, .5, q["at"][:, 1])[:, None] * mix; W_ = spine(q["A"]) * (1 - w_) + rigid(len(q["A"]), bone, n) * w_; m.add(name, q["A"], q["F"], W_, q["uv"], cage=.045, copies=[(q["B"], W_, True)], hi=[q["hi"]], lod=lod, density=density, ao_dist=.12)
    z = np.array([-.75, -1.15, -1.6, -2.05, -2.5, -2.95, -3.4, -3.85]); L = np.array([.62, .98, 1.12, 1.0, .88, .70, .55, .36]); an = np.radians([22, 32, 38, 44, 48, 52, 56, 60]); roots = np.stack([z * 0, top(z) - .08, z], 1); fin("sail", parts.Fan(roots, roots + np.stack([r.uniform(-.10, .10, 8), np.cos(an) * L, -np.sin(an) * L], 1), [[0, .05, .14]] * 8, [.055, .060, .060, .055, .050, .045, .038, .030], [(.45, .62), (.35, .50), (.62, .80, .55), (.30, .48), (.66, .42), (.50, .70), (.40, .55)], billow=.035, seed=3), [0, .35, .7, 1], "spine3", 0, .45, wrinkle=.008)
    roots = np.array([[0, .19, -5.72], [0, .16, -5.92], [0, .10, -6.10], [0, .02, -6.18], [0, -.06, -6.10], [0, -.13, -5.92], [0, -.17, -5.72]]); tips = np.array([[0, 1.42, -6.98], [.03, 1.05, -7.02], [-.02, .58, -6.88], [0, .12, -6.72], [.02, -.34, -6.82], [0, -.78, -6.95], [0, -1.05, -6.90]]); fin("fluke", parts.Fan(roots, tips, [[0, .20, -.10], [0, .1, -.1], [0, .03, -.05], [0, 0, 0], [0, -.05, -.05], [0, -.1, -.1], [0, -.14, -.12]], [.060, .045, .038, .034, .036, .040, .050], [(.22, .40), (.45, .25), (.18, .38), (.42, .20), (.25, .48), (.18, .32)], billow=.03, seed=4), [0, .33, .67, 1], "tail", 1, .5, wrinkle=.008)
    return m


def paint(b, name="hookmaw", folder=TEXTURES):
    P, N, a, is_ = b.P, b.N, b.a, b.is_part; n = len(P); z0 = np.zeros(n, f); get = lambda k: a.get(k, z0); ao = b.ao; cav = 1 - ao; cur = b.curvature(2); x, y, z = P.T; any_ = lambda *k: np.logical_or.reduce([is_[i] for i in k]); pos = lambda c, ks: ramp(c, *ks)
    hd = is_["hide"] | is_["flipper"]; belly = np.clip(smoothstep(.25, -.55, N[:, 1] + fbm(P, 1.4, 3, 31) * .5) * smoothstep(1.2, -.3, y), 0, 1)
    # ------------------------------ hide: bruised plum, bleached belly, veins, slime
    c = ramp(fbm(P, 1.1, 4, 32) * .7 + .3 * mottle(P, .35, 33, .3) - .1, (-.5, "#1f1a24"), (-.1, "#3a2e38"), (.25, "#54424c"), (.7, "#6d5a58")); c = lerp(c, ramp(fbm(P, 2.4, 4, 34), (-.5, "#7f6860"), (0, "#a98f86"), (.5, "#c9b5a2")), belly * .92); c = lerp(c, c * srgb("#6f8a7a") * 1.7, smoothstep(.05, .5, fbm(P, 2.1, 4, 35)) * (1 - belly) * .45); c = lerp(c, srgb("#8f7468"), spots(P, .17, 36, .35) * (1 - belly) * .35); c = lerp(c, srgb("#171019"), spots(P, .26, 37, .30) * .55 * (1 - belly * .5))
    vein = smoothstep(.86, .97, fbm(P * f([1, 1, .7]), 2.2, 4, 38, "ridged")); c = lerp(c, srgb("#4a1626"), vein * (.25 + .55 * belly)); c = hsv_jitter(c, fbm(P, 3, 3, 39) * 1.6, fbm(P, 1.6, 3, 40) * .4, fbm(P, 9, 4, 41) * .30); sm = .62 + .12 * fbm(P, 5, 3, 42); thin = np.full(n, .25, f) + .25 * belly
    w = np.clip(get("wart"), 0, 1); c = lerp(c, ramp(w, (0, "#3b2f38"), (.6, "#8a7468"), (1, "#c4ab94")), smoothstep(.15, .6, w) * .8); fo = np.clip(get("fold"), 0, 1); c = lerp(c, c * srgb("#8a4a50"), fo * .75); sm = sm + .15 * fo
    s = np.clip(get("scar"), 0, 1); c = lerp(c, ramp(fbm(P, 12, 3, 43), (-.4, "#a57e78"), (.4, "#d6bcab")), smoothstep(.25, .85, s) * .85); c = over(c, "#6b1f24", np.exp(-((s - .30) / .14) ** 2) * .55 * (s > .05)); c = lerp(c, c * 1.35 + .010, smoothstep(.3, 1.1, cur) * .30)
    # ------------------------------ mouth: wet liver red that goes black down the gullet
    mo, tg = np.clip(get("mouth"), 0, 1), np.clip(get("tongue"), 0, 1); deep = smoothstep(.6, -1.1, z); fl = ramp(fbm(P, 3.2, 4, 44) * .6 + .25 * cur - deep * .8, (-.9, "#0b0305"), (-.35, "#3a0c14"), (0, "#7e1f2b"), (.45, "#b8514e")); c = lerp(c, fl, smoothstep(.25, .7, mo)); c = lerp(c, ramp(fbm(P, 4, 4, 45) - deep * .4, (-.6, "#3b1016"), (0, "#8f3d44"), (.5, "#c47a72")), smoothstep(.3, .7, tg)); inn = np.clip(mo + tg, 0, 1); sm = lerp(sm, np.full(n, .86, f), inn); thin = np.maximum(thin, inn * .9); v2 = smoothstep(.84, .96, fbm(P, 4.5, 4, 46, "ridged")); c = lerp(c, srgb("#2b0614"), v2 * inn * .7)
    q = np.stack([np.abs(x), y, z], 1); lo = lip_curve(LX, LY, np.linspace(.15, 2.2, 50)) @ DROP[0].T + DROP[1]; hi = lip_curve(UX, UY, np.linspace(.15, 1.93, 50)); ld = np.minimum(polyline(q, lo)[0], polyline(q, hi)[0]) if hd.any() else z0 + 9; lipm = np.exp(-(ld / .085) ** 2) * is_["hide"] * (1 - inn); c = lerp(c, ramp(fbm(P, 9, 4, 74) + .3 * cur, (-.5, "#1c1017"), (0, "#46303a"), (.5, "#7d5f58")), lipm * .85); gum = np.exp(-(ld / .15) ** 2) * is_["hide"] * np.clip(get("near"), 0, 1); c = lerp(c, ramp(fbm(P, 7, 4, 47), (-.5, "#4b1119"), (.4, "#a8413f")), gum * .85); sm = sm + gum * .2; thin = np.maximum(thin, gum * .8)
    # ------------------------------ barnacles
    bn = get("barn"); on = smoothstep(.004, .03, bn); c = lerp(c, ramp(bn + fbm(P, 20, 3, 48) * .15, (.05, "#6f675a"), (.5, "#a89c86"), (1.0, "#dcd2bb"), (1.35, "#3b3028"), (2, "#120c0c")), on); sm = lerp(sm, np.full(n, .28, f), on); thin = thin * (1 - on)
    # ------------------------------ claws, fins, stalk, rags
    fk = is_["flipper"]; T, K = np.array([[2.22, -.60, -1.70], [2.30, -.68, -2.00], [2.20, -.76, -2.27], [1.98, -.82, -2.46], [1.72, -.84, -2.52]]), None; dt = np.min([np.linalg.norm(q - t, axis=1) for t in T], 0); cl = smoothstep(.30, .16, dt + fbm(P, 8, 3, 49) * .05) * fk; c = lerp(c, ramp(dt / .3 + fbm(P * f([1, 1, .3]), 18, 3, 50) * .2, (0, "#e0d2ae"), (.6, "#8a6f50"), (1, "#2d211e")), cl); sm = lerp(sm, np.full(n, .55, f), cl)
    fn = any_("sail", "fluke"); nr, al, ed = a["fin"].T if "fin" in a else (z0,) * 3; ray = fbm(np.stack([x * 3, nr * 22, al * 2.0], 1), 1, 3, 51); mc = ramp(al + ray * .25 + fbm(P, 2, 3, 52) * .3, (0, "#2e2430"), (.5, "#5b3f45"), (.85, "#8c5a50"), (1.05, "#b27a66")) * (1 + .4 * ray)[:, None]; mc = over(mc, "#4d1420", smoothstep(.82, .96, fbm(np.stack([nr * 6, al * 4, z * 1.2], 1), 1.3, 3, 53, "ridged")) * .6); sp = smoothstep(.12, .04, nr); mc = lerp(mc, ramp(al + fbm(P, 8, 3, 54) * .3, (0, "#4a3d42"), (.5, "#978471"), (1, "#dbcba6")), sp * .9); c = np.where(fn[:, None], mc, c); sm = np.where(fn, .60, sm); thin = np.where(fn, 1 - sp * .8, thin)
    st = get("stalk"); on = is_["stalk"]; c = np.where(on[:, None], ramp(st + fbm(P, 9, 3, 55) * .15, (0, "#40323c"), (.6, "#6e4a55"), (1, "#a9c9b8")), c); sm = np.where(on, .72, sm); thin = np.where(on, .5 + .4 * st, thin); rg = is_["rag"]; c = np.where(rg[:, None], ramp(get("flap") + fbm(P, 12, 3, 56) * .3, (0, "#3a2c35"), (.6, "#7d4c4c"), (1, "#c58a78")), c); thin = np.where(rg, .9, thin)
    # ------------------------------ teeth
    tooth = any_("hook", "fang", "needle"); u = get("tooth"); str_ = fbm(P * f([70, 6, 70]), 1, 3, 57); tc = ramp(u + str_ * .12, (0, "#5a2018"), (.10, "#75502f"), (.35, "#b59a63"), (.70, "#dccfa6"), (1, "#f1ead6")) * (1 + .28 * str_)[:, None]; tc = over(tc, "#33200f", smoothstep(.74, .95, fbm(P * f([34, 4, 34]), 1, 3, 58, "ridged")) * .6 * (1 - u)); tc = over(tc, "#6e0d10", smoothstep(.40, .0, u + str_ * .25) * .7); c = np.where(tooth[:, None], tc, c); sm = np.where(tooth, .74 + .12 * u, sm); thin = np.where(tooth, .25 * u, thin)
    # ------------------------------ grime and blood
    ns = ~tooth; c = np.where(ns[:, None], tint(c, "#43333a", smoothstep(.25, .85, cav) * .8), c); drip = smoothstep(.62, .86, fbm(P * f([1, .20, 1]), 8, 3, 61) * .5 + .5) * smoothstep(.75, .1, ld) * smoothstep(-.05, -.4, y); bl = (smoothstep(.20, .0, ld + fbm(P, 3.5, 4, 59) * .25) * mottle(P, .13, 60, .5) * .55 + drip) * is_["hide"] * (1 - inn * .5); c = over(c, "#2e0a0c", np.clip(bl * 1.4, 0, 1) * .55); c, sm = blood(c, smoothstep(.45, .95, bl) * .75, sm, None)
    # ------------------------------ eyes
    E = np.zeros((n, 3), f); gland = z0.copy()
    for nm, sg in (("eye_good", 1), ("eye_blind", -1)):
        on = is_[nm]; D = (P - (POS["eye_l"] * [sg, 1, 1]).astype(f)) / f(EYE_R); ax = unit(np.array([sg * .85, .08, .55])).astype(f); sd = unit(np.cross([0, 1, 0], ax)).astype(f); up = np.cross(ax, sd); X, Y = D @ sd, D @ up; rr = np.hypot(X, Y); an = np.arctan2(Y, X); fib = fbm(np.stack([np.cos(an) * 6, np.sin(an) * 6, rr * 2.2], 1), 1.6, 3, 62 + sg)
        if sg > 0: ir = ramp(rr / .70 + fib * .25, (0, "#d9a53a"), (.35, "#a8701f"), (.70, "#4c4a18"), (1, "#0d120a")); ir = lerp(ir, srgb("#030203"), smoothstep(.05, .0, np.abs(Y) - .17 * np.sqrt(np.clip(1 - (X / .58) ** 2, 0, 1)) * (1 + .15 * fib))); q_ = lerp(ir, over(ramp(rr, (.6, "#2a0f0a"), (1, "#7a4a40")), "#8f1c1c", smoothstep(.75, .95, fbm(np.stack([np.cos(an) * 5, np.sin(an) * 5, rr], 1), 1.5, 3, 64, "ridged")) * .8), smoothstep(.68, .78, rr)); E = np.where((on & (D @ ax > 0))[:, None], lerp(ir, 0 * ir, smoothstep(.55, .72, rr)) * .8, E)
        else: q_ = ramp(rr + fib * .20, (0, "#cfd6d2"), (.4, "#aeb9b8"), (.7, "#8d8f8c"), (1, "#6b4a48")); q_ = over(q_, "#8c2a2a", smoothstep(.06, .02, np.abs(X + .25 * Y + .05 * fib)) * .8); q_ = over(q_, "#7f8a94", mottle(P, .05, 65, .3) * .4)
        c = np.where(on[:, None], q_, c); sm = np.where(on, .95 if sg > 0 else .80, sm); thin = np.where(on, .5, thin)
    # ------------------------------ the light at the end of the rod
    bu = is_["bulb"]; core = smoothstep(-.6, .8, (P - BULB.astype(f)) @ unit(f([0, -.3, 1])) / .165); q_ = ramp(core + fbm(P, 9, 4, 66) * .35, (0, "#1d5a55"), (.5, "#4fc9b2"), (1, "#c9fff0")); q_ = lerp(q_, srgb("#143b3c"), smoothstep(.80, .95, fbm(P, 7, 3, 67, "ridged")) * .7); c = np.where(bu[:, None], q_, c); sm = np.where(bu, .90, sm); thin = np.where(bu, 1, thin); glow = srgb("#6bf2d8"); E = np.where(bu[:, None], q_ * glow * (.5 + 1.0 * core)[:, None], E); tip = on = is_["stalk"]; E = np.where(on[:, None], glow * (smoothstep(.80, 1.0, st) * .5 + smoothstep(.35, .6, fbm(P, 11, 3, 68)) * smoothstep(.45, .9, st) * .35)[:, None], E); gland = (bu | is_["stalk"]).astype(f)
    micro = np.where(inn > .5, .0010 * fbm(P, 22, 3, 71), .0016 * fbm(P, 26, 4, 72) + .0012 * warts(P, .030, 73, .6)) * (~any_("eye_good", "eye_blind")) * ~tooth; ey = any_("eye_good", "eye_blind"); nts = np.where(ey[:, None], b.nts, blend_normals(b.nts, b.slope(micro.astype(f)))); occ = np.clip(np.where(ey, .8 + .2 * ao, np.where(tooth, .6 + .4 * smoothstep(0, .35, u), ao)), 0, 1)
    write_set(b, folder, name, np.clip(c, 0, 1), nts, 0, occ, np.clip(thin, 0, 1), np.clip(sm, .05, .97), np.clip(E, 0, 1), gland=gland)


if __name__ == "__main__":
    import time
    res = int(sys.argv[1]) if len(sys.argv) > 1 else 2048; t = time.time(); m = build(.026 if res < 2048 else .015); print("sculpt", round(time.time() - t, 1), flush=True); m.charts(); b = m.bake(res, .55, 4 if res >= 2048 else 1); print("bake", round(time.time() - t, 1), flush=True); paint(b); m.write(2); print("done", round(time.time() - t, 1))
