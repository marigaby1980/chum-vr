#!/usr/bin/env python3
"""Makes every sound in Docs/ASSETS.md from nothing, into Assets/Chum/Resources/Chum/Audio.

  make_sounds.py [name ...]        only these (default: all, about a minute)
  make_sounds.py --sheet out.png   afterwards draw a contact sheet and list anything suspicious

One-shots are 16-bit mono WAV in three takes, loops are Ogg Vorbis made with ffmpeg. The same names always give the same sounds."""
import argparse, multiprocessing, subprocess, sys, zlib
from pathlib import Path
import numpy as np
from scipy.io import wavfile
from synth import SR, ear, finish, high, limit
from shots import SHOTS
from loops import LOOPS

OUT = Path(__file__).resolve().parents[2] / "Assets/Chum/Resources/Chum/Audio"

def make(job):
    name, take = job
    r = np.random.default_rng(zlib.crc32(f"{name}_{take}".encode()))
    if name in SHOTS:
        sound, level = SHOTS[name]; x = finish(sound(r), level)
        wavfile.write(OUT / f"{name}_{take}.wav", SR, np.round(x * 32767).astype(np.int16)); return
    sound, level = LOOPS[name]; x = sound(r)
    x = x - x.mean(0)
    for _ in range(3): x = limit(x * 10 ** ((level - 10 * np.log10(np.mean([np.mean(ear(np.tile(c, 2))[len(c):] ** 2) for c in x.T]))) / 20))
    # The codec is least exact at its two ends. A loop may begin anywhere, so begin it where next to nothing happens, and of a few such places take the one that joins best once encoded.
    quiet = np.convolve(np.pad(np.abs(x).sum(1), 220, "wrap"), np.hanning(441), "valid") + 60 * np.abs(np.roll(x, -1, 0) - x).sum(1); starts = [0]
    while len(x) > 8 * SR and len(starts) < 9:
        at = int(np.argmin(quiet)); starts.append(at); quiet[max(0, at - SR // 2):at + SR // 2] = np.inf
    def encode(start):
        raw = np.round(np.roll(x, -start, 0) * 32767).astype("<i2").tobytes()
        ogg = subprocess.run(["ffmpeg", "-v", "error", "-f", "s16le", "-ar", str(SR), "-ac", str(x.shape[1]), "-i", "-", "-c:a", "libvorbis", "-q:a", "4" if x.shape[1] == 1 else "3", "-fflags", "+bitexact", "-flags:a", "+bitexact", "-f", "ogg", "-"], input=raw, capture_output=True, check=True).stdout
        back = np.frombuffer(subprocess.run(["ffmpeg", "-v", "error", "-i", "-", "-f", "f32le", "-"], input=ogg, capture_output=True, check=True).stdout, "<f4").reshape(-1, x.shape[1])
        return np.abs(back[0] - back[-1]).max(), ogg
    (OUT / f"{name}.ogg").write_bytes(min(map(encode, starts), key=lambda e: e[0])[1])

if __name__ == "__main__":
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter); a.add_argument("names", nargs="*"); a.add_argument("--sheet"); a = a.parse_args()
    names = a.names or [*SHOTS, *LOOPS]
    unknown = [n for n in names if n not in SHOTS and n not in LOOPS]
    if unknown: sys.exit("No such sound: " + ", ".join(unknown))
    OUT.mkdir(parents=True, exist_ok=True)
    jobs = sorted(((n, k) for n in names for k in ((1, 2, 3) if n in SHOTS else (0,))), key=lambda j: j[0] in SHOTS)
    with multiprocessing.Pool(3) as pool:
        for _ in pool.imap_unordered(make, jobs, chunksize=1): pass
    if a.sheet:
        import look; look.report(OUT, a.sheet, [*SHOTS], [*LOOPS])
