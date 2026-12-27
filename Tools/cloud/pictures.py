#!/usr/bin/env python3
"""Takes the photographs that PictureTest wrote into a Unity build log out of it again.

    python3 -I pictures.py build.log folder
"""
import base64, collections, pathlib, re, sys

log, out = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]); out.mkdir(parents=True, exist_ok=True)
text = log.read_text(encoding="utf8", errors="ignore"); parts, total = collections.defaultdict(dict), {}
for name, i, n, data in re.findall(r"##CHUMPIC ([\w-]{1,60}) (\d+) (\d+) ([A-Za-z0-9+/=]+)", text):
    parts[name][int(i)] = data; total[name] = int(n)
for name in sorted(parts):
    gone = [i for i in range(total[name]) if i not in parts[name]]
    if gone: print(f"{name}: {len(gone)} of {total[name]} parts are missing"); continue
    raw = base64.b64decode("".join(parts[name][i] for i in range(total[name]))); (out / (name + ".jpg")).write_bytes(raw); print(f"{name}.jpg {len(raw) // 1024} kB")
for fact in dict.fromkeys(re.findall(r"##CHUMFACT ([^\n\r]+)", text)): print(fact)
