"""A small layer over moderngl that behaves like Unity's renderer on D3D11: reversed Z in 0..1, clockwise front faces,
constant buffers filled by name, textures and sampler states bound by name."""
import ctypes
import re

import moderngl
import numpy as np

LOWER_LEFT, UPPER_LEFT, ZERO_TO_ONE = 0x8CA1, 0x8CA2, 0x935F
GL_FRAMEBUFFER, GL_READ_FRAMEBUFFER, GL_DRAW_FRAMEBUFFER = 0x8D40, 0x8CA8, 0x8CA9
GL_DEPTH_ATTACHMENT, GL_DEPTH_COMPONENT32F, GL_DEPTH_BUFFER_BIT = 0x8D00, 0x8CAC, 0x100
GL_TEXTURE_2D, GL_TEXTURE_2D_MULTISAMPLE = 0x0DE1, 0x9100
SRGB8_ALPHA8, R11G11B10F = 0x8C43, 0x8C3A

_egl = ctypes.CDLL("libEGL.so.1")
_egl.eglGetProcAddress.restype = ctypes.c_void_p
_egl.eglGetProcAddress.argtypes = [ctypes.c_char_p]
_U, _I = ctypes.c_uint, ctypes.c_int


def _proc(name, *args, res=None):
    return ctypes.CFUNCTYPE(res, *args)(_egl.eglGetProcAddress(name.encode()))


class Raw:
    """The few GL calls moderngl does not offer."""

    def __init__(self):
        self.clip_control = _proc("glClipControl", _U, _U)
        self.gen_textures = _proc("glGenTextures", _I, ctypes.POINTER(_U))
        self.delete_textures = _proc("glDeleteTextures", _I, ctypes.POINTER(_U))
        self.bind_texture = _proc("glBindTexture", _U, _U)
        self.storage_2d = _proc("glTexStorage2D", _U, _I, _U, _I, _I)
        self.storage_2d_ms = _proc("glTexStorage2DMultisample", _U, _I, _U, _I, _I, ctypes.c_ubyte)
        self.bind_framebuffer = _proc("glBindFramebuffer", _U, _U)
        self.framebuffer_texture = _proc("glFramebufferTexture2D", _U, _U, _U, _U, _I)
        self.blit = _proc("glBlitFramebuffer", _I, _I, _I, _I, _I, _I, _I, _I, _U, _U)
        self.error = _proc("glGetError", res=_U)

    def depth32(self, size, samples=0):
        t = _U()
        self.gen_textures(1, ctypes.byref(t))
        target = GL_TEXTURE_2D_MULTISAMPLE if samples else GL_TEXTURE_2D
        self.bind_texture(target, t.value)
        if samples:
            self.storage_2d_ms(target, samples, GL_DEPTH_COMPONENT32F, size[0], size[1], 1)
        else:
            self.storage_2d(target, 1, GL_DEPTH_COMPONENT32F, size[0], size[1])
        self.bind_texture(target, 0)
        return t.value, target


# ---------------------------------------------------------------- constant buffers
_SCALAR = {"float": ("f4", 1), "vec2": ("f4", 2), "vec3": ("f4", 3), "vec4": ("f4", 4), "int": ("i4", 1), "ivec2": ("i4", 2), "ivec3": ("i4", 3), "ivec4": ("i4", 4),
           "uint": ("u4", 1), "uvec2": ("u4", 2), "uvec3": ("u4", 3), "uvec4": ("u4", 4), "mat4": ("f4", 16), "mat3": ("f4", 12), "bool": ("u4", 1)}


class Block:
    def __init__(self, name, size, members):
        self.name, self.size, self.members = name, size, members   # members: name -> (offset, dtype, components, count, stride)

    def pack(self, lookup, missing=None):
        out = np.zeros(self.size, "u1")
        for name, (off, dt, comps, count, stride) in self.members.items():
            v = lookup(name)
            if v is None:
                if missing is not None:
                    missing.add(name)
                continue
            a = np.asarray(v, dtype=dt).reshape(-1)
            if count == 0:
                a = a[:comps]
                out[off:off + a.nbytes] = np.frombuffer(a.tobytes(), "u1")
            else:
                # Unity hands shaders arrays of float4 whatever the shader declares, so the source is always four wide.
                src = comps if comps == 16 else 4
                n = min(count, len(a) // src)
                if stride == comps * 4 and src == comps:
                    b = a[:n * src].tobytes()
                    out[off:off + len(b)] = np.frombuffer(b, "u1")
                else:
                    a = a[:n * src].reshape(n, src)[:, :comps]
                    for i in range(n):
                        b = a[i].tobytes()
                        out[off + i * stride:off + i * stride + len(b)] = np.frombuffer(b, "u1")
        return out.tobytes()


def _blocks(reflect):
    out = {}
    for u in reflect.get("ubos", []):
        t = reflect["types"][u["type"]]
        name = t["name"].replace("type.", "").replace("$", "")
        members = {}

        def add(prefix, ms, base):
            for m in ms:
                arr = m.get("array", [])
                stride = m.get("array_stride", 0)
                if m["type"] in _SCALAR:
                    dt, comps = _SCALAR[m["type"]]
                    members[prefix + m["name"]] = (base + m["offset"], dt, comps, arr[0] if arr else 0, stride)
                else:
                    sub = reflect["types"][m["type"]]["members"]
                    members[m["name"] + "[]"] = (base + m["offset"], None, 0, arr[0] if arr else 0, stride)
                    add(m["name"] + ".", sub, base + m["offset"])
        add("", t["members"], 0)
        out[name] = Block(name, (u["block_size"] + 15) // 16 * 16, members)
    return out


class Program:
    def __init__(self, gl, vs, fs, label):
        self.label = label
        self.kinds = sampler_kinds(vs[0], fs[0])
        try:
            self.prog = gl.ctx.program(vertex_shader=vs[0], fragment_shader=fs[0])
        except moderngl.Error as e:
            raise RuntimeError(f"{label}: {e}") from None
        self.blocks, self.bindings = {}, {}
        a, b = _blocks(vs[1]), _blocks(fs[1])
        for k in list(a) + [k for k in b if k not in a]:
            self.blocks[k] = a.get(k) or b[k]
            if k in a and k in b and a[k].size < b[k].size:
                self.blocks[k] = b[k]
        images, samplers = set(), set()
        for r in (vs[1], fs[1]):
            images |= {i["name"] for i in r.get("separate_images", [])}
            samplers |= {i["name"] for i in r.get("separate_samplers", [])}
        self.attributes, self.textures = [], []
        n = 0
        for name in self.prog:
            m = self.prog[name]
            if isinstance(m, moderngl.UniformBlock):
                key = name.replace("type_", "", 1)
                m.binding = n
                self.bindings[key] = n
                n += 1
            elif isinstance(m, moderngl.Attribute):
                self.attributes.append((name, m))
            elif name.startswith("SPIRV_Cross_Base"):
                m.value = 0         # not a texture: the first instance, which GL has already counted from zero
            elif isinstance(m, moderngl.Uniform):
                self.textures.append((name, m) + _split(name, images, samplers))
        for unit, (_, m, _, _) in enumerate(self.textures):
            m.value = unit
        self.blocks = {k: v for k, v in self.blocks.items() if k in self.bindings}


def _split(name, images, samplers):
    s = name.replace("SPIRV_Cross_Combined", "", 1)
    for i in sorted(images, key=len, reverse=True):
        if s.startswith(i) and (s[len(i):] in samplers or "Dummy" in s[len(i):]):
            return i, s[len(i):]
    return s, ""


# ---------------------------------------------------------------- meshes
_FALLBACK = {"COLOR": (1, 1, 1, 1), "NORMAL": (0, 1, 0, 0), "TANGENT": (1, 0, 0, 1)}


class Mesh:
    def __init__(self, gl, streams, indices):
        """streams: semantic -> float32 array (n, k)"""
        self.gl, self.count = gl, len(indices)
        self.vbo = {k: (gl.ctx.buffer(np.ascontiguousarray(v, "f4").tobytes()), v.shape[1]) for k, v in streams.items()}
        self.ibo = gl.ctx.buffer(np.ascontiguousarray(indices, "u4").tobytes()) if len(indices) else None
        self.vao = {}

    def bind(self, program):
        v = self.vao.get(id(program))
        if v is None:
            content = []
            for name, attr in program.attributes:
                sem = name.replace("in_var_", "")
                if sem in self.vbo:
                    buf, k = self.vbo[sem]
                    want = attr.dimension
                    if want <= k:
                        content.append((buf, f"{want}f" + (f" {4 * (k - want)}x" if want < k else ""), name))
                        continue
                    content.append((buf, f"{k}f", name))
                    continue
                content.append((self.gl.constant(_FALLBACK.get(sem, (0, 0, 0, 0))), f"{attr.dimension}f {16 - 4 * attr.dimension}x/i" if attr.dimension < 4 else "4f/i", name))
            v = self.gl.ctx.vertex_array(program.prog, content, self.ibo, index_element_size=4)
            self.vao[id(program)] = v
        return v


# ---------------------------------------------------------------- the device
_CMP = {"never": "0", "less": ">", "lequal": ">=", "equal": "==", "gequal": "<=", "greater": "<", "notequal": "!=", "always": "1"}  # reversed Z
_BF = {"one": moderngl.ONE, "zero": moderngl.ZERO, "srcalpha": moderngl.SRC_ALPHA, "oneminussrcalpha": moderngl.ONE_MINUS_SRC_ALPHA, "srccolor": moderngl.SRC_COLOR,
       "oneminussrccolor": moderngl.ONE_MINUS_SRC_COLOR, "dstcolor": moderngl.DST_COLOR, "oneminusdstcolor": moderngl.ONE_MINUS_DST_COLOR, "dstalpha": moderngl.DST_ALPHA,
       "oneminusdstalpha": moderngl.ONE_MINUS_DST_ALPHA}


class Device:
    def __init__(self):
        self.ctx = moderngl.create_standalone_context(backend="egl")
        self.ctx.gc_mode = "auto"
        self.raw = Raw()
        self.programs, self._const, self._samplers, self._defaults = {}, {}, {}, {}
        self.ubo = {}
        self.ctx.front_face = "cw"
        self.ctx.enable(moderngl.DEPTH_TEST)
        self.missing = {}
        self.geometry_space()

    # Unity flips the projection when it draws into a texture on D3D, so row 0 of every render target is the bottom of the
    # picture; its full-screen triangles are not flipped. These two modes reproduce exactly that memory layout.
    def geometry_space(self):
        self.raw.clip_control(LOWER_LEFT, ZERO_TO_ONE)

    def fullscreen_space(self):
        self.raw.clip_control(UPPER_LEFT, ZERO_TO_ONE)

    def constant(self, value):
        b = self._const.get(value)
        if b is None:
            b = self._const[value] = self.ctx.buffer(np.tile(np.array(value, "f4"), (512, 1)).tobytes())
        return b

    def program(self, lib, shader, p, tier, keywords):
        known = {k for s in p.keyword_sets for k in s if k}
        key = (shader.name, id(p), tier, tuple(sorted(k for k in keywords if k in known)))
        if key not in self.programs:
            vs, fs = lib.build(shader, p, tier, keywords)
            self.programs[key] = Program(self, vs, fs, f"{shader.name}/{p.name} {key[3]}")
        return self.programs[key]

    # ------------------------------------------------------------ textures
    def texture(self, data, srgb=False, mips=True, repeat=True, aniso=8, linear=True):
        """data: (h, w, c) uint8 or float array whose first row is the BOTTOM of the picture, as Unity stores it."""
        h, w = data.shape[:2]
        c = data.shape[2] if data.ndim == 3 else 1
        dt = {"uint8": "f1", "float16": "f2", "float32": "f4"}[str(data.dtype)]
        if srgb and c == 3:
            data, c = np.dstack([data, np.full((h, w, 1), 255, "u1")]), 4
        t = self.ctx.texture((w, h), c, np.ascontiguousarray(data).tobytes(), dtype=dt, internal_format=SRGB8_ALPHA8 if srgb and dt == "f1" and c == 4 else None)
        self._state(t, mips, repeat, aniso, linear)
        return t

    def texture_array(self, layers, srgb=False, aniso=8, repeat=True, mips=True):
        a = np.stack(layers)
        n, h, w, c = a.shape
        dt = {"uint8": "f1", "float16": "f2", "float32": "f4"}[str(a.dtype)]
        if srgb:
            # moderngl's arrays have no internal format argument, so decode once here: 16-bit floats lose nothing visible.
            lut = np.arange(256) / 255.0
            lut = np.where(lut <= 0.04045, lut / 12.92, ((lut + 0.055) / 1.055) ** 2.4).astype("f2")
            f = np.empty(a.shape, "f2")
            f[..., :3] = lut[a[..., :3]]
            if c == 4:
                f[..., 3] = a[..., 3].astype("f4") / 255
            a, dt = f, "f2"
        t = self.ctx.texture_array((w, h, n), c, np.ascontiguousarray(a).tobytes(), dtype=dt)
        self._state(t, mips, repeat, aniso, True)
        return t

    def texture3d(self, data, repeat=True):
        d, h, w = data.shape[:3]
        c = data.shape[3] if data.ndim == 4 else 1
        t = self.ctx.texture3d((w, h, d), c, np.ascontiguousarray(data).tobytes(), dtype={"uint8": "f1", "float16": "f2", "float32": "f4"}[str(data.dtype)])
        t.repeat_x = t.repeat_y = t.repeat_z = repeat
        t.build_mipmaps()
        t.filter = (moderngl.LINEAR_MIPMAP_LINEAR, moderngl.LINEAR)
        t.chum = dict(mips=True, repeat=repeat, aniso=1, linear=True)
        return t

    def _state(self, t, mips, repeat, aniso, linear):
        if mips:
            t.build_mipmaps()
        t.repeat_x = t.repeat_y = repeat
        t.filter = (moderngl.LINEAR_MIPMAP_LINEAR if mips else moderngl.LINEAR, moderngl.LINEAR) if linear else (moderngl.NEAREST, moderngl.NEAREST)
        if aniso > 1:
            t.anisotropy = float(aniso)
        t.chum = dict(mips=mips, repeat=repeat, aniso=aniso, linear=linear)

    def fallback(self, uniform_type, kind="white"):
        key = (uniform_type, kind)
        if key not in self._defaults:
            v = {"white": (255, 255, 255, 255), "black": (0, 0, 0, 0), "bump": (128, 128, 255, 255), "gray": (128, 128, 128, 128), "grey": (128, 128, 128, 128), "red": (255, 0, 0, 255), "": (255, 255, 255, 255)}[kind]
            px = np.array(v, "u1")
            if uniform_type == "array":
                t = self.ctx.texture_array((1, 1, 1), 4, px.tobytes())
            elif uniform_type == "3d":
                t = self.ctx.texture3d((1, 1, 1), 4, px.tobytes())
            elif uniform_type == "cube":
                t = self.ctx.texture_cube((1, 1), 4, px.tobytes() * 6)
            elif uniform_type == "shadow":
                t = self.ctx.depth_texture((1, 1), np.zeros(1, "f4").tobytes())
            else:
                t = self.ctx.texture((1, 1), 4, px.tobytes())
            t.chum = dict(mips=False, repeat=True, aniso=1, linear=True)
            self._defaults[key] = t
        return self._defaults[key]

    def sampler(self, name, texture):
        """Unity reads filter, wrap and compare modes out of the sampler's name; any other name means 'as the texture was imported'."""
        s = name.lower()
        compare = "compare" in s
        point = "point" in s
        named = point or "linear" in s
        meta = getattr(texture, "chum", dict(mips=False, repeat=False, aniso=1, linear=True))
        if named:
            repeat = "repeat" in s
            linear, tri = not point, "trilinear" in s
            m = re.search(r"aniso(\d+)", s)
            aniso = int(m.group(1)) if m else 1
            mips = meta["mips"]
        else:
            repeat, linear, tri, aniso, mips = meta["repeat"], meta["linear"], True, meta["aniso"], meta["mips"]
        key = (compare, repeat, linear, tri, aniso, mips)
        if key not in self._samplers:
            f = moderngl
            low = (f.LINEAR_MIPMAP_LINEAR if tri else f.LINEAR_MIPMAP_NEAREST) if linear else f.NEAREST_MIPMAP_NEAREST
            mn = low if mips else (f.LINEAR if linear else f.NEAREST)
            smp = self.ctx.sampler(repeat_x=repeat, repeat_y=repeat, repeat_z=repeat, filter=(mn, f.LINEAR if linear else f.NEAREST))
            if aniso > 1:
                smp.anisotropy = float(aniso)
            if compare:
                smp.compare_func = ">="   # reversed Z: lit when the receiver is at least as close as what the map stored
            self._samplers[key] = smp
        return self._samplers[key]

    def bind_textures(self, program, lookup):
        for unit, (glname, member, tex, samp) in enumerate(program.textures):
            t = lookup(tex)
            if t is None or isinstance(t, str):
                t = self.fallback(program.kinds.get(glname, "2d"), t or "white")
            t.use(location=unit)
            self.sampler(samp, t).use(location=unit)

    # ------------------------------------------------------------ constants
    def upload(self, program, block, data):
        b = program.bindings[block]
        n = len(data)
        key = (block, n)
        ring = self.ubo.setdefault(key, [[], 0])
        # A few buffers per size keep the software rasteriser from stalling on one that is still in flight.
        if len(ring[0]) < 64:
            ring[0].append(self.ctx.buffer(reserve=n, dynamic=True))
        buf = ring[0][ring[1] % len(ring[0])]
        ring[1] += 1
        buf.write(data)
        buf.bind_to_uniform_block(b)

    # ------------------------------------------------------------ fixed function
    def state(self, st, fbo, shadow=False):
        c = self.ctx
        cull = st.get("cull", "Back").lower()
        if cull == "off":
            c.disable(moderngl.CULL_FACE)
        else:
            c.enable(moderngl.CULL_FACE)
            c.cull_face = "back" if cull == "back" else "front"
        c.depth_func = _CMP[st.get("ztest", "LEqual").lower()]
        fbo.depth_mask = st.get("zwrite", "On").lower() in ("on", "true", "1")
        mask = st.get("colormask", "RGBA").upper()
        if not shadow:
            fbo.color_mask = tuple(ch in mask for ch in "RGBA") if mask != "0" else (False,) * 4
        b = [x.lower() for x in st.get("blend", []) if x != ","]
        if not b or b[0] == "off":
            c.disable(moderngl.BLEND)
        else:
            c.enable(moderngl.BLEND)
            f = [_BF[x] for x in b]
            c.blend_func = tuple(f if len(f) == 4 else f + f)
            c.blend_equation = {"add": moderngl.FUNC_ADD, "max": moderngl.MAX, "min": moderngl.MIN, "revsub": moderngl.FUNC_REVERSE_SUBTRACT}[st.get("blendop", "Add").lower()]
        o = st.get("offset")
        c.polygon_offset = (-float(o[0]), -float(o[1])) if o else (0.0, 0.0)   # reversed Z turns the bias round


def sampler_kinds(*sources):
    out = {}
    for s in sources:
        for m in re.finditer(r"uniform\s+(?:lowp |mediump |highp )?(\w*sampler\w+)\s+(\w+)", s):
            t = m.group(1)
            out[m.group(2)] = "shadow" if "Shadow" in t else "array" if "2DArray" in t else "3d" if "3D" in t else "cube" if "Cube" in t else "2d"
    return out
