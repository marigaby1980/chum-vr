"""INSIDES: what is in an ape where it has been torn open. Regions laid over the torn face in the ape's own space, the relief they raise, and their paint.

middle(P)  ripped lengthwise, seen from the side: brain, spine, throat, lungs, guts.
waist(P)   ripped across, the hollow of either half: the end of the spine, the wall, and what hangs or lies in it.

Both are functions of place alone, so that the sculpt, the painter and the two caps that meet at the neck always agree.
"""
import numpy as np
from scipy.interpolate import CubicSpline
from lib.bake import lerp, smoothstep, srgb
from lib.native import fbm, worley
from lib.paint import over, ramp

f = np.float32
KINDS = ("bone", "marrow", "gristle", "lung", "heart", "liver", "gut", "brain", "nerve", "tongue", "hollow")


class Cut:
    """Regions one over another: the last one put down wins. h: how far it stands out, in metres. det: 0..1, whatever its painter makes of it."""
    def __init__(self, n): self.w = {k: np.zeros(n, f) for k in KINDS}; self.h, self.det = np.zeros(n, f), np.full(n, .5, f)
    def put(self, kind, w, h=None, det=None):
        w = np.clip(w, 0, 1).astype(f)
        for k in KINDS: self.w[k] *= 1 - w
        self.w[kind] += w
        if h is not None: self.h += (h - self.h) * w
        if det is not None: self.det += (det - self.det) * w
        return self
    @property
    def all(self): return np.clip(sum(self.w.values()), 0, 1)


def oval(u, v, cu, cv, ru, rv, deg=0.0):
    """How far out a point is in an ellipse: 0 in the middle, 1 on the edge."""
    a = np.radians(deg); x, y = u - cu, v - cv; return np.hypot((x * np.cos(a) + y * np.sin(a)) / ru, (-x * np.sin(a) + y * np.cos(a)) / rv)


def dome(q): return np.sqrt(np.clip(1 - q * q, 0, 1))
def edge(a, b, x): return smoothstep(a, b, x)


def line(u, v, P):
    """Distance to a chain of points, and how far along it, in metres."""
    P = np.asarray(P, float); best, at, run = np.full(len(u), 9.0), np.zeros(len(u)), 0.0
    for a, b in zip(P[:-1], P[1:]):
        d = b - a; L = np.hypot(*d); t = np.clip(((u - a[0]) * d[0] + (v - a[1]) * d[1]) / L ** 2, 0, 1); q = np.hypot(u - a[0] - d[0] * t, v - a[1] - d[1] * t); near = q < best; best = np.where(near, q, best); at = np.where(near, run + t * L, at); run += L
    return best, at


def smooth(P, n=60):
    """A soft curve through a chain of points, as another chain."""
    P = np.asarray(P, float); t = np.linspace(0, len(P) - 1, n); return CubicSpline(np.arange(len(P)), P)(t)


def coils(c, u, v, Q, cu, cv, ru, rv, r, seed, lift, more=5, pale=0.0):
    """A heap of gut in an ellipse: one long loop laid to and fro that fills it, and a few more across the top. Each lies on what came before."""
    g = np.random.default_rng(seed); rows = max(2, int(round(2 * ru / (1.86 * r)))); snake = []
    for i in range(rows):
        k = -1 + (2 * i + 1) / rows; half = rv * np.sqrt(max(0, 1 - k * k)) * .98; side = np.linspace(-half, half, 5)[::1 if i % 2 else -1]; snake += [(cu + k * ru + g.uniform(-.34, .34) * r, cv + s) for s in side]
    loops = [smooth(snake, rows * 26)] + [smooth([(cu + ru * .74 * q * np.cos(a), cv + rv * .74 * q * np.sin(a)) for a, q in zip(g.uniform(0, 6.28) + np.cumsum(g.uniform(.5, 1.5, 5)) * g.choice([-1, 1]), g.uniform(.25, 1.0, 5))], 40) for _ in range(more)]
    for i, L in enumerate(loops):
        w = r * (1 if i == 0 else g.uniform(.86, 1.12)); d, s = line(u, v, L); near = d < 2.2 * w; ring = np.cos(s / w * 1.9 + 1.6 * np.sin(s / w * .43 + i)); wide = w * (1 + .07 * ring); up = np.sqrt(np.clip(1 - (d / wide) ** 2, 0, 1)); high = lift * (.30 + .10 * i / max(1, more)) if i else 0
        c.put("hollow", near * edge(1.34, 1.02, d / wide) * (.55 if i == 0 else .85), high - .002); c.put("gut", near * edge(1.0, .93, d / wide), high + lift * (.15 + .75 * up) + .0005 * ring, np.clip(.32 + .46 * up + .10 * ring + pale + g.uniform(-.10, .10), 0, 1))
    return c


def folds(Q, size, seed):
    """Thin creases that wander: 1 in the crease, 0 on top of a fold."""
    n = fbm(Q, .55 / size, 3, seed); e = size * .03; grad = sum((((fbm(Q + D, .55 / size, 3, seed) - n) / e) ** 2 for D in np.eye(3, dtype=f) * f(e)), 0); near = np.minimum(*(np.abs(n * k - np.round(n * k)) / (k * np.maximum(np.sqrt(grad), .16 / size)) for k in (2.6, 2.6001))); return smoothstep(size * .20, size * .03, near)


# ---------------------------------------------------------------- lengthwise
SPINE = np.array([(.158, -.034), (.20, -.050), (.25, -.064), (.31, -.074), (.37, -.076), (.43, -.069), (.48, -.060), (.545, -.048)])
_y = np.linspace(.150, .560, 420); _s = np.concatenate([[0], np.cumsum(np.diff(_y) / np.interp(_y[1:], [.16, .30, .45, .54], [.0270, .0245, .0190, .0165]))])


def backbone(c, y, z, fine):
    """Blocks of bone with gristle between them, the cord behind them in its canal, and a spur off the back of every block."""
    off = z - np.interp(y, SPINE[:, 0], SPINE[:, 1]); half = np.interp(y, [.16, .30, .45, .54], [.0150, .0135, .0100, .0085]); on = edge(.150, .160, y) * edge(.552, .546, y); s = np.interp(y, _y, _s); per = np.interp(y, [.16, .30, .45, .54], [.0270, .0245, .0190, .0165]); t = s - np.floor(s); a = np.abs(t - .5) * per
    c.put("hollow", on * edge(half + .0045, half + .0020, np.abs(off)), -.002)
    c.put("gristle", on * edge(half, half - .0012, np.abs(off)), .0015, .5 + .5 * np.cos(off / half * 9)); inner = np.minimum(half - np.abs(off), per * .39 - a); block = on * edge(-.0002, .0010, inner)
    c.put("bone", block, .0050 + .0004 * fine, .8); c.put("marrow", block * edge(.0016, .0030, inner), .0036 + .0008 * fine, .5 + .5 * fine)
    back = -off - half; c.put("hollow", on * edge(.0066, .0056, np.abs(back - .0085)), -.0015); c.put("nerve", on * edge(.0043, .0034, np.abs(back - .0085)), .0042 * dome(np.clip((back - .0085) / .0043, -1, 1)), .5)
    spur = oval(back, (t - .42) * per, .0245, -.10 * per, .0100, .0056, 0); keep = on * edge(.500, .470, y) * edge(.17, .19, y); c.put("bone", keep * edge(1.05, .92, spur), .0045, .7); c.put("marrow", keep * edge(.72, .52, spur), .0034, .4); return c


def middle(P):
    """Ripped down the middle. P: points in the ape's bind pose, metres; only height and depth matter."""
    Q = np.stack([np.zeros(len(P)), P[:, 1], P[:, 2]], 1).astype(f); bend, sway = fbm(Q, 24, 3, 201), fbm(Q, 24, 3, 202); y, z = P[:, 1] + .0040 * bend, P[:, 2] + .0040 * sway; fine, mid = fbm(Q, 260, 3, 203), fbm(Q, 70, 3, 204); c = Cut(len(P))
    c.h = .0016 * fbm(Q * f([1, .3, 1]), 190, 3, 205) + .0012 * mid
    # chest: lung behind, heart before it, the great vessel over both, breastbone in front
    q = oval(y, z, .374, .006, .056, .066); c.put("hollow", edge(1.10, 1.00, q), -.004); a, b, _ = worley(Q, 1 / .0036, 1, 206); c.put("lung", edge(1.00, .94, q), .004 + .009 * dome(q) + .0004 * smoothstep(0, .0012, b - a), smoothstep(0, .0013, b - a))
    d, _ = line(y, z, [(.424, -.030), (.385, -.004), (.350, .012), (.318, .006)]); c.put("hollow", edge(.0026, .0012, d) * edge(1.0, .95, q), .001)
    for cy, cz, r in ((.398, -.022, .0070), (.408, .020, .0055), (.350, -.028, .0050)): k = oval(y, z, cy, cz, r, r); c.put("gristle", edge(1.0, .85, k), .012, .6); c.put("hollow", edge(.68, .52, k), .003)
    q = oval(y, z, .352, .048, .037, .030, 24); c.put("hollow", edge(1.14, 1.03, q), .000); c.put("heart", edge(1.02, .95, q), .006 + .013 * dome(q) + .0008 * mid, smoothstep(.80, .93, fbm(Q, 52, 3, 207, "ridged")))
    q2 = oval(y, z, .346, .052, .019, .011, 24); c.put("hollow", edge(1.0, .74, q2), .004)
    d, _ = line(y, z, [(.378, .040), (.402, .030), (.412, .008), (.400, -.018), (.360, -.044), (.300, -.046), (.255, -.040)]); c.put("hollow", edge(.0086, .0068, d), .001); c.put("heart", edge(.0070, .0060, d), .004 + .0085 * dome(np.clip(d / .0070, 0, 1)), 0)
    d, s = line(y, z, [(.426, .062), (.396, .080), (.350, .092), (.322, .094)]); t = np.abs((s / .021) % 1 - .5) * .021; c.put("gristle", edge(.0062, .0050, d), .003, .4); w = edge(.0062, .0050, d) * edge(.0085, .0075, t); c.put("bone", w, .0055, .8); c.put("marrow", w * edge(.0036, .0024, d) * edge(.0066, .0052, t), .0042, .5 + .5 * fine)
    # belly: the skin of muscle under the lungs, liver and stomach below it, then nothing but gut
    d, _ = line(y, z, [(.316, -.056), (.326, -.020), (.322, .030), (.304, .076), (.286, .102)]); c.put("tongue", edge(.0046, .0034, d), .0060, .6)
    q = oval(y, z, .218, .022, .058, .086); c.put("hollow", edge(1.06, .99, q), -.003); coils(c, y, z, Q, .218, .022, .050, .078, .0098, 208, .0100)
    q = oval(y, z, .288, -.018, .021, .031, 10); c.put("hollow", edge(1.12, 1.02, q), 0); c.put("gut", edge(1.01, .95, q), .004 + .011 * dome(q), .95 - .3 * smoothstep(.55, .9, fbm(Q, 60, 3, 209, "ridged")))
    q = oval(y, z, .288, .052, .021, .051, -14); c.put("hollow", edge(1.10, 1.01, q), 0); c.put("liver", edge(1.00, .95, q), .005 + .011 * dome(q), .5 + .5 * mid)
    q = oval(y, z, .172, .050, .013, .021, 12); c.put("hollow", edge(1.16, 1.03, q), 0); c.put("gut", edge(1.0, .93, q), .004 + .008 * dome(q), 1.0)
    # throat
    d, s = line(y, z, [(.470, .012), (.446, .024), (.420, .026), (.404, .016)]); ring = .5 + .5 * np.cos(s * 2 * np.pi / .0062); c.put("gristle", edge(.0100, .0088, d), .005 + .0012 * ring, .35 + .6 * ring); c.put("hollow", edge(.0060, .0048, d), -.006)
    d, _ = line(y, z, [(.462, -.006), (.430, .004), (.395, -.008)]); c.put("tongue", edge(.0050, .0040, d), .004, .3)
    backbone(c, y, z, fine)
    # head: skull bone round the brain, face bones and the mouth before it
    q = oval(y, z, .602, -.022, .077, .096); face = edge(1.0, .5, oval(y, z, .585, .078, .040, .044, 20)); c.put("bone", edge(1.03, .99, q), .0060 + .0004 * fine, .85); c.put("bone", face * edge(.95, 1.0, q), .0045, .8); c.put("marrow", face * edge(1.0, 1.05, q) * smoothstep(-.1, .25, mid), .0030, .4 + .5 * fine)
    inside = edge(.915, .885, q); c.put("hollow", inside, -.001)
    crease = folds(Q, .0125, 210); k = edge(.885, .860, q) * edge(.549, .556, y); c.put("brain", k, .004 + .012 * dome(np.clip(q / .88, 0, 1)) - .0032 * crease, 1 - crease)
    d, _ = line(y, z, [(.592, .034), (.612, .010), (.614, -.030), (.598, -.060)]); c.put("nerve", k * edge(.0070, .0056, d), .0125, .7); d, _ = line(y, z, [(.580, .022), (.596, .000), (.597, -.030), (.585, -.046)]); c.put("hollow", k * edge(.0050, .0030, d), .004)
    q3 = oval(y, z, .560, -.078, .021, .027, -12); a_ = np.arctan2(y - .565, z + .055); c.put("hollow", edge(1.12, 1.02, q3) * inside, .001); c.put("brain", edge(1.0, .94, q3), .008 + .005 * dome(q3) + .0010 * np.cos(a_ * 34), .45 + .5 * np.cos(a_ * 34))
    d, _ = line(y, z, [(.588, -.026), (.566, -.040), (.540, -.0665)]); c.put("nerve", edge(.0085, .0070, d) * edge(.536, .544, y), .0100, .6)
    q = oval(y, z, .537, .098, .018, .054, -6); c.put("hollow", edge(1.05, .96, q), -.007); d, _ = line(y, z, [(.546, .060), (.545, .100), (.538, .135)]); c.put("tongue", edge(.0046, .0036, d), .001, .4); d, _ = line(y, z, [(.530, .066), (.530, .105), (.526, .138)]); c.put("tongue", edge(.0040, .0032, d), .000, .4)
    d, _ = line(y, z, [(.512, .030), (.508, .080), (.505, .143)]); c.put("bone", edge(.0050, .0040, d), .0050, .8); c.put("marrow", edge(.0026, .0016, d), .0040, .5)
    q = oval(y, z, .476, .076, .028, .062); c.put("hollow", edge(1.02, .94, q), -.009); q = oval(y, z, .466, .070, .0175, .052, 4); c.put("tongue", edge(1.0, .92, q), .002 + .008 * dome(q), .55 + .4 * mid)
    q = oval(y, z, .436, .118, .0135, .0190, -18); c.put("bone", edge(1.03, .93, q), .0055, .85); c.put("marrow", edge(.74, .60, q), .0042, .5 + .5 * fine)
    for y0, y1, z0, r in ((.4790, .5060, .1360, .0052), (.4545, .4755, .1310, .0048)): d, _ = line(y, z, [(y0, z0), (y1, z0)]); c.put("bone", edge(r, r - .0010, d), .0085, 1.0)
    return c


# ---------------------------------------------------------------- across
def waist(P, up):
    """Ripped across, seen from the torn side. up: what is left of the upper half, looking up into the chest; else the lower half, looking down into the pelvis."""
    Q = np.stack([P[:, 0], np.zeros(len(P)), P[:, 2]], 1).astype(f); x, z = P[:, 0] + .0040 * fbm(Q, 26, 3, 231), P[:, 2] + .0040 * fbm(Q, 26, 3, 232); fine, mid = fbm(Q, 260, 3, 233), fbm(Q, 70, 3, 234); c = Cut(len(P)); c.h = .0014 * mid
    q = oval(x, z, 0, .016, .104, .078); c.put("hollow", edge(1.05, .97, q), -.004)
    if up:
        a, b, _ = worley(Q, 1 / .0036, 1, 235)
        for s in (-1, 1): k = oval(x, z, s * .056, -.012, .036, .040, -s * 12); c.put("lung", edge(1.0, .92, k), -.004 + .013 * dome(k) + .0004 * smoothstep(0, .0012, b - a), smoothstep(0, .0013, b - a))
        k = oval(x, z, -.030, .052, .062, .030, 8); c.put("hollow", edge(1.12, 1.02, k), -.003); c.put("liver", edge(1.0, .94, k), .001 + .014 * dome(k), .5 + .5 * mid); k = oval(x, z, .050, .040, .032, .026, -20); c.put("hollow", edge(1.14, 1.02, k), -.002); c.put("gut", edge(1.0, .93, k), .002 + .013 * dome(k), .95)
    else: coils(c, x, z, Q, 0, .016, .092, .068, .0108, 236, .0125, 7)
    # the end of the backbone, against the back wall
    k = oval(x, z, 0, -.066, .021, .0165); c.put("hollow", edge(1.22, 1.06, k), -.002); c.put("bone", edge(1.03, .95, k), .0100, .85); c.put("marrow", edge(.80, .70, k), .0085, .5 + .5 * fine); k = oval(x, z, 0, -.090, .0085, .0060); c.put("hollow", edge(1.4, 1.1, k), .001); c.put("nerve", edge(1.0, .8, k), .008, .5); return c


# ---------------------------------------------------------------- paint
def colour(c, P):
    """Colour, smoothness, how much light goes through, and the finest relief in metres (what the sculpt is too coarse for), for the regions of a cut. Where there is none the colours mean nothing."""
    fine, mid, big = fbm(P, 240, 4, 251), fbm(P, 75, 4, 252), fbm(P, 24, 3, 253); d = np.clip(c.det, 0, 1); vein = smoothstep(.86, .97, fbm(P, 52, 4, 254, "ridged")); spong = worley(P, 1 / .0023, 1, 255); hole = smoothstep(.0009, .0002, spong[0]); n = len(P)
    bone = over(over(ramp(mid + .4 * fine, (-.7, "#a98f63"), (0, "#d8c596"), (.7, "#efe3c4")), "#8f2a20", smoothstep(.1, .8, big) * .35), "#fbf6e6", smoothstep(.93, 1.0, d) * .6)
    marrow = over(ramp(mid + fine, (-.8, "#5c1210"), (0, "#9c3a2c"), (.8, "#cf8a68")), "#3a0607", hole * .8)
    gristle = ramp(d + .2 * mid, (.1, "#a8807c"), (.55, "#d2b8b2"), (1.0, "#ecdcd2")); lung = over(ramp(mid + .6 * big, (-.7, "#7c3036"), (0, "#b8595c"), (.7, "#d88c86")), "#6a1c24", (1 - d) * .38)
    heart = over(over(ramp(big + .6 * mid, (-.7, "#5a0f14"), (0, "#93211f"), (.7, "#b8433a")), "#e2c27c", d * .75), "#3a0a1c", vein * .4); liver = ramp(mid * .6 + big, (-.8, "#3a0e0b"), (0, "#6a2016"), (.8, "#8f3a27"))
    gut = over(over(ramp(d + .25 * mid, (.15, "#a4524c"), (.55, "#d38d7e"), (.95, "#efc4b0")), "#8c2430", vein * .75), "#7a1d24", smoothstep(.15, .8, big) * .30); brain = over(ramp(d + .15 * mid, (0, "#8c2f34"), (.45, "#cf8f86"), (1, "#ecc4b4")), "#a02a30", vein * .7)
    nerve = ramp(mid + d - .5, (-.6, "#cdb98c"), (.4, "#f0e6c8")); tongue = ramp(d + .3 * mid + .2 * fine, (.1, "#7c2424"), (.55, "#b04a42"), (1.0, "#d8867a")); hollow = ramp(mid + big, (-.8, "#120203"), (.6, "#3a070a"))
    C = dict(bone=(bone, .55, .3), marrow=(marrow, .62, .3), gristle=(gristle, .80, .6), lung=(lung, .80, .8), heart=(heart, .88, .7), liver=(liver, .92, .6), gut=(gut, .90, .8), brain=(brain, .84, .8), nerve=(nerve, .80, .7), tongue=(tongue, .82, .7), hollow=(hollow, .86, .2))
    t = np.maximum(sum(c.w.values()), 1e-6); out = sum(C[k][0] * (c.w[k] / t)[:, None] for k in KINDS); s = sum(C[k][1] * c.w[k] / t for k in KINDS); thin = sum(C[k][2] * c.w[k] / t for k in KINDS)
    return out.astype(f), s.astype(f), thin.astype(f), (.0002 * fine - .0010 * hole * c.w["marrow"]).astype(f)
