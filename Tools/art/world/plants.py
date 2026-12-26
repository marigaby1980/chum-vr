"""Everything green: palms above all, then bushes, ferns, vines, grass, kelp."""
from kit import *

UP = np.array([0, 1.0, 0])
def aim(az, el): a, e = np.radians(az), np.radians(el); return np.array([np.sin(a) * np.cos(e), np.sin(e), np.cos(a) * np.cos(e)])
def arch(base, az, el, L, droop, n=12, sway=0.0):
    """The path of a stem that leaves base in a direction and gives way to its own weight."""
    p, v, o = np.asarray(base, float), aim(az, el), [np.asarray(base, float)]; side = np.cross(v, UP) * sway
    for i in range(n): p = p + v * L / n; v = unit(v + (np.array([0, -droop, 0]) * (.35 + 1.3 * i / n) + side) / n); o.append(p)
    return np.array(o)


def pinnate(P, count, length, width, tint=(.8, .8, .8), tip=(1, 1, .8), start=.10, hang=.35, skin=LEAF, wind=(0.0, 1.0), rib=.022, ragged=.12, lift=.12, folded=True, sweepback=(78, 30), miss=0.0, profile=None):
    """A frond along P: separate leaflets either side of the stem, long in the middle, swept forward and hanging towards their tips."""
    n = seg(count, 5); f = far(); s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]); L = s[-1]; T, N, B = frames(P, UP); o = []; gap = L * (1 - start) / n
    for side in (-1, 1):
        t = np.clip(start + (1 - start) * (np.arange(n) + .5 + .25 * side + State.rng.uniform(-.2, .2, n)) / n, 0, .995); at = lambda A: np.stack([np.interp(t * L, s, A[:, i]) for i in range(3)], 1); p, tt, nn, bb = at(P), unit(at(T)), unit(at(N)), unit(at(B))
        l = length * (profile(t) if profile else (.30 + .70 * np.sin(np.pi * np.clip(t * .86 + .10, 0, 1)) ** .8)) * (1 + State.rng.uniform(-ragged, ragged, n)); a = np.radians(sweepback[0] + (sweepback[1] - sweepback[0]) * t ** 1.2 + State.rng.uniform(-6, 6, n)); d = tt * np.cos(a)[:, None] + bb * (side * np.sin(a))[:, None] + nn * (lift * (1 - t))[:, None]; d = unit(d); w0 = np.full(n, np.minimum(gap * (1.9 if f else 1.02), width * (3 if f else 1.6))); w1 = width * (1 - .35 * t) * (2.6 if f else 1)
        w0, w1 = w0[:, None], w1[:, None]; roll = State.rng.uniform(-.35, .35, n)[:, None]; e = unit(tt - d * (tt * d).sum(1, keepdims=True)); e = unit(e + nn * roll); dn = np.array([0, -1.0, 0]); m = p + d * (l * .52)[:, None] + dn * (l * hang * .16)[:, None]; q = p + unit(d + dn * hang * .8 + State.rng.uniform(-.06, .06, (n, 3))) * l[:, None] + dn * (l * hang * .25)[:, None]; k = np.arange(n); c = np.floor(State.rng.uniform(0, 16, n)) / 16; v0 = State.rng.uniform(0, 1, n)
        if f: V = np.concatenate([p - tt * w0 / 2, p + tt * w0 / 2, q]); F = np.stack([k, k + n, k + 2 * n], 1); U = np.stack([np.stack([c, v0], 1), np.stack([c + 1 / 16, v0], 1), np.stack([c + 1 / 32, v0 - l], 1)], 1); h = np.concatenate([t * 0, t * 0, t * 0 + 1])
        else:
            V = np.concatenate([p - tt * w0 / 2, p + tt * w0 / 2, m - e * w1 / 2, m + e * w1 / 2, q]); u = lambda i, j: np.stack([c + i / 16, v0 - l * j], 1); F = np.concatenate([np.stack([k, k + n, k + 3 * n], 1), np.stack([k, k + 3 * n, k + 2 * n], 1), np.stack([k + 2 * n, k + 3 * n, k + 4 * n], 1)]); U = np.concatenate([np.stack([u(.1, 0), u(.9, 0), u(1, .52)], 1), np.stack([u(.1, 0), u(1, .52), u(0, .52)], 1), np.stack([u(0, .52), u(1, .52), u(.5, 1)], 1)]); h = np.concatenate([t * 0, t * 0, t * 0 + .5, t * 0 + .5, t * 0 + 1])
        if miss: keep = np.tile(State.rng.uniform(0, 1, n) > miss, len(F) // n); F, U = F[keep], U[keep]
        x = M(V, F, U / State.k, skin, 80, True); r = len(V) // n; tv = np.tile(t, r); j_ = np.tile(State.rng.uniform(.82, 1.08, n), r); mix = np.clip(h * .55 + tv * .45, 0, 1)[:, None]; x.C = np.clip((np.asarray(tint) * (1 - mix) + np.asarray(tip) * mix) * j_[:, None], 0, 1); x.W = np.clip(wind[0] + (wind[1] - wind[0]) * (tv ** 1.6 * .75 + h * .25 * (.3 + tv)), 0, 1); o.append(x)
    if rib and not f: q = P[::2] if len(P) > 7 else P; tr = np.linspace(0, 1, len(q)); st = sweep(q, circle(rib, 3), skin, skin, UP, np.linspace(1, .18, len(q)), crease=90, ends=(0, 0)); st.G[:] = True; st.tint(np.clip(np.asarray(tint) * 1.25, 0, 1) * [1, 1, .72]); st.W = np.repeat(wind[0] + (wind[1] - wind[0]) * .75 * tr ** 1.6, 3); o.append(st)
    return join(o)


GREENS = [(.72, .84, .62), (.60, .78, .60), (.84, .90, .56), (.66, .74, .50)]
def straw(m): return m.dye("#A98B4F")


def trunk(P, r0, r1, flare=1.6, sides=9, step=.34):
    """Palm trunk: a stack of slightly flared rings, each one an old leaf scar, on a skirt of roots."""
    P = np.asarray(P, float); s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]); L = s[-1]; k = 5 if far() else max(4, int(L / step)); q, r = [], []
    for i in range(k + 1):
        t = i / k; at = lambda x: np.array([np.interp(x * L, s, P[:, c]) for c in range(3)]); rad = r0 + (r1 - r0) * t ** .8; rad *= 1 + (flare - 1) * np.exp(-t * L / .28); tt = min(t + j(.18) / k * (0 < i < k), 1); q.append(at(tt)); r.append(rad * (1.0 if far() else .945))
        if not far() and i < k: q.append(at(tt + .80 / k)); r.append(rad * rnd(1.035, 1.085) * (1 - (r0 - r1) / r0 * .5 / k))
    m = sweep(np.array(q), circle(1, seg(sides, 5), .05), BARK, BARK, X, np.array(r), ends=(0, 1), crease=42); b = m.V[:, 1] < q[0][1] + .42; a = np.arctan2(m.V[:, 0] - q[0][0], m.V[:, 2] - q[0][2]); m.V[b] += (m.V[b] - q[0]) * [1, 0, 1] * (.16 * np.sin(a[b] * 4 + 1) * smooth(q[0][1] + .42, q[0][1] + .05, m.V[b][:, 1]))[:, None]; m.tint(lambda V: .82 + .18 * smooth(0, 1.2, V[:, 1])); return m


def coconut(p, r=.095, col="#6F7A35"): return ball(r, 7, 5, HUSK, 1.16).lump(r * .10, 9).dye(col).rot(j(25), rnd(0, 360), j(25)).move(np.asarray(p, float))


def crown(top, dirn, n=(5, 7, 7), L=3.45, nuts=6, dead=2, lean=(0, 0, 0), leaflets=19):
    top = np.asarray(top, float); G = []; az0 = rnd(0, 360); k = 0; F = [t if not far() else t for t in n]
    for tier, (cnt, el, dr, ln) in enumerate(zip(F, (66, 36, 3), (1.75, 1.75, 1.60), (.78, 1.0, .94))):
        for i in range(cnt):
            az = az0 + tier * 31 + i * 360 / cnt + j(12); g = np.array(GREENS[k % 4]) * (1.06, .96, .82)[tier] * rnd(.93, 1.05); P = arch(top + aim(az, el) * .06 + [0, .05 - tier * .05, 0], az, el + j(9), L * ln * rnd(.92, 1.08), dr * rnd(.85, 1.2), 12, j(.35)); P = P + np.linspace(0, 1, len(P))[:, None] ** 2 * np.asarray(lean); k += 1
            G.append(pinnate(P, leaflets, L * .235, .098, g, np.minimum(g * [1.32, 1.14, .92], 1), start=.13, hang=.46 + .24 * tier, rib=.028))
    G = [puffy(join(G), top - [0, .55, 0], .42, .5)]
    for i in range(dead): az = az0 + 77 + i * 151 + j(20); G.append(straw(pinnate(arch(top - [0, .10, 0], az, -38, L * .72, 1.7, 9), max(9, leaflets // 2), L * .16, .055, skin=PLANK, start=.2, hang=.9, wind=(0, .55), miss=.22, rib=.02)).tint(rnd(.75, .95)))
    if far(): return G + [ball(.24, 6, 4, HUSK, 1.1).move(top - [0, .08, 0]).tint(.8)]
    for i in range(7): # the boots of old fronds, and coir between them
        a = i * 360 / 7 + j(9); d = aim(a, 38); G.append(sweep([top - [0, .34, 0] + d * .05, top - [0, .12, 0] + d * .15, top + [0, .06, 0] + d * .26], oblong(.13, .035, .010), HUSK, HUSK, UP, [(.8, 1), (1, 1), (.45, .7)], crease=60).tint((1, .92, .75)))
    G.append(ball(.17, 8, 5, HUSK, 1.7).move(top - [0, .12, 0]).tint(.8))
    for i in range(nuts): d = aim(i * 360 / nuts + az0 + j(14), -28); q = top - [0, .24 + (i % 2) * .16, 0] + d * (.31 + .02 * (i % 2)); G += [coconut(q, rnd(.118, .135), ("#7C8A3C", "#6E7B33", "#7A5A36")[i % 3]), sweep([top - [0, .05, 0] + d * .08, q + [0, .13, 0]], circle(.017, 4), HUSK, HUSK, X, ends=(0, 0))]
    return G


def palm(path, r0, r1, name, **k):
    P = bez(path, 40); T = trunk(P, r0, r1); top = P[-1]; d = unit(P[-1] - P[-3]); return {"": join(T, crown(top, d, **k)), "col": [_climb(P, r0, r1), hull(np.array([top + aim(a, e) * [r, r, r] for a in range(0, 360, 60) for e, r in ((20, .42), (-50, .26))]), 24)]}


def _climb(P, r0, r1):
    d, State.d = State.d, .5; q = P[np.linspace(0, len(P) - 1, 8).astype(int)]; r = r0 + (r1 - r0) * np.linspace(0, 1, 8) ** .8; r[0] *= 1.35; m = sweep(q, circle(1, 6), BARK, BARK, X, r); State.d = d; return m


@model("palm_a", "palm", lod=.35, ao=1.0)
def _(): return palm([(0, -.35, 0), (.05, .8, .02), (.62, 2.9, .14), (1.02, 4.9, .10), (.88, 6.75, -.05)], .185, .122, "a")
@model("palm_b", "palm", lod=.35, ao=1.0)
def _(): return palm([(0, -.40, 0), (.10, .35, .35), (.05, 1.7, 1.55), (-.12, 3.55, 2.65), (-.15, 5.55, 3.15)], .185, .120, "b", L=3.3, nuts=5, lean=(0, 0, .15))
@model("palm_c", "palm", lod=.35, ao=1.0)
def _(): return palm([(0, -.35, 0), (-.10, 1.1, .05), (.55, 3.2, .16), (.80, 5.0, -.12), (.10, 7.0, -.40), (-.12, 8.5, -.25)], .175, .108, "c", n=(5, 7, 6), L=3.1, dead=3)


@model("palm_young", "palm", lod=.35, ao=.7)
def _():
    P = bez([(0, -.25, 0), (.02, .3, .01), (.05, .78, .02)], 12); top = P[-1]; o = [trunk(P, .125, .105, 1.35, 8, .17)]; az = rnd(0, 360)
    for i in range(9): e = 70 - i * 6.5; g = np.array(GREENS[i % 4]) * rnd(.98, 1.1); o.append(pinnate(arch(top + aim(az + i * 137.5, e) * .05, az + i * 137.5, e, 1.85 * rnd(.86, 1.06) * (.8 + .03 * i), 1.25, 10, j(.3)), 14, .46, .074, np.minimum(g, 1), np.minimum(g * [1.3, 1.1, .9], 1), start=.16, hang=.4, rib=.018))
    o = [o[0], puffy(join(o[1:]), top - [0, .3, 0], .42, .5)]
    for i in range(6 if not far() else 0): d = aim(i * 60 + 10, 42); o.append(sweep([top - [0, .30, 0] + d * .06, top - [0, .08, 0] + d * .13, top + [0, .05, 0] + d * .20], oblong(.10, .028, .008), HUSK, HUSK, UP, [(.8, 1), (1, 1), (.4, .7)], crease=60).tint((1, .92, .75)))
    return {"": join(o), "col": [_climb(P, .125, .11)]}


@model("palm_stump", "palm", lod=.4, ao=.4)
def _():
    P = np.array([(0, -.35, 0), (.0, -.05, .0), (.01, .18, .0), (.015, .36, .005)]); m = sweep(P, circle(.19, seg(11, 6), .05), BARK, END, X, [1.75, 1.36, 1.08, 1.0], 0, .022, (0, 1), 42); a = np.arctan2(m.V[:, 0], m.V[:, 2]); b = m.V[:, 1] < .1; m.V[b] *= np.stack([1 + .13 * np.sin(a[b] * 4), np.ones(b.sum()), 1 + .13 * np.sin(a[b] * 4)], 1); t = m.V[:, 1] > .30; m.V[t, 1] += m.V[t, 0] * .28 + .02 # felled on a slant
    o = [m]; o += [splinter(sweep([(x, .33, z), (x * 1.02, .47 + j(.03), z)], oblong(.045, .016, .004), BARK, END, Z, 1).rot(0, 0, 0), Y, .05) for x, z in ((.155, .05), (.16, -.02), (.15, -.075))] if not far() else []
    o += [sweep([(np.sin(a) * .20, .06, np.cos(a) * .20), (np.sin(a + .1) * .36, .015, np.cos(a + .1) * .36), (np.sin(a + .3) * .52, -.05, np.cos(a + .3) * .52)], circle(.032, 6, .1), BARK, BARK, UP, [1.2, .9, .4]).tint(.72) for a in np.arange(6) * 1.047 + .3]; o += [plank((.42, .012, .30), (.60, .02, .22), .06, .02, skin=BARK), plank((-.35, .01, .42), (-.22, .018, .52), .05, .018, skin=BARK)]
    return {"": join(o), "col": [hull(m.V[m.V[:, 1] > -.05], 24)]}


# ---------------------------------------------------------------- bushes

def _swords(n, L, w, el, droop, tint, base=.06, segs=4, spread=1.0, tips=(1, .95, .6)):
    o = []
    for i in range(seg(n, 7)): az = i * 137.5 + j(10); e = el[0] + (el[1] - el[0]) * (i / n) ** .8; l = L * rnd(.8, 1.1); P = arch(aim(az, 0) * base * rnd(.3, 1.2) + [0, .02, 0], az, e, l, droop * rnd(.7, 1.3), seg(segs, 2)); t = np.linspace(0, 1, len(P)); k = rnd(.8, 1.08); o.append(leaf(P, w * np.interp(t, [0, .25, .6, 1], [.75, 1, .8, .02]) * (1.6 if far() else 1), .42, UP, tint0=np.array(tint) * k * .85, tint1=np.minimum(np.array(tint) * k * np.array(tips) * 1.25, 1), mid=not far()))
    return o


@model("bush_fiber", "bush", lod=.4, ao=.5)
def _():
    o = [puffy(join(_swords(26, .98, .070, (82, 14), 1.15, (.74, .86, .66))), (0, .1, 0), .35, .5)]
    for i in range(16 if not far() else 5): # what you pull at: loose hanks of fibre round the heart
        az = i * 137.5; P = arch(aim(az, 0) * .10 + [0, .10, 0], az, rnd(35, 70), rnd(.30, .46), 3.0, 4); o.append(leaf(P, [.030, .034, .026, .018, .004], .3, UP, HUSK, (1, .9, .62), (1, .95, .75), wind=(0, .5), mid=False))
    return join(o, ball(.13, 8, 5, HUSK, .9).move(0, .08, 0).tint((1, .9, .7)))


@model("bush_fiber_bare", "bush", lod=.4, ao=.4)
def _():
    o = _swords(7, .62, .062, (75, 22), 1.0, (.72, .74, .48)) + [ball(.13, 8, 5, HUSK, .8).move(0, .06, 0).tint(.8)]
    for i in range(13): d = aim(i * 137.5, 58 - i * 3.4); o.append(sweep([d * .07 + [0, .03, 0], d * rnd(.17, .26) + [0, .03, 0]], oblong(.055, .018, .005), HUSK, PLANK, UP, [1, .7]).tint((1, .93, .7)))
    return join(o)


def _roundleaf(p, d, up, r, tint, wind):
    """One leathery round leaf, cupped, its veins fanning out from the stalk."""
    n = 5 if far() else 7; a = (np.arange(n) + .5) / n * 2 * np.pi; x = unit(np.cross(d, up)); u = unit(np.cross(x, d)); c = p + d * r * .45; rim = p + d * r + (np.cos(a) * r)[:, None] * d + (np.sin(a) * r * .97)[:, None] * x + u * (r * (.16 * np.abs(np.sin(a)) - .10 * np.maximum(np.cos(a), 0)))[:, None]; V = np.concatenate([[c - u * r * .07], rim]); k = np.arange(n); F = np.stack([np.zeros(n, int), 1 + k, 1 + (k + 1) % n], 1)
    g, o = np.floor(rnd(0, 14)) / 16 + 1 / 32, rnd(); ux = lambda q: g + q / n / 8; v = np.linalg.norm(rim - c, axis=1); m = M(V, F, np.stack([np.stack([ux(k + 1.), 0 * k + o], 1), np.stack([ux(k + .5), o - v], 1), np.stack([ux(k + 1.5), o - v[(k + 1) % n]], 1)], 1), LEAF, 80, True); m.C *= np.asarray(tint); m.W[:] = wind; return m


def _grapes(p, L=.17, col="#7A3A6A"):
    pts = [np.array([np.cos(i * 2.4) * .036 * (1 - i / 12), -.02 - i * L / 10, np.sin(i * 2.4) * .036 * (1 - i / 12)]) for i in range(10)]; S = sculpt([-.09, -L - .06, -.09], [.09, .03, .09], .0066, *[(sdf.ell(q, .031 * (1 - i * .03)), .002) for i, q in enumerate(pts)]); return clay(S, 170, HIDE, 80, .85).dye(col).move(np.asarray(p, float))


def _grapebush(leaves, clusters):
    o, lv = [], []
    for i in range(9):
        az = i * 40 + j(14); e = 74 - (i % 3) * 20; P = arch((np.sin(az) * .05, -.05, np.cos(az) * .05), az, e, rnd(.80, 1.0), .85, 6, j(.4)); o.append(rope(P, .017, 4, 5).tint(1) if False else sweep(P[:: 1 if not far() else 3], circle(.017, seg(5, 3)), DRIFT, DRIFT, X, np.linspace(1, .35, len(P[:: 1 if not far() else 3])), crease=80, ends=(0, 1)).tint((.72, .60, .50)))
        for k in range(seg(leaves, 3)): t = (.32 + .68 * (k + rnd()) / seg(leaves, 3)); q = P[int(min(t, .999) * 6)] * (1 - (t * 6) % 1) + P[int(min(t, .999) * 6) + 1] * ((t * 6) % 1); ot = unit(q * [1, .35, 1] + [0, .16, 0] + j(.16, 3)); d = unit(np.cross(ot, j(1, 3)) + UP * .25); d = unit(d - ot * (d @ ot)); lv.append(_roundleaf(q - d * .05 + ot * rnd(0, .10), d, ot, rnd(.105, .150) * (1.6 if far() else 1), np.minimum(np.array(pick((.80, .92, .60), (.66, .84, .60), (.92, .90, .50), (1, .62, .38) if rnd() < .3 else (.7, .85, .55))) * rnd(.85, 1.05), 1), .15 + .5 * t))
    lv = puffy(join(lv), (0, .35, 0), .55, .35); o.append(lv)
    for i in range(clusters if not far() else min(clusters, 4)): az = i * 360 / max(clusters, 1) + 20; d = aim(az, 18); q = d * rnd(.56, .66) + [0, rnd(.26, .50), 0]; o += [_grapes(q, rnd(.16, .20), ("#6A2C66", "#83386F", "#8FA046")[i % 3]), sweep([q + [0, .12, 0] - d * .20, q + [0, .06, 0] - d * .02, q - [0, .01, 0]], circle(.006, 3), DRIFT, DRIFT, X, ends=(0, 0)).tint((.6, .5, .4))]
    return join(o)
@model("bush_grape", "bush", lod=.4, ao=.5)
def _(): return _grapebush(11, 8)
@model("bush_grape_bare", "bush", lod=.4, ao=.5)
def _(): return _grapebush(5, 0)


# ---------------------------------------------------------------- undergrowth

def _fern(n, L, el, droop, tint, pins, w):
    o = [];
    for i in range(seg(n, 5)): az = i * 137.5 + j(10); e = el[0] + (el[1] - el[0]) * i / n; g = np.array(tint) * rnd(.85, 1.1); o.append(pinnate(arch((0, 0, 0), az, e, L * rnd(.82, 1.08), droop * rnd(.8, 1.25), 8, j(.4)), pins, L * .20, w, np.minimum(g, 1), np.minimum(g * [1.35, 1.15, .85], 1), start=.14, hang=.18, rib=.0085, sweepback=(82, 48), profile=lambda t: np.sin(np.pi * np.clip(t * .80 + .14, 0, 1)) ** .9 * (1 - .75 * smooth(.6, 1, t)), lift=.05))
    return puffy(join(o), (0, 0, 0), .4, .6)
@model("fern_a", "green", lod=.45, ao=.4)
def _(): return _fern(11, .92, (68, 18), 1.35, (.66, .86, .56), 13, .055)
@model("fern_b", "green", lod=.45, ao=.4)
def _(): # taller, with fiddleheads still rolled up
    o = [_fern(9, 1.12, (76, 38), 1.5, (.80, .92, .52), 14, .058)]
    for i in range(3 if not far() else 0): a = i * 120 + 40; b = aim(a, 0) * .07; c = b * 1.6 + [0, .42 + .06 * i, 0]; th = np.linspace(-.5, 9, 14); r = .058 * (1 - th / 11.5); sp = np.stack([c + aim(a, 0) * (.055 - r[k] * np.cos(q)) + [0, r[k] * np.sin(q) , 0] for k, q in enumerate(th)]); m = sweep(np.concatenate([[b, (b + c) / 2 + aim(a, 0) * -.01], sp]), circle(.013, 5), LEAF, LEAF, np.cross(aim(a, 0), UP), np.linspace(1.1, .5, 16), crease=90); m.G[:] = True; m.tint((.95, 1, .55)); m.W[:] = np.clip(m.V[:, 1], 0, .4); o.append(m)
    return join(o)


@model("broadleaf_a", "green", lod=.4, ao=.6)
def _():
    o = [sweep([(0, -.15, 0), (.02, .3, .01), (.0, .72, .02)], circle(.085, 8, .06), HUSK, HUSK, X, [1.25, 1, .62], crease=70).tint((.86, 1, .55))]; lv = []
    for i in range(7):
        az = i * 137.5; e = 78 - i * 7; L = rnd(1.35, 1.75) * (.75 + .05 * min(i, 5)); P = arch(aim(az, 60) * .04 + [0, .45 + .03 * (6 - i), 0], az, e, L, 1.5 * rnd(.85, 1.2), 11, j(.2)); q = P[3:]; t = np.linspace(0, 1, len(q)); w = .43 * np.sin(np.pi * np.clip(t * .90 + .08, 0, 1)) ** .62; w[-1] = .02; idx = np.arange(len(q)) if not far() else np.array([0, 2, 5, 8]); g = np.array(pick((.66, .84, .52), (.80, .92, .50), (.58, .76, .52))) * rnd(.92, 1.08); m = leaf(q[idx], w[idx], .22, UP, tint0=np.minimum(g, 1), tint1=np.minimum(g * [1.25, 1.1, .8], 1), across=True, wind=(.12, 1))
        if not far(): e_ = np.abs(np.arange(len(m.V)) % 3 - 1) == 1; m.V[e_] += (State.rng.uniform(-1, 1, (e_.sum(), 1)) * unit(np.repeat(np.gradient(q[idx], axis=0), 3, 0))[e_]) * .055 + State.rng.uniform(-.03, .0, (e_.sum(), 1)) * UP # wind-torn edges
        lv.append(m); o.append(sweep(P[:5] if not far() else P[[0, 4]], circle(.024, 5), LEAF, LEAF, UP, np.linspace(1.2, .7, 5 if not far() else 2), crease=80).tint(np.minimum(g * [1.3, 1.1, .7], 1)))
        if not far(): r = sweep(q[:-1:2] + [0, .008, 0], circle(.013, 3), LEAF, LEAF, UP, np.linspace(1, .3, len(q[:-1:2])), crease=90, ends=(0, 0)); r.G[:] = True; r.tint((1, 1, .62)); r.W = np.repeat(np.linspace(.12, .8, len(q[:-1:2])), 3); o.append(r)
    return join(o, puffy(join(lv), (0, .3, 0), .3, .6))


@model("vine_a", "green", lod=.4, ao=.5)
def _():
    o, lv = [], []
    for i, (az, L, drop) in enumerate(((0, 3.0, 2.6), (22, 2.5, 2.3), (-25, 2.7, 2.5), (8, 1.9, 1.9), (75, 1.2, .8), (-80, 1.2, .8), (150, .9, .5), (-140, .9, .5))):
        P = arch((j(.12), .02, j(.12)), az, 28, L, drop, 12, j(.5)); q = P[:: 1 if not far() else 4]; m = sweep(q, circle(.014, seg(5, 3)), DRIFT, DRIFT, X, np.linspace(1, .4, len(q)), crease=80); m.tint((.55, .62, .38)); m.W = np.repeat(np.linspace(0, .6, len(q)), seg(5, 3)); o.append(m)
        for k in range(seg(int(L * 9), 5)): t = (k + rnd()) / seg(int(L * 9), 5); x = min(t, .999) * 12; p = P[int(x)] * (1 - x % 1) + P[int(x) + 1] * (x % 1); d = unit(aim(az + (90 if k % 2 else -90) + j(35), rnd(-35, 25))); lv.append(_heart(p, d, rnd(.065, .115) * (1.7 if far() else 1), np.array(pick((.62, .84, .55), (.78, .92, .52), (.52, .72, .50))) * rnd(.85, 1.05), .1 + .6 * t))
    for k in range(seg(34, 10)): d = aim(k * 137.5, rnd(20, 70)); lv.append(_heart(d * [.28, .22, .28] * rnd(.5, 1.1), unit(d + [0, -.4, 0]), rnd(.09, .13) * (1.5 if far() else 1), np.array(pick((.62, .84, .55), (.52, .72, .50))) * rnd(.85, 1.05), .1))
    return join(o, puffy(join(lv), (0, -.3, -.5), .35, .4))


def _heart(p, d, r, tint, wind):
    """A heart-shaped creeper leaf hanging from p."""
    x = unit(np.cross(d, UP + [.01, 0, .02])); u = np.cross(x, d); c = [(0, 0, 0), (.95, .55, .10), (.80, 1.15, .06), (0, 2.1, -.25), (-.80, 1.15, .06), (-.95, .55, .10), (0, .75, -.08)]; V = np.array([p + x * a * r + d * b * r + u * q * r for a, b, q in c]); F = np.array([(6, 0, 1), (6, 1, 2), (6, 2, 3), (6, 3, 4), (6, 4, 5), (6, 5, 0)]) if not far() else np.array([(0, 1, 3), (0, 3, 5)]); uv = np.array([[(np.floor(j(8)) + .5) / 16 * 0 + (.5 + a * .46) / 16, -b * r * .6] for a, b, _ in c]) + [np.floor(rnd(0, 16)) / 16, rnd()]; m = M(V, F[:, ::-1], uv[F[:, ::-1]], LEAF, 80, True); m.C *= np.clip(tint, 0, 1); m.W[:] = np.clip(wind + np.array([0, .1, .15, .3, .15, .1, .1]), 0, 1); return m


@model("grass_clump_a", "green", lod=.45, ao=.25)
def _(): return puffy(join(_swords(46, .50, .027, (88, 30), 1.0, (.86, .95, .58), .085, 3)), (0, -.1, 0), .5, .8)
@model("grass_clump_b", "green", lod=.45, ao=.3)
def _():
    o = [puffy(join(_swords(38, .86, .026, (89, 42), .95, (.95, .92, .52), .09, 4, tips=(1, .88, .42))), (0, -.1, 0), .5, .8)]
    for i in range(6 if not far() else 3): P = arch((j(.06), 0, j(.06)), i * 60 + j(20), rnd(74, 86), rnd(.95, 1.15), .5, 5); a = leaf(P, .009, .1, UP, LEAF, (1, .95, .5), (1, .9, .5), mid=False); b = leaf(P[-2:] + [[0, -.06, 0], [0, .05, 0]], [.034, .01], .4, UP, PLANK, wind=(.8, 1)); o += [a, straw(b)]
    return join(o)


@model("beach_creeper", "green", lod=.45, ao=.2)
def _():
    o, lv = [], []
    for i in range(9):
        az = i * 40 + j(14); L = rnd(.65, 1.15); P = arch((0, .015, 0), az, 4, L, .0, 8, j(1.6)); P[:, 1] = .016 + .020 * np.abs(np.sin(np.arange(9) * 1.7 + i)); q = P[:: 1 if not far() else 4]; o.append(sweep(q, circle(.0085, seg(4, 3)), DRIFT, DRIFT, UP, np.linspace(1, .5, len(q)), crease=80, ends=(0, 0)).tint((.74, .56, .40)))
        for k in range(1, 9, 1 if not far() else 2): side = 1 if k % 2 else -1; d = unit(aim(az + side * rnd(35, 80), rnd(18, 42))); lv.append(_roundleaf(P[k], d, UP, rnd(.045, .068) * (1.7 if far() else 1), np.array(pick((.72, .92, .52), (.62, .84, .52), (.90, .95, .50))) * rnd(.88, 1.05), .12))
        if i % 2 == 0: # a trumpet flower
            c = P[5] + [0, .055, 0]; o.append(sweep([P[5], c], circle(.004, 3), LEAF, LEAF, X, ends=(0, 0))); f = lathe([(.006, 0), (.014, .022), (.046, .040)], 7, BONE, 80).dye("#D05BA8"); f.G[:] = True; o.append(f.rot(j(25), 0, j(25)).move(c))
    return join(o, puffy(join(lv), (0, -.4, 0), .4, .6))


@model("kelp_a", "green", lod=.4, ao=.6)
def _():
    o = [stone((.16, .10, .15), 40).tint(.7), join([rope([(0, .10, 0), aim(a, 5) * .14 + [0, .06, 0], aim(a + 20, 0) * .26 + [0, -.06, 0]], .018, 3, 4).dye("#5C4A22") for a in range(0, 360, 60)])]
    for s in range(4):
        a = s * 90 + 20; H = (6.0, 5.1, 4.3, 5.6)[s]; P = bez([aim(a, 0) * .05 + [0, .08, 0], aim(a, 0) * .35 + [0, H * .33, 0], aim(a + 40, 0) * .30 + [0, H * .66, 0], aim(a + 60, 0) * .62 + [0, H * .97, 0]], 11); w = lambda y: np.clip(y / 6.0, 0, 1) ** 1.2 * .85; q = P[:: 1 if not far() else 5]; m = sweep(q, circle(.024, seg(5, 3)), PLANK, PLANK, X, np.linspace(1.2, .5, len(q)), crease=80); m.dye("#6E5C26").wind(lambda V: w(V[:, 1])); o.append(m)
        for k in range(seg(12, 6)):
            t = .10 + .90 * (k + .5) / seg(12, 6); x = min(t, .999) * 10; p = P[int(x)] * (1 - x % 1) + P[int(x) + 1] * (x % 1); az = k * 137.5 + s * 50; L = rnd(1.0, 1.6) * (1.15 - .3 * t); B = arch(p, az, 58, L, 1.0, seg(9, 2), j(1.2)); u = np.linspace(0, 1, len(B)); lf = leaf(B, .125 * np.interp(u, [0, .12, .5, .85, 1], [.2, .9, 1, .6, .04]) * (1.5 if far() else 1), .12, np.cross(aim(az, 0), UP) + UP * .4, PLANK, mid=False); lf.V += np.sin(np.repeat(u, 2) * 14 + k)[:, None] * aim(az + 90, 0) * .05 + (np.tile([1, -1], len(u)) * np.sin(np.repeat(u, 2) * 22 + k) * .022)[:, None] * UP; lf.dye(pick("#8A7430", "#6F6A2C", "#A0822F")).tint(rnd(.75, 1.0)); lf.W = np.clip(w(lf.V[:, 1]) + .15 * np.repeat(u, 2), 0, 1); o.append(lf)
            if not far() and k % 2 == 0: o.append(ball(.030, 6, 4, PLANK, 1.4).dye("#A08A3A").move(p + aim(az, 30) * .045).wind(float(w(p[1]))))
    return join(o)


@model("seagrass_a", "green", lod=.45, ao=.3)
def _(): return puffy(join(_swords(50, .66, .030, (90, 50), .6, (.55, .88, .62), .15, 3, tips=(1, 1, .8))), (0, -.2, 0), .4, .6)
