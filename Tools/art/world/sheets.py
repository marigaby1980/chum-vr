"""python3 sheets.py [name ...]  one contact sheet per part of the world in Docs/renders/models, from the finished files."""
import importlib, sys
from pathlib import Path
import kit, stage
for m in ("raft", "plants", "rocks", "items", "camp", "wreck"): importlib.import_module(m)

OUT = Path(__file__).resolve().parents[3] / "Docs/renders/models"
of = lambda *g: [n for n, m in kit.MODELS.items() if m["group"] in g]
see = lambda n, yaw=35, pitch=18, **k: (n, dict(yaw=yaw, pitch=pitch, **k))
SHEETS = {
    "raft_and_structures": (lambda: of("raft", "struct") + [see("raft_log_float", 35, -28), see("st_ballista", 215, 24), see("st_idol", 200, 14)], dict(cols=6, cell=320)),
    "palms_and_plants": (lambda: [n for n in of("palm", "bush", "green")] + [see(n, lod=1) for n in ("palm_a", "broadleaf_a")], dict(cols=6, cell=320)),
    "rocks_and_coral": (lambda: of("rock", "bigrock", "pile", "reef"), dict(cols=6, cell=320)),
    "items": (lambda: of("item", "icon", "adrift"), dict(cols=9, cell=220, pack=True)),
    "camp_and_landmarks": (lambda: [see("camp_mast", 12, 8), see("camp_mast", 200, 10), see("camp_shelter", 28, 12), see("camp_crate"), see("camp_barrel"), see("camp_torch"), see("board_pack", 14, 6), see("wrist_watch", 35, 24), see("wrist_watch", 160, 20), see("build_wheel", 22, 12),
        see("wreck_bow", 58, 13), see("wreck_bow", 205, 18), see("wreck_stern", 48, 15), see("wreck_stern", 215, 16), see("leviathan_skeleton", 40, 13), see("leviathan_skeleton", 200, 16)], dict(cols=4, cell=440)),
}
if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    for n in sys.argv[1:] or SHEETS: names, k = SHEETS[n]; stage.sheet(names(), str(OUT / f"{n}.jpg"), **k); print(n)
