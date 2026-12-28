"""Every one-shot in Docs/ASSETS.md. The number is how loud it is (loudest tenth of a second, dB), so that the game can play all of them at volume 1."""
from synth import *

SHOTS = {}
def shot(level):
    def keep(f): SHOTS[f.__name__] = (f, level); return f
    return keep
def notes(r, seq, tau=.22, warm=.35):
    """A little wooden marimba: the game's voice for good news."""
    return mix(*[(ring(np.hanning(40), [(f, tau, 1), (f * 3.93, tau * .3, warm), (f * 9.2, tau * .1, warm * .4)]), 1 / (1 + .1 * i), at + r.uniform(0, .006)) for i, (f, at) in enumerate(seq)])

# ---------------------------------------------------------------- water

@shot(-17)
def splash_small(r): return splash(r, r.uniform(.08, .2))
@shot(-11)
def splash_big(r): return splash(r, r.uniform(.92, 1.05))
@shot(-13)
def breach_out(r):
    d = 1.5; up = moving(noise(r, d), curve(d, (0, 260), (.16, 1500), (.3, 2600), (1, 1500)), .8) * swell(d, (0, 0), (.13, 1), (.2, .8), (.45, .16), (1, 0))
    return mix((unit(up), .9), (thump(120, 70, .09, 0, 2), .5, .08), (bubbles(r, .5, 26, 160, 900), .22), (drops(r, 1.3, 80), .4, .2), (high(noise(r, d), 4000) * curve(d, (0, 0), (.2, .5), (1, 0)) ** 2, .35))
@shot(-19)
def hand_slap_water(r): return mix((unit(band(noise(r, .12), 500, 5200) * fade(.12, .014, .0006)), .8), (thump(260, 120, .03), .6), (splash(r, r.uniform(.12, .24)), .4, .012), (drops(r, .3, 10), .25, .04))
@shot(-23)
def swim_stroke(r):
    d = .62; e = swell(d, (0, 0), (.3, 1), (.55, .7), (1, 0))
    return mix((unit(moving(noise(r, d), curve(d, (0, 240), (.4, 700), (1, 300)), .7) * e), .8), (bubbles(r, d, 22, 220, 1100, lambda u: .2 + .75 * u), .35), (high(noise(r, d), 2500) * e ** 2, .12))

# ---------------------------------------------------------------- palms on things: heard with every step, so short, soft and never quite the same

def palm(r, low_=150): return mix((thump(low_ * r.uniform(.92, 1.1), 88, .026, .1, 1.3), .8), (unit(band(noise(r, .05), 700, 3200) * fade(.05, .006, .0008)), .4))
@shot(-22)
def hand_slap_sand(r): return mix((palm(r, 135), .8), (unit(band(pops(r, .2, 5200, .0006), 1200, 9000) * fade(.2, .034, .004)), .5), (unit(high(noise(r, .2), 3500) * fade(.2, .05, .008)), .1))
@shot(-20)
def hand_slap_wood(r): k = r.uniform(.9, 1.12); return mix((palm(r), .6), (unit(ring(noise(r, .012) * fade(.012, .003, .0005), tuned(WOOD, k * .95, r))), .8))
@shot(-20)
def hand_slap_rock(r): return mix((palm(r, 170), .7), (unit(high(noise(r, .03), 1500) * fade(.03, .0045, .0004)), .5), (unit(pops(r, .08, 500, .0009) * fade(.08, .02)), .16), (ring(noise(r, .004), [(980 * r.uniform(.9, 1.1), .006, 1), (2350, .004, .8)]), .3))
@shot(-22)
def hand_slap_leaf(r): return mix((palm(r, 140), .45), (unit(band(pops(r, .3, 2600, .0012) * (.3 + .7 * wander(r, .3, 40)), 1800, 11000) * fade(.3, .06, .006)), .7), (unit(pops(r, .3, 120, .002) * fade(.3, .08)), .2))

# ---------------------------------------------------------------- gathering

@shot(-14)
def chop_wood(r):
    k = r.uniform(.42, .5); hit = noise(r, .02) * fade(.02, .0035, .0003)
    return mix((unit(ring(hit, tuned(WOOD, k, r) + [(74, .05, 1.2)])), .85), (unit(high(noise(r, .03), 2200) * fade(.03, .004, .0003)), .6), (crack(r, 1.3), .4, .002), (splinters(r, .22, 9), .4, .01), (thump(140, 62, .05), .6))
@shot(-14)
def mine_rock(r):
    k = r.uniform(.9, 1.15); clack = ring(noise(r, .004), [(1450 * k, .012, 1), (2700 * k, .02, .8), (4350 * k, .024, .6), (6900 * k, .014, .4)])
    return mix((unit(clack), .7), (thump(210, 80, .035), .7), (crack(r, .8), .5), (unit(band(pops(r, .5, curve(.5, (0, 420), (1, 20)), .0014), 900, 7000)), .4, .03), (unit(low(noise(r, .3), 500) * fade(.3, .06)), .3))
@shot(-18)
def pull_fiber(r): d = r.uniform(.32, .42); return mix((rip(r, d, curve(d, (0, 1700), (.8, 3600), (1, 5200)), 70, 330, .3), .8), (unit(band(noise(r, .06), 900, 6500) * fade(.06, .008)), .7, d - .03), (thump(240, 130, .02), .4, d - .03))
@shot(-10)
def tree_fall(r):
    d = 3.5; land = r.uniform(2.1, 2.3); leaves = band(pops(r, d, 3500, .0014) + .4 * noise(r, d), 1200, 9500) * swell(d, (0, 0), (.3, .05), (land / d - .03, .75), (land / d + .02, 1), (.82, .12), (1, 0))
    groan = creak(r, 1.3, 13, tuned(WOOD, .5), 4.5)[:count(1.3)] * curve(1.3, (0, .25), (.9, 1), (1, .6))
    return mix((groan, .55), (crack(r, 2.2), .8, 1.12), (splinters(r, .7, 20, 1.6), .6, 1.05), (crack(r, 1.6), .6, 1.27), (unit(leaves), .5), (thump(96, 40, .16, .3, 2.6), 1.15, land), (unit(band(noise(r, .6), 90, 900) * fade(.6, .11)), .5, land), (thump(110, 50, .09, .1, 2), .45, land + .21), (splinters(r, .7, 14, 1.4), .4, land))

# ---------------------------------------------------------------- pockets, crafting, the board

def cloth(r, d, lo=900, hi=5200, steps=20): return unit(band(noise(r, d) * wander(r, d, steps, 0, 1) ** 2, lo, hi)) * swell(d, (0, 0), (.3, 1), (1, 0))
@shot(-24)
def pickup(r): return mix((cloth(r, .13), .3), (thump(300 * r.uniform(.95, 1.1), 210, .016), .7, .03), (bubble(r, 760 * r.uniform(.96, 1.06), .02, .5), .4, .04))
@shot(-24)
def stash(r): return mix((cloth(r, .24, 500, 3600), .7), (thump(190, 95, .035, .05), .8, .13), (bubble(r, 420, .022, -.5), .25, .12))
@shot(-24)
def unstash(r): return mix((cloth(r, .18, 700, 4600), .6), (bubble(r, 480 * r.uniform(.96, 1.06), .024, 1.), .5, .09), (thump(260, 180, .014), .4, .09))
@shot(-26)
def craft_tick(r): return ring(noise(r, .003), [(870 * r.uniform(.94, 1.07), .014, 1), (2150, .008, .5), (3900, .003, .3)])
@shot(-19)
def craft_done(r): return mix((notes(r, [(523.3, 0), (659.3, .085), (784, .17), (1046.5, .255)]), .8), (thump(180, 90, .04), .35), (unit(high(pops(r, .5, curve(.5, (0, 900), (1, 0)), .0012), 5000)), .1, .25))
@shot(-20)
def craft_fail(r): k = r.uniform(.97, 1.03); return mix(*[(ring(noise(r, .006), tuned(WOOD, .62 * k * p)), 1, at) for p, at in [(1.12, 0), (.94, .15)]], (thump(130, 82, .05), 2.2, .15))
@shot(-13)
def smash_craft(r):
    k = r.uniform(.9, 1.1); return mix((unit(ring(noise(r, .004), [(1150 * k, .009, 1), (2240 * k, .012, .9), (3780 * k, .01, .6), (5900 * k, .006, .4)])), .8), (thump(230, 84, .045, .2, 2.4), .9), (crack(r, .9), .6, .004),
                                       (unit(band(pops(r, .4, curve(.4, (0, 700), (1, 15)), .0013), 1000, 8000)), .4, .02), (unit(high(noise(r, .1), 2500) * fade(.1, .012)), .3))
@shot(-15)
def hammer_place(r): return mix((unit(ring(noise(r, .006), tuned(WOOD, .55, r) + [(92, .06, 1.3)])), .8), (unit(ring(noise(r, .002), [(2870 * r.uniform(.97, 1.04), .05, .5), (4630, .03, .35), (7100, .018, .25)])), .3), (thump(150, 74, .05, .3, 2), .7), (splinters(r, .12, 3), .15, .02))
@shot(-12)
def wood_break(r): return mix((crack(r, 2.4), 1), (crack(r, 1.5), .8, r.uniform(.03, .06)), (splinters(r, .55, 26, 1.5), .9), (thump(150, 58, .07, .2, 2.2), .8), (creak(r, .22, 60, tuned(WOOD, .7), .5), .35), (cloth(r, .7, 300, 2400, 30), .12, .1))
@shot(-14)
def metal_hit(r):
    k = r.uniform(.88, 1.1); m = [(f * k, t * r.uniform(.8, 1.2), a) for f, t, a in [(317, .26, 1), (531, .2, .8), (842, .3, .9), (1270, .17, .7), (1913, .22, .6), (2787, .12, .5), (4120, .08, .4), (6230, .04, .3)]]
    return mix((unit(ring(noise(r, .003), m)), .8), (thump(190, 84, .035, .3), .6), (unit(high(noise(r, .03), 3000) * fade(.03, .005)), .4), (unit(band(pops(r, .5, 300, .002), 1500, 6000) * fade(.5, .1)), .15, .03))

# ---------------------------------------------------------------- throwing, ropes, the ballista

@shot(-22)
def throw_whoosh(r): d = r.uniform(.3, .4); return moving(noise(r, d), curve(d, (0, 420), (.45, 1500 * r.uniform(.9, 1.2)), (1, 500)), .45) * swell(d, (0, 0), (.42, 1), (1, 0)) * (.75 + .25 * wander(r, d, 45))
@shot(-13)
def spear_hit(r): return mix((thump(190, 74, .045, .2, 2.2), .9), (unit(band(noise(r, .05), 900, 7000) * fade(.05, .007, .0006)), .6), (squelch(r, .24, 260, 1900), .55, .012), (crack(r, 1.1), .35, .008))
@shot(-11)
def harpoon_hit(r): return mix((unit(moving(noise(r, .12), curve(.12, (0, 5200), (1, 1300)), .6) * fade(.12, .03)), .5), (thump(165, 54, .075, .3, 2.6), 1, .02), (squelch(r, .42, 180, 1500, 14), .65, .03), (crack(r, 1.6), .55, .024), (unit(ring(noise(r, .004), [(196, .13, 1), (393, .09, .5), (820, .05, .3)])), .3, .05), (drops(r, .4, 12), .18, .08))
@shot(-20)
def rope_creak(r): d = r.uniform(.75, 1.05); return creak(r, d, r.uniform(24, 34), tuned(ROPE, r.uniform(.8, 1.1)), r.uniform(1.4, 2.1))[:count(d)] * swell(d, (0, .1), (.35, 1), (.7, .8), (1, 0))
@shot(-12)
def rope_snap(r): return mix((crack(r, .7), .9), (unit(high(noise(r, .04), 1800) * fade(.04, .005, .0002)), .8), (unit(moving(noise(r, .3), curve(.3, (0, 4200), (1, 500)), .5) * fade(.3, .07)), .5, .005), (tone(curve(.4, (0, 260), (.3, 120), (1, 84))) * fade(.4, .08), .5), (thump(200, 90, .03), .5))
@shot(-10)
def ballista_fire(r):
    d = .9; twang = sum(tone(f * curve(d, (0, 1.25), (.08, 1), (1, .97))) * fade(d, t) * a for f, t, a in [(73, .16, 1), (147.5, .11, .7), (222, .08, .5), (371, .05, .4), (604, .03, .25)])
    return mix((drive(twang, 1.8), .8), (unit(ring(noise(r, .012), tuned(WOOD, .4, r) + [(66, .07, 1.5)])), .8), (crack(r, 1.8), .4), (unit(moving(noise(r, .45), curve(.45, (0, 3200), (1, 420)), .55) * fade(.45, .11, .01)), .5, .015), (creak(r, .25, 70, tuned(ROPE, .8), .4), .2, .1))

# ---------------------------------------------------------------- gore. Always three things at once: what is wet, what is hard, and how heavy it was

@shot(-9)
def bite_crunch(r):
    first = r.uniform(.012, .022); more = first + r.uniform(.05, .085)
    return mix((thump(190, 62, .06, .25, 3), .62), (unit(ring(noise(r, .003), [(1350, .008, 1), (2500, .006, .8)])), .45), (rip(r, .34, curve(.34, (0, 2800), (1, 900)), 160, 520, .9), 1.05, first), (crack(r, 1.7), 1.15, first), (crack(r, 1.2), .95, more),
               (splinters(r, .16, 7, 1.3), .5, more), (squelch(r, .46, 200, 1500, 16), .85, .05), (drops(r, .4, 16, lo=900, hi=3600), .16, .16))
@shot(-12)
def flesh_tear(r):
    d = r.uniform(.62, .78); f = curve(d, (0, 650), (.6, 1500), (.92, 3000), (1, 3600)); grow = swell(d, (0, .15), (.6, .6), (.95, 1), (1, .7))
    return mix((rip(r, d, f, 55, 480, 1.) * grow, .9), (creak(r, d * .8, 34, [(240, .02, 1), (520, .012, .8), (930, .008, .5)], 2.4), .25), (squelch(r, d, 200, 1100, 14) * grow[:count(d)], .5), (thump(210, 84, .04, .1, 2.4), .42, d - .03), (unit(band(noise(r, .09), 500, 5000) * fade(.09, .016)), .7, d - .03), (drops(r, .3, 12, lo=900, hi=3200), .18, d))
@shot(-13)
def flesh_strain(r):
    # Two of them haul at it three times (Remains.Strain has the beat); each time more of it lets go, and it does not come away yet.
    parts = []
    for i, (at, d) in enumerate([(.06, .20), (.35, .22), (.67, .27)]):
        a = .55 + .22 * i; k = r.uniform(.93, 1.07) * (1 + .10 * i); t = at + r.uniform(-.008, .008)
        parts += [(creak(r, d + .05, 46 + 10 * i, [(210 * k, .022, 1), (455 * k, .013, .9), (840 * k, .008, .5)], 2.6)[:count(d + .05)] * curve(d + .05, (0, .2), (.5, 1), (1, .1)), .50 * a, t), (rip(r, d, curve(d, (0, 520 * k), (.7, 1250 * k), (1, 2100 * k)), 48, 380, 1.) * swell(d, (0, .1), (.65, 1), (1, .15)), .95 * a, t + .02),
                  (squelch(r, d, 170, 950, 7), .45 * a, t + .02), (thump(150, 76, .035, .1, 2), .40 * a, t + .03), (crack(r, 1.2 + .25 * i), .42 * a, t + d * r.uniform(.45, .8))]
    return mix(*parts, (drops(r, .5, 10, lo=700, hi=2600), .10, .55))
@shot(-12)
def bone_snap(r): return mix((crack(r, 1.9), 1), (crack(r, 1.1), .6, r.uniform(.018, .034)), (splinters(r, .15, 8, 1.2), .8, .02), (thump(190, 90, .025, 0, 2), .3), (squelch(r, .16, 300, 1700, 5), .22, .03))
@shot(-13)
def gib_splat(r): return mix((thump(160, 66, .045, .1, 2.6), .6), (unit(band(noise(r, .1), 260, 3600) * fade(.1, .016, .0008)), .8), (squelch(r, .4, 160, 1250, 18), .75, .012), (scatter(r, .5, 9, lambda: unit(squelch(r, .06, 350, 1800, 3)) * r.uniform(.1, .5), lambda u: .2 + .8 * u), .6), (drops(r, .5, 22, lo=1000, hi=3800), .25, .06))
@shot(-17)
def blood_spray(r):
    d = r.uniform(.65, .8); sputter = .35 + .65 * wander(r, d, 32) ** 1.5
    return mix((unit(moving(noise(r, d), curve(d, (0, 4600), (.3, 3100), (1, 1500)), .7) * fade(d, .19, .02) * sputter), .8), (squelch(r, d * .7, 380, 1900, 8), .28), (scatter(r, .7, 46, lambda: mix((bubble(r, r.uniform(700, 2600), r.uniform(.003, .009)), .7), (thump(400, 260, .005), .3)) * r.uniform(.2, 1), lambda u: .25 + .75 * u), .5, .06))
@shot(-14)
def gurgle_death(r):
    d = 2.1; f = curve(d, (0, 270), (.12, 390), (.35, 250), (.6, 190), (.85, 120), (1, 84)) * (1 + .16 * wander(r, d, 7, -1, 1))
    froth = np.abs(low(pops(r, d, 17, .012, .5), 60)); froth = .12 + .88 * (froth / froth.max()) ** .5; cry = throat(buzz(r, f, 14, .06, .35, .5) + .25 * noise(r, d), (curve(d, (0, 820), (.4, 560), (1, 360)), .28, 1), (curve(d, (0, 1500), (1, 950)), .22, .6), (2700, .25, .25))
    return mix((unit(drive(unit(cry) * froth, 2.2)) * swell(d, (0, 0), (.05, 1), (.55, .75), (.85, .35), (1, 0)), .8), (bubbles(r, d, 95, 170, 950, lambda u: .1 + .88 * u ** .8), .42), (squelch(r, d, 200, 800, 20) * curve(d, (0, .2), (.5, 1), (1, .3)), .3), (unit(moving(noise(r, .7), curve(.7, (0, 900), (1, 380)), .5)) * swell(.7, (0, 0), (.25, 1), (1, 0)), .25, 1.45))
@shot(-20)
def eat(r): return mix(*[(mix((squelch(r, .17, 300, 1700, 6), .6), (splinters(r, .09, 6, .7, lambda u: u), .5), (thump(190, 110, .02, 0), .35)), g, at + r.uniform(0, .03)) for g, at in [(1, 0), (.8, .27), (.6, .52)]])
@shot(-21)
def drink(r): return mix(*[(mix((tone(curve(.13, (0, 165), (1, 330)) * k) * np.hanning(count(.13)), .8), (bubble(r, 520 * k, .02, .8), .35, .06), (unit(band(noise(r, .09), 500, 2600) * fade(.09, .02, .01)), .16, .07)), g, at) for k, g, at in [(r.uniform(.92, 1.1), g, at + r.uniform(-.03, .03) * (at > 0)) for g, at in [(1, 0), (.9, .3), (.8, .62)]]])
@shot(-22)
def bandage(r): return mix((rip(r, .26, curve(.26, (0, 2600), (1, 5200)), 220, 620, .3), .7), (cloth(r, .22, 700, 4200, 26), .5, .3), (cloth(r, .24, 600, 3800, 26), .5, .52), (thump(170, 110, .02, 0), .3, .7))
@shot(-17)
def knife_cut(r): d = .22; return mix((unit(moving(noise(r, d), curve(d, (0, 2400), (.5, 5600), (1, 3300)), .45) * swell(d, (0, 0), (.3, 1), (1, 0))), .5), (rip(r, .24, 1900, 260, 420, .9), .45, .05), (squelch(r, .3, 260, 1500, 9), .55, .1), (thump(150, 90, .03, 0), .3, .16))

# ---------------------------------------------------------------- what lives in the water

@shot(-14)
def ripjaw_snap(r):
    k = r.uniform(.92, 1.1); teeth = [(1180 * k, .012, 1), (2360 * k, .009, .9), (3900 * k, .006, .6), (610 * k, .016, .7)]
    return mix((unit(ring(noise(r, .003), teeth)), .9), (unit(ring(noise(r, .003), tuned(teeth, 1.12))), .6, r.uniform(.045, .07)), (thump(220, 95, .025, .2, 2), .6), (unit(band(noise(r, .2), 1500, 7000) * fade(.2, .04)), .2, .02))
@shot(-16)
def ripjaw_hiss(r):
    d = r.uniform(.8, 1.05); e = swell(d, (0, 0), (.18, 1), (.6, .7), (1, 0)); rasp = buzz(r, curve(d, (0, 62), (.4, 84), (1, 48)), 5, .12, .4, .4); rasp = (rasp - rasp.min()) / (rasp.max() - rasp.min())
    return mix((unit(throat(noise(r, d) * (.25 + .75 * rasp), (curve(d, (0, 2300), (.3, 3500), (1, 2000)), .35, 1), (6200, .3, .5), (900, .3, .3))) * e, .9), (unit(throat(buzz(r, curve(d, (0, 105), (.3, 140), (1, 80)), 9, .08, .5, .4), (420, .4, 1), (1300, .3, .5))) * e, .4))
@shot(-13)
def ripjaw_death(r):
    d = 1.4; f = curve(d, (0, 700), (.08, 1150), (.35, 760), (.7, 330), (1, 150)) * (1 + .09 * wander(r, d, 14, -1, 1)); e = swell(d, (0, 0), (.04, 1), (.45, .7), (1, 0))
    return mix((unit(drive(unit(throat(buzz(r, f, 7, .09, .45, .5) + .4 * noise(r, d), (curve(d, (0, 2100), (.3, 1500), (1, 700)), .4, 1), (3600, .4, .5))), 2.4)) * e, .75), (bubbles(r, d, 60, 220, 1300, lambda u: .25 + .75 * u), .4), (squelch(r, d, 260, 1300, 18) * curve(d, (0, .1), (.6, 1), (1, 0)), .3), (thump(130, 60, .06), .5, d - .35))

def beast(r, f, open_, big=1., grit=.5, sub=.55):
    """A roar: two sets of vocal folds that do not agree, breath torn up by them, and a mouth that opens and closes."""
    d = len(f) / SR; o = open_; src = buzz(r, f, 16, .05, sub, .35) + .7 * buzz(r, f * 1.49, 12, .06, .4, .35); am = low(np.abs(src), 90); am /= am.max()
    x = src / np.abs(src).max() + grit * noise(r, d) * (.2 + am) * 2
    return unit(drive(unit(throat(x, ((230 + 330 * o) / big, .35, 1), ((620 + 620 * o) / big, .28, .75), ((1500 + 1100 * o) / big, .3, .4), (75 / big, .5, .5), floor=.015)), 2.6))
@shot(-15)
def hookmaw_groan(r):
    d = r.uniform(2.1, 2.6); f = curve(d, (0, 40), (.3, 57), (.6, 47), (1, 33)) * r.uniform(.94, 1.08); e = swell(d, (0, 0), (.25, 1), (.6, .8), (1, 0)); x = beast(r, f, swell(d, (0, 0), (.35, .4), (1, 0)), 1.25, .3)
    return space(r, mix((x * e, .9), (creak(r, d * .8, 9, [(170, .03, 1), (330, .02, .7), (610, .012, .5)], 1.6), .22, .1), (bubbles(r, d, 22, 110, 420), .16)), 1.6, .4, 1500)
@shot(-8)
def hookmaw_roar(r):
    d = r.uniform(2.2, 2.6); f = curve(d, (0, 52), (.12, 88), (.4, 76), (.75, 58), (1, 36)) * r.uniform(.94, 1.07); e = swell(d, (0, 0), (.06, .8), (.16, 1), (.65, .8), (1, 0)); o = swell(d, (0, .1), (.16, 1), (.6, .8), (1, 0))
    x = beast(r, f, o, 1.05, .8) * (.7 + .3 * wander(r, d, 26)); return space(r, mix((x * e, 1), (thump(82, 40, .3, 0, 2.6), .6, .06), (squelch(r, d, 170, 800, 24) * e, .18), (unit(moving(noise(r, d), 420, .8)) * e, .2)), 2., .3, 2600)
@shot(-10)
def hookmaw_death(r):
    d = 3.6; f = curve(d, (0, 66), (.08, 92), (.3, 64), (.5, 70), (.7, 40), (1, 23)) * (1 + .12 * wander(r, d, 5, -1, 1)); e = swell(d, (0, 0), (.04, 1), (.4, .75), (.52, .85), (.8, .35), (1, 0))
    choke = .3 + .7 * (1 - curve(d, (0, 0), (.45, 0), (.7, 1), (1, 1)) * wander(r, d, 18)); x = beast(r, f, swell(d, (0, .2), (.1, 1), (.5, .6), (1, 0)), 1.1, .7) * choke
    return space(r, mix((x * e, .9), (bubbles(r, d, 130, 90, 620, lambda u: .3 + .68 * u), .42), (squelch(r, d, 140, 700, 40) * curve(d, (0, .05), (.5, .8), (1, 0)), .32), (crack(r, 2.4), .4, .5), (thump(74, 34, .2, 0, 2.6), .8, 2.9)), 2.2, .32, 1900)

@shot(-14)
def leviathan_call(r):
    """Two moans a warped tritone apart that slide against each other and never settle, and one thin voice far above that has no business there."""
    d = 6.4; k = r.uniform(.95, 1.06); bend = r.uniform(-.06, .06)
    a = swell(d, (0, 47), (.3, 61 * (1 + bend)), (.62, 44), (1, 36)) * k; b = swell(d, (0, 80), (.35, 71), (.6, 88 * (1 - bend)), (1, 57)) * k; t = clock(d)
    def moan(f, seed): return sum(tone(f * h * (1 + .002 * h * np.sin(TAU * (.21 + .05 * h) * t + seed * h))) * swell(d, (0, 0), (.15 + .05 * (h % 3), 1), (.4 + .1 * (h % 4), .35), (.75, .9), (1, 0)) / h for h in range(1, 13))
    thin = tone(swell(d, (0, 392), (.4, 311), (.55, 330), (1, 196)) * k * (1 + .02 * np.sin(TAU * .8 * t) * t / d)) * swell(d, (0, 0), (.35, 0), (.55, 1), (.7, .3), (.82, .8), (1, 0))
    breath = moving(noise(r, d), swell(d, (0, 130), (.4, 330), (1, 110)), .45) * swell(d, (0, 0), (.3, .8), (.6, .4), (1, 0))
    x = mix((unit(moan(a, 1)) * swell(d, (0, 0), (.2, 1), (.7, .8), (1, 0)), .8), (unit(moan(b, 2)) * swell(d, (0, 0), (.25, 0), (.45, .8), (.8, .7), (1, 0)), .6), (thin, .3), (unit(breath), .12))
    x = throat(x, (swell(d, (0, 150), (.3, 420), (.55, 190), (.75, 340), (1, 120)), .55, 1), (900, .3, .3), floor=.16, size=4096)    # a mouth the size of a boat, opening and closing
    x = drive(unit(x), 1.5); return space(r, space(r, x[::-1], 1.6, .32, 900)[::-1], 2.4, .36, 1300)   # an echo that comes before the sound as well as after it
@shot(-8)
def leviathan_roar(r):
    d = 4.2; f = curve(d, (0, 26), (.1, 44), (.35, 39), (.7, 31), (1, 19)) * r.uniform(.95, 1.06); e = swell(d, (0, 0), (.09, .9), (.2, 1), (.7, .75), (1, 0)); o = swell(d, (0, 0), (.15, 1), (.6, .7), (1, .1))
    x = beast(r, f, o, 1.45, 1., .5) * .8 + beast(r, f * 2.12, o, 1.1, .8) * .6 * swell(d, (0, 0), (.2, 1), (.8, .4), (1, 0)); shriek = tone(swell(d, (0, 520), (.2, 880), (.5, 740), (1, 300)) * (1 + .03 * wander(r, d, 20, -1, 1))) * swell(d, (0, 0), (.2, 1), (.6, .5), (1, 0))
    return space(r, mix((x * e * (.75 + .25 * wander(r, d, 17)), 1), (drive(shriek, 3), .1), (thump(58, 27, .5, 0, 3), .8, .12), (unit(moving(noise(r, d), 260, .9)) * e, .3)), 2.8, .35, 2100)
@shot(-9)
def leviathan_death(r):
    d = 6.; f = curve(d, (0, 34), (.07, 47), (.3, 36), (.42, 41), (.65, 25), (1, 13)) * (1 + .1 * wander(r, d, 3, -1, 1)); e = swell(d, (0, 0), (.05, 1), (.35, .7), (.45, .85), (.75, .4), (1, 0))
    x = beast(r, f, swell(d, (0, .3), (.08, 1), (.5, .5), (1, 0)), 1.5, .9) * (.35 + .65 * wander(r, d, 11)); wail = tone(swell(d, (0, 440), (.15, 622), (.5, 392), (1, 98)) * (1 + .015 * np.sin(TAU * 3.1 * clock(d)))) * swell(d, (0, 0), (.15, 1), (.6, .5), (1, 0))
    return space(r, mix((x * e, 1), (throat(drive(wail, 2), (600, .8, 1)), .22), (bubbles(r, d, 190, 60, 480, lambda u: .25 + .74 * u), .45), (squelch(r, d, 120, 600, 50) * curve(d, (0, .1), (.5, .7), (1, 0)), .25), (crack(r, 3.2), .5, .7), (crack(r, 2.8), .5, 1.9), (thump(48, 22, .5, 0, 3), 1.1, 5.1)), 2.6, .35, 1500)

# ---------------------------------------------------------------- explosions

@shot(-6)
def explosion(r):
    d = 2.6; blast = closing(noise(r, d), curve(d, (0, 9000), (.05, 3500), (.25, 700), (1, 160)), 3) * fade(d, .36, .001)
    return space(r, mix((unit(high(noise(r, .03), 900) * fade(.03, .005, .0002)), .7), (drive(unit(blast), 2.5), .9), (thump(92, 27, .3, .3, 3.4), 1.1), (splinters(r, 1.4, 36, 1.8), .4, .12), (unit(band(pops(r, 1.9, curve(1.9, (0, 500), (1, 5)), .002), 500, 6000)), .25, .2)), 1.5, .3, 1800)
@shot(-8)
def explosion_underwater(r):
    d = 2.9; push = low(noise(r, d), 230) * fade(d, .3, .004) * (1 + .8 * np.cos(TAU * 4.6 * clock(d)) * np.exp(-clock(d) * 2.5))
    return mix((drive(unit(push), 2.4), .8), (thump(74, 24, .34, .1, 3.4), 1.2), (thump(52, 25, .2, 0, 2.6), .6, .22), (thump(46, 24, .16, 0, 2.6), .35, .42), (bubbles(r, 2.4, 210, 70, 620, lambda u: u ** .8), .55, .15), (splash(r, 1.1), .3, .75), (unit(low(high(noise(r, .05), 200), 1500) * fade(.05, .008)), .5))

# ---------------------------------------------------------------- the interface and the big moments

@shot(-24)
def ui_poke(r): return mix((ring(noise(r, .003), [(340 * r.uniform(.97, 1.04), .016, 1), (1180, .009, .7), (2700, .004, .4)]), 1), (thump(230, 150, .012, .2), .4))
@shot(-33)
def ui_hover(r): return ring(noise(r, .002), [(1500 * r.uniform(.97, 1.04), .007, 1), (3100, .004, .4)])
@shot(-23)
def ui_error(r): return mix(*[(drive(tone(f, .1) + .5 * tone(f * 1.06, .1), 2) * swell(.1, (0, 0), (.1, 1), (.7, .8), (1, 0)), g, at) for f, g, at in [(196 * r.uniform(.96, 1.04), .8, 0), (147 * r.uniform(.96, 1.04), 1, r.uniform(.11, .13))]])
@shot(-17)
def learn_recipe(r):
    d = 1.5; glow = sum(tone(f * (1 + .001 * np.sin(TAU * 5 * clock(d) + i)) ) * swell(d, (0, 0), (.3 + .1 * i, 1), (1, 0)) for i, f in enumerate([523.3, 784, 1174.7, 1568]))
    return space(r, mix((notes(r, [(392, 0), (523.3, .1), (659.3, .2), (784, .3), (1174.7, .42)], .3), .8), (glow, .05, .15), (unit(high(pops(r, .9, curve(.9, (0, 100), (.3, 1300), (1, 0)), .001), 6000)), .08, .25)), 1.1, .25, 5000)
@shot(-14)
def respawn_gasp(r):
    d = .62; pull = throat(noise(r, d) + .1 * buzz(r, curve(d, (0, 260), (.8, 470), (1, 520)), 10, .05), (curve(d, (0, 420), (1, 900)), .4, 1), (curve(d, (0, 1300), (1, 2100)), .35, .8), (3400, .4, .4)) * curve(d, (0, .05), (.35, .5), (.86, 1), (.95, .3), (1, 0))
    def cough(k): return mix((unit(throat(noise(r, .26) * fade(.26, .05, .004) + .5 * buzz(r, curve(.26, (0, 190 * k), (1, 105)), 8, .1, .3) * fade(.26, .06), (640 * k, .3, 1), (1350, .3, .8), (2700, .4, .5))), .9), (thump(200, 110, .03, 0), .4), (bubbles(r, .2, 9, 300, 1200), .4))
    return mix((unit(pull), .85), (cough(1.), 1, .85), (cough(.92), .75, 1.17), (drops(r, 1.3, 12), .15, .2), (unit(throat(noise(r, .5), (600, .4, 1), (1500, .4, .5)) * swell(.5, (0, 0), (.4, 1), (1, 0))), .16, 1.45))
@shot(-10)
def beacon_lit(r):
    d = 4.2; whoomph = moving(noise(r, 1.6), curve(1.6, (0, 90), (.2, 700), (1, 240)), .9) * swell(1.6, (0, 0), (.14, 1), (1, 0)); fire = band(pops(r, d, 60, .003), 700, 6000)
    choir = sum(throat(buzz(r, np.full(count(d), f) * (1 + .004 * np.sin(TAU * r.uniform(4, 5.5) * clock(d))), 7, .012, 0, .1), (520, .4, 1), (980, .35, .6), (2600, .4, .15)) * swell(d, (0, 0), (.2 + .05 * i, 1), (.6, .9), (1, 0)) for i, f in enumerate([73.4, 110, 146.8, 220, 293.7, 440]))
    return space(r, mix((unit(whoomph), .8), (thump(80, 36, .25, 0, 2.6), .8, .1), (unit(choir), .6, .12), (unit(fire) * swell(d, (0, 0), (.2, 1), (1, 0)), .16)), 1.8, .3, 3000)
@shot(-11)
def conch_blow(r):
    d = r.uniform(2.3, 2.7); f0 = 220 * r.uniform(.97, 1.04); f = swell(d, (0, f0 * .88), (.1, f0), (.7, f0 * 1.005), (1, f0 * .93)) * (1 + .006 * np.sin(TAU * 4.6 * clock(d)) * curve(d, (0, 0), (.5, 1), (1, 1))); e = swell(d, (0, 0), (.1, .7), (.35, 1), (.75, .9), (1, 0))
    horn = sum(tone(f * h) * e ** (1 + .28 * h) / h ** .75 for h in range(1, 12)); return space(r, mix((throat(horn, (430, .7, 1), (1050, .5, .7), (2300, .5, .3), floor=.1), .8), (unit(throat(noise(r, d), (700, .5, 1), (1900, .5, .5))) * e, .05)), 2., .3, 2600)
@shot(-12)
def hunt_drum(r):
    """Not in ASSETS.md: the one low drum hit when you go in, and again when the swarm closes. A skin, a very large box, and a little water in it."""
    return space(r, mix((thump(96, 47, .13, .12, 2.4), 1), (thump(171, 88, .05, .05, 1.8), .35), (unit(low(noise(r, .2), 420) * fade(.2, .03, .002)), .3), (unit(ring(noise(r, .008), [(61, .16, 1), (147, .07, .4), (232, .04, .25)])), .5)), .8, .35, 700)
