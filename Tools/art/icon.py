#!/usr/bin/env python3
"""The app's icon: a picture out of the game itself (the "icon" shot of the preview renderer) with the name over it.

    python3 Tools/art/icon.py            renders the two pictures and writes Assets/Chum/Icon/*.png
    python3 Tools/art/icon.py near.png wide.png   uses pictures already rendered

Android's adaptive icon has two layers of which a launcher shows the middle two thirds: the back is the same view with a wider lens, so that
this middle is the square icon, and the front is the name alone.
"""
import subprocess, sys, tempfile
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter, ImageFont
from scipy.ndimage import distance_transform_edt

ROOT = Path(__file__).resolve().parents[2]
OUT, FONT = ROOT / "Assets/Chum/Icon", ROOT / "Assets/Chum/Resources/Chum/Fonts/Title.ttf"
SHOT = "hour=19.15 eye=0.35 rise=0.9 turn=1 toward=0.3 up=0.55 big=1.4 far=3.2 lookx=0.2 look=-0.4".split()
FOV, ADAPTIVE = 44.0, 2 / 3     # the launcher's window into an adaptive layer
NAME_AT, NAME_WIDE = 0.805, 0.66  # middle of the name down the square icon (over the dark water), and its share of the width


def render(folder):
    wide = 2 * np.degrees(np.arctan(np.tan(np.radians(FOV / 2)) / ADAPTIVE)); got = []
    for name, fov in (("near", FOV), ("wide", wide)):
        subprocess.run([sys.executable, str(ROOT / "Tools/preview/render.py"), "--shot", "icon", "--out", str(folder / name), "--size", "2048x2048", "--samples", "4", "--set", *SHOT, f"fov={fov:.2f}"], check=True)
        got.append(folder / name / "icon.png")
    return got


def grade(path):
    """A little more bite than the game's own picture: an icon is seen at the size of a thumbnail."""
    im = Image.open(path).convert("RGB"); im = ImageEnhance.Color(ImageEnhance.Contrast(im).enhance(1.08)).enhance(1.12); im = ImageEnhance.Brightness(im).enhance(1.12)
    a = np.asarray(im, np.float32); n = a.shape[0]; y, x = np.mgrid[0:n, 0:n] / (n - 1) - 0.5
    a *= (1 - 0.42 * np.clip((np.hypot(x, y) - 0.36) / 0.36, 0, 1))[..., None]      # the corners fall away
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))


def name(size, middle, wide):
    """CHUM in the game's lettering: bone coloured, rimmed in dried blood, over a soft shadow. A layer of its own."""
    probe = ImageFont.truetype(str(FONT), 400); box = probe.getbbox("CHUM"); em = int(400 * wide * size / (box[2] - box[0])); font = ImageFont.truetype(str(FONT), em)
    left, top, right, bottom = font.getbbox("CHUM"); x, y = size / 2 - (left + right) / 2, middle * size - (top + bottom) / 2
    mask = Image.new("L", (size, size)); pen = ImageDraw.Draw(mask); pen.text((x, y), "CHUM", font=font, fill=255)
    pen.rectangle((0, int(y + 0.963 * em), int(x + font.getlength("C")), size), fill=0)     # one drip under the C reads as a cedilla
    rim = max(2, int(size * 0.013)); around = Image.fromarray((np.clip(rim + 0.5 - distance_transform_edt(np.asarray(mask) < 128), 0, 1) * 255).astype(np.uint8))
    layer = Image.new("RGBA", (size, size)); shade = Image.new("RGBA", (size, size)); shade.paste((0, 0, 0, 230), (0, int(size * 0.012)), around)
    layer.alpha_composite(shade.filter(ImageFilter.GaussianBlur(size * 0.012)))
    for colour, cover in (((122, 14, 16), around), ((244, 232, 208), mask)):
        paint = Image.new("RGBA", (size, size), colour + (255,)); paint.putalpha(cover); layer.alpha_composite(paint)
    return layer


def main():
    with tempfile.TemporaryDirectory() as tmp:
        near, wide = [Path(p) for p in sys.argv[1:3]] if len(sys.argv) == 3 else render(Path(tmp))
        art = grade(near).convert("RGBA"); back = grade(wide).convert("RGBA")
        front = art.copy(); front.alpha_composite(name(front.width, NAME_AT, NAME_WIDE))
    OUT.mkdir(parents=True, exist_ok=True)
    def save(im, file, size): im.resize((size, size), Image.LANCZOS).save(OUT / file, optimize=True)
    save(front.convert("RGB"), "icon.png", 1024)
    # Round: the name has to stay inside the circle, so it is a little smaller and lower.
    disc = Image.new("L", art.size, 0); ImageDraw.Draw(disc).ellipse((0, 0, art.width - 1, art.height - 1), fill=255)
    round_ = art.copy(); round_.alpha_composite(name(art.width, NAME_AT - 0.035, NAME_WIDE * 0.86)); round_.putalpha(disc); save(round_, "icon_round.png", 512)
    save(back.convert("RGB"), "icon_back.png", 432)
    # The front layer keeps the name inside Android's safe circle, 66 of 108 across.
    save(name(2048, 0.5 + (NAME_AT - 0.5) * ADAPTIVE - 0.025, NAME_WIDE * ADAPTIVE * 0.92), "icon_front.png", 432)
    print("wrote", ", ".join(sorted(p.name for p in OUT.glob("*.png"))))


if __name__ == "__main__":
    main()
