#!/usr/bin/env python3
"""
Draws the game without the Unity Editor: ShotDump builds a moment of play with the game's own code, chumgl draws it with
the game's own shaders.
  render.py --shot beach_day --out /tmp/shots
  render.py --shot all --out Docs/renders/shots            the ten pictures, 1920 x 1080
  render.py --shot raft_dusk --out /tmp/a --size 960x540 --set hour=19.2 yaw=10
  render.py --shot all --out /tmp/a --size 800x450 --sheet  also joins them into sheet.jpg
"""
import argparse
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
ENV = dict(os.environ, ChumOut=os.environ.get("ChumOut", "/tmp/chum-gfx"), DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_gcServer="0")


def build():
    """Other areas' files may be half finished: leave a broken part out, say so, and carry on with the rest."""
    without = []
    while True:
        r = subprocess.run(["dotnet", "build", str(HERE / "ShotDump/ShotDump.csproj"), "-v", "q", "-nologo", *[f"-p:No{p}=1" for p in without]], capture_output=True, text=True, env=ENV)
        if r.returncode == 0:
            if without:
                print("built without: " + ", ".join(without))
            return Path(ENV["ChumOut"] + "-bin") / "ShotDump/net10.0/ShotDump.dll"
        errors = sorted({l.split(" [")[0] for l in r.stdout.splitlines() if ": error" in l})
        part = next((p for p in ("Creatures", "Gore", "Ui") if p not in without and any(f"/Presentation/{p}/" in e for e in errors)), None)
        if part is None:
            sys.exit("ShotDump does not build:\n" + "\n".join(errors[:12]))
        print(f"{part} does not compile: {next(e for e in errors if f'/Presentation/{part}/' in e)}")
        without.append(part)


def main():
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    a.add_argument("--shot", nargs="+", default=["all"])
    a.add_argument("--out", required=True)
    a.add_argument("--size", default="1920x1080")
    a.add_argument("--tier", choices=["desktop", "quest"], default="desktop")
    a.add_argument("--samples", type=int, default=4)
    a.add_argument("--set", nargs="*", default=[], help="name=value handed to the shot: hour, storm, dx, dy, dz, yaw, pitch, fov ...")
    a.add_argument("--vary", nargs="*", default=[""], help='draw each shot once per entry, e.g. "hour=8" "hour=19 storm=0.5"')
    a.add_argument("--sheet", action="store_true")
    a.add_argument("--keep", action="store_true", help="keep the dumped scenes")
    a.add_argument("--verbose", action="store_true")
    a = a.parse_args()
    dll = build()
    names = subprocess.run(["dotnet", str(dll), "list"], capture_output=True, text=True, env=ENV, check=True).stdout.split() if a.shot == ["all"] else a.shot
    w, h = map(int, a.size.split("x"))
    out = Path(a.out)
    out.mkdir(parents=True, exist_ok=True)
    from chumgl.frame import Renderer, Scene
    r = Renderer(a.tier, a.samples, a.verbose)
    made = []
    for name, extra in [(n, v) for n in names for v in a.vary]:
        t, folder = time.time(), out / (name + ".scene")
        p = subprocess.run(["dotnet", str(dll), str(ROOT), name, str(folder), str(w / h), a.tier, *a.set, *extra.split()], capture_output=True, text=True, env=ENV)
        if p.returncode:
            print(f"{name}: " + "\n".join((p.stdout + p.stderr).strip().splitlines()[:6]))
            continue
        print(p.stdout.strip() if a.verbose or not made else p.stdout.strip().split("; missing")[0])
        f = out / (name + (f"_{a.vary.index(extra)}" if len(a.vary) > 1 else "") + ("" if a.tier == "desktop" else "_quest") + ".png")
        r.timing.clear()
        r.render(Scene(folder), (w, h), f)
        made.append(f)
        print(f"  {f}  {time.time() - t:.0f} s  ({', '.join(f'{k} {v:.1f}' for k, v in r.timing)})")
        if not a.keep:
            shutil.rmtree(folder)
    if a.sheet and made:
        from PIL import Image
        cols = min(2 if len(made) < 5 else 3, len(made))
        cw, ch = 1680 // cols, round(1680 / cols * h / w)
        sheet = Image.new("RGB", (cols * cw, (len(made) + cols - 1) // cols * ch))
        for i, f in enumerate(made):
            sheet.paste(Image.open(f).resize((cw, ch), Image.LANCZOS), (i % cols * cw, i // cols * ch))
        sheet.save(out / "sheet.jpg", quality=88)
        print(out / "sheet.jpg")


if __name__ == "__main__":
    main()
