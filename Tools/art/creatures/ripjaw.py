"""RIPJAW: 2.8 m of flattened muscle behind a skull of fused bone plates. Barracuda crossed with a piranha in armour.

Space: +X left, +Y up, +Z snout, metres, head joint at the origin, body straight along -Z.
"""
import sys
import numpy as np
from lib import mesh, parts, sdf
from lib.bake import blend_normals, lerp, smoothstep, srgb, write_set
from lib.build import TEXTURES, Model, chain, rigid
from lib.detail import displace, gash, pits, warp
from lib.mesh import unit
from lib.native import BVH, decimate, fbm, polyline, seeds, worley
from lib.paint import blood, hsv_jitter, mottle, over, ramp, spots, tint
from lib.sdf import box, ell, loft, rot, tube

f = np.float32
SPINE = [-0.12, -0.33, -0.54, -0.75, -0.96, -1.17, -1.38, -1.59]
BONES = [("root", None, (0, 0, 0)), ("head", "root", (0, 0, 0)), ("jaw", "head", (0, -0.075, 0.035)), ("eye_l", "head", (.092, .083, .265)), ("eye_r", "head", (-.092, .083, .265)),
         ("gill_l", "head", (.140, -.01, -.085)), ("gill_r", "head", (-.140, -.01, -.085))] + \
        [(f"spine{i + 1}", "root" if i == 0 else f"spine{i}", (0, 0, z)) for i, z in enumerate(SPINE)] + \
        [("tail", "spine8", (0, .0, -1.80)), ("fin_l", "spine1", (.120, -.125, -.20)), ("fin_r", "spine1", (-.120, -.125, -.20)), ("dorsal", "spine2", (0, .20, -.42))]
NAMES = [b[0] for b in BONES]

# the mouth line in profile, corner to tip: y of the upper lip
LIP = sdf.smooth([.06, .14, .24, .34, .44, .52, .57], [-.082, -.070, -.052, -.046, -.050, -.046, -.030])
BODY = [(-2.03, 0, .001, .0022, .004, .004, 2), (-1.97, 0, .001, .0075, .024, .023, 2), (-1.91, 0, .001, .015, .044, .042, 2), (-1.84, 0, 0, .026, .059, .057, 2), (-1.76, 0, 0, .034, .062, .060, 2.1), (-1.55, 0, 0, .056, .098, .098, 2.2), (-1.20, 0, 0, .086, .152, .158, 2.3), (-.80, 0, 0, .112, .205, .222, 2.35),
        (-.45, 0, .005, .132, .240, .258, 2.4), (-.20, 0, .012, .143, .240, .238, 2.4), (-.02, 0, .015, .136, .215, .185, 2.4), (.06, 0, .0, .095, .14, .12, 2.2)]


PLATES = np.array([ # centres of the fused plates, left side (mirrored)
    [.000, .100, .500], [.045, .050, .455], [.000, .150, .330], [.080, .115, .345], [.085, .020, .360], [.000, .205, .130], [.095, .165, .150], [.120, .060, .150], [.110, -.020, .230],
    [.000, .235, -.060], [.110, .185, -.040], [.150, .080, -.030], [.150, -.060, .020], [.140, -.160, -.060], [.060, -.010, .560]], f)


def plates(V, seed=11):
    """Distance to the nearest suture and the plate it belongs to."""
    S = np.concatenate([PLATES, PLATES[PLATES[:, 0] > .01] * f([-1, 1, 1])]); q = V + np.stack([fbm(V, 9, 3, seed + i) for i in range(3)], 1) * f(.022); a, b, i = seeds(q, S); return (b - a) * .5, i


def gums(S, bone):
    """A collar of flesh round the root of every tooth."""
    for kind, base, d, L, R, *_, b in teeth()[0]:
        if b == bone and base[0] > 0: u = np.sign(d[1]); q = np.array(base) + np.array([0, u * (.013 if kind is FANG else .009), 0]); S.add(ell(q, [R * 1.75, .010, R * 1.75]), .006, both=True)


def skull(h):
    S = sdf.Sculpt([0, -.26, -.24], [.23, .40, .64], h, half=True)
    S.add(loft([(-.20, 0, .02, .138, .215, .19, 2.4, .10), (-.06, 0, .02, .152, .225, .19, 2.4, .12), (.05, 0, .02, .146, .205, .120, 2.5, .16), (.16, 0, .015, .130, .175, .090, 2.6, .22), (.27, 0, .008, .108, .142, .066, 2.6, .24),
                (.38, 0, 0, .084, .108, .050, 2.5, .24), (.47, 0, -.004, .066, .078, .045, 2.3, .2), (.53, 0, -.006, .052, .058, .040, 2.2, .1), (.565, 0, -.010, .038, .040, .030, 2.1, 0), (.585, 0, -.012, .020, .020, .016, 2, 0), (.592, 0, -.012, .004, .004, .004, 2, 0)]))
    # angry brow: a heavy shelf that hangs over the eyes and runs down to the nostrils
    S.add(tube([[.104, .150, -.02], [.110, .146, .10], [.108, .136, .20], [.098, .124, .28], [.078, .102, .36], [.052, .078, .44], [.028, .060, .51]], [.024, .034, .034, .030, .023, .016, .010], flat=.8), .045, both=True)
    S.add(tube([[0, .225, -.16], [0, .238, -.02], [0, .205, .12], [0, .160, .27], [0, .112, .40], [0, .060, .53]], [.020, .024, .018, .016, .015, .012]), .035) # keel
    # crest spikes that lead into the sail, cheek spikes
    S.add(tube([[0, .22, -.10], [0, .30, -.17], [0, .345, -.23]], [.026, .015, .004]), .020); S.add(tube([[0, .22, .03], [0, .268, -.02], [0, .295, -.065]], [.020, .011, .003]), .016)
    for a, b, c, r in (([.135, .06, -.09], [.172, .078, -.16], [.190, .092, -.225], .021), ([.145, -.055, -.07], [.182, -.072, -.135], [.200, -.090, -.195], .023), ([.128, -.150, -.05], [.156, -.185, -.110], [.166, -.214, -.160], .018)): S.add(tube([a, b, c], [r, r * .62, .003]), .018, both=True)
    # cheek plate and the jaw muscle window behind the mouth corner
    S.add(ell([.126, -.045, -.01], [.036, .125, .115], rot(0, 8, 0)), .030, both=True); S.add(ell([.118, .020, .165], [.024, .042, .080], rot(0, 14, 0)), .024, both=True); S.puff([[.150, -.02, .075], [.146, -.075, .060]], .045, -.012, both=True)
    # two eyes a side in deep sockets with thick rims
    S.sub(ell([.122, .080, .268], [.044, .031, .042], rot(0, 18, 0)), .012, both=True); S.add(tube([[.121, .052, .228], [.118, .045, .268], [.102, .053, .308]], [.010, .011, .009]), .012, both=True)
    S.sub(ell([.146, .066, .168], [.036, .021, .025], rot(0, 14, 0)), .010, both=True); S.add(tube([[.136, .043, .150], [.137, .041, .172], [.131, .047, .190]], [.006, .007, .006]), .009, both=True)
    # nostril pits, front teeth ridge, lip line
    S.sub(tube([[.036, .052, .505], [.050, .044, .485]], [.007, .009]), .008, both=True); S.sub(ell([.060, .022, .420], [.014, .006, .030], rot(20, 14, 0)), .008, both=True)
    zz = np.linspace(.07, .56, 18); lw = sdf.smooth([.07, .2, .35, .48, .56], [.128, .108, .080, .056, .022]); S.add(tube(np.stack([lw(zz), LIP(zz) + .006, zz], 1), .013), .014, both=True)
    # hollow mouth: carve up from below, leaving an arched palate
    S.sub(loft([(-.24, 0, -.11, .098, .09, .30, 2.2), (.02, 0, -.10, .100, .075, .30, 2.2), (.15, 0, -.085, .088, .062, .30, 2.2), (.30, 0, -.072, .064, .048, .3, 2.2), (.45, 0, -.066, .044, .036, .3, 2.2), (.535, 0, -.060, .026, .020, .3, 2.2), (.56, 0, -.06, .008, .008, .3, 2)]), .010)
    # everything below the lip line goes: a curtain following LIP
    def under(x, y, z): return (y - LIP(z)) * f(.95)
    cut = (under, np.array([-1, -1, .045], f), np.array([1, .1, 1], f)); S.sub(cut, .008); gums(S, "head")
    return S.mesh()


def jaw(h):
    S = sdf.Sculpt([0, -.36, -.12], [.23, .10, .74], h, half=True)
    S.add(loft([(-.07, 0, -.15, .108, .055, .060, 2.3), (.02, 0, -.150, .128, .075, .085, 2.4), (.10, 0, -.155, .132, .080, .102, 2.4), (.20, 0, -.156, .118, .092, .108, 2.4), (.31, 0, -.150, .098, .096, .102, 2.4), (.43, 0, -.134, .082, .080, .088, 2.4),
                (.54, 0, -.112, .068, .068, .078, 2.4), (.61, 0, -.090, .054, .064, .072, 2.3), (.645, 0, -.078, .038, .050, .056, 2.1), (.667, 0, -.070, .020, .028, .032, 2), (.675, 0, -.068, .004, .005, .006, 2)]))
    S.add(tube([[.110, -.115, -.03], [.128, -.150, .06], [.122, -.200, .16], [.094, -.220, .28], [.060, -.205, .42], [.030, -.178, .56]], [.030, .036, .030, .024, .020, .016]), .034, both=True) # mandible ridge
    S.add(ell([0, -.150, .625], [.044, .044, .050]), .03); S.add(tube([[0, -.175, .60], [0, -.212, .640], [0, -.236, .655]], [.024, .013, .004]), .016) # chin and its spur
    for z, y, r in ((.16, -.262, .013), (.27, -.257, .012), (.38, -.232, .011), (.49, -.204, .010)): S.add(tube([[.052, y + .022, z], [.060, y - .004, z - .022], [.063, y - .020, z - .045]], [r * 1.3, r * .8, .002]), .012, both=True) # spurs along the edge
    zz = np.linspace(.07, .64, 18); lw = sdf.smooth([.07, .2, .35, .5, .60, .64], [.130, .117, .096, .074, .050, .024]); top = sdf.smooth([.07, .2, .35, .5, .64], [-.090, -.070, -.064, -.062, -.040]); S.add(tube(np.stack([lw(zz) - .008, top(zz) - .006, zz], 1), .015), .016, both=True) # gum ridge
    S.sub(loft([(-.14, 0, -.09, .088, .20, .050, 2.2), (.05, 0, -.08, .098, .20, .062, 2.2), (.20, 0, -.072, .088, .20, .070, 2.2), (.35, 0, -.066, .068, .20, .064, 2.2), (.50, 0, -.060, .048, .2, .046, 2.2), (.60, 0, -.045, .024, .2, .026, 2.2), (.625, 0, -.04, .008, .2, .01, 2)]), .010)
    # tongue: a barbed slab
    S.add(loft([(-.02, 0, -.135, .050, .030, .03, 2), (.10, 0, -.122, .052, .026, .03, 2), (.25, 0, -.112, .040, .020, .03, 2), (.38, 0, -.100, .026, .014, .02, 2), (.45, 0, -.094, .010, .007, .01, 2)]), .012)
    S.sub(tube([[0, -.098, .06], [0, -.090, .25], [0, -.086, .42]], .005), .010); gums(S, "jaw")
    return S.mesh()


def body(h):
    S = sdf.Sculpt([0, -.32, -2.07], [.20, .32, .10], h, half=True); S.add(loft(BODY))
    S.puff([[.12, .10, -.18], [.11, .10, -.55], [.08, .07, -1.0]], [.10, .10, .07], .012, both=True); S.puff([[.11, -.13, -.30], [.10, -.12, -.70], [.07, -.08, -1.15]], [.10, .10, .07], .012, both=True) # flank muscles, split by the lateral line
    S.puff([[.150, .0, -.2], [.125, .0, -.7], [.09, .0, -1.2], [.055, 0, -1.6]], [.035, .035, .03, .02], -.010, both=True)
    S.add(tube([[.030, 0, -1.62], [.040, 0, -1.76], [.020, 0, -1.89]], [.010, .016, .004]), .016, both=True) # keels at the tail root
    S.puff([[0, -.25, -.25], [0, -.26, -.55]], [.06, .06], .012)
    S.sub(tube([[0, -.055, .16], [0, -.05, .0], [0, -.035, -.16], [0, -.02, -.34]], [.100, .088, .060, .022]), .02)
    return S.mesh()


def clay(meshes, views, path, size=(800, 600), light=None, cols=2, **kw):
    from lib import look
    ims = [look.render([look.Obj(V, F, mesh.fast_normals(V, F), color=c, rough=r) for V, F, c, r in meshes], look.camera(*v), size, light or look.CLAY, **kw) for v in views]
    return look.sheet(ims, cols, path)



# ---------------------------------------------------------------- surface detail
SKULL_CUTS = [[[.10, .16, .05], [.115, .13, .11], [.122, .10, .15]], [[.03, .19, .22], [.075, .14, .29], [.085, .10, .345]], [[-.02, .215, .10], [-.08, .185, .16], [-.105, .14, .20]], [[-.120, .05, .10], [-.115, .00, .20], [-.09, -.02, .33]], [[-.03, .12, .42], [-.055, .08, .44], [-.066, .04, .46]]]
JAW_CUTS = [[[.128, -.12, .14], [.120, -.17, .20], [.09, -.225, .25]], [[-.128, -.13, .05], [-.125, -.18, .13], [-.105, -.22, .20]], [[-.09, -.10, .40], [-.088, -.15, .43], [-.07, -.19, .45]], [[.075, -.09, .50], [.078, -.13, .53], [.06, -.17, .55]]]
BODY_CUTS = [[[.13, .14 - i * .055, -.42 - i * .035], [.135, .06 - i * .06, -.56 - i * .03], [.12, -.02 - i * .06, -.74 - i * .02]] for i in range(4)] + [[[-.10, .16, -.62], [-.12, .04, -.70], [-.12, -.12, -.72]], [[-.09, .13, -.70], [-.115, .02, -.78], [-.11, -.11, -.80]], [[-.07, .10, -1.05], [-.09, .02, -1.02], [-.08, -.08, -1.08]], [[.07, .08, -1.22], [.085, .0, -1.30], [.06, -.09, -1.30]]]


def bone_detail(V, F, seed, cuts, seeds_at=None):
    """Hide over fused plates: sutures, folds, pores, chips and claw marks. Returns the finished surface and what to paint."""
    if seeds_at is None: d, i = plates(V, seed)
    else: S = np.concatenate([seeds_at, seeds_at * f([-1, 1, 1])]); q = V + np.stack([fbm(V, 9, 3, seed + i) for i in range(3)], 1) * f(.02); a, b, i = seeds(q, S); d = (b - a) * .5
    r = np.random.default_rng(seed); lift = r.uniform(-.0014, .0018, 64)[i]; edge = d + fbm(V, 60, 3, seed + 3) * .0025; h = lift * smoothstep(0, .010, edge) - .0036 * np.exp(-np.maximum(edge, 0) ** 2 / .0026 ** 2)
    # skin drawn over the bone: folds that fork and die out, no two the same distance apart, and pores in patches
    q = V + np.stack([fbm(V, 11, 3, seed + 20 + i) for i in range(3)], 1) * f(.030); fold = smoothstep(.70, .97, fbm(q * f([1, .62, 1.25]), 15, 3, seed + 5, "ridged")) * smoothstep(-.25, .25, fbm(V, 7, 2, seed + 6)); fine = smoothstep(.66, .95, fbm(q * f([1, 1.3, .7]), 46, 3, seed + 14, "ridged")) * smoothstep(-.2, .3, fbm(V, 10, 2, seed + 15)); h -= .0026 * fold + .0010 * fine
    p = np.maximum(pits(V, 85, .0055, seed + 7) * smoothstep(-.1, .35, fbm(V, 9, 2, seed + 8)), .7 * pits(V, 170, .0032, seed + 16) * smoothstep(-.3, .2, fbm(V, 8, 2, seed + 17))); h -= .0020 * p; crack = smoothstep(.80, .95, fbm(V * f([1, 1, .55]), 16, 3, seed + 9, "ridged")) * smoothstep(.0, .3, fbm(V, 5, 2, seed + 10)); h -= .0020 * crack
    h += .0016 * fbm(V, 24, 4, seed + 11) + .0007 * fbm(V, 95, 3, seed + 12); g, sc = gash(V, cuts, .0075, .0062); h += g; H = displace(V, F, h)
    return H, dict(groove=np.clip(np.exp(-np.maximum(edge, 0) ** 2 / .0045 ** 2) * .8 + crack * .8 + p * .5 + fold * .45 + fine * .18, 0, 1), scar=sc, plate=((i * 37) % 11 / 10).astype(f))


def flank(V): return np.sign(V[:, 1]) * np.abs(V[:, 1]) # signed height, kept for readability


GILL_Z = [-.115, -.160, -.205, -.250]


def gill_front(q): return .034 * (1 - (2 * q - 1) ** 2) # the slits bow towards the head


def combs(P): return .5 + .5 * np.sin((P[:, 1] + .30 * P[:, 2]) * 2 * np.pi / .0058 + fbm(P, 30, 2, 41) * 2.6 + fbm(P, 7, 2, 46) * 9) * (.60 + .40 * fbm(P, 20, 2, 47)) # filaments: slanting, bunched, no two alike


def pleats(P): # 0..1: how deep in a furrow
    a = np.arctan2(P[:, 0], -(P[:, 1] + .01)) * .150; s = np.abs(np.sin(a * np.pi / .0155 + fbm(P * f([1, 1, .75]), 8, 3, 54) * 2.6 + fbm(P * f([1, 1, .25]), 26, 2, 55) * .7)) # they wander, run together and die out
    return (1 - s) ** 1.6 * smoothstep(-.45, .20, fbm(P * f([1.6, 1.6, .45]), 9, 3, 56) + .1) * smoothstep(-.060, -.135, P[:, 1]) * smoothstep(-.66, -.36, P[:, 2]) * smoothstep(.10, .0, P[:, 2])


def body_detail(V, F):
    y, z = V[:, 1], V[:, 2]; back = smoothstep(-.12, -.30, z); s = z + .55 * np.abs(np.abs(y) - .085 * smoothstep(-1.9, -.4, z)) + fbm(V, 5, 2, 31) * .02 # W-shaped muscle blocks
    c = np.abs(np.sin(s * np.pi / .062)); h = .0045 * (c ** .55 - .7) * back * smoothstep(-1.92, -1.5, z) * (.6 + .4 * fbm(V, 4, 2, 32)) * (1 - .45 * smoothstep(.060, .012, np.abs(V[:, 0])) * (y > 0)); a, b, i = worley(V * f([1, 1.25, .72]), 62, 1, 33); h += .0011 * smoothstep(0, .006, b - a) * smoothstep(-.3, .4, fbm(V, 6, 2, 34)); ridge = smoothstep(.075, .015, np.abs(V[:, 0])) * (y > 0) * back; h += ridge * (.0065 * fbm(V * f([1.6, 1, 1]), 17, 3, 37) - .0030 * smoothstep(.70, .96, fbm(V, 34, 3, 38, "ridged"))); h += .0020 * fbm(V * f([1, 1, .45]), 20, 4, 35) + .0006 * fbm(V, 110, 2, 36)
    # bony studs down the lateral line and along both edges of the back
    stud = np.zeros(len(V), f); r = np.random.default_rng(8)
    for side in (1, -1):
        for k in range(17):
            zz = -.36 - k * .088 + r.uniform(-.015, .015)
            for yy, sz in ((.0 + r.uniform(-.03, .03), .019 * (r.random() < .8)),):
                w = np.interp(zz, [-1.9, -1.55, -1.2, -.8, -.45, -.2], [.024, .056, .086, .112, .132, .143]); u = np.interp(zz, [-1.9, -1.55, -1.2, -.8, -.45, -.2], [.06, .098, .152, .205, .24, .24]); py = yy * u; px = side * w * (1 - min(abs(yy), .98) ** 2.4) ** (1 / 2.4); size = max(sz, .001) * r.uniform(.5, 1.2) * (.55 + .45 * u / .24)
                e = (V - f([px, py, zz])) * f([1, 1.35, .72]); d = np.linalg.norm(e, axis=1); m = d < size * 1.6; t = np.clip(1 - (d[m] / size) ** 2, 0, 1); stud[m] = np.maximum(stud[m], np.sqrt(t) * (1 if yy < .1 else .42)) # those on the back stay low and dull, or they flash like tiles
    h += .0085 * stud; g, sc = gash(V, BODY_CUTS, .0105, .0070); h += g
    slit = np.zeros(len(V), f); q = np.clip((.125 - y) / .28, 0, 1); inside = smoothstep(.0, .06, q) * smoothstep(1., .94, q); slim = np.maximum(np.sin(np.pi * q), 1e-3) ** .45 # a slit runs out to a point at both ends
    for zf in GILL_Z: u = .5 + ((zf + gill_front(q) - z) / .042 - .5) / slim; slit = np.maximum(slit, inside * smoothstep(.10, .36, u) * smoothstep(1.0, .68, u))
    slit *= (np.abs(V[:, 0]) > .06); h -= .012 * slit; h += slit * .0060 * (combs(V) - .5); h -= .0062 * pleats(V) * (1 - slit); H = displace(V, F, h); return H, dict(scar=sc, stud=stud, gill=slit, muscle=c * back)


# ---------------------------------------------------------------- teeth
LW = sdf.smooth([.07, .2, .35, .48, .555, .585], [.126, .106, .078, .054, .030, .008]); LWJ = sdf.smooth([.07, .2, .35, .5, .60, .655], [.122, .110, .090, .068, .046, .014]); JTOP = sdf.smooth([.07, .2, .35, .5, .655], [-.092, -.072, -.066, -.064, -.050])
FANG, NEEDLE = (5, 3), (4, 2)


def teeth():
    """Two crowded rows top and bottom, no two alike; the long ones slide past the outside of the other jaw."""
    r = np.random.default_rng(23); out = []
    def row(z0, z1, step, X, Y, up, bone, lens, inset, fangs, scale):
        z = z0 + r.uniform(0, step); places = []
        while z < z1: places.append(z); z += step * r.uniform(.72, 1.32)
        for side in (1, -1):
            for z in places:
                big = next((l for a, l in fangs if abs(a - z) < step * .5), 0); L = (big or np.interp(z, [z0, z1], lens) * r.uniform(.5, 1.4)) * scale * (r.uniform(.88, 1.08) if big else 1); fr = np.clip((z - .42) / .2, 0, 1)
                sink = .017 if big else .012; L += sink - .006; x = float(X(z)) - inset; base = [side * x, float(Y(z)) - up * sink, z]; d = [side * (.20 + .10 * r.uniform(-1, 1)) * (1 - fr * .4), up, .10 + fr * .30 + r.uniform(-.20, .20)]; broken = r.uniform(.25, .55) if r.random() < (.16 if big else .10) else 0
                out.append((FANG if big else NEEDLE, base, d, L, (.0105 if big else .0062) * (.75 + L * 4.0) * r.uniform(.9, 1.15), r.uniform(.10, .30) * (1 if r.random() < .85 else -1), [-side * .3, 0, -1], broken, bone))
    row(.125, .58, .036, LW, LIP, -1, "head", (.030, .058), .010, [(.525, .100), (.43, .082), (.30, .066)], 1); row(.12, .65, .036, LWJ, JTOP, 1, "jaw", (.028, .060), .013, [(.625, .135), (.555, .085), (.46, .108), (.33, .078), (.21, .060)], 1)
    row(.18, .52, .046, LW, lambda z: LIP(z) + .010, -1, "head", (.020, .034), .026, [], 1); row(.18, .58, .046, LWJ, lambda z: JTOP(z) - .010, 1, "jaw", (.020, .034), .026, [], 1); return out, r


def dense_tooth(kind, L, R):
    """The detailed crown each kind of tooth is baked from."""
    V, F = parts.tooth([0, 0, 0], [0, 1, 0], L, R, .2, [0, 0, 1], 48, 60); t = np.append(np.repeat(np.linspace(0, 1, 61)[:-1] ** .9, 48), 1).astype(f); q = V * f([1, .10, 1]); V = displace(V, F, R * (.10 * fbm(q, 2.2 / R, 3, 5) + .05 * fbm(V, 1.2 / R, 3, 6))); return dict(V=V, F=F, attr=dict(tooth=t))


# ---------------------------------------------------------------- assembly
def back_line(z): K = np.array(BODY); K = K[np.argsort(K[:, 0])]; return np.interp(z, K[:, 0], K[:, 2] + K[:, 4]), np.interp(z, K[:, 0], K[:, 2] - K[:, 5])


def build(h=.0025):
    m = Model("ripjaw", "Ripjaw", BONES); n = NAMES; spine = lambda V: chain(-V[:, 2], [0] + [-z for z in SPINE] + [1.80], ["head"] + [f"spine{i + 1}" for i in range(8)] + ["tail"], n, .9); r = np.random.default_rng(4)
    sv, sf = skull(h); jv, jf = jaw(h); bv, bf = body(h * 1.5); sv, jv, bv = (mesh.relax(v, t, 3) for v, t in ((sv, sf), (jv, jf), (bv, bf))); sv, jv = warp(sv), warp(jv)
    # ------------------------------ skull and jaw: decimated from the sculpt, sharpest round eyes and lips
    hs, As = bone_detail(sv, sf, 11, SKULL_CUTS); J = f([[.05, -.07, .60], [.03, -.16, .62], [.09, -.10, .46], [.07, -.19, .47], [.115, -.11, .28], [.09, -.21, .30], [.13, -.12, .10], [.11, -.21, .13], [.115, -.14, -.05]]); hj, Aj = bone_detail(jv, jf, 47, JAW_CUTS, J)
    inner = lambda V, N, up: smoothstep(.2, .6, N[:, 1] * up) * (np.abs(V[:, 0]) < np.interp(V[:, 2], [.05, .35, .6], [.115, .078, .03]))
    for V, F, H, A, name, bone, up, tris, prof in ((sv, sf, hs, As, "skull", "head", -1, 1420, LIP), (jv, jf, hj, Aj, "jaw", "jaw", 1, 980, JTOP)):
        N = mesh.fast_normals(V, F); mouth = smoothstep(.004, -.006, (prof(V[:, 2]) - V[:, 1]) * -up if False else (V[:, 1] - prof(V[:, 2])) * -up - .0) # beyond the lip line, looking into the mouth
        wet = np.clip(inner(V, N, up) + 0, 0, 1) * (V[:, 2] > -.25); tongue = (np.abs(V[:, 0]) < .056) * smoothstep(-.150, -.128, V[:, 1]) * inner(V, N, up) * (V[:, 2] < .46) if name == "jaw" else wet * 0; A.update(mouth=wet, tongue=tongue.astype(f)); lip = np.exp(-((V[:, 1] - prof(V[:, 2])) / .03) ** 2); eyes = np.exp(-(np.linalg.norm(V * f([np.sign(.5), 1, 1]) * 0 + np.stack([np.abs(V[:, 0]), V[:, 1], V[:, 2]], 1) - f([.115, .08, .262]), axis=1) / .06) ** 2)
        k = np.where((V[:, 2] > (-.17 if name == "skull" else -.12)))[0]; imp = (1 + 1.6 * lip + 5 * eyes * (name == "skull")) * (1 - .82 * wet)
        lv, lt, _ = decimate(V, F, tris, imp); lv, lt = parts.visible(lv, lt, [(bv, bf)], .012) if name == "skull" else (lv, lt); fn = mesh.face_normals(lv, lt); c = lv[lt].mean(1); w = smoothstep(.2, .6, fn[:, 1] * up) * (np.abs(c[:, 0]) < np.interp(c[:, 2], [.05, .35, .6], [.115, .078, .03]))
        lab = np.where(w > .5, 0, np.where(np.abs(fn[:, 1]) > .80, 1 + (fn[:, 1] > 0), np.where(fn[:, 0] > 0, 3, 4))); m.add(name, lv, lt, rigid(len(lv), bone, n), charts=lab, cage=.014, hi=[dict(V=H, F=F, attr=A)], lod=.24, density=1.18, ao_dist=.16, sees=("body",) if name == "skull" else ())
    # ------------------------------ body: even loops, so the swimming wave bends it cleanly. Its uv is cut low on the flanks: a seam along the spine shows as a line
    hb, Ab = body_detail(bv, bf); zs = -np.concatenate([np.linspace(.02, .30, 5), np.linspace(.38, 1.55, 18), [1.64, 1.73, 1.81, 1.88, 1.94, 1.985, 2.018]]); G = parts.rings(bv, bf, [(0, .0, z) for z in zs], 18, power=.85); F, U, ch = parts.ring_mesh(G, [6, 12]); V = G.reshape(-1, 3).astype(f); F2 = parts.outward(V, F)
    if F2 is not F: U = U[:, ::-1]
    m.add("body", V, F2, spine(V), U, ch, cage=.022, hi=[dict(V=hb, F=bf, attr=Ab)], lod=.36, sees=("skull",), ao_dist=.10)
    # throat you look down when the mouth opens
    ts = [(.10, -.055, .070), (.02, -.052, .082), (-.08, -.045, .070), (-.20, -.030, .050), (-.34, -.018, .012)]; P = [(0, y, z) for z, y, _ in ts]; V, F, U = mesh.tube(P, [q[2] for q in ts], 10, cap0=False); F, U = F[:, ::-1], U[:, ::-1]
    def ribs(V): return .010 * np.sin(V[:, 2] * 2 * np.pi / .034 + fbm(V, 14, 2, 3) * 2.5) + .006 * fbm(V, 22, 3, 4)
    q = mesh.bez([(p[0], p[1], p[2]) for p in P], 90); rr = np.interp(np.linspace(0, 1, 90), np.linspace(0, 1, 5), [a[2] for a in ts]); HV, HF, _ = mesh.tube(q, rr, 96, cap0=False); HF = HF[:, ::-1]; HV = displace(HV, HF, ribs(HV)); m.add("throat", V, F, spine(V), U, cage=.02, hi=[dict(V=HV, F=HF, attr=dict(throat=np.ones(len(HV), f)))], density=.5, lod=.5, ao_dist=.12)
    # cheeks: a torn web of skin between the jaws
    zc = np.linspace(.055, .215, 5); q = lambda X, Y, k, dx, dy: np.stack([X(zc) - dx, Y(zc) + dy, zc], 1); A0 = q(LW, LIP, 0, .010, .004); C0 = q(LWJ, JTOP, 0, .012, -.006); M0 = (A0 + C0) / 2 - [.022, 0, 0]; M0[:, 2] -= [.0, .004, .010, .022, .045]; G = np.stack([A0, M0, C0]); V = G.reshape(-1, 3).astype(f); F = mesh.grid(5, 3, False); W = np.concatenate([rigid(5, "head", n), (rigid(5, "head", n) + rigid(5, "jaw", n)) / 2, rigid(5, "jaw", n)]); O = np.stack([A0, (A0 + C0) / 2 + [[.004, -.075, .01]], C0 + [[0, -.15, 0]]]); U = parts.flat_grid(O)[F]
    if mesh.face_normals(V, F)[:, 0].mean() < 0: F, U = F[:, ::-1], U[:, ::-1]
    m.add("cheek", V, F, W, U, cage=.01, copies=[(V - f([.002, 0, 0]), W, True), (V * f([-1, 1, 1]), W[:, m.swap], True), (V * f([-1, 1, 1]) + f([.002, 0, 0]), W[:, m.swap], False)], density=.8, lod=0)
    # ------------------------------ eyes
    for nm, c, rad, ax, bone, seg in (("eye_big", (.092, .083, .265), .0285, (1, .12, .42), "eye_l", (12, 6)), ("eye_small", (.123, .067, .168), .0165, (1, .16, .22), "head", (9, 4))): V, F, U = parts.eye(c, rad, ax, *seg); W = rigid(len(V), bone, n); d = (V - f(c)) @ unit(np.array(ax)).astype(f) / rad; m.add(nm, V, F, W, U, mirror=True, density=2.2, cage=.003, hi=[dict(V=V, F=F, N=unit(V - f(c)).astype(f), attr=dict(eye=d))], lod=.5 if nm == "eye_big" else 0)
    # ------------------------------ teeth
    T, _ = teeth(); rr = np.random.default_rng(77)
    for kind, nm, L, R in ((FANG, "fang", .10, .0125), (NEEDLE, "needle", .045, .0070)):
        V, F = parts.tooth([0, 0, 0], [0, 1, 0], L, R, .2, [0, 0, 1], *kind); P = [t for t in T if t[0] is kind]; cp = []
        for _, base, d, ln, rad, bend, side, br, bone in P: v, _ = parts.tooth(base, d, ln, rad, bend, side, *kind, broken=br, rng=rr); cp.append((v, rigid(len(v), bone, n), False))
        F = parts.outward(V, F, V.mean(0)); U = parts.tooth_uv(*kind, 2 * np.pi * R, L)
        if (F != parts.tooth([0, 0, 0], [0, 1, 0], L, R, .2, [0, 0, 1], *kind)[1]).any(): U = U[:, ::-1]
        p = m.add(nm, V, F, rigid(len(V), "head", n), U, copies=cp, density=1.6, cage=R * .6, hi=[dense_tooth(kind, L, R)], lod=1 if nm == "fang" else 0, ao_dist=.004); p.template = True
    # ------------------------------ gill flaps: ragged leaves hinged at their front edge
    bb = BVH(bv, bf); qs = np.linspace(0, 1, 8); Go, Wo = [], []; hiG = []
    def flap(k, qs, us, rag):
        y = .125 - .28 * qs; zf = GILL_Z[k] + gill_front(qs) + .012; ln = (.058 + .006 * (k == 3)) * np.sin(np.pi * np.clip(qs * .92 + .04, 0, 1)) ** .5 * (1 + rag); P = np.stack([np.full_like(y, .4), y, zf], 1); t, kk, _ = bb.cast(P, np.tile(f([-1, 0, 0]), (len(P), 1))); x0 = .4 - t; Q = np.stack([np.full_like(y, .4), y, zf - ln], 1); t, kk, _ = bb.cast(Q, np.tile(f([-1, 0, 0]), (len(Q), 1))); x1 = .4 - t
        return np.stack([np.stack([x0 + (x1 - x0) * u + .020 * np.sin(np.pi * .5 * u) ** 1.3 * np.sin(np.pi * qs) ** .5 - .003 * (1 - u), y, zf - ln * u], 1) for u in us])
    for k in range(4):
        rag = r.uniform(-.20, .16, 8); us = np.array([0, .55, 1.0]); G = flap(k, qs, us, rag); V = G.reshape(-1, 3).astype(f); F = mesh.grid(8, 3, False); U = parts.flat_grid(G)[F]; w = np.repeat([0, .6, 1.0], 8)[:, None]; W = spine(V) * (1 - w) + rigid(len(V), "gill_l", n) * w
        if mesh.face_normals(V, F)[:, 0].mean() < 0: F, U = F[:, ::-1], U[:, ::-1]
        qd = np.linspace(0, 1, 90); ud = np.linspace(0, 1, 40); H = flap(k, qd, ud, np.interp(qd, qs, rag)); hv = H.reshape(-1, 3).astype(f); hf = mesh.grid(90, 40, False); hf = hf if mesh.face_normals(hv, hf)[:, 0].mean() > 0 else hf[:, ::-1]; e = np.repeat(ud, 90).astype(f); hv = displace(hv, hf, .0030 * fbm(hv * f([1, .5, 2]), 26, 3, 60 + k) + .0020 * (e > .9)); m.add(f"flap{k}", V, F, W, U, mirror=True, cage=.012, hi=[dict(V=hv, F=hf, attr=dict(flap=e))], lod=.35 if k in (0, 2) else 0, sees=("body",), ao_dist=.05)
        N = mesh.normals(V, F); Vi = V - N * f(.0028); m.add(f"flapin{k}", Vi, F[:, ::-1], W, U[:, ::-1] + f([0, 1]), mirror=True, cage=.01, hi=[dict(V=hv - mesh.fast_normals(hv, hf) * f(.0028), F=hf[:, ::-1], attr=dict(gill=np.ones(len(hv), f), flap=e))], lod=0, density=.6)
    # ------------------------------ fins
    def fin(name, fan, rows, wfun, lod=.5, density=.9, mirror=False, **kw):
        q = fan.build(rows, plane=True, **kw); W = wfun(q["A"], q["at"][:, 1]); cp = [(q["B"], W, True)]
        if mirror: cp += [(q["A"] * f([-1, 1, 1]), W[:, m.swap], True), (q["B"] * f([-1, 1, 1]), W[:, m.swap], False)]
        m.add(name, q["A"], q["F"], W, q["uv"], cage=.010, copies=cp, hi=[q["hi"]], lod=lod, density=density, ao_dist=.03)
    z = np.array([-.17, -.27, -.37, -.47, -.57, -.67, -.77, -.87, -.98]); L = np.array([.19, .31, .385, .40, .37, .33, .265, .19, .11]); an = np.radians([14, 24, 31, 36, 41, 45, 49, 54, 58]); y0 = back_line(z)[0] - .022; roots = np.stack([z * 0, y0, z], 1); tips = roots + np.stack([z * 0, np.cos(an) * L, -np.sin(an) * L], 1)
    mix = lambda bone, a: lambda V, t: spine(V) * (1 - (smoothstep(.05, 1, t) * a)[:, None]) + rigid(len(V), bone, n) * (smoothstep(.05, 1, t) * a)[:, None]
    fin("sail", parts.Fan(roots, tips, [[0, .02, .05]] * 9, [.010, .012, .012, .012, .011, .010, .009, .008, .006], [(.13, .20, .15), (.12, .24, .20), (.30, .58, .28), (.11, .19, .13), (.17, .25, .15), (.16, .30, .46), (.20, .27, .17), (.15, .30, .27)], billow=.014, seed=2), [0, .35, .70, 1], lambda V, t: mix("dorsal", 1)(V, t * np.interp(V[:, 2], [-1.25, -.75, -.55], [0, .16, .62])), lod=.45)
    roots = np.linspace([.112, -.095, -.150], [.104, -.150, -.262], 6); tips = np.array([[.42, -.285, -.40], [.385, -.345, -.50], [.315, -.365, -.545], [.255, -.345, -.545], [.195, -.300, -.505], [.150, -.240, -.430]]); full = lambda bone: lambda V, t: spine(V) * (1 - smoothstep(.0, .16, t))[:, None] + rigid(len(V), bone, n) * smoothstep(.0, .16, t)[:, None]
    fin("pectoral", parts.Fan(roots, tips, [[.03, .045, .02]] * 6, [.012, .010, .008, .007, .006, .005], [(.10, .16), (.20, .12), (.45, .22), (.14, .24), (.30, .22)], billow=.006, seed=5), [0, .4, .75, 1], full("fin_l"), mirror=True)
    z = np.array([-1.17, -1.25, -1.33, -1.42]); b = back_line(z); L = np.array([.10, .15, .13, .07]); an = np.radians([30, 40, 50, 58]); roots = np.stack([z * 0, b[0] - .012, z], 1); fin("dorsal2", parts.Fan(roots, roots + np.stack([z * 0, np.cos(an) * L, -np.sin(an) * L], 1), [[0, .01, .02]] * 4, .007, [(.2,), (.35,), (.2,)], seed=8), [0, .5, 1], mix("spine7", 0), lod=0)
    z = np.array([-1.10, -1.20, -1.30, -1.41, -1.50]); b = back_line(z); L = np.array([.14, .20, .17, .11, .06]); an = np.radians([28, 38, 48, 55, 62]); roots = np.stack([z * 0, b[1] + .012, z], 1); fin("anal", parts.Fan(roots, roots + np.stack([z * 0, -np.cos(an) * L, -np.sin(an) * L], 1), [[0, -.01, .02]] * 5, .008, [(.2,), (.5,), (.25,), (.2,)], seed=9), [0, .5, 1], mix("spine7", 0), lod=.5)
    roots = np.linspace([.050, -.196, -.72], [.044, -.186, -.80], 4); tips = np.array([[.150, -.335, -.88], [.120, -.345, -.92], [.090, -.315, -.94], [.066, -.265, -.92]]); fin("pelvic", parts.Fan(roots, tips, [[.01, .015, .01]] * 4, .007, [(.18,), (.35,), (.2,)], seed=12), [0, .5, 1], mix("spine4", 0), lod=0, mirror=True)
    # The tail: scales run out over its middle to a point, a long upper lobe, a shorter lower one, and a torn edge between.
    roots = np.array([[0, .048, -1.790], [0, .042, -1.830], [0, .032, -1.866], [0, .018, -1.890], [0, .002, -1.900], [0, -.016, -1.890], [0, -.030, -1.866], [0, -.041, -1.830], [0, -.047, -1.790]]); tips = np.array([[0, .505, -2.150], [0, .415, -2.180], [0, .285, -2.140], [0, .160, -2.088], [0, .045, -2.058], [0, -.072, -2.066], [0, -.178, -2.104], [0, -.275, -2.146], [0, -.350, -2.124]]); bend = [[0, .070, .062], [0, .046, .026], [0, .020, .004], [0, .006, 0], [0, 0, 0], [0, -.006, 0], [0, -.018, .004], [0, -.040, .020], [0, -.056, .048]]
    fin("tailfin", parts.Fan(roots, tips, bend, [.017, .010, .008, .007, .007, .007, .008, .010, .014], [(.09, .20, .08), (.12, .30, .11), (.10, .17, .23), (.21, .11, .08), (.08, .13, .25), (.10, .33, .13), (.16, .10, .09), (.08, .22, .10)], billow=.007, seed=15), [0, .24, .50, .77, 1], full("tail"), lod=.45)
    return m


# ---------------------------------------------------------------- paint
def paint(b, name="ripjaw", folder=TEXTURES):
    P, N, a = b.P, b.N, b.a; n = len(P); is_ = b.is_part; z = P[:, 2]; cur = b.curvature(1.6); wide = b.curvature(6)
    # Skull and neck cover each other only while the head points ahead. Wrenched round, what lay underneath is bared: dim then, not black.
    ao = np.where((is_["skull"] & (z < .05)) | (is_["body"] & (z > -.34)), np.maximum(b.ao, .60), b.ao).astype(f); cav = np.clip(1 - ao, 0, 1)
    top, bot = back_line(z); t = np.clip((P[:, 1] - (top + bot) / 2) / ((top - bot) / 2), -1.2, 1.2); wob = fbm(P, 7, 4, 3) * .35; flow = P * f([1, 1, .45])
    # ------------------------------ skin: near-black teal back, broken flank, dirty bone belly
    c = ramp(t + wob, (-.62, "#c3bba4"), (-.38, "#a7a48f"), (-.12, "#5d7a72"), (.18, "#3a5a59"), (.55, "#1c3539"), (1.0, "#122528"))
    bars = smoothstep(.15, .55, fbm(np.stack([P[:, 0] * .5, P[:, 1] * 1.2, z * 7.5], 1), 1.0, 3, 21) + .25 * t) * smoothstep(-.55, .15, t); c = lerp(c, c * srgb("#6d8a86") * .8, bars * .75) # broken ambush stripes
    c = lerp(c, c * 1.35 + srgb("#5f7f70") * .06, mottle(flow, .05, 5, .4) * .45 * (1 - bars)); c = hsv_jitter(c, fbm(P, 11, 3, 6) * 1.6, fbm(P, 6, 3, 7) * .5, fbm(flow, 30, 4, 8) * .30); c = lerp(c, srgb("#8d9a84") * .8, spots(flow, .022, 9, .22) * smoothstep(-.4, .3, t) * .5)
    c = lerp(c, c * .55, a["muscle"] * 0 + smoothstep(.55, .1, a["muscle"]) * is_["body"] * .55); sm = .60 + .10 * fbm(P, 40, 3, 10) - .10 * bars - .28 * smoothstep(.10, .65, t); thin = np.full(n, .28, f)
    st = a["stud"]; c = lerp(c, ramp(st, (0, "#33453f"), (.5, "#55625a"), (1, "#857f6c")), smoothstep(.12, .45, st) * .8); sm = sm - .20 * smoothstep(.2, .6, st) - .22 * smoothstep(.09, .02, np.abs(P[:, 0])) * smoothstep(.4, .8, t)
    pl = pleats(P) * is_["body"]; c = lerp(c, c * srgb("#b08a78") * .60, pl * .80); c = c * (1 + .30 * fbm(P * f([1, 1, .5]), 34, 4, 57) * smoothstep(-.05, -.14, P[:, 1]) * smoothstep(-.8, -.3, z) * is_["body"])[:, None]
    # ------------------------------ fused bone: same dark back, worn to old ivory on every edge
    bone = is_["skull"] | is_["jaw"]; hb = np.where(is_["jaw"], -.25, 0) + (P[:, 1] + .02) / .24 + fbm(P, 6, 4, 13) * .55 + (a["plate"] - .5) * .55; k = ramp(hb, (-1.0, "#857a64"), (-.45, "#72705f"), (.0, "#5a645a"), (.45, "#40554f"), (.95, "#223a3a")); wear = np.clip(smoothstep(.15, .9, cur + fbm(P, 45, 3, 14) * .5) + smoothstep(.35, 1.1, wide) * .6, 0, 1)
    k = lerp(k, srgb("#cdbf9d"), wear * .72 * smoothstep(-.6, .3, fbm(P, 9, 3, 15) + .35)); k = lerp(k, k * srgb("#7c5a3a") * 1.5, mottle(P, .035, 16, .3) * .35); k = lerp(k, srgb("#1a1712"), np.clip(a["groove"], 0, 1) * .80); k = lerp(k, k * srgb("#8aa06a") * 1.2, smoothstep(.1, .5, fbm(P, 13, 4, 17) + cav * .5) * .35); k = hsv_jitter(k, fbm(P, 20, 3, 18) * 1.4, 0 * z, fbm(P, 55, 3, 19) * .26)
    c = np.where(bone[:, None], k, c); sm = np.where(bone, .46 + .20 * wear - .25 * a["groove"] + .08 * fbm(P, 60, 2, 20), sm); thin = np.where(bone, .05, thin)
    # ------------------------------ scars: pale, tight, shiny
    s = np.clip(a["scar"], 0, 1); c = lerp(c, lerp(np.tile(srgb("#b58f80"), (n, 1)), np.tile(srgb("#d9c8b2"), (n, 1)), bone.astype(f)), smoothstep(.25, .85, s) * .72); c = over(c, "#5a2a28", np.exp(-((s - .32) / .14) ** 2) * .45 * (s > .05)); sm = sm + .12 * smoothstep(.4, .9, s)
    # ------------------------------ mouth, gums, tongue, throat
    w = a["mouth"] * bone; lipd = np.abs(P[:, 1] - np.where(is_["jaw"], JTOP(z), LIP(z))); gum = np.exp(-(lipd / .021) ** 2) * bone * (z > .05); flesh = ramp(fbm(P, 20, 4, 25) + .15, (-.4, "#3f0a10"), (.0, "#7c191e"), (.4, "#a43530")); c = lerp(c, flesh, np.clip(np.maximum(w * smoothstep(.3, .7, w), gum * .92 * smoothstep(-.35, .25, fbm(P, 28, 3, 26) + .25)), 0, 1)); sm = np.where(w > .4, .80, sm + gum * .25); thin = np.maximum(thin, w * .9)
    tg = a["tongue"] * bone; c = lerp(c, ramp(fbm(P, 60, 3, 27), (-.4, "#5d1a22"), (.4, "#a34a48")), tg * .8); v = smoothstep(.86, .97, fbm(P * f([1, 1, .5]), 26, 3, 28, "ridged")) * (w + gum) ; c = over(c, "#3d0a18", v * .55)
    th = is_["throat"]; deep = smoothstep(.10, -.30, z); q = ramp(deep, (0, "#86191f"), (.5, "#560d14"), (1, "#1c0406")); q = q * (1 + .5 * fbm(P, 26, 3, 29))[:, None]; c = np.where(th[:, None], q, c); sm = np.where(th, .82, sm)
    ch = is_["cheek"]; c = np.where(ch[:, None], ramp(fbm(P * f([1, .3, 1]), 60, 4, 30), (-.4, "#5a1216"), (0, "#93302f"), (.4, "#c07060")), c); sm = np.where(ch, .74, sm); thin = np.where(ch, 1, thin)
    # ------------------------------ gills: raw red combs
    g = np.clip(np.maximum(a["gill"] * is_["body"], a["gill"] * np.sum([is_[f"flapin{i}"] for i in range(4)], 0)), 0, 1); raw = ramp(combs(P) * .7 + .15 + fbm(P, 24, 3, 31) * .5, (0, "#3a070b"), (.5, "#82191b"), (1, "#bd4438")); raw = lerp(raw, raw * .42, smoothstep(.55, 1, g) * is_["body"] * .8); c = lerp(c, raw, smoothstep(.15, .6, g)); sm = lerp(sm, .84, smoothstep(.2, .6, g)); thin = np.maximum(thin, g * .6)
    inner = np.sum([is_[f"flapin{i}"] for i in range(4)], 0) > 0; c = np.where(inner[:, None], ramp(fbm(P * f([1, .30, 1.4]), 46, 4, 48) + .1, (-.5, "#2c0609"), (0, "#561114"), (.5, "#7f2623")), c); thin = np.where(inner, .15, thin); sm = np.where(inner, .70, sm)
    # the covers: skin drawn tight over gill rays, veined, dark where each grows out from under the one before it
    fl = np.sum([is_[f"flap{i}"] for i in range(4)], 0) > 0; e = a["flap"]; rays = np.sin(P[:, 1] * 2 * np.pi / .0190 + fbm(P, 11, 3, 49) * 7) * (.55 + .9 * fbm(P, 14, 2, 58)) * smoothstep(.02, .3, e); lid = c * (1 + .13 * rays + .70 * fbm(P * f([1, .55, 1]), 38, 4, 50))[:, None]
    lid = over(lid, "#4d1f1c", smoothstep(.84, .97, fbm(P * f([1, .6, 1]), 30, 3, 53, "ridged")) * .55); lid = lerp(lid, lid * .40, smoothstep(.42, .0, e) * .85); c = np.where(fl[:, None], lid, c); sm = np.where(fl, sm + .10 * rays, sm)
    c = np.where(fl[:, None], over(c, "#b3382e", smoothstep(.72, 1, e + fbm(P, 40, 3, 32) * .3) * .85), c)
    # ------------------------------ fins: smoky skin, bony spines, ragged pale edges
    fins = np.sum([is_[i] for i in ("sail", "pectoral", "dorsal2", "anal", "pelvic", "tailfin")], 0) > 0; near, along, edge = a["fin"][:, 0], a["fin"][:, 1], a["fin"][:, 2]; ray = fbm(np.stack([P[:, 0] * 40, near * 26, along * 2.0], 1), 1, 3, 33); m = ramp(along + ray * .35 + fbm(P, 14, 3, 34) * .45, (0, "#1a3032"), (.45, "#35524e"), (.8, "#6e4d43"), (1.05, "#8c4e41")); m = m * (1 + .8 * ray)[:, None] * (1 - .35 * smoothstep(.1, .5, fbm(P, 22, 3, 45)))[:, None]
    wob = near + .010 * fbm(np.stack([near * 6, along * 3, P[:, 2] * 5], 1), 1, 2, 48); fork = smoothstep(.46, .62, along + .10 * fbm(P, 9, 2, 49)); comb = lambda k: .5 + .5 * np.cos(2 * np.pi * wob * k); soft = lerp(smoothstep(.55, .95, comb(4)), smoothstep(.45, .92, comb(8)), fork) * smoothstep(.05, .12, near) * (.55 + .45 * smoothstep(-.4, .3, fbm(P, 26, 2, 50))); knots = .90 + .10 * np.cos(along * 2 * np.pi * 20)
    m = m * (1 - .30 * smoothstep(.45, .05, soft) * smoothstep(.05, .12, near))[:, None]; m = lerp(m, ramp(along, (0, "#4a5a50"), (.55, "#86806a"), (1, "#b39a80")), soft * knots * .62)
    vein = smoothstep(.84, .96, fbm(np.stack([near * 9, along * 5, P[:, 2] * 9], 1), 1.3, 3, 35, "ridged")) * smoothstep(.06, .2, near); m = over(m, "#5e1b1c", vein * .55); m = over(m, "#8d7a62", smoothstep(.93, 1, edge) * .35); sp = smoothstep(.10, .035, near); m = lerp(m, ramp(along + fbm(P, 50, 3, 36) * .3, (0, "#2c3b37"), (.5, "#5d5b4b"), (1, "#8b8069")), sp * .85); c = np.where(fins[:, None], m, c); sm = np.where(fins, .46 + .1 * ray, sm); thin = np.where(fins, .85 * (1 - sp * .8), thin)
    # ------------------------------ teeth: stained roots, chipped yellow ivory, glassy tips
    tooth = is_["fang"] | is_["needle"]; u = a["tooth"]; str_ = fbm(P * f([260, 26, 260]), 1, 3, 37); q = ramp(u + str_ * .10, (0, "#7d4230"), (.06, "#b08c5c"), (.18, "#dcca9e"), (.45, "#efe6ca"), (1, "#fbf7ea")); q = q * (1 + .16 * str_)[:, None]; q = over(q, "#6f4a2a", smoothstep(.75, .95, fbm(P * f([130, 16, 130]), 1, 3, 38, "ridged")) * .5 * (1 - u)); c = np.where(tooth[:, None], q, c); sm = np.where(tooth, .74 + .1 * u, sm); thin = np.where(tooth, 0, thin)
    # ------------------------------ grime, contact shadow, blood round the mouth
    ns = ~tooth; c = np.where(ns[:, None], tint(c, "#5b4a3c", smoothstep(.25, .8, cav) * .75), c); c = lerp(c, c * 1.22 + .006, smoothstep(.3, 1, cur) * .30 * ns)
    mouthd = np.sqrt((np.minimum(z - .28, 0) / 1.6) ** 2 + (np.abs(P[:, 1] + .055)) ** 2); bl = smoothstep(.062, .0, mouthd + fbm(P, 16, 4, 39) * .07) * (z > .0) * bone * (1 - w); drip = smoothstep(.42, .75, fbm(P * f([1, .22, 1]), 42, 3, 40) * .5 + .5) * smoothstep(-.30, -.08, P[:, 1]) * is_["jaw"]; bl = np.clip(bl * (.08 + .8 * mottle(P, .022, 42, .5)) + drip * bl * .9, 0, 1); c, sm = blood(c, bl * .92, sm, None); c, sm = np.where(tooth[:, None], over(c, "#6e0d10", smoothstep(.15, .0, u + str_ * .12) * .55), c), sm
    # ------------------------------ eyes
    ey = is_["eye_big"] | is_["eye_small"]; big = is_["eye_big"]; axb, axs = unit(np.array([1, .12, .42])).astype(f), unit(np.array([1, .16, .22])).astype(f); cb, cs = f([.092, .083, .265]), f([.123, .067, .168]); D = np.where(big[:, None], (P - cb) / .0285, (P - cs) / .0165); ax = np.where(big[:, None], axb, axs); ct = (D * ax).sum(1); sdv = unit(np.cross([0, 1, 0], ax)); upv = np.cross(ax, sdv); X, Y = (D * sdv).sum(1), (D * upv).sum(1); rr = np.sqrt(X * X + Y * Y); an = np.arctan2(Y, X); fib = fbm(np.stack([np.cos(an) * 6, np.sin(an) * 6, rr * 2.2], 1), 1.6, 3, 43)
    iris = ramp(rr / .74 + fib * .22, (0, "#ffd070"), (.35, "#f2a33a"), (.75, "#b8521a"), (1.0, "#3d1206")); pup = smoothstep(.030, .0, np.abs(X) - .13 * np.sqrt(np.clip(1 - (Y / .56) ** 2, 0, 1)) * (1 + .12 * fib)); iris = lerp(iris, srgb("#050303"), pup); scl = over(ramp(rr, (.7, "#2b0d08"), (.95, "#6e4a36")), "#7a1a14", smoothstep(.8, .95, fbm(np.stack([np.cos(an) * 5, np.sin(an) * 5, rr], 1), 1.4, 3, 44, "ridged")) * .8); q = lerp(iris, scl, smoothstep(.72, .80, rr)); front = ct > 0; q = np.where(front[:, None], q, srgb("#1a0806")); c = np.where(ey[:, None], q, c); sm = np.where(ey, .96, sm); thin = np.where(ey, .6, thin)
    E = np.where((ey & front)[:, None], lerp(iris, 0 * iris, smoothstep(.66, .76, rr)) * (.55 + .45 * smoothstep(.1, .7, rr))[:, None], 0)
    # Water swallows red and turns ivory green, so mouth and teeth carry a trace of their own colour: nothing by day, all you see of it in the deep
    E = E + np.where(tooth[:, None], srgb("#ffe9c2") * (.007 + .012 * u)[:, None], srgb("#ff2416") * (.017 * np.clip(np.maximum(w, gum * .8) + th + ch, 0, 1) * (.6 + .4 * ao))[:, None])
    # relief: finest grain is painted straight into the normal map
    micro = np.where(bone, .00035 * fbm(P, 210, 3, 51), np.where(fins, .00012 * ray + .00055 * soft, .00030 * fbm(P * f([1, 1, .6]), 230, 3, 52))) * (~ey & ~th); micro = np.where(fl, micro + .0008 * rays, micro); micro = np.where(tooth, 0, micro); nts = blend_normals(b.nts, b.slope(micro)); nts = np.where(ey[:, None], b.nts, nts); occ = np.where(ey, .85 + .15 * ao, np.where(tooth, .82 + .18 * smoothstep(0, .35, u), ao)) ; occ = np.clip(occ * np.where(bone, 1 - .35 * a["groove"], 1), 0, 1)
    write_set(b, folder, name, np.clip(c, 0, 1), nts, 0, occ, np.clip(thin, 0, 1), np.clip(sm, .05, .97), E)


if __name__ == "__main__":
    import time
    res = int(sys.argv[1]) if len(sys.argv) > 1 else 2048; t = time.time(); m = build(.0025 if res < 2048 else .0018); print("sculpt", round(time.time() - t, 1)); m.charts(); print("charts", round(time.time() - t, 1)); b = m.bake(res, .16, 4 if res >= 2048 else 1); print("bake", round(time.time() - t, 1)); paint(b); m.write(2); print("done", round(time.time() - t, 1))
