"""Every loop in Docs/ASSETS.md. Backgrounds are stereo beds, things with a place in the world are mono. Loudness is the average, in dB."""
from synth import *

LOOPS = {}
def loop(level):
    def keep(f): LOOPS[f.__name__] = (f, level); return f
    return keep

def wave(r, size, d):
    """One wave running up the beach: the lift, the break, and the long hiss as it drains back through the sand."""
    crest = r.uniform(.24, .3); lift = low(noise(r, d), 260 + 120 * size) * swell(d, (0, 0), (crest, 1), (.6, .25), (1, 0))
    fall = moving(noise(r, d), curve(d, (0, 380), (crest, 1900), (.5, 1300), (1, 700)), 1.) * swell(d, (0, 0), (crest * .75, .1), (crest * 1.1, 1), (.5, .3), (1, 0))
    drain = high(noise(r, d), 3200) * (.35 + .65 * wander(r, d, 22)) * swell(d, (0, 0), (crest, .15), (.5, 1), (.8, .4), (1, 0))
    return mix((unit(lift), .8 * size), (unit(fall), .9), (unit(drain), .3))

@loop(-27)
def amb_ocean_calm(r):
    s = Loop(42); s.bed(np.stack([rnoise(r, s.n, pink(60, 700)) * tide(r, s.n, 9, .6, 1) for _ in 'LR'], 1), .05).bed(np.stack([rnoise(r, s.n, hump(1500, 7000)) * tide(r, s.n, 14, .3, 1) for _ in 'LR'], 1), .008)
    for i in range(7):
        at, k = i * 6 + r.uniform(-.7, .7), r.uniform(.6, 1); d = r.uniform(6.5, 8.5); p = r.uniform(-.5, .5); w = r.integers(1 << 30)
        for side in (-1, 1): s.add(wave(np.random.default_rng(w + side), k, d), at + side * .05, .3 * k * (1 + side * p * .5), side * .8)
    return s.x
@loop(-22)
def amb_ocean_storm(r):
    s = Loop(36); t = np.arange(s.n) / SR
    for c, side in enumerate((-1, 1)):
        s.x[:, c] += rnoise(r, s.n, pink(28, 260)) * tide(r, s.n, 16, .4, 1) * .13 + rnoise(r, s.n, hump(500, 6500)) * tide(r, s.n, 22, .25, 1) * .035
        for f, k in ((310, 9), (520, 12), (880, 15)): s.x[:, c] += rnoise(r, s.n, lambda q: np.exp(-.5 * (np.log2(q / f) / .09) ** 2)) * tide(r, s.n, k, 0, 1) ** 2.2 * .03
    for i in range(9):
        at, d, w = i * 4 + r.uniform(-.8, .8), r.uniform(4.5, 6), r.integers(1 << 30); p = r.uniform(-.6, .6)
        for side in (-1, 1): q = np.random.default_rng(w + side); s.add(mix((wave(q, 1.5, d), .8), (thump(62, 31, .3, 0, 2.4), .5, d * .25), (drops(q, d * .6, 60, lo=800, hi=3600), .06, d * .3)), at + side * .04, .55 * (1 + side * p * .5), side * .7)
    return s.x

def bird(r, kind):
    if kind == 0:   # a clear whistle, two or three slurs
        f = r.uniform(2300, 3000); return mix(*[(tone(swell(q, (0, f * a), (1, f * b))) * swell(q, (0, 0), (.3, 1), (1, 0)), 1, at) for a, b, q, at in [(1, 1.25, .16, 0), (1.3, 1.05, .2, .22), (1.12, 1.45, .28, .48)][:r.integers(2, 4)]])
    if kind == 1:   # a dry trill
        f = r.uniform(4000, 4900); return mix(*[(tone(np.linspace(f * 1.12, f * .92, count(.03))) * np.hanning(count(.03)), 1 - i * .045, i * .056) for i in range(r.integers(9, 17))])
    if kind == 2:   # something large and annoyed
        d = r.uniform(.22, .34); f = curve(d, (0, 720), (.3, 1050), (1, 640)); return unit(throat(buzz(r, f, 5, .07, .4, .4), (1500, .5, 1), (3300, .4, .7))) * swell(d, (0, 0), (.15, 1), (1, 0))
    f = r.uniform(430, 520); return mix(*[(tone(swell(q, (0, f), (.4, f * 1.09), (1, f * .97))) * swell(q, (0, 0), (.4, 1), (1, 0)), g, at) for q, g, at in [(.3, .6, 0), (.55, 1, .4), (.35, .7, 1.1), (.35, .7, 1.55)]])  # a dove
def frog(r, f): d = .05; return mix(*[(tone(np.linspace(f * .93, f * 1.05, count(d))) * fade(d, .011, .003), r.uniform(.6, 1), i * .034) for i in range(r.integers(4, 9))])

@loop(-30)
def amb_jungle_day(r):
    s = Loop(44); s.bed(np.stack([rnoise(r, s.n, hump(1700, 8500)) * tide(r, s.n, 26, .1, 1) ** 1.6 for _ in 'LR'], 1), .026).bed(np.stack([rnoise(r, s.n, pink(140, 600)) * tide(r, s.n, 12, .4, 1) for _ in 'LR'], 1), .006)
    t = np.arange(s.n) / SR
    for f, am, pan, k in ((4700, 118, -.7, 3), (5400, 141, .6, 4)): s.add(rnoise(r, s.n, lambda q: np.exp(-.5 * (np.log2(q / f) / .045) ** 2)) * (.5 + .5 * np.sin(TAU * fit(am, s.d) * t)) * tide(r, s.n, k, 0, 1) ** 3, 0, .02, pan)
    for kind, n, g in ((0, 8, .22), (1, 7, .12), (2, 3, .2), (3, 4, .2)):
        pan, f = r.uniform(-.9, .9), r.integers(1 << 30)
        for i in range(n): s.add(low(bird(np.random.default_rng(f + i % 2), kind), 6500), (i + r.uniform(.1, .9)) * s.d / n, g * r.uniform(.35, 1), pan)
    return s.echo(r, 1.3, .35, 3500).x
@loop(-30)
def amb_jungle_night(r):
    s = Loop(44); t = np.arange(s.n) / SR; s.bed(np.stack([rnoise(r, s.n, pink(140, 900)) * tide(r, s.n, 14, .3, 1) for _ in 'LR'], 1), .007).bed(np.stack([rnoise(r, s.n, hump(2200, 8000)) * tide(r, s.n, 20, .1, 1) ** 2 for _ in 'LR'], 1), .008)
    for f, every, pulses, pan, g in ((4150, 44 / 72, 3, -.75, .05), (4420, 44 / 58, 4, .65, .04), (3650, 44 / 47, 2, .1, .03)):
        chirp = mix(*[(tone(f, .017) * np.hanning(count(.017)), 1, i * .024) for i in range(pulses)])
        for i in range(round(s.d / every)):
            if (i * every // 7 + pan * 10) % 5 > .9: s.add(chirp, i * every, g * r.uniform(.8, 1), pan)
    s.add(np.sin(TAU * fit(2890, s.d) * t) * (.5 + .5 * np.sin(TAU * fit(27, s.d) * t)) ** 2 * tide(r, s.n, 3, 0, 1) ** 2, 0, .012, -.3)
    for f, n, pan in ((620, 9, .8), (450, 6, -.5), (980, 7, .3)):
        for i in range(n): s.add(frog(r, f), (i + r.uniform(.05, .95)) * s.d / n, .13 * r.uniform(.4, 1), pan)
    for at in (9.3, 31.7):  # an owl, or what everybody hopes is one
        s.add(mix(*[(tone(swell(q, (0, 330), (.3, 352), (1, 318))) * swell(q, (0, 0), (.3, 1), (1, 0)), 1, a) for q, a in ((.35, 0), (.8, .55))]), at, .09, -.9 if at < 20 else .7)
    return s.echo(r, 1.6, .4, 3000).x

@loop(-26)
def amb_underwater(r):
    s = Loop(40); t = np.arange(s.n) / SR
    s.bed(np.stack([rnoise(r, s.n, lambda f: hump(30, 150)(f) / f ** .6) * tide(r, s.n, 13, .5, 1) + .16 * rnoise(r, s.n, pink(150, 900)) * tide(r, s.n, 18, .2, 1) for _ in 'LR'], 1), .16)
    for f in (41, 61.5): s.add(np.sin(TAU * fit(f, s.d) * t) * tide(r, s.n, 5, 0, 1) ** 2, 0, .06, 0)
    for i in range(11): s.add(low(bubbles(r, 1.6, r.integers(6, 26), 190, 1000), 1300), (i + r.random()) * s.d / 11, .1 * r.uniform(.3, 1), r.uniform(-.9, .9))
    for i in range(170): s.add(high(crack(r, .4), 2500), r.uniform(0, s.d), .02 * r.uniform(.1, 1) ** 2, r.uniform(-1, 1))   # shrimps: every reef crackles
    for i, (f, g) in enumerate(((92, .09), (68, .1), (131, .05))): d = r.uniform(3, 4.5); s.add(low(creak(r, d, 7, [(f, .12, 1), (f * 2.4, .06, .5), (f * 4.1, .03, .2)], 1.8)[:count(d)] * swell(d, (0, 0), (.4, 1), (1, 0)), 500), 6 + i * 13 + r.uniform(-2, 2), g, r.uniform(-.8, .8))
    return s.echo(r, 3.5, .5, 700).x
@loop(-28)
def amb_wind(r):
    s = Loop(36)
    for c in (0, 1):
        s.x[:, c] += rnoise(r, s.n, pink(70, 900)) * tide(r, s.n, 13, .25, 1) ** 1.5 * .07
        for f, k in ((240, 7), (390, 9), (610, 11), (1150, 14)): s.x[:, c] += rnoise(r, s.n, lambda q: np.exp(-.5 * (np.log2(q / f) / .16) ** 2)) * tide(r, s.n, k, 0, 1) ** 2.4 * .045
    return s.x

@loop(-22)
def fire_loop(r):
    s = Loop(12, 1); s.add(rnoise(r, s.n, pink(45, 420)) * tide(r, s.n, 80, .35, 1), 0, .1).add(rnoise(r, s.n, hump(2500, 9000)) * tide(r, s.n, 50, .1, 1) ** 2, 0, .012)
    for i in range(150): s.add(crack(r, r.uniform(.4, 1.5)), r.uniform(0, s.d), .3 * r.random() ** 2.6 + .015)
    for i in range(5): s.add(mix((splinters(r, .3, 9, 1.4), 1), (thump(130, 70, .04), .5)), r.uniform(0, s.d), .16)
    return s.x
@loop(-24)
def rain_loop(r):
    s = Loop(20); s.bed(np.stack([rnoise(r, s.n, hump(900, 9000, 1)) * tide(r, s.n, 12, .75, 1) for _ in 'LR'], 1), .035).bed(np.stack([rnoise(r, s.n, pink(120, 700)) for _ in 'LR'], 1), .012)
    for i in range(2600): s.add(bubble(r, 1500 * 5 ** r.random(), r.uniform(.001, .004), .5), r.uniform(0, s.d), .16 * r.random() ** 2.5, r.uniform(-1, 1))
    for i in range(130): s.add(bubble(r, r.uniform(420, 1300), r.uniform(.006, .02), .9), r.uniform(0, s.d), .08 * r.random(), r.uniform(-1, 1))
    return s.x

@loop(-25)
def tension_low(r):
    """Something is down there. A drone whose parts are each slightly out with the others, and bowed iron a tritone above."""
    s = Loop(24); t = np.arange(s.n) / SR
    for i, (f, g) in enumerate(((36.7, 1), (38.1, .8), (55.3, .6), (73.9, .7), (77.6, .4), (103.8, .45), (147.4, .25), (207.1, .16), (311.5, .1))):
        s.add(drive(np.sin(TAU * fit(f, s.d) * t + i), 1.6) * tide(r, s.n, 4 + i % 3, .1, 1) ** 1.5, 0, .12 * g, ((i * .37) % 1.6) - .8)
    for f, k, g in ((233, 5, .05), (329.6, 6, .035), (466, 7, .02)): s.bed(np.stack([rnoise(r, s.n, lambda q: np.exp(-.5 * (np.log2(q / f) / .02) ** 2)) * tide(r, s.n, k, 0, 1) ** 2.5 for _ in 'LR'], 1), g)
    s.bed(np.stack([rnoise(r, s.n, pink(30, 140)) * tide(r, s.n, 8, .2, 1) for _ in 'LR'], 1), .035)
    return s.echo(r, 3, .4, 1200).x
@loop(-24)
def tension_high(r):
    """They are here. Strings that climb for ever without getting any higher, sawing faster than you can think."""
    s = Loop(16); t = np.arange(s.n) / SR; T = s.d
    for v, (det, pan) in enumerate(((1, -.6), (1.0293, .6), (1.4142, 0))):     # each voice: octaves gliding up one octave per loop, new ones fading in below
        for k in range(6):
            oct_ = k + t / T; f = 58.27 * det * 2 ** oct_; loud_ = np.exp(-.5 * ((oct_ - 3.1) / 1.15) ** 2); phase = TAU * 58.27 * det * T / np.log(2) * 2 ** oct_
            s.add(sum(np.sin(h * phase) / h for h in (1, 2, 3, 4)) * loud_ * (.55 + .45 * np.sin(TAU * fit(9.5 + v * .7, T) * t + v)), 0, .05, pan)
    for i in range(32): s.add(thump(88, 41, .05, .1, 2.4), i * .5, .2 if i % 4 == 0 else .1)
    s.bed(np.stack([rnoise(r, s.n, hump(2500, 6500)) * tide(r, s.n, 30, 0, 1) ** 3 for _ in 'LR'], 1), .008)
    return s.echo(r, 1.4, .3, 2600).x

def beat(r, dub): return mix((thump(74, 43, .055, .06, 3.6), 1), (unit(low(noise(r, .12), 260) * fade(.12, .022, .003)), .22), (thump(88, 54, .038, .04, 3.2), .62, dub))
@loop(-20)
def heartbeat_slow(r):  # a beat every second, on the second: Ambience reads the pulse off the playing position
    s = Loop(4, 1)
    for i in range(4): s.add(beat(r, .3), i, r.uniform(.9, 1) * .5)
    return s.x
@loop(-17)
def heartbeat_fast(r):  # and twice as fast
    s = Loop(2, 1)
    for i in range(4): s.add(beat(r, .17), i * .5, r.uniform(.92, 1) * .5)
    return s.x

@loop(-22)
def blood_spurt_loop(r):  # an artery with a heart still behind it: a spurt every 0.8 s
    s = Loop(4.8, 1)
    for i in range(6):
        d = .5; hiss = moving(noise(r, d), curve(d, (0, 2400), (.15, 4200), (1, 1300)), .6) * fade(d, .1, .03) * (.3 + .7 * wander(r, d, 34))
        s.add(mix((unit(hiss), .7), (squelch(r, .4, 320, 1500, 7), .35), (scatter(r, .55, 16, lambda: mix((bubble(r, r.uniform(700, 2200), .006), .6), (thump(380, 240, .005), .4)) * r.uniform(.2, 1)), .5, .2), (thump(120, 70, .04, 0), .3)), i * .8, r.uniform(.75, 1) * .4)
    return s.x
@loop(-27)
def raft_creak_loop(r):
    s = Loop(16, 1); s.add(rnoise(r, s.n, pink(140, 900)) * tide(r, s.n, 11, .1, 1) ** 1.6, 0, .05)
    for i in range(6): s.add(bubbles(r, .9, 12, 260, 900) + .25 * unit(moving(noise(r, .9), 600, .6)) * np.hanning(count(.9)), (i + r.random() * .7) * s.d / 6, .09)
    for i, m in enumerate((tuned(WOOD, .55), tuned(ROPE, .8), tuned(WOOD, .7), tuned(WOOD, .48), tuned(ROPE, 1.))): d = r.uniform(.7, 1.3); s.add(creak(r, d, r.uniform(11, 26), m, r.uniform(1.3, 2.2))[:count(d)] * swell(d, (0, 0), (.4, 1), (1, 0)), i * 3.2 + r.uniform(0, 1.4), .11 * r.uniform(.5, 1))
    return s.x
