"""Raft cells and everything that is built on them."""
from kit import *

STAVE = "#B98E5C"
def pole(pts, r0, r1=None, n=3, sides=7, **k): return log(pts, r0, r1, n, sides, k.pop("skin", DRIFT), **k)
def post(x, z, y0, y1, r, lean=(0, 0), **k): return pole([(x, y0, z), (x + lean[0], y1, z + lean[1])], r, r * .88, 2, **k)


# ---------------------------------------------------------------- cells

def _logs(r=.150, y=-.152, sides=8, n=3, hurt=False, xs=(-.6, -.3, 0, .3, .6)):
    o = []
    for i, x in enumerate(xs):
        a, b = .757 + rnd(0, .05), .757 + rnd(0, .05); q = r * rnd(.99, 1.05); m = log([(x + j(.006), y + j(.006), -a), (x + j(.012), y - rnd(0, .01), 0), (x + j(.006), y + j(.006), b)], q, r * rnd(.99, 1.04), n, sides, lump=.045, bevel=.13)
        if hurt and i in (1, 4): z = (.10, -.28)[i == 4]; d = (1, -1)[i == 4]; m = splinter(log([(x, y, -a * d), (x + .01, y - .02, z * d + d * .02)], q, q * .95, 2, sides, bevel=.1).tint(.8), (0, 0, d), .2)
        o.append(join(barked(m), knots([(x, y, -.62), (x, y, .62)], q, q, pick(1, 2, 2) if not hurt or i not in (1, 4) else 0)).tint(aged(.70)).tint(tide))
    return o


def tide(V): """Soaked and a little green where the sea keeps reaching."""; g = smooth(-.15, -.29, V[:, 1] + .05 * fbm(V * 2.3, 1, 2))[:, None]; return 1 - g * (1 - np.array([.70, .74, .62]))


def _float(hurt=False):
    L = _logs(hurt=hurt); o = list(L)
    for z in (-.47, .47):
        o.append(pole([(-.735, -.325, z + j(.02)), (0, -.33, z), (.735, -.325, z + j(.02))], .036, n=1, sides=6))
        if far(): o.append(wrap(L, (0, -.15, z), Z, .026, 2, 2, 12)); continue
        for i, x in enumerate((-.6, -.3, 0, .3, .6)):
            if hurt and ((i == 1 and z > 0) or (i == 4 and z < 0)): continue
            o.append(wrap(L[i], (x, -.15, z + j(.02)), Z, .0155, 2, .3, 9, also=[(x - .05, -.365, z), (x + .05, -.365, z)], tail=(0, 1, .2) if (i * 7 + int(z * 9)) % 5 == 0 else False))
    if hurt and not far(): o += [rope([(-.3, -.02, .40), (-.26, .012, .52), (-.36, .015, .60), (-.22, .02, .70)], .013, 6), rope([(.6, .0, -.45), (.52, .02, -.36), (.61, .01, -.26)], .013, 5)]
    return join(o)


def _deck(hurt=False, inset=0.0, top=0.0, seedw=(.25, .24, .26, .23, .26, .26)):
    w = np.array(seedw) * (1.5 - 2 * inset) / sum(seedw); z = -.75 + inset; o = []; e = .75 - inset - .0015
    for i, q in enumerate(w):
        c = z + q / 2; z += q; col = aged(.60); t = .036
        if hurt and i == 2: o.append(splinter(plank((-e, top - t / 2, c), (-.22, top - t / 2 - .015, c + .01), q - .008, t, worn=.5).tint(col), X, .16)); continue
        if hurt and i == 3: o += [splinter(plank((-e, top - t / 2, c), (.12, top - t / 2 - .05, c), q - .008, t).tint(col), X, .2), splinter(plank((e, top - t / 2, c), (.34, top - t / 2 + .01, c), q - .008, t).tint(col), -X, .14)]; continue
        o.append(plank((-e, top - t / 2 + j(.003), c), (e, top - t / 2 + j(.003), c), q - rnd(.006, .011), t, worn=.55).tint(col))
        if not far(): o += [nail((s * .60 + j(.02), top + .001, c + k * q * .3), Y, .011).tint(.6) for s in (-1, 1) for k in (-1, 1) if inset or s * .6 < 9]
    return o


def _plank_deck(hurt=False):
    L = _logs(.140, -.176, 7, 1, xs=(-.6, -.2, .2, .6)); o = L + _deck(hurt)
    if not far():
        for x, z in ((-.6, -.625), (.6, .625)):
            if not (hurt and x > 0): o.append(wrap(L, (x, -.15, z), Z, .012, 3, .2, 10, also=[(x - .12, .001, z), (x + .12, .001, z)], tail=(0, 1, .3)))
    return join(o)


def _side(n, hurt=False):
    """One flank in its own frame: x along it, y up, z = 0 its outer face."""
    o = []; x = -.75
    for i, w in enumerate(((.56, .94), (.88, .62), (.50, .52, .48), (.7, .8))[n]):
        x0, x1 = x, x + w; x += w; q = .035 if i % 2 else 0; zz = -.012 - (i % 2) * .006; c = .018; y0, y1 = -.315 + rnd(0, .03), -.012; a = max(x0 - q, -.75); b = min(x1 + q, .75)
        p = [(a, y0 + c), (a + c, y0), (b - c * 2, y0 + j(.012)), (b, y0 + c), (b, y1), (a, y1)]; skin = (RUST, RUST, IRON, RUST, RUST)[(n * 2 + i) % 5]
        if hurt and n == 0 and i == 1: p = [(a, y0 + c), (a + c, y0), (a + .30, y0), (a + .36, -.21), (a + .45, -.24), (a + .52, -.12), (a + .62, -.16), (a + .68, y0 + .02), (b, y0 + c), (b, y1), (a, y1)]
        o.append(slab(p, .013, .004, skin).tint(rnd(.75, 1)).move(0, 0, zz + .0055))
        if not far(): o += [rivet((u, v, zz + .012), Z, .015, IRON).tint(.8) for u in np.linspace(a + .05, b - .05, 2 + int(w > .6)) for v in (y0 + .04, y1 - .035)]
    return join(o)


def _hull(hurt=False):
    o = _deck(hurt, .055); fr = []
    for k in range(4): # angle iron round the rim, mitred so that neighbouring cells read as one framed deck
        s = slab([(-.75, 0), (.75, 0), (.69, .06), (-.69, .06)], .014, .003, RUST if k % 2 else IRON).rot(-90).move(0, -.0055, .75); s = s + (None if far() else join([rivet((x, .001, .722), Y, .012, IRON) for x in (-.6, -.2, .2, .6)])); fr.append((s + _side(k, hurt).move(0, 0, .7495)).rot(0, k * 90))
    b = slab([(-.73, -.73), (.73, -.73), (.73, .73), (-.73, .73)], .012, .003, RUST).rot(90).move(0, -.292, 0).tint(.7); ribs = [plank((-.72, -.27, z), (.72, -.27, z), .09, .05).tint(.6) for z in (-.4, .4)]
    return join(o, fr, b, ribs)


for _n, _f in (("raft_log_float", _float), ("raft_plank_deck", _plank_deck), ("raft_iron_hull", _hull)):
    for _h in (False, True):
        def _mk(f=_f, h=_h): return {"": f(h), "col": crate((-.75, -.32, -.75), (.75, 0, .75))}
        model(_n + "_damaged" * _h, "raft", lod=.3, ao=.35, ground=None)(_mk)


# ---------------------------------------------------------------- stations

@model("st_campfire", "struct", lod=.35, ao=.4)
def _():
    o = [ball(.36, 12, 4, ROCK, .16).tint(.30).move(0, .01, 0)]
    for i in range(9): a = i / 9 * 2 * np.pi + j(.12); s = rnd(.085, .115); o.append(stone((s * 1.15, s * .8, s), 46).rot(j(20), rnd(0, 360), j(20)).tint(rnd(.7, 1)).move(np.sin(a) * .37, s * .42, np.cos(a) * .37))
    for i in range(5): # leaning in, burnt black at the heart
        a = i / 5 * 2 * np.pi + j(.25); p = np.array([np.sin(a), 0, np.cos(a)]); m = pole([p * .30 + [0, .06, 0], p * .13 + [0, .15, 0], -p * .04 + [0, .25 + j(.02), 0]], .038, .030, 3, 7); o.append(barked(m).tint(lambda V: (.06 + .94 * smooth(.10, .26, np.hypot(V[:, 0], V[:, 2])))[:, None] * np.ones(3)))
    for k in range(6 if not far() else 2): o.append(stone((.035, .025, .03), 14).dye("#17161D" if k % 3 else "#C2502A").move(j(.14), .06, j(.14)))
    for s in (-1, 1): # forked sticks and the spit
        o += [pole([(s * .45, -.03, 0), (s * .44, .30, .01), (s * .445, .50, 0)], .021, .017, 2, 6), pole([(s * .445, .41, 0), (s * .45, .47, .035 * s), (s * .46, .54, .05 * s)], .013, .009, 1, 5)]
    o.append(pole([(-.58, .50, -.014), (0, .485, -.01), (.60, .50, -.014)], .014, .011, 3, 6).tint(.8)); return {"": join(o), "col": [hull(np.array([(np.sin(a) * r, y, np.cos(a) * r) for a in np.arange(8) * np.pi / 4 for r, y in ((.46, 0), (.40, .13))]), 40)]}


@model("st_workbench", "struct", lod=.35, ao=.4)
def _():
    o = []; legs = []; H = .50
    for sx in (-1, 1):
        for sz in (-1, 1): legs.append(pole([(sx * .56, -.02, sz * .28), (sx * .50, .25, sz * .235), (sx * .45, H - .02, sz * .20)], .046, .040, 2, 8)); o.append(legs[-1])
        c = pole([(sx * .475, .40, -.33), (sx * .475, .41, .33)], .032, n=1, sides=7); b = pole([(sx * .535, .14, -.30), (sx * .535, .15, .30)], .026, n=1, sides=6); o += [c, b]
        for k, sz in enumerate((-1, 1)):
            o.append(cross([legs[-2 + k], c], (sx * .475, .41, sz * .215), X * .2 + Y, Z, .0075, 2, .12, 10, tail=sz == 1))
            if not far(): o.append(wrap([legs[-2 + k], b], (sx * .53, .145, sz * .255), Y, .0075, 3, .11, 10))
    o.append(pole([(-.62, .165, .02), (0, .155, .0), (.62, .17, -.02)], .028, n=2, sides=7))
    for z, w, c in ((-.222, .20, .85), (-.012, .21, 1), (.206, .215, .9)): o.append(plank((-.66 + j(.02), H + .022, z), (.66 + j(.02), H + .022, z + j(.006)), w, .052, n=2, bow=j(.006)).tint(c)); o += [nail((s * .475, H + .049, z + k * .055), Y, .009) for s in (-1, 1) for k in (-1, 1)] if not far() else []
    t = H + .048; o.append(stone((.12, .055, .09), 60, flat=.25).move(.40, t + .035, -.10)) # hammer stone
    h = pole([(0, 0, 0), (0, .30, 0)], .014, n=1, sides=6); s = stone((.055, .042, .042), 40).move(0, .27, 0); o.append((h + s + cross([h, s], (0, .27, 0), Y, X, .005, 2, .08, 8)).rot(0, 20, 96).move(-.17, t + .042, .13))
    o.append(plank((-.50, t + .012, -.19), (-.06, t + .012, -.13), .09, .022).tint((1, .93, .8))); o += [sheet(np.array([[[np.cos(a) * .018 + k * .0, .018 + np.sin(a) * .018, z] for a in np.linspace(0, 5.2, 7)] for z in (0, .022)]), PLANK, leaf=False, thick=.002).rot(0, rnd(0, 360)).move(x, t, zz) for k, (x, zz) in enumerate(((.12, .02), (.19, .12), (.02, -.03)))] if not far() else []
    L = .062; o.append(join([rope([(np.cos(a) * r, 0, np.sin(a) * r) for a in np.linspace(0, 6.4, 15)], .0095, 12, 5).rot(80 + k * 4, k * 30).move(.60 + k * .017, .35 + k * .004, .02) for k, r in enumerate((.085, .09, .083))]) if not far() else None)
    return {"": join(o), "col": [crate((-.67, H - .03, -.33), (.67, t, .33)), crate((-.56, 0, -.29), (.56, H - .03, .29))]}


@model("st_forge", "struct", lod=.4, ao=.5)
def _():
    o = []; put = lambda r, a, y, s, t=70: o.append(stone((s * 1.2, s * .85, s), t).rot(j(14), rnd(0, 360), j(14)).tint(rnd(.62, .95)).move(np.sin(a) * r, y, np.cos(a) * r - .06))
    for row, (r, y, s, n) in enumerate(((.40, .09, .135, 9), (.375, .27, .125, 9), (.33, .44, .115, 8), (.26, .59, .105, 6))): # a dome of fitted stones, open to the front
        for i in range(n):
            a = (i + .5 * (row % 2)) / n * 2 * np.pi; b = abs((a + np.pi) % (2 * np.pi) - np.pi)
            if b < (.62, .62, .48, 0)[row]: continue
            put(r, a, y, s * rnd(.94, 1.06))
    o.append(stone((.27, .075, .13), 60).tint(.8).move(0, .47, .27)); o += [stone((.09, .20, .10), 60).tint(.75).move(s * .27, .20, .29) for s in (-1, 1)]
    o.append(ball(.33, 10, 6, ROCK, 1.35).tint(.12).move(0, .16, -.06)) # soot behind the gaps
    o.append(slab([(-.26, 0), (.26, 0), (.30, .22), (-.30, .22)], .10, .02, ROCK).rot(-90).tint(.55).move(0, .07, .42))
    for k in range(9 if not far() else 4): o.append(stone((.045, .035, .04), 16).dye("#1B1A1E" if k % 2 else "#E0622A").move(j(.15), .13 + rnd(0, .05), .28 + j(.06)))
    ch = lathe([(.150, .60), (.128, .72), (.118, .98), (.128, 1.0), (.112, 1.005), (.105, .90), (.10, .66), (0, .64)], 10, RUST, 40).tint(lambda V: np.where(np.hypot(V[:, 0], V[:, 2]) < .110, .28, 1)[:, None] * np.ones(3)).rot(0, 0, 3).move(.02, 0, -.08); o += [ch, wrap(None, (0, .80, -.08), Y, .012, 2, 9, 12, also=[(np.cos(a) * .124 - .02, .8, np.sin(a) * .124 - .08) for a in np.arange(10) * .628])]
    o += [rivet((np.sin(a) * .128, .665, np.cos(a) * .128 - .08), (np.sin(a), .1, np.cos(a)), .012, IRON) for a in np.arange(8) * np.pi / 4] if not far() else []
    # bellows: two boards and a pleated hide between
    pr = np.array([(np.cos(a) * (.10 if np.cos(a) > 0 else .17), np.sin(a) * .115) for a in np.arange(10) * np.pi / 5]); fold = [join([sweep([(0, 0, 0), (0, .11, 0)], shrink(pr, .015), HIDE, HIDE, Z, 1, crease=60)] + [sweep([(0, .018 + k * .036, 0), (0, .034 + k * .036, 0)], shrink(pr, -.012), HIDE, HIDE, Z, 1, 0, .006, crease=60) for k in range(3)])]
    b = join([slab(pr, .022, .004, PLANK).rot(-90), slab(pr, .022, .004, PLANK).rot(-90).move(0, .125, 0)] + fold + [pole([(-.15, .125, 0), (-.34, .14, 0)], .015, n=1, sides=6), pole([(.08, .06, 0), (.24, .045, 0)], .02, .013, 1, 7, skin=IRON, cap=IRON)]); o.append(b.rot(0, -8, 4).move(-.60, .20, -.02).tint(.95)); o += [stone((.12, .10, .10), 40).move(-.60, .09, -.02).tint(.8)]
    bl = log([(.62, -.01, .20), (.62, .25, .20)], .125, .118, 1, 10); bl = barked(bl); an = join([slab([(-.10, 0), (.10, 0), (.105, .045), (-.07, .045), (-.17, .03), (-.17, .012)], .09, .008, IRON).move(0, .035, 0), slab([(-.06, 0), (.06, 0), (.05, .04), (-.05, .04)], .075, .006, IRON)]).rot(0, 25).move(.62, .25, .20); o += [bl, an]
    return {"": join(o), "col": [hull(np.array([(np.sin(a) * r, y, np.cos(a) * r - .05) for a in np.arange(10) * .628 for r, y in ((.53, 0), (.46, .45), (.17, .75), (.13, 1.0))]), 60), crate((-.78, 0, -.14), (-.46, .36, .1)), crate((.49, 0, .07), (.75, .33, .33))]}


@model("st_stash_chest", "struct", lod=.35, ao=.3)
def _():
    W, D, H, t = .92, .52, .36, .026; o = []; hw, hd = W / 2, D / 2; col = lambda: aged(.66)
    for sz in (-1, 1): o += [plank((-hw, .045 + y, sz * (hd - t / 2)), (hw, .045 + y, sz * (hd - t / 2)), .152, t, up=Z * sz, worn=.4).tint(col()) for y in (.08, .236)]
    for sx in (-1, 1): o += [plank((sx * (hw - t / 2 - .02), .045 + y, -hd + t), (sx * (hw - t / 2 - .02), .045 + y, hd - t), .152, t, up=X * sx, worn=.4).tint(col()) for y in (.08, .236)]
    o += [plank((-hw + .03, .04, z), (hw - .03, .04, z), .155, .02).tint(.6) for z in (-.16, 0, .16)]; o += [plank((x, .012, -hd - .01), (x, .012, hd + .01), .07, .03).tint(.7) for x in (-.33, .33)]
    bands = []
    for sx in (-1, 1):
        for sz in (-1, 1): p = pole([(sx * (hw - .012), 0, sz * (hd - .008)), (sx * (hw - .012), H + .005, sz * (hd - .008))], .029, n=1, sides=7); o.append(p); o += [wrap([p], (sx * (hw - .012), y, sz * (hd - .008)), Y, .0065, 3, .05, 8) for y in ((.07, .29) if not far() else ())]
        o.append(rope([(sx * (hw + .015), .25, -.10), (sx * (hw + .05), .15, -.06), (sx * (hw + .055), .13, .05), (sx * (hw + .015), .25, .10)], .012, 8)); o += [ball(.022, 6, 3, ROPE).move(sx * (hw + .006), .25, s * .10) for s in (-1, 1)] if not far() else []
    for x in (-.33, .33):
        for sz in (-1, 1):
            o.append(sweep([(x, .030, sz * (hd + .0045)), (x, H - .004, sz * (hd + .0045))], oblong(.055, .011, .003), IRON, IRON, Z * sz)); o += [rivet((x, y, sz * (hd + .0100)), Z * sz, .010) for y in (.075, .185, .310)] if not far() else []
    # the lid: five staves over two arched battens, hinged on rope at the back
    L = []; R = hd + .012; arc = lambda a, r=1.0: np.array([0, np.sin(a) * .15 * r + .012, R + np.cos(a) * -R * r]); av = np.linspace(.10, np.pi - .10, 6)
    for a, b in zip(av[:-1], av[1:]): p, q = arc(a), arc(b); m = (p + q) / 2; n = unit(np.cross(X, q - p)); n = n * np.sign(n[1]); L.append(plank(m - X * (hw + .018 + j(.008)), m + X * (hw + .018 + j(.008)), np.linalg.norm(q - p) - .004, .024, up=n).tint(col()))
    Q = np.array([arc(a) for a in av]); e = unit(np.diff(Q, axis=0)); up_ = np.cross(X, e); up_ = up_ * np.sign(up_[:, 1:2] + 1e-9); corner = unit(np.concatenate([up_[:1], up_[1:] + up_[:-1], up_[-1:]])); lie = Q + corner * .0165  # on the staves, not on the arc they stand for
    for x in (-.33, .33): L.append(sweep(np.concatenate([[[x, .004, lie[0, 2] - .004]], lie + [x, 0, 0], [[x, .004, lie[-1, 2] + .004]]]), oblong(.055, .010, .003), IRON, IRON, Y - Z)); L += [rivet((Q[k] + Q[k + 1]) / 2 + up_[k] * .0215 + [x, 0, 0], up_[k], .010) for k in range(5)] if not far() else []
    for sx in (-1, 1): L.append(slab([(-hd + .02, 0), (hd - .02, 0), (hd * .72, .09), (hd * .3, .135), (-hd * .3, .135), (-hd * .72, .09)], .02, .003, PLANK).rot(0, 90).move(sx * (hw - .03), .004, R))
    L.append(rope([(-.07, .06, D + .025), (-.05, .02, D + .055), (.05, .02, D + .055), (.07, .06, D + .025)], .011, 6)); hinge = [rope([(x, H - .05, -hd - .012), (x, H + .02, -hd - .022), (x, H + .06, -hd + .03)], .012, 3) for x in (-.21, .21)]
    return {"": join(o + hinge), "lid": (join(L), (0, H, -hd - .012)), "col": [crate((-hw - .02, 0, -hd - .02), (hw + .02, H + .15, hd + .03))]}


# ---------------------------------------------------------------- mast

def _sail(u, v, W=2.2, H=2.35, belly=.40):
    """The set sail: u, v in 0..1 from the top left. Returns points (hung from the yard at the origin) and how far the wind may move them."""
    u, v = np.asarray(u, float), np.asarray(v, float); a = np.sin(np.pi * u) ** .8; b = np.sin(np.pi * np.clip(v, 0, 1) ** .85) ** .9; w = a * b; x = (u - .5) * W * (1 - .13 * (1 - v)) * (1 - .05 * b); near = np.exp(-v * 7) * np.sin(u * np.pi * 6) ** 2
    return np.stack([x, -.05 - H * v - .05 * near + .05 * (1 - a) * v, .07 + belly * w + .035 * np.sin(u * 21 + 2 * v) * (1 - v) * a - .02 * near], -1), w


def _onsail(m, W=2.2, H=2.35, lift=.007):
    """Wraps flat work drawn in the sail's plane (x, y from its middle) onto the cloth, on both faces."""
    o = []
    for s in (1, -1):
        q = m.copy(); u, v = q.V[:, 0] / W + .5, .5 - q.V[:, 1] / H; p, w = _sail(u, v); e = 1e-3; n = unit(np.cross(_sail(u + e, v)[0] - p, _sail(u, v - e)[0] - p)); q.V = p + n * lift * s; q.W = w
        if s < 0: q.F = q.F[:, ::-1]; q.U = q.U[:, ::-1]
        o.append(q)
    return join(o)


def blot(pts, nx=1, colour="#B5332B", skin=CLOTH):
    """A painted strip through pts [(x, y, half width)], cut fine enough to follow the cloth."""
    p = np.asarray(pts, float); p = np.stack([np.interp(np.linspace(0, 1, seg(7, 4)), np.linspace(0, 1, len(p)), p[:, i]) for i in range(3)], 1); t = unit(np.gradient(p[:, :2], axis=0)); n = np.stack([t[:, 1], -t[:, 0]], 1); G = np.stack([np.concatenate([p[:, :2] + n * p[:, 2:] * s, np.zeros((len(p), 1))], 1) for s in (-1, 0, 1)], 1); return sheet(G, skin, leaf=True).dye(colour)


@model("st_mast", "struct", lod=.35, ao=.5)
def _():
    M_ = pole([(0, -.05, 0), (.012, 1.4, -.01), (-.015, 2.9, .0), (.01, 4.2, -.012)], .078, .050, 6, 9, lump=.04); o = [M_]
    for k in range(4): a = k * np.pi / 2 + np.pi / 4; s = np.array([np.sin(a), 0, np.cos(a)]); b = pole([s * .42 + [0, .015, 0], s * .06 + [0, .52, 0]], .032, .028, 1, 6); o.append(b)
    o += [plank((-.46, .025, s * .10), (.46, .025, s * .10), .13, .05).tint(.85) for s in (-1, 1)] + [plank((s * .10, .062, -.40), (s * .10, .062, .40), .11, .04).tint(.8) for s in (-1, 1)]
    o.append(wrap(o[:5], (0, .47, 0), Y, .012, 5, .2, 12, tail=(1, 0, 1))); o += [wrap([M_], (0, y, 0), Y, .010, t, .2, 10) for y, t in ((1.52, 3), (2.6, 4), (4.06, 3))]
    yd = pole([(-1.22, 0, .055), (0, .045, .055), (1.22, 0, .055)], .040, .034, 4, 7); bm = pole([(-1.24, -2.42, .055), (0, -2.40, .06), (1.24, -2.42, .055)], .038, .032, 3, 7); T = np.array([0, 3.86, .04])
    S = [yd, bm]; ny, nx = seg(12, 5), seg(12, 5); v, u = np.meshgrid(np.linspace(0, 1, ny + 1), np.linspace(0, 1, nx + 1), indexing="ij"); P, w = _sail(u, v[::1]); c = sheet(P[::-1], CLOTH, leaf=True); c.W = w[::-1].ravel(); seam = (np.abs((u * 4) % 1 - .5) > .44)[::-1].ravel(); c.tint(np.where(seam, .80, 1.0)); S.append(c)
    hand = [blot([(-.2, -.36, .10), (-.2, -.27, .21), (-.2, -.10, .27), (-.2, .06, .24), (-.2, .11, .15)]), blot([(-.36, .09, .05), (-.41, .30, .095), (-.44, .44, .09), (-.45, .52, .03)]), blot([(-.2, .13, .05), (-.19, .38, .10), (-.185, .56, .092), (-.18, .64, .03)]), blot([(-.05, .09, .05), (.01, .29, .095), (.045, .44, .088), (.06, .52, .03)]), blot([(.05, -.16, .05), (.19, -.04, .09), (.27, .06, .085), (.31, .13, .03)])]; S.append(_onsail(join(hand).move(.17, -.12, 0)))
    if not far(): S += [_onsail(sheet(np.stack(np.meshgrid(np.linspace(-.13, .13, 4), np.linspace(-.1, .1, 4)), -1) @ np.array([[.97, .2, 0], [-.2, .97, 0]]) + [x, y, 0], CLOTH, leaf=True).tint(t), lift=.004) for x, y, t in ((-.72, -.62, (.72, .62, .50)), (.68, .55, (.80, .74, .56)))]
    for e in (lambda t: (t, t * 0), lambda t: (t, t * 0 + 1), lambda t: (t * 0, t), lambda t: (t * 0 + 1, t)): t = np.linspace(0, 1, seg(12, 5)); q, w = _sail(*e(t)); r = rope(q, .013, len(t) - 1, 4, True); S.append(r)
    ties = np.linspace(.03, .97, 8 if not far() else 0); S += [wrap([yd], (x, .03, .055), X, .0085, 1, .2, 7, also=[_sail(a, .02)[0]]) for a in ties for x in [_sail(a, 0)[0][0]]]; S += [wrap([bm], (x, -2.41, .055), X, .0085, 1, .2, 7, also=[_sail(a, .985)[0]]) for a in ties[::2] for x in [_sail(a, 1)[0][0]]]
    S = join(S).move(0, 0, .0); o.append(cross([M_, yd.copy().move(T)], T + [0, .03, .03], X, Y, .012, 3, .3, 12, tail=(1, 0, 0))); o.append(cross([M_, bm.copy().move(T)], T + [0, -2.41, .03], X, Y, .010, 2, .25, 10))
    o += [rope([T + [s * 1.18, .02, .05], (s * .55, 4.06, .03), (0, 4.14, 0)], .010, 5, 4) for s in (-1, 1)] + [rope([(.055, 3.98, .02), (.10, 2.6, .05), (.115, .9, .07), (.10, .56, .06)], .011, 6, 5), ball(.04, 6, 4, ROPE, 1.3).move(.10, .54, .06)]
    pen = np.stack([np.stack([.02 + .5 * t, 4.17 - .02 * t + s * .10 * (1 - t * .85), .05 * np.sin(t * 5)], -1) for s in (-1, 0, 1) for t in [np.linspace(0, 1, 6)]]); f = sheet(pen, CLOTH, leaf=True).dye("#C8412F"); f.W = np.tile(np.linspace(0, .8, 6), 3); o.append(f)
    return {"": join(o), "sail": (S, tuple(T)), "col": [hull(M_.V, 24), crate((-.42, 0, -.4), (.42, .08, .4))]}


# ---------------------------------------------------------------- edges

@model("st_rudder", "struct", lod=.4, ao=.35, ground=None)
def _():
    o = []; br = []
    for x in (-.17, .17): p = plank((x, .035, -.52), (x, .035, .17), .085, .06).tint(.9); o.append(p); o += [nail((x, .066, z), Y, .011) for z in (-.44, -.26)] if not far() else []
    c = pole([(-.27, .10, .045), (.27, .105, .045)], .035, n=1, sides=7); c2 = pole([(-.25, .10, .205), (.25, .10, .205)], .030, n=1, sides=7); o += [c, c2] + [cross([c, o[0], o[3 if not far() else 1]], (s * .17, .08, .045), X, Z, .0085, 2, .13, 9) for s in (-1, 1)]
    sh = pole([(0, -.84, .0), (0, .1, .004), (0, .50, 0)], .034, .030, 3, 8); R = [sh] # the turning part, about its own shaft
    for z, w, y0, y1, c in ((.075, .11, -.86, -.12, .85), (.185, .115, -.93, -.20, 1), (.29, .10, -.84, -.33, .9)): R.append(plank((0, y0, z), (0, y1, z), w, .034, up=X, n=1).tint(c))
    for y in (-.32, -.70): b = plank((.026, y, -.02), (.026, y, .33), .06, .022, up=X).tint(.8); R += [b, b.copy().move(-.052, 0, 0)]; R += [nail((s * .040, y, z), X * s, .009) for s in (-1, 1) for z in (.08, .19, .28)] if not far() else []; R.append(wrap([sh], (0, y, 0), Y, .0075, 3, .1, 9))
    t = pole([(0, .43, .06), (0, .47, -.35), (0, .46, -.74)], .026, .021, 3, 7); R += [t, cross([sh, t], (0, .44, 0), Y, Z, .008, 3, .12, 10, tail=(1, 0, 0)), wrap([t], (0, .463, -.65), Z, .0065, 7 if not far() else 2, .1, 8, skin=ROPE)]
    return {"": join(o), "rudder": (join(R), (0, 0, .125)), "col": [crate((-.22, 0, -.52), (.22, .13, .22))]}


@model("st_anchor", "struct", lod=.4, ao=.35, ground=None)
def _():
    b = pole([(-.02, -.02, -.20), (.0, .22, -.20), (.01, .46, -.19)], .062, .056, 2, 9); arm = pole([(.02, .40, -.42), (.0, .40, -.05), (-.01, .38, .31)], .036, .030, 2, 7); pl = plank((-.30, .02, -.20), (.30, .02, -.20), .20, .04).tint(.85); o = [b, arm, pl, cross([b, arm], (0, .40, -.19), Y, Z, .010, 3, .16, 11, tail=(1, 0, 0))]; o += [nail((s * .22, .042, -.20 + k * .05), Y, .011) for s in (-1, 1) for k in (-1, 1)] if not far() else []
    for k in range(4 if not far() else 2): o.append(rope([(np.cos(a) * (.078 + .004 * k), .085 + k * .024 + .004 * np.sin(a), -.20 + np.sin(a) * (.078 + .004 * k)) for a in np.linspace(0, 6.3, 13)], .0125, 11, 5))
    o += [pole([(-.15, .30, -.20), (.15, .31, -.20)], .022, n=1, sides=6), rope([(.07, .13, -.18), (.09, .30, -.05), (.03, .43, .10), (0, .43, .27), (0, .30, .295), (0, .12, .29)], .013, 10, 5)]
    st = stone((.155, .19, .13), 130, 15, soft=.3).tint(.95).move(0, -.12, .29); fl = [pole([(-.27, -.27, .33), (0, -.235, .30), (.27, -.27, .33)], .030, .022, 2, 7), pole([(.02, -.25, .10), (0, -.235, .29), (-.01, -.27, .49)], .028, .02, 2, 7)]; o += [st] + fl
    o += [wrap([st], (0, -.12, .29), n, .012, 2, .4, 12) for n in ((1, 0, .15), (.1, 0, 1))] + [wrap([st], (0, -.06, .29), Y, .011, 2, .4, 12), wrap(fl, (0, -.24, .30), (1, 0, 1), .010, 3, .09, 9), ball(.034, 6, 4, ROPE).move(0, .085, .29)]
    return {"": join(o), "col": [crate((-.3, 0, -.3), (.3, .04, -.1)), crate((-.07, 0, -.27), (.07, .47, -.13)), hull(st.V, 40)]}


@model("st_railing", "struct", lod=.35, ao=.35, ground=None)
def _():
    o = []; P = [pole([(x, -.16, .015), (x + j(.012), .25, -.01), (x + j(.02), .58 + j(.03), -.015 + j(.015))], .034, .029, 2, 7) for x in (-.56, 0, .56)]; R = [pole([(-.765, .49, .038), (0, .505 + j(.01), .035), (.765, .49, .038)], .027, n=3, sides=7), pole([(-.76, .25, .042), (0, .24, .036), (.76, .25, .042)], .022, n=3, sides=6)]; o = P + R
    for x, p in zip((-.56, 0, .56), P):
        o += [cross([p, R[0]], (x, .497, .012), X, Y, .0075, 2, .09, 9, tail=x == 0)]; o += [wrap([p, R[1]], (x, .245, .012), X + Y, .007, 3, .09, 9)] if not far() else []
        o.append(wrap([p], (x, .02, 0), Y, .009, 2, .09, 8, also=[(x, .02, -.11)])); o.append(pole([(x, .012, -.02), (x, .012, -.15)], .02, n=1, sides=5))
    o += [rope([(-.755, .47, .03), (-.65, .385, .03), (-.56, .40, .03), (-.28, .335, .03), (0, .40, .03), (.28, .33, .03), (.56, .40, .03), (.65, .385, .03), (.755, .47, .03)], .0095, 16, 4)]
    return {"": join(o), "col": [crate((-.75, .0, -.03), (.75, .55, .06))]}


@model("st_wall_panel", "struct", lod=.35, ao=.35, ground=None)
def _():
    o = []; x = -.75
    for i, w in enumerate((.20, .23, .19, .22, .20, .24, .22)): # upright boards, no two the same height
        h = 1.24 + (.05, -.02, .07, -.05, .03, -.01, .05)[i] + j(.01); m = plank((x + w / 2, -.13, .01 + j(.005)), (x + w / 2 + j(.006), h, .01 + j(.006)), w - rnd(.004, .012), .032, up=Z, n=1, worn=.6).tint(aged(.62)); x += w
        if i == 3: o += [plank((x - w / 2, -.13, .012), (x - w / 2, .60, .012), w - .012, .032, up=Z).tint(.85), plank((x - w / 2 + .004, .74, .012), (x - w / 2, h, .012), w - .012, .032, up=Z).tint(.85)] # the peep hole
        else: o.append(m)
    B = [plank((-.75, y, -.022), (.75, y + dy, -.022), .10, .034, up=-Z, n=1).tint(.88) for y, dy in ((.12, .01), (1.04, -.015))]; o += B + [plank((-.62, .19, -.055), (.60, .97, -.055), .085, .026, up=-Z).tint(.8)]
    if not far(): o += [nail((a, b, s * .0395 + (0 if s < 0 else -.012)), Z * s, .009) for a in (-.65, -.43, -.21, .20, .41, .64) for b in (.125, 1.03) for s in (-1, 1)]
    br = [pole([(s * .56, .03, -.42), (s * .56, .55, -.06)], .028, .024, 1, 7) for s in (-1, 1)]; o += br + [wrap([p, B[0]], (s * .56, .50, -.075), Y, .008, 3, .1, 8, also=[(s * .56 - .05, .5, .03), (s * .56 + .05, .5, .03)]) for s, p in zip((-1, 1), br)]
    return {"": join(o), "col": [crate((-.75, 0, -.045), (.75, 1.26, .03))]}


@model("st_ladder", "struct", lod=.4, ao=.35, ground=None)
def _():
    S = [pole([(s * .20, .42, .0), (s * .205, .0, .055), (s * .215, -.6, .075), (s * .22, -1.24, .085)], .030, .026, 5, 7) for s in (-1, 1)]; o = list(S)
    for i, y in enumerate((-.10, -.33, -.57, -.81, -1.06)):
        z = .075 + .008 * i; r = pole([(-.285 + j(.015), y + j(.008), z + .034), (0, y - .008, z + .036), (.285 + j(.015), y + j(.008), z + .034)], .0225, n=2, sides=7); o.append(r); o += [cross([p, r], (s * .21, y, z + .018), X, Y, .0068, 2, .075, 8, tail=(i == 1 and s > 0)) for s, p in zip((-1, 1), S)] if not far() else []
    h = pole([(-.27, .36, .035), (.27, .365, .035)], .024, n=1, sides=7); o += [h] + [cross([p, h], (s * .20, .36, .015), X, Y, .007, 2, .08, 8) for s, p in zip((-1, 1), S)]
    for s in (-1, 1): k = pole([(s * .20, .025, .06), (s * .20, .028, -.20), (s * .20, .02, -.34)], .026, n=2, sides=7); o += [k, cross([S[(s + 1) // 2], k], (s * .20, .02, .04), Y, Z, .0078, 2, .09, 9), pole([(s * .20, -.02, -.29), (s * .20, .10, -.285)], .014, n=1, sides=5)]
    return {"": join(o), "col": [crate((-.23, -1.22, .05), (.23, .4, .12))]}


@model("st_spike_ram", "struct", lod=.4, ao=.35, ground=None)
def _():
    B = pole([(-.74, .01, .05), (0, .0, .06), (.74, .01, .05)], .058, .054, 3, 8); B2 = pole([(-.72, -.17, .075), (.72, -.165, .075)], .040, n=2, sides=7); o = [B, B2]
    for i, x in enumerate((-.63, -.47, -.31, -.155, 0, .155, .31, .47, .63)):
        d = np.array([j(.12), -.16 + .10 * (i % 2) + j(.05), 1.0]); L = (.50, .62)[i % 2] + j(.04)
        if i % 2 == 0: s = sweep(bez([np.array([x, .06, -.10]), np.array([x, .02, .10]) + d * .1, np.array([x, -.0, .10]) + d * L], seg(4, 2) + 1), circle(.031, 7, .05), DRIFT, END, Y, np.array([1, 1, .92, .62, .05])[:seg(4, 2) + 1] if not far() else [1, .9, .05], crease=60)
        else: s = tooth([(x, .09, -.05), np.array([x, .05, .08]) + d * .12, np.array([x, .03, .10]) + d * L * .7, np.array([x, .10, .10]) + d * L], .036, sides=7, n=5)
        o.append(s); o.append(cross([B, s], (x, .03, .055), X, Z, .0078, 2, .11, 8)) if not far() else None
    for s in (-1, 1): k = pole([(s * .60, .03, .10), (s * .60, .03, -.36)], .032, n=1, sides=7); o += [k, cross([B, k], (s * .60, .02, .05), X, Z, .009, 2, .13, 9, tail=(0, 1, 0)), wrap([B, B2], (s * .40, -.08, .06), X, .008, 3, .2, 9)]
    return {"": join(o), "col": [crate((-.74, -.2, -.02), (.74, .07, .13))]}


# ---------------------------------------------------------------- the rest

def lantern(k=1.0):
    """Iron hoops, a glow gland in a net of cord; hangs from the origin."""
    o = [lathe([(.050, -.235), (.062, -.225), (.062, -.205), (.050, -.200)], 9, IRON, 40, ends=(1, 1), cap=IRON), lathe([(.054, -.075), (.064, -.070), (.058, -.048), (.026, -.022), (.012, -.012)], 9, RUST, 40, ends=(1, 1), cap=IRON)]
    g = ball(.047, 9, 6, BONE, 1.25).lump(.006, 14).dye("#86F5DC").move(0, -.137, 0); o.append(g); o += [rope([(np.cos(a) * .054, -.215, np.sin(a) * .054), (np.cos(a + .3) * .066, -.14, np.sin(a + .3) * .066), (np.cos(a) * .056, -.066, np.sin(a) * .056)], .0048, 3, 4) for a in np.arange(6) * np.pi / 3 if not (far() and a > 3.2)]
    o.append(sweep(np.array([(np.sin(a) * .018, -.002 + np.cos(a) * .018, 0) for a in np.linspace(0, 2 * np.pi, seg(8, 6) + 1)]), circle(.0045, 5), IRON, IRON, Z, ends=(0, 0))); return join(o).size(k)


@model("st_lantern_post", "struct", lod=.4, ao=.35)
def _():
    p = pole([(0, -.06, 0), (.02, .8, .0), (-.02, 1.72, .01)], .046, .036, 4, 8); a = pole([(-.16, 1.52, .028), (.18, 1.60, .036), (.44, 1.585, .03)], .026, .020, 3, 7); b = pole([(.0, 1.26, .035), (.27, 1.60, .04)], .019, n=1, sides=6); o = [p, a, b, cross([p, a], (-.005, 1.545, .02), X, Y, .0085, 3, .1, 10, tail=(0, 0, 1)), wrap([p, b], (.015, 1.29, .02), Y, .008, 3, .09, 9), wrap([a, b], (.235, 1.585, .035), X, .007, 2, .07, 8)]
    o += [plank((-.27, .02, 0), (.27, .02, 0), .12, .04).tint(.85), plank((0, .055, -.25), (0, .055, .25), .11, .036).tint(.9)] + [pole([(np.cos(q) * .22, .04, np.sin(q) * .22), (np.cos(q) * .03, .32, np.sin(q) * .03)], .022, .018, 1, 6) for q in (np.arange(4) + .5) * np.pi / 2]; o.append(wrap(o, (.0, .30, 0), Y, .009, 4, .12, 10))
    o += [rope([(.36, 1.585, .03), (.362, 1.52, .03), (.36, 1.455, .03)], .007, 2, 4, True), wrap([a], (.36, 1.59, .03), X, .007, 3, .07, 8), lantern(1.35).move(.36, 1.45, .03)]; return {"": join(o), "col": [hull(p.V, 24)]}


@model("st_rain_catcher", "struct", lod=.4, ao=.45)
def _():
    P = [pole([(sx * .60, -.03, sz * .58), (sx * .555, .5, sz * .54), (sx * .53, 1.12 + j(.05), sz * .52)], .033, .027, 3, 7) for sx in (-1, 1) for sz in (-1, 1)]; o = list(P); T = [np.array([sx * .54, 1.0 + .03 * sx, sz * .525]) for sx in (-1, 1) for sz in (-1, 1)]
    for a, b in ((0, 1), (2, 3), (0, 2), (1, 3)): d = T[b] - T[a]; y = .24 if a + b in (1, 5) else .30; q = [T[a] * [1.075, 0, 1.075] + [0, y, 0] - d * .10, T[b] * [1.075, 0, 1.075] + [0, y, 0] + d * .10]; r = pole(q, .022, n=1, sides=6); o.append(r); o += [cross([P[i], r], (T[i] * [1.07, 0, 1.07] + [0, y, 0]), d, Y, .007, 2, .09, 8) for i in (a, b)] if not far() else []
    n = 13; u, v = np.meshgrid(np.linspace(0, 1, n), np.linspace(1, 0, n)); G = ((T[0] * (1 - u[..., None]) + T[2] * u[..., None]) * (1 - v[..., None]) + (T[1] * (1 - u[..., None]) + T[3] * u[..., None]) * v[..., None]); r = np.hypot(u - .5, v - .5); G[..., 1] -= .3 * (1 - smooth(0, .6, r)); G[..., [0, 2]] *= .97; fx = np.zeros((n, n), bool); fx[0, 0] = fx[0, -1] = fx[-1, 0] = fx[-1, -1] = True
    G = drape(G, fx, slack=1.03, steps=140); G = G[::2, ::2] if far() else G; c = sheet(G, CLOTH, leaf=True); e = np.concatenate([G[0], G[1:, -1], G[-1, -2::-1], G[-2:0:-1, 0]]); c.W[:] = .10; o.append(c); o.append(rope(np.concatenate([e, e[:1]]), .009, len(e), 4, True))
    o += [wrap([p], t - [0, .0, 0], Y, .0085, 3, .1, 8, tail=(t[0], 0, t[2]), also=[t * [.93, 1, .93]]) for p, t in zip(P, T)]; m = G[len(G) // 2, len(G) // 2]
    o.append(lathe([(.060, m[1] + .03), (.068, m[1] - .015), (.045, m[1] - .05), (.0, m[1] - .052)][::-1], 9, HUSK, 60)); o.append(rope([(0, m[1] - .04, 0), (0, m[1] - .14, 0)], .012, 1, 5))
    bk = lathe([(0, .02), (.17, .02), (.20, .10), (.215, .29), (.20, .29), (.185, .22), (0, .22)], 12, [PLANK, PLANK, PLANK, PLANK, PLANK, GLASS], 40); bk.tint((.45, 1, 1), GLASS); o += [bk, wrap([bk], (0, .08, 0), Y, .009, 2, 1, 14), wrap([bk], (0, .23, 0), Y, .009, 2, 1, 14)]
    return {"": join(o), "col": [hull(p.V, 16) for p in P] + [crate((-.2, 0, -.2), (.2, .29, .2)), hull(G.reshape(-1, 3), 30)]}


@model("st_ballista", "struct", lod=.4, ao=.35)
def _():
    o = [plank((s * .13, .035, -.56), (s * .13, .035, .56), .17, .07).tint(.85) for s in (-1, 1)] + [plank((-.55, .095, s * .13), (.55, .095, s * .13), .16, .055).tint(.95) for s in (-1, 1)]; o += [nail((a * .13, .124, b * .13), Y, .016) for a in (-1, 1) for b in (-1, 1)] if not far() else []
    leg = [pole([(np.sin(a) * .47, .08, np.cos(a) * .47), (np.sin(a) * .09, .40, np.cos(a) * .09)], .036, .030, 1, 7) for a in (np.arange(4) + .5) * np.pi / 2]; col = pole([(0, .05, 0), (0, .44, 0)], .085, .08, 1, 10); o += leg + [col, wrap(leg + [col], (0, .365, 0), Y, .013, 4, .3, 14, tail=(1, 0, 1)), lathe([(.13, .425), (.145, .435), (.145, .455), (.11, .465)], 12, IRON, 40, ends=(1, 1), cap=IRON)]
    YW = [lathe([(.125, 0), (.135, .008), (.135, .03), (.10, .038)], 12, RUST, 40, ends=(0, 1), cap=RUST)] + [plank((s * .105, .02, 0), (s * .10, .31, 0), .13, .045, up=X * s).tint(.9) for s in (-1, 1)] + [slab([(-.05, .10), (.05, .10), (.05, .28), (0, .31), (-.05, .28)], .012, .003, IRON).rot(0, 90 * s).move(s * .132, 0, 0) for s in (-1, 1)] + [sweep([(-.165, .25, 0), (.165, .25, 0)], circle(.021, 8), IRON, IRON, Y, 1, 0, .005)]
    # the piece that tilts, about the pin: stock, bone-backed bow, string, winch
    st = plank((0, .025, -.66), (0, .025, .56), .125, .085, n=1).tint(.95); PT = [st] + [plank((s * .045, .083, -.40), (s * .045, .083, .56), .03, .035).tint(1) for s in (-1, 1)]
    for s in (-1, 1):
        arm = tooth([(s * .03, .02, .46), (s * .30, .03, .50), (s * .58, .035, .43), (s * .78, .05, .27)], .050, sides=8, flat=.7, n=7); arm.V[:] = arm.V; w = sweep(bez([(s * .02, .02, .505), (s * .27, .03, .545), (s * .46, .035, .515)], seg(4) + 1), oblong(.034, .06, .008), PLANK, END, Y, [1, .95, .85, .75, .6][:seg(4) + 1], bevel=0); PT += [arm, w, wrap([arm, w], (s * .16, .025, .50), X, .0095, 4, .12, 9), wrap([arm, w], (s * .36, .03, .50), X, .0085, 3, .12, 9), wrap([arm], (s * .735, .048, .31), (s, 0, -1), .007, 3, .08, 7)]
        PT.append(rope([(s * .745, .055, .30), (s * .37, .085, -.02), (0, .092, -.30)], .0085, 3, 5, True))
    PT += [cross([st, PT[3]], (0, .025, .49), X, Z, .012, 3, .2, 12), plank((0, .10, -.335), (0, .10, -.27), .085, .035).tint(.7)]
    ax = sweep([(-.20, .035, -.56), (.20, .035, -.56)], circle(.030, 8), DRIFT, END, Y, 1, 0, .006); PT += [ax, wrap([ax], (.0, .035, -.56), X, .010, 6 if not far() else 3, .1, 10), rope([(0, .07, -.55), (0, .10, -.34)], .008, 1, 4, True)] + [plank((s * .085, .03, -.62), (s * .085, .03, -.50), .10, .035, up=X * s).tint(.8) for s in (-1, 1)]
    PT += [pole([(s * .205, .035 - np.cos(a) * .14, -.56 - np.sin(a) * .14), (s * .205, .035 + np.cos(a) * .14, -.56 + np.sin(a) * .14)], .013, n=1, sides=6) for s in (-1, 1) for a in (.4, 1.97)]; PT += [pole([(s * .05, .0, -.62), (s * .13, -.06, -.82)], .019, .016, 1, 7) for s in (-1, 1)]
    PT += [slab([(-.075, -.10), (.075, -.10), (.075, .10), (-.075, .10)], .010, .003, RUST).rot(-90).move(0, -.022, .0), slab([(-.05, -.02), (.05, -.02), (.03, .055), (-.03, .055)], .012, .003, IRON).move(0, .10, .53)]
    return {"": join(o), "yaw": (join(YW), (0, .46, 0)), "yaw/pitch": (join(PT), (0, .25, 0)), "col": [crate((-.55, 0, -.55), (.55, .12, .55)), crate((-.13, 0, -.13), (.13, .72, .13))]}


@model("st_idol", "struct", lod=.3, ao=.7)
def _():
    q, b, t, R = sdf.ell, sdf.box, sdf.tube, sdf.rot; S = sdf.Sculpt([-.95, -.12, -.85], [.95, 2.85, 1.0], .023)
    for s, k in ((b((0, .10, 0), (.74, .22, .64), r=.08), 0), (b((0, .95, -.04), (.45, .70, .38), r=.16), .06), (b((0, 1.92, -.02), (.52, .44, .40), r=.17), .05)): S.add(s, k) # plinth, belly, head
    S.add(b((0, 2.17, .36), (.50, .085, .17), R(10), .05), .02).add(b((0, 1.70, .40), (.34, .20, .20), r=.10), .04).add(q((.56, 1.96, -.02), (.13, .24, .17)), .02, True).sub(q((.61, 1.96, .05), (.06, .14, .09)), .02, True) # brow, muzzle, ears
    S.sub(q((.235, 1.995, .45), (.155, .115, .17)), .015, True).add(q((.235, 1.985, .33), (.095, .085, .07)), .01, True).sub(b((0, 1.625, .60), (.27, .045, .11), r=.03), .01).sub(q((.085, 1.80, .61), (.05, .036, .06)), .015, True).sub(q((0, 1.10, .40), (.27, .31, .38)), .03) # eyes, mouth, and the hollow
    for x in (-.17, -.06, .06, .17): S.add(b((x, 1.635, .53), (.036, .06, .03), r=.012), .005)
    S.add(t([(.47, 1.45, .0), (.66, 1.10, .10), (.52, .76, .36), (.27, .66, .47)], [.13, .12, .11, .105]), .03, True).add(b((.21, .68, .49), (.135, .085, .10), R(0, -25), .04), .03, True); [S.sub(b((.13 + i * .075, .67, .60), (.011, .10, .05), r=.006), .005, True) for i in range(3)] # arms that cradle it
    a = np.linspace(-.5, 3.62 * np.pi, 60); ry = np.interp(a, [-.5, 3.62 * np.pi], [.16, 2.30]); rr = .74 - .07 * smooth(.3, 1.6, ry); sn = np.stack([np.sin(a) * rr, ry, np.cos(a) * rr * .92 - .04], 1); keep = ~((np.cos(a) > .30) & (ry > .5)); k = np.arange(60)
    for r in np.split(k, np.where(np.diff(keep.astype(int)) != 0)[0] + 1): # the serpent climbs round the back, ringed like a worm, and never crosses the face
        if keep[r[0]] and len(r) > 1: S.add(t(sn[r], np.interp(r, [0, 59], [.155, .11])), .02); [S.sub(t([sn[i] * 1.0 + [0, .14, 0], sn[i] * [1.19, 1, 1.19], sn[i] - [0, .14, 0]], .014), .012) for i in r[1:-1:2]]
    S.add(t([(-.50, 2.30, -.30), (-.36, 2.42, -.02), (-.10, 2.445, .24)], [.12, .13, .125]), .03).add(b((.0, 2.40, .47), (.20, .095, .24), R(14, 8), .05), .03).sub(b((0, 2.345, .68), (.21, .016, .17), R(14, 8), .006), .006); [S.sub(q((x, 2.49, .55), (.045, .045, .06)), .008) for x in (-.12, .145)] # its head rests on the ape's crown
    V, F = S.mesh(); V = V + (fbm(V * 2.6, 1, 3)[:, None] * .022 - np.maximum(0, fbm(V * 4 + 9, 1, 3) - .28)[:, None] * .05) * unit(V - [0, 1.3, 0]); m = settle(V, F, 2600, ROCK, 40, .5); c = m.V[m.F].mean(1); up = unit(np.cross(m.V[m.F[:, 1]] - m.V[m.F[:, 0]], m.V[m.F[:, 2]] - m.V[m.F[:, 0]]))[:, 1]
    m.L[(up > .45 + .35 * fbm(c * 1.5, 1, 2)) | (c[:, 1] < .16 + .16 * fbm(c * 2 + 5, 1, 2))] = MOSS; dark = lambda V: 1 - .72 * ((np.abs(V[:, 0]) < .26) & (np.abs(V[:, 1] - 1.1) < .32) & (V[:, 2] < .30) & (V[:, 2] > -.1)) - .5 * ((np.abs(np.abs(V[:, 0]) - .235) < .14) & (np.abs(V[:, 1] - 1.99) < .10) & (V[:, 2] > .18) & (V[:, 2] < .42)); m.tint(dark); o = [m]
    if not far(): o += [stone((.052, .046, .03), 24).dye("#F2B84B").move(s * .235, 1.985, .405) for s in (-1, 1)] + [rope([(.45 * np.sin(a), 1.475 + .05 * np.cos(2 * a), .37 * np.cos(a) + .07) for a in np.linspace(-1.5, 1.5, 12)], .024, 11, 5)] + [tooth([(.45 * np.sin(a), 1.465 + .05 * np.cos(2 * a), .38 * np.cos(a) + .10), (.46 * np.sin(a), 1.37, .40 * np.cos(a) + .12), (.45 * np.sin(a), 1.26, .39 * np.cos(a) + .12)], .030, n=2) for a in (-1.0, -.65, .65, 1.0)]
    return {"": join(o), "col": [crate((-.72, 0, -.62), (.72, .32, .62)), crate((-.62, .3, -.5), (.62, 2.45, .30)), crate((-.55, .3, .2), (.55, .8, .56)), crate((-.45, 1.5, .2), (.45, 2.45, .55))]}
