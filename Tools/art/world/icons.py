"""The interface icons: bold white silhouettes, drawn as 2D distance fields so overlapping parts can be parted by an even gap.
Grid is 64 x 64, y down. Run: python3 icons.py [sheet.png]"""
import sys
from contextlib import contextmanager
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

OUT = Path(__file__).resolve().parents[3] / "Assets/Chum/Resources/Chum/Textures/Icons"
SIZE, SS = 128, 6
_g = (np.arange(SIZE * SS) + 0.5) / (SIZE * SS) * 64
X, Y = np.meshgrid(_g, _g)
G = 3.6  # the gap that parts one shape from the next; survives down to 1 cm on a board


class S:
    """A shape as signed distance: | joins, - cuts, & keeps the overlap, a.over(b) lays b on top of a with a gap round it."""
    def __init__(s, d): s.d = d
    def __or__(s, o): return S(np.minimum(s.d, o.d))
    def __and__(s, o): return S(np.maximum(s.d, o.d))
    def __sub__(s, o): return S(np.maximum(s.d, -o.d))
    def grow(s, k): return S(s.d - k)
    def ring(s, w): return S(np.abs(s.d) - w / 2)
    def over(s, o, gap=G): return (s - o.grow(gap)) | o


@contextmanager
def turn(deg, x=32, y=32, k=1.0, dx=0, dy=0):
    """Draw inside a frame turned clockwise about (x, y), scaled by k and moved."""
    global X, Y
    old = X, Y; a = np.radians(deg); u, v = (X - x - dx) / k, (Y - y - dy) / k
    X, Y = u * np.cos(a) + v * np.sin(a) + x, -u * np.sin(a) + v * np.cos(a) + y
    try: yield
    finally: X, Y = old


def C(x, y, r): return S(np.hypot(X - x, Y - y) - r)
def E(x, y, rx, ry): k = np.hypot((X - x) / rx, (Y - y) / ry); g = np.hypot((X - x) / rx ** 2, (Y - y) / ry ** 2); return S(k * (k - 1) / np.maximum(g, 1e-6))
def B(x, y, w, h, r=1.5): u, v = np.abs(X - x) - w / 2 + r, np.abs(Y - y) - h / 2 + r; return S(np.hypot(np.maximum(u, 0), np.maximum(v, 0)) + np.minimum(np.maximum(u, v), 0) - r)


def P(pts, r=1.2):
    """Filled polygon with corners rounded outwards by r."""
    p = np.asarray(pts, float); d = np.full_like(X, 1e9); inside = np.zeros(X.shape, bool)
    for a, b in zip(p, np.roll(p, -1, 0)):
        e = b - a; t = np.clip(((X - a[0]) * e[0] + (Y - a[1]) * e[1]) / max(e @ e, 1e-9), 0, 1); d = np.minimum(d, np.hypot(X - a[0] - t * e[0], Y - a[1] - t * e[1]))
        c = (a[1] <= Y) != (b[1] <= Y); inside ^= c & (X < a[0] + (Y - a[1]) * e[0] / (e[1] if e[1] else 1e-9))
    return S(np.where(inside, -d, d) - r)


def L(pts, w):
    """Stroke with round ends; w may be a list, one width per point."""
    p = np.asarray(pts, float); w = np.broadcast_to(np.asarray(w, float), len(p)); d = np.full_like(X, 1e9)
    for a, b, wa, wb in zip(p[:-1], p[1:], w[:-1], w[1:]):
        e = b - a; t = np.clip(((X - a[0]) * e[0] + (Y - a[1]) * e[1]) / max(e @ e, 1e-9), 0, 1); d = np.minimum(d, np.hypot(X - a[0] - t * e[0], Y - a[1] - t * e[1]) - (wa + (wb - wa) * t) / 2)
    return S(d)


def Q(a, b, c, w0, w1, n=14, belly=0.0):
    """Quadratic curve stroke from a over b to c; belly fattens the middle."""
    t = np.linspace(0, 1, n)[:, None]; p = (1 - t) ** 2 * np.array(a) + 2 * t * (1 - t) * np.array(b) + t * t * np.array(c); t = t[:, 0]
    return L(p, w0 + (w1 - w0) * t + belly * np.sin(np.pi * t))


def A(x, y, r, w, a0, a1, n=24): t = np.radians(np.linspace(a0, a1, n)); return L(np.stack([x + r * np.cos(t), y + r * np.sin(t)], 1), w)
def closed(pts, n=10):
    """Smooth closed outline through points (Catmull-Rom)."""
    p = np.asarray(pts, float); t = np.linspace(0, 1, n, endpoint=False)[:, None]; o = []
    for i in range(len(p)): a, b, c, d = p[i - 1], p[i], p[(i + 1) % len(p)], p[(i + 2) % len(p)]; o.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3))
    return np.concatenate(o)


def star(x, y, r, k=0.30): t = np.arange(8) * np.pi / 4 - np.pi / 2; q = np.where(np.arange(8) % 2 == 0, r, r * k); return P(np.stack([x + q * np.cos(t), y + q * np.sin(t)], 1), 0.9)
def flame(): return P(closed([(33, 2), (35, 13), (46, 23), (50, 34), (44, 46), (32, 50), (20, 46), (14, 35), (19, 24), (23, 28), (26, 14)]), 0.3) - P(closed([(33, 25), (39, 36), (37, 44), (31, 46), (26, 42), (27, 35)]), 0.2)
def arrow(): return L([(54, 32), (15, 32)], 10.5) | L([(31, 13), (12, 32), (31, 51)], 10.5)


def mic(): return B(32, 21, 21, 35, 10.5) | (A(32, 26, 19.5, 6.5, 8, 172)) | B(32, 52, 7, 12) | B(32, 58.5, 27, 6.5, 3)
def hammer(): return B(32, 39, 8.5, 46, 4).over(P([(11, 6), (44, 6), (53, 13), (53, 17), (44, 24), (11, 24)], 2), 0) - L([(23, 2), (23, 28)], 2.8)
def spear(): return (B(32, 37, 6.2, 54, 3)).over(P([(32, -7), (40, 13), (41.5, 23), (35, 18.5), (29, 18.5), (22.5, 23), (24, 13)], 0.9), 0) - L([(25, 26.6), (39, 24.6)], 2.4)


def icons():
    yield "weight", C(32, 16, 9.8).ring(7) | P([(20, 27), (44, 27), (52, 54), (12, 54)], 4)
    t = np.linspace(0, 2 * np.pi, 80, endpoint=False); yield "health", P(np.stack([32 + 1.62 * 16 * np.sin(t) ** 3, 29.5 - 1.62 * (13 * np.cos(t) - 5 * np.cos(2 * t) - 2 * np.cos(3 * t) - np.cos(4 * t))], 1), 1)
    with turn(-45): m = P(closed([(32, 0), (46, 6), (50, 20), (43, 34), (36, 41), (28, 41), (21, 34), (14, 20), (18, 6)]), 0.4) - A(32, 19, 10.5, 4, 195, 262); h = (B(32, 50, 8, 18, 1) | C(26.5, 60, 6) | C(37.5, 60, 6))
    yield "hunger", h.over(m, 3)
    a = np.linspace(-0.52, np.pi + 0.52, 40); yield "thirst", P(np.concatenate([[(32, 4)], np.stack([32 + 18.5 * np.cos(a), 41 + 18.5 * np.sin(a)], 1)]), 1) - A(32, 41, 11, 4.6, 95, 175)
    yield "danger", P([(32, 11), (54.5, 51), (9.5, 51)], 7) - L([(32, 21), (32, 35)], [8.4, 6]) - C(32, 46, 4.3)
    yield "time", C(32, 32, 25).ring(8) | L([(32, 18), (32, 33), (41.5, 39)], 6.4)
    with turn(42, k=0.9, dx=-2.5, dy=5):
        h = P(closed([(37, 7), (28, 8.5), (18, 3), (9, 1), (4.5, 16), (9, 31), (18, 28), (28, 23), (37, 24.5)]), 0.5); hd = B(34, 34, 8.6, 62, 4)
        yield "tools", h.over(hd, 3.0) | (B(34, 16, 17, 3.4, 1.4) | B(34, 22.4, 17, 3.4, 1.4) | B(34, 9.6, 17, 3.4, 1.4))
    with turn(42): a = spear()
    with turn(-42): b = spear()
    yield "weapons", a.over(b, 3.2)
    c = (33, 21); fr = Q(c, (22, 8), (7, 22), 4, 1.5, belly=7) | Q(c, (28, 20), (15, 37), 4, 1.5, belly=6) | Q(c, (30, 5), (20, 3), 3, 1.5, belly=6) | Q(c, (40, 4), (51, 6), 3, 1.5, belly=6) | Q(c, (47, 10), (59, 25), 4, 1.5, belly=7) | Q(c, (42, 20), (49, 38), 4, 1.5, belly=6)
    yield "survival", ((fr | Q((33, 21), (36, 38), (28, 56), 6, 10.5)) | C(28.5, 27, 4) | C(38, 27.5, 4)).over(E(31, 60, 25, 8.5) & B(32, 54, 60, 12, 0), 3)
    lg = lambda x, y: C(x, y, 13) - C(x, y, 7.6).ring(2.9)
    yield "materials", lg(32, 17) | lg(17, 44) | lg(47, 44)
    v = P(closed([(15, 8), (24, 5), (27, 13), (32, 16), (37, 13), (40, 5), (49, 8), (47, 24), (53, 33), (53, 57), (32, 59), (11, 57), (11, 33), (17, 24)], 8), 0.6)
    yield "gear", (v - L([(32, 14), (32, 64)], 3.6)).over(B(32, 35, 23, 6.4, 2) | B(32, 47.5, 23, 6.4, 2), 2.6)
    yield "pack", ((A(32, 13, 7.5, 5.5, 180, 360) | B(32, 35, 38, 45, 11)) - L([(10, 28.5), (54, 28.5)], 3.4) - B(32, 46, 21, 14, 3).ring(3.2) | B(32, 29.5, 7.5, 10, 2)) | B(7.5, 43, 7, 19, 3) | B(56.5, 43, 7, 19, 3)
    with turn(40, k=0.95, dx=1.5, dy=3): h = hammer()
    yield "craft", h | star(13.5, 15, 11) | star(51.5, 48, 9.5)
    r = lambda *p: P(p, 1.0)
    yield "build", r((32, 5), (54, 16), (32, 27), (10, 16)) | r((8, 21.5), (29, 32), (29, 57.5), (8, 47)) | r((56, 21.5), (35, 32), (35, 57.5), (56, 47))
    yield "lock", ((A(32, 22, 12.5, 7.4, 180, 360) | B(19.5, 27, 7.4, 14, 0.2) | B(44.5, 27, 7.4, 14, 0.2)) | B(32, 44, 43, 31, 6)) - C(32, 41, 5) - L([(32, 42), (32, 51)], [4.4, 6])
    with turn(0, k=0.92, dy=-2.6): fl = flame()
    lo = L([(9, 49), (55, 59)], 7.6); yield "station_campfire", (fl - L([(8, 49), (56, 60)], 14) - L([(56, 49), (8, 60)], 14)) | lo.over(L([(55, 49), (9, 59)], 7.6), 2.6)
    yield "station_workbench", B(32, 29.5, 60, 9, 2) | L([(14, 34), (10, 58)], 8.6) | L([(50, 34), (54, 58)], 8.6) | B(32, 47, 40, 5.4, 1) | (P([(13, 6), (25, 3.5), (28.5, 20), (16.5, 22.5)], 1.4) | L([(24, 13), (52, 6.5)], 7))
    yield "station_forge", P(closed([(3, 17), (14, 21), (24, 29), (25, 37), (15, 46)], 1).tolist() + [(12, 48), (12, 55), (52, 55), (52, 48), (49, 46), (40, 38), (41, 30), (59, 24), (59, 11), (20, 11), (20, 15)], 1.6)
    yield "plus", B(32, 32, 50, 14.5, 4) | B(32, 32, 14.5, 50, 4)
    yield "minus", B(32, 32, 50, 14.5, 4)
    with turn(45): yield "close", B(32, 32, 58, 13.5, 4) | B(32, 32, 13.5, 58, 4)
    yield "back", arrow()
    with turn(90): yield "up", arrow()
    yield "play", P([(18, 13), (18, 51), (51, 32)], 5.5)
    yield "check", L([(10, 34), (25.5, 49), (54, 16)], 12)
    yield "mic", mic()
    yield "mic_muted", mic().over(L([(9, 6), (55, 58)], 7.5), 3.8)
    yield "host", (L([(32, 27), (21.5, 58)], 6.8) | L([(32, 27), (42.5, 58)], 6.8) | L([(26, 48), (38, 48)], 5.4)).over(C(32, 23, 6.6), 2.6) | A(32, 23, 14.8, 6, -44, 44) | A(32, 23, 14.8, 6, 136, 224) | A(32, 23, 25.4, 6, -44, 44) | A(32, 23, 25.4, 6, 136, 224)
    yield "join", L([(36, 9), (55, 9), (55, 55), (36, 55)], 8.6) | L([(8, 32), (37, 32)], 9.5) | L([(24, 16), (40, 32), (24, 48)], 9.5)
    yield "lan", B(32, 13, 23, 18, 3) | B(13.5, 51, 22, 18, 3) | B(50.5, 51, 22, 18, 3) | L([(32, 20), (32, 32)], 5.6) | L([(13.5, 44), (13.5, 32), (50.5, 32), (50.5, 44)], 5.6)
    g = C(32, 32, 20.5)
    for i in range(8):
        with turn(i * 45): g = g | P([(27.8, 6), (36.2, 6), (39, 16), (25, 16)], 1.6)
    yield "settings", g - C(32, 32, 9)
    yield "skull", (P(closed([(32, 4), (47, 8), (55, 21), (53, 34), (44, 42), (43, 57), (32, 59), (21, 57), (20, 42), (11, 34), (9, 21), (17, 8)]), 0.4) - E(22.5, 28, 6.8, 7.6) - E(41.5, 28, 6.8, 7.6) - P([(32, 36), (35, 42), (29, 42)], 1)) - L([(27, 50), (27, 64)], 2.8) - L([(32, 50), (32, 64)], 2.8) - L([(37, 50), (37, 64)], 2.8)
    w = np.linspace(0, 1, 30); yield "raft", P([(27, 5), (27, 35), (6, 35)], 1.4) | P([(38, 11), (56, 35), (38, 35)], 1.4) | B(32.5, 23, 5, 42, 1) | B(32, 45, 58, 9.4, 4.7) | L(np.stack([4 + 56 * w, 57.5 + 2.6 * np.cos(w * 6 * np.pi)], 1), 5.4)
    yield "hand", P(closed([(20, 32), (34, 27), (49, 32), (50, 47), (43, 58), (28, 59), (18, 50)]), 1) | L([(24.5, 38), (20, 12)], 11.6) | L([(35, 34), (35.5, 7.5)], 11.8) | L([(45.5, 38), (51, 13)], 11.4) | L([(24, 51), (7.5, 34)], 11.2)
    with turn(48, k=0.98, dx=0, dy=0):
        pr = [(0, -3), (3.6, 4), (2.8, 6), (8, 11), (6.6, 13.5), (13, 20), (11, 22.5), (20.5, 30), (21, 37), (15, 48), (7, 57), (3, 66)]
        body = P([(32 + a, b) for a, b in pr] + [(32 - a, b) for a, b in pr[:0:-1]], 0.8); body = body | C(12.5, 29, 4.2) | C(51.5, 29, 4.2)
        yield "conch", body - L([(20, 9), (44, 3.4)], 2.6) - L([(16, 17.6), (48, 11)], 2.8) - L([(10, 27.4), (54, 19)], 3) - Q((40, 33), (24, 44), (32.5, 62), 5.5, 1.4, belly=3.4)
    with turn(45): yield "repair", (C(32, 13.5, 15.5) | B(32, 36, 11.5, 34, 2) | C(32, 53.5, 10.5)) - B(32, 4, 10.6, 27, 3) - C(32, 53.5, 4.3)


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True); done = []
    for name, s in icons():
        a = np.clip(0.5 - s.d * SIZE * SS / 64, 0, 1).reshape(SIZE, SS, SIZE, SS).mean((1, 3)); im = np.full((SIZE, SIZE, 4), 255, np.uint8); im[..., 3] = np.round(a * 255); Image.fromarray(im).save(OUT / f"icon_{name}.png", optimize=True); done.append((name, a))
        if a[0].max() + a[-1].max() + a[:, 0].max() + a[:, -1].max() > 0.05: print("touches the edge:", name)
    print(len(done), "icons")
    if len(sys.argv) > 1: # big, and at the 40 and 22 pixels a headset gives them
        W = 9; o = Image.new("RGB", (W * 176, (len(done) + W - 1) // W * 172), (16, 32, 43)); d = ImageDraw.Draw(o)
        for i, (n, a) in enumerate(done):
            x, y = i % W * 176, i // W * 172; m = Image.fromarray((a * 255).astype(np.uint8))
            for s, dx, dy in ((112, 4, 6), (36, 124, 10), (22, 131, 60)): r = m.resize((s, s), Image.LANCZOS); o.paste(Image.new("RGB", (s, s), (243, 235, 221)), (x + dx, y + dy), r)
            d.text((x + 6, y + 126), n, fill=(143, 166, 168))
        o.save(sys.argv[1])
