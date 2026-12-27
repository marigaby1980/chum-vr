"""Draws one dumped scene the way URP 17 draws a camera: shadow cascades, opaques, copies, transparents, post."""
import hashlib
import json
import math
import time
from pathlib import Path

import moderngl
import numpy as np
from PIL import Image

from . import compile as cc
from . import gl as g

Image.MAX_IMAGE_PIXELS = None
HERE = Path(__file__).resolve().parents[1]


def mat(rows):
    return np.array(rows, "f8")


def mem(m):
    """A column-vector matrix in the byte order Unity uploads: column after column."""
    return np.asarray(m, "f4").T.reshape(-1)


def quat_matrix(q):
    x, y, z, w = q
    return mat([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def view_matrix(pos, rot3):
    """Unity's view space is right-handed: the camera looks along -Z."""
    m = np.eye(4)
    m[:3, :3] = rot3.T
    m[:3, 3] = -rot3.T @ np.asarray(pos, "f8")
    return np.diag([1, 1, -1, 1.0]) @ m


def perspective(fov, aspect, n, f):
    t = 1 / math.tan(math.radians(fov) / 2)
    return mat([[t / aspect, 0, 0, 0], [0, t, 0, 0], [0, 0, n / (f - n), f * n / (f - n)], [0, 0, -1, 0]])   # reversed Z, 0..1


def ortho(r, depth):
    return mat([[1 / r, 0, 0, 0], [0, 1 / r, 0, 0], [0, 0, 1 / depth, 1], [0, 0, 0, 1]])   # view z runs 0..-depth, reversed to 1..0


class Scene:
    def __init__(self, folder):
        folder = Path(folder)
        self.j = json.loads((folder / "scene.json").read_text())
        self.bin = np.memmap(folder / "scene.bin", dtype="u1", mode="r") if (folder / "scene.bin").stat().st_size else np.zeros(0, "u1")

    def array(self, off, count, dtype):
        n = count * np.dtype(dtype).itemsize
        return np.frombuffer(self.bin[off:off + n].tobytes(), dtype)


class Renderer:
    def __init__(self, tier="desktop", samples=4, verbose=False):
        self.dev, self.lib, self.tier, self.samples, self.verbose = g.Device(), cc.Library(), tier, samples, verbose
        self.final = self.lib.add(HERE / "shaders/PreviewFinal.shader")
        self.bloom = self.lib.add(cc.BUILTIN / "com.unity.render-pipelines.universal/Shaders/PostProcessing/Bloom.shader")
        self.images = {}
        self.timing = []

    # ------------------------------------------------------------ inputs
    def load_image(self, path, srgb, repeat=True, aniso=8, mips=True):
        key = (path, srgb, repeat)
        if key not in self.images:
            im = Image.open(cc.ROOT / path)
            if im.mode not in ("RGB", "RGBA", "L"):
                im = im.convert("RGBA")
            a = np.asarray(im)[::-1]
            if a.ndim == 2:
                a = a[..., None]
            self.images[key] = self.dev.texture(a, srgb=srgb, repeat=repeat, aniso=aniso, mips=mips)
        return self.images[key]

    def load_textures(self, scene):
        out = {}
        for name, t in scene.j.get("textures", {}).items():
            srgb, repeat = t.get("srgb", False), t.get("repeat", True)
            if "file" in t:
                if (cc.ROOT / t["file"]).exists():
                    out[name] = self.load_image(t["file"], srgb, repeat, t.get("aniso", 8))
                else:
                    out[name] = t.get("missing", "white")
            elif "array" in t:
                key = ("array", srgb, tuple(t["array"]))
                if key not in self.images:
                    self.images[key] = self._array(t["array"], srgb, t.get("missing", [128, 128, 128, 255]), t.get("size", 1024))
                out[name] = self.images[key]
            elif "raw" in t:
                off, w, h, d, c, dt = t["raw"]
                a = scene.array(off, w * h * d * c, dt)
                if d > 1:
                    out[name] = self.dev.texture3d(a.reshape(d, h, w, c), repeat=repeat)
                else:
                    out[name] = self.dev.texture(a.reshape(h, w, c), srgb=srgb, repeat=repeat, mips=t.get("mips", False), aniso=t.get("aniso", 1))
        return out

    def _array(self, paths, srgb, missing, size):
        cache = cc.CACHE / "arrays"
        cache.mkdir(parents=True, exist_ok=True)
        h = hashlib.sha256(f"{srgb}{missing}{size}".encode())
        for p in paths:
            f = cc.ROOT / p
            h.update(p.encode())
            if f.exists():
                st = f.stat()
                h.update(f"{st.st_size}{st.st_mtime_ns}".encode())
        f = cache / f"{h.hexdigest()[:24]}.npy"
        if f.exists():
            a = np.load(f)
        else:
            layers = []
            for p in paths:
                if (cc.ROOT / p).exists():
                    im = Image.open(cc.ROOT / p).convert("RGBA")
                    if im.size != (size, size):
                        im = im.resize((size, size), Image.LANCZOS)
                    layers.append(np.asarray(im)[::-1])
                else:
                    layers.append(np.tile(np.array(missing, "u1"), (size, size, 1)))
            a = np.stack(layers)
            np.save(f, a)
        return self.dev.texture_array(list(a), srgb=srgb)

    def load_meshes(self, scene):
        out = []
        for m in scene.j["meshes"]:
            streams = {k: scene.array(o, n * c, "f4").reshape(n, c) for k, (o, n, c) in m["streams"].items()}
            out.append(g.Mesh(self.dev, streams, scene.array(m["indices"][0], m["indices"][1], "u4")))
        return out

    # ------------------------------------------------------------ one frame
    def render(self, scene, size, out=None):
        t0 = time.time()
        j, dev, ctx = scene.j, self.dev, self.dev.ctx
        w, h = size
        self.tex, self.meshes = self.load_textures(scene), self.load_meshes(scene)
        cam = j["camera"]
        pos, rot = np.array(cam["position"], "f8"), quat_matrix(cam["rotation"])
        near, far = cam.get("near", 0.05), cam.get("far", 2500.0)
        V, P = view_matrix(pos, rot), perspective(cam["fov"], w / h, near, far)
        VP = P @ V
        t = j.get("time", 0.0)
        desktop = self.tier == "desktop"
        G = dict(
            unity_MatrixV=mem(V), unity_MatrixInvV=mem(np.linalg.inv(V)), glstate_matrix_projection=mem(P), unity_MatrixInvP=mem(np.linalg.inv(P)),
            unity_MatrixVP=mem(VP), unity_MatrixInvVP=mem(np.linalg.inv(VP)), _WorldSpaceCameraPos=[*pos, 0], _ProjectionParams=[1, near, far, 1 / far],
            _ScreenParams=[w, h, 1 + 1 / w, 1 + 1 / h], _ScaledScreenParams=[w, h, 1 + 1 / w, 1 + 1 / h], _ScreenSize=[w, h, 1 / w, 1 / h],
            _ZBufferParams=[-1 + far / near, 1, (-1 + far / near) / far, 1 / far], _ScaleBiasRt=[-1, 1, -1, 1], _ScaleBias=[-1, 1, -1, 1], _RTHandleScale=[1, 1, 1, 1],
            unity_OrthoParams=[0, 0, 0, 0], _GlobalMipBias=[0, 1], _Time=[t / 20, t, t * 2, t * 3], _TimeParameters=[t, math.sin(t), math.cos(t), 0],
            _SinTime=[math.sin(t / 8), math.sin(t / 4), math.sin(t / 2), math.sin(t)], _BlitScaleBias=[1, 1, 0, 0], unity_DeltaTime=[1 / 72, 72, 1 / 72, 72],
        )
        light = j["light"]
        G["_MainLightPosition"] = [*light["direction"], 0]
        G["_MainLightColor"] = [*light["color"], 1]
        G["_LightDirection"] = [*light["direction"], 0]
        for k, v in j["globals"].items():
            G[k] = v
        self.G = G
        self.draw_defaults = dict(unity_LODFade=[1, 1, 0, 0], unity_WorldTransformParams=[1, 1, 1, 1], unity_LightData=[0, 0, 1, 0], unity_ProbesOcclusion=[1, 1, 1, 1], unity_RenderingLayer=[1, 0, 0, 0])
        self.keywords = ["CHUM_DESKTOP", "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT"] if desktop else ["_MAIN_LIGHT_SHADOWS"]
        self.keywords += j.get("keywords", [])
        self.draws = [self._prepare(scene, d) for d in j["draws"]]
        self.global_cache = {}
        self._mark("load", t0)

        self.baked = ""
        for b in j.get("bakes", []):
            self._bake(b)
        self._mark("bakes", t0)

        self._shadows(light, pos, V, cam["fov"], w / h, near)
        self._mark("shadows", t0)

        # ---- camera targets
        s = min(self.samples, ctx.max_samples)
        color = ctx.renderbuffer((w, h), 4, samples=s, dtype="f2" if desktop else "f1") if s else ctx.texture((w, h), 4, dtype="f2")
        fbo = ctx.framebuffer([color])
        depth_ms = self._attach_depth(fbo, (w, h), s)
        fbo.use()
        ctx.viewport = (0, 0, w, h)
        fbo.depth_mask = True
        ctx.clear(0, 0, 0, 0, depth=0.0)
        dev.geometry_space()
        self.global_cache = {}
        opaque = [d for d in self.draws if d["queue"] <= 2500]
        trans = [d for d in self.draws if d["queue"] > 2500]
        opaque.sort(key=lambda d: (d["queue"], np.linalg.norm(d["centre"] - pos)))
        trans.sort(key=lambda d: (d["queue"], -np.linalg.norm(d["centre"] - pos)))
        for d in opaque:
            self._draw(d, "UniversalForward", fbo)
        self._mark("opaque", t0)
        if desktop:
            # URP's "Opaque Texture" (no downsampling) and "Depth Texture"
            ot = ctx.texture((w, h), 4, dtype="f2")
            of = ctx.framebuffer([ot])
            dt = self._attach_depth(of, (w, h), 0)
            ctx.copy_framebuffer(of, fbo)
            r = dev.raw
            r.bind_framebuffer(g.GL_READ_FRAMEBUFFER, fbo.glo)
            r.bind_framebuffer(g.GL_DRAW_FRAMEBUFFER, of.glo)
            r.blit(0, 0, w, h, 0, 0, w, h, g.GL_DEPTH_BUFFER_BIT, 0x2600)
            ot.repeat_x = ot.repeat_y = False
            ot.chum = dict(mips=False, repeat=False, aniso=1, linear=True)
            dtex = ctx.external_texture(dt[0], (w, h), 1, 0, "f4")
            dtex.chum = dict(mips=False, repeat=False, aniso=1, linear=False)
            self.tex["_CameraOpaqueTexture"], self.tex["_CameraDepthTexture"] = ot, dtex
            G["_CameraOpaqueTexture_TexelSize"] = G["_CameraDepthTexture_TexelSize"] = [1 / w, 1 / h, w, h]
            self.global_cache = {}
            fbo.use()
        for d in trans:
            self._draw(d, "UniversalForward", fbo)
        self._mark("transparent", t0)

        hdr = ctx.texture((w, h), 4, dtype="f2" if desktop else "f1")
        hdr.repeat_x = hdr.repeat_y = False
        hdr.chum = dict(mips=False, repeat=False, aniso=1, linear=True)
        rf = ctx.framebuffer([hdr])
        fbo.color_mask = (True,) * 4
        ctx.copy_framebuffer(rf, fbo)
        img = self._post(hdr, size, j.get("post", {}))
        self._mark("post", t0)
        self.hdr = np.frombuffer(rf.read(components=4, dtype="f4"), "f4").reshape(h, w, 4)[::-1] if self.verbose else None
        for f in (fbo, rf, color, hdr):
            f.release()
        im = Image.fromarray(img, "RGB")
        if out:
            Path(out).parent.mkdir(parents=True, exist_ok=True)
            im.save(out)
        return im

    def _mark(self, what, t0):
        self.dev.ctx.finish()
        self.timing.append((what, time.time() - t0))

    def _attach_depth(self, fbo, size, samples):
        t, target = self.dev.raw.depth32(size, samples)
        r = self.dev.raw
        r.bind_framebuffer(g.GL_FRAMEBUFFER, fbo.glo)
        r.framebuffer_texture(g.GL_FRAMEBUFFER, g.GL_DEPTH_ATTACHMENT, target, t, 0)
        fbo.use()
        return t, target

    # ------------------------------------------------------------ draws
    def _prepare(self, scene, d):
        m = scene.j["materials"][d["material"]]
        sh = self.lib.shaders.get(m["shader"])
        if sh is None:
            raise RuntimeError(f"material {d['material']} wants shader {m['shader']}, which does not exist")
        values = {}
        textures = {}
        for name, (kind, default) in sh.properties.items():
            if isinstance(default, str):
                textures[name] = default or "white"
            else:
                v = default if isinstance(default, list) else [default]
                # Unity converts Color properties from sRGB to linear unless they are marked [HDR]; ours use Vector or linear values.
                values[name] = _srgb(v) if kind == "Color" else v
        values.update({k: v for k, v in m.get("values", {}).items()})
        for k, v in m.get("textures", {}).items():
            textures[k] = v
        o = dict(d)
        o.update(shader=sh, values={**values, **d.get("values", {})}, textures=textures, queue=d.get("queue") or m.get("queue") or sh.queue,
                 keywords=self.keywords + m.get("keywords", []) + d.get("keywords", []), mat=d["material"])
        if "instances" in d:
            off, n = d["instances"]
            a = scene.array(off, n * 16, "f4").reshape(n, 16)
            o["inst"] = a
            o["inst_values"] = {k: scene.array(at, c * 4, "f4").reshape(c, 4) for k, (at, c) in d.get("instanceValues", {}).items()}
            o["centre"] = a[:, 12:15].mean(0).astype("f8")
        else:
            a = np.array(d.get("matrix", mem(np.eye(4))), "f4")
            o["m"] = a
            o["centre"] = np.array(d["centre"], "f8") if "centre" in d else a[12:15].astype("f8")
        return o

    def _globals(self, program, name, block):
        key = (id(program), name)
        if key not in self.global_cache:
            miss = set()
            self.global_cache[key] = block.pack(self.G.get, miss)
            if self.verbose:
                odd = sorted(m for m in miss if m.startswith("_Chum"))
                if odd:
                    print(f"  {program.label}: not set: {', '.join(odd)}")
        return self.global_cache[key]

    def _draw(self, d, mode, fbo, shadow=False):
        p = d["shader"].find(mode)
        if p is None:
            return
        dev = self.dev
        kw = d["keywords"] + (["INSTANCING_ON"] if "inst" in d else [])
        prog = dev.program(self.lib, d["shader"], p, self.tier, kw)
        st = {k: ([_ref(x, d["values"]) for x in v] if isinstance(v, list) else _ref(v, d["values"])) for k, v in p.state.items()}
        dev.state(st, fbo, shadow)
        for name, block in prog.blocks.items():
            if name == "UnityPerDraw" or name.startswith("UnityInstancing_") or name == "UnityDrawCallInfo":
                continue
            if name == "UnityPerMaterial":
                key = "matbytes" + str(id(prog))
                if key not in d:
                    d[key] = block.pack(d["values"].get)
                dev.upload(prog, name, d[key])
            else:
                dev.upload(prog, name, self._globals(prog, name, block))
        dev.bind_textures(prog, lambda n: self._texture(d, n))
        mesh = self.meshes[d["mesh"]]
        vao = mesh.bind(prog)
        first, count = d.get("first", 0), d.get("count", mesh.count)
        if "inst" in d:
            if "UnityDrawCallInfo" in prog.blocks:
                dev.upload(prog, "UnityDrawCallInfo", prog.blocks["UnityDrawCallInfo"].pack({"unity_BaseInstanceID": [0], "unity_InstanceCount": [500]}.get))
            if "UnityPerDraw" in prog.blocks:
                dev.upload(prog, "UnityPerDraw", prog.blocks["UnityPerDraw"].pack(self.draw_defaults.get))
            b = prog.blocks["UnityInstancing_PerDraw0"]
            stride = b.members["unity_Builtins0Array[]"][4]
            o2w, w2o = b.members["unity_Builtins0Array.unity_ObjectToWorldArray"][0], b.members.get("unity_Builtins0Array.unity_WorldToObjectArray", (None,))[0]
            for s in range(0, len(d["inst"]), 500):
                a = d["inst"][s:s + 500]
                buf = np.zeros((500, stride // 4), "f4")
                buf[:len(a), o2w // 4:o2w // 4 + 16] = a
                if w2o is not None:
                    inv = np.linalg.inv(a.reshape(-1, 4, 4).astype("f8")).astype("f4").reshape(-1, 16)
                    buf[:len(a), w2o // 4:w2o // 4 + 16] = inv
                dev.upload(prog, "UnityInstancing_PerDraw0", buf.tobytes().ljust(b.size, b"\0")[:b.size])
                for name, own in prog.blocks.items():
                    if name.startswith("UnityInstancing_") and name != "UnityInstancing_PerDraw0":
                        out = np.zeros(own.size, "u1")
                        array = next(v for k, v in own.members.items() if k.endswith("[]"))
                        for k, (off, _, comps, _, _) in own.members.items():
                            v = d.get("inst_values", {}).get(k.split(".")[-1])
                            if not k.endswith("[]") and v is not None:
                                for i, row in enumerate(v[s:s + 500]):
                                    at = off + i * array[4]
                                    out[at:at + 4 * comps] = np.frombuffer(row[:comps].tobytes(), "u1")
                        dev.upload(prog, name, out.tobytes())
                vao.render(moderngl.TRIANGLES, vertices=count, first=first, instances=len(a))
        else:
            if "UnityPerDraw" in prog.blocks:
                key = "drawbytes"
                if key not in d:
                    v = dict(self.draw_defaults)
                    v["unity_ObjectToWorld"] = v["unity_MatrixPreviousM"] = d["m"]
                    M = d["m"].reshape(4, 4).astype("f8")
                    v["unity_WorldToObject"] = np.linalg.inv(M).astype("f4").reshape(-1)
                    v["unity_WorldTransformParams"] = [1, 1, 1, 1 if np.linalg.det(M[:3, :3]) >= 0 else -1]
                    d[key] = prog.blocks["UnityPerDraw"].pack(v.get)
                dev.upload(prog, "UnityPerDraw", d[key])
            vao.render(moderngl.TRIANGLES, vertices=count, first=first)

    def _texture(self, d, name):
        t = d["textures"].get(name)
        if isinstance(t, str) and t in self.tex:
            t = self.tex[t]
        if t is None or (isinstance(t, str) and name in self.tex):
            t = self.tex.get(name)
        return t

    # ------------------------------------------------------------ shadows, as URP lays them out
    def _shadows(self, light, pos, V, fov, aspect, near):
        cfg = light.get("shadow", {})
        desktop = self.tier == "desktop"
        dist = cfg.get("distance", 90.0 if desktop else 35.0)
        n = 4 if desktop else 1
        res = cfg.get("resolution", 4096 if desktop else 2048)
        tile = res // 2 if n > 1 else res
        splits = [0.067, 0.2, 0.467, 1.0] if n == 4 else [1.0]
        L = np.array(light["direction"], "f8")
        up = np.array([0, 1, 0.0]) if abs(L[1]) < 0.98 else np.array([0, 0, 1.0])
        # The light looks along -L. Same handedness as the camera, so the winding stays right.
        zf = -L
        xr = np.cross(up, zf)
        xr /= np.linalg.norm(xr)
        yu = np.cross(zf, xr)
        R = np.stack([xr, yu, zf], 1)
        tex = self.dev.ctx.depth_texture((res, res))
        tex.repeat_x = tex.repeat_y = False
        tex.filter = (moderngl.LINEAR, moderngl.LINEAR)
        tex.chum = dict(mips=False, repeat=False, aniso=1, linear=True)
        fbo = self.dev.ctx.framebuffer(depth_attachment=tex)
        fbo.use()
        fbo.depth_mask = True
        self.dev.ctx.clear(depth=0.0)
        invV = np.linalg.inv(V)
        spheres, mats, zb = [], [], near
        casters = [d for d in self.draws if d.get("cast", True) and d["shader"].find("ShadowCaster")]
        self.dev.geometry_space()
        for i in range(4):
            if i >= n:
                spheres.append([0, 0, 0, 0])
                continue
            za, zb = zb, dist * splits[i]
            t = math.tan(math.radians(fov) / 2)
            corners = np.array([[sx * t * aspect * z, sy * t * z, -z, 1] for z in (za, zb) for sx in (-1, 1) for sy in (-1, 1)]) @ invV.T
            c = corners[:, :3].mean(0)
            # Smallest sphere centred on the view axis that holds the slice; constant size, so texels can be snapped.
            k = (1 + aspect * aspect) * t * t
            zc = min(zb, (za + zb) * 0.5 * (1 + k))
            r = math.sqrt((zb - zc) ** 2 + (zb * zb) * k)
            fwd = -(invV[:3, 2])
            c = pos + fwd * zc
            texel = 2 * r / tile
            lc = R.T @ c
            lc[:2] = np.floor(lc[:2] / texel) * texel
            c = R @ lc
            back = 250.0
            S = view_matrix(c - zf * back, R)
            Pm = ortho(r, back + r)
            kernel = 2.5 if desktop else 1.0
            bias = [-cfg.get("bias", 1.0) * texel * kernel, -cfg.get("normalBias", 1.0) * texel * kernel, 1, 0]
            self.G.update(unity_MatrixVP=mem(Pm @ S), _ShadowBias=bias)
            self.global_cache = {}
            x, y = (i % 2) * tile, (i // 2) * tile
            self.dev.ctx.viewport = (x, y, tile, tile)
            self.dev.ctx.scissor = (x, y, tile, tile)
            for d in casters:
                if d.get("maxCascade", 3) >= i:
                    self._draw(d, "ShadowCaster", fbo, shadow=True)
            sb = mat([[0.5, 0, 0, 0.5], [0, 0.5, 0, 0.5], [0, 0, 1, 0], [0, 0, 0, 1]])
            sc = tile / res
            tl = mat([[sc, 0, 0, x / res], [0, sc, 0, y / res], [0, 0, 1, 0], [0, 0, 0, 1]])
            mats.append(tl @ sb @ Pm @ S)
            spheres.append([*c, r])
        self.dev.ctx.scissor = None
        while len(mats) < 5:
            mats.append(np.zeros((4, 4)))    # never compares as shadowed: z is 0, which URP treats as out of range
        d2 = dist * dist
        b = (1 - cfg.get("border", 0.2)) ** 2
        self.G.update(
            _MainLightWorldToShadow=np.concatenate([mem(m) for m in mats]),
            _CascadeShadowSplitSpheres0=spheres[0], _CascadeShadowSplitSpheres1=spheres[1], _CascadeShadowSplitSpheres2=spheres[2], _CascadeShadowSplitSpheres3=spheres[3],
            _CascadeShadowSplitSphereRadii=[s[3] ** 2 for s in spheres],
            _MainLightShadowParams=[cfg.get("strength", 1.0), 2 if desktop else 0, 1 / (d2 - b * d2), -b * d2 / (d2 - b * d2)],
            _MainLightShadowmapSize=[1 / res, 1 / res, res, res], _MainLightShadowOffset0=[-0.5 / res, -0.5 / res, 0.5 / res, -0.5 / res], _MainLightShadowOffset1=[-0.5 / res, 0.5 / res, 0.5 / res, 0.5 / res],
        )
        cam = self.G
        cam["unity_MatrixVP"] = mem(perspective_from(cam))
        self.tex["_MainLightShadowmapTexture"] = tex
        self.global_cache = {}

    # ------------------------------------------------------------ full-screen work
    def _fullscreen(self, shader, p, target, values, textures, keywords=(), blend=None):
        ctx, dev = self.dev.ctx, self.dev
        prog = dev.program(self.lib, shader, p, self.tier, list(keywords))
        dev.fullscreen_space()
        target.use()
        ctx.viewport = (0, 0, target.width, target.height)
        dev.state(dict(cull="Off", ztest="Always", zwrite="Off", **({"blend": blend} if blend else {})), target)
        G = {**self.G, **values}
        for name, block in prog.blocks.items():
            dev.upload(prog, name, block.pack(G.get))
        dev.bind_textures(prog, lambda n: textures.get(n, self.tex.get(n)))
        key = ("fs", id(prog))
        if key not in dev.programs:
            dev.programs[key] = ctx.vertex_array(prog.prog, [])
        dev.programs[key].render(moderngl.TRIANGLES, vertices=3)
        dev.geometry_space()

    def _bake(self, b):
        """Textures the game renders for itself now and then, such as the cloud layer. Kept on disk between runs."""
        sh = self.lib.shaders[b["shader"]]
        p = next(x for x in sh.passes if x.name == b["pass"])
        w, h = b["size"]
        prog = self.dev.program(self.lib, sh, p, self.tier, b.get("keywords", []))
        hsh = hashlib.sha256(json.dumps([b, self.lib.folder_digest(sh), p.source, getattr(self, "baked", "")]).encode())
        G = {**self.G, **b.get("values", {})}
        for name, block in prog.blocks.items():
            # Only what the shader declares and the scene sets matters; the camera does not.
            hsh.update(block.pack(lambda n: None if n.startswith(("unity_Matrix", "_WorldSpaceCameraPos", "_Time", "glstate", "_Screen", "_ProjectionParams", "_ZBuffer")) else G.get(n)))
        self.baked = hsh.hexdigest()             # a later bake may read this one
        f = cc.CACHE / "bakes" / f"{hsh.hexdigest()[:24]}.npy"
        f.parent.mkdir(parents=True, exist_ok=True)
        if f.exists():
            a = np.load(f)
        else:
            t = self.dev.ctx.texture((w, h), 4, dtype="f2")
            fb = self.dev.ctx.framebuffer([t])
            # In tiles, so that a long march does not hold the whole software GPU hostage.
            self._fullscreen(sh, p, fb, b.get("values", {}), {}, b.get("keywords", []))
            a = np.frombuffer(fb.read(components=4, dtype="f2"), "f2").reshape(h, w, 4).copy()
            np.save(f, a)
            fb.release()
            t.release()
        self.tex[b["target"]] = self.dev.texture(a, repeat=b.get("repeat", False), mips=b.get("mips", True), aniso=b.get("aniso", 1))
        self.G[b["target"] + "_TexelSize"] = [1 / w, 1 / h, w, h]

    def _post(self, hdr, size, post):
        ctx = self.dev.ctx
        w, h = size
        desktop = self.tier == "desktop"
        bloom_tex, bl = None, post.get("bloom", {})
        if desktop and bl.get("intensity", 0) > 0:
            # PostProcessPassRenderGraph.BloomGaussian: half resolution, high-quality filtering
            thr = _to_linear(bl.get("threshold", 0.9))
            sc = 0.05 + 0.9 * bl.get("scatter", 0.7)
            params = dict(_Params=[sc, bl.get("clamp", 65472.0), thr, thr * 0.5])
            tw, th = w // 2, h // 2
            mips = max(1, min(int(math.floor(math.log2(max(tw, th)) - 1)), bl.get("iterations", 6)))
            down, up = [], []
            ps = self.bloom.passes

            def rt(a, b):
                t = ctx.texture((max(a, 1), max(b, 1)), 4, dtype="f2")
                t.repeat_x = t.repeat_y = False
                t.chum = dict(mips=False, repeat=False, aniso=1, linear=True)
                return t, ctx.framebuffer([t])

            def blit(src, dst, p, extra=None, tex=None, kw=("_BLOOM_HQ",)):
                self._fullscreen(self.bloom, p, dst[1], {**params, "_BlitTexture_TexelSize": [1 / src.width, 1 / src.height, src.width, src.height], **(extra or {})}, {"_BlitTexture": src, **(tex or {})}, kw)
            for i in range(mips):
                down.append(rt(tw >> i, th >> i))
                up.append(rt(tw >> i, th >> i))
            blit(hdr, down[0], ps[0])
            for i in range(1, mips):
                blit(down[i - 1][0], up[i], ps[1])
                blit(up[i][0], down[i], ps[2])
            for i in range(mips - 2, -1, -1):
                low = down[i + 1][0] if i == mips - 2 else up[i + 1][0]
                blit(down[i][0], up[i], ps[3], {"_SourceTexLowMip_TexelSize": [1 / low.width, 1 / low.height, low.width, low.height]}, {"_SourceTexLowMip": low})
            bloom_tex = up[0][0] if mips > 1 else down[0][0]
        ldr = ctx.texture((w, h), 4, dtype="f1")
        f = ctx.framebuffer([ldr])
        tint = bl.get("tint", [1, 1, 1])
        lum = 0.2126 * tint[0] + 0.7152 * tint[1] + 0.0722 * tint[2]
        vals = dict(_BlitTexture_TexelSize=[1 / w, 1 / h, w, h], _Bloom_Params=[bl.get("intensity", 0), *[c / max(lum, 1e-4) for c in tint]],
                    _PreviewPost=[post.get("exposure", 1.0) if desktop else 1.0, post.get("vignette", 0.0) if desktop else 0.0, 2.0, 1.0 if bloom_tex else 0.0])
        if bloom_tex:
            vals["_Bloom_Texture_TexelSize"] = [1 / bloom_tex.width, 1 / bloom_tex.height, bloom_tex.width, bloom_tex.height]
        self._fullscreen(self.final, self.final.passes[0], f, vals, {"_BlitTexture": hdr, "_Bloom_Texture": bloom_tex}, ["_TONEMAP_ACES"] if desktop else [])
        img = np.frombuffer(f.read(components=3), "u1").reshape(h, w, 3)[::-1]
        return img.copy()


def perspective_from(G):
    P, V = np.array(G["glstate_matrix_projection"]).reshape(4, 4).T, np.array(G["unity_MatrixV"]).reshape(4, 4).T
    return P @ V


def _to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def _srgb(v):
    return [_to_linear(x) for x in v[:3]] + list(v[3:])


def _ref(x, values):
    """[_Property] in a render state."""
    if isinstance(x, str) and x.startswith("_"):
        v = values.get(x, [0])[0]
        return {0: "Off", 1: "Front", 2: "Back"}.get(int(v), str(v)) if "cull" in x.lower() else str(int(v))
    return x
