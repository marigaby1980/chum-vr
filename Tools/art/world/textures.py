"""Builds every prop layer and terrain set. Usage: python3 textures.py [layer ...]   (scan sources: see fetch_sources.py)

Scans supply the believable small shapes; colour, relief and contrast are authored here so the whole island reads as one hand.
Grain, fibres and cracks always run along V.
"""
import sys
import numpy as np
from texlib import *

yy, xx = np.mgrid[0:N, 0:N].astype(np.float64)
U, V = (xx + 0.5) / N, (yy + 0.5) / N
TAU = 2 * np.pi


def finish(name, h, value, stops, *, tint=None, rough=(0.8, 0.95), metal=0.0, relief=1.0, crease=0.30, edge=0.16, cav_scale=7,
           ao_k=1.0, warm='#FFE9C4', cool='#2B2230', smooth_extra=None, post=None, kuwa=0, grain=0.0):
    """Shared last mile: palette ramp, creases sunk towards a cool brown, edges lifted warm, relief to normal and occlusion."""
    lab = ramp(value, stops)
    if tint is not None:
        lab = lab + tint
    if kuwa:
        lab = mix(lab, kuwahara(lab, kuwa), 0.75)
    c1, c2 = cavity(h, cav_scale), cavity(h, cav_scale * 3.5)
    dark = np.clip(-c1, 0, 1) * 0.65 + np.clip(-c2, 0, 1) * 0.35
    lite = np.clip(c1, 0, 1) * 0.7 + np.clip(c2, 0, 1) * 0.3
    # creases: darker and more saturated, never just black
    lab = lab.copy()
    lab[..., 0] *= 1 - crease * dark
    lab[..., 1:] *= (1 + 0.35 * dark)[..., None]
    lab = mix(lab, oklab(hexrgb(warm)) * np.array([1, .9, .9]), edge * lite ** 1.4)
    rgb = from_oklab(lab)
    if post is not None:
        rgb = post(rgb, dark, lite)
    if grain:
        rgb = rgb * (1 + grain * fbm(991, 170, 1)[..., None])
    ao = occlusion(h * relief, k=ao_k)
    r0, r1 = rough
    rg = r0 + (r1 - r0) * np.clip(0.5 + 0.5 * dark - 0.6 * lite, 0, 1)
    if smooth_extra is not None:
        rg = np.clip(rg - smooth_extra, 0.05, 1)
    sz = save_set(f'{OUT}/{name}', np.clip(rgb, 0.012, 0.97), normal_from(h, relief), metal, ao, n01(gb(h, 1)), 1 - rg)
    print(f'{name:32s} {sz / 1e6:.2f} MB', flush=True)


# ================================================================ wood family

def palm_bark():
    # Leaf scars: staggered, sagging, ragged ledges, about 10 to the metre; fissures run down from them and die out.
    rows = np.array([0.0, .092, .181, .262, .371, .459, .561, .648, .742, .843, .925])
    sag = 0.011 * np.sin(TAU * (U + .13)) + 0.007 * np.sin(TAU * (2 * U + .4)) + 0.010 * fbm(3, 5, 3)
    rag = 0.0030 * fbm(4, 40, 2, ax=1, ay=1) + 0.0022 * fbm(9, 22, 2, ax=3, ay=1)
    v = (V + sag + rag) % 1.0
    ext = np.concatenate([rows - 1, rows, rows + 1])
    i = np.searchsorted(ext, v, side='right') - 1
    a, b = ext[i], ext[np.minimum(i + 1, len(ext) - 1)]
    t = (v - a) / (b - a)                                  # 0 just under one scar, 1 at the next
    rid = i % len(rows)
    rng = np.random.default_rng(5)
    show = 0.35 + 0.65 * smooth(-0.35, 0.25, fbm(6, 4, 3, ax=2, ay=3))      # scars fade in and out round the trunk
    bulge = rng.uniform(0.6, 1.3, len(rows))[rid]
    ledge = smooth(0.0, 0.16, t) * (1 - 0.75 * smooth(0.16, 1.0, t)) * bulge
    lip = np.exp(-((t - 0.10) / 0.055) ** 2) * (0.7 + 0.6 * fbm(8, 9, 3)) * show
    groove = np.exp(-(np.where(t < .5, t / 0.050, (1 - t) / 0.022)) ** 2) * show
    nick = smooth(0.12, 0.50, fbm(10, 13, 3, ax=6, ay=1)) * np.exp(-(t / 0.30) ** 2)   # torn fibre stubs hanging under the scar
    run = smooth(0.04, 0.16, t) * smooth(1.0, 0.86, t)
    crack = np.maximum(strokes(11, 300, 52, 1.2, curl=0.09, vary=.9), strokes(12, 60, 104, 2.4, curl=0.07, vary=.6)) * run
    fibre = fbm(14, 11, 4, ax=7, ay=1)
    scan = gb(scan_height('palm_tree_bark', 1.0, hp=24), 1.2)
    h = 8.5 * ledge + 3.2 * lip - 5.0 * groove - 4.2 * gb(crack, 0.9) - 2.4 * nick + 1.5 * fibre + 0.7 * scan + 3.0 * fbm(15, 6, 3)
    det = n01(kuwahara(flat_lum('palm_tree_bark'), 8))
    val = (0.53 + 0.18 * (det - 0.5) + 0.11 * fibre + 0.12 * (ledge - 0.5) + 0.10 * lip - 0.26 * groove - 0.34 * gb(crack, .5) - 0.15 * nick
           - 0.13 * np.exp(-t / 0.10) + 0.15 * fbm(17, 3, 3) + 0.09 * fbm(18, 11, 3) + rng.uniform(-0.06, 0.06, len(rows))[rid])
    stops = [(0, '#352A20'), (.22, '#5E4C39'), (.5, '#8C7355'), (.72, '#AC9878'), (1, '#D3C4A8')]
    lichen = smooth(0.22, 0.42, fbm(21, 6, 4)) * smooth(0.2, 0.6, t)
    tint = np.zeros((N, N, 3)); tint[..., 0] = 0.045 * lichen; tint[..., 1] = -0.012 * lichen + 0.007 * fbm(22, 4, 2); tint[..., 2] = 0.004 * lichen - 0.006
    finish('Props/L00_palm_bark', h, val, stops, tint=tint, rough=(0.82, 0.97), relief=0.55, crease=0.34, edge=0.20)


def driftwood():
    # Bleached log: long silvery fibres flowing round old knots, sea-worn hollows, a few checks that open and close.
    s2 = rot90(flat_lum('Wood062'))
    kn = np.zeros((N, N)); push = np.zeros((N, N))
    for cx, cy, r in ((.23, .31, .026), (.71, .78, .020)):          # knots: the grain parts round them
        dx_, dy_ = (U - cx + .5) % 1 - .5, (V - cy + .5) % 1 - .5
        g = np.exp(-((dx_ / (r * 2.2)) ** 2 + (dy_ / (r * 4.5)) ** 2))
        push += np.sign(dx_) * -r * N * 0.95 * g * (1 - np.exp(-(dx_ / (r * .35)) ** 2))
        kn = np.maximum(kn, np.exp(-((dx_ / r) ** 2 + (dy_ / (r * 1.5)) ** 2) ** 1.5))
    dx = 30 * fbm(31, 2, 3) + 6 * fbm(32, 5, 2) + push
    z = 0 * dx
    fibre = warp(fbm(33, 7, 4, ax=9, ay=1, gain=.55), dx, z)
    broad = warp(fbm(34, 3, 3, ax=6, ay=1), dx, z)
    scan = n01(kuwahara(warp(s2, dx, z), 7))
    check = np.maximum(strokes(35, 24, 230, 3.4, curl=0.03, vary=.5), strokes(36, 150, 100, 1.2, curl=0.035, vary=.9))
    check = warp(check, dx * .5, z)
    h = 4.2 * fibre + 7.5 * broad + 2.0 * (scan - .5) - 8.0 * gb(check, 1.1) + 3.5 * fbm(37, 3, 2) + 5 * kn
    val = 0.60 + 0.20 * (scan - 0.5) + 0.20 * fibre + 0.17 * broad - 0.40 * gb(check, .6) + 0.09 * fbm(38, 3, 3) - 0.22 * kn
    stops = [(0, '#3B2E23'), (.2, '#6D5A46'), (.45, '#9A886F'), (.66, '#B7A58A'), (.85, '#D2C5AD'), (1, '#EAE0CC')]
    grey = smooth(-0.1, 0.5, fbm(39, 2, 3, ax=3))
    tint = np.zeros((N, N, 3)); tint[..., 2] = -0.004 * grey + 0.006 * (1 - grey); tint[..., 1] = -0.003 * grey
    finish('Props/L01_driftwood', h, val, stops, tint=tint, rough=(0.80, 0.96), relief=0.42, crease=0.30, edge=0.18)


def endgrain():
    # Four sawn log faces, centred on (.25|.75, .25|.75): cap UVs aim at a centre, radius up to 0.25 m.
    val = np.zeros((N, N)); h = np.zeros((N, N)); tint = np.zeros((N, N, 3))
    rng = np.random.default_rng(41)
    spec = [(0.25, 0.25, 15, .000, .0), (0.75, 0.25, 10, .012, .06), (0.25, 0.75, 19, -.010, .02), (0.75, 0.75, 13, .006, .10)]
    wn, wn2, saw = fbm(42, 5, 3), fbm(43, 14, 3), fbm(44, 4, 3, ax=1, ay=16)
    for q, (cx, cy, rings, offc, grey) in enumerate(spec):
        m = (np.abs(U - cx) <= 0.25) & (np.abs(V - cy) <= 0.25)
        dx, dy = U - cx, V - cy
        r0 = np.hypot(dx, dy)
        hx, hy = offc * 1.6, -offc
        r = np.hypot(dx - hx * (1 - r0 * 3.2), (dy - hy * (1 - r0 * 3.2)) * (1.0 + .06 * (q - 1.5)))
        a = np.arctan2(dy - hy, dx - hx)
        r = r * (1 + 0.045 * np.sin(2 * a + q) + 0.03 * np.sin(3 * a + 2 * q)) + 0.0050 * wn
        x = np.power(np.clip(r / 0.25, 0, 2), 0.86) * rings
        # growth ring: slow light earlywood, then a hard dark line
        f = x - np.floor(x)
        line = smooth(0.35, 0.93, f) * (1 - smooth(0.95, 1.0, f))
        amp = 0.50 + 0.50 * np.sin(np.floor(x) * 2.4 + q) * 0.8
        # drying checks: straight radial wedges, open at the rim or at the heart
        checks = np.zeros_like(r)
        n = [6, 7, 4, 8][q]
        for c in range(n):
            a0 = (c + rng.uniform(-.3, .3)) / n * TAU; big = c == 0
            da = np.angle(np.exp(1j * (a - a0 - 0.035 * wn2)))
            rim = rng.uniform() < .55 and not big
            L = rng.uniform(.05, .10) if not big else .21
            w = (rng.uniform(.0010, .0022) if not big else .0040)
            along_ = np.clip((r0 - (.215 - L)) / L, 0, 1.3) if rim else np.clip(1 - r0 / L, 0, 1)
            checks = np.maximum(checks, np.clip(1.2 - np.abs(da) * r0 / (w * along_ ** .7 + 1e-6), 0, 1) * (along_ > .03) * (np.cos(da) > 0))
        heart = np.exp(-(r / 0.009) ** 2)
        rays = fbm(45 + q, 9, 2)
        v_ = 0.65 - 0.31 * line * amp - 0.08 * smooth(.05, .25, r0) * (q == 1) + 0.05 * rays + 0.08 * saw - 0.24 * heart - 0.42 * checks + 0.06 * wn2 - 0.07 * smooth(0.12, 0.0, r0) + .06 * wn
        h_ = -1.8 * line * amp - 6 * gb(checks, 1.1) + 1.1 * saw + 0.9 * wn2 - 2 * heart
        val[m] = v_[m]; h[m] = h_[m]
        tint[..., 0][m] = -0.35 * grey; tint[..., 1][m] = -0.06 * grey; tint[..., 2][m] = -0.36 * grey
    stops = [(0, '#3A2515'), (.25, '#80552E'), (.48, '#AF7D48'), (.66, '#CDA068'), (1, '#E9CA98')]
    finish('Props/L02_wood_endgrain', h, val, stops, tint=tint, rough=(0.78, 0.92), relief=0.5, crease=0.20, edge=0.08)


def plank():
    # Sawn and adzed boards. Early and late wood lie in bands of very unequal width that wander round a few knots: evenly spaced ribs read
    # as corduroy and shimmer in the headset.
    r = np.random.default_rng(51); kx, ky, kr = r.uniform(0, 1, 5), r.uniform(0, 1, 5), r.uniform(.010, .017, 5); push, knot = 0, 0
    for x0, y0, s in zip(kx, ky, kr):
        dx, dy = (U - x0 + .5) % 1 - .5, ((V - y0 + .5) % 1 - .5) * .42; q = np.hypot(dx, dy) / s
        push = push + np.sign(dx) * s * 1.5 * np.exp(-np.abs(dx) / (3.2 * s)) * np.exp(-(dy / (2.6 * s)) ** 2); knot = np.maximum(knot, np.exp(-q ** 4))
    s = U - push + .030 * fbm(52, 1, 3, ax=2, ay=1) + .006 * fbm(61, 5, 2, ax=2, ay=1)
    edges = np.sort(r.uniform(0, 1, 72)); at = np.linspace(0, 1, 4096, endpoint=False); band = np.interp(at, edges, r.uniform(0, 1, 72), period=1); line = np.zeros(4096)
    for e, w, d in zip(edges, r.uniform(.0007, .0022, 72), r.uniform(.1, 1, 72) ** 1.5): line = np.maximum(line, d * np.exp(-(((at - e + .5) % 1 - .5) / w) ** 2))
    look = lambda f: np.interp(s % 1, at, f, period=1); g, dark = look(band), look(line)
    fibre, hair = fbm(62, 9, 4, ax=14, ay=1), fbm(63, 40, 2, ax=6, ay=1); streak = fbm(53, 2, 3, ax=5, ay=1); adze = fbm(54, 5, 2, ax=1, ay=2)
    check = np.maximum(strokes(55, 12, 190, 2.0, curl=0.015, vary=.6), .8 * strokes(56, 46, 80, 1.0, curl=0.02, vary=.9))
    h = 1.2 * (g - .5) - 1.5 * dark + .60 * fibre + .25 * hair + .9 * adze - 5.0 * gb(check, 1.0) + 1.5 * fbm(58, 3, 2) + 1.6 * knot
    val = .62 + .20 * (g - .5) - .30 * dark + .10 * fibre + .06 * hair + .13 * streak - .33 * gb(check, .6) + .07 * fbm(59, 3, 3) - .30 * knot
    stops = [(0, '#453323'), (.22, '#7E5F41'), (.45, '#AB8558'), (.62, '#C59C6B'), (.82, '#D9BA8E'), (1, '#ECD9B7')]
    tint = np.zeros((N, N, 3)); tint[..., 1] = .010 * streak; tint[..., 2] = -.012 * smooth(0, .6, fbm(60, 2, 3, ax=3))
    finish('Props/L03_plank', h, val, stops, tint=tint, rough=(.70, .90), relief=.45, crease=.20, edge=.12)


def rope():
    # Three-strand hawser. Strand pitch is exactly 1/32 across U and 1/24 along V, so a tube whose girth is a whole number of strands closes.
    KU, KV = 32, 24
    ph = U * KU + V * KV + 0.05 * fbm(61, 8, 2)
    f = ph - np.floor(ph)                                        # position across one strand
    sid = np.floor(ph).astype(int)
    x = (f - 0.5) * 2
    dome = np.sqrt(np.clip(1 - (np.abs(x) * 0.97) ** 2, 0, 1))
    # Yarns lie nearly along the rope and roll over each strand's shoulder.
    yarn_ph = U * 128 - V * 16 + 1.1 * x * np.abs(x) + 0.35 * fbm(62, 20, 2)
    yf = np.abs(((yarn_ph) % 1.0) * 2 - 1)
    yarn = np.sqrt(np.clip(1 - yf ** 2, 0, 1))
    yid = np.floor(yarn_ph).astype(int)
    fray = strokes(63, 620, 24, 0.9, curl=0.5)
    fine = fbm(64, 48, 2, ax=3, ay=1)
    h = 13.0 * dome + 2.6 * yarn * dome + 1.0 * fine + 1.6 * gb(fray, .6)
    val = 0.13 + 0.42 * dome ** 0.8 + 0.17 * yarn * dome + 0.05 * fine + 0.20 * fray + 0.06 * fbm(66, 4, 3)
    stops = [(0, '#2E2012'), (.2, '#5E4426'), (.42, '#9A7743'), (.62, '#C8A66B'), (.82, '#DFC593'), (1, '#F1E2BE')]
    finish('Props/L04_rope', h, val, stops, rough=(0.86, 0.98), relief=0.75, crease=0.30, edge=0.10, cav_scale=5)


# ================================================================ stone family

def _rockbase(src, seed, amt=1.0, kr=9):
    """Chunky fractured stone: scan relief simplified into planes, then small chips put back."""
    h = scan_height(src, 1.2, hp=150)
    h = h / h.std()
    planes = kuwahara(h, kr)
    chips = h - gb(h, 5)
    return planes, chips * amt


ROCK_STOPS = [(0, '#3B3630'), (.2, '#625A50'), (.45, '#8A8274'), (.63, '#A1988A'), (.82, '#BAB2A2'), (1, '#DBD3C2')]


def _rockval(src, h, planes, seed):
    l = n01(kuwahara(flat_lum(src, 80), 7))
    return 0.50 + 0.26 * (l - .5) + 0.10 * cavity(h, 40) + 0.08 * fbm(seed, 4, 4) + 0.05 * fbm(seed + 1, 18, 2)


def _finish_lab(name, h, lab, **kw):
    """finish() for layers whose colour is composed from several ramps."""
    z = np.zeros((N, N))
    base = ramp(z, [(0, '#000000'), (1, '#000001')])
    finish(name, h, z, [(0, '#000000'), (1, '#000001')], tint=lab - base, **kw)


def rock():
    planes, chips = _rockbase('Rock058', 71)
    fleck = smooth(0.42, 0.62, fbm(73, 40, 2))
    h = 13 * planes + 7 * chips + 0.8 * fbm(72, 30, 3)
    val = _rockval('Rock058', h, planes, 74) + 0.05 * fleck
    warmth = fbm(75, 3, 3)
    tint = np.zeros((N, N, 3)); tint[..., 2] = 0.012 * warmth + 0.004; tint[..., 1] = 0.006 * fbm(76, 4, 2)
    finish('Props/L05_rock', h, val, ROCK_STOPS, tint=tint, rough=(0.78, 0.95), relief=0.62, crease=0.34, edge=0.22, cav_scale=8)


def rock_mossy():
    planes, chips = _rockbase('Rock062', 81)
    h = 12 * planes + 6 * chips + 0.8 * fbm(82, 30, 3)
    val = _rockval('Rock062', h, planes, 84) - 0.03
    lab = ramp(val, ROCK_STOPS)
    # Moss starts in the hollows and creeps out into broad soft pads.
    m = 0.62 * fbm(85, 3, 4) - 0.30 * cavity(h, 22) - 0.22 * cavity(h, 60) + 0.12 * fbm(86, 18, 3)
    soft = gb(smooth(-0.05, 0.34, m), 2.5)
    fuzz = fbm(92, 46, 3)
    mask = smooth(0.18, 0.62, soft + 0.22 * fuzz)
    d, idx, pts, vec = voronoi(91, 30, 1.0, k=1)
    clump = np.clip(1 - d[..., 0] * 30 / 0.9, 0, 1) ** .8
    mv = 0.24 + 0.24 * clump + 0.13 * fuzz + 0.14 * fbm(87, 4, 3) + 0.10 * (soft - .5)
    mlab = ramp(mv, [(0, '#24291C'), (.25, '#444D2C'), (.5, '#677640'), (.75, '#8A9758'), (1, '#ADB57B')])
    dry = smooth(0.15, 0.6, fbm(88, 4, 3)); mlab[..., 1] += 0.020 * dry; mlab[..., 0] += .02 * dry
    hm = h * (1 - .45 * soft) + soft * (4 + 7 * clump) + mask * 1.6 * fuzz
    lichen = smooth(0.30, 0.44, fbm(89, 9, 3)) * (1 - mask)
    lab = mix(lab, ramp(0.55 + .3 * fbm(90, 30, 2), [(0, '#8C8F78'), (1, '#C4C7AC')]), 0.40 * lichen)
    lab = mix(lab, mlab, mask)
    _finish_lab('Props/L06_rock_mossy', hm, lab, rough=(0.86, 0.99), relief=0.62, crease=0.34, edge=0.10, cav_scale=8)


def obsidian():
    # Volcanic glass: conchoidal scoops struck from outside their own outline, so the ripples cross them as arcs. The facets
    # are told by relief and reflection; the colour itself stays nearly black.
    def scoops(seed, cells, depth, tilt):
        d, idx, pts, vec = voronoi(seed, cells, 0.98, k=6)
        r = np.random.default_rng(seed + 1)
        m = len(pts)
        b, ph, k = r.uniform(-.40, .40, m), r.uniform(0, 2 * np.pi, m), r.uniform(.3, 1, m) * tilt
        cx, cy = np.cos(ph) * k, np.sin(ph) * k
        hh = (d * cells) ** 2 * 0.8 + b[idx] + (vec[..., 0] * cells * cx[idx] + vec[..., 1] * cells * cy[idx])
        o = np.argsort(hh, axis=-1)
        h1 = np.take_along_axis(hh, o[..., :1], -1)[..., 0]
        h2 = np.take_along_axis(hh, o[..., 1:2], -1)[..., 0]
        i1 = np.take_along_axis(idx, o[..., :1], -1)[..., 0]
        v1 = np.take_along_axis(vec, o[..., :1, None], 2)[:, :, 0]
        px, py = np.cos(ph) * 1.15 / cells, np.sin(ph) * 1.15 / cells
        rr = np.hypot(v1[..., 0] - px[i1], v1[..., 1] - py[i1]) * cells
        return h1 * depth, h2 - h1, rr, r.uniform(0, 1, m)[i1]
    ha, ea, ra, ta = scoops(102, 4, 105, .9)
    hb, eb, rb, tb = scoops(103, 11, 30, .9)
    wob = 0.10 * fbm(104, 5, 3)
    ripple = np.sin((ra + wob) * 26) * smooth(1.9, .7, ra) * smooth(0, .25, ea)
    rip2 = np.sin((rb + wob) * 17) * smooth(0, .3, eb)
    small = smooth(-0.05, 0.25, fbm(105, 3, 3) + .5 * np.exp(-(ea / .22) ** 2))     # chips cluster along the big ridges
    h = ha + 1.0 * ripple + small * (hb + .6 * rip2) + 0.5 * fbm(106, 9, 2)
    ridge = np.exp(-(ea / 0.018) ** 2) + 0.7 * small * np.exp(-(eb / 0.03) ** 2)
    band = fbm(107, 3, 3, ax=1, ay=2)
    val = 0.22 + 0.16 * (ta - .5) + 0.14 * (tb - .5) * small + 0.10 * band + 0.035 * ripple + 0.16 * np.clip(ridge, 0, 1)
    lab = ramp(val, [(0, '#0F0E13'), (.22, '#17161D'), (.45, '#282534'), (.7, '#4C4563'), (1, '#8E85A8')])
    ash = smooth(0.16, 0.40, fbm(108, 5, 5, gain=.6) - .45 * cavity(h, 14)) * (1 - np.clip(ridge, 0, 1))
    lab = mix(lab, ramp(0.5 + 0.4 * fbm(109, 24, 2), [(0, '#38353A'), (1, '#6A645F')]), 0.42 * ash)
    _finish_lab('Props/L07_obsidian', h, lab, rough=(0.12, 0.22), relief=0.55, crease=0.10, edge=0.04, warm='#CFC4F2', smooth_extra=-0.42 * ash, ao_k=0.35)


# ================================================================ metal family

def rusted_metal():
    m64 = n01(kuwahara(flat_lum('Metal056C'), 7))
    l64 = load('Metal064', 'A'); isrust = n01(kuwahara((l64[..., 0] - l64[..., 2]), 7))
    blister = n01(scan_height('rock_boulder_cracked', 1.5, hp=22))
    pit = smooth(0.42, 0.75, fbm(111, 22, 3)) * smooth(-0.2, .5, fbm(112, 4, 3))
    scale = smooth(0.16, 0.44, isrust + 0.34 * fbm(113, 6, 5, gain=.6))    # 1 = flaking rust, 0 = the last of the ship's paint
    edge_ = np.clip(1 - np.abs(scale - 0.5) * 2, 0, 1)
    dent = fbm(114, 4, 2)
    h = 4.5 * scale + 5 * (blister - .5) * scale - 5 * gb(pit, 1.2) + 5 * dent + 0.9 * fbm(115, 36, 2) * scale
    run = fbm(116, 5, 3, ax=5, ay=1)                               # rain streaks
    rv = 0.45 + 0.26 * (m64 - .5) + 0.16 * (blister - .5) + 0.16 * run - 0.32 * pit + 0.17 * fbm(117, 4, 4)
    rust = ramp(rv, [(0, '#271A15'), (.22, '#4C2E23'), (.47, '#7B4730'), (.68, '#97603F'), (.88, '#B38560'), (1, '#CFAE88')])
    pv = 0.46 + 0.30 * (m64 - .5) + 0.24 * run + 0.12 * fbm(118, 9, 3)
    paint = ramp(pv, [(0, '#33383A'), (.35, '#596563'), (.6, '#7D8880'), (1, '#AEB3A2')])
    bare = smooth(0.30, 0.6, fbm(119, 6, 4)) * (1 - scale)
    steel = ramp(0.5 + .4 * fbm(120, 10, 3, ax=1, ay=4), [(0, '#3B3633'), (1, '#77706A')])
    lab = mix(paint, steel, bare)
    lab = mix(lab, rust, np.clip(scale + .22 * smooth(-.1, .5, run), 0, 1))     # rust weeps over the paint
    lab = mix(lab, oklab(hexrgb('#43241A')), 0.45 * edge_)
    _finish_lab('Props/L08_rusted_metal', h, lab, rough=(0.62, 0.90), metal=np.clip(0.75 * bare * (1 - scale), 0, 1), relief=0.42, crease=0.30, edge=0.14,
                smooth_extra=0.16 * (1 - scale))


def forged_iron():
    # Hammer-planished plate. The blows are told by relief alone; colour is fire scale, wear and a little rust.
    def dishes(seed, cells):
        d, idx, pts, vec = voronoi(seed, cells, 0.9, k=4)
        r = np.random.default_rng(seed + 5)
        hh = (d * cells) ** 2 * r.uniform(.8, 1.3, len(pts))[idx] + r.uniform(-.22, .22, len(pts))[idx]
        return -np.log(np.exp(-7 * hh).sum(-1)) / 7            # soft minimum: rounded rims, no drawn lines
    w = gb(smooth(-.25, .3, fbm(132, 4, 3)), 6)
    dish = gb(dishes(131, 20) * w + dishes(137, 29) * .7 * (1 - w), 2.0)
    high = n01(dish - gb(dish, 26))
    pat = n01(kuwahara(flat_lum('Metal021'), 8))
    pit = smooth(0.50, 0.80, fbm(134, 30, 2))
    h = 11 * dish + 2.2 * fbm(135, 7, 3) - 1.4 * gb(pit, 1)
    val = 0.44 + 0.24 * (pat - .5) + 0.05 * (high - .5) - 0.14 * pit + 0.18 * fbm(136, 4, 4)
    lab = ramp(val, [(0, '#24262A'), (.25, '#42464B'), (.5, '#5F646A'), (.72, '#81878C'), (1, '#B4B9BA')])
    rustm = smooth(0.12, 0.60, fbm(138, 4, 5, gain=.6) + 0.20 * pit)
    lab = mix(lab, ramp(.5 + .5 * fbm(139, 16, 2), [(0, '#4A3126'), (1, '#80573C')]), 0.38 * rustm)
    _finish_lab('Props/L09_forged_iron', h, lab, rough=(0.36, 0.60), metal=np.clip(0.88 - 0.7 * rustm, 0, 1), relief=0.60, crease=0.05, edge=0.07, warm='#E8EDF0',
                smooth_extra=-0.26 * rustm, ao_k=.5)


# ================================================================ animal family

def bone():
    fibre = fbm(141, 6, 4, ax=8, ay=1)
    crack = np.maximum(strokes(142, 9, 260, 1.5, curl=0.04, vary=.4), strokes(143, 60, 90, 0.8, curl=0.06, vary=.9))
    lump = fbm(146, 4, 3)
    spong = smooth(0.05, .5, fbm(145, 4, 3))
    d, idx, pts, vec = voronoi(144, 52, 1.0, k=1)
    pr = np.random.default_rng(149).uniform(-.012, .0065, len(pts))[idx[..., 0]]
    pores = smooth(0.0, 0.0022, pr - d[..., 0]) * spong
    trav = n01(kuwahara(rot90(flat_lum('Ground060')), 9))
    h = 6.5 * lump + 2.0 * fibre - 4.5 * gb(crack, .9) - 4.0 * gb(pores, .9) + 0.8 * fbm(147, 22, 2)
    stain = smooth(0.10, 0.75, fbm(148, 4, 5, gain=.55) - 0.35 * lump)
    val = 0.71 + 0.06 * fibre + 0.10 * lump + 0.12 * (trav - .5) - 0.30 * gb(crack, .5) - 0.26 * pores - 0.17 * stain
    stops = [(0, '#46331F'), (.22, '#84694A'), (.48, '#BFA87F'), (.70, '#DFD2B5'), (.88, '#EDE4CF'), (1, '#F6F1E3')]
    finish('Props/L10_bone', h, val, stops, rough=(0.46, 0.80), relief=0.50, crease=0.28, edge=0.12, smooth_extra=0.06 * (1 - stain))


def hide():
    # Salt-cured sea-monster leather: pebbled grain, belly wrinkles, old bite scars.
    d, idx, pts, vec = voronoi(151, 62, 0.85, k=2)
    cell = (d[..., 1] - d[..., 0]) * 62
    peb = np.clip(cell * 1.6, 0, 1) ** 0.6
    pebz = 0.35 + 0.65 * smooth(-.25, .35, fbm(152, 4, 3))
    wr = np.abs(fbm(153, 5, 3, ax=1, ay=3)); wrinkle = np.exp(-(wr / 0.035) ** 2) * smooth(-0.3, .3, fbm(154, 3, 2))
    s = scan_height('Leather014', 1.0, hp=60); s = s / s.std()
    scar = strokes(155, 16, 130, 2.6, curl=0.35, vary=.6)
    scr = strokes(156, 200, 44, 0.8, curl=0.5, vary=.8)
    h = 3.2 * peb * pebz - 5.5 * gb(wrinkle, 1) + 2.0 * s + 3.0 * gb(scar, 1.4) + 3.5 * fbm(157, 4, 3)
    ct = np.random.default_rng(158).uniform(-1, 1, len(pts))[idx[..., 0]]
    val = 0.44 + 0.13 * (peb - .5) * pebz + 0.035 * ct - 0.13 * wrinkle + 0.15 * scar + 0.10 * scr + 0.15 * fbm(159, 3, 4)
    stops = [(0, '#22130C'), (.22, '#4C2D1B'), (.45, '#7A4C2E'), (.66, '#A06C42'), (.85, '#C6955F'), (1, '#E3BF8C')]
    finish('Props/L11_hide', h, val, stops, rough=(0.52, 0.80), relief=0.45, crease=0.32, edge=0.14, cav_scale=6)


def cloth():
    # Plaited palm leaf: flat strips over two, under two, each strip its own colour, gaps gone dark, edges lifting.
    K = 36
    su, sv = U * K + 0.10 * fbm(161, 6, 2), V * K + 0.10 * fbm(162, 6, 2)
    iu, iv = np.floor(su).astype(int), np.floor(sv).astype(int)
    fu, fv = su - iu, sv - iv
    rng = np.random.default_rng(163)
    tu, tv = rng.uniform(-1, 1, K), rng.uniform(-1, 1, K)
    wu, wv = rng.uniform(0.40, 0.47, K), rng.uniform(0.40, 0.47, K)
    eu = smooth(0, .10, wu[iu % K] - np.abs(fu - .5)); ev = smooth(0, .10, wv[iv % K] - np.abs(fv - .5))
    # height along each strip: rides up over two crossings, dives under two
    pu = np.cos(TAU * ((iv + fv + iu) / 4 - 0.25)); pv = np.cos(TAU * ((iu + fu + iv) / 4 + 0.25))
    hu = (0.55 + 0.45 * pu) * eu + 0.18 * eu * (1 - (2 * fu - 1) ** 2); hv = (0.55 + 0.45 * pv) * ev + 0.18 * ev * (1 - (2 * fv - 1) ** 2)
    top_u = hu > hv
    fib = np.where(top_u, fbm(164, 20, 3, ax=9, ay=1), fbm(165, 20, 3, ax=1, ay=9))
    tone = np.where(top_u, tu[iu % K], tv[iv % K])
    hh = np.maximum(hu, hv)
    h = 10 * hh + 1.1 * fib + 2.5 * fbm(166, 3, 2)
    side = np.where(top_u, np.abs(fu - .5) / .45, np.abs(fv - .5) / .45)
    split = strokes(167, 160, 34, 0.9, curl=0.02) * top_u + strokes(168, 160, 34, 0.9, along='u', curl=0.02) * ~top_u
    val = 0.20 + 0.42 * hh ** 0.8 + 0.09 * tone + 0.12 * fib - 0.06 * side ** 3 - 0.20 * split + 0.08 * fbm(169, 3, 3)
    stops = [(0, '#2D2214'), (.2, '#6A5432'), (.42, '#A98B58'), (.62, '#CDB180'), (.82, '#E3CFA4'), (1, '#F4E9CB')]
    green = np.where(top_u, np.roll(tu, 3)[iu % K], np.roll(tv, 3)[iv % K]) > 0.72
    tint = np.zeros((N, N, 3)); tint[..., 1] = -0.018 * green; tint[..., 2] = 0.010 * green
    finish('Props/L12_cloth', h, val, stops, tint=tint, rough=(0.74, 0.92), relief=0.62, crease=0.28, edge=0.10, cav_scale=5)


def leaf():
    # Sixteen leaflets side by side, 1/16 m each, running along V. Midrib in the middle of each strip, parallel veins beside it.
    K = 16
    su = U * K
    i = np.floor(su).astype(int) % K; f = su - np.floor(su)
    x = (f - .5) * 2
    rng = np.random.default_rng(171)
    tone, hue = rng.uniform(-1, 1, K)[i], rng.uniform(-1, 1, K)[i]
    vein = 0.5 + 0.5 * np.cos(TAU * (f * 7 + 0.10 * fbm(172, 4, 2, ay=1)))
    fine = fbm(173, 24, 3, ax=8, ay=1)
    rib = np.exp(-(x / 0.075) ** 2)
    ribline = np.exp(-((np.abs(x) - 0.13) / 0.05) ** 2)
    fold = 1 - np.abs(x)                                            # the leaflet is a shallow V, highest at the rib
    mott = fbm(174, 5, 4)
    blot = smooth(0.42, 0.62, fbm(175, 9, 4)) * smooth(0, .5, fbm(176, 3, 2))
    h = 7 * fold + 4.5 * rib - 2.2 * ribline + 1.4 * vein + 0.8 * fine + 1.5 * mott
    val = 0.44 + 0.13 * (vein - .5) + 0.07 * fine + 0.05 * tone + 0.30 * rib - 0.12 * ribline + 0.11 * mott + 0.05 * (fold - .5) - 0.10 * np.abs(x) ** 6
    stops = [(0, '#15341D'), (.2, '#24542B'), (.44, '#3F7F34'), (.62, '#66A03E'), (.8, '#9CC257'), (1, '#D3E08D')]
    tint = np.zeros((N, N, 3)); tint[..., 1] = 0.012 + 0.006 * hue + 0.020 * blot; tint[..., 2] = 0.004 + 0.005 * hue + 0.016 * blot; tint[..., 0] = 0.05 * blot
    finish('Props/L13_leaf', h, val, stops, tint=tint, rough=(0.38, 0.62), relief=0.42, crease=0.20, edge=0.07, warm='#F2F7C0', cav_scale=6)


def flesh():
    # Raw muscle: long bundles that split and rejoin, silver-skin and fat between them, wet.
    dx = 34 * fbm(181, 2, 3) + 9 * fbm(182, 6, 2)
    z = 0 * dx
    r1 = np.abs(fbm(183, 3, 2, ax=6, ay=1)); r2 = np.abs(fbm(184, 5, 2, ax=7, ay=1))
    s1 = warp(np.exp(-(r1 / .045) ** 2), dx, z); s2 = warp(np.exp(-(r2 / .05) ** 2), dx, z)
    round1, round2 = warp(np.clip(r1 / .35, 0, 1) ** .55, dx, z), warp(np.clip(r2 / .35, 0, 1) ** .6, dx, z)
    fibre = warp(fbm(185, 9, 4, ax=12, ay=1), dx, z)
    fat = s1 * smooth(-0.25, 0.30, fbm(186, 4, 3)) + .55 * s2 * smooth(.15, .5, fbm(190, 5, 3))
    fat = smooth(.25, .85, fat + .15 * fbm(191, 30, 2))
    clot = smooth(0.22, 0.6, fbm(187, 5, 4))
    h = 11 * round1 + 6 * round2 + 2.4 * fibre + 3.5 * fat + 3 * fbm(188, 5, 2)
    val = 0.27 + 0.13 * round1 + 0.10 * round2 + 0.13 * fibre - 0.15 * clot + 0.12 * fbm(189, 4, 3)
    lab = ramp(val, [(0, '#2A0709'), (.22, '#5E1417'), (.45, '#932A2B'), (.62, '#B24240'), (.82, '#CC7064'), (1, '#E3AB97')])
    lab = mix(lab, ramp(.5 + .4 * fibre, [(0, '#A8735A'), (.5, '#CDA787'), (1, '#E6D0B2')]), 0.62 * fat)
    _finish_lab('Props/L14_flesh', h, lab, rough=(0.16, 0.34), relief=0.42, crease=0.30, edge=0.05, warm='#FFD9C8', smooth_extra=0.05 * clot)


def coconut():
    # Husk: matted coir, thick wiry fibres with darker pith between.
    dx = 34 * fbm(191, 3, 3)
    f1 = warp(fbm(192, 9, 4, ax=9, ay=1), dx, 0 * dx); f2 = warp(fbm(193, 5, 3, ax=8, ay=1), dx, 0 * dx)
    st = np.maximum(strokes(194, 700, 90, 1.4, curl=0.16), strokes(195, 260, 130, 2.2, curl=0.10))
    gap = strokes(196, 130, 90, 2.6, curl=0.06, vary=.8)
    h = 3.4 * f1 + 4.0 * f2 + 5.0 * gb(st, .8) - 6 * gb(gap, 1.4) + 2 * fbm(197, 4, 2)
    val = 0.40 + 0.17 * f1 + 0.14 * f2 + 0.24 * st - 0.27 * gb(gap, .8) + 0.10 * fbm(198, 3, 3)
    stops = [(0, '#1D120A'), (.22, '#44291A'), (.45, '#6F4B2F'), (.66, '#95704A'), (.85, '#BD9A6B'), (1, '#DDC297')]
    finish('Props/L15_coconut_husk', h, val, stops, rough=(0.80, 0.97), relief=0.52, crease=0.34, edge=0.12)


# ================================================================ terrain

def _pebbles(seed, cells, keep, lo, hi):
    """Sparse shell grit and pebbles: lopsided, half buried."""
    wx, wy = .0016 * fbm(seed + 7, 60, 2), .0016 * fbm(seed + 8, 60, 2)
    d, idx, pts, vec = voronoi(seed, cells, 1.0, k=1)
    r = np.random.default_rng(seed + 1)
    m = len(pts)
    size = np.where(r.uniform(0, 1, m) > keep, r.uniform(lo, hi, m), 0)[idx[..., 0]]
    a, asp = r.uniform(0, np.pi, m)[idx[..., 0]], r.uniform(1.1, 2.4, m)[idx[..., 0]]
    x, y = vec[..., 0, 0] + wx, vec[..., 0, 1] + wy
    q = np.hypot((x * np.cos(a) + y * np.sin(a)) / asp, -x * np.sin(a) + y * np.cos(a)) / (size + 1e-9)
    dome = np.clip(1 - q ** 2, 0, 1) ** .5 * (size > 0)
    return dome, r.uniform(0, 1, m)[idx[..., 0]]


def _rows(seed, waves, across=.15, along=.20):
    """Wind ripples: noise let through only near one wavelength, so the rows wander, fork and run out by themselves. Phase and strength."""
    f = np.fft.fftfreq(N) * N; fx, fy = np.meshgrid(f, f)
    g = np.exp(-.5 * ((fy - waves) / (waves * across)) ** 2 - .5 * (fx / (waves * along)) ** 2)
    z = np.fft.ifft2(np.fft.fft2(np.random.default_rng(seed).normal(size=(N, N))) * g); a = np.abs(z)
    return np.angle(z), a / a.mean()


def _dimples(seed, cells, keep, lo, hi):
    """Small soft hollows with a low rim, as crabs, drops and old finger marks leave them."""
    wx, wy = .0075 * fbm(seed + 7, 20, 3), .0075 * fbm(seed + 8, 20, 3)
    d, idx, pts, vec = voronoi(seed, cells, 1.0, k=4); r = np.random.default_rng(seed + 1); m = len(pts); out = 0
    rad = np.where(r.uniform(0, 1, m) < keep, r.uniform(lo, hi, m), 1e-4); deep = r.uniform(.45, 1, m) * rad / hi; a, asp = r.uniform(0, np.pi, m), r.uniform(1, 2.3, m)
    for k in range(4):
        i = idx[..., k]; x, y = vec[..., k, 0] + wx, vec[..., k, 1] + wy; c, s = np.cos(a[i]), np.sin(a[i])
        q = np.hypot((x * c + y * s) / asp[i], -x * s + y * c) / rad[i]
        out = out + deep[i] * (.28 * np.exp(-((q - 1.12) / .28) ** 2) - np.clip(1 - q * q, 0, 1) ** 1.5)
    return out


def t_sand():
    # Clean dry sand: rows of wind ripples that come and go, dimples, crumbs, shell bits. No lumps and no stains: mounds are the business of
    # the ground itself, and anything larger than a hand would give the tile away. ChumTerrain.hlsl lays single grains over it.
    p, a = _rows(201, 23); q, b = _rows(202, 41, .2, .3); go = .25 + .75 * smooth(-.30, .35, fbm(203, 4, 3))
    row = np.tanh(1.2 * a) * (np.cos(p) + .16 * np.cos(2 * p) + .26 * np.sin(2 * p)); small = np.tanh(b) * np.cos(q) * (1 - go)
    pits = _dimples(204, 15, .55, .005, .019); crumb, _ = _pebbles(205, 64, .74, .0013, .0030); dome, tone = _pebbles(206, 38, .80, .0016, .0044)
    n = np.random.default_rng(207).normal(size=(N, N)); speck = gb(n, .75); speck = speck / speck.std(); dark = gb((n > 2.25).astype(float), .6)
    h = 1.75 * go * row * (1 - .7 * smooth(0, .4, -pits)) + .40 * small + 1.9 * pits + .8 * fbm(208, 8, 3) + .9 * crumb + 2.2 * dome + .15 * speck
    val = .62 + .022 * go * row + .035 * fbm(209, 6, 3) + .070 * speck - .45 * dark
    lab = ramp(val, [(0, '#8E7A63'), (.35, '#BCA484'), (.6, '#D3BA95'), (.8, '#E3CEAC'), (1, '#F2E4CB')])
    lab[..., 1:] *= (1 - .24 * smooth(0, .5, -pits) - .26 * smooth(.3, -.9, row) * go)[..., None]     # shade is grey light: hollows as yellow as the rest look stained
    lab[..., 0] -= .10 * np.clip(gb((dome > 0).astype(float), 2.2) - (dome > 0), 0, 1)
    lab = mix(lab, ramp(tone, [(0, '#77604E'), (.18, '#A98469'), (.35, '#D9B79C'), (.7, '#F6EEE3'), (.9, '#DDA896'), (1, '#9D8C8A')]), smooth(.08, .45, dome))
    _finish_lab('Terrain/sand', h, lab, rough=(.90, .99), relief=1.0, crease=.05, edge=.04, cav_scale=8, smooth_extra=.30 * smooth(.2, .6, dome), ao_k=.35)


def t_wet_sand():
    a = scan_height('Ground055S', 1.5, hp=120); a = a / a.std()
    a = warp(a, 16 * fbm(211, 3, 2), 16 * fbm(212, 3, 2))
    amp = 0.30 + 0.70 * smooth(-.35, .4, fbm(213, 3, 3))
    h = 5.2 * gb(a, 2.4) * amp + 6 * fbm(214, 3, 3) + .4 * fbm(215, 70, 2)
    low = smooth(0.25, -0.55, cavity(h, 40))
    val = 0.52 + 0.09 * cavity(h, 14) * amp - 0.17 * low + 0.09 * fbm(216, 4, 4) + 0.03 * fbm(217, 80, 2)
    dome, tone = _pebbles(218, 22, .92, .0022, .0052)
    h = h + 3.5 * dome
    lab = ramp(val, [(0, '#5C4830'), (.28, '#866C4D'), (.52, '#B08F62'), (.78, '#C8AB7E'), (1, '#DDC79E')])
    lab = mix(lab, ramp(tone, [(0, '#5E5148'), (.5, '#C0AE9A'), (1, '#E9DDCB')]), smooth(.10, .5, dome))
    _finish_lab('Terrain/wet_sand', h, lab, rough=(0.30, 0.52), relief=0.42, crease=0.10, edge=0.05, cav_scale=9, smooth_extra=0.22 * low, ao_k=.6)


def _blades(seed, tufts, per, length, width, h, lab, ramps, spread=1.0, lift=5.0):
    """Tufts of tapered grass blades radiating from a crown, painted bottom to top, dark at the root and light at the tip."""
    rng = np.random.default_rng(seed)
    crowns = rng.uniform(0, N, (tufts, 2))
    jobs = []
    for c in range(tufts):
        lean, tone, rr = rng.uniform(0, TAU), rng.uniform(-.10, .10), ramps[rng.integers(len(ramps))]
        for _ in range(int(per * rng.uniform(.6, 1.4))):
            jobs.append((rng.uniform(), c, lean + rng.normal(0, 1.5 * spread), tone, rr))
    jobs.sort(key=lambda j: j[0])
    n = 56                                            # dense enough that thin tips do not scallop
    t = np.linspace(0, 1, n)
    for z, c, a, tone, rr in jobs:
        L = length * rng.uniform(.55, 1.25); bend = rng.normal(0, .55)
        ang = a + bend * t
        px = crowns[c, 0] + rng.normal(0, 5) + np.cumsum(np.cos(ang)) * L / n
        py = crowns[c, 1] + rng.normal(0, 5) + np.cumsum(np.sin(ang)) * L / n
        w = width * rng.uniform(.7, 1.3) * (1 - t ** 1.7) + .4
        x0, y0 = int(px.min()) - 4, int(py.min()) - 4
        gx, gy = np.meshgrid(np.arange(x0, int(px.max()) + 5), np.arange(y0, int(py.max()) + 5))
        dd = (gx[..., None] - px) ** 2 + (gy[..., None] - py) ** 2
        k = dd.argmin(-1); d = np.sqrt(np.take_along_axis(dd, k[..., None], -1)[..., 0])
        tt = t[k]; m = np.clip(w[k] - d + .5, 0, 1)
        if m.max() <= 0:
            continue
        xx_, yy_ = gx % N, gy % N
        lab[yy_, xx_, 0] *= 1 - .13 * np.clip(1 - (d - w[k]) / 5, 0, 1) * (1 - m) * np.sin(np.pi * tt)          # contact shadow
        q = d / (w[k] + .3)
        v = .30 + .34 * tt + tone + .10 * z - .10 * q ** 2 + .08 * np.exp(-(q / .28) ** 2)
        lab[yy_, xx_] = lab[yy_, xx_] * (1 - m[..., None]) + ramp(v, rr) * m[..., None]
        h[yy_, xx_] = h[yy_, xx_] * (1 - m) + m * (lift * z + 7 * np.sin(np.pi * np.clip(tt * .8 + .1, 0, 1)) + 2 * (1 - q ** 2))
    return h, lab


def t_grass():
    l = n01(kuwahara(flat_lum('Grass007'), 5)); s = scan_height('Grass007', .8, hp=16); s = s / s.std()
    base = 2.0 * gb(s, 1) + 4 * fbm(225, 5, 3)
    val = .42 + .22 * (l - .5) + .16 * fbm(226, 5, 4)
    lab = ramp(val, [(0, '#1E2F1A'), (.3, '#345028'), (.6, '#50742F'), (1, '#7E9A45')])
    soil = smooth(0.30, 0.62, fbm(228, 5, 4))
    lab = mix(lab, ramp(.45 + .4 * fbm(229, 12, 3), [(0, '#2B2015'), (.5, '#4C3B28'), (1, '#7A6245')]), .7 * soil)
    g1 = [(0, '#26451F'), (.3, '#41702E'), (.55, '#61913A'), (.8, '#8DB64A'), (1, '#BCD171')]
    g2 = [(0, '#2D4A1F'), (.3, '#4F7A2D'), (.55, '#789B3C'), (.8, '#A3BA54'), (1, '#CFD785')]
    g3 = [(0, '#43401F'), (.35, '#777238'), (.6, '#A0954F'), (1, '#D3C383')]
    h, lab = _blades(222, 430, 7, 40, 1.9, base, lab, [g1, g1, g2])
    h, lab = _blades(223, 380, 8, 52, 2.4, h, lab, [g1, g2, g2, g1, g1, g3], lift=9)
    lab[..., 0] *= 1 + .06 * fbm(227, 3, 3)
    _finish_lab('Terrain/grass', h, lab, rough=(0.70, 0.95), relief=0.36, crease=0.24, edge=0.06, warm='#EEF0A8', cav_scale=8)


def _litter(seed, count, size, h0, lab0, palette, aspect=(.32, .5)):
    """Scatter individual fallen leaves, each with its own rib, curl, colour and drop shadow."""
    rng = np.random.default_rng(seed)
    h, lab = h0.copy(), lab0.copy()
    for _ in range(count):
        L = size * rng.uniform(.6, 1.35); W = L * rng.uniform(*aspect); R = int(L * .62) + 6
        cx, cy = rng.uniform(0, N, 2); a = rng.uniform(0, TAU)
        oy, ox = np.mgrid[-R:R + 1, -R:R + 1].astype(float)
        X, Y = ox - (cx - np.floor(cx)), oy - (cy - np.floor(cy))
        s, t = X * np.cos(a) + Y * np.sin(a), -X * np.sin(a) + Y * np.cos(a)
        s = s + .10 * L * np.sin(t / L * 3 + rng.uniform(0, 6)); u = s / (L * .5)
        half = W * .5 * np.clip(1 - np.abs(u) ** 2.1, 0, 1) ** .72 * (1 - .25 * u)
        e = half - np.abs(t); m = np.clip(e + .5, 0, 1) * (np.abs(u) < 1)
        q = np.clip(np.abs(t) / (half + 1e-3), 0, 1)
        veins = .5 + .5 * np.cos((u * 9 + q * 2.6) * TAU)
        yy_, xx_ = ((np.floor(cy) + oy).astype(int)) % N, ((np.floor(cx) + ox).astype(int)) % N
        base = h[yy_, xx_]
        top = np.percentile(base[m > .5], 80) if (m > .5).sum() > 3 else base.mean()
        lift = top + 2.2 + 4.5 * q ** 2 * rng.uniform(.3, 1.2) + 2.2 * u * rng.uniform(-1, 1) + 1.0 * np.exp(-(t / 1.6) ** 2)
        sh = np.clip(np.clip(half + 5 - np.abs(t - 3), 0, 6) / 6, 0, 1) * (np.abs(u) < 1.05) * (1 - m)
        lab[yy_, xx_, 0] = lab[yy_, xx_, 0] * (1 - .30 * sh)
        c = palette[rng.integers(len(palette))]
        v = .52 + rng.uniform(-.16, .16) + .13 * (veins - .5) - .22 * q ** 3 + .20 * np.exp(-(t / 1.5) ** 2)
        lab[yy_, xx_] = lab[yy_, xx_] * (1 - m[..., None]) + ramp(v, c) * m[..., None]
        h[yy_, xx_] = base * (1 - m) + lift * m
    return h, lab


def t_jungle_soil():
    s = scan_height('Ground068', 1.2, hp=80); s = s / s.std()
    l = n01(kuwahara(flat_lum('brown_mud_leaves_01'), 5))
    d, idx, pts, vec = voronoi(231, 34, 1.0, k=2)
    crumb = np.clip(1 - d[..., 0] * 34 / .8, 0, 1) ** .7
    h = 7 * s + 4 * crumb * smooth(-.2, .4, fbm(232, 5, 3)) + 1.2 * fbm(233, 30, 3)
    val = .40 + .22 * (l - .5) + .10 * cavity(h, 14) + .12 * fbm(234, 4, 4) + .07 * crumb
    lab = ramp(val, [(0, '#17110C'), (.25, '#33251A'), (.5, '#54402D'), (.75, '#7A6146'), (1, '#A58B69')])
    moss = smooth(.18, .5, fbm(235, 4, 4)); lab = mix(lab, ramp(.45 + .5 * fbm(236, 26, 3), [(0, '#1F2B14'), (.5, '#4A5E2A'), (1, '#809348')]), .75 * moss)
    dead = [(0, '#38271A'), (.35, '#6D5135'), (.6, '#98804F'), (1, '#C7AF7D')]
    red = [(0, '#331D15'), (.4, '#66402B'), (.65, '#8C5D3B'), (1, '#B98C60')]
    grn = [(0, '#1E3219'), (.4, '#42602C'), (.65, '#66803A'), (1, '#98A95A')]
    dark = [(0, '#1D140E'), (.5, '#4A3625'), (1, '#7E6446')]
    h, lab = _litter(237, 190, 84, h, lab, [dark, dark, dark, red])
    h, lab = _litter(238, 90, 108, h, lab, [dead, dark, dark, red, dead], aspect=(.26, .42))
    h, lab = _litter(239, 40, 66, h, lab, [grn, dead, dark])
    tw = np.maximum(strokes(240, 16, 150, 3.4, curl=.7, along='u'), strokes(241, 12, 120, 3.0, curl=.7))
    lab = mix(lab, ramp(.5 + .4 * fbm(242, 20, 2), [(0, '#3B2A1C'), (1, '#8F7453')]), tw); h = h + 8 * gb(tw, 1)
    _finish_lab('Terrain/jungle_soil', h, lab, rough=(0.70, 0.95), relief=0.45, crease=0.32, edge=0.09, cav_scale=8)


def t_cliff():
    planes, chips = _rockbase('marble_cliff_03', 251, kr=10)
    s = scan_height('Rock022', 1.2, hp=120); s = s / s.std()
    h = 17 * planes + 8 * chips + 3.0 * kuwahara(s, 6) + .8 * fbm(252, 30, 3)
    l = n01(kuwahara(flat_lum('Rock022', 80), 7))
    strata = fbm(253, 3, 4, ax=1, ay=4)
    val = .48 + .24 * (l - .5) + .12 * cavity(h, 45) + .11 * strata + .06 * fbm(254, 4, 4)
    lab = ramp(val, [(0, '#1F1D1D'), (.2, '#3A3B40'), (.45, '#66625B'), (.63, '#847C70'), (.82, '#A79E8E'), (1, '#CDC4B1')])
    lab[..., 2] += .016 * strata
    moss = smooth(.22, .5, fbm(255, 5, 4) - .35 * cavity(h, 20)); lab = mix(lab, ramp(.45 + .5 * fbm(256, 28, 3), [(0, '#2B3518'), (.5, '#5B6C34'), (1, '#8F9C55')]), .55 * moss)
    _finish_lab('Terrain/cliff', h, lab, rough=(0.76, 0.95), relief=0.60, crease=0.38, edge=0.20, cav_scale=9)


def t_reef():
    a = scan_height('coral_mud_01', 1.4, hp=100); a = a / a.std()
    b = scan_height('coral_fort_wall_01', 1.4, hp=120); b = b / b.std()
    # Colonies: domes of very different sizes, crowded in some places and absent in others.
    r = np.random.default_rng(262); n = 60
    px, py = r.uniform(0, 1, n), r.uniform(0, 1, n)
    rad = .018 + .062 * r.uniform(0, 1, n) ** 2.2
    dens = fbm(261, 3, 3); keep = dens[(py * N).astype(int), (px * N).astype(int)] > -.12
    best = np.full((N, N), -9.0); own = np.zeros((N, N), int)
    wob = .30 * fbm(263, 11, 4)
    for k in range(n):
        if keep[k]:
            dx, dy = (U - px[k] + .5) % 1 - .5, (V - py[k] + .5) % 1 - .5
            q = 1 - np.hypot(dx, dy) / rad[k] * (1 + wob); m = q > best
            best = np.where(m, q, best); own = np.where(m, k, own)
    live = smooth(0.0, 0.10, best); dome = np.sqrt(np.clip(1 - (1 - np.clip(best, 0, 1)) ** 2, 0, 1)); size = rad[own] * N
    kind = r.uniform(0, 1, n)[own]
    nz = np.random.default_rng(264).normal(size=(N, N)); band = gb(nz, 5) - gb(nz, 8.2); band = band / band.std()
    for _ in range(5):                                                  # brain coral: a labyrinth grown from band noise
        band = np.tanh(2.2 * band); band = gb(band, 5) - gb(band, 8.2); band = band / band.std()
    brain = smooth(-.5, .5, band)
    pd, _i, _p, _v = voronoi(265, 60, .8, k=1); poly = np.clip(pd[..., 0] * 60 / .5, 0, 1)
    isbrain = live * (kind > .55); ispoly = live * (kind <= .55)
    ground = 6 * gb(a, 1.2) + 7 * gb(b, 2.5)
    h = ground * (1 - .8 * live) + live * dome * size * .55 + isbrain * 5 * brain + ispoly * 4 * poly + fbm(266, 30, 3)
    val = .47 + .10 * cavity(ground, 12) + .13 * fbm(267, 5, 4) + .04 * fbm(268, 40, 2)
    lab = ramp(val, [(0, '#3B362D'), (.25, '#6A5F4C'), (.5, '#97886A'), (.75, '#BFAE88'), (1, '#E0D3B2')])
    alg = smooth(.05, .45, fbm(269, 5, 4)) * (1 - live); lab = mix(lab, ramp(.5 + .5 * fbm(270, 30, 2), [(0, '#38442B'), (1, '#75814E')]), .65 * alg)
    pink = smooth(.28, .5, fbm(271, 7, 4)) * (1 - live); lab = mix(lab, ramp(.5 + .4 * fbm(272, 22, 2), [(0, '#8A5968'), (1, '#C294A0')]), .5 * pink)
    cols = [[(0, '#5A4A3F'), (.5, '#8E7060'), (1, '#BE9F86')], [(0, '#4E4C38'), (.5, '#7F7A54'), (1, '#B0A980')], [(0, '#48504F'), (.5, '#6E7F78'), (1, '#A2AF9F')], [(0, '#574951'), (.5, '#866F78'), (1, '#B79FA2')]]
    which = r.integers(0, 4, n)[own]
    v = np.where(kind > .55, .38 + .26 * brain, .42 + .16 * poly) + .20 * (dome - .6) + .10 * fbm(273, 20, 3)
    for c in range(4):
        lab = mix(lab, ramp(v, cols[c]), .80 * live * (which == c))
    _finish_lab('Terrain/reef', h, lab, rough=(0.55, 0.88), relief=0.50, crease=0.28, edge=0.08, cav_scale=8)


ALL = dict(palm_bark=palm_bark, driftwood=driftwood, endgrain=endgrain, plank=plank, rope=rope, rock=rock, rock_mossy=rock_mossy, obsidian=obsidian,
           rusted_metal=rusted_metal, forged_iron=forged_iron, bone=bone, hide=hide, cloth=cloth, leaf=leaf, flesh=flesh, coconut=coconut,
           sand=t_sand, wet_sand=t_wet_sand, grass=t_grass, jungle_soil=t_jungle_soil, cliff=t_cliff, reef=t_reef)

if __name__ == '__main__':
    for k in (sys.argv[1:] or ALL):
        ALL[k]()
