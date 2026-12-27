"""APE: the player. A small stocky ape with a big round head, very long strong arms and hands made for slapping things.

Space: +X left, +Y up, +Z front, metres, feet on y = 0. Relaxed A-pose, palms down, mouth a few millimetres open.
The wearer sees hands and forearms from 30 cm away all day long, so that is where triangles and texels go.
Shapes: SDF sculpt per region + thousands of modelled fur locks, baked onto a clean low mesh that bends well.
"""
import sys
import numpy as np
from lib import mesh, parts, sdf
from lib.bake import blend_normals, lerp, smoothstep, srgb, write_set
from lib.build import TEXTURES, Model, rigid
from lib.detail import displace, warp
from lib.mesh import bez, unit
from lib.native import decimate, fbm, polyline, worley
from lib.paint import hsv_jitter, mottle, over, ramp, spots, tint
from lib.sdf import box, ell, rot, tube

f = np.float32
V3 = lambda *a: np.array(a, float)
SH, D1 = V3(.140, .400, -.012), unit(V3(.93, -.36, -.06)); EL = SH + .40 * D1
D2 = unit(V3(.955, -.28, .10)); WR = EL + .38 * D2
HF = unit(V3(.97, -.24, .04)); HB = unit(V3(0, 1, 0) - HF * HF[1]); HT = np.cross(HF, HB)  # fingers, back of the hand, thumb side
PALM = WR + .09 * HF                                                                       # what the tracked hand is
hand = lambda a, t, b: WR + HF * a + HT * t + HB * b
turn = lambda d, deg: d * np.cos(np.radians(deg)) + HT * np.sin(np.radians(deg))
def finger(base, d, lens, droop=(4, 9)):
    """Knuckle, middle joint, tip: sagging a little towards the palm."""
    p = [base]; a = 0
    for l, k in zip(lens, droop): a += np.radians(k); p.append(p[-1] + (d * np.cos(a) - HB * np.sin(a)) * l)
    return np.array(p)
TD = unit(HF * .66 + HT * .74 - HB * .12)
# The joints the animators know: they stay where they are, whatever the hand on them looks like.
JOINTS = [(finger(hand(.030, .038, -.006), TD, (.045, .040), (3, 6)), "thumb1_l", "thumb2_l"), (finger(hand(.098, .034, .002), turn(HF, 12), (.054, .048)), "finger1a_l", "finger1b_l"),
          (finger(hand(.105, .000, .004), HF, (.060, .052)), "finger2a_l", "finger2b_l"), (finger(hand(.096, -.034, .001), turn(HF, -13), (.051, .046)), "finger3a_l", "finger3b_l")]
def digit(j, t, deg, last):
    """A finger beside its bones: moved sideways only, so that both its joints still lie on the axes the bones bend about."""
    (a0, b0), (a1, b1) = [((P - WR) @ HF, (P - WR) @ HB) for P in JOINTS[j][0][:2]]; t1 = t + (a1 - a0) * np.tan(np.radians(deg)); m = hand(a1, t1, b1); return np.array([hand(a0, t, b0), m, m + (turn(HF, deg * 1.1) * np.cos(np.radians(13)) - HB * np.sin(np.radians(13))) * last])
# Four fingers and a thumb on three chains: the ring and the little finger always move together, as they nearly do in life.
FINGERS = [("thumb", JOINTS[0][0], (.0182, .0168, .0142), "thumb1_l", "thumb2_l"), ("finger1", digit(1, .0400, 9, .046), (.0134, .0126, .0109), "finger1a_l", "finger1b_l"), ("finger2", digit(2, .0132, 2, .052), (.0138, .0130, .0113), "finger2a_l", "finger2b_l"),
           ("finger3", digit(3, -.0134, -5, .049), (.0132, .0124, .0108), "finger3a_l", "finger3b_l"), ("finger4", digit(3, -.0390, -15, .037), (.0119, .0111, .0098), "finger3a_l", "finger3b_l")]
EYE, ER, HINGE = V3(.0445, .5600, .0890), .0262, V3(0, .500, .012)
_B = [("root", None, (0, 0, 0)), ("pelvis", "root", (0, .205, -.008)), ("spine", "pelvis", (0, .268, -.012)), ("chest", "spine", (0, .340, -.015)), ("neck", "chest", (0, .430, -.018)), ("head", "neck", (0, .470, -.010)), ("jaw", "head", tuple(HINGE)),
      ("eye_l", "head", tuple(EYE)), ("lid_l", "head", tuple(EYE)), ("clavicle_l", "chest", (.035, .405, -.010)), ("upperarm_l", "clavicle_l", tuple(SH)), ("forearm_l", "upperarm_l", tuple(EL)), ("hand_l", "forearm_l", tuple(WR))] + \
     [(b, p, tuple(P[i])) for P, a, bb in JOINTS for i, (b, p) in enumerate(((a, "hand_l"), (bb, a)))] + \
     [("thigh_l", "pelvis", (.062, .195, -.002)), ("shin_l", "thigh_l", (.094, .114, .028)), ("foot_l", "shin_l", (.074, .036, -.004))]
_r = lambda s: s[:-2] + "_r" if s and s.endswith("_l") else s
BONES = _B[:7] + [q for b in _B[7:] for q in ([b, (_r(b[0]), _r(b[1]), (-b[2][0], b[2][1], b[2][2]))])]
NAMES = [b[0] for b in BONES]; B = {b[0]: V3(*b[2]) for b in BONES}
LIPY = lambda x: .4830 + .85 * np.asarray(x) ** 2                                          # the mouth line, corners up: slightly daft

# ---------------------------------------------------------------- sculpts

def head_sculpt(h):
    S = sdf.Sculpt([0, .385, -.175], [.195, .725, .205], h, half=True)
    S.add(ell([0, .572, -.012], [.116, .108, .124])).add(ell([0, .622, -.022], [.090, .062, .096]), .05)
    S.add(tube([[0, .47, -.030], [0, .395, -.030]], [.078, .086]), .04)                     # neck
    S.add(ell([.060, .478, .030], [.052, .048, .072]), .045, both=True)                     # jaw muscle and cheeks
    S.add(tube([[0, .597, .102], [.040, .601, .106], [.080, .588, .084], [.101, .566, .050]], [.0235, .0245, .0190, .011]), .024, both=True) # brow
    S.add(ell([.070, .532, .074], [.032, .024, .032]), .03, both=True)
    S.add(ell([0, .494, .080], [.083, .053, .080]), .034).add(ell([0, .510, .118], [.057, .036, .046]), .02) # muzzle
    S.add(tube([[0, .580, .098], [0, .552, .118], [0, .533, .146]], [.012, .012, .0125]), .016)
    S.add(ell([0, .531, .1500], [.0235, .0130, .0150]), .010).add(ell([.0175, .5275, .146], [.0110, .0095, .0125]), .008, both=True)
    S.sub(ell([.0115, .5245, .1610], [.0062, .0046, .0085], rot(-25, 10, 0)), .004, both=True)
    x = np.linspace(0, .070, 8); z = .1545 - 11.5 * x ** 2 - 700 * x ** 4 * 1.0; lip = lambda dy, dz: np.stack([x, LIPY(x) + dy, z + dz], 1)
    S.add(tube(lip(.0125, -.0090), .0112), .012, both=True).add(tube(lip(-.0128, -.0100), .0115), .012, both=True)
    S.add(ell([0, .450, .098], [.050, .030, .046]), .03)                                     # chin
    S.sub(ell([.0460, .5600, .1110], [.0330, .0262, .0240]), .010, both=True)               # sockets
    S.add(tube([[.018, .5405, .101], [.045, .5315, .103], [.071, .5420, .084]], [.0052, .0070, .0050]), .010, both=True) # lower lid bags
    # ears: round, sticking out, with a rim and a hollow
    R = rot(0, -28, -8); S.add(ell([.112, .557, -.012], [.026, .029, .027]), .016, both=True).add(ell([.130, .562, -.014], [.0125, .0370, .0325], R), .013, both=True); S.sub(ell([.1455, .560, -.005], [.0135, .0265, .0225], R), .006, both=True)
    S.add(tube([[.118, .555, .007], [.128, .548, .010]], [.008, .006]), .010, both=True)
    # mouth: a slit that follows the lip line into a hollow
    S.sub(ell([0, .4715, .078], [.0540, .0250, .0560]), .004)
    def slit(X, Y, Z): return np.maximum(np.maximum(np.abs(Y - LIPY(X).astype(f)) - f(.0030), np.abs(X) - f(.0715)), f(.075) - Z)
    S.sub((slit, V3(-.08, .47, .07), V3(.08, .50, .21)), .003)
    return S.mesh()


def torso_sculpt(h):
    S = sdf.Sculpt([0, .115, -.175], [.225, .475, .175], h, half=True)
    S.add(ell([0, .345, -.012], [.152, .114, .124])).add(ell([0, .262, .010], [.130, .086, .116]), .05).add(ell([0, .202, -.008], [.102, .060, .088]), .05)
    S.add(ell([.052, .402, -.036], [.082, .046, .062]), .05, both=True).add(ell([.122, .392, -.012], [.060, .052, .058]), .045, both=True)
    S.add(ell([.052, .352, .064], [.058, .042, .040]), .032, both=True).add(ell([.062, .182, 0], [.050, .050, .052]), .03, both=True)
    S.add(tube([[0, .39, -.024], [0, .47, -.020]], [.086, .074]), .04).puff([[0, .365, .118], [0, .30, .125]], .018, -.006)
    return S.mesh()


def arm_shape(S, fingers=True):
    fr = sdf.frame(D1)[:, [2, 1, 0]]; R = np.stack([HF, HT, HB], 1)
    S.add(ell(SH + [.004, -.002, 0], [.078, .057, .060])).add(tube([SH, SH + .13 * D1, SH + .26 * D1, EL], [.0555, .0540, .0490, .0435]), .03)
    S.add(ell(SH + .185 * D1 + HT * .014 + HB * .004, [.080, .040, .039], fr), .03).add(ell(SH + .155 * D1 - HT * .016, [.088, .041, .038], fr), .03) # biceps, triceps
    S.add(tube([EL - .01 * D1, EL + .08 * D2, EL + .19 * D2, EL + .29 * D2, WR + .01 * D2], [.0440, .0490, .0415, .0335, .0295]), .03).add(ell(EL - HT * .0165 + HB * .002, .0375), .030)
    S.add(tube([WR - .03 * D2, hand(.03, 0, 0)], [.0292, .0292], flat=.80, up=HB), .02)
    S.add(box(hand(.056, .001, .000), [.050, .0490, .0178], R, .0170), .020)
    S.add(ell(hand(.042, .034, -.010), [.036, .021, .017], R), .014).add(ell(hand(.038, -.030, -.010), [.036, .021, .014], R), .014).add(ell(hand(.087, .000, -.0105), [.014, .049, .0110], R), .012) # pads
    for name, P, r, *_ in FINGERS[1:]: t = (P[0] - WR) @ HT; S.add(tube([hand(.022, t * .55, .006), hand(.066, t * .85, .0095), P[0] + HB * .0015], [.0080, .0085, .0110]), .009) # the bones of the back of the hand
    if fingers:
        for name, P, r, *_ in FINGERS:
            m = P[1] + (P[2] - P[1]) * .46; S.add(tube(np.vstack([P[0] - (P[1] - P[0]) * .35, P[0], P[1], P[2] - unit(P[2] - P[1]) * r[2]]), [r[0] * .95, r[0], r[1] * .97, r[2]]), .0032); S.add(ell(P[0] + HB * .0040, r[0] * 1.00), .008).add(ell(P[1] + HB * .0014, r[1] * 1.075), .005).add(ell(m + HB * .0008, (r[1] + r[2]) * .515), .004)
            S.add(ell((P[0] + P[1]) / 2 - HB * r[0] * .16, [r[0] * 1.25, r[0] * .90, r[0] * .90], R), .005)
            d = unit(P[2] - P[1]); n = unit(HB - d * (HB @ d)); S.add(ell(P[2] - d * r[2] * .95 - n * r[2] * .15, [r[2] * 1.10, r[2] * 1.02, r[2] * 1.05], np.stack([np.cross(n, d), n, d], 1)), .006)
    return S


def nails():
    """Plates on the fingertips: (centre, radii, frame)."""
    out = []
    for name, P, r, *_ in FINGERS: d = unit(P[2] - P[1]); n = unit(HB - d * (HB @ d)); out.append((P[2] - d * r[2] * 1.02 + n * r[2] * .66, V3(r[2] * .70, r[2] * .32, r[2] * .74), np.stack([np.cross(n, d), n, d], 1)))
    return out


def arm_sculpt(h):
    """The arm to the middle of the palm and, finer, the hand: each once plain, to fit the low mesh to, and once in full."""
    lo, hi = V3(.045, .055, -.105), V3(.995, .470, .125); c = np.array([hand(a, t, b) for a in (-.060, .232) for t in (-.088, .108) for b in (-.060, .044)]); box_ = (c.min(0), c.max(0))
    H = arm_shape(sdf.Sculpt(*box_, h * .62))
    for c, r, R in nails(): H.add(ell(c, r, R), .0012)
    return arm_shape(sdf.Sculpt(lo, hi, h * 1.6), False).mesh(), arm_shape(sdf.Sculpt(*box_, h), False).mesh(), arm_shape(sdf.Sculpt(lo, hi, h), False).mesh(), H.mesh()


def leg_sculpt(h, foot=True):
    S = sdf.Sculpt([-.02, -.012, -.085], [.175, .255, .145], h); hip, kn, an = B["thigh_l"], B["shin_l"], B["foot_l"]
    S.add(tube([hip + [0, .01, 0], kn, an + [0, .004, 0]], [.052, .0385, .0290])).add(ell(kn + [.002, -.030, -.018], [.030, .034, .028]), .025)
    if foot:
        S.add(ell([.075, .026, .022], [.031, .023, .052]), .02).add(ell([.073, .020, -.018], [.025, .020, .026]), .016)
        for i, (x, z, l) in enumerate(((.058, .070, .030), (.074, .076, .031), (.0895, .072, .028), (.103, .062, .025))): S.add(tube([[x, .018, z - .02], [x + .002, .0155, z], [x + .004, .0130, z + l - .012]], [.0135, .0122, .0110]), .010)
        S.add(tube([[.056, .020, .012], [.034, .0175, .036], [.024, .0145, .058]], [.0165, .0150, .0125]), .012)
    return S.mesh()

# ---------------------------------------------------------------- fur

def locks(V, F, mask, flow, count, L, w, lift=(.0015, .0050), seed=1, jitter=20, clump=None):
    """Clumps of hair laid along a flow field: arched blades that end in a point. The bake sees every one of them."""
    r = np.random.default_rng(seed); n = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]); a = np.linalg.norm(n, axis=1); c = V[F].mean(1); p = a * np.clip(mask(c, n / np.maximum(a, 1e-12)[:, None]), 0, 1); k = r.choice(len(F), count, p=p / p.sum())
    b = r.dirichlet([1, 1, 1], count).astype(f); N = mesh.fast_normals(V, F); P = (V[F[k]] * b[..., None]).sum(1); n = unit((N[F[k]] * b[..., None]).sum(1)); d = flow(P, n); d = unit(d - n * (d * n).sum(1, keepdims=True)); s = np.cross(d, n)
    an = np.radians(jitter) * (fbm(P, 22, 2, seed + 1) * 1.6 + r.normal(0, .35, count)); d, s = d * np.cos(an)[:, None] + s * np.sin(an)[:, None], s * np.cos(an)[:, None] - d * np.sin(an)[:, None]
    sz = (.75 + .5 * r.random(count)) * (1 + .35 * fbm(P, 9, 2, seed + 2)); LL = np.interp(r.random(count), [0, 1], L) * sz if np.ndim(L) == 1 else L(P) * sz; ww = np.interp(r.random(count), [0, 1], w) * sz; li = np.interp(r.random(count) if clump is None else np.clip(.5 + 1.1 * clump(P), 0, 1) * .75 + .25 * r.random(count), [0, 1], lift); bend = r.normal(0, .22, count)
    t = np.linspace(0, 1, 7)[None, :, None]; x = np.array([-1., 0, 1])[None, None, :]; wd = (1 - t ** 1.9) * (.72 + .95 * t * (1 - t)); G = P[:, None, None] + (d * LL[:, None])[:, None, None] * t[..., None] + (s * ww[:, None])[:, None, None] * (x * wd + (bend * LL / ww)[:, None, None] * t ** 2 * .5)[..., None]
    G = G + n[:, None, None] * ((li[:, None, None] * t ** 1.4) + ww[:, None, None] * .42 * (1 - x ** 2) * (1 - t) ** .6 - .0012 * (1 - t) - .0010 * np.abs(x))[..., None]
    V2 = G.reshape(-1, 3).astype(f); g = mesh.grid(3, 7, False); F2 = (g[None] + np.arange(count)[:, None, None] * 21).reshape(-1, 3).astype(np.int32); e = np.cross(V2[F2[:, 1]] - V2[F2[:, 0]], V2[F2[:, 2]] - V2[F2[:, 0]]); nn = np.repeat(n, len(g), 0); fl = (e * nn).sum(1) < 0; F2[fl] = F2[fl][:, ::-1]
    A = np.broadcast_to(t, (count, 7, 3)).reshape(-1); X = np.broadcast_to(x, (count, 7, 3)).reshape(-1); I = np.repeat(r.random(count), 21); return dict(V=V2, F=F2, attr=dict(lock=np.stack([A, X, I, np.ones(len(A))], 1).astype(f)))


def head_fur(P, N):
    x, y, z = np.abs(P[:, 0]), P[:, 1], P[:, 2]; e = (x / .092) ** 2 + ((y - .527) / np.where(y > .527, .100, .092)) ** 2; face = smoothstep(1.02, .94, e) * smoothstep(.010, .040, z); ear = smoothstep(.050, .044, np.linalg.norm(np.stack([(x - .134) * 1.4, y - .561, z + .010], 1), axis=1)) * smoothstep(.115, .120, x + .010 * np.clip(N[:, 2], -.3, 1)); return (1 - face) * (1 - ear)
def head_flow(P, N): d = P - V3(0, .565, .150); d[:, 1] -= .055 + .5 * np.abs(P[:, 0]); d[:, 0] *= .8; return d
def torso_fur(P, N): e = (P[:, 0] / .078) ** 2 + ((P[:, 1] - .345) / .058) ** 2; return 1 - smoothstep(1.05, .92, e) * (P[:, 2] > .02)
def torso_flow(P, N): q = P * f([1, 0, .8]); return V3(0, -1.0, 0) + q * 2.0 - f([1, 0, 0]) * np.sign(P[:, :1]) * smoothstep(.02, .09, P[:, 2])[:, None] * .5
along = lambda P: np.where((P - EL) @ (D1 + D2) < 0, (P - SH) @ D1, .40 + (P - EL) @ D2)
def arm_fur(P, N): return smoothstep(.748, .688, along(P) + fbm(P, 40, 2, 90) * .012)           # long locks stop short of the wrist,
def arm_clump(P): return fbm(np.stack([along(P) * 13, (P @ HT) * 60, (P @ HB) * 60], 1).astype(f), 1.0, 3, 95) # streaks about 1.5 cm wide and 7 cm long
def wrist_fur(P, N): s = along(P) + fbm(P, 55, 2, 94) * .010; return smoothstep(.680, .725, s) * smoothstep(.806, .738, s) * (1 + .5 * (N @ HB)) # short thin hair carries on over it and gives out
def arm_flow(P, N): s = along(P)[:, None]; return np.where(s < .40, D1, np.where(s < .78, D2, HF)) + V3(0, -.38, -.05) * smoothstep(.80, .70, s)
def leg_fur(P, N): return np.where(P[:, 1] > .050, 1.0, smoothstep(.25, .6, N[:, 1]) * smoothstep(.040, .026, P[:, 2] + fbm(P, 50, 2, 91) * .012) * (P[:, 1] > .022) * (P[:, 0] > .052))
def leg_flow(P, N): return V3(0, -1, 0) + f([0, 0, 1.6]) * smoothstep(.055, .02, P[:, 1])[:, None]


def tuft_hi(L, R, kind):
    """A big pointed clump of hair, grooved into strands: what every geometry tuft is baked from."""
    V, F = parts.tooth([0, 0, 0], [0, 1, 0], L, R, .22, [0, 0, 1], 72, 60, squash=.5); t = np.append(np.repeat(np.linspace(0, 1, 61)[:-1] ** .9, 72), 1).astype(f); a = np.arctan2(V[:, 2] - .22 * L * t ** 2, V[:, 0]); x = np.append(np.tile(np.linspace(-1, 1, 72), 60), 0)
    g = np.abs(np.sin(a * 5 + fbm(V, 30, 2, 3) * 2.0 + t * 1.5)) ** .6; V = displace(V, F, R * (.20 * (g - .7) + .05 * fbm(V * f([1, .1, 1]), 5 / R, 3, 4)) * (1 - t * .6)); return dict(V=V, F=F, attr=dict(lock=np.stack([.25 + .75 * t, x * 3, .5 + .3 * np.sin(a * 5), np.ones(len(t))], 1).astype(f)))


def tufts():
    """Strands that break the outline, in bunches: (base, direction, length, radius, flat side, bone)."""
    o = []; r = np.random.default_rng(5)
    def bunch(p, d, l, wide, side, bone, count):
        d = unit(d); a = unit(np.cross(d, side)); s = np.cross(a, d)
        for k in range(count): x = (k + .5) / count * 2 - 1 + r.normal(0, .10); o.append((p + a * x * wide + s * r.normal(0, wide * .22) - d * .006, unit(d + a * (x * .30 + r.normal(0, .08)) + s * r.normal(0, .10)), l * (1.06 - .30 * x * x) * r.uniform(.72, 1.05), .0062, side, bone))
    for x, y, z, dx, dy, dz, l, k in ((.004, .660, .056, .06, .30, -.70, .066, 7), (.034, .654, .030, .40, .20, -.72, .062, 5), (-.034, .653, .024, -.44, .18, -.72, .060, 5), (.004, .661, -.018, .02, .05, -1, .064, 6)): bunch(V3(x, y, z), V3(dx, dy, dz), l, .021, V3(0, 1, .35), "head", k)
    for y, z, dx, dy, dz, l in ((.548, .034, .54, -.62, -.56, .058), (.512, .036, .46, -.95, -.42, .064), (.480, .024, .30, -1, -.34, .054)):
        for s in (1, -1): bunch(V3(s * np.interp(y, [.478, .52, .56], [.076, .092, .099]), y, z), V3(s * dx, dy, dz), l, .016, V3(s, .25, .25), "head", 5)
    for s in (1, -1):
        m = V3(s, 1, 1); b = "_l" if s > 0 else "_r"
        for a, t, u, l in ((.075, .026, .036, .052), (.120, -.026, .034, .050)): bunch((SH + D1 * a + HT * t + HB * u) * m, (D1 * .92 + HB * .04 + HT * np.sign(t) * .15 - V3(0, .30, 0)) * m, l, .014, (HB + HT * t * 10) * m, "upperarm" + b, 4)
    return o

# ---------------------------------------------------------------- weights

def blend(s, joints, widths):
    """Weights along a limb: column i takes over from i - 1 across joints[i - 1] +- widths[i - 1]."""
    s = np.asarray(s, float); c = [np.ones_like(s)] + [smoothstep(j - w, j + w, s) for j, w in zip(joints, widths)] + [np.zeros_like(s)]; return [c[i] * (1 - c[i + 1]) if i else 1 - c[1] for i in range(len(c) - 1)]
def weigh(n, **k):
    W = np.zeros((n, len(NAMES)), f)
    for b, w in k.items(): W[:, NAMES.index(b)] += w
    return W / np.maximum(W.sum(1, keepdims=True), 1e-9)
def jaw_weight(P):
    x, y, z = P.T; q = np.arctan2(y - HINGE[1], z - HINGE[2]); lip = np.arctan2(LIPY(np.clip(x, -.07, .07)) - HINGE[1], np.maximum(.152 - 9 * x * x, .09) - HINGE[2]); sharp = (y < LIPY(np.clip(x, -.075, .075))).astype(float); soft = smoothstep(lip + .34, lip - .42, q); front = smoothstep(.074, .094, z + .1 * (.0715 - np.abs(x))) * smoothstep(.078, .070, np.abs(x)); rad = np.hypot(y - HINGE[1], z - HINGE[2])
    return (soft + (sharp - soft) * front) * smoothstep(.400, .440, y) * smoothstep(.010, .055, rad) * smoothstep(-.02, .03, z)
def head_weights(P): j = jaw_weight(P); k = smoothstep(.470, .412, P[:, 1]) * smoothstep(.10, .03, P[:, 2]) * (1 - j); return weigh(len(P), jaw=j, neck=k, head=(1 - j) * (1 - k))
def torso_weights(P):
    y = P[:, 1]; p, s, c, n = blend(y, [.240, .305, .415], [.035, .035, .030]); W = weigh(len(P), pelvis=p, spine=s, chest=c, neck=n)
    for b, sg in (("clavicle_l", 1), ("clavicle_r", -1)): k = smoothstep(.065, .150, P[:, 0] * sg) * smoothstep(.31, .385, y); W *= (1 - k)[:, None]; W[:, NAMES.index(b)] += k
    return W
def arm_weights(P):
    """The outside of the elbow turns over a short way and the inside over a long one: with ElbowPivot in ApeAnimator that is a round bend. The root of the arm belongs to the collarbone, so that the shoulder grows out of the chest instead of turning in it like a ball."""
    s = along(P); out = np.clip(((P - EL) @ -HT) / .045, -1, 1) * .5 + .5; u, l, h = blend(s, [.400, .776], [.066 - .028 * out, .034]); c = smoothstep(.075, -.020, s); return weigh(len(P), clavicle_l=c, upperarm_l=u * (1 - c), forearm_l=l, hand_l=h)
def leg_weights(P):
    a, b, c = B["thigh_l"], B["shin_l"], B["foot_l"]; s = np.where(P[:, 1] > b[1], (P - a) @ unit(b - a), np.linalg.norm(b - a) + (P - b) @ unit(c - b)); L1 = np.linalg.norm(b - a); L2 = np.linalg.norm(c - b); t, k, q = blend(s, [L1, L1 + L2 * .93], [.026, .020]); return weigh(len(P), thigh_l=t, shin_l=k, foot_l=q)


def six(V, F): n = mesh.face_normals(V, F); return np.abs(n).argmax(1) * 2 + (np.take_along_axis(n, np.abs(n).argmax(1)[:, None], 1)[:, 0] > 0)


def strip(V, F, U, ch=None): F2 = parts.outward(V, F); return (V, F2, U[:, ::-1] if F2 is not F and (F2 != F).any() else U)


# ---------------------------------------------------------------- assembly

def regions(h, fur=True):
    """High detail meshes of every body region: sculpt plus locks. Shared by the ape, its stumps and its severed pieces."""
    q = {}; k = 1 if fur else 0
    def reg(name, V, F, mask, flow, count, L, w, seed, soft=2, **o): V = mesh.relax(V, F, soft); q[name] = [dict(V=V, F=F, attr=dict(under=mask(V, mesh.fast_normals(V, F)).astype(f)))] + ([locks(V, F, mask, flow, count, L, w, seed=seed, **o)] if k else [])
    V, F = head_sculpt(h); V = warp(V, .0022, 9, 3); reg("head", V, F, head_fur, head_flow, 6500, (.020, .034), (.0050, .0078), 11)
    V, F = torso_sculpt(h * 1.2); reg("torso", V, F, torso_fur, torso_flow, 6500, (.026, .044), (.0060, .0092), 12)
    A, H, (V, F), (hV, hF) = arm_sculpt(h); near = lambda P: np.interp(along(P), [.52, .74], [1, .42]) * .030; reg("arm", V, F, arm_fur, arm_flow, 24000, near, (.0019, .0033), 13, lift=(.0008, .0062), jitter=13, clump=arm_clump); q["armbase"] = [dict(V=A[0], F=A[1])]; q["handbase"] = [dict(V=H[0], F=H[1])]
    hV = mesh.relax(hV, hF, 2); q["hand"] = [dict(V=hV, F=hF, attr=dict(under=smoothstep(.765, .715, along(hV)).astype(f)))]; q["arm"][0]["attr"]["under"] = smoothstep(.765, .715, along(q["arm"][0]["V"]) + fbm(q["arm"][0]["V"], 60, 2, 93) * .012).astype(f)
    if k: b = q["arm"][0]; w = locks(b["V"], b["F"], wrist_fur, arm_flow, 3000, lambda P: np.interp(along(P), [.70, .80], [.019, .010]), (.0011, .0021), lift=(.0008, .0022), seed=15, jitter=26); q["arm"].append(w); q["hand"].append(w)
    V, F = leg_sculpt(h); reg("leg", V, F, leg_fur, leg_flow, 2600, (.020, .034), (.0050, .0078), 14); L = leg_sculpt(h * 1.4, False); q["legbase"] = [dict(V=L[0], F=L[1])]
    return q


def rope(P, r, dense=8, strands=3, pitch=.030):
    """Twisted cord along P: dense mesh with real strands and a strand coordinate."""
    P = np.asarray(P, float); L = np.linalg.norm(np.diff(P, axis=0), axis=1).sum(); q = bez(P, max(40, int(L / .0016))); V, F, U = mesh.tube(q, r, 36, cap0=False, cap1=False); s = U.reshape(-1, 2)[:, 1]; k = np.empty(len(V)); k[F.ravel()] = s; a = np.tile(np.arange(36) * 2 * np.pi / 36, len(q)); u = np.abs(np.cos((a - k * 2 * np.pi / pitch * strands) / 2 * strands)) if False else np.abs(np.cos(strands * a / 2 - np.pi * k / pitch * 1.0)); return dict(V=displace(V, parts.outward(V, F, None) if False else F, 0 * u), F=F, u=u, k=k, a=a)


def build(h=.0024, q=None):
    m = Model("ape", "Ape", BONES); q = q or regions(h); n = NAMES
    # ------------------------------ head: decimated, dense round eyes and lips, sparse at the back and inside the mouth
    V, F = q["head"][0]["V"], q["head"][0]["F"]; x, y, z = np.abs(V[:, 0]), V[:, 1], V[:, 2]; inside = ((V[:, 0] / .0575) ** 2 + ((y - .4715) / .0285) ** 2 + ((z - .078) / .060) ** 2 < 1); lipd = np.hypot(y - LIPY(V[:, 0]), np.maximum(x - .072, 0)); eyed = np.linalg.norm(np.stack([x, y, z], 1) - EYE, axis=1); eard = np.linalg.norm(np.stack([x - .132, y - .56, z + .012], 1), axis=1)
    imp = .55 + 2.6 * np.exp(-(lipd / .014) ** 2) * (z > .06) + 2.6 * np.exp(-(np.maximum(eyed - .026, 0) / .012) ** 2) + 1.2 * np.exp(-(eard / .036) ** 2) + .8 * smoothstep(.03, .10, z); imp = np.where(inside & (lipd > .006), .10, imp); lv, lt, _ = decimate(V, F, 2050, imp); c = lv[lt].mean(1); lab = six(lv, lt); ins = ((c[:, 0] / .0575) ** 2 + ((c[:, 1] - .4715) / .0285) ** 2 + ((c[:, 2] - .078) / .060) ** 2 < 1); lab = np.where(ins, 6 + (mesh.face_normals(lv, lt)[:, 1] > 0), lab); lab = np.where((lab == 2) & (c[:, 1] < .45), 2, lab)
    m.add("head", lv, lt, head_weights(lv), charts=lab, cage=np.where(head_fur(lv, mesh.normals(lv, lt)) > .5, .012, .0045).astype(f), hi=q["head"], density=1.5, lod=.26, ao_dist=.06, sees=("eye",)).node = "ape_head"
    V, F, U = parts.eye(EYE, ER, (.10, .0, 1), 16, 8, .60); m.add("eye", V, F, rigid(len(V), "eye_l", n), U, mirror=True, density=2.6, cage=.003, hi=[dict(V=V, F=F, N=unit(V - EYE.astype(f)), attr=dict(eye=np.ones(len(V), f)))], lod=.4).node = "ape_head"
    # upper lids: a shell that sits up under the brow and turns down over the eye
    R = ER * 1.065; el = np.radians(np.linspace(17, 116, 5)); az = np.radians(np.linspace(-92, 92, 9)); G = np.array([[EYE + R * V3(np.sin(a) * np.cos(e) if np.cos(e) > 0 else np.sin(a) * .25, np.sin(e), np.cos(a) * np.cos(e)) for a in az] for e in el]); V = G.reshape(-1, 3).astype(f); F = mesh.grid(9, 5, False); U = parts.flat_grid(G)[F]; n0 = mesh.face_normals(V, F); fl = ((V[F].mean(1) - EYE) * n0).sum(1).mean() < 0
    if fl: F, U = F[:, ::-1], U[:, ::-1]
    m.add("lid", V, F, rigid(len(V), "lid_l", n), U, mirror=True, density=1.6, cage=.002, hi=[dict(V=V, F=F, N=unit(V - EYE.astype(f)), attr=dict(lid=np.repeat(np.linspace(0, 1, 5), 9)))], lod=0, ao_dist=.004).node = "ape_head"
    # teeth: two arches of blunt pegs with proper canines; tongue
    for nm, sg, bone, y0 in (("teethup", -1, "head", .4925), ("teethlow", 1, "jaw", .4660)):
        a = np.linspace(-1, 1, 13); cx = lambda t: np.stack([.0445 * np.sin(t * 1.25) / np.sin(1.25), np.full_like(t, y0), .078 + .0555 * np.cos(t * 1.32) - (.004 if sg > 0 else 0)], -1); outd = lambda t: np.stack([np.sin(t * 1.25), 0 * t, np.cos(t * 1.32)], -1); C = cx(a); O = outd(a); G = np.stack([C + O * .0045, C + O * .0052 + [0, sg * .006, 0], C + O * .003 + [0, sg * .0112, 0], C - O * .003 + [0, sg * .0105, 0], C - O * .004]); V = G.reshape(-1, 3).astype(f); F = mesh.grid(13, 5, False); U = parts.flat_grid(G)[F]
        S = sdf.Sculpt([-.06, y0 - .016, .06], [.06, y0 + .016, .15], .0008)
        for i, t in enumerate(np.linspace(-.94, .94, 12)): can = i in (3, 8); p, o = cx(np.array([t]))[0], unit(outd(np.array([t]))[0]); S.add(box(p + [0, sg * (.0055 if not can else .0070), 0], [.0040, .0068 if not can else .0092, .0034 if not can else .0042], np.stack([np.cross([0, 1, 0], o), [0, 1, 0], o], 1), .0030), .0006)
        S.add(tube(cx(np.linspace(-1, 1, 14)) - [0, sg * .004, 0], .0052), .002); hv, hf = S.mesh(); c0 = f([0, y0, .07])
        if ((V[F].mean(1) - c0) * mesh.face_normals(V, F)).sum(1).mean() < 0: F, U = F[:, ::-1], U[:, ::-1]
        m.add(nm, V, F, rigid(len(V), bone, n), U, density=1.3, cage=.004, hi=[dict(V=hv, F=hf, attr=dict(tooth=np.clip((hv[:, 1] - y0) * sg / .012, 0, 1) + .02))], lod=0, ao_dist=.008).node = "ape_head"
    P = V3([0, .4585, .045], [0, .4600, .075], [0, .4610, .105], [0, .4600, .121]).reshape(4, 3); S = sdf.Sculpt([-.035, .44, .02], [.035, .48, .135], .0012); S.add(tube(P, [.023, .0225, .0200, .0130], flat=.42)); S.sub(tube(P + [0, .0098, 0], .0018), .004); hv, hf = S.mesh(); lv, lt, _ = decimate(hv, hf, 90); m.add("tongue", lv, lt, rigid(len(lv), "jaw", n), charts=six(lv, lt), cage=.003, hi=[dict(V=hv, F=hf, attr=dict(tongue=np.ones(len(hv), f)))], lod=0, density=.8).node = "ape_head"
    # ------------------------------ torso, arms, legs: even rings
    V, F = q["torso"][0]["V"], q["torso"][0]["F"]; ys = [.142, .160, .182, .205, .230, .256, .282, .308, .334, .360, .384, .405, .424, .444, .462]; G = parts.rings(V, F, [(0, y, -.008) for y in ys], 20, up=(0, 0, -1)); F2, U, ch = parts.ring_mesh(G); V2, F2, U = strip(G.reshape(-1, 3).astype(f), F2, U); m.add("torso", V2, F2, torso_weights(V2), U, ch, cage=.012, hi=q["torso"], lod=.34, ao_dist=.08)
    for j, y, nm in ((0, .128, "hem"), (len(ys) - 1, .470, "collar")): # closes the bottom and the neck, for looking down at yourself
        P = np.vstack([G[j], G[j].mean(0) * [1, 0, 1] + [0, y, 0]]); k = len(G[j]); i = np.arange(k); F2 = np.stack([i, (i + 1) % k, np.full(k, k)], 1); s = (mesh.face_normals(P, F2)[:, 1].mean() > 0) == (j > 0); F2 = F2 if s else F2[:, ::-1]; m.add(nm, P, F2, torso_weights(P), (P[:, [0, 2]] * .6)[F2], cage=.012, hi=q["torso"], density=.5, lod=0)
    V, F = q["armbase"][0]["V"], q["armbase"][0]["F"]; ss = [-.056, -.030, .010, .045, .085, .150, .230, .300, .340, .368, .386, .402, .420, .442, .475, .525, .585, .645, .700, .740, .768, .790, .808]; pt = lambda s: SH + D1 * s if s < .40 else (EL + D2 * (s - .40) if s < .78 else WR + HF * (s - .78)); G = parts.rings(V, F, [pt(s) for s in ss], 12, up=-HB, far=.35)
    for i, sh in ((-2, .985), (-1, .90)): G[i] = G[i].mean(0) + (G[i] - G[i].mean(0)) * sh # its end dives under the skin of the hand
    F2, U, ch = parts.ring_mesh(G); vv = np.linspace(0, U[..., 1].max(), 600); mm = 1 + .75 * smoothstep(.70, .80, vv); U = np.stack([U[..., 0] * np.interp(U[..., 1], vv, mm), np.interp(U[..., 1], vv, np.cumsum(mm) * (vv[1] - vv[0]))], -1).astype(f) # more texels towards the wrist: that end is always in view
    V2, F2, U = strip(G.reshape(-1, 3).astype(f), F2, U); s = along(V2); m.add("arm", V2, F2, arm_weights(V2), U, ch, cage=(.0125 - .0080 * smoothstep(.68, .76, s)).astype(f), hi=q["arm"], mirror=True, lod=.30, density=1.25, ao_dist=.06)
    # palm: cut from the sculpt; fingers: tubes with rings where they bend
    V, F = q["handbase"][0]["V"], q["handbase"][0]["F"]; a = (V[F].mean(1) - WR) @ HF; V, F = mesh.compact(V, F[a > .002]); lv, lt, _ = decimate(V, F, 322, .6 + .6 * smoothstep(.03, .09, (V - WR) @ HF)); nb = mesh.face_normals(lv, lt) @ HB; m.add("palm", lv, lt, arm_weights(lv), charts=(nb > .1).astype(int), cage=.0045, hi=q["hand"], mirror=True, density=2.3, lod=.30, ao_dist=.030)
    for name, P, r, b0, b1 in FINGERS:
        d0, d1 = unit(P[1] - P[0]), unit(P[2] - P[1]); L0, L1 = np.linalg.norm(P[1] - P[0]), np.linalg.norm(P[2] - P[1]); e = r[2]; C = [P[0] - d0 * .010, P[0] + d0 * L0 * .30, P[1] - d0 * r[1] * .95, P[1], P[1] + d1 * r[1] * .95, P[1] + d1 * (L1 - e * 1.5), P[2] - d1 * e * .72, P[2] - d1 * e * .28, P[2] - d1 * e * .05]; R = [r[0] * 1.02, r[0] * .99, r[1] * 1.02, r[1] * 1.085, r[1] * 1.00, r[2] * 1.05, r[2] * .96, r[2] * .70, r[2] * .34]
        V, F, U = mesh.tube(C, R, 9, up=-HB, phase=np.pi / 9); s = (V - P[0]) @ d0; s = np.where(s > L0 * .8, np.maximum(L0 + (V - P[1]) @ d1, L0 * .8), s); w0, w1, w2 = blend(s, [0, L0], [.011, .0115]); F2 = parts.outward(V, F); U = U if F2 is F else U[:, ::-1]; m.add(name, V, F2, weigh(len(V), hand_l=w0, **{b0: w1, b1: w2}), U, cage=.0030, hi=q["hand"], mirror=True, density=2.6, lod=.34, ao_dist=.012)
    V, F = q["legbase"][0]["V"], q["legbase"][0]["F"]; a, b, c = B["thigh_l"], B["shin_l"], B["foot_l"]; C = [a + (b - a) * t for t in (-.10, .15, .45, .72, .90, 1.0)] + [b + (c - b) * t for t in (.12, .32, .60, .85, 1.05)]; G = parts.rings(V, F, C, 10, up=(0, 0, -1), far=.2); F2, U, ch = parts.ring_mesh(G); V2, F2, U = strip(G.reshape(-1, 3).astype(f), F2, U); m.add("leg", V2, F2, leg_weights(V2), U, ch, cage=.011, hi=q["leg"], mirror=True, lod=.30, density=.9, ao_dist=.05)
    V, F = q["leg"][0]["V"], q["leg"][0]["F"]; V, F = mesh.compact(V, F[V[F].mean(1)[:, 1] < .046]); lv, lt, _ = decimate(V, F, 296, .6 + .7 * smoothstep(.04, .07, V[:, 2])); m.add("foot", lv, lt, rigid(len(lv), "foot_l", n), charts=(mesh.face_normals(lv, lt)[:, 1] > -.2).astype(int), cage=.007, hi=q["leg"], mirror=True, density=1.0, lod=.28, ao_dist=.03)
    # ------------------------------ tufts that break the outline
    L, R = .06, .0062; V, F = parts.tooth([0, 0, 0], [0, 1, 0], L, R, .30, [0, 0, 1], 3, 2, squash=.7); T = tufts(); cp = {None: [], "ape_head": []}
    for b, d, l, rad, sd, bone in T: v, _ = parts.tooth(b, d, l, rad, .30, sd, 3, 2, squash=.7); cp["ape_head" if bone == "head" else None].append((v, rigid(len(v), bone, n), False))
    U = parts.tooth_uv(3, 2, 2 * np.pi * R * .85, L); F2 = parts.outward(V, F, V.mean(0)); U = U if (F2 == F).all() else U[:, ::-1]
    for nd in cp: p = m.add("tuft" + (nd or ""), V, F2, rigid(len(V), "head", n), U, copies=cp[nd], density=1.2, cage=.007, hi=[tuft_hi(L, R, nd)], lod=.6, ao_dist=.02); p.template = True; p.node = nd
    # ------------------------------ neckerchief and rope belt
    tb = parts.BVH(q["torso"][0]["V"], q["torso"][0]["F"]); a = np.linspace(-np.pi, np.pi, 19); ring = np.stack([.0915 * np.sin(a), .4330 - .020 * np.cos(a), -.018 + .0885 * np.cos(a)], 1); V, F, U = mesh.tube(ring, .0125, 7, cap0=False, cap1=False); hv, hf, _ = mesh.tube(bez(ring, 260), .0128, 40, cap0=False, cap1=False); s = np.repeat(np.linspace(0, 1, 260), 40); hv = displace(hv, hf, .0022 * np.sin(np.tile(np.arange(40), 260) * 2 * np.pi / 8 + s * 60 + fbm(hv, 60, 2, 8) * 2.5))
    def out(V, F, U): k = ((V[F].mean(1) - (V[F].mean(1) * [1, 0, 1] / np.maximum(np.linalg.norm(V[F].mean(1) * [1, 0, 1], axis=1), 1e-6)[:, None] * .09 + V[F].mean(1) * [0, 1, 0])) * mesh.face_normals(V, F)).sum(1).mean() < 0; return (F[:, ::-1], None if U is None else U[:, ::-1]) if k else (F, U)
    F, U = out(V, F, U); hf, _ = out(hv, hf, None); W = weigh(len(V), chest=np.full(len(V), .55), neck=np.full(len(V), .45)); m.add("scarfband", V, F, W, U, cage=.004, hi=[dict(V=hv, F=hf, attr=dict(cloth=np.stack([np.ones(len(hv)), s * 0, s], 1)))], lod=.4, density=1.0, ao_dist=.03)
    def flap(us, vs, off, fold=0):
        G = []
        for v in vs:
            w = .068 * (1 - v ** 1.25) + .004 * (1 - v); y = .416 - .088 * v; p = np.stack([us * w + .004 * np.sin(v * 5), np.full(len(us), y) - .010 * (1 - v) * us ** 2 * -1, np.full(len(us), .4)], 1); t, k, _ = tb.cast(p, np.tile(f([0, 0, -1]), (len(us), 1))); z = np.where(k >= 0, .4 - t, .05); z = np.maximum(z, .062 - .03 * us ** 2 * (1 - v)); G.append(np.stack([p[:, 0], p[:, 1], z + off + fold * (fbm(np.stack([p[:, 0] * 2.4, p[:, 1] * .7, 0 * z], 1), 26, 3, 9) + .3 * np.sin(us * 7 + v * 3)) * (1 - .3 * v)], 1))
        return np.array(G)
    G = flap(np.linspace(-1, 1, 7), np.linspace(0, 1, 6), .0095); V = G.reshape(-1, 3).astype(f); F = mesh.grid(7, 6, False); U = parts.flat_grid(G)[F]; H = flap(np.linspace(-1, 1, 90), np.linspace(0, 1, 80), .0095, .0035); hv = H.reshape(-1, 3).astype(f); hf = mesh.grid(90, 80, False)
    if mesh.face_normals(V, F)[:, 2].mean() < 0: F, U = F[:, ::-1], U[:, ::-1]
    if mesh.face_normals(hv, hf)[:, 2].mean() < 0: hf = hf[:, ::-1]
    m.add("scarfflap", V, F, weigh(len(V), chest=np.ones(len(V)), neck=.15 * smoothstep(.38, .42, V[:, 1])), U, cage=.007, hi=[dict(V=hv, F=hf, attr=dict(cloth=np.stack([np.ones(len(hv)), np.repeat(np.linspace(0, 1, 80), 90), np.tile(np.linspace(-1, 1, 90), 80)], 1)))], lod=.5, density=1.0, ao_dist=.02)
    V0, F0 = q["torso"][0]["V"], q["torso"][0]["F"]; r0 = parts.rings(V0, F0, [(0, .222, -.008), (0, .2222, -.008)], 18, up=(0, 0, -1))[0]; c0 = r0.mean(0); r0 = c0 + (r0 - c0) * (1 + .0075 / np.linalg.norm(r0 - c0, axis=1, keepdims=True)) + V3(0, .010, 0) * np.linspace(-1, 1, 18)[:, None] ** 2 * 0; r0[:, 1] += .010 * (r0[:, 2] < 0); L_ = np.vstack([r0, r0[:1]]); V, F, U = mesh.tube(L_, .0085, 7, cap0=False, cap1=False); H = rope(L_, .0085); F, U = out(V, F, U); hf, _ = out(H["V"], H["F"], None); hv = displace(H["V"], hf, .0030 * (H["u"] - .75))
    m.add("belt", V, F, torso_weights(V), U, cage=.0045, hi=[dict(V=hv, F=hf, attr=dict(rope=np.stack([H["u"] + .01, H["k"]], 1)))], lod=.45, density=1.0, ao_dist=.02)
    k0 = r0[np.argmax(r0[:, 2] + r0[:, 0] * .6)] + V3(0, 0, .004); E = [(k0 + V3(0, .006, 0), k0 + V3(.014, -.012, .010), k0 + V3(.020, -.052, .006)), (k0 + V3(0, .006, 0), k0 + V3(-.012, -.014, .010), k0 + V3(-.020, -.040, .008))]
    for i, e in enumerate(E): V, F, U = mesh.tube(bez(e, 5), [.0105, .0080, .0075, .0082, .0100], 6); H = rope(bez(e, 12), .0078); F2 = parts.outward(V, F); hf = parts.outward(H["V"], H["F"]); hv = displace(H["V"], hf, .0026 * (H["u"] - .75) + .004 * smoothstep(.75, 1, H["k"] / H["k"].max()) * fbm(H["V"], 300, 2, 3)); m.add(f"ropeend{i}", V, F2, rigid(len(V), "pelvis", n), U if F2 is F else U[:, ::-1], cage=.006, hi=[dict(V=hv, F=hf, attr=dict(rope=np.stack([H["u"] + .01, H["k"]], 1)))], lod=0, density=.8, ao_dist=.02)
    return m


# ---------------------------------------------------------------- paint
PALM_LINES = [[hand(.030, .030, -.03), hand(.058, .012, -.03), hand(.086, .030, -.03)], [hand(.080, -.040, -.03), hand(.070, -.010, -.03), hand(.060, .018, -.03)], [hand(.020, -.012, -.03), hand(.046, -.004, -.03), hand(.088, .004, -.03)]]


def skin(P, N, seed=0):
    """Leathery ape skin: height in metres and a 0..1 crease mask, fine enough for a hand held up to the eyes."""
    q = P + np.stack([fbm(P, 60, 2, 70 + i) for i in range(3)], 1) * f(.0025); a, b, _ = worley(q, 230, 1, 71 + seed); cr = np.exp(-((b - a) / .00075) ** 2); a, b, _ = worley(q * f([1, 1, 1.2]), 90, 1, 72 + seed); c2 = np.exp(-((b - a) / .0011) ** 2); return -.00026 * cr - .00034 * c2 * (.5 + .5 * fbm(P, 30, 2, 73)) + .00022 * fbm(P, 420, 2, 74), np.clip(cr * .55 + c2 * .6, 0, 1)


def paint_rows(b):
    """Everything about the ape's surface as rows: linear colour, tangent normal, occlusion, thinness, smoothness, fur mask."""
    P, N, a, is_ = b.P, b.N, b.a, b.is_part; n = len(P); z0 = np.zeros(n, f); get = lambda k, w=0: a[k] if k in a else (np.zeros((n, w), f) if w else z0); any_ = lambda *k: np.logical_or.reduce([is_.get(i, np.zeros(n, bool)) for i in k]); ao = b.ao; cav = 1 - ao
    x, y, z = np.abs(P[:, 0]), P[:, 1], P[:, 2]; hd = any_("head"); arm = any_("arm", "palm", "thumb", "finger1", "finger2", "finger3", "finger4"); leg = any_("leg", "foot"); tor = any_("torso", "hem", "collar")
    mir = P * f([1, 1, 1]); mir[:, 0] = np.abs(P[:, 0]); lk = get("lock", 4); fur = np.clip(np.maximum(lk[:, 3], get("under")), 0, 1); hair = np.where(arm, np.maximum(smoothstep(.4, .6, lk[:, 3]), smoothstep(.10, .90, get("under"))), smoothstep(.4, .6, fur)); t, lx, lid = lk[:, 0], lk[:, 1], lk[:, 2]; on = smoothstep(.3, .7, lk[:, 3])
    # ------------------------------ skin
    c = ramp(fbm(P, 26, 4, 60) * .55 + mottle(P, .016, 61, .35) * .25, (-.5, "#4a2f27"), (0, "#6d483a"), (.5, "#8a604e")); q = mir - WR.astype(f); fa, ft, fb = q @ HF, q @ HT, q @ HB; under = smoothstep(.15, -.45, N @ (HB if True else HB)) * arm * (fa > -.02); sole = leg * smoothstep(-.1, -.6, N[:, 1])
    c = lerp(c, ramp(fbm(P, 40, 3, 62), (-.4, "#94644f"), (.4, "#c4957c")), np.clip(under + sole, 0, 1) * .92); e = (x / .060) ** 2 + ((y - .498) / .040) ** 2; muz = smoothstep(1.35, .55, e) * hd * (z > .06); c = lerp(c, c * 1.0 + srgb("#a87c63") * .42, muz * .85); c = lerp(c, srgb("#b98a70"), smoothstep(1.2, .3, (P[:, 0] / .07) ** 2 + ((y - .345) / .052) ** 2) * tor * .35)
    lipd = np.hypot(y - LIPY(np.clip(P[:, 0], -.0715, .0715)), np.maximum(x - .0715, 0) * 1.2); lip = np.exp(-(np.maximum(lipd - .003, 0) / .0085) ** 2) * hd * (z > .07); c = lerp(c, ramp(fbm(P * f([1, .3, 1]), 120, 3, 63), (-.5, "#6b352f"), (.5, "#a4645a")), lip * .75); ec = np.linalg.norm(mir - EYE.astype(f), axis=1); rim = np.exp(-(np.maximum(ec - ER * 1.02, 0) / .0060) ** 2) * hd; c = lerp(c, srgb("#3b221c"), rim * .70); inear = hd * (x > .112) * smoothstep(.034, .024, np.linalg.norm(np.stack([x - .138, y - .561, z + .010], 1), axis=1)); c = lerp(c, srgb("#9a5f52"), inear * .6); nose = np.exp(-(((x / .024) ** 2 + ((y - .529) / .014) ** 2)) ** 2) * (z > .13) * hd; c = lerp(c, srgb("#4b2d28"), nose * .55)
    hk, cr = skin(P, N); c = c * (1 - .38 * cr * (1 - hair))[:, None]; c = lerp(c, srgb("#3a1f19"), smoothstep(.35, .9, cav) * .55); c = hsv_jitter(c, fbm(P, 18, 3, 64) * .9, fbm(P, 9, 2, 65) * .3, fbm(P, 75, 3, 66) * .16)
    # creases across the finger joints, lines in the palm, nails
    line = z0.copy()
    if arm.any():
        i = np.where(arm & (fa > .0))[0]; p = mir[i]; L = np.zeros(len(i), f)
        for crv in PALM_LINES: d, tt = polyline(p, bez(crv, 24).astype(f)); d = np.sqrt(np.maximum(d ** 2 - ((p - WR.astype(f)) @ HB + .03) ** 2, 0)); L = np.maximum(L, np.exp(-(d / .0011) ** 2) * np.sin(np.pi * np.clip(tt, .03, .97)) ** .4 * under[i])
        for _, J, r, *_ in FINGERS:
            for k, wide, cnt in ((1, .011, 5), (0, .006, 2)):
                d = unit(J[k + 1] - J[k]); s = (p - J[k].astype(f)) @ d; rad = np.linalg.norm(p - J[k].astype(f) - s[:, None] * d.astype(f), axis=1); near = (np.abs(s) < wide) & (rad < r[k] * 1.6); fold = np.abs(((s + fbm(p, 120, 2, 67) * .0016) / wide * cnt / 2 + .5) % 1 - .5) * 2 * wide / cnt; L = np.maximum(L, np.exp(-(fold / .00055) ** 2) * near * smoothstep(wide, wide * .5, np.abs(s)) * .9)
        line[i] = L; hk = hk - .0006 * line; c = lerp(c, c * .45, line * .75)
        for c0, r, R in nails(): q = (mir - c0.astype(f)) @ R; k = np.sqrt((q[:, 0] / r[0]) ** 2 + (q[:, 2] / r[2]) ** 2); nl = smoothstep(1.04, .96, k) * arm * (q[:, 1] > -.002) * (N @ R[:, 1] > .1); c = lerp(c, ramp(q[:, 2] / r[2] + fbm(P, 90, 2, 68) * .25, (-1, "#6d4a3a"), (.2, "#8f705a"), (.75, "#c9b393"), (1, "#8a7458")), nl * .92); hk = np.where(nl > .3, .00004 * fbm(q * f([500, 10, 40]), 1, 2, 69), hk); cr = cr * (1 - nl); line = np.maximum(line, nl * 0); c = lerp(c, srgb("#3a221a"), np.exp(-((k - 1.03) / .07) ** 2) * (q[:, 1] > -.003) * (N @ R[:, 1] > 0) * arm * .6); b.nail = np.maximum(getattr(b, "nail", z0), nl)
    sm = .40 + .07 * fbm(P, 50, 3, 75) + .14 * lip + .10 * nose - .12 * cr; thin = np.clip(.22 + .45 * inear + .3 * lip + .1 * rim, 0, 1)
    if hasattr(b, "nail"): sm = sm + b.nail * .22
    # ------------------------------ inside of the mouth
    m = hd * smoothstep(1.02, .90, (P[:, 0] / .0575) ** 2 + ((y - .4715) / .0275) ** 2 + ((z - .078) / .0600) ** 2); c = lerp(c, ramp(z + fbm(P, 60, 3, 76) * .01, (.02, "#1c0507"), (.07, "#5a1a1e"), (.12, "#94403c")), m); sm = lerp(sm, np.full(n, .72, f), m); thin = np.maximum(thin, m * .5); hk = hk * (1 - m)
    tg = any_("tongue"); c = np.where(tg[:, None], ramp(fbm(P, 90, 3, 77) * .6 + (z - .08) * 5, (-.4, "#7d2f33"), (.3, "#c0686a")), c); hk = np.where(tg, .00025 * fbm(P, 700, 2, 78), hk); sm = np.where(tg, .66, sm); thin = np.where(tg, .7, thin); tt = any_("teethup", "teethlow"); u = get("tooth"); gum = smoothstep(.36, .20, u); c = np.where(tt[:, None], lerp(ramp(u + fbm(P, 120, 2, 79) * .12, (.2, "#a8875a"), (.6, "#d9c79f"), (1, "#e9dfc6")), np.tile(srgb("#8e3f3d"), (n, 1)), gum), c); sm = np.where(tt, .74, sm); hk = np.where(tt, 0, hk)
    # ------------------------------ fur: dark roots, bleached tips, every clump its own shade; the owner's colour multiplies it
    strand = fbm(np.stack([lx * np.where(arm, 1.3, 3.2) + lid * 90, t * 1.6, lid * 40], 1), 1.0, 3, 80); shade = ramp(t * .92 + strand * .22 + (lid - .5) * .22, (.0, "#6a6260"), (.35, "#a29a94"), (.72, "#d9d2c8"), (1.05, "#fff8ea")); und = np.where(arm[:, None], srgb("#857c75"), srgb("#4b4442")) * (1 + .3 * fbm(P, 120, 2, 81))[:, None]; fc = lerp(und, shade, on); fc = fc * (1 + .55 * arm_clump(P) * arm)[:, None]; big = fbm(P, 7, 3, 82) * .16 + fbm(P, 24, 3, 83) * .10; fc = fc * (1 + big + strand * .16)[:, None]
    back = smoothstep(.02, -.08, P[:, 2]) * (tor | hd); belly = tor * smoothstep(.02, .10, P[:, 2]) * smoothstep(.33, .27, y); crown = hd * smoothstep(.60, .68, y); fc = fc * (1 - .20 * back - .14 * crown + .16 * belly)[:, None]; fc = fc * (1 - np.where(arm, .20, .42) * smoothstep(.25, .85, cav))[:, None]
    fc = fc * .47 / max(float(fc[hair > .5].mean()), 1e-3); fc = fc / (1 + 1.2 * np.maximum(fc - .68, 0)) # the shader multiplies by the owner's colour x 2.1; tips stay well below white, or a grey coat in the sun has white chips in it
    tf = any_("tuft", "tuftape_head"); h_ = hair[:, None]; c = np.where(arm[:, None], (c * (1 - h_) + np.clip(fc, 0, 1) * h_ * .32) / (1 - h_ + h_ * .32), lerp(c, np.clip(fc, 0, 1), hair)); mask = np.where(tf, 1, hair); # half covered skin must not turn grey: the shader only dyes the covered half
    c = np.where(tf[:, None], np.clip(fc * .84, 0, 1), c); sm = lerp(sm, .27 + .10 * t + .08 * strand, mask); thin = lerp(thin, np.full(n, .12, f), mask); hk = lerp(hk, .00036 * strand * on, mask)
    # ------------------------------ eyes: amber, dark limbus, warm whites
    ey = any_("eye")
    if ey.any():
        D = (mir - EYE.astype(f)) / f(ER); ax = unit(V3(.10, 0, 1)).astype(f); sd = unit(np.cross([0, 1, 0], ax)).astype(f); up = np.cross(ax, sd); X, Y = D @ sd, D @ up; rr = np.hypot(X, Y); an = np.arctan2(Y, X); fib = fbm(np.stack([np.cos(an) * 7, np.sin(an) * 7, rr * 2], 1), 1.7, 3, 84); ir = ramp(rr / .58 + fib * .22, (.28, "#e8a54a"), (.62, "#b8692a"), (.9, "#6a3214"), (1.02, "#22100a")); ir = lerp(ir, srgb("#070404"), smoothstep(.305, .275, rr)); w = ramp(rr + fib * .05, (.56, "#dfcfba"), (.80, "#b99c86"), (1.0, "#6b443a")); w = over(w, "#a8402f", smoothstep(.80, .96, fbm(np.stack([np.cos(an) * 5, np.sin(an) * 5, rr], 1), 1.6, 3, 85, "ridged")) * smoothstep(.62, .95, rr) * .60); ec_ = lerp(ir, w, smoothstep(.565, .605, rr)); ec_ = lerp(ec_, np.ones(3, f) * .95, np.exp(-(((X + .17) / .055) ** 2 + ((Y - .20) / .055) ** 2) ** 2) * .85); c = np.where(ey[:, None], ec_, c); sm = np.where(ey, .95, sm); thin = np.where(ey, .3, thin); hk = np.where(ey, 0, hk)
    ld = any_("lid"); c = np.where(ld[:, None], ramp(get("lid") + fbm(P, 90, 3, 86) * .3, (0, "#3a2019"), (.12, "#6d4639"), (1, "#5a3a30")), c); sm = np.where(ld, .45, sm); hk = np.where(ld, .00025 * np.sin(get("lid") * 40 + fbm(P, 60, 2, 87) * 3), hk)
    # ------------------------------ cloth and rope
    cl = any_("scarfband", "scarfflap"); g = get("cloth", 3); wv = np.sin(P[:, 0] * 2 * np.pi / .0021) * np.sin(P[:, 1] * 2 * np.pi / .0021); hem = smoothstep(.90, .955, np.maximum(np.abs(g[:, 2]), g[:, 1])) * any_("scarfflap"); dots = smoothstep(.0030, .0022, np.hypot((P[:, 0] + .5 * .021 * (np.floor(y / .0105) % 2)) % .021 - .0105, y % .0105 - .00525)) * any_("scarfflap") * (1 - hem); col = ramp(fbm(P, 34, 4, 88) + ao * .8 - .5, (-.4, "#3f6276"), (.1, "#6f97a6"), (.6, "#a9c3c4")); col = lerp(col, srgb("#dcdccb"), dots * .70); col = lerp(col, srgb("#c9cfc2"), hem * .55 + smoothstep(.2, 1, b.curvature(3)) * .30); col = lerp(col, srgb("#6b5a45"), mottle(P, .03, 89, .3) * .25); c = np.where(cl[:, None], col * (1 + .10 * wv)[:, None], c); hk = np.where(cl, .00012 * wv - .0004 * np.exp(-((np.abs(g[:, 2]) - .89) / .012) ** 2), hk); sm = np.where(cl, .20, sm); thin = np.where(cl, .5, thin)
    rp = get("rope", 2); ro = any_("belt", "ropeend0", "ropeend1"); fib = fbm(np.stack([rp[:, 0] * 8, rp[:, 1] * 260, P[:, 0] * 30], 1), 1, 3, 92); c = np.where(ro[:, None], ramp(rp[:, 0] + fib * .35, (.1, "#5b4326"), (.55, "#a5854f"), (1.1, "#d8bf8c")), c); hk = np.where(ro, .00030 * fib, hk); sm = np.where(ro, .22, sm)
    nts = blend_normals(b.nts, b.slope(hk.astype(f))); occ = np.where(ey, .80 + .2 * ao, np.where(arm & (mask > .5), .45 + .55 * ao, ao)); return np.clip(c, 0, 1), nts, np.clip(occ, 0, 1), np.clip(thin, 0, 1), np.clip(sm, .05, .96), np.where(tf, 1, np.clip(mask, 0, 1))


def paint(b, name="ape", folder=TEXTURES): c, nts, occ, thin, sm, mask = paint_rows(b); write_set(b, folder, name, c, nts, 0, occ, thin, sm, alpha=mask)


if __name__ == "__main__":
    import time
    t = time.time(); say = lambda s: print(s, round(time.time() - t, 1), flush=True)
    if sys.argv[1] == "clay":
        from lib import look
        q = regions(.0032); say("sculpt"); O = [look.Obj(d["V"], d["F"], mesh.fast_normals(d["V"], d["F"]), color=(.50, .36, .27) if i else (.45, .30, .24), rough=.6) for k in ("head", "torso", "arm", "leg") for i, d in enumerate(q[k])]; V, F, _ = parts.eye(EYE, ER, (.1, 0, 1)); O += [look.Obj(V, F, color=(.7, .6, .5), rough=.2)]
        ims = [look.render(O, look.camera(*v), (800, 600), look.CLAY, ao_dist=.1) for v in (((.35, .33, 0), 20, 6, 2.6, 32), ((0, .55, .06), 28, 4, .85, 32), (tuple(hand(.09, 0, 0)), 30, 50, .62, 32), (tuple(hand(.09, 0, 0)), 30, -40, .62, 32))]; look.sheet(ims, 2, sys.argv[2]); say("done")
    else:
        res = int(sys.argv[1]); m = build(.0021 if res >= 2048 else .0027); say("build"); m.charts(); b = m.bake(res, .06, 4 if res >= 2048 else 1); say("bake"); paint(b); m.vertex_mask(TEXTURES / "ape_A.png"); m.write(2); say("done")
