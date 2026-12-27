"""What you steer by at sea: the two halves of the Marigold, and what is left of a Leviathan.

Both halves of the ship lie with the break at -Z and the ship's own end at +Z, keel on y = 0, 22 m long. Plating is drawn from a hull function of
a (0 at the break, 1 at the stem or stern) and t (0 keel, 1 rail, more for the raised forecastle), so plates, frames, decks and letters all follow it."""
from scipy.interpolate import PchipInterpolator as Curve
from kit import *
from raft import pole
from plants import arch
from camp import CORAL, CREAM, GOLD, emblem, flat, lettering, paint, polar, rails

PAINT = BONE; HULL, REDLEAD, OXIDE, TAR = "#33707A", "#7E3B2A", "#6E3A22", "#141A1D"  # the bone layer is pale and streaked: under colour it reads as old ship's paint
_T = [0, .13, .24, .31, .38, .48, .75, 1.0, 1.34]
_X, _Y = Curve(_T, [0, 2.2, 3.75, 4.28, 4.52, 4.60, 4.64, 4.66, 4.80]), Curve(_T, [0, .05, .17, .55, 1.2, 2.15, 4.3, 6.45, 8.75])
def rect(w, h): return np.array([(w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2), (-w / 2, -h / 2)])
def ccw(p): return p if (p[:, 0] * np.roll(p[:, 1], -1) - np.roll(p[:, 0], -1) * p[:, 1]).sum() > 0 else p[::-1]
def P3(x, y, z): return np.stack(np.broadcast_arrays(x, y, z), -1).astype(float)


def bow(a, t):
    a, t = np.broadcast_arrays(np.asarray(a, float), np.asarray(t, float)); c = np.clip(t, 0, 1); y = _Y(t) + 1.1 * np.abs(a) ** 2.4 * c; k = .36 + .17 * c; f = 1 - np.clip((a - k) / (1 - k), 0, 1) ** (1.7 + .8 * c); return P3(_X(t) * f, y, -11 + (17.3 + 4.7 * np.clip(y / 9, 0, 1.1) ** .55) * a)
def stern(a, t):
    a, t = np.broadcast_arrays(np.asarray(a, float), np.asarray(t, float)); c = np.clip(t, 0, 1); y = _Y(t) + .5 * np.abs(a) ** 2 * c; k = .26 + .50 * smooth(.25, .85, t); u = np.clip((a - k) / (1 - k), 0, 1); return P3(_X(t) * np.maximum(1 - u ** (1.5 + .9 * c), 0) ** (1 - .45 * smooth(.45, .9, t)), y, -11 + (18.2 + 3.8 * smooth(2.4, 5.4, y)) * a)


def patch(fn, side, a, t, lift):
    """Points over a grid of (a, t), pushed out from the hull, ordered so that sheet() faces outboard."""
    e = 1e-3; a1 = np.minimum(a + e, 1); t0 = np.maximum(t - e, 0); N = unit(np.cross(fn(a, t0 + 2 * e) - fn(a, t0), fn(a1, t) - fn(a1 - 2 * e, t)) + [1e-9, 0, 0]); G = (fn(a, t) + N * np.asarray(lift)[..., None]) * [side, 1, 1]; return G[:, ::-1] if side > 0 else G


def grimy(m, sea, k=1.0):
    """Weed and slime up to the tide line, rust weeping down above it."""
    def c(V): d = V[:, 1] - sea(V) - .35 * fbm(V * .9, 1, 2); g = smooth(.45, -.25, d)[:, None] * k; s = (.80 + .28 * fbm(V * [1.3, .25, 1.3] + 5, 1, 3))[:, None].clip(.6, 1); return s * (1 - g) + g * np.array([.50, .62, .36]) * (.75 + .3 * fbm(V * 1.7, 1, 2))[:, None]
    return m.tint(c)


def strip(A, B, out):
    """Closes the gap between two edges with a face that looks along out."""
    m = sheet(np.stack([A, B]), RUST).tint(.7); n = np.cross(m.V[m.F[:, 1]] - m.V[m.F[:, 0]], m.V[m.F[:, 2]] - m.V[m.F[:, 0]]).sum(0)
    return m.flip() if n @ out < 0 else m


def spans(fn, a0, a1, t0, t1, tol):
    """As few steps along a plate as follow the curve of the hull."""
    for n in range(1, 6):
        A = np.linspace(a0, a1, n + 1); q = np.linspace(a0, a1, 31); e = [np.abs(np.stack([np.interp(q, A, fn(A, t)[:, i]) for i in range(3)], 1) - fn(q, t)).max() for t in (t0, t1)]
        if max(e) < tol: break
    return A


def plate(fn, side, a0, a1, t0, t1, colour=None, lift=.05, open_=""):
    """One hull plate: lapped over its neighbours with a worn, rusty rim, dark on the inside. open_ names the edges with no neighbour: a A t T."""
    skin = RUST if colour is None else PAINT; A = spans(fn, a0, a1, t0, t1, .22 if far() else .05); T = [t0, t1]; ln = lambda p: max(np.linalg.norm(p[0] - p[-1]), .1); ea, et = (a1 - a0) * min(.055 / ln(fn(np.array([a0, a1]), (t0 + t1) / 2)), .3), (t1 - t0) * min(.055 / ln(fn((a0 + a1) / 2, np.array([t0, t1]))), .3)
    if not far(): A = np.concatenate([[a0, a0 + ea], A[1:-1] if len(A) > 2 else [(a0 + a1) / 2], [a1 - ea, a1]]); T = [t0, t0 + et, t1 - et, t1]
    a, t = np.meshgrid(A, T); L = np.zeros(a.shape); L[1:-1, 1:-1] = 0 if far() else lift; m = sheet(patch(fn, side, a, t, L), skin, crease=62)
    if colour is not None:
        k = (.62 * smooth(.02, .5, fbm(m.V * .33 + 11, 1, 2) + j(.12)) + rnd(0, .16, len(m.V)))[:, None]; e = ((L[:, ::-1] if side > 0 else L).ravel() == 0)[:, None] & (not far()); c = dye(PAINT, colour) * rnd(.80, 1.0); o = dye(PAINT, OXIDE); m.C = np.where(e, o * rnd(.6, 1.05), c * (1 - k) + o * k)
    else: m.tint(aged(.66, 1.0))
    a, t = np.meshgrid(A if far() else np.concatenate([[a0], A[2:-2] if len(A) > 5 else A[2:3], [a1]]), [t0, t1]); I = patch(fn, side, a, t, a * 0 - .10); o = [m, sheet(I[:, ::-1], RUST).tint(.42)]
    if open_: P = patch(fn, side, a, t, a * 0); I, P = (I[:, ::-1], P[:, ::-1]) if side > 0 else (I, P); mid = P.mean((0, 1)); o += [strip(p, q, p.mean(0) - mid) for f, p, q in (("t", P[0], I[0]), ("T", P[1], I[1]), ("a", P[:, 0], I[:, 0]), ("A", P[:, -1], I[:, -1])) if f in open_ or ("u" in open_ and f in "tT")]
    return join(o)


def torn(*a, **k): return outward(_torn(*a, **k), False, 60, 70)
def _torn(fn, side, a1, t0, t1, reach, curl, colour=None, lift=.02):
    """Where she broke: plating ripped to points and bent."""
    n = pick(4, 5, 6) if not far() else 3; t = np.linspace(t0, t1, n)[:, None] * np.ones((1, 4)); f = reach * np.where(np.arange(n) % 2 == pick(0, 1), rnd(.55, 1.15, n), rnd(.08, .6, n)); u = np.linspace(1, 0, 4)[None] * np.ones((n, 1)); a = a1 - f[:, None] * u; m = sheet(patch(fn, side, a, t, lift + curl * u ** 2 * f[:, None] / f.max()), RUST if colour is None else PAINT, thick=.07, crease=50)
    if colour is None: return m.tint(aged(.6, .95))
    m.dye(colour); u = u[:, ::-1] if side > 0 else u; k = np.tile(smooth(.15, .6, u).ravel(), 2)[:, None]; m.C = m.C * (1 - k) + dye(PAINT, OXIDE) * k * .9; return m


def hullof(fn, strakes, joints, colours, holes=(), raised=False, clean=(-1, 0)):
    """All the plating of one half. joints[k] lists where the plates of strake k meet, colours[k] is its paint or None for bare rust, holes are (side, strake, plate)."""
    o = []
    for side in (-1, 1):
        lost = [(k, joints[k][i], joints[k][i + 1]) for s, k, i in holes if s == side]
        for k, (t0, t1) in enumerate(zip(strakes[:-1], strakes[1:])):
            J = joints[k]; up = raised and k == len(strakes) - 2
            for i, (a0, a1) in enumerate(zip(J[:-1], J[1:])):
                if (side, k, i) in holes: continue
                e = "".join(c for c, y in (("a", i == 0 or (side, k, i - 1) in holes), ("A", (side, k, i + 1) in holes), ("t", any(q == k - 1 and b0 < a1 and b1 > a0 for q, b0, b1 in lost)), ("T", k == 5 or up or any(q == k + 1 and b0 < a1 and b1 > a0 for q, b0, b1 in lost)), ("u", i == 0)) if y)
                o.append(plate(fn, side, a0, a1, t0, t1, None if colours[k] is None or (rnd() < .17 and not (k == clean[0] and a1 > clean[1])) else colours[k], rnd(.03, .07), e))
            lap = .05 * (t1 - t0)  # torn plates lap over each other too, one in, one out, or the sky shows along the seam
            if not up: o.append(torn(fn, side, J[0] + .004, max(t0 - lap, 0), t1 + lap * (k < 4), rnd(.045, .115), pick(.1, .3, .5) if k < 2 else pick(-.45, -.2, .3, .6, .9), colours[k], .02 + .035 * (k % 2)))
        for k in range(5): # a strap behind every seam, so that none of them shows the sky
            s0 = max(joints[k][0], joints[k + 1][0]) - .012; S = np.unique(np.concatenate([np.linspace(s0, .64, 9 if not far() else 5)] + [[c0, c1] for p, c0, c1 in lost if p in (k, k + 1)])); S = S[(S >= s0) & (S <= .64)]; T = strakes[k + 1]; q = .17 * (T - strakes[k]) / max(np.linalg.norm(fn(.3, strakes[k]) - fn(.3, T)), .1)
            for b0, b1 in zip(S[:-1], S[1:]):
                if b1 - b0 < .001 or any(p in (k, k + 1) and c0 < (b0 + b1) / 2 < c1 for p, c0, c1 in lost): continue
                h = [strip(g[0], g[1], np.array([0, 2.6, g[..., 2].mean()]) - g.mean((0, 1))).tint(.6) for g in (patch(fn, side, np.array([[b0, b1]] * 2), np.array([[T - q] * 2, [T + q] * 2]), np.full((2, 2), y)) for y in (-.160, -.148))]; o += [h[0], h[1].flip()]  # one face for inside, one for outside
    B = np.stack([fn(.66, q) for q in np.linspace(0, .86, 7)]) + [0, .02, 0]; o.append(strip(B * [-1, 1, 1], B, -Z).tint(.5)) # the bulkhead that kept this half afloat
    if not far(): C = fn(np.linspace(joints[0][0], .64, 9), 0); o.append(strip(C + [-.32, .17, 0], C + [.32, .17, 0], Y).tint(.6))
    return o


def rib_(fn, a, t0=1.0, t1=1.0, w=.30, inset=.24):
    """A frame from rail to rail, t0 and t1 say how far up each side it still stands."""
    q = np.concatenate([np.linspace(t0, 0, seg(8, 4)), np.linspace(0, t1, seg(8, 4))[1:]]); s = np.where(np.arange(len(q)) < seg(8, 4), -1, 1); p = fn(np.full(len(q), a), q); e = fn(np.full(len(q), a), np.minimum(q + .01, 1.3)) - p; n = unit(np.cross(e, Z)); p = p - n * inset * np.array([1, 1, 0]); p[:, 0] = np.maximum(p[:, 0], 0) * s; return sweep(p, rect(w, .11), RUST, RUST, Z, crease=30).tint(rnd(.45, .7))


def deck(fn, a0, a1, t, c0=1.0, c1=-1.0, rows=5, cols=3, sag=0.0, tint=.8):
    """Boards on beams between the two sides, c0 to c1 of the way across; it hangs down by sag at the break."""
    a = np.linspace(a0, a1, seg(rows, 1) + 1)[:, None]; c = np.linspace(c0, c1, seg(cols, 1) + 1)[None]; p = fn(a * np.ones_like(c), t); G = p * 1.0; G[..., 0] = (p[..., 0] - .06) * c; G[..., 1] += .16 * (1 - c ** 2) - .08 - sag * np.clip((a0 + .16 - a) / .16, 0, 1) ** 2; m = sheet(G, DRIFT, thick=.16); n = len(m.V) // 2; m.L[m.F.min(1) >= n] = RUST; m.C[:n] *= np.asarray(tint) * (.86 + .2 * fbm(m.V[:n] * .5, 1, 2))[:, None]; m.C[n:] *= .38; return m


def box(lo, hi, skin=RUST, bevel=.04, cut=.12, colour=None):
    """A deckhouse: upright walls with cut corners, bevelled rims."""
    (x0, y0, z0), (x1, y1, z1) = lo, hi; c = cut; m = slab([(x0 + c, -z1), (x1 - c, -z1), (x1, -z1 + c), (x1, -z0 - c), (x1 - c, -z0), (x0 + c, -z0), (x0, -z0 - c), (x0, -z1 + c)], y1 - y0, 0 if far() else bevel, skin, crease=30).rot(-90).move(0, (y0 + y1) / 2, 0); return m.dye(colour) if colour else m


def pane(p, face, w, h, glass=True):
    q = np.array([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]); at = lambda d: flat(*(np.asarray(p, float) + unit(np.asarray(face, float)) * d), 0, face); g = paint([q], at(.03), "#1D2F38" if glass else "#050708", GLASS)
    return g if far() else g + paint([rails(np.concatenate([q, q[:1]]) * 1.0, .11)], at(.045), OXIDE, PAINT)


def porthole(p, face, r=.21):
    g = lathe([(r * 1.35, -.04), (r * 1.32, .05), (r * 1.02, .06), (r * .96, .0)], 10, IRON, 40) if not far() else None; d = paint([np.array([polar(r, a) for a in np.arange(8) * np.pi / 4])], flat(0, 0, .012), "#0C1418", GLASS).rot(-90); return join(g, d).stand(np.asarray(p, float), face)


def tube(P, r, n=6, sides=7, skin=RUST, k=1.0, ends=(1, 1)): return sweep(bez(P, seg(n, 1) + 1), circle(r, seg(sides, 4)), skin, skin, Y, k, ends=ends, crease=70)
def chain(P, L=.36, r=.036):
    """Links along a path, every other one turned."""
    if far(): return tube(P, r * 1.6, 5, 4)
    q = bez(P, 60); ln = np.linalg.norm(np.diff(q, axis=0), axis=1).sum(); n = int(ln / (L * .74)); q = bez(P, n + 1); a = np.arange(9) * np.pi / 4; o = []
    for i in range(n): o.append(sweep(np.stack([np.sin(a) * L * .27, -np.cos(a) * L * .5, a * 0], 1), circle(r, 4), RUST, RUST, Z, ends=(0, 0), crease=80).rot(0, 90 * (i % 2) + j(14)).stand((q[i] + q[i + 1]) / 2, q[i + 1] - q[i], [.2, .1, 1]).tint(rnd(.6, .9)))
    return join(o)


def bollard(x, y, z): return [lathe([(.17, 0), (.15, .08), (.13, .34), (.19, .40), (.17, .48), (0, .50)], 8, IRON, 45).tint(.8).move(x + s * .0, y, z + s * .30) for s in (-1, 1)] + [plank((x, y + .03, z - .55), (x, y + .03, z + .55), .42, .06, skin=RUST).tint(.7)]


def named(fn, side, a, t, text, h, colour=CREAM, lift=.11):
    """Letters that run along the plating."""
    A = np.linspace(.3, 1, 400); p = fn(A, t); l = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]); l0 = np.interp(a, A, l); up = np.linalg.norm(fn(a, t + .02) - fn(a, t - .02)) / .04
    def on(q): b = np.interp(l0 + q[:, 0] * -side, A * 0 + l, A); v = t + q[:, 1] / up; return patch(fn, -1, b[None], v[None], np.full((1, len(b)), lift))[0] * [-side, 1, 1] * [1, 1, 1] if side < 0 else patch(fn, -1, b[None], v[None], np.full((1, len(b)), lift))[0] * [-1, 1, 1]
    return paint(lettering(text, h), on, colour, PAINT)


# ---------------------------------------------------------------- the Marigold, forward half

STRAKES = [0, .24, .38, .53, .68, .84, 1.0]
def coarse(fn):
    """The same shape at its simplest, for the physics hull."""
    d, s = State.d, State.rng; State.d, State.rng = .3, np.random.default_rng(3); m = fn(); State.d, State.rng = d, s; return m


def coaming(x, y, z0, z1, h=.62): return [plank((s * x, y + h / 2 - .2, z0 - .06), (s * x, y + h / 2 - .2, z1 + .06), .13, h, skin=RUST, worn=.2).tint(.8) for s in (-1, 1)] + [plank((-x, y + h / 2 - .2, z), (x, y + h / 2 - .2, z), .13, h, skin=RUST, worn=.2).tint(.72) for z in (z0, z1)]


def _bowshell():
    J = [[.10, .30, .52, .76, 1], [.06, .24, .44, .64, .82, 1], [.12, .30, .48, .66, .84, 1], [.05, .22, .40, .58, .76, .90, 1], [.10, .28, .46, .62, .80, 1], [.03, .20, .36, .50, .62, .80, 1], [.62, .74, .87, 1]]
    o = hullof(bow, STRAKES + [1.34], J, [None, REDLEAD, None, HULL, HULL, CREAM, HULL], {(-1, 3, 1), (-1, 5, 2), (1, 2, 1), (1, 4, 0), (1, 5, 1)}, True); T, H0, H1 = .86, .13, .46
    o += [deck(bow, .03, .62, T, 1, .44, 6, 1, 1.0), deck(bow, .03, .62, T, -.44, -1, 6, 1, .6), deck(bow, .06, H0, T, .44, -.44, 1, 1, .8), deck(bow, H1, .62, T, .44, -.44, 2, 1), deck(bow, .60, .99, 1.17, 1, -1, 5, 2, 0, .88)]
    p = bow(.62, np.linspace(.0, 1.17, 9)); w = np.concatenate([p * [-1, 1, 1], p[::-1][:-1]])[:, :2]; o.append(slab(ccw(w), .12, .02, RUST).tint(.62).move(0, 0, p[0, 2])); return o


SEA_BOW = lambda V: 2.9 - .147 * V[:, 2] + .237 * V[:, 0]
def closed(fn):
    """A wreck is looked into as well as at. Whatever still shows its back, from outside or from within, gets a second face: the game draws no backs, so each would be a sliver of sky."""
    def made(*a, **kw):
        r = fn(*a, **kw); m = r[""] if isinstance(r, dict) else r; V, F = m.V.astype("f4"), m.F.astype("i4"); T = BVH(V, F); nf = unit(np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]])); g = np.random.default_rng(5); back = np.zeros(len(F), int); lo, hi = V.min(0), V.max(0); R = np.linalg.norm(hi - lo) / 2
        def cast(o, d, most=1.0):
            k = T.cast(o.astype("f4"), d.astype("f4"))[1]; hit = k >= 0; k = k[hit]; q = (nf[k] * d[hit]).sum(1) > .02
            if len(k) and q.mean() < most: np.add.at(back, k[q], 1)
        for _ in range(150):
            d = unit(g.normal(size=3)); d = unit([d[0], abs(d[1]) - .12, d[2]]); u = unit(np.cross(d, [.2, 1, .1])); p, q = g.uniform(-R, R, (2, 40000, 1)); o = (lo + hi) / 2 + d * 2 * R + p * u + q * np.cross(d, u); cast(o, np.broadcast_to(-d, o.shape))
        for z in np.linspace(lo[2] + .4, hi[2] - 1.5, 26):
            for y in (1.3, 2.4, 3.6): d = unit(g.normal(size=(16000, 3))); cast(np.broadcast_to(np.array([g.uniform(-1.2, 1.2), y, z]), d.shape), d, .4)  # an eye inside something solid sees only backs: not counted
        k = np.flatnonzero(back > 1)
        if len(k):
            q = m.copy(); c = m.F[k].reshape(-1)
            for name, v in list(vars(m).items()):
                if isinstance(v, np.ndarray) and name != "F": setattr(q, name, v[k].copy() if name in ("U", "N", "L") or len(v) == len(F) != len(V) else v[c].copy() if len(v) == len(V) else v)
            q.V = q.V - np.repeat(nf[k], 3, 0) * .004; q.F = np.arange(3 * len(k)).reshape(-1, 3); m = join(m, q.flip())
        return {**r, "": m} if isinstance(r, dict) else m
    return made


@model("wreck_bow", "mark", lod=.3, ao=1.7, ground=None, k=.55)
@closed
def _():
    o = _bowshell(); zd = lambda a: bow(a, .86); yb = bow(.62, .86)[1]; za = bow(.62, .86)[2]; hx = .44 * (bow(.3, .86)[0] - .06)
    o += [rib_(bow, a, t, u) for a, t, u in ((.035, .70, .93), (.13, .84, .60), (.235, .84, .84), (.34, .84, .84), (.45, .84, .84), (.545, .84, .84))[:: 2 if far() else 1]]; o += coaming(hx, yb - .25, zd(.13)[2], zd(.46)[2])
    top = lambda t, a0, n, s: [bow(a, t) * [s, 1, 1] + [0, .03, 0] for a in np.linspace(a0, 1, n)]; n = seg(11, 5) + 1; o.append(sweep(np.array(top(1.34, .625, n, 1) + top(1.34, .625, n, -1)[::-1][1:]), rect(.26, .13), RUST, RUST, Y, crease=30).tint(.95)); o += [sweep(np.array([bow(a, 1.0) * [s, 1, 1] + [0, .03, 0] for a in np.linspace(q0, q1, seg(6, 2) + 1)]), rect(.24, .12), RUST, RUST, Y, crease=30).tint(.9) for s, q0, q1 in ((-1, .04, .35), (1, .37, .61))]
    o.append(sweep(np.array([bow(1, t) + [0, 0, .07] for t in np.linspace(.03, 1.36, seg(12, 5))]), rect(.24, .26), RUST, RUST, X, crease=30).tint((1, .9, .85)))
    o.append(sweep(np.array([bow(a, 0) for a in np.linspace(.02, .985, seg(7, 3) + 1)]), rect(.34, .22), RUST, RUST, Y, crease=30).tint(.7))
    # forecastle front: a door left open, portholes; on top the windlass, bitts and the stump of the mast that now stands on the beach
    dz = za - .075; o += [pane((-1.35, yb + 1.02, dz), -Z, .95, 1.75, False), porthole((1.3, yb + 1.35, dz), -Z), porthole((2.5, yb + 1.35, dz), -Z)] + ([box((-.92, yb + .16, dz - .98), (-.84, yb + 1.88, dz - .04), RUST, .02, .02).tint(.85)] if not far() else [])
    fy = bow(.74, 1.17)[1] + .15; fz = bow(.74, 1.17)[2]; o += [lathe([(.36, -.42), (.36, -.36), (.21, -.34), (.21, .34), (.36, .36), (.36, .42)], 10, RUST, 40, ends=(1, 1), cap=RUST).rot(0, 0, 90).move(s * .62, fy + .42, fz).tint(.85) for s in (-1, 1)] + [box((-1.3, fy - .1, fz - .3), (1.3, fy + .14, fz + .3)).tint(.6), box((-.16, fy, fz - .34), (.16, fy + .92, fz + .34)).tint(.8)]
    o += [q for s in (-1, 1) for q in bollard(s * 1.55, bow(.86, 1.17)[1] + .06, bow(.86, 1.17)[2] - .3)] if not far() else []
    ms = splinter(log([(0, yb - .3, za - 1.15), (.05, yb + 1.4, za - 1.18), (.16, yb + 3.1, za - 1.30)], .27, .23, 3, 9, DRIFT, lump=.04, bevel=0), Y, .9); o += [ms, lathe([(.42, 0), (.42, .16), (.31, .22), (.30, .34)], 10, RUST, 40).move(0, yb + .1, za - 1.15)]
    dk = np.array([(.35, yb + .55, za - 1.5), (3.0, yb + 1.05, -4.0), (6.3, yb + .30, -7.4)]); o += [tube(dk, .13, 3, 7).tint(.95), lathe([(.20, -.10), (.20, .10)], 8, IRON, 40, ends=(1, 1), cap=IRON).stand(dk[2], dk[2] - dk[1])]
    hk = dk[2] + [0, -.15, 0]; o += [rope([hk, hk - [0, 1.1, 0], hk - [.05, 2.3, 0]], .035, 3, 4), slab([(np.cos(a) * .20, np.sin(a) * .28) for a in np.arange(8) * np.pi / 4], .20, .04, RUST).move(hk - [.05, 2.5, 0]), sweep(bez([hk - [.05, 2.7, 0], hk - [.05, 3.0, 0], hk - [.25, 3.25, 0], hk - [.05, 3.45, 0], hk - [-.2, 3.25, 0]], seg(8, 4)), circle(.05, 6), IRON, IRON, Z, np.linspace(1.2, .5, seg(8, 4)))]
    # anchors: one still home in the hawse, one let go
    for s in (-1, 1):
        p = bow(.87, 1.06) * [s, 1, 1]; nn = unit(np.array([s * .86, -.12, .50])); q = p + nn * .16; o.append(lathe([(.44, -.06), (.44, .06), (.27, .10), (.24, 0)], 10, RUST, 40).stand(p + nn * .05, nn).tint(.8))
        d = np.array([0, -1.0, 0]); at = q + (np.array([0, -.15, 0]) if s < 0 else np.array([.55, -4.6, .75])); A = [box((-.10, -1.45, -.10), (.10, .15, .10), IRON, .03, .04), box((-.62, -1.75, -.17), (.62, -1.40, .17), IRON, .05, .08)] + [slab([(-.17, 0), (.17, 0), (.21, .55), (0, 1.12), (-.21, .55)], .13, .03, IRON).rot(0, 0, 0).move(x, -1.5, .12) for x in (-.52, .52)] + [_link(.0, .22)]
        o.append(join(A).tint(.9).rot(0, np.degrees(np.arctan2(nn[0], nn[2])), 0 if s < 0 else 14).move(at)); o.append(chain([q, q + [.25, -1.2, .30], at + [0, .35, 0]])) if s > 0 else None
    if not far(): o += [named(bow, s, .815, 1.175, "MARIGOLD", .86) for s in (-1, 1)] + [porthole(bow(a, .93) * [s, 1, 1] + np.array([s * .05, 0, .02]), (s, 0, .25), .20) for s in (-1, 1) for a in (.68, .77)]
    else: o += [named(bow, s, .815, 1.175, "MARIGOLD", .86) for s in (-1, 1)]
    o = grimy(join(o), SEA_BOW); return {"": join(o, _weed([bow(a, .86) * [s, 1, 1] + [s * .12, -.1, 0] for s in (-1, 1) for a in np.linspace(.08, .55, 9 if not far() else 0)])), "col": coarse(lambda: join(_bowshell(), coaming(hx, yb - .25, zd(.13)[2], zd(.46)[2]))) + hull(ms.V, 20) + hull(np.concatenate([dk + [0, .15, 0], dk - [.12, .1, 0], dk + [.12, -.1, 0]]), 20)}


def _link(y, r): a = np.arange(9) * np.pi / 4; return sweep(np.stack([np.sin(a) * r, y + .2 - np.cos(a) * r, a * 0], 1), circle(.055, 5), IRON, IRON, Z, ends=(0, 0), crease=80)
def _weed(P):
    """Kelp the storms hung over the side."""
    return [leaf(np.array([p, p + [j(.08), -.5, j(.1)], p + [j(.12), -rnd(.9, 1.7), j(.16)]]), [.16, .24, .03], .1, Z if abs(p[0]) > 1 else X, wind=(.05, .5)).dye("#4C5A25" if i % 3 else "#6B5A22") for i, p in enumerate(P)] or None


# ---------------------------------------------------------------- the Marigold, after half

def _sternshell():
    J = [[.08, .30, .55, .78, 1], [.12, .32, .52, .72, .87, 1], [.05, .24, .44, .62, .80, 1], [.10, .28, .46, .64, .80, .91, 1], [.04, .22, .40, .58, .74, .87, 1], [.09, .26, .42, .58, .74, .87, 1]]
    o = hullof(stern, STRAKES, J, [None, REDLEAD, None, HULL, HULL, CREAM], {(1, 3, 1), (-1, 2, 0), (-1, 5, 1), (1, 5, 3)}, clean=(5, .8)); T = .86
    o += [deck(stern, .02, .99, T, 1, .44, 9, 1, .9), deck(stern, .02, .99, T, -.44, -1, 9, 1, 1.3), deck(stern, .42, .99, T, .44, -.44, 4, 1), deck(stern, .04, .10, T, .44, -.44, 1, 1, .9)]
    p = stern(.55, np.linspace(0, .86, 8)); w = np.concatenate([p * [-1, 1, 1], p[::-1][:-1]])[:, :2]; o.append(slab(ccw(w), .12, .02, RUST).tint(.6).move(0, 0, p[0, 2])); return o


def _house(y):
    """Two storeys and a bridge with wings."""
    o = [box((-3.3, y, .6), (3.3, y + 2.45, 7.7), PAINT, .05, .18, CREAM), box((-3.75, y + 2.45, .1), (3.75, y + 2.60, 8.1), PLANK, .04, .3).tint((.6, .58, .52)), box((-2.65, y + 2.60, 1.0), (2.65, y + 4.85, 4.7), PAINT, .05, .16, CREAM).tint(.95), box((-3.05, y + 4.85, .45), (3.05, y + 5.02, 5.1), RUST, .04, .2).tint(.9)]
    return o


SEA_STERN = lambda V: 4.6 + .10 * V[:, 2] - .37 * V[:, 0]
@model("wreck_stern", "mark", lod=.3, ao=1.7, ground=None, k=.55)
@closed
def _():
    o = _sternshell(); y = stern(.6, .86)[1] + .12; hx = .44 * (stern(.3, .86)[0] - .06); zz = lambda a: stern(a, .86)[2]; o += [rib_(stern, a, t, u) for a, t, u in ((.03, .93, .62), (.125, .60, .84), (.23, .84, .84), (.335, .84, .84), (.44, .84, .84))[:: 2 if far() else 1]] + coaming(hx, y - .25, zz(.10), zz(.42))
    n = seg(15, 6) + 1; o.append(sweep(np.array([stern(a, 1.0) * [1, 1, 1] + [0, .03, 0] for a in np.linspace(.60, 1, n)] + [stern(a, 1.0) * [-1, 1, 1] + [0, .03, 0] for a in np.linspace(1, .42, n)][1:]), rect(.24, .13), RUST, RUST, Y, crease=30).tint(.95)); o += _house(y)
    # bridge windows, most of them gone; doors, portholes, wings
    yb = y + 4.0; o += [pane((x, yb, 1.0), -Z, .86, .84, i in (1, 3)) for i, x in enumerate((-1.84, -.92, 0, .92, 1.84))] + [pane((s * 2.65, yb, q), X * s, .86, .84, q > 3 and s > 0) for s in (-1, 1) for q in (1.75, 2.75, 3.75)] + [pane((x, y + 1.02, .6), -Z, .9, 1.85, False) for x in (-1.9, 1.7)]; o += [porthole((s * 3.3, y + 1.45, q), X * s, .23) for s in (-1, 1) for q in (2.0, 3.6, 5.2, 6.6)] + [porthole((x, y + 1.5, .6), -Z, .22) for x in (-.55, .55)] if not far() else []
    for s in (-1, 1): o += [box((min(s * 2.6, s * 4.55), y + 2.46, 1.0), (max(s * 2.6, s * 4.55), y + 2.62, 2.7), RUST, .03, .06).tint(.8), box((min(s * 4.42, s * 4.55), y + 2.6, 1.0), (max(s * 4.42, s * 4.55), y + 3.55, 2.7), PAINT, .03, .03, HULL), box((min(s * 2.7, s * 4.5), y + 2.6, .98), (max(s * 2.7, s * 4.5), y + 3.55, 1.1), PAINT, .03, .03, HULL), tube([(s * 4.35, y + 2.5, 1.2), (s * 3.3, y + .9, 1.2)], .07, 1, 5)]
    # funnel: the flower on a cream band
    fr, fy = 1.02, y + 2.6; prof = [(1.06, 0), (1.0, .14), (1.0, 1.35), (1.0, 2.75), (1.0, 3.35), (1.06, 3.40), (1.06, 3.55), (.92, 3.56), (.86, 2.4)]; sq = np.array([.80, 1, 1.18]) * fr; lean = lambda V: V + [0, 0, 1] * (V[:, 1:2] * .13); F = lathe(prof, 16, PAINT, 40); F.V *= [sq[0], 1, sq[2]]; h = F.V[F.F].mean(1)[:, 1]; F.dye(HULL); q = F.V[:, 1]; ins = np.hypot(F.V[:, 0] / sq[0], F.V[:, 2] / sq[2]) < .95; F.C[(q > 3.3) & ~ins] = dye(PAINT, TAR); F.C[ins] = dye(PAINT, "#07090A"); B = lathe([(1.018, 1.35), (1.018, 2.75)], 16, PAINT, 60).dye(CREAM).tint(.95); B.V *= [sq[0], 1, sq[2]]; T_ = np.array([0, fy, 6.35])
    o += [F.bend(lean).move(T_), B.bend(lean).move(T_)] + [emblem(.58, lambda q, s=s: lean(np.stack([s * np.sqrt(np.maximum(1 - (q[:, 0] / sq[2]) ** 2, 0)) * sq[0] * 1.045, 2.05 + q[:, 1], -s * q[:, 0]], 1)) + T_, GOLD, CORAL) for s in (-1, 1)]
    for x, z, hh in ((-2.5, 5.7, 1.25), (2.55, 7.2, .95)): # cowl ventilators
        c = [(x, fy, z), (x, fy + hh, z), (x, fy + hh + .42, z - .22), (x, fy + hh + .45, z - .66)]; k = np.interp(np.linspace(0, 1, seg(7) + 1), [0, .55, .8, 1], [1, 1, 1.25, 2.0]); w = tube(c, .21, 7, 9, PAINT, k, (0, 0)).dye(CREAM); w2 = tube(c, .19, 7, 9, PAINT, k * np.linspace(.98, 1.105, len(k)), (0, 0)).flip(); w2.C[:] = dye(PAINT, "#5A1E14"); o += [w, w2]
    # her after mast and its stays
    mt = np.array([(0, y + 4.9, 3.6), (.05, y + 7.6, 3.75), (.35, y + 10.1, 3.95)]); o += [tube(mt, .13, 4, 7, RUST, np.linspace(1.1, .6, seg(4, 1) + 1)), tube([(-1.5, y + 8.05, 3.75), (.1, y + 8.2, 3.80), (1.35, y + 8.65, 3.8)], .06, 2, 5), box((-.55, y + 9.0, 3.55), (.75, y + 9.18, 3.8), PAINT, .03, .03, CREAM)] + [rope([a, (np.array(a) + b) / 2 - [0, .25, 0], b], .028, 4, 4) for a, b in (((.33, y + 9.9, 3.95), np.array([0, fy + 3.6, 6.9])), ((-1.45, y + 8.05, 3.75), np.array([-2.9, y + 5.0, 4.9])), ((1.3, y + 8.6, 3.8), np.array([2.9, y + 5.0, .7])))]
    # one lifeboat never got away
    def boat(u, v): f = 1 - np.abs(2 * u - 1) ** 2.7; return P3(v * .78 * f, .82 * (np.abs(v) ** 2.3 * f + (1 - f) * .9) + .20 * (2 * u - 1) ** 2, (u - .5) * 4.3)
    u, v = np.meshgrid(np.linspace(.015, .985, seg(9, 4)), np.linspace(-1, 1, seg(7, 4)), indexing="ij"); lb = sheet(boat(u, v)[:, ::-1], PAINT, thick=.07, crease=60).dye("#D9642B"); lb = join(lb, [plank((-.70, .60, q), (.70, .60, q), .26, .05, n=1) for q in (-.8, .7)], sweep(np.array([(0, boat(np.array(q), np.array(0.0))[1] - .05, (q - .5) * 4.3) for q in np.linspace(.04, .96, 7)]), rect(.10, .10), DRIFT, DRIFT, Y)).rot(52, 0, 8); dv = [bez([(4.0, y, z), (4.1, y + 2.0, z), (4.5, y + 2.9, z), (5.35, y + 3.1, z)], 9) for z in (3.6, 6.9)]; hang = dv[1][-1]; o += [tube(d, .085, 6, 6) for d in dv]; lp = hang - [.05, 1.0, .0]; o += [lb.move(lp + np.array([0, -2.05, 1.2])), rope([hang, lp + [0, .35, 0], lp + [0, -.15, -.12]], .035, 2, 4), rope([dv[0][-1], dv[0][-1] - [-.1, 1.3, .1], dv[0][-1] - [0, 2.2, -.1]], .030, 3, 4)]
    # keel, stern post, screw and rudder
    o.append(sweep(np.array([stern(a, 0) for a in np.linspace(.02, 1, seg(7, 3) + 1)]), rect(.34, .22), RUST, RUST, Y, crease=30).tint(.7))
    o.append(sweep(np.array([stern(1, t) + [0, .02, .02] for t in np.linspace(.03, .60, seg(7, 3))]), rect(.24, .24), RUST, RUST, X, crease=30))
    hb = np.array([0, 1.62, 7.72]); o += [lathe([(.10, -.42), (.27, -.30), (.29, .16), (.16, .42), (0, .50)], 9, IRON, 45).rot(90).move(hb)]
    for i in range(4): r = np.linspace(.2, 1.35, 4); c = np.array([-1, 0, 1]); G = np.stack([np.stack([c * (.16 + .34 * np.sin(np.pi * min(q / 1.42, 1) ** .8)) * np.cos(np.radians(62 - 30 * q)), np.full(3, q), c * (.16 + .34 * np.sin(np.pi * min(q / 1.42, 1) ** .8)) * np.sin(np.radians(62 - 30 * q))], 1) for q in r]); o.append(sheet(G, IRON, thick=.06, crease=60).tint((1, .86, .62)).rot(0, 0, i * 90 + 18).move(hb))
    o += [slab([(-9.9, .55), (-8.35, .40), (-8.35, 3.75), (-9.0, 3.8), (-9.75, 2.9)], .22, .05, RUST).rot(0, 90).move(0, 0, 0).tint(.9), tube([(0, .4, 8.42), (0, 4.6, 8.42)], .13, 1, 7)] + ([porthole(stern(a, .76) * [s, 1, 1] + np.array([s * .06, 0, 0]), (s, 0, .1), .2) for s in (-1, 1) for a in (.52, .66)] if not far() else [])
    # name and port of registry round the stern
    A = np.linspace(.5, 1, 300); p = stern(A, .92); l = np.concatenate([np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1)[::-1])[::-1], [0]]); on = lambda q: np.concatenate([patch(stern, -1, np.interp(abs(x), l[::-1], A[::-1])[None, None], np.array([[.918 + h / 8.6]]), np.array([[.13]]))[0] * [-1 if x > 0 else 1, 1, 1] for x, h in q]); nm = paint(lettering("MARIGOLD", .80), on, "#1E4851", PAINT); o.append(nm); o += [q for s in (-1, 1) for q in bollard(s * 1.7, stern(.9, .86)[1] + .1, stern(.9, .86)[2] - .5)] if not far() else []
    o = grimy(join(o), SEA_STERN); return {"": join(o, _weed([stern(a, .86) * [s, 1, 1] + [s * .12, -.1, 0] for s in (-1, 1) for a in np.linspace(.08, .8, 9 if not far() else 0)])), "col": coarse(lambda: join(_sternshell(), _house(y), coaming(hx, y - .25, zz(.10), zz(.42)))) + hull(F.V, 40) + hull(lb.V, 40)}


# ---------------------------------------------------------------- the dead Leviathan

def vertebra(p, d, r, h, wings=True, up=Y):
    L = r * 2.0; m = [lathe([(r * .98, -L / 2), (r * .70, -L * .16), (r * .72, L * .2), (r * .95, L / 2)] if not far() else [(r * .9, -L / 2), (r * .9, L / 2)], 7, BONE, 60, ends=(1, 1), cap=BONE, wob=.05).rot(90)]; q = [(0, r * .4, .02), (0, r * .8 + h * .45, -h * .12), (0, r * .8 + h, -h * .42)]; m.append(sweep(q if not far() else q[::2], circle(r * .42, seg(6, 3)) * [.42, 1], BONE, BONE, Z, [1.25, .85, .10] if not far() else [1.2, .1], crease=70, ends=(0, 1)))
    if wings and not far(): m += [sweep([(s * r * .5, 0, 0), (s * r * 1.75, r * .30, -r * .3)], circle(r * .30, 5) * [1, .6], BONE, BONE, Z, [1, .45], crease=70) for s in (-1, 1)]
    d = unit(np.asarray(d, float)); u = unit(up - d * (np.asarray(up, float) @ d)); return join(m).turn(np.stack([np.cross(u, d), u, d], 1)).move(p)


def rib(P, r, k=(.75, 1.12, 1.08, .98, .84, .62, .34), snap=None):
    n = seg(7, 3) + 1; q = bez(P, 40); q = q[:int(40 * snap)] if snap else q; q = q[np.linspace(0, len(q) - 1, n).astype(int)]; w = np.interp(np.linspace(0, snap or 1, n), np.linspace(0, 1, len(k)), k); m = sweep(q, circle(r, seg(6, 4), .06) * [.66, 1], BONE, BONE, Z, w, crease=70); return splinter(m, q[-1] - q[-2], .5) if snap and not far() else m


def _skull():
    """Origin at the back of the head, snout along +Z. The jaw splits four ways and has fallen open."""
    E, T, B = sdf.ell, sdf.tube, sdf.box; S = sdf.Sculpt([-2.3, -1.3, -.8], [2.3, 1.9, 6.6], .085 if not far() else .12)
    S.add(E((0, .25, 1.35), (1.30, .92, 1.75)), 0).add(sdf.loft([(1.8, 0, .28, 1.05, .62, .50, 2.6), (3.2, 0, .22, .86, .50, .40, 2.6), (4.8, 0, .10, .62, .36, .30, 2.4), (6.1, 0, -.12, .30, .22, .22, 2.0)]), .25)
    for s in (-1, 1): S.add(T([(s * .30, .80, 3.7), (s * .82, .98, 2.7), (s * 1.38, .92, 1.75), (s * 1.62, .55, .75)], [.14, .24, .30, .24]), .10).add(T([(s * 1.05, -.18, 2.75), (s * 1.62, -.35, 1.7), (s * 1.42, -.42, .45)], [.17, .21, .26]), .10).add(E((s * .95, .1, -.05), (.5, .42, .5)), .15)
    S.add(T([(0, .92, -.35), (0, 1.22, .9), (0, .98, 2.3), (0, .62, 3.9)], [.13, .22, .17, .08]), .14).add(E((0, .0, -.35), (.42, .42, .4)), .1)
    for s in (-1, 1): S.sub(E((s * 1.18, .30, 2.02), (.52, .40, .56)), .05).sub(E((s * 1.05, .42, .55), (.46, .30, .48)), .06).sub(E((s * .25, .46, 4.75), (.11, .20, .42), sdf.rot(8, 0, 0)), .04)
    S.sub(E((0, -.62, 2.6), (.72, .62, 2.9)), .10); m = clay(S, 1350, BONE, 70, .8); o = [m]
    tn = lambda p, d, L, r=.10: tooth([p, np.asarray(p) + np.asarray(d) * L * .55, np.asarray(p) + np.asarray(d) * L + [0, 0, -.10 * L]], r, sides=5, n=2); nt = 6 if not far() else 2
    for s in (-1, 1): o += [tn((s * (.80 - .10 * i), -.12 - .035 * i, 3.0 + .52 * i), (s * .16, -1, .10), (.62, .95, .60, .80, .50, .66)[i], .095) for i in range(nt)]
    # side jaws lie splayed on the sand, the lower one has dropped straight down
    for s in (-1, 1): p = np.array([(s * 1.50, -.42, .55), (s * 2.35, -.80, 2.0), (s * 2.75, -1.10, 3.7), (s * 2.25, -1.05, 5.5)]); o.append(sweep(bez(p, seg(9, 4) + 1), circle(.34, seg(8, 5), .05) * [.62, 1], BONE, BONE, Y, np.interp(np.linspace(0, 1, seg(9, 4) + 1), [0, .2, .6, 1], [.8, 1.1, .85, .22]), crease=70)); q = bez(p, 20); o += [tn(q[5 + 2 * i] + [-s * .10, .12, 0], (-s * .72, .62, .1), (.55, .85, .60, .78, .52, .60)[i], .085) for i in range(nt)]
    p = np.array([(0, -1.10, .7), (0, -1.38, 2.2), (0, -1.42, 4.0), (0, -1.12, 5.7)]); sec = np.array([(.62, -.10), (.70, .16), (.52, .20), (.30, -.02), (-.30, -.02), (-.52, .20), (-.70, .16), (-.62, -.10), (-.30, -.22), (.30, -.22)]); o.append(sweep(bez(p, seg(8, 4) + 1), sec, BONE, BONE, Y, np.interp(np.linspace(0, 1, seg(8, 4) + 1), [0, .3, .75, 1], [.75, 1, .78, .28]), crease=50)); q = bez(p, 20); o += [tn(q[7 + 2 * i] + [s * (.58 - .06 * i), .15, 0], (s * .10, 1, 0), (.50, .72, .55, .9, .6, .7)[i], .080) for i in range(nt) for s in (-1, 1)]
    # the crown
    for s in (-1, 1):
        for a, L, r in ((( .62, .85, .25), 3.0, .27), ((1.15, .62, .10), 3.7, .30), ((1.30, .05, .20), 2.3, .21)): a = np.array(a); d = np.array([.22 + a[0] * .30, .62 * a[1] + .05, -1.0]); p = [a, a + d * L * .35, a + d * L * .72 + [.05, .12 * L, 0], a + d * L * .95 + [.0, .34 * L, 0]]; h = tooth(np.array(p), r, sides=8, n=7, flat=.85); h = h.mirror() if s < 0 else h; o.append(h.tint(lambda V: (1 - .45 * smooth(-1.0, -3.2, V[:, 2]))[:, None] * np.array([1, .97, .92])))
    return join(o)


@model("leviathan_skeleton", "mark", lod=.33, ao=1.2, ground=-.5, k=.55)
def _():
    o = []; A = bez([(.0, 3.25, 9.7), (.45, 3.75, 8.3), (.95, 5.2, 5.2), (.40, 5.95, 1.2), (-.70, 5.2, -3.0), (-1.25, 3.3, -6.7)], 17); B = bez([(-1.7, .35, -8.0), (-.8, -.12, -10.4), (.4, -.28, -12.9), (1.7, -.42, -15.2)], 8); dA, dB = -np.gradient(A, axis=0), -np.gradient(B, axis=0); cols = []
    for i, p in enumerate(A): o.append(vertebra(p, dA[i], .40 + .07 * np.sin(np.pi * i / 16), .9 + 1.0 * np.sin(np.pi * (i + 1) / 18), i % 2 == 0))
    for i, p in enumerate(B): o.append(vertebra(p, dB[i], .36 - .024 * i, .75 - .06 * i, True, rot(0, 0, (-24, 14, -10, 30, -8, 12, -20, 8)[i]) @ Y))
    gone = {(5, 1), (9, -1), (12, 1)}; short = {(3, -1): .55, (8, 1): .42, (13, -1): .60, (14, 1): .36}
    for i in range(2, 16): # the standing cage
        p = A[i]; f = np.sin(np.pi * (i - .5) / 16); W = 1.9 + 1.75 * f
        for s in (-1, 1):
            if (i, s) in gone: continue
            y0 = p[1]; q = [p + [s * .22, -.08, 0], p + [s * W * .62, .10 - .1 * f, -.12], p + [s * W, -y0 * .34, -.40 + j(.1)], np.array([p[0] + s * (W * .98), y0 * .26, p[2] - .75]), np.array([p[0] + s * (W * .60 + j(.12)), -1.35, p[2] - 1.0 + j(.15)])]; o.append(rib(q, .185 + .045 * f, snap=short.get((i, s))))
    for i in range(6): # behind the break the back has come down and the ribs stand up like fingers
        p = B[i]; h = 2.9 - .38 * i
        for s in (-1, 1):
            if (i, s) == (2, 1): continue
            o.append(rib([p + [s * .18, 0, 0], p + [s * h * .46, h * .10, 0], p + [s * h * .66, h * .55, -.12], p + [s * h * (.34 + j(.06)), h * (1 + j(.08)), -.45]], .155 - .012 * i, (.8, 1.1, 1.0, .85, .65, .4, .10)))
    for x, z, a, L in ((4.3, 2.4, 70, 3.2), (-4.4, -4.6, 118, 2.8), (2.9, -9.2, 25, 2.4)): d = np.array([np.sin(np.radians(a)), 0, np.cos(np.radians(a))]); e = np.cross(d, Y); o.append(rib([np.array([x, -.42, z]) + d * L * k + e * b for k, b in ((-.5, 0), (-.15, .5), (.2, .55), (.5, .1))], .17)) # and some have dropped off
    K = _skull().rot(5, -4, 5).move(0, 3.30, 10.1); o.append(K)
    if not far(): # rags of the sail, and the harpoon that did it no harm
        for i in (4, 5, 7, 10, 11, 13): r = .40 + .07 * np.sin(np.pi * i / 16); hh = .9 + 1.0 * np.sin(np.pi * (i + 1) / 18); a, b = A[i], A[i + 1]; tp = lambda q, k: q + [0, r * .6 + hh * k, .0] + np.array([0, 0, 1.0]) * -hh * .36 * k * -1; k = np.array([0, .5, 1.0]); cut = np.array([1.0, .55 + j(.2), .75 + j(.15), .30, .85]); u = np.linspace(0, 1, 5); G = np.stack([np.stack([(a + (b - a) * w) + [.07 * np.sin(6 * w + i), r * .6 + hh * .92 * q * c, -hh * .36 * q * c] for w, c in zip(u, cut)]) for q in k]); m = sheet(G, BONE, leaf=True).dye("#8A5C47"); m.W = np.tile(k[:, None] ** 2 * .35 * (cut < .99), 1).ravel(); o.append(m)
        g = np.array([.55, 4.15, 12.6]); d = unit(np.array([.55, .95, .55])); o += [tube([g - d * .5, g + d * 1.2, g + d * 2.9 + [0, -.10, 0]], .045, 3, 6, IRON).tint((1, .8, .7)), wrap(None, g + d * 2.0, d, .022, 5, 1, 8, also=[g + d * 2.0 + rot(0, q * 60) @ np.array([.05, 0, 0]) for q in range(6)]), rope([g + d * 2.0, g + d * 2.2 + [.5, -.9, .1], g + [2.1, .1, .7], g + [2.0, -1.6, 1.0]], .024, 9, 4)]
        o += _weed([A[i] + [s * (1.9 + 1.75 * np.sin(np.pi * (i - .5) / 16)) * .97, -A[i][1] * .42, -.45] for i, s in ((3, 1), (4, 1), (6, -1), (7, 1), (10, 1), (11, -1))])
    def aged_(V): w = smooth(1.3, .35, V[:, 1] - .3 * fbm(V * 1.1, 1, 2) - 1.9 * smooth(8.5, 11, V[:, 2]))[:, None]; b = (.80 + .22 * fbm(V * .7 + 3, 1, 3))[:, None].clip(.62, 1); return b * np.array([1, .975, .92]) * (1 - w) + w * np.array([.46, .52, .34]) * (.8 + .25 * fbm(V * 2, 1, 2))[:, None]
    m = join(o).tint(aged_); return {"": m, "col": coarse(lambda: join([rib([p + [s * .22, -.08, 0], p + [s * W * .8, -.1, -.2], np.array([p[0] + s * W, p[1] * .3, p[2] - .7]), np.array([p[0] + s * W * .6, -1.3, p[2] - 1])], .24) for i in range(2, 16) if True for p, W in [(A[i], 1.9 + 1.75 * np.sin(np.pi * (i - .5) / 16))] for s in (-1, 1) if (i, s) not in gone and (i, s) not in short], tube(A, .42, 14, 6, BONE), tube(B, .32, 6, 5, BONE), phys_(K)))}


def phys_(m, tris=420): v, f, _ = decimate(m.V, m.F, min(tris, len(m.F) - 4)); return M(v, f, boxmap(v, f), BONE)
