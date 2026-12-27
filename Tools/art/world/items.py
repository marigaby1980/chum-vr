"""What you carry. Origin at the grip, +Y up the handle, +Z the cutting edge; loose things rest on +Y up round their centre.
Items are seen from 30 cm and at 6 cm in the pack: thick handles, big heads, one clear colour each. Their texture runs at twice the usual density."""
from kit import *
from plants import aim, arch, coconut as nut, _grapes, pinnate
from rocks import spiral, weather, cog, _ring
from raft import lantern

K = 2.0
def item(name, ao=.12, lod=.4): return model("item_" + name, "item", lod=lod, ao=ao, ground=None, k=K)
def mid(m): lo, hi = m.box(); return m.move(-(lo + hi) / 2)
def cord(on, c, n, turns=3, r=.0048, K_=10, **k): return wrap(on, c, n, r, turns, k.pop("reach", .2), K_, **k)
def haft(y0, y1, r, bow=.012, skin=DRIFT, r1=None, n=4, sides=8): """A handle: slightly crooked, thicker at the foot."""; return log([(j(.004), y0, -bow * .3), (0, y0 * .4 + y1 * .6 if False else (y0 + y1) / 2, bow), (j(.003), y1, 0)], r * 1.08, r1 or r * .94, n, sides, skin, END, .07, .28)
def grip(h, y, w, r=.0040, skin=ROPE): return wrap(h, (0, y, .008), Y, r, w, .1, 9, skin=skin, loose=True)


# ---------------------------------------------------------------- raw materials

@item("wood")
def _():
    a = np.array([-.62, -.2, .25, .7, 1.15, 1.6, 2.1, 2.6, 3.05, 3.5]) # a quarter split off a log: bark behind, pale split faces in front
    r = .068; sec = np.concatenate([[(np.cos(t) * r, np.sin(t) * r) for t in np.linspace(-.35, 2.4, 6)], [(-.030, .020), (-.012, -.022), (.030, -.020)]]); m = sweep([(-.15, 0, 0), (-.05, .004, .003), (.06, .002, -.002), (.15, 0, .002)], sec, BARK, END, Y, [1, .98, 1.02, .97], 0, .006, crease=44); f = m.F.reshape(-1, 3); nrm = np.cross(m.V[f[:, 1]] - m.V[f[:, 0]], m.V[f[:, 2]] - m.V[f[:, 0]]); c = m.V[f].mean(1); inner = (np.hypot(c[:, 1], c[:, 2]) < r * .90) & (m.L == BARK); m.L[inner] = PLANK; return mid(join(m, splinter(plank((-.10, -.028, -.026), (.05, -.026, -.030), .022, .008), X, .03)))


@item("palm_fiber")
def _():
    o = []
    for i in range(seg(24, 9)): a = i * 2.4; r = .024 * np.sqrt((i + .5) / 24); w = rnd(.8, 1.5); o.append(leaf(np.array([(-.155 + j(.022), np.cos(a) * r * 1.9 * w - .004, np.sin(a) * r * 2.3 * w), (-.07, np.cos(a) * r * 1.25, np.sin(a) * r * 1.25), (0, np.cos(a) * r * .8, np.sin(a) * r * .8), (.08, np.cos(a) * r * 1.3, np.sin(a) * r * 1.3), (.165 + j(.03), np.cos(a) * r * 2.3 * w - .010, np.sin(a) * r * 2.7 * w)]), [.012, .017, .015, .017, .005], .35, aim(0, 0) * np.sin(a) + Y * np.cos(a) + 1e-3, PLANK if i % 3 else LEAF, mid=False).tint(aged(.70) * ((1, 1, .8) if i % 3 else (1, .95, .55))))
    c = sweep([(-.10, 0, 0), (0, 0, 0), (.10, 0, 0)], circle(.022, 7), HUSK, HUSK, Y, [1.05, .85, 1.05]).tint((1, .9, .6)); return mid(join(o, c, wrap(c, (0, 0, 0), X, .0052, 4, .1, 10, tail=(0, 1, .4), skin=ROPE)))


@item("stone")
def _(): return weather(stone((.078, .062, .070), 150, 12, chip=.05, soft=.35), .75, 9)
@item("coconut")
def _(): m = nut((0, 0, 0), .066, "#7A5632"); return mid(join(m, [ball(.0075, 6, 3, HUSK).tint(.22).move(np.cos(a) * .017, .073, np.sin(a) * .017) for a in (0, 2.1, 4.2)], [leaf(np.array([(np.cos(a) * .012, .070, np.sin(a) * .012), (np.cos(a) * .03, .092, np.sin(a) * .03), (np.cos(a) * .052, .086, np.sin(a) * .052)]), [.020, .017, .003], .2, skin=HUSK, mid=False) for a in (1, 3.1, 5.2)]))
@item("sea_grapes")
def _(): g = _grapes((0, .06, 0), .13, "#7A3478"); g2 = _grapes((.038, .055, .012), .08, "#94A648"); s = sweep([(-.012, .11, -.004), (0, .085, 0), (.002, .04, 0)], circle(.005, 5), DRIFT, DRIFT).tint((.6, .5, .4)); from plants import _roundleaf; return mid(join(g, g2, s, _roundleaf(np.array([0, .088, 0]), unit(np.array([-.8, .1, .5])), unit(np.array([.1, 1, .5])), .040, (.75, .95, .55), 0)))


@item("obsidian")
def _():
    o = []
    for x, z, h, r, rx, rz in ((0, 0, .15, .042, 4, 6), (.040, .012, .105, .032, 12, -24), (-.036, .014, .10, .030, 6, 28), (.006, -.034, .085, .030, -28, 4)): n = 6; an = np.arange(n) * np.pi / 3 + State.rng.uniform(-.28, .28, n); sec = np.stack([np.cos(an), np.sin(an) * .7], 1) * r * State.rng.uniform(.8, 1.12, n)[:, None]; m = sweep([(0, 0, 0), (0, h * .5, 0), (j(.006), h, 0)], sec, GLASS, GLASS, Z, [.82, 1.0, .06], ends=(1, 1), crease=12); o.append(m.rot(rx, 0, rz).move(x, 0, z))
    return mid(join(o, stone((.052, .024, .044), 44).dye("#5A5860").move(0, .004, 0)))


@item("scrap_metal")
def _():
    a = slab([(-.085, -.055), (-.02, -.066), (.075, -.050), (.088, .008), (.050, .020), (.062, .060), (-.018, .052), (-.050, .070), (-.090, .030)], .008, .0022, RUST); a.V[:, 2] += 2.6 * a.V[:, 0] ** 2 + .25 * a.V[:, 1] * a.V[:, 0] * 8; b = pipe_bit(); c = cog(.040, .013, 8, IRON).rot(-62, 20, 0).move(.038, .020, .034); return mid(join(a.rot(-78, 14, 0), [rivet((x, .010 + 2.2 * x * x, z), Y, .0075, RUST) for x, z in ((-.060, .034), (-.02, .040), (-.066, -.010), (.05, .03))], b, c))
def pipe_bit(): from rocks import pipe; return pipe([(-.075, .026, -.030), (.0, .030, -.022), (.060, .026, -.046)], .0155, RUST)


@item("raw_meat")
def _(): # a slab off the shoulder: rind of fat down one side, a round of bone
    S = sculpt([-.10, -.05, -.085], [.10, .05, .085], .0045, (sdf.ell((.004, 0, 0), (.080, .026, .058)), 0), (sdf.ell((-.042, .003, .014), (.045, .029, .046)), .03), (sdf.ell((.045, -.002, -.016), (.040, .025, .038)), .03), (sdf.ell((.0, .034, .0), (.05, .010, .016)), .02, -1)); m = clay(S, 360, FLESH, 80, .85); c = m.V[m.F].mean(1); fat = c[:, 2] < -.034 + .012 * np.sin(c[:, 0] * 60); m.L[fat] = BONE; m.tint((1, .86, .66), BONE); b = lathe([(.0165, -.03), (.0165, 0), (.0155, .006), (.009, .006), (.0075, .001), (0, .001)], 10, [BONE, BONE, BONE, BONE, FLESH], 50).move(-.045, .027, .014); return mid(join(m, b))
@item("bone")
def _(): return mid(bone((-.115, 0, 0), (.115, .0, 0), .0165, 300, 1.75, .05))


@item("hide")
def _(): # a rolled skin, tied, its raw edge showing
    t = np.linspace(0, 1, seg(26, 12)); a = t * 4.3 * np.pi; r = .014 + .036 * t; P = np.stack([np.cos(a) * r, np.sin(a) * r], 1); P = np.concatenate([P, [P[-1] + [-.035, -.010], P[-1] + [-.070, -.014]]]) if True else P; x = np.linspace(-.115, .115, 5); G = np.stack([np.stack([np.full(5, 0) + x * (1 + .05 * np.sin(i * 1.7)), np.full(5, p[1]) + .002 * np.sin(x * 40 + i), np.full(5, p[0])], 1) for i, p in enumerate(P)]); m = sheet(G, HIDE, thick=.0052, crease=70); core = sweep([(-.112, 0, 0), (.112, 0, 0)], circle(.046, 9), FLESH, FLESH, Y).tint(.6)
    return mid(join(m.tint((1, .95, .9)), [wrap(None, (s * .058, 0, 0), X, .0050, 2, .2, 11, also=np.stack([np.full(12, s * .058), np.cos(np.arange(12) * .5236) * .056, np.sin(np.arange(12) * .5236) * .056], 1), tail=(0, 1, .3) if s > 0 else False) for s in (-1, 1)], core if False else None))


@item("ripjaw_tooth")
def _(): m = tooth([(0, -.052, -.008), (0, -.020, .006), (0, .020, .006), (0, .068, -.016)], .021, sides=9, n=8, flat=.62); r = stone((.021, .017, .026), 60, soft=.7).tint((.80, .62, .50)).move(0, -.052, -.008); m.tint(lambda V: np.stack([1 + 0 * V[:, 1], .82 + .18 * smooth(-.05, .02, V[:, 1]), .66 + .34 * smooth(-.05, .03, V[:, 1])], 1)); return mid(join(m, r))
@item("blubber")
def _(): # a wobbling block, dark skin on one side
    S = sculpt([-.10, -.06, -.08], [.10, .07, .08], .0048, (sdf.box((0, 0, 0), (.072, .038, .052), sdf.rot(3, 6, -4), .022), 0), (sdf.ell((.03, .034, .01), (.036, .014, .030)), .02)); m = clay(S, 340, BONE, 80, .85); m.tint((1, .82, .70)); c = m.V[m.F].mean(1); d = c[:, 1] < -.014 + .005 * np.sin(c[:, 0] * 70); m.L[d] = HIDE; v = np.unique(m.F[d]); m.C[v] = lin("#4A3B45") / .16 * .9; m.C = np.clip(m.C, 0, 1); return mid(join(m, [leaf(np.array([(x, .012, z), (x * 1.01, -.004, z * 1.06)]), [.010, .004], 0, unit(np.array([x, 0, z])), FLESH, mid=False) for x, z in ((.074, .02), (-.03, .054), (.02, .055))]))
@item("glow_gland")
def _():
    S = sculpt([-.07, -.09, -.07], [.07, .10, .07], .0046, (sdf.ell((0, -.008, 0), (.046, .054, .044)), 0), (sdf.ell((.026, .022, .012), (.026, .030, .026)), .015), (sdf.ell((-.024, -.028, .016), (.026, .026, .024)), .015), (sdf.tube([(0, .04, 0), (.004, .066, .002), (.016, .086, .004)], [.018, .011, .009]), .015)); m = clay(S, 420, BONE, 80, .9).dye("#8DF7E0"); m.tint(lambda V: np.stack([1 - .45 * smooth(.038, .062, V[:, 1]), 1 - .70 * smooth(.038, .062, V[:, 1]), 1 - .60 * smooth(.038, .062, V[:, 1])], 1)); v = [rope(p, .0030, 7, 4).dye("#7E2F3E") if False else sweep(bez(p, 7), circle(.0032, 4), FLESH, FLESH, Y, np.linspace(1.2, .5, 7)) for p in ([(.006, .058, .010), (-.030, .020, .036), (-.042, -.020, .022), (-.030, -.052, .010)], [(.010, .056, -.008), (.044, .010, -.020), (.034, -.030, -.026), (.010, -.058, -.012)], [(.010, .058, .010), (.040, .030, .034), (.020, -.020, .042), (.0, -.050, .030)])]; return mid(join(m, v))


def plate_scale(w, h, skin=IRON, c="#2C4450"):
    y, x = np.meshgrid(np.linspace(0, 1, seg(6, 3)), np.linspace(-1, 1, seg(7, 4)), indexing="ij"); wd = np.sin(np.pi * (y * .72 + .20)) ** .7; X_ = x * w / 2 * wd; Y_ = (y - .5) * h - .10 * h * (1 - x ** 2) * (1 - y) * -1; Z_ = .22 * w * (1 - x ** 2) * (1 - .3 * y) + .05 * w * np.abs(np.sin(y * 9)) * (1 - x ** 2); return sheet(np.stack([X_, Y_, Z_], -1), skin, thick=.012 * w / .16, crease=50)
@item("leviathan_scale")
def _(): m = plate_scale(.17, .21, GLASS); m.tint((.62, 1, 1)); r = tooth([(0, -.075, .036), (0, .0, .052), (0, .085, .030)], .013, sides=6, n=5, flat=.7, skin=BONE).dye("#7FA0A2"); return mid(join(m, r, [tooth([(s * .040, -.05, .026), (s * .043, .0, .034), (s * .036, .055, .022)], .0085, sides=5, n=3).dye("#6D8E92") for s in (-1, 1)], stone((.030, .016, .014), 20, skin=FLESH, soft=.7).move(0, -.098, .014)).rot(-68))
@item("leviathan_fang")
def _(): m = tooth([(0, -.17, -.02), (0, -.07, .030), (0, .06, .034), (0, .19, -.040)], .044, sides=11, n=10, flat=.78); m.tint(lambda V: (np.array([[1, .80, .58]]) * (1 - smooth(-.16, .02, V[:, 1]))[:, None] + smooth(-.16, .02, V[:, 1])[:, None]) * (.86 + .14 * np.sin(V[:, 1] * 90) ** 2)[:, None]); return mid(join(m, stone((.048, .034, .052), 90, skin=FLESH, soft=.8).move(0, -.175, -.018)))


@item("leviathan_heart", ao=.2)
def _():
    S = sculpt([-.22, -.26, -.20], [.24, .26, .20], .0098, (sdf.ell((.0, -.03, 0), (.130, .165, .115)), 0), (sdf.ell((-.055, .055, .02), (.085, .080, .080)), .05), (sdf.ell((.070, .060, -.01), (.078, .075, .078)), .05), (sdf.ell((.020, -.135, .010), (.070, .072, .066)), .05), (sdf.tube([(-.01, .08, 0), (.0, .17, -.01), (.06, .215, -.01)], [.045, .042, .038]), .03), (sdf.tube([(.07, .09, 0), (.12, .16, .02), (.135, .20, .03)], [.030, .028, .026]), .02), (sdf.tube([(-.07, .09, .01), (-.12, .15, 0), (-.15, .19, -.01)], [.030, .026, .025]), .02), (sdf.ell((.075, .235, -.01), (.026, .03, .026)), .006, -1), (sdf.ell((.138, .218, .032), (.017, .024, .017)), .005, -1), (sdf.ell((-.16, .205, -.012), (.016, .022, .016)), .005, -1))
    m = clay(S, 640, FLESH, 80, .9); m.tint(lambda V: (1 - .55 * smooth(.14, .20, V[:, 1]) * 0 - .25 * np.clip(fbm(V * 9, 1, 2), 0, 1))[:, None] * np.ones(3)); v = [sweep(bez(np.array(p), 8), circle(.0085, 5), BONE, BONE, Y, np.linspace(1.3, .45, 8)).dye(c) for p, c in (([(.02, .10, .10), (-.03, .02, .122), (.02, -.08, .112), (.03, -.17, .070)], "#FF7A33"), ([(.05, .09, .085), (.105, .0, .085), (.085, -.10, .075)], "#FF7A33"), ([(-.05, .10, .095), (-.115, .02, .075), (-.085, -.09, .085)], "#C2402F"), ([(.03, .09, -.095), (-.04, -.02, -.122), (.02, -.14, -.085)], "#FF7A33"))]; return mid(join(m, v))


@item("rope")
def _(): # a coil bound at the waist
    t = np.linspace(0, 1, seg(74, 30)); a = t * 5 * 2 * np.pi; r = .070 + .007 * np.sin(a * .37 + 1); P = np.stack([np.cos(a) * r, .034 * (t - .5) * 1.6 + .004 * np.sin(a * 1.3), np.sin(a) * r * .92], 1); m = rope(P, .0105, len(P), 6, True); return mid(join(m, wrap(m, (.070, 0, 0), Z, .0070, 3, .045, 9), rope([(.055, .036, -.01), (.10, .040, .02), (.125, -.01, .05), (.110, -.030, .085)], .0100, 6, 6)))
@item("cloth")
def _():
    o = []; w, d = .19, .145
    for k in range(3): x = np.linspace(-1, 1, 7); th = np.linspace(-1.75, 1.75, 6); y0 = k * .019; G = np.stack([np.stack([x * w / 2 * (1 - .02 * k), np.full(7, y0 + .009 * np.sin(q) + (.0014 * np.sin(x * 5 + k))), np.full(7, d / 2 - .012 + .012 * np.cos(q))], 1) for q in th]); G = np.concatenate([[G[0] * [1, 1, 0] + [0, 0, -d / 2 + k * .004]], G, [G[-1] * [1, 1, 0] + [0, 0, -d / 2 + k * .004]]]); o.append(sheet(G, CLOTH, thick=.0042, crease=60).tint(aged(.80)))
    m = join(o); return mid(join(m, wrap(m, (.03, .02, 0), X, .0050, 2, .3, 14, tail=(0, 1, .1))))
@item("plank")
def _(): return mid(join(plank((-.20, 0, .032), (.20, .002, .030), .060, .021, n=2, bow=.004).tint(.95), plank((-.19, .001, -.033), (.205, 0, -.031), .062, .020).tint(aged(.8, .9)), [nail((s * .15, .012, z), Y, .005) for s in (-1, 1) for z in (-.032, .031)], plank((-.15, -.018, -.07), (-.15, -.018, .068), .034, .014).tint(.8), plank((.15, -.018, -.068), (.15, -.018, .07), .034, .014).tint(.85)))
@item("metal_ingot")
def _(): m = sweep([(-.085, 0, 0), (.085, 0, 0)], [(-.044, -.022), (.044, -.022), (.034, .022), (-.034, .022)][::1], IRON, IRON, Y, 1, 0, .007, crease=40); b = slab(np.array([(-.030, -.016), (.030, -.016), (.030, .016), (-.030, .016)]), .004, .0015, IRON).tint(.62).rot(-90).move(0, .0225, 0); return mid(join(m.tint((1, 1, 1)), b, [ball(.004, 6, 3, IRON).move(s * .066, .022, 0) for s in (-1, 1)]))
def shellbowl(r, cut=.25, inside=BONE): """Half a coconut shell, white flesh lining."""; a = np.linspace(0, np.pi / 2 + cut, 5); out = [(np.sin(t) * r, -np.cos(t) * r) for t in a]; rim = out[-1]; ins = [(np.sin(t) * r * .84, -np.cos(t) * r * .84) for t in a[::-1]]; return lathe(out + [(rim[0] * .93, rim[1] + r * .03)] + ins, 11, [HUSK] * 4 + [inside] * (len(ins) + 1), 50)
@item("blast_gel")
def _(): # a coconut jar of something that should not be shaken
    b = shellbowl(.060, .42).move(0, -.004, 0); g = ball(.052, 11, 4, BONE, .42).lump(.004, 25).dye("#C7E63A").move(0, .012, 0); r = _ring((0, .022, 0), Y, .060, .048, .010, ROPE); d = [sweep(bez([(np.sin(a) * .050, .020, np.cos(a) * .050), (np.sin(a) * .063, .010, np.cos(a) * .063), (np.sin(a) * .062, -.022, np.cos(a) * .062)], 4), circle(.0078, 6), BONE, BONE, Y, [.7, 1, 1.1, .5]).dye("#B5D92F") for a in (.5, 2.4, 4.0)]; s = [stone((.010, .016, .008), 14, 6, GLASS, crease=12, soft=0).rot(j(30), 0, j(30)).move(x, .034, z) for x, z in ((.015, .01), (-.02, -.012))]; h = rope([(-.056, .022, 0), (-.045, .075, 0), (.0, .092, 0), (.045, .075, 0), (.056, .022, 0)], .0052, 8, 5); return mid(join(b, g, r, d, s, h))


# ---------------------------------------------------------------- tools

def axehead(w, h, t, skin, flare=.35, chip=.0, poll=.030):
    """In the y-z plane, edge towards +Z, socket on the y axis."""
    p = np.array([(-poll, -h * .30), (w * .30, -h * .32), (w * .78, -h * (.42 + flare * .4)), (w * .97, -h * .40), (w * 1.05, -h * .08), (w * 1.03, h * .26), (w * .90, h * (.52 + flare * .3)), (w * .55, h * .38), (w * .2, h * .32), (-poll, h * .30)]); p = p + (State.rng.uniform(-chip, chip, p.shape) if chip else 0); m = slab(p, t, t * .22, skin, edge=lambda x, y: np.interp(x, [-poll, w * .45, w * 1.0], [1, .82, .06]), crease=30 if skin == ROCK else 38); return m.rot(0, -90)
@item("stone_axe")
def _(): h = haft(-.13, .40, .0165, .016); a = axehead(.125, .125, .046, ROCK, .25, .006).tint((.88, .90, .95)).move(0, .335, .012); a = a.lump(.005, 22); return join(h, a, cross([h, a], (0, .335, .012), (0, 1, .55), (0, 1, -.55), .0052, 3, .085, 11), wrap([h, a], (0, .335, .006), Z, .0050, 2, .075, 11) if False else None, grip(h, -.02, 6), grip(h, .285, 2, .0048))
@item("iron_axe")
def _(): h = haft(-.14, .42, .0165, .022, PLANK).tint(.82); a = axehead(.150, .150, .036, IRON, .62, 0, .036).move(0, .355, .010); s = lathe([(.026, -.036), (.027, -.030), (.027, .030), (.026, .036), (.018, .037)], 8, IRON, 40).move(0, .355, .003); w = plank((0, .385, -.006), (0, .412, -.006), .018, .008, up=X).tint(.6); return join(h, a, s, w, grip(h, -.03, 9, .0036, HIDE), [rivet((x * .0195, .355, .040), X * x, .006, IRON) for x in (-1, 1)])
@item("stone_pick")
def _(): h = haft(-.13, .40, .0170, .012); s = sweep(bez([(0, .325, -.125), (0, .352, -.05), (0, .358, .03), (0, .318, .165)], seg(6, 3) + 1), circle(1, seg(7, 5), .12), ROCK, ROCK, X, np.interp(np.linspace(0, 1, seg(6, 3) + 1), [0, .3, .5, .8, 1], [.016, .031, .033, .022, .003]), crease=32).lump(.004, 25).tint((.84, .86, .92)); return join(h, s, cross([h, s], (0, .355, .006), (0, 1, .7), (0, 1, -.7), .0052, 3, .075, 11), grip(h, -.02, 6), grip(h, .30, 2, .0048))
@item("iron_pick")
def _():
    h = haft(-.14, .42, .0170, .016, PLANK).tint(.82); n = seg(8, 4) + 1; t = np.linspace(0, 1, n); s = sweep(bez([(0, .318, -.170), (0, .368, -.07), (0, .368, .07), (0, .306, .190)], n), oblong(1, 1, .22), IRON, IRON, X, np.stack([np.interp(t, [0, .12, .5, 1], [.052, .044, .036, .004]), np.interp(t, [0, .12, .5, 1], [.006, .018, .036, .004])], 1), crease=40); c = lathe([(.026, -.030), (.028, -.024), (.028, .024), (.026, .030)], 8, IRON, 40, ends=(1, 1), cap=IRON).move(0, .366, 0); return join(h, s, c, grip(h, -.03, 9, .0036, HIDE), plank((0, .388, 0), (0, .412, 0), .018, .008, up=X).tint(.6))
@item("builders_hammer")
def _(): h = haft(-.12, .30, .0165, .010); b = log([(0, .268, -.078), (0, .270, .0), (0, .268, .082)], .040, .043, 2, 10, BARK, END, .05, .16); f = stone((.036, .037, .022), 70, 11, soft=.4).tint((.86, .88, .94)).move(0, .268, .088); return join(h, b, f, cross([h, b], (0, .268, 0), (0, 1, .8), (0, 1, -.8), .0050, 2, .085, 11), [wrap(b, (0, .268, z), Z, .0052, 2, .1, 11) for z in (-.056, .058)], grip(h, -.02, 6))
def blade(y0, y1, w, t, curve=0.0, skin=IRON, belly=.45, n=7, spine=.35, tip=.02):
    """A single-edged blade along +Y, edge to +Z."""
    n = seg(n, 3) + 1; s = np.linspace(0, 1, n); P = np.stack([0 * s, y0 + (y1 - y0) * s, curve * np.sin(s * np.pi / 2) ** 2], 1); wd = w * np.interp(s, [0, belly, .82, 1], [.80, 1, .72, tip]); th = t * np.interp(s, [0, .8, 1], [1, .8, .25]); sec = np.array([(0, .62), (-.5, .05), (-.5, -spine), (0, -.40), (.5, -spine), (.5, .05)]) * [1, 1]; return sweep(P, sec, skin, skin, Z, np.stack([th, wd], 1), crease=30)
@item("bone_knife")
def _(): b = blade(.045, .225, .046, .013, -.012, BONE, .5); h = bone((0, -.115, .0), (0, .068, 0), .0150, 190, 1.35, .02); return join(b, h.tint((1, .94, .84)), grip(join(h), .046, 5, .0036), grip(h, -.02, 7, .0032, HIDE))
@item("fang_blade")
def _(): # a Leviathan's tooth with an iron spine and a hide grip
    n = seg(11, 4) + 1; s = np.linspace(0, 1, n); P = np.stack([0 * s, .11 + .70 * s, -.10 * s ** 1.8 + .035 * np.sin(s * np.pi)], 1); wd = np.interp(s, [0, .25, .7, 1], [.085, .098, .066, .006]); m = sweep(P, np.array([(0, .60), (-.5, .10), (-.42, -.34), (0, -.42), (.42, -.34), (.5, .10)]), BONE, BONE, Z, np.stack([np.interp(s, [0, 1], [.034, .008]), wd], 1), crease=30); m.tint(lambda V: np.array([1, .84, .64]) * (1 - smooth(.1, .5, V[:, 1]))[:, None] + smooth(.1, .5, V[:, 1])[:, None]); q = seg(8, 3) + 1; u = np.linspace(0, .72, q); sp = sweep(np.stack([0 * u, .10 + .70 * u, -.10 * u ** 1.8 + .035 * np.sin(u * np.pi) - np.interp(u, [0, .25, .7], [.085, .098, .066]) * .40], 1), oblong(.024, .020, .005), IRON, IRON, Z, np.linspace(1, .45, q), crease=40)
    h = haft(-.135, .10, .0165, .006, PLANK, n=2).tint(.7); g = sweep([(0, .108, -.075), (0, .098, 0), (0, .118, .085)], oblong(.030, .022, .005), IRON, IRON, Y, [.6, 1.15, .55], crease=40); return join(m, sp, h, g, grip(h, -.02, 13 if not far() else 4, .0040, HIDE), ball(.021, 8, 5, IRON).move(0, -.142, 0), [rivet((x * .013, y, z), X * x, .0062, IRON) for x in (-1, 1) for y, z in ((.17, -.012), (.27, -.008), (.37, -.012))], [wrap([m, sp], (0, y, z), Y, .0042, 3, .1, 9) for y, z in ((.215, .0), (.475, -.01))])


@item("paddle")
def _(): h = log([(0, -.30, 0), (.004, .1, .006), (0, .56, .0)], .0170, .0150, 4, 8, DRIFT, END, .05, .2); p = np.array([(-.020, 0), (-.060, .07), (-.082, .18), (-.078, .32), (-.045, .385), (.045, .390), (.080, .32), (.082, .18), (.060, .07), (.020, 0)])[::-1]; b = slab(p, .024, .007, PLANK, crease=45).move(0, .555, 0); r = sweep([(0, .50, .008), (0, .72, .012), (0, .90, .010)], circle(.0125, 6), DRIFT, DRIFT, X, [1.2, 1, .4]); t = log([(-.055, -.305, 0), (.055, -.300, 0)], .0165, .0155, 1, 8, DRIFT, END); return join(h, b, r, r.copy().rot(0, 180), t, cross([h, t], (0, -.295, 0), X, Y, .0045, 2, .05, 9), wrap([h, b], (0, .60, 0), Y, .0048, 5, .1, 10), grip(h, .30, 6, .0040))
@item("torch")
def _(): h = haft(-.17, .24, .0165, .012); m = ball(.043, 9, 6, HUSK, 1.45).lump(.006, 22).tint(lambda V: np.array([1, .85, .6]) * (1 - .78 * smooth(-.01, .05, V[:, 1]))[:, None]).move(0, .265, 0); s = [leaf(np.array([(np.sin(a) * .030, .235, np.cos(a) * .030), (np.sin(a) * .052, .285, np.cos(a) * .052), (np.sin(a) * .048, .345 + j(.02), np.cos(a) * .048)]), [.022, .024, .004], .2, unit(np.array([np.sin(a), 0, np.cos(a)])), HUSK, tint1=.25, mid=False) for a in np.arange(7) * .9]; return join(h, m, s, wrap(m, (0, .238, 0), Y, .0052, 3, .1, 11, tail=(1, 0, 0)), wrap(m, (0, .275, 0), Y, .0048, 2, .1, 11), grip(h, -.02, 5))
@item("lantern")
def _(): l = lantern(1.0); return join(l.move(0, -.028, 0), sweep(bez([(-.030, -.052, 0), (-.034, -.012, 0), (0, .006, 0), (.034, -.012, 0), (.030, -.052, 0)], seg(8, 4) + 1), circle(.0055, 6), IRON, IRON, Z), wrap(None, (0, .004, 0), X, .0036, 5, .1, 7, also=[(0, .004 + .0055 * np.cos(a), .0055 * np.sin(a)) for a in np.arange(8) * .785], skin=HIDE))


# ---------------------------------------------------------------- things to throw

def shaft(y0, y1, r=.0150, skin=DRIFT): return log([(j(.004), y0, 0), (.005, y0 * .6 + y1 * .4, .005), (-.003, y0 * .2 + y1 * .8, -.003), (0, y1, 0)], r, r * .92, 6, 8, skin, END, .06, .3)
def leafpoint(y, L, w, t, skin, barbs=0):
    """A broad spear point: diamond section, shoulders, optional barbs."""
    n = seg(5, 3) + 1; s = np.linspace(0, 1, n); m = sweep(np.stack([0 * s, y + L * s, 0 * s], 1), np.array([(.5, 0), (0, .5), (-.5, 0), (0, -.5)]), skin, skin, Z, np.stack([w * np.interp(s, [0, .18, .5, 1], [.55, 1, .72, .03]), t * np.interp(s, [0, .3, 1], [1, 1, .15])], 1), crease=20); return m
@item("wooden_spear")
def _(): h = shaft(-.62, .84); p = sweep([(0, .83, 0), (0, .85, 0), (0, .895, 0), (0, .93, 0)], circle(.0142, 8), PLANK, PLANK, X, [1, .98, .55, .05], crease=60); p.tint(lambda V: (1 - .72 * smooth(.875, .93, V[:, 1]))[:, None] * np.ones(3)); return join(h, p, grip(h, .02, 7), wrap(h, (0, .79, 0), Y, .0044, 4, .1, 9, tail=(1, 0, 0)), grip(h, -.56, 3), [leaf(np.array([(0, .765, 0), (s * .022, .72, .006), (s * .030, .665 + j(.02), .010)]), [.012, .020, .004], .2, Z, LEAF, (1, .8, .5), (1, .8, .4), mid=False) for s in (-1, 1)])
@item("bone_spear")
def _(): h = shaft(-.62, .76); b = tooth([(0, .70, 0), (0, .80, .006), (0, .90, .004), (0, .975, 0)], .021, sides=8, n=6, flat=.7); t = [tooth([(s * .010, .80 + k * .05, 0), (s * .030, .79 + k * .05, 0), (s * .043, .765 + k * .05, 0)], .0085, sides=5, n=3) for s in (-1, 1) for k in (0, 1)]; return join(h, b, t, wrap([h, b], (0, .745, 0), Y, .0046, 7, .1, 10, tail=(1, 0, 0)), grip(h, .02, 7, .0040, HIDE), grip(h, -.56, 3))
def _harpoon(iron):
    h = shaft(-.66, .70, .0160 if iron else .0155, PLANK if iron else DRIFT); s = IRON if iron else BONE; o = [h, sweep([(0, .66, 0), (0, .80, 0), (0, .86, 0)], circle(.0115, 7), s, s, X, [1.35, 1, .9], crease=50), leafpoint(.845, .125 if iron else .105, .056 if iron else .046, .021, GLASS if iron else BONE)]
    o += [tooth([(k * .006, .875, 0), (k * .026, .845, 0), (k * .046, .795, 0)], .0100, sides=5, n=3, skin=s) for k in (-1, 1)]; o += [wrap(o[:2], (0, .690, 0), Y, .0046, 6, .1, 10), grip(h, .02, 9, .0040, HIDE if iron else ROPE)]; o += [lathe([(.0170, -.012), (.0185, -.008), (.0185, .008), (.0170, .012)], 8, IRON, 40).move(0, y, 0) for y in (.64, -.60)] if iron else []
    # the line: tied off below the head, laid along the shaft, a few turns at the hand
    o += [rope([(0, .665, .020), (.006, .45, .024), (-.004, .22, .023), (.0, .09, .022)], .0056, 6, 5), wrap(h, (0, .125, 0), Y, .0056, 6, .1, 9), rope([(0, .10, .022), (.02, .05, .045), (.03, -.05, .055), (.012, -.13, .045), (0, -.17, .022)], .0056, 6, 5), wrap(h, (0, -.18, 0), Y, .0056, 3, .1, 9, tail=(0, 0, 1)), wrap(h, (0, .655, 0), Y, .0054, 2, .1, 9)]; return join(o)
@item("harpoon")
def _(): return _harpoon(False)
@item("iron_harpoon")
def _(): return _harpoon(True)
@item("grapple_hook")
def _(): s = haft(-.085, .10, .0150, .004, BONE, n=1); P = lambda a: [np.array([np.sin(a) * r, y, np.cos(a) * r]) for r, y in ((.006, .060), (.042, .150), (.092, .140), (.104, .066))]; H = [tooth(P(a), .0165, sides=7, n=7, flat=.8) for a in np.arange(3) * 2.094 + .4]; r = rope([(.0, -.075, .0), (.012, -.115, .004), (.045, -.120, .015), (.052, -.085, .02), (.020, -.072, .012), (-.02, -.11, .0), (-.055, -.165, .010)], .0080, 12, 6); return join(s.tint((1, .95, .85)), H, wrap([s] + H, (0, .082, 0), Y, .0055, 5, .045, 11, tail=(1, 0, 0)), grip(s, .0, 8, .0042), r)
def _fuse(p, L=.06): e = np.asarray(p, float); return [rope([e, e + [.004, L * .5, 0], e + [.018, L * .9, .004], e + [.036, L * 1.02, .006]], .0042, 5, 5), ball(.0052, 6, 4, BONE).dye("#FF8A3A").move(e + [.038, L * 1.03, .006])]
@item("boom_coconut")
def _(): m = nut((0, 0, 0), .070, "#5C3A22"); a = [_ring((0, -.012, 0), n, .0765, .064, .014, IRON) for n in (Y,)]; s = blot_skull(); return mid(join(m, wrap(m, (0, .0, 0), (1, .15, 0), .0052, 2, .2, 14), wrap(m, (0, .0, 0), (0, .15, 1), .0052, 2, .2, 14), wrap(m, (0, -.036, 0), Y, .0052, 3, .2, 14, loose=True), ball(.017, 7, 4, ROPE, .8).move(0, .080, 0), _fuse((0, .085, 0)), s, [tooth([(np.sin(a) * .060, .038, np.cos(a) * .060), (np.sin(a) * .078, .050, np.cos(a) * .078), (np.sin(a) * .094, .066, np.cos(a) * .094)], .0095, sides=5, n=2, skin=GLASS) for a in (.8, 2.35, 3.9, 5.5)]))
def blot_skull():
    """A skull daubed on in lime wash, so nobody opens it for the milk."""
    o = []; 
    for x, y, w, h in ((0, .012, .024, .021), (0, -.013, .014, .012)): n = 9; a = np.arange(n) * 2 * np.pi / n; o.append((x + np.cos(a) * w, y + np.sin(a) * h, .0025))
    out = [];
    def put(x, y, lift, c): z = np.sqrt(np.maximum(.0705 ** 2 - x ** 2 - (y / 1.16) ** 2, 0)) + lift; V = np.concatenate([[[x.mean(), y.mean(), z.max()]], np.stack([x, y, z], 1)]); n = len(x); k = np.arange(n); F = np.stack([0 * k, 1 + k, 1 + (k + 1) % n], 1); out.append(M(V, F, V[F][..., :2], BONE, 80).dye(c))
    for x, y, l in o: put(x, y, .0052, "#EFE6CF")
    for s in (-1, 1): a = np.arange(6) * np.pi / 3; put(s * .0095 + np.cos(a) * .0062, .011 + np.sin(a) * .0070, .0072, "#1B1310")
    return join(out).rot(0, 45)


@item("chum_bucket", ao=.14)
def _():
    b = lathe([(.074, -.085), (.080, -.078), (.094, .060), (.095, .070), (.086, .070), (.080, .030)], 11, PLANK, 32, ends=(1, 0), cap=PLANK); n = seg(11, 6); b.C[:] *= np.tile(State.rng.uniform(.70, 1, n), 6)[:, None]; h = [wrap(b, (0, y, 0), Y, .0052, 3, .2, 14) for y in (-.050, .036)]; m = ball(.082, 10, 5, FLESH, .42).lump(.012, 18).move(0, .044, 0); c = [stone((.024, .017, .020), 34, skin=FLESH, soft=.7).rot(j(60), rnd(0, 360), j(60)).move(np.sin(a) * r, .072 + .012 * (r < .03), np.cos(a) * r).tint(rnd(.6, 1)) for a, r in ((.3, .045), (1.7, .040), (2.9, .048), (4.1, .042), (5.3, .046), (0, .0))]; e = bone((-.030, .072, -.02), (.052, .128, .010), .0075, 60); g = sweep(bez([(-.02, .085, .03), (.02, .10, .062), (.055, .078, .082), (.070, .010, .098), (.055, -.030, .097)], seg(9, 4) + 1), circle(.0085, 6, .1), FLESH, FLESH, Y, 1).tint((1, .75, .72)); r = rope([(-.092, .058, 0), (-.090, .125, 0), (0, .175, 0), (.090, .125, 0), (.092, .058, 0)], .0068, 9, 5); d = [sweep([(np.sin(a) * .094, .066, np.cos(a) * .094), (np.sin(a) * .097, .02, np.cos(a) * .097), (np.sin(a) * .090, -.04 + j(.02), np.cos(a) * .090)], oblong(.014, .006, .002), FLESH, FLESH, unit(np.array([np.sin(a), 0, np.cos(a)])), [1, .9, .4]).tint(.55) for a in (.9, 3.6, 4.6)]; return mid(join(b, h, m, c, e, g, r, d))
@item("ballista_bolt")
def _(): h = shaft(-.42, .34, .0175, PLANK).tint(.9); p = leafpoint(.355, .135, .062, .030, IRON); s = lathe([(.0205, .29), (.022, .296), (.021, .37), (.014, .385)], 8, IRON, 40); f = [slab([(0, 0), (.046, -.018), (.046, -.105), (0, -.085)], .0045, .001, HIDE).move(.012, -.300, 0).rot(0, a) for a in (30, 150, 270)]; return join(h, p, s, f, wrap(h, (0, -.292, 0), Y, .0042, 4, .1, 9), wrap(h, (0, -.395, 0), Y, .0042, 3, .1, 9), [tooth([(0, .372, k * .010), (0, .350, k * .030), (0, .300, k * .050)], .0100, sides=5, n=3, skin=IRON) for k in (-1, 1)], wrap(h, (0, .262, 0), Y, .0046, 4, .1, 9))


# ---------------------------------------------------------------- food and care

@item("cooked_meat")
def _():
    S = sculpt([-.07, -.12, -.07], [.07, .12, .07], .0058, (sdf.ell((0, .022, 0), (.048, .064, .044)), 0), (sdf.ell((.012, -.022, .004), (.034, .042, .032)), .02), (sdf.ell((-.014, .052, .006), (.034, .036, .034)), .02)); m = clay(S, 380, FLESH, 80, .9); m.tint(lambda V: np.array([.86, .92, .62]) * (.62 + .38 * np.clip(.5 + 1.2 * fbm(V * 34, 1, 2), 0, 1))[:, None]); m.L[:] = HIDE; b = bone((0, -.135, 0), (0, .02, 0), .0105, 170, 1.7, 0); g = [sweep(bez([(np.cos(a) * -.046, y - .012, np.sin(a) * .044), (0, y, .049), (np.cos(a) * .046, y + .012, np.sin(a) * .044)], 5), oblong(.0060, .004, .001), HIDE, HIDE, Z, [.4, 1, 1, 1, .4]).tint(.16) for y in (.0, .030, .060) for a in (.45,)]; return mid(join(m, b, g))
@item("bandage")
def _(): t = np.linspace(0, 1, seg(30, 14)); a = t * 4.2 * np.pi; r = .012 + .026 * t; P = np.stack([np.cos(a) * r, np.sin(a) * r], 1); P = np.concatenate([P, [P[-1] + [.004, -.022], P[-1] + [.016, -.040], P[-1] + [.046, -.0455], P[-1] + [.075, -.0450]]]); x = np.array([-.036, 0, .036]); G = np.stack([np.stack([x, np.full(3, p[1]), np.full(3, p[0])], 1) for p in P]); m = sheet(G, CLOTH, thick=.0034, crease=70).tint((1, .98, .92)); s = [ball(.012, 7, 4, BONE, .15).dye("#7A3478").move(.004, .0385, .002), leaf(np.array([(-.020, .040, -.002), (0, .044, .004), (.024, .040, .010)]), [.012, .022, .003], .2)]; return mid(join(m, s))
@item("regrowth_stew")
def _(): b = shellbowl(.066, .10).move(0, 0, 0); l = lathe([(0, .0), (.057, .0)], 11, GLASS, 60).move(0, -.004, 0); l = ball(.0585, 11, 4, BONE, .10).dye("#4FD6B4").tint(.75).move(0, -.006, 0); c = [stone((.014, .010, .012), 24, skin=HIDE, soft=.7).rot(j(40), rnd(0, 360), 0).move(x, .002, z) for x, z in ((.024, .012), (-.018, .026), (-.004, -.026))]; f = [sweep([(-.028, -.006, -.010), (-.030, .016, -.014), (-.031, .036, -.018)], circle(.0052, 6), FLESH, FLESH, X, [1.1, 1, .9]).move(k * .013, -abs(k) * .003, k * .004) for k in (-1, 0, 1)]; g = [ball(.0065, 6, 4, BONE).dye("#9DFBE4").move(x, .001, z) for x, z in ((.004, .040), (.040, -.014), (.012, -.006))]; t = tooth([(.030, -.01, -.03), (.055, .03, -.045), (.082, .062, -.052)], .0060, sides=6, n=3).tint((1, .95, .85)); r = _ring((0, -.050, 0), Y, .046, .022, .014, ROPE); return mid(join(b, l, c, f, g, t, r))


# ---------------------------------------------------------------- worn things

def _bag(w, h, d, skin, tris=420): return clay(sculpt([-w * .7, -h * .7, -d * .8], [w * .7, h * .7, d * .8], max(w, h) / 46, (sdf.box((0, 0, 0), (w / 2, h / 2, d / 2), r=d * .42), 0), (sdf.ell((0, -h * .16, 0), (w * .54, h * .36, d * .58)), .04)), tris, skin, 80, .9)
def strap(P, w=.030, t=.006, skin=HIDE): return sweep(bez(P, seg(8, 4) + 1), oblong(w, t, t * .3), skin, skin, Z, crease=40)
@item("hide_satchel", ao=.2)
def _():
    b = _bag(.27, .27, .13, HIDE).tint(.92); y, x = np.meshgrid(np.linspace(0, 1, 7), np.linspace(-1, 1, 7), indexing="ij"); a = y * 2.3; G = np.stack([x * .132 * (1 - .10 * y ** 3), .150 - .05 * (1 - np.cos(a)) - .115 * np.maximum(y - .35, 0) * (1 - .25 * x ** 2), -.055 + .135 * np.sin(np.clip(a, 0, 1.57)) + .004 * np.sin(x * 4)], -1); f = sheet(G[::-1], HIDE, thick=.010, crease=60).tint((.80, .72, .70)); t = tooth([(0, .010, .082), (.0, -.004, .098), (0, -.040, .088)], .011, sides=6, n=3); s = [strap([(k * .075, .120, -.060), (k * .080, .150, -.115), (k * .085, .03, -.150), (k * .090, -.105, -.066)], .032, .007).tint(.75) for k in (-1, 1)]; r = [rope([(k * .128, .105, .02), (k * .152, .0, .035), (k * .128, -.10, .02)], .0055, 5, 5) for k in (-1, 1)]; roll = sweep([(-.135, -.158, .0), (.135, -.158, .0)], circle(.036, 9), CLOTH, CLOTH, Y, crease=60); return mid(join(b, f, t, s, r, roll, [wrap(roll, (k * .085, -.158, 0), X, .0055, 2, .1, 10) for k in (-1, 1)]))
@item("leviathan_pack", ao=.25)
def _():
    b = _bag(.34, .40, .18, HIDE, 420).tint(.62); o = [b]
    for r, (y, n, w) in enumerate(((-.115, 3, .145), (-.015, 2, .155), (.080, 3, .140), (.165, 2, .135))): o += [plate_scale(w, w * 1.05, GLASS).tint((.62, 1, 1)).rot(-14, x * 95, 180).move(x * 1.0, y, .088 - .5 * x * x) for x in (np.arange(n) - (n - 1) / 2) * .108]
    o += [strap([(k * .095, .185, -.075), (k * .100, .215, -.145), (k * .108, .04, -.195), (k * .112, -.165, -.090)], .040, .009).tint(.7) for k in (-1, 1)]; o += [tooth([(k * .135, .14, .02), (k * .19, .20, .03), (k * .205, .285, -.005)], .021, sides=8, n=5) for k in (-1, 1)]; o += [rope([(-.165, .07, .04), (-.09, .075, .125), (0, .07, .142), (.09, .075, .125), (.165, .07, .04)], .0075, 8, 5), rope([(-.168, -.075, .03), (-.09, -.07, .120), (0, -.075, .138), (.09, -.07, .120), (.168, -.075, .03)], .0075, 8, 5)]; return mid(join(o))
@item("bone_armor", ao=.25)
def _(): # ribs lashed to a hide jerkin, a jaw across the collar
    a = np.linspace(-2.45, 2.45, seg(13, 8)); G = np.stack([np.stack([np.sin(a) * (.150 + .012 * np.sin(y * 9)), np.full(len(a), y) - .02 * np.cos(a) * (y > .1), np.cos(a) * .115], 1) for y in np.linspace(-.17, .17, 5)]); v = sheet(G, HIDE, thick=.010, crease=70).tint(.72); o = [v]; o += [tooth([(k * .008, y, .128), (k * .085, y + .012, .112), (k * .150, y - .012, .040), (k * .152, y - .045, -.040)], .0165, sides=6, n=6, flat=.62) for k in (-1, 1) for y in (.112, .062, .012, -.038, -.088)]; o.append(join([lathe([(.012, -.018), (.019, -.012), (.014, 0), (.019, .012), (.012, .018)], 7, BONE, 60, ends=(1, 1), cap=BONE).move(0, y, .132) for y in np.linspace(-.105, .135, 6)])); o += [strap([(k * .085, .165, .085), (k * .105, .205, .02), (k * .085, .165, -.085)], .046, .010).tint(.8) for k in (-1, 1)]
    o += [_pad(k) for k in (-1, 1)]; o += [rope([(k * .055, .125, .128), (k * .058, .0, .134), (k * .055, -.115, .125)], .0055, 4, 5) for k in (-1, 1)]; return mid(join(o))
def _pad(k): m = plate_scale(.115, .115, BONE).tint((1, .95, .86)).rot(-62, k * 62, 0).move(k * .152, .165, .0); return join(m, [tooth([(k * (.150 + .02 * i), .185 - .02 * i, .02 - .03 * i), (k * (.180 + .02 * i), .215 - .02 * i, .02 - .03 * i), (k * (.190 + .02 * i), .250 - .03 * i, .012 - .03 * i)], .0125, sides=6, n=3) for i in (0, 1)])
@item("float_vest", ao=.22)
def _():
    o = [];
    for k in (-1, 1): o += [_bag(.105, .245, .070, HIDE, 170).tint((1, .90, .80)).move(0, 0, 0).rot(0, k * 24, 0).move(k * .066, 0, .078), _bag(.100, .225, .062, HIDE, 130).tint((1, .90, .80)).rot(0, k * 72, 0).move(k * .142, -.004, .0), strap([(k * .070, .115, .092), (k * .092, .175, .02), (k * .070, .130, -.078)], .042, .010).tint(.75)]
    o += [_bag(.230, .235, .055, HIDE, 170).tint((.96, .85, .76)).move(0, 0, -.082)]; o += [wrap(o[:], (0, y, 0), Y, .0060, 2, .3, 18, tail=(.0, 0, 1)) for y in (-.062, .056)]; o += [ball(.012, 6, 4, BONE).move(0, y, .118) for y in (-.062, .056)]; return mid(join(o))


@item("conch_shell")
def _(): # held by the lip, spire to the mouth
    n = seg(44, 18); t = np.linspace(0, 1, n + 1); a = t * 4.1 * 2 * np.pi; g = np.exp((t - 1) * 2.25); r = .048; c = np.stack([np.cos(a) * r * g * .72, .115 - .150 * g, np.sin(a) * r * g * .72], 1); w = 1 + .16 * np.maximum(0, np.cos(a * 4)) ** 4 * (t > .45); fl = smooth(.93, 1.0, t); K = np.stack([g * 1.04 * w * (1 + .62 * fl), g * 1.18 * (1 + .30 * fl)], 1)
    i0 = int(.93 * n); sec = circle(r, seg(10, 6)); Q = K * np.interp(t, [t[i0], 1], [.70, 1.0])[:, None]; E = np.repeat(np.stack([np.cos(a), a * 0, np.sin(a)], 1), len(sec), 0)
    def hug(m, lo): m.V = m.V + E * np.maximum(np.repeat(lo, len(sec)) - (m.V * E).sum(1), 0)[:, None]; return m # no whorl grows through the axis: that turned it inside out
    m = hug(sweep(c, sec, BONE, BONE, Y, K, ends=(1, 0), crease=70), t * 0 + .003).dye("#E3B58C"); m.tint(lambda V: (.80 + .20 * np.sin(V[:, 1] * 130) ** 2)[:, None] * np.ones(3)); inn = sweep(c[i0:], sec, BONE, BONE, Y, Q[i0:], ends=(1, 0), crease=70); inn.V = hug(sweep(c, sec, BONE, BONE, Y, Q, ends=(0, 0)), np.interp(t, [t[i0], 1], [.012, .003])).V[i0 * len(sec):]; inn.dye("#F09A8E").flip() # the pink throat
    k = []
    for s in np.linspace(.70, .965, 6 if not far() else 3): j_ = int(s * n); e = np.array([np.cos(a[j_]), .62, np.sin(a[j_])]); p = c[j_] + e * r * g[j_] * .80; k.append(tooth([p, p + unit(e) * .017 * g[j_] + [0, .004, 0], p + unit(e) * .030 * g[j_] + [0, .010, 0]], .0125 * g[j_], sides=5, n=2).dye("#F0CFA8"))
    e = np.array([np.cos(a[-1]), 0, np.sin(a[-1])]); tail = sweep(bez([(0, -.045, 0), (e * .010 + [0, -.090, 0]), (e * .022 + [0, -.128, 0])], 5), circle(.030, 8), BONE, BONE, X, [1.0, .72, .45, .28, .16], crease=70).dye("#E3B58C"); return mid(join(m, inn, k, tail, wrap(tail, (e * .012 + [0, -.092, 0]), Y, .0042, 4, .1, 9, tail=(1, 0, 0), loose=True)))


# ---------------------------------------------------------------- adrift

@model("chum_bag", "adrift", lod=.4, ao=.3, ground=None, k=1.4)
def _(): # a tied gut full of everything you owned
    S = sculpt([-.36, -.32, -.32], [.36, .40, .32], .016, (sdf.ell((0, -.04, 0), (.25, .20, .22)), 0), (sdf.ell((.12, -.07, .08), (.14, .13, .13)), .06), (sdf.ell((-.13, -.02, -.05), (.14, .15, .14)), .06), (sdf.ell((-.04, -.10, .13), (.12, .10, .10)), .05), (sdf.tube([(0, .12, 0), (.01, .20, 0), (.0, .245, .01)], [.10, .050, .055]), .06), (sdf.ell((.02, .30, .01), (.085, .055, .075)), .03)); m = clay(S, 700, FLESH, 80, .9).tint(lambda V: np.stack([.78 + .22 * np.clip(fbm(V * 7, 1, 2) + .5, 0, 1), .62 + .3 * np.clip(fbm(V * 7 + 3, 1, 2) + .5, 0, 1), .60 + .25 * np.clip(fbm(V * 7 + 3, 1, 2) + .5, 0, 1)], 1)); v = [sweep(bez(np.array(p), 9), circle(.0095, 5), FLESH, FLESH, Y, np.linspace(1.3, .4, 9)).tint(.45) for p in ([(.02, .19, .05), (.10, .10, .16), (.20, -.02, .17), (.16, -.14, .14)], [(-.03, .19, .04), (-.13, .12, .14), (-.20, .0, .12), (-.12, -.14, .16)], [(.0, .19, -.05), (.05, .06, -.215), (-.08, -.08, -.20)])]
    gut = sweep(bez([(-.02, .23, .05), (-.10, .20, .12), (-.20, .10, .17), (-.26, -.04, .13), (-.22, -.14, .16), (-.12, -.16, .25), (.0, -.13, .24)], seg(16, 6) + 1), circle(.024, 7, .12), FLESH, FLESH, Y, 1).tint((1, .80, .76)); return join(m, v, gut, wrap(m, (.005, .205, 0), Y, .0125, 4, .13, 12, tail=(1, 0, 1)), bone((.06, .22, -.02), (.19, .40, -.06), .020, 90), tooth([(-.24, .02, -.10), (-.30, .08, -.13), (-.34, .17, -.12)], .020, sides=6, n=4), stone((.05, .035, .045), 30, skin=BONE, soft=.6).move(.20, .055, .10).tint((1, .9, .7)))


def crate_(w, h, d, open_=False, fr=PLANK, k=3):
    o = []; t = .022; col = lambda: aged(.60)
    for s in (-1, 1): o += [plank((-w / 2, -h / 2 + (i + .5) * h / k, s * (d / 2 - t / 2)), (w / 2, -h / 2 + (i + .5) * h / k, s * (d / 2 - t / 2)), h / k - .006, t, up=Z * s).tint(col()) for i in range(k)] + [plank((s * (w / 2 - t / 2), -h / 2 + (i + .5) * h / k, -d / 2 + t), (s * (w / 2 - t / 2), -h / 2 + (i + .5) * h / k, d / 2 - t), h / k - .006, t, up=X * s).tint(col()) for i in range(k)]
    o += [plank((-w / 2 + .004, y, -d / 2 + (i + .5) * d / k), (w / 2 - .004, y, -d / 2 + (i + .5) * d / k), d / k - .006, t, up=Y * np.sign(y)).tint(col()) for i in range(k) for y in (h / 2 - t / 2, -h / 2 + t / 2)]
    for sx in (-1, 1):
        for sz in (-1, 1): o.append(plank((sx * (w / 2 - .022), -h / 2 - .008, sz * (d / 2 + .010)), (sx * (w / 2 - .022), h / 2 + .008, sz * (d / 2 + .010)), .055, .022, up=Z * sz).tint(.72)); o += [nail((sx * (w / 2 - .022), y * h, sz * (d / 2 + .0215)), Z * sz, .007) for y in (-.36, 0, .36)] if not far() else []
    for sz in (-1, 1): L = np.hypot(w - .13, h - .10); o.append(plank((-(w / 2 - .055), -(h / 2 - .04) * sz, sz * (d / 2 + .009)), ((w / 2 - .055), (h / 2 - .04) * sz, sz * (d / 2 + .009)), .050, .018, up=Z * sz).tint(.70))
    return o
@model("flotsam_crate", "adrift", lod=.35, ao=.3, ground=None)
def _(): o = join(crate_(.62, .50, .50)); return {"": join(o, wrap(o, (.16, 0, 0), X, .011, 2, 1, 16, tail=(0, 1, .2)), leaf(arch((-.20, .255, .1), 200, 10, .30, 3, 5), [.03, .04, .04, .03, .02, .004], .2, tint0=(.8, .8, .4), tint1=(.8, .8, .4), wind=(0, .2)), [lathe([(.022, 0), (.016, .014), (.008, .018)], 7, BONE, 50, ends=(0, 1), cap=GLASS).tint(.85).rot(0, 0, -90).move(.33, y, z) for y, z in ((-.12, .1), (-.16, .06), (-.10, .04), (-.17, .13))]), "col": crate((-.31, -.25, -.26), (.31, .25, .26))}
def barrel(r=.24, h=.70, n=14):
    y = np.array([-1, -.96, -.62, -.2, .2, .62, .96, 1.0]) * h / 2; b = lambda q: r * (1 - .20 * (2 * q / h) ** 2); m = lathe([(b(q), q) for q in y] + [(b(h / 2) - .022, h / 2), (b(h / 2) - .026, h / 2 - .030), (0, h / 2 - .030)], n, PLANK, 24); k = seg(n, 6); m.C[:] *= np.tile(State.rng.uniform(.62, 1, k), 11)[:, None]; base = lathe([(0, -h / 2 + .03), (b(h / 2) - .026, -h / 2 + .03), (b(h / 2) - .022, -h / 2), (b(h / 2), -h / 2)], n, PLANK, 24).tint(.7); hoop = lambda q, w=.040: lathe([(b(q - w / 2) + .001, q - w / 2), (b(q - w / 2) + .007, q - w / 2), (b(q + w / 2) + .007, q + w / 2), (b(q + w / 2) + .001, q + w / 2)], n, RUST, 30)
    return [m, base] + [hoop(q * h) for q in (-.40, -.17, .17, .40)] + ([rivet((0, q * h, b(q * h) + .006), Z, .009, IRON) for q in (-.40, -.17, .17, .40)] if not far() else [])
@model("flotsam_barrel", "adrift", lod=.4, ao=.25, ground=None)
def _(): return {"": join(barrel(), rope([(-.24, .06, .02), (-.20, .0, .19), (0, -.03, .262), (.20, .01, .18), (.245, .08, 0)], .012, 8, 5), lathe([(.020, 0), (.018, .016), (.012, .020)], 7, DRIFT, 40, ends=(0, 1)).move(.08, .318, .05)), "col": hull(join(barrel()).V, 40)}
