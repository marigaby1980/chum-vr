"""ctypes front end for native.cpp. Compiles it on first use (needs g++)."""
import ctypes as C, hashlib, os, subprocess, tempfile
from pathlib import Path
import numpy as np

_src = Path(__file__).with_name("native.cpp")


def _load():
    out = Path(tempfile.gettempdir()) / f"chum-native-{hashlib.sha1(_src.read_bytes()).hexdigest()[:12]}.so"
    if not out.exists():
        tmp = out.with_suffix(f".{os.getpid()}.tmp")
        subprocess.run(["g++", "-O3", "-march=native", "-ffast-math", "-fopenmp", "-shared", "-fPIC", str(_src), "-o", str(tmp)], check=True)
        tmp.replace(out)
    L = C.CDLL(str(out))
    L.bvh_build.restype = C.c_void_p
    L.decimate.restype = L.decimate_uv.restype = C.c_int
    return L


_L = _load()
_f = lambda a: a.ctypes.data_as(C.POINTER(C.c_float))
_i = lambda a: a.ctypes.data_as(C.POINTER(C.c_int32))


def f32(a, shape=None):
    a = np.ascontiguousarray(a, np.float32)
    return a if shape is None else np.ascontiguousarray(np.broadcast_to(a, shape))


def fbm(P, freq=1.0, octaves=4, seed=0, mode="fbm", lac=2.03, gain=0.5):
    """Gradient noise summed over octaves: fbm and billow are about -1..1, ridged is 0..1 with sharp crests."""
    P = f32(P); out = np.empty(len(P), np.float32)
    _L.fbm3(C.c_int64(len(P)), _f(P), C.c_float(freq), octaves, C.c_float(lac), C.c_float(gain), C.c_uint32(seed), {"fbm": 0, "ridged": 1, "billow": 2}[mode], _f(out))
    return out


def worley(P, freq=1.0, jitter=1.0, seed=0, nearest=False):
    """Distances to the nearest and second nearest scattered point, and a random id 0..1 of the nearest."""
    P = f32(P); n = len(P); a, b, i = (np.empty(n, np.float32) for _ in range(3)); q = np.empty((n, 3), np.float32) if nearest else None
    _L.worley3(C.c_int64(n), _f(P), C.c_float(freq), C.c_float(jitter), C.c_uint32(seed), _f(a), _f(b), _f(i), _f(q) if nearest else None)
    return (a, b, i, q) if nearest else (a, b, i)


def seeds(P, S, w=None):
    P, S = f32(P), f32(S); w = f32(np.ones(len(S)) if w is None else w); n = len(P)
    a, b, i = np.empty(n, np.float32), np.empty(n, np.float32), np.empty(n, np.int32)
    _L.seeds3(C.c_int64(n), _f(P), len(S), _f(S), _f(w), _f(a), _f(b), _i(i))
    return a, b, i


def polyline(P, Q):
    """Distance to a polyline and position along it, 0..1."""
    P, Q = f32(P), f32(Q); n = len(P); d, t = np.empty(n, np.float32), np.empty(n, np.float32)
    _L.polyline3(C.c_int64(n), _f(P), len(Q), _f(Q), _f(d), _f(t))
    return d, t


class BVH:
    def __init__(self, V, F, group=None):
        self.V, self.F = f32(V), np.ascontiguousarray(F, np.int32)
        g = None if group is None else np.ascontiguousarray(np.broadcast_to(group, len(self.F)), np.int32)
        self.h = C.c_void_p(_L.bvh_build(_f(self.V), _i(self.F), len(self.F), None if g is None else _i(g)))

    def __del__(self):
        if getattr(self, "h", None): _L.bvh_free(self.h); self.h = None

    def cast(self, O, D, tmax=1e9, mask=None, cull=False):
        """First hit of each ray: distance, triangle (-1 = miss), barycentric (b1, b2)."""
        O, D = f32(O), f32(D); n = len(O); tm = f32(tmax, (n,)); m = None if mask is None else np.ascontiguousarray(np.broadcast_to(mask, n), np.int32)
        t, k, uv = np.empty(n, np.float32), np.empty(n, np.int32), np.empty((n, 2), np.float32)
        _L.bvh_cast(self.h, C.c_int64(n), _f(O), _f(D), _f(tm), None if m is None else _i(m), int(cull), _f(t), _i(k), _f(uv))
        return t, k, uv

    def ao(self, P, N, rays=32, maxd=0.2, bias=1e-4, mask=-1):
        P, N = f32(P), f32(N); a = np.empty(len(P), np.float32)
        _L.bvh_ao(self.h, C.c_int64(len(P)), _f(P), _f(N), rays, C.c_float(maxd), C.c_float(bias), mask, _f(a))
        return a

    def nearest(self, P, maxd=1e9, mask=-1):
        P = f32(P); n = len(P); k, b, d = np.empty(n, np.int32), np.empty((n, 2), np.float32), np.empty(n, np.float32)
        _L.bvh_nearest(self.h, C.c_int64(n), _f(P), C.c_float(min(maxd, 1e15)), mask, _i(k), _f(b), _f(d))
        return k, b, d


def interp(A, F, tri, bary):
    """Per-vertex data A at barycentric points of triangles."""
    f = F[tri]; b1, b2 = bary[:, 0], bary[:, 1]; b0 = 1 - b1 - b2
    if A.ndim > 1: b0, b1, b2 = b0[:, None], b1[:, None], b2[:, None]
    return A[f[:, 0]] * b0 + A[f[:, 1]] * b1 + A[f[:, 2]] * b2


def interp_corner(A, tri, bary):
    """Per-corner data A (faces, 3, k)."""
    b1, b2 = bary[:, 0:1], bary[:, 1:2]; a = A[tri]
    return a[:, 0] * (1 - b1 - b2) + a[:, 1] * b1 + a[:, 2] * b2


def uv_raster(uvc, res, pad=1.0):
    uvc = f32(uvc); t, b = np.empty((res, res), np.int32), np.empty((res, res, 2), np.float32)
    _L.uv_raster(len(uvc), _f(uvc), res, C.c_float(pad), _i(t), _f(b))
    return t, b


def decimate(V, F, target, importance=None, locked=None):
    """Quadric edge collapse. importance > 1 keeps more detail there. Returns V, F and the old->new vertex map."""
    V, F = f32(V).copy(), np.array(F, np.int32, order="C"); vm = np.empty(len(V), np.int32)
    imp = None if importance is None else f32(importance); lk = None if locked is None else np.ascontiguousarray(locked, np.uint8)
    m = _L.decimate(len(V), _f(V), len(F), _i(F), None if imp is None else _f(imp), None if lk is None else lk.ctypes.data_as(C.POINTER(C.c_uint8)), int(target), _i(vm))
    F = F[:m]; used, inv = np.unique(F, return_inverse=True); back = np.full(len(V), -1); back[used] = np.arange(len(used))
    return V[used], inv.reshape(-1, 3).astype(np.int32), back[vm]


def decimate_uv(V, F, uvc, target, importance=None):
    """LOD by collapsing vertices onto neighbours without breaking uv seams. Returns F, uvc that still index V."""
    V = f32(V); key = np.concatenate([F.reshape(-1, 1), np.round(uvc.reshape(-1, 2) * 65536).astype(np.int64)], 1); u, first, w = np.unique(key, axis=0, return_index=True, return_inverse=True)
    F = np.array(F, np.int32, order="C"); w = np.ascontiguousarray(w.reshape(-1, 3), np.int32); uv = uvc.reshape(-1, 2)[first]; imp = None if importance is None else f32(importance)
    m = _L.decimate_uv(len(V), _f(V), len(F), _i(F), _i(w), None if imp is None else _f(imp), int(target)); return F[:m].copy(), uv[w[:m]]
