"""python3 build.py [model or group ...]  writes Models/<name>.glb. Options: --sheet out.jpg --cols N --cell N --lod --clay --pack --yaw N --pitch N --only-sheet"""
import argparse, sys, time
from multiprocessing import Pool
import kit


def one(n):
    try: return kit.make(n)
    except Exception as e: import traceback; return f"FAILED {n}: {e} @ " + " < ".join(f"{f.name}:{f.lineno}" for f in traceback.extract_tb(e.__traceback__)[:0:-1])


if __name__ == "__main__":
    import importlib
    for m in ("raft", "plants", "rocks", "items", "camp", "wreck"):  # one file per part of the world
        try: importlib.import_module(m)
        except ModuleNotFoundError as e:
            if e.name != m: raise
    a = argparse.ArgumentParser(); a.add_argument("names", nargs="*"); a.add_argument("--sheet"); a.add_argument("--only-sheet", action="store_true"); a.add_argument("-q", action="store_true")
    for k, d in (("cols", 6), ("cell", 266), ("yaw", 35), ("pitch", 18)): a.add_argument(f"--{k}", type=int, default=d)
    for k in ("lod", "clay", "pack", "dark"): a.add_argument(f"--{k}", action="store_true")
    o = a.parse_args(); names = [n for n, m in kit.MODELS.items() if not o.names or any(q == n or q == m["group"] for q in o.names)]; t = time.time()
    if not o.only_sheet:
        with Pool(3) as p:
            for r in p.imap(one, names):
                if isinstance(r, str): print(r)
                elif not o.q: s = r["hi"] - r["lo"]; print(f"{r['name']:22s} {'/'.join(map(str, r['tris'])):>10s} t {r['verts']:5d} v {r['kb']:4d} KB  {s[0]:.2f} x {s[1]:.2f} x {s[2]:.2f}  y {r['lo'][1]:.2f}..{r['hi'][1]:.2f}")
    if o.sheet: import stage; from lib import look; stage.sheet(names, o.sheet, o.cols, o.cell, o.yaw, o.pitch, lod=int(o.lod), clay=o.clay, pack=o.pack, ground=not o.dark, back="#24333b" if o.dark else None)
    print(f"{len(names)} models, {time.time() - t:.0f} s")
