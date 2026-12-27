#!/usr/bin/env python3
"""Type-check a Unity project against the real Unity assemblies without running the Editor.

Mirrors what Unity's script pipeline does: resolves Packages/manifest.json (built-in packages come
from the Editor install, the rest from packages.unity.com), reads every .asmdef/.asmref, applies
platform filters, define constraints and version defines, then compiles each assembly in dependency
order with the Roslyn compiler that ships inside Unity.

  unity_check.py [--config editor|android|windows|all] [--only Chum] [--project DIR]

Package assemblies are cached, so a normal project check takes a few seconds. Exit code 1 on errors.
"""
import argparse, concurrent.futures as cf, hashlib, json, os, re, subprocess, sys, tarfile, time, urllib.request
from pathlib import Path

UNITY = Path(os.environ.get("UNITY_DATA", "/opt/unity/Editor/Data"))
CACHE = Path(os.environ.get("UNITY_CHECK_CACHE", "/opt/unity-cache"))
UVER = (6000, 3, 31)
BUILTIN = UNITY / "Resources/PackageManager/BuiltInPackages"
CSC = UNITY / "DotNetSdkRoslyn/csc.dll"
DOTNET = UNITY / "NetCoreRuntime/dotnet"
if not DOTNET.exists():
    DOTNET = Path("dotnet")

def log(*a): print(*a, flush=True)

# ---------------------------------------------------------------- packages
def vkey(v):
    core = re.split(r"[-+]", v)[0]
    return [int(x) for x in re.findall(r"\d+", core)][:4]

def registry_fetch(name, ver):
    dst = CACHE / "packages" / f"{name}@{ver}"
    if (dst / "package.json").exists(): return dst
    meta = json.load(urllib.request.urlopen(f"https://packages.unity.com/{name}", timeout=60))
    if ver not in meta["versions"]:
        cand = sorted((v for v in meta["versions"] if vkey(v) >= vkey(ver) and "-" not in v), key=vkey)
        if not cand: raise SystemExit(f"package {name}@{ver} not found in registry")
        log(f"  note: {name}@{ver} missing in registry, using {cand[0]}"); ver = cand[0]
        dst = CACHE / "packages" / f"{name}@{ver}"
        if (dst / "package.json").exists(): return dst
    url = meta["versions"][ver]["dist"]["tarball"]
    tmp = dst.with_suffix(".tgz"); tmp.parent.mkdir(parents=True, exist_ok=True)
    urllib.request.urlretrieve(url, tmp)
    part = Path(str(dst) + ".part"); part.mkdir(exist_ok=True)
    with tarfile.open(tmp) as t:
        for m in t.getmembers():
            rel = m.name.split("/", 1)
            if len(rel) < 2 or ".." in rel[1].split("/") or not (m.isfile() or m.isdir()): continue
            m.name = rel[1]; t.extract(m, part, filter="data")
    if dst.exists():
        import shutil; shutil.rmtree(part)
    else: part.rename(dst)
    tmp.unlink(); return dst

def resolve(project):
    want = json.load(open(project / "Packages/manifest.json"))["dependencies"]
    chosen, queue = {}, list(want.items())
    while queue:
        name, ver = queue.pop(0)
        if name.startswith("com.unity.modules."): continue
        if ver.startswith("file:"):
            path = (project / "Packages" / ver[5:]).resolve(); v = "0"
        elif (BUILTIN / name / "package.json").exists():
            path = BUILTIN / name; v = json.load(open(path / "package.json"))["version"]
        else:
            if name in chosen and vkey(chosen[name][0]) >= vkey(ver): continue
            path = registry_fetch(name, ver); v = json.load(open(path / "package.json"))["version"]
        if name in chosen and vkey(chosen[name][0]) >= vkey(v): continue
        chosen[name] = (v, path)
        queue += list(json.load(open(path / "package.json")).get("dependencies", {}).items())
    for emb in (project / "Packages").glob("*/package.json"):
        m = json.load(open(emb)); chosen[m["name"]] = (m["version"], emb.parent)
    return chosen

# ---------------------------------------------------------------- defines
def base_defines(cfg):
    d = []
    for maj, mins in ((5, range(3, 7)), (2017, range(1, 5)), (2018, range(1, 5)), (2019, range(1, 5)), (2020, range(1, 4)),
                      (2021, range(1, 4)), (2022, range(1, 4)), (2023, range(1, 4))):
        d += [f"UNITY_{maj}_{m}_OR_NEWER" for m in mins]
    d += [f"UNITY_{UVER[0]}_{m}_OR_NEWER" for m in range(0, UVER[1] + 1)]
    d += [f"UNITY_{UVER[0]}", f"UNITY_{UVER[0]}_{UVER[1]}", f"UNITY_{UVER[0]}_{UVER[1]}_{UVER[2]}"]
    d += ["CSHARP_7_OR_LATER", "CSHARP_7_3_OR_NEWER", "NET_STANDARD_2_1", "NET_STANDARD", "NETSTANDARD", "NETSTANDARD2_1",
          "ENABLE_INPUT_SYSTEM", "ENABLE_AUDIO", "ENABLE_PHYSICS", "ENABLE_VR", "ENABLE_XR_MODULE", "ENABLE_MICROPHONE",
          "ENABLE_UNITYWEBREQUEST", "ENABLE_IMAGECONVERSION", "ENABLE_JSONUTILITY", "ENABLE_UNITY_COLLECTIONS_CHECKS",
          "ENABLE_PROFILER", "ENABLE_CUSTOM_RENDER_TEXTURE", "TEXTCORE_1_0_OR_NEWER", "TEXTCORE_FONT_ENGINE_1_5_OR_NEWER",
          "TEXTCORE_TEXT_ENGINE_1_5_OR_NEWER", "RENDER_SOFTWARE_CURSOR", "UNITY_ASSERTIONS", "TRACE", "PLATFORM_SUPPORTS_MONO",
          "ENABLE_BURST_AOT", "INCLUDE_DYNAMIC_GI", "ENABLE_VIDEO", "ENABLE_SPRITES", "ENABLE_TERRAIN", "ENABLE_LEGACY_INPUT_MANAGER"]
    if cfg == "editor":
        d += ["UNITY_EDITOR", "UNITY_EDITOR_64", "UNITY_EDITOR_WIN", "UNITY_STANDALONE", "UNITY_STANDALONE_WIN", "UNITY_64",
              "ENABLE_MONO", "DEBUG", "UNITY_INCLUDE_TESTS", "PLATFORM_STANDALONE", "PLATFORM_STANDALONE_WIN", "DEVELOPMENT_BUILD"]
    elif cfg == "android":
        d += ["UNITY_ANDROID", "UNITY_ANDROID_API", "ENABLE_IL2CPP", "PLATFORM_ANDROID", "UNITY_64"]
    elif cfg == "windows":
        d += ["UNITY_STANDALONE", "UNITY_STANDALONE_WIN", "UNITY_64", "ENABLE_MONO", "PLATFORM_STANDALONE", "PLATFORM_STANDALONE_WIN"]
    return d

PLATFORM = {"editor": "Editor", "android": "Android", "windows": "WindowsStandalone64"}

def in_range(ver, expr):
    v, expr = vkey(ver) + [0] * 4, expr.strip()
    if not expr: return True
    pad = lambda s: (vkey(s) + [0] * 4)[:4]
    v = v[:4]
    m = re.fullmatch(r"([\[\(])\s*([^,\]\)]*)\s*(?:,\s*([^\]\)]*))?\s*([\]\)])", expr)
    if not m: return v >= pad(expr)
    lo_i, lo, hi, hi_i = m.group(1) == "[", m.group(2), m.group(3), m.group(4) == "]"
    if hi is None and "," not in expr: return v == pad(lo)
    ok = True
    if lo: ok &= (v >= pad(lo)) if lo_i else (v > pad(lo))
    if hi: ok &= (v <= pad(hi)) if hi_i else (v < pad(hi))
    return ok

def constraint_ok(c, defs):
    return any((t.strip()[1:].strip() not in defs) if t.strip().startswith("!") else (t.strip() in defs) for t in c.split("||"))

# ---------------------------------------------------------------- assemblies
SKIP = re.compile(r"(^|/)(\.[^/]*|[^/]*~)(/|$)")
class Asm: pass

def meta_guid(p):
    try:
        for line in open(str(p) + ".meta", errors="ignore"):
            if line.startswith("guid:"): return line.split()[1]
    except OSError: pass
    return None

def scan(root, is_project, pkgs):
    """Collect assemblies with their sources below one package root (or the Assets folder)."""
    asms, refs, dirs, dlls = {}, {}, {}, []
    all_cs = []
    for dp, dn, fn in os.walk(root):
        rel = os.path.relpath(dp, root).replace(os.sep, "/")
        dn[:] = sorted(x for x in dn if not x.startswith(".") and not x.endswith("~"))
        for f in sorted(fn):
            full = os.path.join(dp, f)
            if f.endswith(".cs"): all_cs.append(full)
            elif f.endswith(".asmdef"):
                j = json.loads(open(full, encoding="utf-8-sig").read())
                a = Asm(); a.name = j["name"]; a.j = j; a.path = full; a.dir = dp; a.src = []; a.guid = meta_guid(full); a.project = is_project
                asms[a.name] = a; dirs[dp] = a
            elif f.endswith(".asmref"):
                refs[dp] = json.loads(open(full, encoding="utf-8-sig").read())["reference"]
            elif f.endswith(".dll"): dlls.append(full)
    return asms, refs, dirs, all_cs, dlls

def dll_ok(path, cfg):
    """Cheap PluginImporter check: managed, auto-referenced and enabled for this platform."""
    try:
        head = open(path, "rb").read()
        if b"BSJB" not in head: return None
    except OSError: return None
    m = Path(path + ".meta"); txt = m.read_text(errors="ignore") if m.exists() else ""
    explicit = bool(re.search(r"isExplicitlyReferenced:\s*1", txt))
    if re.search(r"labels:\s*\n\s*-\s*RoslynAnalyzer", txt): return None
    anyp = re.search(r"Any:\s*\n(?:\s*:?.*\n)?.*?enabled:\s*(\d)", txt)
    ed = re.search(r"Editor:\s*Editor\s*\n\s*second:\s*\n\s*enabled:\s*(\d)", txt) or re.search(r"\n\s+Editor:\s*\n\s*enabled:\s*(\d)", txt)
    if cfg != "editor" and anyp and anyp.group(1) == "0" and ed and ed.group(1) == "1": return None
    return "explicit" if explicit else "auto"

def build_graph(project, cfg):
    pkgs = resolve(project); defs = base_defines(cfg)
    asms, asmrefs, loose, dlls = {}, [], [], {}
    roots = [(p, False, n) for n, (v, p) in pkgs.items()] + [(project / "Assets", True, "Assets")]
    for root, isproj, _ in roots:
        a, r, dirs, cs, dl = scan(root, isproj, pkgs)
        asms.update(a); rootdirs = dict(dirs)
        for f in dl:
            k = dll_ok(f, cfg)
            if k: dlls[os.path.basename(f)] = (f, k)
        for f in cs:
            d = os.path.dirname(f); owner = None
            while True:
                if d in rootdirs: owner = rootdirs[d]; break
                if d in r: owner = ("ref", r[d]); break
                if os.path.samefile(d, root) if os.path.exists(d) else True: break
                d = os.path.dirname(d)
            if isinstance(owner, tuple): asmrefs.append((owner[1], f))
            elif owner is not None: owner.src.append(f)
            elif isproj: loose.append(f)
    byguid = {a.guid: a for a in asms.values() if a.guid}
    def lookup(ref):
        return byguid.get(ref[5:].lower()) if ref.upper().startswith("GUID:") else asms.get(ref)
    for ref, f in asmrefs:
        t = lookup(ref)
        if t: t.src.append(f)
    plat, active = PLATFORM[cfg], {}
    for a in asms.values():
        j = a.j; inc, exc = j.get("includePlatforms") or [], j.get("excludePlatforms") or []
        if inc and plat not in inc: continue
        if plat in exc: continue
        a.editor_only = inc == ["Editor"]
        a.defines = list(defs)
        for vd in j.get("versionDefines") or []:
            n = vd["name"]
            ver = "6000.3.31" if n == "Unity" else ("1.0.0" if n.startswith("com.unity.modules.") else pkgs[n][0] if n in pkgs else None)
            if ver and in_range(ver, vd.get("expression", "")): a.defines.append(vd["define"])
        if not all(constraint_ok(c, set(a.defines)) for c in j.get("defineConstraints") or []): continue
        if not a.src: continue
        active[a.name] = a
    for a in active.values():
        a.refs = [t.name for t in (lookup(r) for r in a.j.get("references") or []) if t and t.name in active and t is not a]
        a.missing = [r for r in a.j.get("references") or [] if a.project and not lookup(r)]
    # Unity adds uGUI to every assembly that uses the engine, whether or not the asmdef lists it.
    def closure(n):
        seen, st = set(), [n]
        while st:
            x = st.pop()
            if x in seen or x not in active: continue
            seen.add(x); st += active[x].refs
        return seen
    for ui, editor_only in (("UnityEngine.UI", False), ("UnityEditor.UI", True)):
        if ui not in active: continue
        below = closure(ui)
        for a in active.values():
            if a.name in below or ui in a.refs or a.j.get("noEngineReferences") or (editor_only and cfg != "editor"): continue
            a.refs.append(ui)
    if loose:
        rt = [f for f in loose if "/Editor/" not in f]; ed = [f for f in loose if "/Editor/" in f]
        auto = [a.name for a in active.values() if a.j.get("autoReferenced", True)]
        for nm, src, eo in (("Assembly-CSharp", rt, False), ("Assembly-CSharp-Editor", ed, True)):
            if not src or (eo and cfg != "editor"): continue
            a = Asm(); a.name, a.j, a.src, a.project, a.editor_only, a.defines, a.missing = nm, {}, src, True, eo, defs, []
            a.refs = [x for x in auto if eo or not active[x].editor_only] + (["Assembly-CSharp"] if eo and rt else [])
            active[nm] = a
    return pkgs, active, dlls

# ---------------------------------------------------------------- compile
def engine_refs(cfg, editor_only, no_engine):
    ns = UNITY / "NetStandard"
    if editor_only:
        api = UNITY / "UnityReferenceAssemblies/unity-4.8-api"
        r = [p for p in api.glob("*.dll")] + [p for p in (api / "Facades").glob("*.dll")]
    else:
        r = [ns / "ref/2.1.0/netstandard.dll"] + list((ns / "compat/2.1.0/shims/netfx").glob("*.dll")) \
            + list((ns / "compat/2.1.0/shims/netstandard").glob("*.dll")) + list((ns / "Extensions/2.0.0").glob("*.dll"))
    if not no_engine:
        for p in (UNITY / "Managed/UnityEngine").glob("*.dll"):
            if p.name.startswith("Unity.Cecil"): continue
            if p.name.startswith("UnityEditor") and cfg != "editor": continue
            r.append(p)
    if cfg == "editor" and editor_only:
        r += [p for p in (UNITY / "Managed").glob("*.dll") if p.name in ("UnityEditor.Graphs.dll", "Unity.CompilationPipeline.Common.dll")]
    return [str(p) for p in r]

def compile_asm(a, active, dlls, cfg, outdir):
    out = outdir / f"{a.name}.dll"; j = a.j
    closure, stack = [], list(a.refs)
    while stack:
        n = stack.pop()
        if n in closure or n not in active: continue
        closure.append(n); stack += active[n].refs
    refdlls = [outdir / f"{n}.dll" for n in a.refs]
    failed = [n for n in a.refs if getattr(active[n], "failed", False)]
    if failed: return a, None, f"skipped (dependency failed: {', '.join(failed)})", 0
    if j.get("overrideReferences"):
        pre = [dlls[n][0] for n in j.get("precompiledReferences") or [] if n in dlls]
    else: pre = [p for p, k in dlls.values() if k == "auto"]
    refs = engine_refs(cfg, a.editor_only, j.get("noEngineReferences", False)) + [str(r) for r in refdlls] + pre
    # Unity hands this assembly only to code generators; elsewhere its namespace hides the class CompilationPipeline
    if not a.name.endswith("CodeGen"): refs = [r for r in refs if not r.endswith("Unity.CompilationPipeline.Common.dll")]
    h = hashlib.sha256()
    h.update(cfg.encode()); h.update(" ".join(sorted(a.defines)).encode())
    for s in a.src:
        st = os.stat(s); h.update(f"{s}{st.st_size}{st.st_mtime_ns}".encode())
    for r in refdlls: h.update((Path(str(r) + ".hash").read_text() if Path(str(r) + ".hash").exists() else "?").encode())
    for r in pre: h.update(r.encode())
    digest, hf = h.hexdigest(), Path(str(out) + ".hash")
    if out.exists() and hf.exists() and hf.read_text() == digest: return a, True, "", 0
    rsp = outdir / f"{a.name}.rsp"
    nowarn = "0169,0649,0282,1701,1702" + ("" if a.project else ",0618,0612,0414,0219,0168,0067,0108,0114,0672,1591,0436,0809,0661,0660")
    lines = ["-nologo", "-target:library", "-langversion:9.0", "-nostdlib+", "-noconfig", "-debug-", "-optimize+", "-deterministic+",
             "-utf8output", f"-nowarn:{nowarn}", f'-out:"{out}"', "-define:" + ";".join(a.defines)]
    if j.get("allowUnsafeCode"): lines.append("-unsafe+")
    seen = set()
    for r in refs:
        b = os.path.basename(r)
        if b in seen: continue
        seen.add(b); lines.append(f'-r:"{r}"')
    lines += [f'"{s}"' for s in a.src]
    rsp.write_text("\n".join(lines)); t = time.time()
    env = dict(os.environ, DOTNET_gcServer="0", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    p = subprocess.run([str(DOTNET), str(CSC), f"@{rsp}"], capture_output=True, text=True, env=env)
    ok = p.returncode == 0
    if ok: hf.write_text(digest)
    elif hf.exists(): hf.unlink()
    return a, ok, p.stdout + p.stderr, time.time() - t

def check(project, cfg, only, jobs, verbose):
    t0 = time.time(); pkgs, active, dlls = build_graph(project, cfg)
    proj = [a for a in active.values() if a.project]
    need, stack = set(), [a.name for a in proj if not only or a.name.startswith(only)]
    while stack:
        n = stack.pop()
        if n in need or n not in active: continue
        need.add(n); stack += active[n].refs
    key = hashlib.sha256(str(project).encode()).hexdigest()[:8]
    outdir = CACHE / "build" / f"{key}-{cfg}"; outdir.mkdir(parents=True, exist_ok=True)
    done, results, running = set(), {}, {}
    errors = warnings = compiled = 0
    with cf.ThreadPoolExecutor(jobs) as ex:
        pend = set(need)
        while pend or running:
            for n in sorted(pend):
                if all(r in done or r not in need for r in active[n].refs):
                    running[ex.submit(compile_asm, active[n], active, dlls, cfg, outdir)] = n; pend.discard(n)
            if not running:
                log("  dependency cycle between:", ", ".join(sorted(pend))); errors += 1; break
            fin, _ = cf.wait(running, return_when=cf.FIRST_COMPLETED)
            for f in fin:
                n = running.pop(f); a, ok, outp, dt = f.result(); done.add(n)
                a.failed = not ok
                if dt: compiled += 1
                for ln in outp.splitlines():
                    ln = ln.replace(str(project) + "/", "")
                    if ": error " in ln or ln.startswith("error"):
                        errors += 1; log("  " + ln)
                    elif ": warning " in ln and a.project:
                        warnings += 1
                        if verbose: log("  " + ln)
                    elif ok is None: log(f"  {n}: {ln}")
                if a.missing: log(f"  {n}: unresolved asmdef references {a.missing}"); errors += 1
    names = sorted(a.name for a in proj if a.name in need)
    log(f"[{cfg}] {'FAIL' if errors else 'OK'}: {len(names)} project assemblies ({', '.join(names)}), {len(need) - len(names)} package assemblies, "
        f"{compiled} compiled, {errors} errors, {warnings} warnings, {time.time() - t0:.1f}s")
    return errors

if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--project", default=str(Path(__file__).resolve().parents[2]))
    ap.add_argument("--config", default="editor"); ap.add_argument("--only", default="")
    ap.add_argument("-j", type=int, default=3); ap.add_argument("-v", action="store_true", help="also print warnings")
    o = ap.parse_args(); bad = 0
    for c in (["editor", "android", "windows"] if o.config == "all" else [o.config]):
        bad += check(Path(o.project).resolve(), c, o.only, o.j, o.v)
    sys.exit(1 if bad else 0)
