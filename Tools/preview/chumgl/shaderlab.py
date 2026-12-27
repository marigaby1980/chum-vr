"""Reads the parts of a Unity .shader file that decide how something is drawn."""
import re
from dataclasses import dataclass, field


class ShaderLabError(Exception):
    pass


@dataclass
class Pass:
    name: str = ""
    tags: dict = field(default_factory=dict)
    state: dict = field(default_factory=dict)     # cull, zwrite, ztest, blend, blendop, colormask, offset, atoc, stencil
    source: str = ""                              # HLSLINCLUDE blocks followed by the HLSLPROGRAM body
    vertex: str = ""
    fragment: str = ""
    keyword_sets: list = field(default_factory=list)  # one list of alternatives per multi_compile / shader_feature line; "" = none
    target: float = 2.5

    @property
    def light_mode(self):
        return self.tags.get("LightMode", "")


@dataclass
class Shader:
    name: str
    path: str
    properties: dict                              # name -> (type, default)
    tags: dict
    passes: list

    def find(self, light_mode):
        for p in self.passes:
            if p.light_mode == light_mode:
                return p
        return None

    @property
    def queue(self):
        q = self.tags.get("Queue", "Geometry").replace(" ", "")
        m = re.match(r"([A-Za-z]+)([+-]\d+)?$", q)
        base = {"Background": 1000, "Geometry": 2000, "AlphaTest": 2450, "Transparent": 3000, "Overlay": 4000}[m.group(1)]
        return base + int(m.group(2) or 0)


def _strip_comments(s):
    # Shader text has no strings that contain comment markers, except URLs, which we do not use.
    s = re.sub(r"/\*.*?\*/", lambda m: "\n" * m.group(0).count("\n"), s, flags=re.S)
    return re.sub(r"//[^\n]*", "", s)


_TOKEN = re.compile(r'"[^"]*"|\{|\}|\[|\]|\(|\)|=|,|[^\s{}\[\]()=,"]+|\n')


class _Reader:
    def __init__(self, text):
        self.t = _TOKEN.findall(text)
        self.i = 0

    def peek(self, skip_nl=True):
        j = self.i
        while skip_nl and j < len(self.t) and self.t[j] == "\n":
            j += 1
        return self.t[j] if j < len(self.t) else None

    def next(self, skip_nl=True):
        while skip_nl and self.i < len(self.t) and self.t[self.i] == "\n":
            self.i += 1
        if self.i >= len(self.t):
            return None
        self.i += 1
        return self.t[self.i - 1]

    def expect(self, what):
        got = self.next()
        if got != what:
            raise ShaderLabError(f"expected {what!r}, found {got!r}")

    def line(self):
        out = []
        while self.i < len(self.t) and self.t[self.i] not in ("\n", "}"):
            out.append(self.t[self.i])
            self.i += 1
        return out

    def skip_block(self):
        self.expect("{")
        depth = 1
        while depth:
            t = self.next()
            if t is None:
                raise ShaderLabError("unbalanced braces")
            depth += (t == "{") - (t == "}")


def _tags(r):
    r.expect("{")
    out = {}
    while r.peek() != "}":
        k = r.next().strip('"')
        r.expect("=")
        out[k] = r.next().strip('"')
    r.next()
    return out


def _properties(r):
    r.expect("{")
    out = {}
    while r.peek() != "}":
        while r.peek() == "[":
            while r.next() != "]":
                pass
        name = r.next()
        r.expect("(")
        r.next()          # label
        r.expect(",")
        kind = r.next()
        depth = 0
        while True:
            t = r.next()
            if t == "(":
                depth += 1
            elif t == ")":
                if depth == 0:
                    break
                depth -= 1
        r.expect("=")
        if r.peek() == "(":
            r.next()
            vals = []
            while r.peek() != ")":
                t = r.next()
                if t != ",":
                    vals.append(float(t))
            r.next()
            default = vals + [0.0] * (4 - len(vals))
        else:
            t = r.next()
            default = t.strip('"') if t.startswith('"') else float(t)
            if t.startswith('"') and r.peek() == "{":
                r.skip_block()
        out[name] = (kind, default)
    r.next()
    return out


def _state(r, word, state):
    args = r.line()
    a = [x for x in args if x not in ("[", "]")]
    w = word.lower()
    # Several states may share a line: "Cull Off ZWrite Off".
    more = next((i for i, x in enumerate(a) if x.lower() in _STATE_WORDS), None)
    if more is not None:
        _set(a[more].lower(), a[more + 1:], state)
        a = a[:more]
    _set(w, a, state)


def _set(w, a, state):
    more = next((i for i, x in enumerate(a) if x.lower() in _STATE_WORDS), None)
    if more is not None:
        _set(a[more].lower(), a[more + 1:], state)
        a = a[:more]
    if w == "blend":
        state["blend"] = a
    elif w in ("cull", "zwrite", "ztest", "colormask", "blendop", "alphatomask", "zclip"):
        state[w] = a[0] if a else ""
    elif w == "offset":
        state["offset"] = [x for x in a if x != ","]


_STATE_WORDS = {"blend", "cull", "zwrite", "ztest", "colormask", "blendop", "alphatomask", "offset", "zclip", "lod", "fog", "lighting"}


def _keywords(src, instancing=True):
    sets = []
    for m in re.finditer(r"^[ \t]*#pragma[ \t]+(\w+)[ \t]*(.*)$", src, re.M):
        w, rest = m.group(1), m.group(2).split()
        if w == "multi_compile_instancing" and instancing:
            sets.append(["", "INSTANCING_ON"])
        elif re.match(r"(multi_compile|shader_feature)(_local)?(_vertex|_fragment)?$", w):
            alts = ["" if set(k) == {"_"} else k for k in rest]
            if len(alts) == 1 and w.startswith("shader_feature"):
                alts = [""] + alts
            sets.append(alts)
    return sets


def parse(text, path=""):
    blocks = []

    def keep(m):
        blocks.append((m.group(1), m.group(2)))
        return f"\n@{len(blocks) - 1}@\n"

    # Take the HLSL out first: its braces are none of our business.
    text = re.sub(r"\b(HLSLINCLUDE|HLSLPROGRAM)\b(.*?)\bENDHLSL\b", keep, text, flags=re.S)
    r = _Reader(_strip_comments(text))
    if r.next() != "Shader":
        raise ShaderLabError(f"{path}: not a shader")
    sh = Shader(r.next().strip('"'), path, {}, {}, [])
    r.expect("{")
    include, state0 = [], {}

    def hlsl(tok):
        return blocks[int(tok.strip("@"))]

    def read_pass(include_here, base_state):
        p = Pass(state=dict(base_state))
        r.expect("{")
        while r.peek() != "}":
            t = r.next()
            if t == "Name":
                p.name = r.next().strip('"')
            elif t == "Tags":
                p.tags = _tags(r)
            elif t == "Stencil":
                r.skip_block()
            elif t.startswith("@"):
                kind, src = hlsl(t)
                p.source = "\n".join(include_here) + "\n" + src
            elif t.lower() in _STATE_WORDS:
                _state(r, t, p.state)
            else:
                raise ShaderLabError(f"{path}: unexpected {t!r} in a pass")
        r.next()
        for what in ("vertex", "fragment"):
            m = re.search(rf"^\s*#pragma\s+{what}\s+(\w+)", p.source, re.M)
            if not m:
                raise ShaderLabError(f"{path}: pass {p.name!r} has no #pragma {what}")
            setattr(p, what, m.group(1))
        m = re.search(r"^\s*#pragma\s+target\s+([\d.]+)", p.source, re.M)
        if m:
            p.target = float(m.group(1))
        p.keyword_sets = _keywords(p.source)
        return p

    seen_sub = False
    while r.peek() != "}":
        t = r.next()
        if t is None:
            raise ShaderLabError(f"{path}: unexpected end")
        if t == "Properties":
            sh.properties = _properties(r)
        elif t.startswith("@"):
            include.append(hlsl(t)[1])
        elif t == "SubShader":
            if seen_sub:            # Unity takes the first one the platform supports; ours all have exactly one
                r.skip_block()
                continue
            seen_sub = True
            r.expect("{")
            while r.peek() != "}":
                t = r.next()
                if t == "Tags":
                    sh.tags = _tags(r)
                elif t == "Pass":
                    sh.passes.append(read_pass(include, state0))
                elif t.startswith("@"):
                    include.append(hlsl(t)[1])
                elif t == "UsePass":
                    r.line()
                elif t.lower() in _STATE_WORDS:
                    _state(r, t, state0)
                else:
                    raise ShaderLabError(f"{path}: unexpected {t!r} in SubShader")
            r.next()
        elif t in ("Fallback", "FallBack", "CustomEditor"):
            r.line()
        else:
            raise ShaderLabError(f"{path}: unexpected {t!r}")
    return sh
