#!/usr/bin/env python3
"""Bakes the interface atlas: three fonts and every icon as one signed distance field, plus the metrics the text code needs.

  python3 Tools/uiatlas/build_atlas.py [--fonts DIR]

Reads  Resources/Chum/Fonts/{Title,Bold,Body}.ttf and Resources/Chum/Textures/Icons/icon_*.png
Writes Resources/Chum/Textures/Ui/ui_atlas.png   (8-bit grey, 0.5 = edge, brighter = inside)
       Resources/Chum/Textures/Ui/ui_metrics.bytes (layout below, read by Presentation/Ui/UiFontAtlas.cs)

The ape on the pack board's body map is drawn here too (ape()), at twice the size of an icon.

Run it again after changing a font or an icon. Needs pillow, numpy, scipy.
"""
import argparse, struct, sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageFont, ImageDraw, features
from scipy.ndimage import distance_transform_edt

ROOT = Path(__file__).resolve().parents[2]
RES = ROOT / "Assets/Chum/Resources/Chum"
SIZE = 2048
SUPER = 8            # the outline is measured on a grid this many times finer than the atlas
SPREAD = 7           # atlas pixels from the edge to pure black or pure white
GAP = 1

# name, em size in atlas pixels. Order = UiFont.
FACES = [("Body", 62), ("Bold", 62), ("Title", 92)]
ICON = 112           # atlas pixels for a 128 pixel icon

EXTRA = "\u2013\u2014\u2018\u2019\u201c\u201d\u2026\u2022\u2212\u2192\u2190\u2191\u2193"
CHARS = "".join(chr(c) for c in range(0x20, 0x7F)) + "".join(chr(c) for c in range(0xA1, 0x100) if c != 0xAD) + EXTRA
KERN = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.,:;'\"-!?()/\u2019\u2013"


def field(mask):
    """mask: supersampled boolean image whose sides are multiples of SUPER. Returns the atlas-resolution field, 0..1."""
    inside = distance_transform_edt(mask) if mask.any() else np.zeros(mask.shape)
    outside = distance_transform_edt(~mask) if not mask.all() else np.zeros(mask.shape)
    d = (inside - outside) / SUPER
    d -= np.sign(d) * (0.5 / SUPER)                      # distances are measured between pixel centres
    h, w = d.shape
    d = d.reshape(h // SUPER, SUPER, w // SUPER, SUPER).mean((1, 3))
    return np.clip(0.5 + d / (2 * SPREAD), 0, 1)


def glyphs(path, em):
    font = ImageFont.truetype(str(path), em * SUPER, layout_engine=ImageFont.Layout.BASIC)
    ascent, descent = font.getmetrics()
    cap = -font.getbbox("H", anchor="ls")[1] / (em * SUPER)
    xh = -font.getbbox("x", anchor="ls")[1] / (em * SUPER)
    blank = font.getmask("\uffff").getbbox(), font.getlength("\uffff")
    out = []
    for ch in CHARS:
        adv = font.getlength(ch) / (em * SUPER)
        l, t, r, b = font.getbbox(ch, anchor="ls")
        m = font.getmask(ch)
        if ch not in " " and (m.getbbox(), font.getlength(ch)) == blank and ch not in "\u00b7":
            continue                                     # the face has no such glyph; the text code falls back
        if r <= l or b <= t or m.getbbox() is None:
            out.append((ch, adv, None, None)); continue
        # Snap the box to whole atlas pixels and add room for the distance ramp.
        x0 = int(np.floor(l / SUPER)) - SPREAD; y0 = int(np.floor(t / SUPER)) - SPREAD
        x1 = int(np.ceil(r / SUPER)) + SPREAD; y1 = int(np.ceil(b / SUPER)) + SPREAD
        img = Image.new("L", ((x1 - x0) * SUPER, (y1 - y0) * SUPER))
        ImageDraw.Draw(img).text((-x0 * SUPER, -y0 * SUPER), ch, fill=255, font=font, anchor="ls")
        out.append((ch, adv, (x0 / em, -y1 / em, x1 / em, -y0 / em), field(np.asarray(img) > 127)))   # plane box in em, y up
    # Modern fonts keep their kerning in GPOS, which only the RAQM layout engine reads.
    if not features.check("raqm"): raise SystemExit("this Pillow has no RAQM support, which is needed for kerning (pip install pillow)")
    shaped = ImageFont.truetype(str(path), em * SUPER, layout_engine=ImageFont.Layout.RAQM); plain = ["-liga", "-clig", "-calt"]
    kern = []
    single = {c: shaped.getlength(c, features=plain) for c in KERN}
    for a in KERN:
        for b in KERN:
            k = shaped.getlength(a + b, features=plain) - single[a] - single[b]
            if abs(k) > 0.004 * em * SUPER: kern.append((a, b, k / (em * SUPER)))
    return dict(cap=cap, xheight=xh, line=(ascent + descent) / (em * SUPER), ascent=ascent / (em * SUPER), glyphs=out, kern=kern)


def icon(path):
    im = Image.open(path).convert("RGBA")
    a = np.asarray(im)[..., 3]
    if a.min() > 250: a = np.asarray(im.convert("L"))    # someone exported white on black
    k = ICON * SUPER
    big = Image.fromarray(a).resize((k, k), Image.LANCZOS)
    pad = SPREAD * SUPER
    canvas = np.zeros((k + 2 * pad, k + 2 * pad), bool)
    canvas[pad:pad + k, pad:pad + k] = np.asarray(big) > 127
    return field(canvas)


def ape():
    """The player from its left side, stooped on its knuckles: head low in front, hump behind it. x and y -1..1, it looks to the left."""
    n = 2 * ICON; pad = 2 * SPREAD; c = (np.arange(n + 2 * pad) + 0.5 - pad) / n * 2 - 1; x, y = np.meshgrid(c, -c)
    def limb(ax, ay, ra, bx, by, rb):
        t = np.clip(((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2 + 1e-9), 0, 1)
        return np.hypot(x - ax - t * (bx - ax), y - ay - t * (by - ay)) - (ra + (rb - ra) * t)
    def melt(k, *d):
        a = d[0]
        for b in d[1:]: h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1); a = b + (a - b) * h - k * h * (1 - h)
        return a
    head = melt(0.05, limb(-.24, .50, .150, -.20, .46, .150), limb(-.32, .43, .100, -.385, .395, .082), limb(-.345, .535, .046, -.29, .59, .050))
    trunk = melt(0.10, limb(-.08, .44, .150, .06, .41, .215), limb(.04, .30, .260, .15, -.12, .220), limb(-.10, .16, .185, .00, -.14, .190), limb(.13, -.26, .190, .17, -.34, .165))
    far_arm = melt(0.05, limb(-.22, .20, .120, -.35, -.12, .088), limb(-.35, -.12, .090, -.365, -.58, .064), limb(-.365, -.68, .072, -.385, -.76, .058))
    far_leg = melt(0.05, limb(.25, -.38, .130, .31, -.60, .088), limb(.31, -.72, .074, .21, -.82, .046))
    near_leg = melt(0.05, limb(.12, -.38, .150, .06, -.61, .100), limb(.08, -.71, .084, -.05, -.82, .050))
    arm = melt(0.05, limb(.00, .29, .155, -.10, -.12, .102), limb(-.10, -.12, .106, -.075, -.57, .074), limb(-.075, -.67, .086, -.115, -.765, .066))
    behind = melt(0.05, trunk, head, far_arm, far_leg); behind = np.minimum(behind, near_leg)
    d = np.minimum(np.maximum(behind, -(arm - .020)), arm)                                          # a gap round the near arm lifts it off the body
    ear = np.abs(np.hypot(x + .175, y - .515) - .042) - .010
    for hole in (ear, limb(-.335, .485, .016, -.330, .485, .016), limb(.07, -.215, .009, .335, -.255, .009)): d = np.maximum(d, -hole)      # ear, eye, rope belt
    return np.clip(0.5 - d * n / 2 / (2 * pad), 0, 1).astype(np.float32)


class Shelves:
    def __init__(s): s.img = np.zeros((SIZE, SIZE), np.float32); s.x = s.y = GAP; s.h = 0
    def add(s, f):
        h, w = f.shape
        if s.x + w + GAP > SIZE: s.x = GAP; s.y += s.h + GAP; s.h = 0
        if s.y + h + GAP > SIZE: raise SystemExit("the atlas is full: lower the em sizes")
        s.img[s.y:s.y + h, s.x:s.x + w] = f
        r = (s.x / SIZE, 1 - (s.y + h) / SIZE, (s.x + w) / SIZE, 1 - s.y / SIZE)      # Unity style, v up
        s.x += w + GAP; s.h = max(s.h, h); return r


def main():
    ap = argparse.ArgumentParser(); ap.add_argument("--fonts"); ap.add_argument("--icons"); ap.add_argument("--out"); o = ap.parse_args()
    fonts = Path(o.fonts) if o.fonts else RES / "Fonts"; icons = Path(o.icons) if o.icons else RES / "Textures/Icons"; out = Path(o.out) if o.out else RES / "Textures/Ui"
    faces = []
    for name, em in FACES:
        p = fonts / f"{name}.ttf"
        if not p.exists(): raise SystemExit(f"missing font {p}")
        faces.append(glyphs(p, em)); print(f"{name}: {len(faces[-1]['glyphs'])} glyphs, cap height {faces[-1]['cap']:.3f} em, {len(faces[-1]['kern'])} kerning pairs")
    ics = [(p.stem, icon(p)) for p in sorted(icons.glob("icon_*.png"))] + [("icon_ape", ape())]
    print(f"{len(ics)} icons")

    todo = [("g", f, i, g[3]) for f, face in enumerate(faces) for i, g in enumerate(face["glyphs"]) if g[3] is not None] + [("i", 0, i, f) for i, (_, f) in enumerate(ics)]
    todo.sort(key=lambda t: (-t[3].shape[0], -t[3].shape[1]))
    sh = Shelves(); where = {}
    for kind, f, i, img in todo: where[kind, f, i] = sh.add(img)
    print(f"atlas used to row {sh.y + sh.h} of {SIZE}")

    out.mkdir(parents=True, exist_ok=True)
    Image.fromarray((sh.img * 255 + 0.5).astype(np.uint8)).save(out / "ui_atlas.png", optimize=True)

    b = bytearray(b"CUI1") + struct.pack("<HHB", SIZE, SPREAD, len(faces))
    for f, face in enumerate(faces):
        b += struct.pack("<fffffH", FACES[f][1], face["cap"], face["xheight"], face["ascent"], face["line"], len(face["glyphs"]))
        for i, (ch, adv, box, img) in enumerate(face["glyphs"]):
            b += struct.pack("<Hf4f4f", ord(ch), adv, *(box or (0, 0, 0, 0)), *(where.get(("g", f, i)) or (0, 0, 0, 0)))
        b += struct.pack("<H", len(face["kern"]))
        for x, y, k in face["kern"]: b += struct.pack("<HHf", ord(x), ord(y), k)
    b += struct.pack("<Hf", len(ics), SPREAD / ICON)
    for i, (name, _) in enumerate(ics):
        n = name.encode(); b += struct.pack("<B", len(n)) + n + struct.pack("<4f", *where["i", 0, i])
    (out / "ui_metrics.bytes").write_bytes(b)
    print(f"wrote {out / 'ui_atlas.png'} ({(out / 'ui_atlas.png').stat().st_size // 1024} KB) and ui_metrics.bytes ({len(b)} bytes)")


if __name__ == "__main__": main()
