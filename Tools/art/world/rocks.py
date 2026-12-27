"""Stone, wrack and reef: boulders, cliffs, sea stacks, the piles you gather from, coral and shells."""
from kit import *
from plants import aim, arch


def facing(m): return unit(np.cross(m.V[m.F[:, 1]] - m.V[m.F[:, 0]], m.V[m.F[:, 2]] - m.V[m.F[:, 0]]))
def mossy(m, need=.62, ragged=.45, low=-9.0):
    """Moss settles on ledges that face the sky."""
    c = m.V[m.F].mean(1); m.L[(facing(m)[:, 1] > need + ragged * fbm(c * 1.3 + 3, 1, 2)) & (c[:, 1] > low)] = MOSS; return m
def weather(m, lo=.70, f=.55, warm=.06):
    """Slow changes of tone, so that a tiling texture does not show its tile."""
    def c(V): a = np.clip(.5 + .9 * fbm(V * f + 7, 1, 3), 0, 1); b = fbm(V * f * .6 + 40, 1, 2) * warm; return (lo + (1 - lo) * a)[:, None] * np.stack([1 - .03 + b * .4, 1 - .02 - np.abs(b) * .3, 1 - .01 - b * .5], 1).clip(0, 1)
    return m.tint(c)
def phys(m, tris=140): v, f, _ = decimate(m.V, m.F, min(tris, len(m.F) - 4)); return M(v, f, boxmap(v, f), ROCK)
def rubble(n, r, s0, s1, t=28): return [stone((s * 1.15, s * .8, s), t).rot(j(25), rnd(0, 360), j(25)).move(np.sin(a) * q, s * .35, np.cos(a) * q) for i in range(seg(n)) for a, q, s in [(i * 2.4 + j(.4), r * rnd(.92, 1.12), rnd(s0, s1))]]


def _boulder(size, tris, cuts, tilt, moss, bits):
    m = weather(mossy(stone(size, tris, cuts, chip=.09, flat=.42, soft=.3).rot(*tilt).move(0, size[1] * .44, 0), moss), .72, .8); return {"": join(m, [weather(q, .7, 1) for q in rubble(bits, max(size[0], size[2]) * .98, .09, .19)]), "col": phys(m, 60)}
@model("boulder_a", "rock", lod=.3, ao=.7)
def _(): return _boulder((.92, .86, .80), 380, 15, (5, 20, -7), .72, 5)
@model("boulder_b", "rock", lod=.3, ao=.7)
def _(): return _boulder((1.08, .70, .82), 380, 13, (-6, 80, 6), .60, 4)
@model("boulder_c", "rock", lod=.3, ao=.7)
def _():
    a = _boulder((.84, .98, .76), 340, 17, (3, 0, 9), .80, 4); b = weather(mossy(stone((.46, .40, .42), 130, 11, chip=.08, flat=.3).rot(8, 60, -8).move(.80, .17, .42), .7), .72, .8); return {"": a[""] + b, "col": [a["col"], phys(b, 24)]}


@model("stone_pile", "rock", lod=.4, ao=.3)
def _():
    P = [(.0, .085, .0, .15), (.24, .07, .08, .125), (-.23, .07, .10, .13), (.07, .07, .26, .115), (-.10, .07, -.24, .12), (.22, .06, -.18, .105), (.02, .235, .04, .115), (-.13, .20, .03, .10), (.34, .035, .27, .07), (-.36, .035, -.12, .07)]
    return join([weather(stone((r * 1.12, r * .82, r), 60, 11, chip=.04).rot(j(18), rnd(0, 360), j(18)), .68, 2).move(x, y, z) for x, y, z, r in P])


@model("rock_flat", "rock", lod=.35, ao=.6)
def _(): m = weather(mossy(stone((1.42, .46, 1.18), 300, 12, chip=.06, flat=.3, round_=22).bend(lambda V: V * [1, np.where(V[:, 1:2] > 0, .72, 1).mean() if False else 1, 1] - [0, 0, 0]).move(0, .02, 0), .80, .5), .70, .8); m.V[:, 1] = np.where(m.V[:, 1] > .24, .24 + (m.V[:, 1] - .24) * .25, m.V[:, 1]); return {"": m, "col": phys(m, 60)}


# ---------------------------------------------------------------- cliffs

def _cliff(W, H, lean, tris=1150):
    """Courses of split stone, each stepped back a little: ledges to hang from, a wet dark foot, a grassy lip."""
    S = sdf.Sculpt([-W / 2 - .9, -.5, -3.2], [W / 2 + .9, H + 1.2, 2.8], .165); y = -.4
    while y < H:
        t = rnd(.75, 1.7); x = -W / 2 - .5 - rnd(0, .8); base = 1.25 - lean * y + j(.16)
        while x < W / 2 + .3: w = rnd(1.3, 3.1); edge = .55 * (abs(x + w / 2) / (W / 2)) ** 3; hh = t * (1 if y + t < H else rnd(.35, 1)); d = base + rnd(-.42, .50) - edge; S.add(sdf.box((x + w / 2, y + hh / 2, d - 2.0), (w / 2 + .02, hh / 2 + .06, 2.0), rot(j(5), j(12), j(4)), .11), .06); x += w
        y += t
    for _ in range(4): x, a = rnd(-W * .4, W * .4), j(.5); S.sub(sdf.tube([(x, -.5, 1.5 + j(.3)), (x + a, H * .5, 1.2 - lean * H * .5), (x + a * .4, H + 1, 1.2 - lean * H)], [.24, .16, .30]), .10)
    V, F = S.mesh(); from_n = np.zeros_like(V); V = V + unit(V - [0, H / 2, -6]) * (fbm(V * .9, 1, 3) * .16 + fbm(V * 2.6 + 9, 1, 2) * .05)[:, None]; dip = pick(-1, 1) * rnd(.07, .12); V[:, 1] += dip * V[:, 0] + .05 * V[:, 2] * np.sin(V[:, 0] * .5); m = scramble(settle(V, F, tris, ROCK, 36, .3)); m = weather(mossy(m, .70, .5, 2.6), .55, .34, .10).tint((.93, .97, 1)); wet = lambda V: (1 - .42 * smooth(2.7, 1.5, V[:, 1] + .35 * fbm(V * .8, 1, 2)))[:, None] * np.array([1, 1.0, .97]); return m.tint(wet)
def _cliffmodel(W, H, lean): m = _cliff(W, H, lean); return {"": m, "col": phys(m, 220)}
@model("cliff_a", "bigrock", lod=.28, ao=1.6, ground=None, k=.45)
def _(): return _cliffmodel(8.0, 8.6, .10)
@model("cliff_b", "bigrock", lod=.28, ao=1.6, ground=None, k=.45)
def _(): return _cliffmodel(7.6, 10.0, .13)
@model("cliff_c", "bigrock", lod=.28, ao=1.6, ground=None, k=.45)
def _(): return _cliffmodel(8.6, 6.8, .07)


@model("rock_arch", "bigrock", lod=.28, ao=1.8, k=.45)
def _():
    S = sdf.Sculpt([-5.6, -1.2, -2.8], [5.6, 9.6, 2.8], .19)
    for i, a in enumerate(np.linspace(-.12, np.pi + .12, 15)): # blocks leaning on each other round a sea-worn hole
        w = 1.35 + .55 * abs(np.cos(a)) ** 2 + j(.18); c = (np.cos(a) * 3.55 + j(.12), np.sin(a) * 6.1 + .4, j(.22)); S.add(sdf.box(c, (rnd(1.05, 1.4), rnd(.75, 1.0), w), rot(j(8), j(14), np.degrees(a) + j(10)), .16), .12)
    for s in (-1, 1): S.add(sdf.box((s * 3.7, -.2, 0), (1.75, 1.4, 1.9), rot(j(5), j(20), j(5)), .25), .3)
    S.add(sdf.box((-.6, 7.75, 0), (1.6, .55, 1.25), rot(0, 12, -5), .15), .1).sub(sdf.ell((.1, 2.6, 0), (2.15, 3.7, 5)), .35); V, F = S.mesh(); V = V + unit(V - [0, 3, 0]) * (fbm(V * .8, 1, 3) * .20 + fbm(V * 2.2 + 9, 1, 2) * .06)[:, None]; m = weather(mossy(scramble(settle(V, F, 1250, ROCK, 36, .3)), .70, .5, 2.4), .55, .28).tint((.93, .97, 1))
    return {"": m.tint(lambda V: (1 - .35 * smooth(1.8, .6, V[:, 1]))[:, None] * np.ones(3)), "col": phys(m, 260)}


@model("rock_stack", "bigrock", lod=.35, ao=1.6, k=.6)
def _():
    """A spire of basalt columns, snapped off at every height: something to climb, and a mark to steer by."""
    o = []; R = .74; sp = R * 1.60; c = []
    for q in range(-3, 4):
        for r in range(-3, 4):
            x, z = sp * (q + r / 2), sp * .866 * r; d = np.hypot(x, z)
            if d < sp * 2.75: c.append((d, x, z))
    lean = lambda x, y, z: (x * (1 - .032 * y) + .05 * y + .12 * np.sin(y * .35), z * (1 - .032 * y) - .035 * y)
    for i, (d, x, z) in enumerate(sorted(c)):
        h = max(.9, 14.0 * np.exp(-(d / 2.15) ** 1.35) * rnd(.80, 1.12) + (.8 if d < 2.6 else 0)) if d > .1 else 14.0; n = max(1, int(h / 3.6)); ys = np.linspace(-1.6, h, n + 1); P = np.array([[lean(x, y, z)[0], y, lean(x, y, z)[1]] for y in ys]); a0 = j(.12); an = a0 + np.arange(6) * np.pi / 3 + State.rng.uniform(-.07, .07, 6); rad = R * State.rng.uniform(.96, 1.06, 6); sec = np.stack([np.cos(an) * rad, np.sin(an) * rad], 1); m = sweep(P, sec, ROCK, ROCK, X, 1 - .030 * np.maximum(ys, 0), 0, 0 if far() else .07, (0, 1), 28); t = m.V[:, 1] > h - .2; m.V[t, 1] += (m.V[t, 0] - P[-1, 0]) * j(.45) + (m.V[t, 2] - P[-1, 2]) * j(.45); m.tint(rnd(.72, 1.0)); o.append(m)
        if not far() and i % 3 == 1: k = rnd(.4, .8); y = h * k; p = lean(x, y, z); o.append(stone((.34, .16, .30), 26).rot(j(20), rnd(0, 360), j(20)).move(p[0] + np.sign(x) * R * .6, y, p[1] + np.sign(z) * R * .6))
    for i in range(seg(9)): a = i * 2.4; s = rnd(.45, .8); o.append(stone((s * 1.2, s * .8, s), 44).rot(j(20), rnd(0, 360), j(20)).move(np.sin(a) * 3.9, .05, np.cos(a) * 3.9))
    m = join(o).dye("#54545A"); m = weather(mossy(m, .93, .12, 1.0), .66, .25, .03); m.tint(lambda V: (1 - .40 * smooth(1.6, .5, V[:, 1]))[:, None] * np.ones(3)); return {"": m, "col": [hull(p.V, 20) for p in o[:len(c)]]}


# ---------------------------------------------------------------- what you gather from

@model("obsidian_vein", "pile", lod=.4, ao=.4)
def _():
    o = [weather(stone((.74, .36, .62), 150, 13, chip=.10, flat=.4).dye("#4B4A50"), .7, 1).move(0, .10, 0), stone((.36, .26, .34), 60).dye("#4B4A50").move(-.44, .10, .36), stone((.30, .22, .28), 50).dye("#55534F").move(.50, .06, -.34)]
    for x, z, h, r, tx, tz in ((0, 0, 1.18, .17, 4, -6), (.20, .12, .92, .14, 14, -20), (-.22, .05, .98, .145, -4, 17), (.05, -.24, .84, .135, -22, -3), (-.08, .30, .70, .125, 25, 8), (.38, -.10, .62, .11, -8, -34), (-.42, -.16, .60, .115, -14, 36), (-.36, .30, .40, .09, 28, 28), (.30, .38, .38, .085, 33, -24)): # knapped blades thrust up through the rock
        n = 6; an = np.arange(n) * 2 * np.pi / n + State.rng.uniform(-.28, .28, n); sec = np.stack([np.cos(an), np.sin(an) * .78], 1) * r * State.rng.uniform(.85, 1.1, n)[:, None]; m = sweep([(0, -.1, 0), (j(.02), h * .45, j(.02)), (j(.03), h * .78, j(.03)), (j(.05), h, j(.05))][:: 1], sec, GLASS, GLASS, Z, [1.0, .94, .66, .05], ends=(0, 1), crease=14); m.V[:-n] += State.rng.uniform(-.012, .012, m.V[:-n].shape); o.append(m.rot(tx, 0, tz).move(x, .08, z))
    for i in range(seg(7)): a = i * 2.4; s = rnd(.035, .07); o.append(stone((s * 1.5, s * .5, s), 14, 7, GLASS, crease=14, round_=40, soft=0).rot(j(30), rnd(0, 360), j(30)).move(np.sin(a) * .82, .03, np.cos(a) * .74))
    return {"": join(o), "col": hull(np.concatenate([p.V for p in o[:5]]), 40)}


def cog(r, t, n=10, skin=IRON): a = np.arange(n * 4) * 2 * np.pi / (n * 4); q = np.where(np.isin(np.arange(n * 4) % 4, (0, 1)), r, r * .80); return slab(np.stack([np.cos(a) * q, np.sin(a) * q], 1), t, t * .15, skin)
def pipe(P, r, skin=RUST): return join([sweep(P, circle(r, seg(9, 5)), skin, skin, ends=(0, 0)), sweep(np.asarray(P)[::-1], circle(r * .84, seg(9, 5)), skin, skin, ends=(0, 0)).tint(.45), *[_ring(P[i], np.subtract(P[i], P[k]), r * 1.42, r * .84, r * .4, skin) for i, k in ((0, 1), (-1, -2))]])
def _ring(p, d, R, r, t, skin=IRON): return lathe([(r, -t / 2), (R * .96, -t / 2), (R, -t / 3), (R, t / 3), (R * .96, t / 2), (r, t / 2), (r, -t / 2)], 12, skin, 40).stand(p, d)


@model("scrap_heap", "pile", lod=.4, ao=.45)
def _():
    o = [ball(.70, 11, 4, RUST, .42).lump(.10, 2).tint(.45).move(0, .03, 0)]
    def plate(w, h, x, y, z, rx, ry, rz, skin=RUST, bite=True): c = .05; p = [(-w / 2, -h / 2 + c), (-w / 2 + c, -h / 2), (w * .1, -h / 2 + j(.03)), (w / 2, -h / 2), (w / 2, h * .1), (w / 2 - .12, h * .22), (w / 2 - .06, h / 2 - .10), (w * .2, h / 2), (-w * .1, h / 2 - .07), (-w / 2, h / 2)] if bite else [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]; m = slab(p, .022, .006, skin); m = m + [rivet((a, -h / 2 + .06, .012), Z, .019, skin) for a in np.linspace(-w / 2 + .09, w / 2 - .09, 4)] if not far() else m; m.V[:, 2] += .10 * (m.V[:, 0] / w) ** 2 + .03 * np.sin(m.V[:, 1] * 7); return m.rot(rx, ry, rz).move(x, y, z).tint(aged(.72))
    o += [plate(1.02, .66, .10, .50, -.12, -52, 18, 8), plate(.80, .62, -.36, .33, .26, -38, -55, -14), plate(.72, .5, .46, .28, .30, -34, 58, 10), plate(.62, .48, -.10, .22, .60, -24, 8, 4), plate(.6, .4, -.62, .20, -.32, -30, -120, 6, IRON), plate(.66, .42, .30, .24, -.62, -30, 160, 4)]
    o += [pipe([(-.55, .10, .55), (-.05, .52, .10), (.34, .92, -.24)], .062).tint(.9), cog(.23, .055, 9, RUST).tint((.7, .72, .8)).rot(-58, 24, 0).move(.36, .55, .28), _ring((-.34, .60, -.02), (-.4, .75, .5), .17, .105, .045, IRON)] + [stone((.03, .02, .03), 10).move(0, 9, 0)][:0]
    b = sweep([(-.80, .06, -.12), (-.2, .44, -.30), (.62, .72, -.38)], [(-.07, -.05), (.07, -.05), (.07, -.036), (.010, -.036), (.010, .036), (.07, .036), (.07, .05), (-.07, .05), (-.07, .036), (-.010, .036), (-.010, -.036), (-.07, -.036)], RUST, RUST, UP_, 1, crease=30); o.append(b) # a deck beam
    o.append(rope([(.62, .05, .55), (.40, .33, .46), (.18, .50, .40), (.0, .42, .52), (-.12, .20, .72), (.05, .03, .86), (.30, .02, .90)], .019, 14, 5)); o += [stone((s, s * .6, s), 16, skin=RUST).tint(.8).move(np.sin(a) * .92, .03, np.cos(a) * .92) for a, s in ((.4, .08), (2.1, .06), (3.6, .09), (5.0, .07))]
    return {"": join(o), "col": hull(join(o).V, 40)}


UP_ = Y
def limb(P, r0, r1, n=6, sides=8, twigs=0, skin=DRIFT):
    """Driftwood: a wandering trunk with broken stubs where branches were."""
    m = log(P, r0, r1, n, sides, skin, DRIFT if skin == DRIFT else END, .10, .22); q = bez(P, 30); o = [m]
    for i in range(twigs if not far() else twigs // 2): t = rnd(.2, .9); p = q[int(t * 29)]; T = unit(q[min(int(t * 29) + 1, 29)] - q[max(int(t * 29) - 1, 0)]); d = unit(np.cross(T, j(1, 3)) + T * .5); r = (r0 + (r1 - r0) * t); L = r * rnd(2.0, 4.2); o.append(splinter(sweep([p, p + d * L * .6, p + d * L + [0, L * .15, 0]], circle(r * .46, seg(6, 4), .1), skin, END, UP_, [1.2, .85, .55]), d, L * .25))
    return join(o)


@model("driftwood_pile", "pile", lod=.4, ao=.35)
def _():
    o = [limb([(-.82, .07, .20), (-.1, .10, .10), (.78, .06, .26)], .078, .055, 4, 8, 2), limb([(-.60, .08, -.36), (.0, .11, -.22), (.70, .07, -.34)], .070, .050, 4, 8, 1), limb([(-.42, .05, .62), (.02, .22, .02), (.30, .32, -.55)], .060, .038, 4, 7, 2), limb([(.52, .05, .56), (.10, .27, .05), (-.44, .40, -.44)], .055, .034, 4, 7, 2), limb([(-.75, .22, -.02), (-.1, .33, .04), (.62, .26, .06)], .048, .030, 4, 6, 1), limb([(-.10, .06, .74), (.10, .42, .10), (.14, .52, -.22)], .040, .022, 3, 6, 1)]
    for i, m in enumerate(o): m.tint(aged(.78))
    o += [plank((.10, .055, .50), (.80, .08, .02), .13, .03, skin=DRIFT, n=1).tint(.85), *[leaf(arch((x, y, z), a, 20, .5, 2.2, 4), [.03, .04, .03, .02, .004], .2, skin=HUSK, wind=(0, .2), mid=False) for x, y, z, a in ((-.2, .30, .1, 200), (.2, .34, -.1, 60), (.4, .16, .3, 120))]]; return join(o)


@model("driftwood_log", "pile", lod=.35, ao=.4)
def _():
    m = limb([(-1.42, .15, .02), (-.6, .16, -.06), (.35, .17, .03), (1.48, .20, -.03)], .205, .135, 8, 11, 3); roots = [sweep([(-1.30, .16, 0), np.array([-1.52, .16, 0]) + aim(0, 0) * 0 + np.array([-.02, np.sin(a) * .20, np.cos(a) * .20]), np.array([-1.62, .16, 0]) + np.array([-.10, np.sin(a) * .34 + .02, np.cos(a) * .34])], circle(.10, seg(7, 4), .14), DRIFT, DRIFT, X, [1.25, .85, .34]) for a in (.35, 1.45, 2.5, 3.5, 5.6)]
    o = join(m, roots); o.V[:, 1] = np.maximum(o.V[:, 1], -.10); o.tint(lambda V: (.80 + .20 * smooth(0, .22, V[:, 1]))[:, None] * np.ones(3)); return {"": o, "col": [hull(m.V[(m.V[:, 0] > a - .02) & (m.V[:, 0] < b + .02)] if (lambda s: s.sum() > 8)((m.V[:, 0] > a - .02) & (m.V[:, 0] < b + .02)) else m.V, 24) for a, b in ((-1.6, -.2), (-.6, .8), (.2, 1.6))]}


def ribs(n, L, r, gap, k=1.0): return [tooth([(s * .03, .0, i * gap), (s * L * .62, .10 * L, i * gap + .02), (s * L * .92, -.38 * L, i * gap + .05), (s * L * .62, -.95 * L, i * gap + .10)], r, n=6, sides=6, flat=.62) for i in range(n) for s in (-1, 1)]


def fishskull(L=.44):
    """The skull of something with too many teeth."""
    S = sculpt([-.5 * L, -.45 * L, -.55 * L], [.5 * L, .5 * L, .75 * L], L / 42, (sdf.ell((0, .10 * L, -.12 * L), (.30 * L, .26 * L, .40 * L)), 0), (sdf.box((0, .02 * L, .34 * L), (.17 * L, .11 * L, .32 * L), rot(9), .06 * L), .10 * L), (sdf.ell((.21 * L, .16 * L, .10 * L), (.10 * L, .09 * L, .12 * L)), .02 * L, -1), (sdf.ell((-.21 * L, .16 * L, .10 * L), (.10 * L, .09 * L, .12 * L)), .02 * L, -1), (sdf.ell((0, -.16 * L, .1 * L), (.13 * L, .12 * L, .5 * L)), .04 * L, -1), (sdf.ell((0, .30 * L, -.35 * L), (.03 * L, .16 * L, .22 * L)), .05 * L))
    return join(clay(S, 230, BONE), [tooth([(s * .13 * L, -.05 * L, z * L), (s * .145 * L, -.16 * L, (z + .01) * L), (s * .12 * L, -(.21 + .06 * (i % 2)) * L, (z + .04) * L)], .026 * L, sides=5, n=2) for s in (-1, 1) for i, z in enumerate((.12, .22, .32, .42, .52, .60))] if not far() else None)


@model("bone_pile", "pile", lod=.4, ao=.35)
def _():
    o = [bone((-.62, .06, .22), (.12, .10, .42), .036, 120), bone((.62, .06, .12), (.06, .20, -.38), .038, 120), bone((-.40, .07, -.48), (.34, .24, -.02), .034, 110), bone((-.10, .06, .66), (.50, .13, .36), .026, 90), bone((-.55, .20, -.10), (.02, .32, .20), .024, 80), fishskull(.50).rot(-6, 35, 5).move(.06, .32, .16)]
    o += [tooth([(x, -.05, z), (x + dx * .5, h * .75, z + dz * .4), (x + dx, h, z + dz), (x + dx * 1.9, h * .92, z + dz * 1.7)], .034, n=6, sides=6, flat=.6) for x, z, dx, dz, h in ((-.50, -.22, .22, .06, .60), (-.34, -.40, .22, .10, .66), (-.12, -.52, .18, .12, .58), (.58, -.26, -.18, .10, .52), (.68, .02, -.20, .04, .44))]
    for i in range(seg(6)): a = 1 + i * 1.05; o.append(join(lathe([(.030, -.028), (.046, -.022), (.036, 0), (.046, .022), (.030, .028)], 7, BONE, 60, ends=(1, 1), cap=BONE), [tooth([(0, 0, 0), (np.cos(b) * .06, 0, np.sin(b) * .06), (np.cos(b) * .11, .02, np.sin(b) * .11)], .016, sides=4, n=2) for b in (.5, 2.6, 4.7)]).size(1.25).rot(rnd(50, 90), rnd(0, 360), j(20)).move(np.sin(a) * .72, .05, np.cos(a) * .62))
    return join(o).tint(lambda V: (.62 + .38 * smooth(-.02, .22, V[:, 1]))[:, None] * np.array([1, .97, .9]))


# ---------------------------------------------------------------- reef and beach

@model("coral_a", "reef", lod=.35, ao=.3)
def _(): # staghorn thicket
    o = [stone((.30, .12, .26), 40).dye("#8C7F7A").tint(.8)]
    def grow(p, d, r, L, n): # each branch splits into two, thinner and more upright
        q = p + d * L; o.append(sweep([p, p + d * L * .55 + j(.012, 3), q], circle(r, seg(6, 4)), BONE, BONE, X, [1.05, .90, .80 if n else .42], ends=(0, 1), crease=80))
        if n: [grow(p + d * L * rnd(.55, .98), unit(d + j(.75, 3) + [0, .28, 0]), r * .78, L * rnd(.62, .88), n - 1) for _ in range(2)]
    for i in range(8): grow(aim(i * 47, 0) * rnd(.05, .17) + [0, .04, 0], aim(i * 47 + j(20), rnd(40, 80)), .031, rnd(.18, .26), 2)
    m = join(o[1:]).dye("#F08A6A").tint(lambda V: np.clip(np.stack([.62 + .8 * V[:, 1], .42 + 1.25 * V[:, 1], .42 + 1.3 * V[:, 1]], 1), 0, 1)); return o[0] + m
@model("coral_b", "reef", lod=.35, ao=.3)
def _(): # brain coral, one big and two small
    def brain(r, tris, c): V, F = _sphere_up(); d = np.abs(np.sin(9.5 * fbm(V * 1.6 + r * 9, 1, 2) * np.pi)); q = V * (r * (1 + .05 * fbm(V * 1.2, 1, 2) - .055 * (1 - d) ** 2))[:, None] * [1, .78, .95]; m = settle(q, F, tris, BONE, 80, .9); k = BVH(q, F).nearest(m.V)[0]; m.dye(c); m.C *= (.60 + .40 * d[F[k]].mean(1) ** .5)[:, None]; w = np.stack([fbm(m.V * 3.4, 1, 1), fbm(m.V * 3.4 + 9, 1, 1)], 1) * 1.5; m.U = w[m.F]; return m
    return join(brain(.44, 620, "#B98AC6").move(0, .14, 0), brain(.24, 260, "#7FB7A6").move(.48, .06, .22), brain(.18, 180, "#D9A05C").move(-.36, .04, .40), rubble(4, .55, .05, .09))
def _sphere_up(): from kit import _sphere; return _sphere
@model("coral_c", "reef", lod=.35, ao=.35)
def _(): # table coral in tiers, and a sea fan
    o = [stone((.20, .10, .18), 30).dye("#8C7F7A")]
    for x, y, z, r, c in ((0, .34, 0, .48, "#5FB7A8"), (.26, .20, .24, .30, "#6CC2A0"), (-.28, .52, -.10, .30, "#58A9B0")):
        n = seg(14, 8); a = np.arange(n) * 2 * np.pi / n; e = r * (1 + .12 * np.sin(a * 5 + x * 9) + State.rng.uniform(-.07, .07, n)); m = slab(np.stack([np.cos(a) * e, np.sin(a) * e], 1), .035, .010, BONE).rot(-90); m.V[:, 1] += .28 * (np.hypot(m.V[:, 0], m.V[:, 2]) / r) ** 2 * r * .5; o += [m.dye(c).rot(j(6), 0, j(6)).move(x, y, z), sweep([(x * .3, .0, z * .3), (x * .8, y * .55, z * .8), (x, y + .01, z)], circle(.05, seg(7, 5), .1), BONE, BONE, X, [1.2, .75, 1.7], ends=(0, 0), crease=80).dye("#6E8F86")]
    f = [];
    def fan(p, a, L, r, n):
        q = p + np.array([np.sin(a), np.cos(a), 0]) * L; f.append(sweep([p, q], circle(r, 4), BONE, BONE, Z, [1, .75], ends=(0, 0), crease=80))
        if n: [fan(q, a + s * rnd(.26, .48), L * rnd(.74, .92), r * .74, n - 1) for s in (-1, 1)]
    fan(np.zeros(3), .05, .17, .016, 5 if not far() else 2); f = join(f).dye("#D0487C"); f.W = np.clip(f.V[:, 1] * .7, 0, 1) ** 1.5; f.V[:, 2] += .12 * f.V[:, 0] ** 2; o.append(f.rot(0, 24).move(-.34, .02, .34)); return join(o)


def spiral(L=.10, turns=4.2, r=.030, flare=2.1, skin=BONE, sides=6, per=7):
    """A coiled shell: a tube that grows as it winds down. Point up."""
    n = seg(int(turns * per), 8); t = np.linspace(0, 1, n + 1); a = t * turns * 2 * np.pi; g = np.exp((t - 1) * flare); c = np.stack([np.cos(a) * r * g * .95, L * (1 - g) / (1 - np.exp(-flare)), np.sin(a) * r * g * .95], 1); m = sweep(c, circle(r, seg(sides, 5)), skin, skin, Y, g * 1.02, ends=(1, 1), crease=75); return m
def scallop(r=.05): n = seg(13, 7); a = np.linspace(-1.25, 1.25, n); G = np.stack([np.stack([np.sin(a) * r * k * 1.05, .30 * r * np.sin(np.pi * k * .5) * (1.15 - .5 * k) + np.where(np.arange(n) % 2 == 0, .035, -.02) * r * k, r * (k * np.cos(a) * 1.1 - .55)], 1) for k in (.02, .35, .7, 1.0)]); return sheet(G[::-1], BONE, thick=r * .05, crease=50)


@model("shells_a", "reef", lod=.4, ao=.08)
def _(): return join(scallop(.075).dye("#E89A7C").rot(8, 30, 6).move(0, .012, .02), scallop(.055).dye("#E7C9B0").rot(170, 80, 0).move(.16, .022, -.06), spiral(.13, 4.4, .034).dye("#D9B48A").rot(78, 40, 0).move(-.17, .032, -.06), spiral(.075, 3.6, .024).dye("#C88FA8").rot(84, 200, 0).move(.07, .022, .17), spiral(.055, 3.2, .020).dye("#EADCC6").rot(80, 120, 0).move(-.09, .018, .17), lathe([(.050, .0), (.052, .006), (.030, .014), (0, .016)], 12, BONE, 60).tint(.95).rot(5, 0, 4).move(.10, .0, -.19), stone((.022, .013, .018), 16).move(.22, .008, .10))


@model("starfish", "reef", lod=.4, ao=.08)
def _():
    n = 5; k = seg(4, 2); a = np.arange(n * 2) * np.pi / n; S = [];
    for i in range(n): d = i * 2 * np.pi / n + j(.10); e = d + j(.35); P = [(0, .016, 0), (np.sin(d) * .055, .020, np.cos(d) * .055), (np.sin(d) * .10 + np.sin(e) * .0, .014, np.cos(d) * .10), (np.sin(d) * .10 + np.sin(e) * .055, .009, np.cos(d) * .10 + np.cos(e) * .055)]; S += [(sdf.tube(P, [.034, .028, .019, .008], flat=.62), .012)]
    m = clay(sculpt([-.19, -.02, -.19], [.19, .06, .19], .0052, *S), 330, BONE, 80, .9); m.V[:, 1] = np.maximum(m.V[:, 1], -.002); m.dye("#E0722F").tint(lambda V: (.62 + .38 * smooth(.004, .026, V[:, 1]))[:, None] * np.ones(3)); return join(m, [ball(.0045, 5, 3, BONE).dye("#F6D6A4").move(np.sin(i * 2 * np.pi / 5) * r, .031 - r * .10, np.cos(i * 2 * np.pi / 5) * r) for i in range(5) for r in (.035, .065, .095)] if not far() else None)
