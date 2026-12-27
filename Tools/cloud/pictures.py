#!/usr/bin/env python3
"""Takes the photographs that PictureTest wrote out of what a Unity cloud build hands back.

    python3 -I pictures.py build.json folder

Give it the build's own report (GET .../buildtargets/<target>/builds/<number>), its test results (play_mode_tests.xml), an Editor log or the log the
service shows. That one cuts lines at about 2,450 characters, so the photographs come in shorter ones. It is all there is when Unity falls over.
"""
import base64, collections, html, pathlib, re, sys

source, out = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]); out.mkdir(parents=True, exist_ok=True)
text = source.read_text(encoding="utf8", errors="ignore").replace("\\/", "/").replace("\\n", "\n").replace("\\r", "").replace("\\u002B", "+").replace("\\u003D", "="); text = html.unescape(text)
parts, total = collections.defaultdict(dict), {}
for name, i, n, data in re.findall(r"##CHUMPIC ([\w-]{1,60}) (\d+) (\d+) ([^\s\"]+)", text):
    parts[name][int(i)] = data; total[name] = int(n)
for name in sorted(parts):
    data = [parts[name].get(i, "") for i in range(total[name])]; bad = [i for i, d in enumerate(data) if not re.fullmatch(r"[A-Za-z0-9+/]+={0,2}", d) or (i < len(data) - 1 and len(d) != len(data[0]))]
    if bad: print(f"{name}: {len(bad)} of {total[name]} parts are cut or missing"); continue
    raw = base64.b64decode("".join(data)); (out / (name + ".jpg")).write_bytes(raw); print(f"{name}.jpg {len(raw) // 1024} kB")
for fact in dict.fromkeys(re.findall(r"##CHUMFACT ([^\n\r\"]+)", text)): print(fact)
