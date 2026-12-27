"""The camp every game opens on, the frames the interface is held in, and the marks of the Marigold that turn up on all her salvage."""
from kit import *
from raft import pole
from plants import aim, arch, coconut as nut
from rocks import weather, _ring
from items import crate_

CORAL, CREAM, TEAL, GOLD, BURNT = "#C8412F", "#EADFC6", "#3E8088", "#E08A2C", "#2A1A10"


# ---------------------------------------------------------------- paint: letters and signs on any surface

GLYPH = dict(M=[[(0, 0), (0, 1), (.5, .36), (1, 1), (1, 0)]], A=[[(0, 0), (.5, 1), (1, 0)], [(.2, .30), (.8, .30)]], R=[[(0, 0), (0, 1), (.72, 1), (1, .84), (1, .64), (.72, .48), (0, .48)], [(.50, .48), (1, 0)]], I=[[(0, 0), (0, 1)]],
             G=[[(1, .80), (.74, 1), (.26, 1), (0, .76), (0, .24), (.26, 0), (.74, 0), (1, .22), (1, .46), (.56, .46)]], O=[[(.26, 0), (0, .24), (0, .76), (.26, 1), (.74, 1), (1, .76), (1, .24), (.74, 0), (.26, 0)]], L=[[(0, 1), (0, 0), (.95, 0)]], D=[[(0, 0), (0, 1), (.6, 1), (1, .72), (1, .28), (.6, 0), (0, 0)]])


def rails(P, w):
    """The two edges of a brush stroke through P, mitred at its corners."""
    P = np.asarray(P, float); d = unit(np.diff(P, axis=0)); shut = np.allclose(P[0], P[-1]); a, b = np.concatenate([d[-1:] if shut else d[:1], d]), np.concatenate([d, d[:1] if shut else d[-1:]]); n = lambda q: np.stack([-q[:, 1], q[:, 0]], 1); m = unit(n(a) + n(b)); m = m / np.maximum((m * n(a)).sum(1, keepdims=True), .5) * w / 2; return P + m, P - m


def lettering(text, h, bold=.20, gap=.17):
    """Strokes of a word h metres tall, centred on the origin."""
    o, x = [], 0.0
    for c in text:
        w = dict(M=.78, I=0.0).get(c, .52); o += [rails((np.array(q, float) * [w, 1 - bold] + [x + bold / 2, bold / 2 - .5]) * h, bold * h) for q in GLYPH[c]]; x += w + bold + gap
    s = np.array([(x - gap) * h / 2, 0]); return [(l - s, r - s) for l, r in o]


def paint(shapes, onto, colour, skin=BONE):
    """Flat work, x right and y up as its reader sees it, laid on a surface: strokes from rails(), or outlines. onto(xy) gives points just clear of the surface."""
    V, F, n = [], [], 0
    for s in shapes:
        if isinstance(s, tuple): m = len(s[0]); i = np.arange(m - 1); v = np.concatenate(s); f = np.concatenate([np.stack([i + m, i + m + 1, i + 1], 1), np.stack([i + m, i + 1, i], 1)])
        else: v = np.asarray(s, float); f = ears(v)
        V.append(v); F.append(f + n); n += len(v)
    q = np.concatenate(V); F = np.concatenate(F); return M(onto(q), F, (q * [1, -1])[F], skin, 80).dye(colour)


def flat(x=0, y=0, z=0, turn=0, face=Z):
    """A surface for paint(): the plane through a point, facing along `face`, its own up as near to +Y as can be."""
    f = unit(np.asarray(face, float)); r = unit(np.cross(Y if abs(f[1]) < .9 else -Z, f)); u = np.cross(f, r); c, s = np.cos(np.radians(turn)), np.sin(np.radians(turn)); return lambda q: np.array([x, y, z]) + (q[:, :1] * c - q[:, 1:] * s) * r + (q[:, :1] * s + q[:, 1:] * c) * u


def polar(r, a): return [np.cos(a) * r, np.sin(a) * r]
def emblem(r, onto, petal=GOLD, heart="#7A2E1E", n=8):
    """The house flag of the Marigold Line: a flower with eight blunt petals."""
    P = [np.array([polar(r * k, a + d) for k, d in ((.36, -.26), (.80, -.33), (1, -.14), (1, .14), (.80, .33), (.36, .26))]) for a in np.arange(n) * 2 * np.pi / n + .2]; return join(paint(P, onto, petal), paint([np.array([polar(r * .29, a) for a in np.arange(8) * np.pi / 4])], onto, heart))


def pennant(p, d, L, w, colour, wind=.7): p, d = np.asarray(p, float), unit(np.asarray(d, float)); return leaf(np.array([p, p + [0, -L * .45, 0] + d * j(.03), p + [0, -L, 0] + d * j(.06)]), [w, w * .62, .012], .06, np.cross(d, Y), CLOTH, wind=(0, wind), mid=False).dye(colour)


# ---------------------------------------------------------------- the mast

def _ensign(u, v, W=1.12, H=1.05):
    """The ship's flag hanging from the boom by its edge, torn off short below. u across, v down."""
    u, v = np.asarray(u, float), np.asarray(v, float); cut = np.interp(u, np.linspace(0, 1, 9), [.96, .72, 1.0, .80, .94, .62, .74, .50, .66]); q = v * cut; return np.stack([(u - .5) * W * (1 - .05 * q), -H * q - .035 * np.sin(np.pi * u * 4) ** 2 * (1 - q), .07 * np.sin(u * 8.5 + 1.2) * q + .035 * np.sin(u * 17 + q * 3) * q], -1)


def buoy(R=.27, r=.072):
    """A lifebuoy: canvas over cork, four red quarters, a grab line."""
    o = []
    for i in range(8): a = np.linspace(0, 1, seg(3 if i % 2 else 2) + 1) * (.95 if i % 2 else .62) + (i // 2) * np.pi / 2 + (.62 if i % 2 else 0); o.append(sweep(np.stack([np.cos(a) * R, np.sin(a) * R, a * 0], 1), circle(r * (1.0 if i % 2 else 1.05), seg(8, 5)) * [1, .82], CLOTH, CLOTH, Z, ends=(0, 0) if i % 2 else (1, 1), crease=80).dye(CREAM if i % 2 else CORAL).tint(rnd(.85, 1)))
    if not far(): o += [rope([(np.cos(a) * (R + r) * k, np.sin(a) * (R + r) * k, .01) for a, k in ((b, 1.02), (b + .4, 1.13), (b + 1.1, 1.13), (b + 1.57, 1.02))], .0085, 4, 4) for b in np.arange(4) * np.pi / 2 + .31]
    return join(o)


@model("camp_mast", "camp", lod=.35, ao=.6)
def _():
    ax = lambda y: np.array([.012 * y * y, y, -.020 * y]); rad = lambda y: .165 - .0095 * y; B, zf = np.array([.03, .86, .245]), .245     # B: the screen's frame, low enough for an ape to read and poke
    m = splinter(log([ax(-.5), ax(1.2), ax(3.0), ax(4.95)], rad(0), rad(4.95), 8, 11, DRIFT, lump=.03, bevel=0), Y, .62); top = ax(4.75); o = [m]
    o += [tooth([top + [x * .8, -.55, z * .8], top + [x * 1.1, h * .4, z], top + [x * 1.25, h, z * 1.2]], .034, sides=4, n=2, skin=PLANK).tint(.9) for x, z, h in ((.05, .03, .52), (-.04, -.05, .40), (-.03, .06, .27), (.02, -.02, .60))]
    o += [lathe([(rad(y) + .002, -w), (rad(y) + .014, -w + .008), (rad(y) + .014, w - .008), (rad(y) + .002, w)], 11, RUST, 40).stand(ax(y), ax(y + .1) - ax(y)) for y, w in ((2.50, .045), (3.16, .035), (4.70, .05))]
    # foot: rammed stones and two raking struts
    for i in range(7): a = i * .9 + .3; s = rnd(.13, .20); o.append(weather(stone((s * 1.15, s * .8, s), 44).rot(j(20), rnd(0, 360), j(20)).move(np.sin(a) * .34, s * .30, np.cos(a) * .32), .75, 2))
    st = [pole([(s * .95, -.18, -.95), (s * .10, 2.30, -.17)], .055, .046, 2, 8) for s in (-1, 1)]; o += st + [wrap([m] + st, (.05, 2.12, -.10), Y, .015, 4, .4, 14, tail=(1, 0, -1))]
    # the boom, snapped, with the ship's flag and a tackle still on it
    bm = splinter(pole([(-1.72, 3.38, .15), (0, 3.52, .165), (1.36, 3.74, .15)], .066, .052, 4, 9), (1, .15, 0), .22); o += [bm, cross([m, bm], (.13, 3.53, .04), X, Y, .019, 3, .4, 13, tail=(-1, 0, .3))]
    F = np.array([-1.00, 3.375, .165]); T_ = rot(0, 0, 4.0); n = seg(12, 4); v, u = np.meshgrid(np.linspace(1, 0, seg(8, 3) + 1), np.linspace(0, 1, n + 1), indexing="ij"); fl = sheet(_ensign(u, v), CLOTH, leaf=True).dye(CORAL); fl.W = (v ** 1.3 * .55).ravel(); o.append(fl.turn(T_).move(F))
    if not far():
        def on(s): # the flower, sewn to both faces of the cloth
            def q(p): a, b = p[:, 0] / 1.12 + .47, .42 - p[:, 1] / 1.05; k = np.interp(a, np.linspace(0, 1, 9), [.96, .72, 1.0, .80, .94, .62, .74, .50, .66]); b = b / k; e = 1e-3; c = _ensign(a, b); nn = unit(np.cross(_ensign(a + e, b) - c, _ensign(a, b - e) - c)); return (c + nn * .009 * s) @ T_.T + F
            return q
        f, b = emblem(.27, on(1), CREAM, GOLD), emblem(.27, on(-1), CREAM, GOLD); b.flip(); f.W[:] = b.W[:] = .16; o += [f, b]
        o += [wrap([bm], (x, 3.52 + .085 * x - (.012 if x < 0 else 0), .16), X, .0095, 1, .16, 8, also=[(x, 3.40 + .075 * x, .17)]) for x in (-1.52, -1.26, -1.0, -.74, -.48)]
    H = np.array([1.12, 3.66, .165]); o += [wrap([bm], H, X, .013, 3, .14, 9), rope([H, H - [0, .30, 0]], .012, 1, 5, True), slab([(np.cos(a) * .062, np.sin(a) * .088) for a in np.arange(8) * np.pi / 4], .075, .012, PLANK).tint(.75).move(H - [0, .36, 0]), sweep(bez([H - [0, .43, 0], H - [0, .52, 0], H - [.045, .60, 0], H - [0, .655, 0], H - [-.055, .61, 0]], seg(8, 4)), circle(.0125, 6), IRON, IRON, Z, np.linspace(1.1, .5, seg(8, 4)))]
    o.append(buoy().rot(6, 14, 24).move(H - [.0, .93, -.005]))
    # what is left of the crow's nest
    c = ax(3.95); o += [plank(c + [-.44, 0, z], c + [.44, 0, z], .19, .035).tint(aged(.7)) for z in (-.26, .245)] + [plank(c + [x, .034, -.40], c + [x, .034, .40], .12, .03).tint(aged(.7)) for x in (-.24, .25)]; o += [pole([c + [s * .36, -.03, .02], c + [s * .11, -.42, .02]], .026, n=1, sides=6) for s in (-1, 1)]
    S = []
    for i, h in enumerate((.58, .57, .60, .55, .30, None, .22, .52, .59, .57, .58)): # staves; the weather side is gone
        if h is None: continue
        a = i / 11 * 2 * np.pi + .5; d = np.array([np.sin(a), 0, np.cos(a)]); p = sweep([c + d * .375 + [0, -.03, 0], c + d * .425 + [0, h, 0]], oblong(.222, .028, .009), PLANK, END, d).tint(aged(.62)); S.append(splinter(p, Y, .12) if h < .4 else p)
    o += S + [wrap(S, c + [0, y, 0], Y, .013, 2, .7, 18) for y in (.07, .43)]
    if not far(): o += [pole([ax(y) + [-s * .10, 0, .02], ax(y) + [s * .31, .02, .03]], .024, .021, 1, 6).tint(.85) for y, s in ((2.72, 1), (3.02, -1), (3.30, 1), (3.70, -1))]
    # stays: they hold the mast up and carry what the wind left of the signal flags
    for e, nf in (((-2.45, .06, -1.35), 6), ((2.35, .04, -1.55), 4)):
        e = np.array(e); a = ax(4.62); P = [a, (a + e) / 2 - [0, .16, 0], e]; o += [rope(P, .0125, 8, 4), pole([e + [e[0] * .05, -.25, 0], e + [e[0] * .03, .20, -.02]], .034, .028, 1, 6), wrap(None, e, Y, .011, 3, 1, 8, also=[e + [np.cos(q) * .03 + e[0] * .04, 0, np.sin(q) * .03] for q in range(6)])]
        q = bez(P, 60); o += [pennant(q[int(k * 59)], e - a, .30, .21, (CORAL, CREAM, TEAL, GOLD)[i % 4]) for i, k in enumerate(np.linspace(.12, .68, nf))]
    o += [wrap([m], ax(4.60), Y, .014, 3, .3, 11), rope([a + [.10, -.05, .10], a + [.20, -.45, .16], a + [.17, -.95, .15], a + [.24, -1.15, .18]], .011, 6, 4)]
    # her name board, prised off the bridge
    nb = join(splinter(plank((-.70, 0, 0), (.66, 0, 0), .215, .036, up=Z, worn=.6, n=1, skin=DRIFT).dye(TEAL), X, .10), None if far() else paint(lettering("MARIGOLD", .128), flat(-.05, .002, .0195), CREAM), None if far() else [nail((x, y, .019), Z, .012) for x in (-.62, .56) for y in (-.05, .05)]).rot(0, 0, -3.5).move(.05, B[1] + .87, .165); o.append(nb)
    # the board itself: hull planks on two battens in a lashed frame that stands proud of the face
    W, Hh = .85, .525; b = []; y = -.585
    for i, w in enumerate((.25, .225, .24, .22, .235)): p = plank((-.92 + j(.02), y + w / 2, -.02), (.92 + j(.02), y + w / 2, -.02), w - .008, .038, up=Z, worn=.5, skin=DRIFT if i in (1, 4) else PLANK).tint(aged(.68, .95)); y += w; b.append(p.dye(TEAL).tint(.85) if i == 1 else p)
    b += [plank((x, -.62, -.062), (x, .62, -.062), .12, .045, up=-Z).tint(.75) for x in (-.55, .55)]; b += [nail((x + j(.01), q, .0), Z, .013) for x in (-.55, .55) for q in (-.50, -.24, 0, .23, .45)] if not far() else []
    fr = [pole([(-1.02, s * (Hh + .040), .036), (0, s * (Hh + .043), .040), (1.02, s * (Hh + .038), .036)], .038, .035, 3, 8) for s in (-1, 1)] + [pole([(s * (W + .040), -.68, .030), (s * (W + .042), 0, .026), (s * (W + .038), .68, .030)], .036, .033, 2, 8) for s in (-1, 1)]; b += fr
    b += [cross([fr[k], fr[2 + i]], (sx * (W + .04), sy * (Hh + .04), .030), X, Y, .0115, 2, .11, 9, tail=(sx * .4, -1, 0) if (sx, sy) == (1, -1) else False) for k, sy in enumerate((-1, 1)) for i, sx in enumerate((-1, 1))]
    return {"": join(o), "board": (join(b), tuple(B)), "col": [hull(m.V[m.V[:, 1] < 4.6], 30), crate(B - [1.0, .68, .10], B + [1.0, .68, .07]), crate(c - [.44, .04, .44], c + [.44, .55, .44]), hull(bm.V, 16)]}


# ---------------------------------------------------------------- the rest of the camp

@model("camp_shelter", "camp", lod=.35, ao=.9)
def _():
    F = [pole([(s * 1.52, -.35, .98), (s * 1.47, .9, .93), (s * 1.44, 2.02, .90)], .056, .046, 3, 8) for s in (-1, 1)]; B = [pole([(s * 1.53, -.3, -1.20), (s * 1.50, .66, -1.17)], .046, .040, 1, 7) for s in (-1, 1)]
    rg = pole([(-1.90, 1.83, .905), (0, 1.79, .89), (1.88, 1.86, .90)], .050, .043, 4, 8); ev = pole([(-1.78, .50, -1.175), (0, .47, -1.18), (1.80, .49, -1.165)], .041, .035, 3, 7); sd = [pole([(s * 1.50, 1.90, 1.02), (s * 1.53, .42, -1.32)], .036, n=2, sides=7) for s in (-1, 1)]; o = F + B + [rg, ev] + sd
    o += [cross([F[i], rg], (s * 1.445, 1.84, .90), X, Y, .0115, 3, .16, 11, tail=(s, 0, 1)) for i, s in enumerate((-1, 1))] + [cross([B[i], ev], (s * 1.505, .49, -1.17), X, Y, .010, 2, .14, 9) for i, s in enumerate((-1, 1))]
    # a hatch cover's canvas, thrown over and weighed down
    n = 13; v, u = np.meshgrid(np.linspace(0, 1, n), np.linspace(-1, 1, n), indexing="ij"); k = [0, 2 / 12, 10 / 12, 1]; G = np.stack([u * (1.40 + .10 * (1 - v)), np.interp(v, k, [.03, .545, 1.885, 1.50]), np.interp(v, k, [-1.66, -1.22, .90, 1.00])], -1); G[1, :, 1] += .02
    fx = np.zeros((n, n), bool); fx[2], fx[10] = True, True; fx[0, [0, 4, 8, 12]] = True; G = drape(G, fx, slack=1.004, steps=90); G[-1, :, 1] += .10 * np.abs(np.sin(u[0] * 5.2)) * (1 - .6 * np.abs(u[0])); G[12, 9:12, 1] += [.07, .16, .05]
    pt = lambda a, b: (lambda i, q, fi, fq: G0[i, q] * (1 - fi) * (1 - fq) + G0[i + 1, q] * fi * (1 - fq) + G0[i, q + 1] * (1 - fi) * fq + G0[i + 1, q + 1] * fi * fq)(*(lambda A, C: (np.minimum(A.astype(int), n - 2), np.minimum(C.astype(int), n - 2), (A - np.minimum(A.astype(int), n - 2))[..., None], (C - np.minimum(C.astype(int), n - 2))[..., None]))(np.asarray(a, float) * (n - 1), np.asarray(b, float) * (n - 1))); G0 = G
    Gd = G[::2, ::2] if far() else G; vd = v[::2, ::2] if far() else v; c = sheet(Gd, CLOTH, leaf=True).dye("#5E9C9E"); c.W = np.where(vd > .84, (vd - .84) / .16 * .5, .05).ravel(); c.tint(lambda V: (.80 + .20 * np.clip(.6 + fbm(V * 1.6 + 3, 1, 3), 0, 1))[:, None] * np.array([1, .99, .95])); o.append(c)
    if not far():
        for a, b, s, t in ((.62, .30, .13, "#C9B98E"), (.38, .72, .10, CORAL)): p, q = np.meshgrid(np.linspace(-1, 1, 4), np.linspace(-1, 1, 4), indexing="ij"); A, C = a + p * s * .9 + q * .02, b + q * s - p * .015; e = 1e-2; P = pt(A, C); N = unit(np.cross(pt(A, C + e) - P, pt(A + e, C) - P)); N = N * np.sign(N[..., 1:2]); o.append(sheet(P + N * .010, CLOTH, leaf=True).dye(t))
        o.append(rope([pt(1.0, x) for x in np.linspace(0, 1, 13)], .011, 12, 4, True)); o += [wrap([rg], (x, 1.83, .90), X, .0095, 2, .12, 8, also=[pt(.80, x / 2.86 + .5), pt(.89, x / 2.86 + .5)]) for x in (-1.2, -.6, 0, .62, 1.2)]
    o += [weather(stone((s * 1.2, s * .75, s), 40).rot(j(12), rnd(0, 360), j(12)).move(x, s * .5, -1.60 + j(.05)), .75, 2) for x, s in ((-1.38, .17), (-.52, .13), (.50, .15), (1.42, .18))]
    for s in (-1, 1): e = np.array([s * 2.30, .04, 1.95]); o += [rope([(s * 1.44, 1.94, .92), (s * 1.95, .90, 1.48), e], .011, 4, 4), pole([e + [s * .06, -.2, .07], e + [-s * .02, .15, -.02]], .030, .026, 1, 6), wrap([F[(s + 1) // 2]], (s * 1.44, 1.94, .90), Y, .010, 3, .1, 8)]
    # a bed of fronds, a bedroll, coconuts out of the crabs' reach, and the days counted on a board
    for i in range(seg(13)): x = -1.05 + (i % 7) * .24 + j(.05); z = -.95 + (i // 7) * .22; L = rnd(1.15, 1.45); o.append(leaf(np.array([(x, .05 + i * .004, z), (x + j(.06), .085 + i * .004, z + L * .5), (x + j(.12), .04 + i * .003, z + L)]), [.10, .27, .03], .12, wind=(0, 0)).dye(pick('#7F8A45', '#8E8A4C', '#6F7F3E')))
    br = sweep([(-1.08, .20, -.80), (-.30, .20, -.83)], circle(.115, 10, .08), CLOTH, CLOTH, Y, 1, 0, .02, crease=70).dye("#B8573B"); o += [br] + [wrap([br], (x, .20, -.81), X, .010, 2, .2, 9) for x in (-.88, -.50)]
    o += [nut((x, y, z), .095) for x, y, z in ((.86, 1.40, .80), (.98, 1.34, .86), (.85, 1.30, .90))] + [rope([(.90, 1.80, .89), (.90, 1.40, .85)], .009, 1, 4, True)] if not far() else []
    tb = plank((-1.72, 1.16, 1.00), (-1.16, 1.20, 1.00), .24, .028, up=Z).tint(.95); o += [tb, wrap([F[0], tb], (-1.462, 1.18, .97), X + Y, .008, 2, .2, 9)]
    if not far(): o.append(paint([rails(np.array([(x + k * .024, -.035 + j(.006)), (x + k * .024 + j(.006), .035)]) + [0, y], .008) for x in (-.23, -.10, .09) for y in (-.052, .052) for k in range(4) if not (x > 0 and y < 0 and k > 1)] + [rails(np.array([(x - .016, y - .02), (x + .088, y + .022)]), .008) for x in (-.23, -.10, .09) for y in (-.052, .052) if not (x > 0 and y < 0)], flat(-1.44, 1.18, 1.0165, 4), BURNT, DRIFT))
    return {"": join(o), "col": [hull(p.V, 14) for p in F + B] + [hull(np.concatenate([G[2], G[10], G[10] - [0, .05, 0]]), 40), crate((-1.4, 0, -1.78), (1.55, .28, -1.42))]}


@model("camp_crate", "camp", lod=.35, ao=.35)
def _():
    w, h, d = .82, .60, .62; o = [m.move(0, h / 2, 0) for m in crate_(w, h, d, k=2)]
    for s in (-1, 1): # rope handles, and the line's flower stencilled under them
        o.append(rope([(s * (w / 2 - .01), .47, -.12), (s * (w / 2 + .035), .43, -.09), (s * (w / 2 + .05), .37, 0), (s * (w / 2 + .035), .43, .09), (s * (w / 2 - .01), .47, .12)], .013, 6, 5))
        if not far(): o += [emblem(.165, flat(s * (w / 2 + .002), .225, 0, 12 * s, X * s), CORAL, CREAM), ball(.024, 6, 3, ROPE).move(s * (w / 2 + .004), .47, -.12), ball(.024, 6, 3, ROPE).move(s * (w / 2 + .004), .47, .12)]
    b = join(o); g = (np.abs(b.V[:, 1]) < .16); b.C[g] *= (.72 + .28 * smooth(-.01, .16, b.V[g, 1]))[:, None]; b = b.rot(0, 0, 2.2).move(0, -.035, 0)
    if not far(): b = join(b, [rope([(.05 + np.cos(a) * r, .585 + .034 * i, .02 + np.sin(a) * r) for a in np.linspace(i, i + 6.3, 13)], .0165, 12, 5) for i, r in enumerate((.165, .155, .16))], rope([(.05 + .16, .64, .02), (.24, .625, .20), (.20, .61, .30), (.24, .42, .355), (.20, .30, .345)], .0155, 8, 5))
    return {"": b, "col": crate((-w / 2 - .02, -.04, -d / 2 - .02), (w / 2 + .02, h, d / 2 + .02))}


@model("camp_barrel", "camp", lod=.4, ao=.35)
def _(): # an oil drum with the top cut out, catching rain
    r, h = .292, .86; rib = lambda y: [(r, y - .035), (r + .013, y - .012), (r + .013, y + .012), (r, y + .035)]; P = [(r - .02, 0), (r + .010, .006), (r + .010, .030), (r, .040)] + rib(.30) + rib(.57) + [(r, h - .040), (r + .010, h - .030), (r + .010, h - .004), (r - .006, h), (r - .014, h - .03), (r - .014, .62)]
    n = len(P) - 1; m = lathe(P, 15, RUST, 36, ends=(1, 0), cap=RUST); g = lathe([(0, .735), (r - .012, .74)][::-1], 15, GLASS, 60).tint((.55, .95, 1.0)); band = lambda y0, y1, col: lathe([(r + .0025, y0), (r + .0025, y1)], 15, RUST, 60).dye(col)
    o = [m.tint(lambda V: (.62 + .38 * smooth(0, .3, V[:, 1]))[:, None] * np.where(np.hypot(V[:, 0], V[:, 2]) < r - .008, .45, 1)[:, None] * np.ones(3)), g, band(.345, .525, "#4F9AA0"), band(.62, .80, "#4F9AA0")]
    if not far(): cyl = lambda q: np.stack([np.sin(q[:, 0] / r + .45) * (r + .007), .435 + q[:, 1], np.cos(q[:, 0] / r + .45) * (r + .007)], 1); o.append(emblem(.078, cyl, CREAM, GOLD))
    o = join(o); a = np.arctan2(o.V[:, 0], o.V[:, 2]); k = np.exp(-((a - 1.9) / .42) ** 2 - ((o.V[:, 1] - .60) / .16) ** 2) * .055; o.V -= unit(o.V * [1, 0, 1]) * k[:, None] # a dent
    pl = plank((-.36, h + .013, .10), (.38, h + .013, .02), .15, .026, skin=DRIFT, n=1).tint(.95); cup = lathe([(.015, 0), (.050, .012), (.062, .045), (.058, .052), (.050, .045), (0, .020)], 9, [HUSK, HUSK, HUSK, BONE, BONE], 50).move(.13, h + .026, .05); w = wrap(None, (0, .10, 0), Y, .013, 2, 1, 16, also=[(np.cos(b) * (r + .004), .1, np.sin(b) * (r + .004)) for b in np.arange(14) * .449], tail=(1, 0, 1))
    return {"": join(o, pl, cup, w).rot(1.5, 0, -2.5).move(0, -.03, 0), "col": hull(m.V, 40)}


@model("camp_torch", "camp", lod=.4, ao=.35)
def _(): # the flame sits at y = 1.72
    p = pole([(0, -.35, 0), (.02, .6, .012), (0, 1.36, 0)], .042, .034, 4, 8); o = [p] + [weather(stone((s * 1.15, s * .8, s), 34).rot(j(20), rnd(0, 360), j(20)).move(np.sin(a) * .155, s * .35, np.cos(a) * .15), .75, 2) for a, s in ((.2, .105), (1.4, .09), (2.5, .11), (3.7, .085), (4.9, .10))]
    pr = [pole([(np.sin(a) * .030, 1.22, np.cos(a) * .030), (np.sin(a) * .050, 1.42, np.cos(a) * .050), (np.sin(a) * .108, 1.68 + j(.02), np.cos(a) * .108)], .0165, .0125, 2, 5) for a in np.arange(6) * np.pi / 3]; o += pr # the end split into a claw
    hd = ball(.098, 9, 6, HUSK, 1.12).lump(.012, 12).move(0, 1.60, 0); o += [hd, wrap([p] + pr, (0, 1.265, 0), Y, .0095, 5, .1, 11, tail=(1, 0, .4)), wrap(pr + [hd], (0, 1.53, 0), Y, .0085, 2, .2, 12)]
    o = join(o).tint(lambda V: (1 - .86 * smooth(1.50, 1.70, V[:, 1]))[:, None] * np.ones(3)); em = [stone((.026, .020, .024), 14).dye("#FF7A2A" if i % 2 else "#D2431B").move(np.sin(i * 2.1) * .05, 1.690 + j(.006), np.cos(i * 2.1) * .05) for i in range(6 if not far() else 2)]
    return {"": join(o, em, [leaf(np.array([(.046, 1.265, .012 * k), (.075, 1.20, .02 * k), (.080 + .01 * k, 1.05, .035 * k), (.088, .90 - .06 * k, .05 * k)]), [.05, .062, .058, .03], .12, X, CLOTH, wind=(0, .7), mid=False).dye(CORAL) for k in (-1, 1)]), "col": hull(p.V, 20)}


# ---------------------------------------------------------------- frames for the interface

def grain(m): m.U = m.U[..., ::-1].copy(); return m  # slabs are cut upright: this turns the wood to run across


@model("board_pack", "ui", lod=.45, ao=.05, ground=None, k=2.0)
def _(): # the opening's middle is the origin, the drawn board lies at z = 0
    W, H, WOOD = .74, .46, "#92704C"; x = np.linspace(-1, 1, seg(25, 9)); a, b = W / 2 + .001, H / 2 + .001
    crest = b + .050 + .034 * np.exp(-(x / .26) ** 2) + .0045 * np.cos(x * 24) * (np.abs(x) > .34) + .012 * smooth(.88, .98, np.abs(x)); top = grain(slab(np.concatenate([[(-.462, b), (.462, b)], np.stack([x[::-1] * .468, crest[::-1]], 1)]), .034, .0075, DRIFT)).dye(WOOD)
    foot = -b - .046 - .010 * np.cos(x * 1.57) + .0035 * np.cos(x * 30); bot = grain(slab(np.concatenate([[(.455, -b), (-.455, -b)], np.stack([x * .462, foot], 1)]), .034, .0075, DRIFT)).dye(WOOD).tint(.95)
    y = np.linspace(-1, 1, seg(11, 5)); side = [slab((lambda p: p if s > 0 else (p * [-1, 1])[::-1])(np.concatenate([[(a, -b - .035)], np.stack([a + .046 - .012 * np.exp(-(y / .45) ** 2), y * (b + .038)], 1), [(a, b + .035)]])), .030, .007, DRIFT).dye(WOOD).tint(.9).move(0, 0, -.003) for s in (-1, 1)]
    sl = slab(np.array([(-.41, -.27), (.40, -.272), (.412, -.05), (.405, .27), (-.405, .272), (-.413, .06)]), .012, .003, ROCK).dye("#22333B").move(0, 0, -.0125); o = [top, bot, sl] + side
    fz = flat(0, 0, .0178); tri = lambda x0, y0, w, h: np.array([(x0 - w, y0), (x0 + w, y0), (x0, y0 + h)])
    if not far(): # burnt in with a hot nail: teeth along the top and the foot, waves down the sides
        o += [paint([tri(q, b + .010, .0085, .020) for q in np.arange(-15, 16) * .0262 if abs(q) > .075] + [tri(q, -b - .009, -.0085, -.020) for q in np.arange(-15, 16) * .0262] + [rails([(-.44, b + .036), (-.11, b + .036), (-.075, b + .054)], .0032), rails([(.075, b + .054), (.11, b + .036), (.44, b + .036)], .0032)], fz, BURNT, DRIFT)]
        o += [paint([rails([(s * (a + .017 + .007 * (-1) ** i), q) for i, q in enumerate(np.linspace(k * .085, k * .195, 8))][::k], .0034) for s in (-1, 1) for k in (-1, 1)], flat(0, 0, .0128), BURNT, DRIFT)]
    o += [wrap([side[i]], (s * (a + .02), 0, -.003), Y, .0052, 7, .06, 9, skin=ROPE) for i, s in enumerate((-1, 1))]
    o += [cross([top if sy > 0 else bot, side[i]], (s * (a + .022), sy * (b + .022), -.001), X, Y, .0048, 3, .075, 10, tail=(s, -1, .2) if (s, sy) == (1, -1) else False) for i, s in enumerate((-1, 1)) for sy in (-1, 1)]
    o += [tooth([(q * .30, b + .034, .012), (q * .55, b + .078, .020), (q * 1.0, b + .125 - abs(q) * .55, .016)], .0125, sides=6, n=3) for q in (-.078, -.040, 0, .040, .078)]; o.append(wrap([top], (0, b + .040, 0), X, .0048, 1, .001, 6, also=[(0, b + .02, .024), (0, b + .06, .026), (0, b + .06, -.02), (0, b + .02, -.02)]) if False else rope([(-.070, b + .046, .021), (-.035, b + .058, .034), (0, b + .060, .036), (.035, b + .058, .034), (.070, b + .046, .021)], .0052, 8, 5))
    for q in (-.235, .235): # the straps it hangs in the pack by
        o += [sweep(bez([(q, -.10, -.026), (q, .15, -.026), (q, b + .045, -.024), (q, b + .068, 0), (q, b + .030, .021)], seg(9, 5)), oblong(.030, .0055, .0015), HIDE, HIDE, Z, crease=60), lathe([(.0045, -.021), (.0082, -.016), (.0060, 0), (.0082, .016), (.0045, .021)], 7, BONE, 60, ends=(1, 1), cap=BONE).rot(0, 0, 90).move(q, b + .034, .027)]
    return {"": join(o)}


@model("wrist_watch", "ui", lod=.45, ao=.012, ground=None, k=4.0)
def _(): # the arm runs along X through the origin; the dial looks along +Z with twelve o'clock at +Y
    R, zf = .042, .0565; n = seg(32, 12); a = np.arange(n) * 2 * np.pi / n; rb = np.where(np.arange(n) % 2, 1.0, .925)
    ring = np.stack([np.stack([np.cos(a) * r * k, np.sin(a) * r * k, np.full(n, z)], 1) for r, z, k in ((.0285, -.0122, 1), (.0335, -.0110, 1), (.0372, -.0030, rb), (.0355, .0030, rb ** .7), (.0305, .0052, 1), (.0278, .0028, 1), (.0276, -.0020, 1))]); m = len(ring); F = grid(n, m); V = ring.reshape(-1, 3); uv = np.stack([np.tile(a * .034, m), np.repeat(np.arange(m) * .006, n)], 1); U = uv[F]; U[..., 0] = np.where(np.ptp(U[..., 0], axis=1, keepdims=True) > .1, np.where(U[..., 0] < .05, U[..., 0] + 2 * np.pi * .034, U[..., 0]), U[..., 0]); sh = M(V, F, U, BONE, 50).dye("#F0C3A4"); sh.C[2 * n:3 * n] *= np.where(np.arange(n) % 2, 1, .62)[:, None]; sh.C[3 * n:4 * n] *= np.where(np.arange(n) % 2, 1, .74)[:, None]
    back = lathe([(.0332, -.0115), (.018, -.0170), (0, -.0175)][::-1], 16, BONE, 60).dye("#D9A183").rot(90); o = [sh.move(0, 0, zf), back.rot(0).move(0, 0, zf)]
    arc = lambda r, x, lo=.60, k=13: np.array([(x, np.sin(q) * r, np.cos(q) * r) for q in np.linspace(lo, 2 * np.pi - lo, seg(k, 7))]); st = sweep(arc(R + .0010, 0), oblong(.026, .0034, .0008), HIDE, HIDE, Z, crease=60); o.append(st)
    o += [rope(arc(R + .0032, x, .62, 15), .0032, seg(15, 7) - 1, 5, True) for x in (-.0125, .0125)]; o += [wrap(None, (0, s * .0262, .0375), (0, s * .75, -.66), .0024, 4, 1, 9, also=[(x, s * .0262 + q * .66, .0375 + q * .75 * s * s) for x in (-.0165, .0165) for q in (-.0045, .0050)]) for s in (-1, 1)]
    o += [lathe([(.0022, -.0150), (.0044, -.0115), (.0030, 0), (.0044, .0115), (.0022, .0150)], 7, BONE, 60, ends=(1, 1), cap=BONE).rot(0, 0, 90).move(0, .004, -R - .0065), rope([(-.0125, -.004, -R - .003), (0, .004, -R - .0098), (.0125, .012, -R - .003)], .0022, 5, 4)] # a toggle closes it
    o += [lathe([(.0052, 0), (.0062, .0025), (.0046, .0050), (.0048, .0065), (.0030, .0092), (.0008, .0125)], 8, BONE, 40).dye("#E9A48E").rot(0, 0, -90).move(.0345, 0, zf - .002), ball(.0032, 7, 4, BONE).dye(CORAL).move(0, .0327, zf + .0046)] + [ball(.0019, 5, 3, BONE).dye(CREAM).move(np.cos(q) * .0327, np.sin(q) * .0327, zf + .0046) for q in (0, np.pi, -np.pi / 2)]
    f = lathe([(0, .0), (.020, -.0002), (.0277, -.0012)][::-1], 24, GLASS, 70).tint(.8); return {"": join(o), "face": (f.rot(90), (0, 0, zf + .0012))}


@model("build_wheel", "ui", lod=.45, ao=.03, ground=None, k=2.0)
def _(): # a slice of a branch for the palm; its marked face looks along +Z
    R = .067; d = sweep([(0, 0, -.018), (0, 0, 0)], circle(R, 18, .035), BARK, END, Y, [1.0, .97], 0, .0035, crease=60).tint((1, .95, .86)); up = flat(0, 0, .0006); o = [d]
    ringed = lambda r, w, k=24: [rails(np.array([polar(r, q) for q in np.linspace(0, 2 * np.pi, k + 1)]), w)]
    if not far(): o.append(paint(ringed(.0545, .0022) + [np.array([polar(.0525, q - .13), polar(.0525, q + .13), polar(.0435, q)]) for q in np.arange(8) * np.pi / 4 + np.pi / 2] + [rails([polar(.0215, q), polar(.038, q)], .0022) for q in np.arange(8) * np.pi / 4 + np.pi / 8], up, BURNT, DRIFT)); o.append(emblem(.0195, flat(0, 0, .0009), CORAL, CREAM))
    o += [tooth([(np.cos(q) * R * .84, np.sin(q) * R * .84, -.009), (np.cos(q) * R * 1.05, np.sin(q) * R * 1.05, -.008), (np.cos(q) * R * 1.22, np.sin(q) * R * 1.22, -.004)], .0062, sides=5, n=2) for q in np.arange(8) * np.pi / 4 + np.pi / 2]
    o.append(wrap([d], (0, 0, -.009), Z, .0036, 2, .2, 22, tail=(0, -1, 0), loose=True)); o += [sweep(bez([(-.060, y, -.012), (-.046, y, -.034), (0, y * .9, -.046), (.046, y, -.034), (.060, y, -.012)], seg(9, 5)), oblong(.017, .0035, .0010), HIDE, HIDE, Z, crease=60) for y in (-.018, .020)]
    return {"": join(o)}
