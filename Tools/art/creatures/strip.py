"""Strips of poses made by the game's own C# animators (PoseStrip) and drawn with the look-dev renderer.
strip.py <model>:<scene> <out.jpg> <time,time,...> [--view yaw,pitch,dist] [--light day|sea|dark] [--size 480x400] [--cols 4]
scenes: ape stand run swim dying climb first; monsters cruise bite die. View 'first' looks out of the ape's own eyes."""
import argparse, os, subprocess, tempfile
from pathlib import Path
import numpy as np
from lib import look
from lib.build import MODELS
import view

f = np.float32
HERE = Path(__file__).resolve().parent


def matrix(q):
    """Unity quaternion (x, y, z, w) to a rotation matrix in glTF axes (x mirrored)."""
    x, y, z, w = q; y, z = -y, -z; return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def poses(scene, times):
    """[(root position, root rotation, scale, {bone: (position, rotation, scale)}, head position, head rotation)] in glTF axes."""
    env = dict(os.environ, ChumOut=os.environ.get("ChumOut", "/tmp/chum-creatures")); out = Path(tempfile.gettempdir()) / f"strip-{os.getpid()}.txt"; dll = Path(env["ChumOut"] + "-bin/PoseStrip/net10.0/PoseStrip.dll")
    built = subprocess.run(["dotnet", "build", "-v", "q", str(HERE / "PoseStrip")], env=env, capture_output=True, text=True)
    if built.returncode: print("PoseStrip does not build right now (somebody is editing?), using the last one that did") # the tree is shared
    subprocess.run(["dotnet", str(dll), str(MODELS), scene, str(out), ",".join(map(str, times))], check=True, env=env)
    L = out.read_text().splitlines(); out.unlink(); names = L[0].split(); r = []; m = np.array([-1, 1, 1])
    for l in L[1:]: a = np.array(l.split(), float); q = a[8:8 + 8 * len(names)].reshape(-1, 8); r.append((a[:3] * m, matrix(a[3:7]), a[7], {n: (b[:3] * m, matrix(b[3:7]), b[7]) for n, b in zip(names, q)}, a[-7:-4] * m, matrix(a[-4:])))
    return r


if __name__ == "__main__":
    ap = argparse.ArgumentParser(); ap.add_argument("scene"); ap.add_argument("out"); ap.add_argument("times"); ap.add_argument("--view", default="55,8,2.6"); ap.add_argument("--light", default="day"); ap.add_argument("--size", default="480x400"); ap.add_argument("--cols", type=int, default=4); ap.add_argument("--fov", type=float, default=36); ap.add_argument("--wet", type=float, default=0); ap.add_argument("--at", help="bone to look at instead of the middle of the animal"); ap.add_argument("--extra", default="")
    o = ap.parse_args(); model = o.scene.split(":")[0]; size = tuple(map(int, o.size.split("x"))); T = [float(t) for t in o.times.split(",")]; ims = []
    for p, R, s, bones, hp, hr in poses(o.scene, T):
        if o.view == "first": cam = dict(eye=(hp - p), target=(hp - p) + hr @ [0, 0, 1], up=hr @ [0, 1, 0], fov=90); ob = [x for x in view.objects(model, bones, root=(R * s, [0, 0, 0]), only=("ape",))]
        else: yaw, pitch, dist = map(float, o.view.split(",")); mid = (bones[o.at][0] if o.at else np.mean([bones[n][0] for n in bones], 0)) @ (R * s).T if "ape" not in model else np.array([0, .36, 0]); cam = look.camera(mid, yaw, pitch, dist, o.fov); ob = view.objects(model, bones, root=(R * s, [0, 0, 0]), wet=o.wet)
        if o.extra: ob += view.objects(o.extra, bones, root=(R * s, [0, 0, 0]))
        ims.append(look.render(ob, cam, size, view.LIGHTS[o.light], ss=1.5, ao_dist=.3))
    look.sheet(ims, o.cols, o.out, [f"{t:.2f} s" for t in T], 90)
