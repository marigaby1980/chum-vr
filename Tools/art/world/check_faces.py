"""python3 check_faces.py [model ...]  looks at every finished model from 26 sides and says where the back of a one-sided face can be seen."""
import sys
import numpy as np
import kit, stage
from lib.mesh import unit
from lib.native import BVH


def look_at(name, res=150):
    p = stage.load(name); b = np.cumsum([0] + [len(q["V"]) for q in p]); V = np.concatenate([q["V"] for q in p]).astype("f4"); F = np.concatenate([q["F"] + o for q, o in zip(p, b)]); leaf = np.concatenate([np.full(len(q["F"]), q["G"]) for q in p]); L = np.concatenate([q["L"] for q in p]); n = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]]); c = (V.min(0) + V.max(0)) / 2; r = np.linalg.norm(V.max(0) - V.min(0)) / 2; tree = BVH(V, F); hit, bad, at = 0, 0, []
    for d in unit(np.array([(x, y, z) for x in (-1, 0, 1) for y in (-1, 0, 1) for z in (-1, 0, 1) if x or y or z], float) + [.03, .05, .02]):
        u = unit(np.cross(d, [.2, 1, .1])); w = np.cross(d, u); g = np.linspace(-r, r, res); a, e = np.meshgrid(g, g); O = (c + d * r * 1.5 + a.reshape(-1, 1) * u + e.reshape(-1, 1) * w).astype("f4"); _, k, _ = tree.cast(O, np.broadcast_to((-d).astype("f4"), O.shape)); k = k[k >= 0]; s = ((n[k] @ d) < 0) & ~leaf[k]; hit += len(k); bad += s.sum(); at.append(k[s])
    at = np.concatenate(at); t = [f"layer {int(L[F[i, 0]])} at " + " ".join(f"{q:.2f}" for q in V[F[i]].mean(0)) + f" x{m}" for i, m in sorted(zip(*np.unique(at, return_counts=True)), key=lambda q: -q[1])[:4]] if len(at) else []; return bad / max(hit, 1), name, t


if __name__ == "__main__":
    names = sys.argv[1:] or sorted(q.stem for q in (kit.RES / "Models").glob("*.glb") if q.stem not in ("ape", "ripjaw", "hookmaw", "leviathan", "ape_stumps") and not q.stem.startswith(("gib_", "carcass_")))
    for share, name, where in sorted((look_at(n) for n in names), reverse=True):
        if share > .0004: print(f"{share * 100:6.2f} %  {name:24s} {' | '.join(where)}")
