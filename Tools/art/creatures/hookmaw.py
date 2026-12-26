"""HOOKMAW: nine metres of blubber built round a mouth. Anglerfish crossed with a great white and a crocodile.

The head is sculpted with the jaw dropped by OPEN degrees, as one continuous skin; the closed bind pose is worked out by
undoing the skinning, so when the animator drops the jaw again it lands exactly on the sculpt.
"""
import sys
import numpy as np
from lib import mesh, parts, sdf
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
    S.add(ell([1.0, .06, .50], [.18, .36, .46]), .20, both=True); S.puff([[.26, .66, 1.60], [.18, .56, 1.80]], [.16, .12], .06, both=True); S.sub(ell([.19, .56, 1.80], [.045, .035, .07]), .04, both=True); S.add(tube([[.0, 1.16, -.3], [0, 1.24, -1.2], [0, 1.12, -2.2], [0, .84, -3.4]], [.12, .16, .15, .10]), .20)
    J = sdf.Sculpt([0, -2.75, -1.60], [1.65, 1.65, 2.35], h, half=True); J.add(moved(loft(JAW))); J.add(moved(ell([0, -.36, 1.98], [.32, .36, .27])), .20); J.add(moved(tube([[.98, -.62, .0], [1.0, -.78, .55], [.90, -.88, 1.05], [.66, -.76, 1.55], [.34, -.50, 1.98]], [.22, .21, .19, .16, .13])), .16, both=True); J.add(moved(tube([[.16, -.72, 1.95], [.20, -.92, 2.02]], [.12, .05])), .08, both=True)
    k0 = int(round((J.lo[2] - S.lo[2]) / h)) if hasattr(J, "lo") else None; S.melt(J, .30); S.add(ell([.98, -.55, -.10], [.26, .52, .60]), .30, both=True); S.add(ell([0, -1.05, -.45], [.80, .36, .75]), .40)
    for c, k in caverns(): S.sub(c, k)
    S.sub(gape(), .05)
    S.add(tube(q, np.interp(z, [.18, 1.0, 1.94], [.085, .080, .070])), .07, both=True); S.add(tube(lip_curve(UX, UY, z, -.105, .035), .058), .05, both=True); S.add(moved(tube(lip_curve(LX, LY, zl), np.linspace(.095, .085, 24))), .07, both=True); S.add(moved(tube(lip_curve(LX, LY, zl, -.12, -.03), .062)), .05, both=True)
    S.add(tongue_shape(), .05); S.sub(moved(tube([[0, -.64, -.2], [0, -.60, .7], [0, -.40, 1.25], [0, -.22, 1.72]], [.03, .035, .045, .07])), .05)
    # eyes sit deep under the brow with sagging bags beneath
    S.sub(ell([.93, .56, 1.02], [.18, .135, .18], rot(0, 40, 0)), .06, both=True); S.add(tube([[.99, .46, .78], [1.0, .40, .98], [.86, .43, 1.20]], [.055, .065, .05]), .05, both=True); S.add(tube([[1.02, .33, .70], [1.02, .27, .95], [.88, .30, 1.22]], [.045, .055, .04]), .07, both=True); S.add(tube([[1.0, .70, .78], [.99, .715, 1.00], [.82, .655, 1.21]], [.075, .085, .065]), .05, both=True)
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
                out.append((kind, b, d, L, L * r.uniform(.105, .15) + .010, r.uniform(.12, .34), [-side * nrm[0], 0, -fr - .5], broken, bone)); z += step * r.uniform(.72, 1.35) * max(nrm[0], .35)
    row(.34, 1.92, .135, UX, UY, -1, "head", (.13, .24), .015, [(1.45, .33), (.95, .27), (1.80, .30)], FANG, .22); row(.34, 2.19, .145, LX, LY, 1, "jaw", (.15, .27), .010, [(2.05, .44), (1.55, .38), (1.05, .30)], FANG, .30)
    row(.50, 1.75, .125, UX, UY, -1, "head", (.08, .13), .135, [], NEEDLE, -.05); row(.50, 2.00, .13, LX, LY, 1, "jaw", (.09, .14), .15, [], NEEDLE, -.05)
    for side in (1, -1): out.append((HOOK, [side * .40, .10, 1.50], [side * .10, -1, .42], .50, .052, .62, [-side * .12, -.1, -1], 0 if side > 0 else .22, "head"))
    return out


def flipper(h):
    """A heavy forelimb: half fin, half hauling hook."""
    S = sdf.Sculpt([.55, -1.35, -2.75], [2.45, .05, -.35], h); A, B, C = [.86, -.46, -.78], [1.46, -.57, -1.34], [1.76, -.64, -1.72]; S.add(ell([.95, -.50, -.86], [.42, .34, .46], rot(0, 45, 0))); S.add(tube([A, B, C], [.34, .25, .20], flat=.72), .16); T = np.array([[2.22, -.60, -1.70], [2.30, -.68, -2.00], [2.20, -.76, -2.27], [1.98, -.82, -2.46], [1.72, -.84, -2.52]]); K = np.array([1.70, -.63, -1.66])
    for i, t in enumerate(T): m = (K + t) / 2 + [0, .05, 0]; S.add(tube([K, m, t], [.13, .095, .055], flat=.85), .06)
    for a, b in zip(T[:-1], T[1:]): c = (a + b) / 2; g = K + (c - K) * .72; S.add(tube([K, (K + g) / 2, g], [.16, .15, .10], flat=.22), .05)
    S.puff([[1.10, -.40, -1.0], [1.45, -.45, -1.30]], .22, .035); return S.mesh(), T, K


def clay(ms, views, path, size=(800, 600), cols=2, light=None):
    from lib import look
    ims = [look.render([look.Obj(V, F, mesh.fast_normals(V, F), color=c, rough=.45) for V, F, c in ms], look.camera(*v), size, light or look.CLAY, ao_dist=1.0) for v in views]; return look.sheet(ims, cols, path)


def tooth_meshes(T, seed=5):
    r = np.random.default_rng(seed); return [(parts.tooth(b, d, L, R, bend, side, *kind, broken=br, rng=r), kind, bone) for kind, b, d, L, R, bend, side, br, bone in T]


if __name__ == "__main__" and sys.argv[1] == "clay":
    V, F = hide(.024); (P, Q), _, _ = flipper(.016); W = jaw_weights(V); Vc = close(V, W); c = (.42, .36, .38); iv = (.75, .68, .52); fl = [(P, Q, c), (P * f([-1, 1, 1]), Q[:, ::-1], c)]; tm = tooth_meshes(teeth()); T0 = [(v, parts.outward(v, t, v.mean(0)), iv) for (v, t), _, _ in tm]; T1 = [((v @ DROP[0].T + DROP[1]).astype(f) if b == "jaw" else v, parts.outward(v, t, v.mean(0)), iv) for (v, t), _, b in tm]
    clay([(V, F, c)] + fl + T1, [((0, -.35, .5), 35, 6, 8.0, 32), ((0, -.35, .4), 90, 0, 8.5, 32), ((0, -.5, .8), 5, -4, 7.0, 32), ((0, -.6, .8), 20, 25, 6.0, 32)], sys.argv[2]); clay([(Vc, F, c)] + fl + T0, [((0, 0, .5), 40, 8, 7.5, 32), ((0, 0, .6), 90, 2, 7.5, 32), ((0, 0, .8), 5, 2, 7.0, 32), ((0, 0, -2.2), 90, 4, 17, 32)], sys.argv[3])
