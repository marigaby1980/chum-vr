"""
HLSL -> SPIR-V (dxc) -> GLSL 4.50 (spirv-cross), against the unmodified URP shader library that ships with Unity.
Results are cached by content, so only what changed is compiled again.
"""
import concurrent.futures as cf
import hashlib
import json
import os
import re
import subprocess
from pathlib import Path

from . import shaderlab

# CHUM_ROOT draws another copy of the project, for trying things out while others are half way through an edit in this one.
ROOT = Path(os.environ.get("CHUM_ROOT") or Path(__file__).resolve().parents[3])
SHADERS = ROOT / "Assets/Chum/Rendering/Shaders"
BUILTIN = Path(os.environ.get("UNITY_DATA", "/opt/unity/Editor/Data")) / "Resources/PackageManager/BuiltInPackages"
SDK = Path("/opt/vulkansdk")
CACHE = Path(os.environ.get("CHUM_PREVIEW_CACHE", "/tmp/chum-preview-cache"))
ENV = dict(os.environ, LD_LIBRARY_PATH=str(SDK / "lib"))

# What Unity defines for each build. Desktop: PC VR on D3D11. Quest: Vulkan, mobile.
TIERS = {
    "desktop": ["SHADER_API_D3D11", "SHADER_API_DESKTOP"],
    "quest": ["SHADER_API_VULKAN", "SHADER_API_MOBILE", "UNITY_NO_DXT5nm", "UNITY_FRAMEBUFFER_FETCH_AVAILABLE"],
}
COMMON = [
    "SHADER_TARGET=45", "UNITY_VERSION=60003031",
    # Unity's own preprocessor expands macro arguments next to ##, dxc follows the C standard and does not. This names the
    # one place in UnityInstancing.hlsl where it matters.
    "UNITY_BUILTINS_WITH_WORLDTOOBJECTARRAYArray=unity_Builtins0Array",
    # The library declares instance arrays two long and Unity stretches them at run time; here they get their full size.
    "UNITY_FORCE_MAX_INSTANCE_COUNT=500",
]


class ShaderError(Exception):
    pass


def include_root():
    """A folder that looks like a Unity project to the compiler: Packages/... and Assets/..."""
    inc = CACHE / "include"
    (inc / "Packages").mkdir(parents=True, exist_ok=True)
    for p in ("core", "universal", "universal-config"):
        link = inc / "Packages" / f"com.unity.render-pipelines.{p}"
        if not link.is_symlink():
            try:
                link.symlink_to(BUILTIN / link.name)
            except FileExistsError:
                pass
    a = inc / "Assets"
    if not a.is_symlink():
        try:
            a.symlink_to(ROOT / "Assets")
        except FileExistsError:
            pass
    return inc


def _run(cmd, stdin=None):
    p = subprocess.run([str(c) for c in cmd], capture_output=True, text=True, env=ENV, input=stdin)
    return p.returncode, p.stdout, p.stderr


def _includes_digest(folder):
    h = hashlib.sha256()
    for f in sorted(Path(folder).rglob("*.hlsl")):
        h.update(f.name.encode())
        h.update(f.read_bytes())
    return h.hexdigest()


def _defines(tier, keywords, stage):
    d = COMMON + TIERS[tier] + [f"SHADER_STAGE_{stage}"] + [f"{k}=1" for k in keywords if k]
    out = []
    for x in d:
        out += ["-D", x]
    return out


def compile_stage(source, folder, entry, stage, tier, keywords, digest, want_glsl=True):
    """Returns (glsl, reflection dict). stage is VERTEX or FRAGMENT."""
    # #include_with_pragmas is Unity's; for a compiler it is a plain include.
    source = source.replace("#include_with_pragmas", "#include")
    key = hashlib.sha256("|".join(["v9", source, digest, entry, stage, tier, ",".join(sorted(keywords)), str(want_glsl)]).encode()).hexdigest()[:32]
    out = CACHE / "spirv" / key[:2] / key
    ok, bad = Path(str(out) + ".json"), Path(str(out) + ".err")
    if ok.exists():
        j = json.loads(ok.read_text())
        return j["glsl"], j["reflect"]
    if bad.exists():
        raise ShaderError(bad.read_text())
    out.parent.mkdir(parents=True, exist_ok=True)
    src = Path(f"{out}.{os.getpid()}.hlsl")
    spv = Path(f"{out}.{os.getpid()}.spv")
    src.write_text(source)
    try:
        profile = {"VERTEX": "vs_6_0", "FRAGMENT": "ps_6_0"}[stage]
        code, o, e = _run([SDK / "bin/dxc", "-spirv", "-fvk-use-gl-layout", "-fvk-use-dx-position-w", "-fspv-target-env=vulkan1.1",
                           "-HV", "2018", "-T", profile, "-E", entry, "-Wno-unknown-pragmas", "-Wno-parentheses-equality", *_defines(tier, keywords, stage),
                           "-I", folder, "-I", include_root(), src, "-Fo", spv])
        if code:
            msg = (o + e).replace(str(src), "<pass>").replace(str(include_root()) + "/", "")
            msg = "\n".join(l for l in msg.splitlines() if "unknown pragma" not in l)
            bad.write_text(msg)
            raise ShaderError(msg)
        glsl = ""
        if want_glsl:
            code, glsl, e = _run([SDK / "bin/spirv-cross", spv, "--version", "450", "--no-es", "--relax-nan-checks"])
            if code:
                raise ShaderError("spirv-cross: " + e)
        code, refl, e = _run([SDK / "bin/spirv-cross", spv, "--reflect"])
        if code:
            raise ShaderError("spirv-cross --reflect: " + e)
        # Vertex and fragment stages number their bindings independently; GL wants to hear about them from us instead.
        glsl = re.sub(r"layout\(binding = \d+, std140\)", "layout(std140)", glsl)
        glsl = re.sub(r"layout\(binding = \d+\) uniform", "uniform", glsl)
        j = {"glsl": glsl, "reflect": json.loads(refl)}
        tmp = Path(f"{ok}.{os.getpid()}")
        tmp.write_text(json.dumps(j))
        tmp.rename(ok)
        return j["glsl"], j["reflect"]
    finally:
        for f in (src, spv):
            if f.exists():
                f.unlink()


class Library:
    """All shaders of the game, by name."""

    def __init__(self, folders=None):
        self.shaders, self.digest = {}, {}
        for folder in folders or [SHADERS]:
            for f in sorted(Path(folder).glob("*.shader")):
                s = shaderlab.parse(f.read_text(encoding="utf-8-sig"), str(f))
                self.shaders[s.name] = s

    def add(self, path):
        s = shaderlab.parse(Path(path).read_text(encoding="utf-8-sig"), str(path))
        self.shaders[s.name] = s
        return s

    def folder_digest(self, shader):
        d = str(Path(shader.path).parent)
        if d not in self.digest:
            self.digest[d] = _includes_digest(d) if d.startswith(str(ROOT)) else "unity"
        return self.digest[d]

    def build(self, shader, p, tier, keywords):
        known = {k for s in p.keyword_sets for k in s if k}
        kw = sorted(k for k in keywords if k in known)
        folder = Path(shader.path).parent
        dig = self.folder_digest(shader)
        with cf.ThreadPoolExecutor(2) as ex:
            v = ex.submit(compile_stage, p.source, folder, p.vertex, "VERTEX", tier, kw, dig)
            f = ex.submit(compile_stage, p.source, folder, p.fragment, "FRAGMENT", tier, kw, dig)
            try:
                return v.result(), f.result()
            except ShaderError as e:
                raise ShaderError(f"{shader.name} / {p.name} [{tier}] {' '.join(kw)}\n{e}") from None
