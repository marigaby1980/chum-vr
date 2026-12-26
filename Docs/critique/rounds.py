#!/usr/bin/env python3
"""Loop bookkeeping: scores per round, the ratchet rule and stopping conditions.
  rounds.py add 1 visual=3 layout=3 feel=2 consistency=3 completeness=2 majors=9 note="..."
  rounds.py show
"""
import json, sys
from pathlib import Path
F = Path(__file__).with_name("rounds.json"); DIM = ["visual", "layout", "feel", "consistency", "completeness"]
R = json.loads(F.read_text()) if F.exists() else []
if sys.argv[1:2] == ["add"]:
    e = {"round": int(sys.argv[2])}
    for a in sys.argv[3:]:
        k, v = a.split("=", 1); e[k] = v if k == "note" else float(v)
    R = [r for r in R if r["round"] != e["round"]] + [e]; R.sort(key=lambda r: r["round"]); F.write_text(json.dumps(R, indent=1))
print("round " + " ".join(f"{d:>13}" for d in DIM) + "  majors")
for i, r in enumerate(R):
    mark = lambda d: " " if i == 0 or r[d] == R[i-1][d] else ("+" if r[d] > R[i-1][d] else "!")
    print(f"{r['round']:>5} " + " ".join(f"{r[d]:>12g}{mark(d)}" for d in DIM) + f"  {r.get('majors', 0):g}")
if R:
    l = R[-1]; worse = [d for d in DIM if len(R) > 1 and l[d] < R[-2][d]]
    if worse: print("RATCHET: went backwards on " + ", ".join(worse) + " - revert that change and try another way")
    if min(l[d] for d in DIM) >= 4 and not l.get("majors"): print("STOP: quality pass")
    elif l["round"] >= 7: print("STOP: round limit")
    else: print("CONTINUE")
