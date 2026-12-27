#!/usr/bin/env python3
"""
Compiles our shaders with DXC the way Unity would, for PC (D3D11 defines, single-pass instanced) and Quest (Vulkan, multiview).
  check_shaders.py            every keyword combination that the game can ask for
  check_shaders.py --quick    one PC and one Quest variant per pass
  check_shaders.py --only Ocean
Also checks what the SRP Batcher and stereo need. Exit code 1 if anything is wrong.
"""
import argparse
import concurrent.futures as cf
import itertools
import re
import sys
import time

from chumgl import compile as cc


def combos(p, tier, quick):
    """Keyword sets that make sense on this tier."""
    out = []
    for pick in itertools.product(*p.keyword_sets):
        kw = {k for k in pick if k}
        if ("CHUM_DESKTOP" in kw) != (tier == "desktop") and any("CHUM_DESKTOP" in s for s in p.keyword_sets):
            continue
        if tier == "quest" and kw & {"_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT"}:
            continue
        if "_SHADOWS_SOFT" in kw and not kw & {"_MAIN_LIGHT_SHADOWS", "_MAIN_LIGHT_SHADOWS_CASCADE"}:
            continue
        out.append(sorted(kw))
    if quick:
        out = [max(out, key=len)]
    stereo = "STEREO_INSTANCING_ON" if tier == "desktop" else "STEREO_MULTIVIEW_ON"
    # Unity adds the stereo keywords by itself when XR is on; flat rendering must keep working too.
    return [(k, s) for k in out for s in ([[stereo]] if quick else [[], [stereo]])]


# DXC takes these as names, but Unity compiles for Direct3D 11, Vulkan and GLES with FXC, which does not.
RESERVED = ("pass technique technique10 technique11 point line triangle lineadj triangleadj sample compile stateblock stateblock_state asm asm_fragment "
            "texture sampler shared export precise snorm unorm interface class namespace template typedef string vector matrix pixelshader vertexshader").split()


def reserved_words(text):
    code = re.sub(r"//[^\n]*|/\*.*?\*/|^\s*#[^\n]*", "", text, flags=re.S | re.M)
    return [f"uses the word '{w}', which Unity's shader compiler keeps for itself" for w in RESERVED if re.search(r"(?<![\w.])" + w + r"(?!\w)", code)]


def source_rules(sh, p):
    text = p.source
    folder = cc.SHADERS
    seen = set()

    def expand(t):
        for m in re.finditer(r'#include\s+"([^"/]+\.hlsl)"', t):
            if m.group(1) not in seen and (folder / m.group(1)).exists():
                seen.add(m.group(1))
                sub = (folder / m.group(1)).read_text()
                text_parts.append(sub)
                expand(sub)
    text_parts = [text]
    expand(text)
    full = "\n".join(text_parts)
    bad = reserved_words(full)
    if p.name != "Clouds":
        if "UNITY_VERTEX_OUTPUT_STEREO" not in full or "UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO" not in full:
            bad.append("does not pass the eye index on (UNITY_VERTEX_OUTPUT_STEREO)")
        if "UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX" not in full:
            bad.append("fragment does not set up the eye index")
    m = re.search(r"CBUFFER_START\(UnityPerMaterial\)(.*?)CBUFFER_END", full, re.S)
    inside = set(re.findall(r"\b(_\w+)\s*[,;\[]", re.sub(r"//[^\n]*", "", m.group(1)))) if m else set()
    for name, (kind, default) in sh.properties.items():
        if not isinstance(default, str) and name not in inside:
            bad.append(f"property {name} is not in UnityPerMaterial: the SRP Batcher will not take this shader")
    for name in inside:
        if name not in sh.properties and not name.endswith("_ST"):
            bad.append(f"{name} is in UnityPerMaterial but not a property: the SRP Batcher will not take this shader")
    return bad


def main():
    a = argparse.ArgumentParser()
    a.add_argument("--quick", action="store_true")
    a.add_argument("--only", default="")
    a.add_argument("--jobs", type=int, default=4)
    a = a.parse_args()
    lib, jobs, wrong = cc.Library(), [], []
    for sh in lib.shaders.values():
        if a.only.lower() not in sh.name.lower():
            continue
        for p in sh.passes:
            wrong += [f"{sh.name}/{p.name}: {b}" for b in source_rules(sh, p)]
            for tier in ("desktop", "quest"):
                for kw, stereo in combos(p, tier, a.quick):
                    for stage, entry in (("VERTEX", p.vertex), ("FRAGMENT", p.fragment)):
                        jobs.append((sh, p, tier, kw + stereo, stage, entry))
    t, done, failed = time.time(), 0, {}
    folder = cc.SHADERS

    def run(j):
        sh, p, tier, kw, stage, entry = j
        try:
            cc.compile_stage(p.source, folder, entry, stage, tier, kw, lib.folder_digest(sh), want_glsl=False)
        except cc.ShaderError as e:
            return j, str(e)
        return j, None
    with cf.ThreadPoolExecutor(a.jobs) as ex:
        for j, err in ex.map(run, jobs):
            done += 1
            if err:
                key = "\n".join(l.replace(str(cc.SHADERS) + "/", "") for l in err.splitlines() if "error" in l)[:900]
                failed.setdefault(key, []).append(f"{j[0].name}/{j[1].name} {j[4]} {j[2]} {' '.join(j[3])}")
    for msg, where in failed.items():
        print(f"FAILED in {len(where)} programs, first: {where[0]}\n{msg}")
    for w in sorted(set(wrong)):
        print("RULE  ", w)
    print(f"{done - sum(map(len, failed.values()))} of {done} programs compile, {len(lib.shaders)} shaders, {time.time() - t:.0f} s")
    sys.exit(1 if failed or wrong else 0)


if __name__ == "__main__":
    main()
