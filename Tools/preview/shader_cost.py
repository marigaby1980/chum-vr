#!/usr/bin/env python3
"""
What a pixel costs, by material, on a Quest: texture reads and arithmetic of every shader's main pass, counted in the optimised code. Not a time, but good for
seeing what is dear and whether a change made it cheaper. Both sides of a branch are counted.
  shader_cost.py [--only Ocean] [--vertex]
"""
import argparse
import concurrent.futures as cf
import re
import subprocess
import tempfile
from pathlib import Path

from chumgl import compile as cc

ONE = {"OpFAdd", "OpFSub", "OpFMul", "OpVectorTimesScalar", "OpIAdd", "OpISub", "OpIMul", "OpSelect", "OpShiftLeftLogical", "OpShiftRightLogical", "OpBitwiseAnd", "OpBitwiseOr", "OpBitwiseXor",
       "OpFOrdLessThan", "OpFOrdGreaterThan", "OpFOrdLessThanEqual", "OpFOrdGreaterThanEqual", "OpConvertSToF", "OpConvertUToF", "OpConvertFToS", "OpConvertFToU", "OpDPdx", "OpDPdy", "OpFwidth"}
EXT = {"FAbs": 0, "FSign": 1, "Floor": 1, "Fract": 1, "FMin": 1, "FMax": 1, "NMin": 1, "NMax": 1, "NClamp": 1, "FClamp": 1, "Sqrt": 2, "InverseSqrt": 2, "Exp2": 2, "Log2": 2, "Exp": 3, "Log": 3, "Sin": 3, "Cos": 3, "Pow": 5, "FMix": 2,
       "SmoothStep": 6, "Fma": 1, "Atan": 8, "Atan2": 12, "Acos": 8, "Asin": 8}


def count(words):
    width, half, reads, full, soft, loops, branches = {}, set(), 0, 0, 0, 0, 0
    for l in words.splitlines():
        m = re.match(r"\s*OpDecorate (%\w+) RelaxedPrecision", l)
        if m:
            half.add(m.group(1))
            continue
        m = re.match(r"\s*(%\w+) = OpType(\w+)(.*)", l)
        if m:
            width[m.group(1)] = int(m.group(3).split()[-1]) if m.group(2) == "Vector" else 1
            continue
        m = re.match(r"\s*(?:(%\w+) = )?(Op\w+)\s*(%\w+)?\s*(.*)", l)
        if not m:
            continue
        out, op, kind, rest = m.groups()
        n, cost = width.get(kind, 1), 0
        if op.startswith("OpImageSample") or op in ("OpImageFetch", "OpImageRead"):
            reads += 1
        elif op == "OpLoopMerge":
            loops += 1
        elif op == "OpSelectionMerge":
            branches += 1
        elif op in ONE:
            cost = n
        elif op == "OpFDiv":
            cost = 2 * n
        elif op == "OpDot":
            cost = 5
        elif op in ("OpMatrixTimesVector", "OpVectorTimesMatrix"):
            cost = 7 * n
        elif op == "OpExtInst":
            f = rest.split()[1]
            cost = {"Normalize": 7, "Length": 7, "Distance": 9, "Cross": 9, "Reflect": 9}.get(f) or EXT.get(f, 1) * n
        if out in half:
            soft += cost
        else:
            full += cost
    return reads, full, soft, branches, loops


def cost(sh, p, stage, entry):
    known = {k for s in p.keyword_sets for k in s if k}
    kw = [k for k in ("_MAIN_LIGHT_SHADOWS", "STEREO_MULTIVIEW_ON") if k in known or k.startswith("STEREO")]
    with tempfile.TemporaryDirectory() as d:
        src, spv = Path(d) / "a.hlsl", Path(d) / "a.spv"
        src.write_text(p.source.replace("#include_with_pragmas", "#include"))
        code, o, e = cc._run([cc.SDK / "bin/dxc", "-spirv", "-O3", "-fvk-use-gl-layout", "-fspv-target-env=vulkan1.1", "-HV", "2018", "-T", {"VERTEX": "vs_6_0", "FRAGMENT": "ps_6_0"}[stage], "-E", entry,
                              "-Wno-unknown-pragmas", "-Wno-parentheses-equality", *cc._defines("quest", kw, stage), "-I", Path(sh.path).parent, "-I", cc.include_root(), src, "-Fo", spv])
        if code:
            raise SystemExit(sh.name + ": " + (o + e)[:600])
        cc._run([cc.SDK / "bin/spirv-opt", "-O", "--loop-unroll", "-O", spv, "-o", spv])
        return count(cc._run([cc.SDK / "bin/spirv-dis", "--raw-id", spv])[1])


def main():
    a = argparse.ArgumentParser()
    a.add_argument("--only", default="")
    a.add_argument("--vertex", action="store_true")
    a = a.parse_args()
    lib = cc.Library()
    todo = [(sh, sh.passes[0]) for sh in lib.shaders.values() if a.only.lower() in sh.name.lower()]
    stage = "VERTEX" if a.vertex else "FRAGMENT"
    with cf.ThreadPoolExecutor(3) as ex:
        got = list(ex.map(lambda t: (t[0].name, t[1].name, *cost(t[0], t[1], stage, t[1].vertex if a.vertex else t[1].fragment)), todo))
    print(f"{'shader':<16}{'reads':>6}{'full':>7}{'half':>7}{'worth':>7}{'ifs':>5}{'loops':>6}   (worth: full + half / 2, in single numbers)")
    for n, p, r, f, h, b, l in sorted(got, key=lambda g: -(g[3] + g[4] / 2)):
        print(f"{n.replace('Chum/', ''):<16}{r:>6}{f:>7}{h:>7}{f + h // 2:>7}{b:>5}{l:>6}")


if __name__ == "__main__":
    main()
