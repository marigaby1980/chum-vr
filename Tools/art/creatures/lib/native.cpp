// Number crunching for the creature pipeline: noise, ray casting for bakes and ambient occlusion, UV rasterising,
// quadric decimation. Compiled on demand by native.py and called through ctypes on numpy arrays.
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <cstring>
#include <queue>
#include <vector>
#include <omp.h>

#define API extern "C"
typedef size_t zt;

// ---------------------------------------------------------------- noise
static inline uint32_t hash3(int32_t x, int32_t y, int32_t z, uint32_t s) {
    uint32_t h = s * 0x27d4eb2du + 0x165667b1u;
    h ^= (uint32_t)x * 0x9E3779B1u; h = (h ^ (h >> 15)) * 0x85EBCA77u;
    h ^= (uint32_t)y * 0xC2B2AE3Du; h = (h ^ (h >> 13)) * 0x27D4EB2Fu;
    h ^= (uint32_t)z * 0x165667B1u; h = (h ^ (h >> 16)) * 0x9E3779B1u;
    return h ^ (h >> 15);
}
static inline float grad(uint32_t h, float x, float y, float z) {
    h &= 15; float u = h < 8 ? x : y, v = h < 4 ? y : (h == 12 || h == 14 ? x : z);
    return ((h & 1) ? -u : u) + ((h & 2) ? -v : v);
}
static inline float fade(float t) { return t * t * t * (t * (t * 6 - 15) + 10); }
static inline float mix(float a, float b, float t) { return a + (b - a) * t; }
static float gnoise(float x, float y, float z, uint32_t s) {
    int xi = (int)floorf(x), yi = (int)floorf(y), zi = (int)floorf(z);
    float fx = x - xi, fy = y - yi, fz = z - zi, u = fade(fx), v = fade(fy), w = fade(fz);
    float n[8];
    for (int i = 0; i < 8; i++) { int a = i & 1, b = (i >> 1) & 1, c = i >> 2; n[i] = grad(hash3(xi + a, yi + b, zi + c, s), fx - a, fy - b, fz - c); }
    return mix(mix(mix(n[0], n[1], u), mix(n[2], n[3], u), v), mix(mix(n[4], n[5], u), mix(n[6], n[7], u), v), w);
}
// mode 0 fbm, 1 ridged (sharp crests), 2 billow (sharp valleys)
API void fbm3(int64_t n, const float *p, float freq, int oct, float lac, float gain, uint32_t seed, int mode, float *out) {
#pragma omp parallel for schedule(static, 4096)
    for (int64_t i = 0; i < n; i++) {
        float x = p[3 * i] * freq, y = p[3 * i + 1] * freq, z = p[3 * i + 2] * freq, a = 1, sum = 0, norm = 0, prev = 1;
        for (int o = 0; o < oct; o++) {
            float v = gnoise(x, y, z, seed + 131 * o);
            if (mode == 1) { v = 1 - fabsf(v); v = v * v * prev; prev = std::min(1.f, v * 1.6f); }
            else if (mode == 2) v = fabsf(v) * 2 - 1;
            sum += v * a; norm += a; a *= gain;
            float nx = (0.36f * x + 0.48f * y - 0.8f * z) * lac + 3.1f, ny = (-0.8f * x + 0.6f * y) * lac + 7.7f, nz = (0.48f * x + 0.64f * y + 0.6f * z) * lac - 1.9f;
            x = nx; y = ny; z = nz;
        }
        out[i] = sum / norm;
    }
}
API void worley3(int64_t n, const float *p, float freq, float jitter, uint32_t seed, float *f1, float *f2, float *id, float *nearest) {
#pragma omp parallel for schedule(static, 2048)
    for (int64_t i = 0; i < n; i++) {
        float x = p[3 * i] * freq, y = p[3 * i + 1] * freq, z = p[3 * i + 2] * freq;
        int xi = (int)floorf(x), yi = (int)floorf(y), zi = (int)floorf(z);
        float a = 1e9f, b = 1e9f, bx = 0, by = 0, bz = 0; uint32_t bid = 0;
        for (int dz = -1; dz <= 1; dz++) for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) {
            uint32_t h = hash3(xi + dx, yi + dy, zi + dz, seed);
            float cx = xi + dx + 0.5f + jitter * ((h & 1023) / 1023.f - 0.5f), cy = yi + dy + 0.5f + jitter * (((h >> 10) & 1023) / 1023.f - 0.5f),
                  cz = zi + dz + 0.5f + jitter * (((h >> 20) & 1023) / 1023.f - 0.5f);
            float d = (cx - x) * (cx - x) + (cy - y) * (cy - y) + (cz - z) * (cz - z);
            if (d < a) { b = a; a = d; bid = h; bx = cx; by = cy; bz = cz; } else if (d < b) b = d;
        }
        f1[i] = sqrtf(a) / freq; f2[i] = sqrtf(b) / freq;
        if (id) id[i] = ((bid * 2654435761u) >> 8) / 16777216.f;
        if (nearest) { nearest[3 * i] = bx / freq; nearest[3 * i + 1] = by / freq; nearest[3 * i + 2] = bz / freq; }
    }
}
// Nearest and second nearest of a set of explicit seed points (plates with hand-placed centres). w scales distance per seed.
API void seeds3(int64_t n, const float *p, int m, const float *s, const float *w, float *f1, float *f2, int32_t *id) {
#pragma omp parallel for schedule(static, 2048)
    for (int64_t i = 0; i < n; i++) {
        float a = 1e9f, b = 1e9f; int k = 0;
        for (int j = 0; j < m; j++) {
            float dx = p[3 * i] - s[3 * j], dy = p[3 * i + 1] - s[3 * j + 1], dz = p[3 * i + 2] - s[3 * j + 2], d = sqrtf(dx * dx + dy * dy + dz * dz) * w[j];
            if (d < a) { b = a; a = d; k = j; } else if (d < b) b = d;
        }
        f1[i] = a; f2[i] = b; id[i] = k;
    }
}
// Distance to a polyline and the parameter along it (0..1).
API void polyline3(int64_t n, const float *p, int m, const float *q, float *dist, float *t) {
    std::vector<float> acc(m, 0.f);
    for (int j = 1; j < m; j++) { float dx = q[3 * j] - q[3 * j - 3], dy = q[3 * j + 1] - q[3 * j - 2], dz = q[3 * j + 2] - q[3 * j - 1]; acc[j] = acc[j - 1] + sqrtf(dx * dx + dy * dy + dz * dz); }
    float L = std::max(acc[m - 1], 1e-9f);
#pragma omp parallel for schedule(static, 2048)
    for (int64_t i = 0; i < n; i++) {
        float best = 1e18f, bt = 0;
        for (int j = 0; j + 1 < m; j++) {
            const float *a = q + 3 * j, *b = a + 3;
            float ex = b[0] - a[0], ey = b[1] - a[1], ez = b[2] - a[2], px = p[3 * i] - a[0], py = p[3 * i + 1] - a[1], pz = p[3 * i + 2] - a[2];
            float ee = ex * ex + ey * ey + ez * ez, h = ee > 0 ? std::min(1.f, std::max(0.f, (px * ex + py * ey + pz * ez) / ee)) : 0;
            float dx = px - ex * h, dy = py - ey * h, dz = pz - ez * h, d = dx * dx + dy * dy + dz * dz;
            if (d < best) { best = d; bt = (acc[j] + h * (acc[j + 1] - acc[j])) / L; }
        }
        dist[i] = sqrtf(best); t[i] = bt;
    }
}

// ---------------------------------------------------------------- BVH
struct Node { float lo[3]; int32_t a; float hi[3]; int32_t n; };
struct BVH { std::vector<Node> nodes; std::vector<float> tv; std::vector<int32_t> id, grp; std::atomic<int> used; };

struct Prim { float lo[3], hi[3], c[3]; int32_t i; };
static void build_node(BVH *b, std::vector<Prim> &P, int ni, int s, int e) {
    Node &N = b->nodes[ni];
    float lo[3] = {1e30f, 1e30f, 1e30f}, hi[3] = {-1e30f, -1e30f, -1e30f}, cl[3] = {1e30f, 1e30f, 1e30f}, ch[3] = {-1e30f, -1e30f, -1e30f};
    for (int i = s; i < e; i++) for (int k = 0; k < 3; k++) {
        lo[k] = std::min(lo[k], P[i].lo[k]); hi[k] = std::max(hi[k], P[i].hi[k]); cl[k] = std::min(cl[k], P[i].c[k]); ch[k] = std::max(ch[k], P[i].c[k]);
    }
    memcpy(N.lo, lo, 12); memcpy(N.hi, hi, 12);
    int cnt = e - s, ax = 0; for (int k = 1; k < 3; k++) if (ch[k] - cl[k] > ch[ax] - cl[ax]) ax = k;
    float ext = ch[ax] - cl[ax];
    if ((cnt <= 4 || ext < 1e-12f) && cnt <= 16) { N.a = s; N.n = cnt; return; }
    int mid = s + cnt / 2;
    const int B = 16; float bestc = 1e30f; int bestb = -1;
    if (ext >= 1e-12f) {
        int bc[B] = {0}; float bl[B][3], bh[B][3]; for (int i = 0; i < B; i++) for (int k = 0; k < 3; k++) { bl[i][k] = 1e30f; bh[i][k] = -1e30f; }
        float sc = B * 0.9999f / ext;
        for (int i = s; i < e; i++) { int q = (int)((P[i].c[ax] - cl[ax]) * sc); bc[q]++; for (int k = 0; k < 3; k++) { bl[q][k] = std::min(bl[q][k], P[i].lo[k]); bh[q][k] = std::max(bh[q][k], P[i].hi[k]); } }
        float la[B], ra[B]; int lc[B], rc[B]; float l[3] = {1e30f, 1e30f, 1e30f}, h[3] = {-1e30f, -1e30f, -1e30f}; int c = 0;
        auto area = [](float *l, float *h) { float x = h[0] - l[0], y = h[1] - l[1], z = h[2] - l[2]; return x < 0 ? 0.f : x * y + y * z + z * x; };
        for (int i = 0; i < B; i++) { c += bc[i]; for (int k = 0; k < 3; k++) { l[k] = std::min(l[k], bl[i][k]); h[k] = std::max(h[k], bh[i][k]); } la[i] = area(l, h); lc[i] = c; }
        for (int k = 0; k < 3; k++) { l[k] = 1e30f; h[k] = -1e30f; }
        c = 0;
        for (int i = B - 1; i >= 0; i--) { c += bc[i]; for (int k = 0; k < 3; k++) { l[k] = std::min(l[k], bl[i][k]); h[k] = std::max(h[k], bh[i][k]); } ra[i] = area(l, h); rc[i] = c; }
        for (int i = 0; i + 1 < B; i++) if (lc[i] && rc[i + 1]) { float cost = la[i] * lc[i] + ra[i + 1] * rc[i + 1]; if (cost < bestc) { bestc = cost; bestb = i; } }
        if (bestb >= 0) mid = (int)(std::partition(P.begin() + s, P.begin() + e, [&](const Prim &p) { return (int)((p.c[ax] - cl[ax]) * sc) <= bestb; }) - P.begin());
    }
    if (mid <= s || mid >= e) mid = s + cnt / 2;
    int L = b->used.fetch_add(2); N.a = L; N.n = 0;
    if (cnt > 20000) {
#pragma omp task shared(P)
        build_node(b, P, L, s, mid);
#pragma omp task shared(P)
        build_node(b, P, L + 1, mid, e);
#pragma omp taskwait
    } else { build_node(b, P, L, s, mid); build_node(b, P, L + 1, mid, e); }
}
API void *bvh_build(const float *v, const int32_t *f, int nf, const int32_t *grp) {
    BVH *b = new BVH; std::vector<Prim> P(nf);
#pragma omp parallel for
    for (int i = 0; i < nf; i++) { P[i].i = i; for (int k = 0; k < 3; k++) { float a = v[3 * (zt)f[3 * (zt)i] + k], c = v[3 * (zt)f[3 * (zt)i + 1] + k], d = v[3 * (zt)f[3 * (zt)i + 2] + k];
        P[i].lo[k] = std::min(a, std::min(c, d)); P[i].hi[k] = std::max(a, std::max(c, d)); P[i].c[k] = (a + c + d) / 3; } }
    b->nodes.resize(2 * (zt)nf + 2); b->used = 1;
#pragma omp parallel
#pragma omp single
    build_node(b, P, 0, 0, nf);
    b->tv.resize(9 * (zt)nf); b->id.resize(nf); b->grp.resize(nf);
#pragma omp parallel for
    for (int i = 0; i < nf; i++) { int j = P[i].i; b->id[i] = j; b->grp[i] = grp ? grp[j] : 1; const float *a = v + 3 * (zt)f[3 * (zt)j], *c = v + 3 * (zt)f[3 * (zt)j + 1], *d = v + 3 * (zt)f[3 * (zt)j + 2];
        for (int k = 0; k < 3; k++) { b->tv[9 * (zt)i + k] = a[k]; b->tv[9 * (zt)i + 3 + k] = c[k] - a[k]; b->tv[9 * (zt)i + 6 + k] = d[k] - a[k]; } }
    return b;
}
API void bvh_free(void *h) { delete (BVH *)h; }

static inline bool slab(const Node &n, const float *o, const float *inv, float tmax, float &tn) {
    float t0 = 0, t1 = tmax;
    for (int k = 0; k < 3; k++) { float a = (n.lo[k] - o[k]) * inv[k], b = (n.hi[k] - o[k]) * inv[k]; float mn = std::min(a, b), mx = std::max(a, b); t0 = std::max(t0, mn); t1 = std::min(t1, mx); }
    tn = t0; return t0 <= t1 * 1.0000004f;
}
// cull: 0 both sides, 1 only faces that look back at the ray origin
static float cast1(const BVH *b, const float *o, const float *d, float tmax, int mask, int cull, int &tri, float &hu, float &hv) {
    float inv[3]; for (int k = 0; k < 3; k++) inv[k] = 1.f / (fabsf(d[k]) < 1e-12f ? (d[k] < 0 ? -1e-12f : 1e-12f) : d[k]);
    int st[96], sp = 0; st[sp++] = 0; tri = -1; float tn;
    while (sp) {
        const Node &n = b->nodes[st[--sp]]; if (!slab(n, o, inv, tmax, tn)) continue;
        if (n.n) {
            for (int i = n.a; i < n.a + n.n; i++) {
                if (!(b->grp[i] & mask)) continue;
                const float *t = &b->tv[9 * (zt)i], *e1 = t + 3, *e2 = t + 6;
                float px = d[1] * e2[2] - d[2] * e2[1], py = d[2] * e2[0] - d[0] * e2[2], pz = d[0] * e2[1] - d[1] * e2[0];
                float det = e1[0] * px + e1[1] * py + e1[2] * pz;
                if (cull ? det < 1e-20f : fabsf(det) < 1e-20f) continue;
                float id = 1.f / det, sx = o[0] - t[0], sy = o[1] - t[1], sz = o[2] - t[2];
                float u = (sx * px + sy * py + sz * pz) * id; if (u < 0 || u > 1) continue;
                float qx = sy * e1[2] - sz * e1[1], qy = sz * e1[0] - sx * e1[2], qz = sx * e1[1] - sy * e1[0];
                float v = (d[0] * qx + d[1] * qy + d[2] * qz) * id; if (v < 0 || u + v > 1) continue;
                float tt = (e2[0] * qx + e2[1] * qy + e2[2] * qz) * id;
                if (tt >= 0 && tt < tmax) { tmax = tt; tri = i; hu = u; hv = v; }
            }
        } else {
            float ta, tb; bool A = slab(b->nodes[n.a], o, inv, tmax, ta), B = slab(b->nodes[n.a + 1], o, inv, tmax, tb);
            if (A && B) { if (ta < tb) { st[sp++] = n.a + 1; st[sp++] = n.a; } else { st[sp++] = n.a; st[sp++] = n.a + 1; } }
            else if (A) st[sp++] = n.a; else if (B) st[sp++] = n.a + 1;
        }
    }
    return tmax;
}
API void bvh_cast(void *h, int64_t n, const float *o, const float *d, const float *tmax, const int32_t *mask, int cull, float *t, int32_t *tri, float *uv) {
    BVH *b = (BVH *)h;
#pragma omp parallel for schedule(dynamic, 1024)
    for (int64_t i = 0; i < n; i++) { int k; float u = 0, v = 0; float tt = cast1(b, o + 3 * i, d + 3 * i, tmax[i], mask ? mask[i] : ~0, cull, k, u, v);
        t[i] = tt; tri[i] = k < 0 ? -1 : b->id[k]; uv[2 * i] = u; uv[2 * i + 1] = v; }
}
static inline float radical(uint32_t b) { b = (b << 16) | (b >> 16); b = ((b & 0x55555555u) << 1) | ((b & 0xAAAAAAAAu) >> 1); b = ((b & 0x33333333u) << 2) | ((b & 0xCCCCCCCCu) >> 2);
    b = ((b & 0x0F0F0F0Fu) << 4) | ((b & 0xF0F0F0F0u) >> 4); b = ((b & 0x00FF00FFu) << 8) | ((b & 0xFF00FF00u) >> 8); return b * 2.3283064365386963e-10f; }
API void bvh_ao(void *h, int64_t n, const float *p, const float *nr, int rays, float maxd, float bias, int mask, float *ao) {
    BVH *b = (BVH *)h;
#pragma omp parallel for schedule(dynamic, 512)
    for (int64_t i = 0; i < n; i++) {
        const float *N = nr + 3 * i; float s = N[2] < 0 ? -1.f : 1.f, a = -1.f / (s + N[2]), c = N[0] * N[1] * a;
        float T[3] = {1 + s * N[0] * N[0] * a, s * c, -s * N[0]}, B[3] = {c, s + N[1] * N[1] * a, -N[1]};
        float o[3] = {p[3 * i] + N[0] * bias, p[3 * i + 1] + N[1] * bias, p[3 * i + 2] + N[2] * bias};
        uint32_t r = hash3((int)i, (int)(i >> 20), 7, 99); float r1 = (r & 0xffff) / 65536.f, r2 = (r >> 16) / 65536.f, occ = 0;
        for (int k = 0; k < rays; k++) {
            float u1 = (k + 0.5f) / rays + r1; u1 -= floorf(u1); float u2 = radical(k) + r2; u2 -= floorf(u2);
            float rr = sqrtf(u1), ph = 6.2831853f * u2, x = rr * cosf(ph), y = rr * sinf(ph), z = sqrtf(std::max(0.f, 1 - u1));
            float d[3] = {T[0] * x + B[0] * y + N[0] * z, T[1] * x + B[1] * y + N[1] * z, T[2] * x + B[2] * y + N[2] * z};
            int t; float u, v; float tt = cast1(b, o, d, maxd, mask, 0, t, u, v);
            if (t >= 0) { float q = 1 - tt / maxd; occ += q > 0 ? sqrtf(q) : 0; }
        }
        ao[i] = 1 - occ / rays;
    }
}
API void bvh_nearest(void *h, int64_t n, const float *p, float maxd, int mask, int32_t *tri, float *bary, float *dist) {
    BVH *b = (BVH *)h;
#pragma omp parallel for schedule(dynamic, 512)
    for (int64_t i = 0; i < n; i++) {
        const float *q = p + 3 * i; float best = maxd * maxd; int bt = -1; float bu = 0, bv = 0; int st[96], sp = 0; st[sp++] = 0;
        auto bd = [&](const Node &m) { float s = 0; for (int k = 0; k < 3; k++) { float d = std::max(0.f, std::max(m.lo[k] - q[k], q[k] - m.hi[k])); s += d * d; } return s; };
        while (sp) {
            const Node &m = b->nodes[st[--sp]]; if (bd(m) >= best) continue;
            if (m.n) for (int j = m.a; j < m.a + m.n; j++) {
                if (!(b->grp[j] & mask)) continue;
                const float *t = &b->tv[9 * (zt)j], *e1 = t + 3, *e2 = t + 6; float w[3] = {q[0] - t[0], q[1] - t[1], q[2] - t[2]};
                float a = e1[0] * e1[0] + e1[1] * e1[1] + e1[2] * e1[2], bb = e1[0] * e2[0] + e1[1] * e2[1] + e1[2] * e2[2], c = e2[0] * e2[0] + e2[1] * e2[1] + e2[2] * e2[2];
                float d = e1[0] * w[0] + e1[1] * w[1] + e1[2] * w[2], e = e2[0] * w[0] + e2[1] * w[1] + e2[2] * w[2], det = a * c - bb * bb;
                float u = det > 0 ? (c * d - bb * e) / det : 0, v = det > 0 ? (a * e - bb * d) / det : 0;
                if (u < 0 || v < 0 || u + v > 1) {
                    float bu2 = 0, bv2 = 0, bs = 1e30f; auto tryp = [&](float uu, float vv) { float s = 0; for (int k = 0; k < 3; k++) { float r = w[k] - e1[k] * uu - e2[k] * vv; s += r * r; } if (s < bs) { bs = s; bu2 = uu; bv2 = vv; } };
                    tryp(a > 0 ? std::min(1.f, std::max(0.f, d / a)) : 0, 0); tryp(0, c > 0 ? std::min(1.f, std::max(0.f, e / c)) : 0);
                    float g = a - 2 * bb + c, x = g > 0 ? std::min(1.f, std::max(0.f, (c - bb + d - e) / g)) : 0; tryp(x, 1 - x); u = bu2; v = bv2;
                }
                float s = 0; for (int k = 0; k < 3; k++) { float r = w[k] - e1[k] * u - e2[k] * v; s += r * r; }
                if (s < best) { best = s; bt = b->id[j]; bu = u; bv = v; }
            } else { float da = bd(b->nodes[m.a]), db = bd(b->nodes[m.a + 1]); if (da < db) { st[sp++] = m.a + 1; st[sp++] = m.a; } else { st[sp++] = m.a; st[sp++] = m.a + 1; } }
        }
        tri[i] = bt; bary[2 * i] = bu; bary[2 * i + 1] = bv; dist[i] = sqrtf(best);
    }
}

// ---------------------------------------------------------------- UV raster: which triangle and where, for every texel centre
API void uv_raster(int nf, const float *uv, int res, float pad, int32_t *tri, float *bary) {
    for (int64_t i = 0; i < (int64_t)res * res; i++) tri[i] = -1;
    std::vector<float> best((zt)res * res, 1e9f);
    for (int f = 0; f < nf; f++) {
        float x[3], y[3]; for (int k = 0; k < 3; k++) { x[k] = uv[6 * (zt)f + 2 * k] * res - 0.5f; y[k] = uv[6 * (zt)f + 2 * k + 1] * res - 0.5f; }
        float A = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0]); if (fabsf(A) < 1e-12f) continue;
        int x0 = std::max(0, (int)ceilf(std::min(x[0], std::min(x[1], x[2])) - pad)), x1 = std::min(res - 1, (int)floorf(std::max(x[0], std::max(x[1], x[2])) + pad));
        int y0 = std::max(0, (int)ceilf(std::min(y[0], std::min(y[1], y[2])) - pad)), y1 = std::min(res - 1, (int)floorf(std::max(y[0], std::max(y[1], y[2])) + pad));
        for (int py = y0; py <= y1; py++) for (int px = x0; px <= x1; px++) {
            float b1 = ((px - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (py - y[0])) / A, b2 = ((x[1] - x[0]) * (py - y[0]) - (px - x[0]) * (y[1] - y[0])) / A, b0 = 1 - b1 - b2, d = 0;
            if (b0 < -1e-5f || b1 < -1e-5f || b2 < -1e-5f) {
                d = 1e9f; float cu = 0, cv = 0;
                for (int k = 0; k < 3; k++) { int q = (k + 1) % 3; float ex = x[q] - x[k], ey = y[q] - y[k], l = ex * ex + ey * ey, h = l > 0 ? std::min(1.f, std::max(0.f, ((px - x[k]) * ex + (py - y[k]) * ey) / l)) : 0;
                    float dx = px - x[k] - ex * h, dy = py - y[k] - ey * h, s = sqrtf(dx * dx + dy * dy); if (s < d) { d = s; float b[3] = {0, 0, 0}; b[k] = 1 - h; b[q] = h; cu = b[1]; cv = b[2]; } }
                if (d > pad) continue;
                b1 = cu; b2 = cv;
            }
            int64_t i = (int64_t)py * res + px; if (d < best[i]) { best[i] = d; tri[i] = f; bary[2 * i] = b1; bary[2 * i + 1] = b2; }
        }
    }
}

// ---------------------------------------------------------------- quadric edge collapse with per-vertex importance
struct Q4 { double a[10]; };
static inline void addplane(Q4 &q, double a, double b, double c, double d, double w) {
    double p[10] = {a * a, a * b, a * c, a * d, b * b, b * c, b * d, c * c, c * d, d * d}; for (int i = 0; i < 10; i++) q.a[i] += p[i] * w;
}
static inline double qerr(const Q4 &q, const double *v) {
    const double *a = q.a, x = v[0], y = v[1], z = v[2];
    return a[0] * x * x + 2 * a[1] * x * y + 2 * a[2] * x * z + 2 * a[3] * x + a[4] * y * y + 2 * a[5] * y * z + 2 * a[6] * y + a[7] * z * z + 2 * a[8] * z + a[9];
}
struct Edge { double c; int u, v, su, sv; double p[3]; bool operator<(const Edge &o) const { return c > o.c; } };
// Reduces in place. imp: how much detail matters at each vertex (1 = normal). Locked vertices never move. Returns the new face count.
API int decimate(int nv, float *vf, int nf, int32_t *f, const float *imp, const uint8_t *locked, int target, int32_t *vmap) {
    std::vector<double> V(3 * (zt)nv); for (zt i = 0; i < 3 * (zt)nv; i++) V[i] = vf[i];
    std::vector<Q4> Q(nv); memset((void *)Q.data(), 0, sizeof(Q4) * nv);
    std::vector<std::vector<int>> vt(nv); std::vector<uint8_t> dead(nf, 0); std::vector<int> stamp(nv, 0), rep(nv); for (int i = 0; i < nv; i++) rep[i] = i;
    std::vector<double> W(nv); for (int i = 0; i < nv; i++) W[i] = imp ? imp[i] : 1;
    auto fn = [&](int t, double *n) { const double *a = &V[3 * (zt)f[3 * t]], *b = &V[3 * (zt)f[3 * t + 1]], *c = &V[3 * (zt)f[3 * t + 2]];
        double e[3] = {b[0] - a[0], b[1] - a[1], b[2] - a[2]}, g[3] = {c[0] - a[0], c[1] - a[1], c[2] - a[2]};
        n[0] = e[1] * g[2] - e[2] * g[1]; n[1] = e[2] * g[0] - e[0] * g[2]; n[2] = e[0] * g[1] - e[1] * g[0]; double l = sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]); if (l > 0) { n[0] /= l; n[1] /= l; n[2] /= l; } return l * 0.5; };
    std::vector<std::pair<uint64_t, int>> ed; ed.reserve(3 * (zt)nf);
    for (int t = 0; t < nf; t++) { double n[3], ar = fn(t, n); const double *a = &V[3 * (zt)f[3 * t]]; double d = -(n[0] * a[0] + n[1] * a[1] + n[2] * a[2]);
        for (int k = 0; k < 3; k++) { int v = f[3 * t + k]; vt[v].push_back(t); addplane(Q[v], n[0], n[1], n[2], d, ar / 3 * W[v]); uint64_t x = f[3 * t + k], y = f[3 * t + (k + 1) % 3]; ed.push_back({(std::min(x, y) << 32) | std::max(x, y), t}); } }
    std::sort(ed.begin(), ed.end()); std::vector<uint8_t> border(nv, 0); std::vector<std::pair<int, int>> E;
    for (zt i = 0; i < ed.size();) { zt j = i; while (j < ed.size() && ed[j].first == ed[i].first) j++; int u = (int)(ed[i].first >> 32), v = (int)(ed[i].first & 0xffffffff); E.push_back({u, v});
        if (j - i == 1) { border[u] = border[v] = 1; double n[3]; fn(ed[i].second, n); double e[3] = {V[3 * (zt)v] - V[3 * (zt)u], V[3 * (zt)v + 1] - V[3 * (zt)u + 1], V[3 * (zt)v + 2] - V[3 * (zt)u + 2]};
            double c[3] = {e[1] * n[2] - e[2] * n[1], e[2] * n[0] - e[0] * n[2], e[0] * n[1] - e[1] * n[0]}, l = sqrt(c[0] * c[0] + c[1] * c[1] + c[2] * c[2]);
            if (l > 0) { for (double &x : c) x /= l; double el = e[0] * e[0] + e[1] * e[1] + e[2] * e[2], d = -(c[0] * V[3 * (zt)u] + c[1] * V[3 * (zt)u + 1] + c[2] * V[3 * (zt)u + 2]);
                addplane(Q[u], c[0], c[1], c[2], d, el * 4 * W[u]); addplane(Q[v], c[0], c[1], c[2], d, el * 4 * W[v]); } }
        i = j; }
    std::vector<std::pair<uint64_t, int>>().swap(ed);
    std::priority_queue<Edge> H;
    auto push = [&](int u, int v) {
        if (locked && locked[u] && locked[v]) return;
        Edge e; e.u = u; e.v = v; e.su = stamp[u]; e.sv = stamp[v]; Q4 q; for (int i = 0; i < 10; i++) q.a[i] = Q[u].a[i] + Q[v].a[i];
        const double *a = &V[3 * (zt)u], *b = &V[3 * (zt)v]; double best = 1e300, bp[3] = {a[0], a[1], a[2]};
        auto tryp = [&](double x, double y, double z) { double p[3] = {x, y, z}, c = qerr(q, p); if (c < best) { best = c; bp[0] = x; bp[1] = y; bp[2] = z; } };
        bool lu = locked && locked[u], lv = locked && locked[v];
        if (lu) tryp(a[0], a[1], a[2]); else if (lv) tryp(b[0], b[1], b[2]);
        else if (border[u] && !border[v]) tryp(a[0], a[1], a[2]); else if (border[v] && !border[u]) tryp(b[0], b[1], b[2]);
        else {
            tryp(a[0], a[1], a[2]); tryp(b[0], b[1], b[2]); tryp((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2);
            const double *m = q.a; double det = m[0] * (m[4] * m[7] - m[5] * m[5]) - m[1] * (m[1] * m[7] - m[5] * m[2]) + m[2] * (m[1] * m[5] - m[4] * m[2]);
            double tr = m[0] + m[4] + m[7]; if (fabs(det) > 1e-9 * tr * tr * tr) {
                double r0 = -m[3], r1 = -m[6], r2 = -m[8];
                double x = (r0 * (m[4] * m[7] - m[5] * m[5]) - m[1] * (r1 * m[7] - m[5] * r2) + m[2] * (r1 * m[5] - m[4] * r2)) / det;
                double y = (m[0] * (r1 * m[7] - m[5] * r2) - r0 * (m[1] * m[7] - m[5] * m[2]) + m[2] * (m[1] * r2 - r1 * m[2])) / det;
                double z = (m[0] * (m[4] * r2 - r1 * m[5]) - m[1] * (m[1] * r2 - r1 * m[2]) + r0 * (m[1] * m[5] - m[4] * m[2])) / det;
                double L2 = (a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]), mx = x - (a[0] + b[0]) / 2, my = y - (a[1] + b[1]) / 2, mz = z - (a[2] + b[2]) / 2;
                if (mx * mx + my * my + mz * mz < L2 * 4) tryp(x, y, z); } }
        double L2 = (a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]);
        e.c = std::max(best, 0.0) + 1e-6 * L2 * L2 * (W[u] + W[v]); // the tiny length term keeps flat areas evenly meshed
        memcpy(e.p, bp, 24); H.push(e);
    };
    for (auto &e : E) push(e.first, e.second);
    int alive = nf; std::vector<int> mark(nv, -1); int mk = 0;
    while (alive > target && !H.empty()) {
        Edge e = H.top(); H.pop(); int u = e.u, v = e.v; if (rep[u] != u || rep[v] != v || stamp[u] != e.su || stamp[v] != e.sv) continue;
        // link condition: as many shared neighbours as shared faces, or the surface would pinch
        mk += 2; int shared = 0, common = 0; for (int t : vt[u]) if (!dead[t]) for (int k = 0; k < 3; k++) { int w = f[3 * t + k]; if (w != u) mark[w] = mk; }
        for (int t : vt[v]) if (!dead[t]) for (int k = 0; k < 3; k++) { int w = f[3 * t + k]; if (w != v && w != u && mark[w] == mk) { mark[w] = mk + 1; common++; } if (w == u) shared++; }
        if (common != shared || shared == 0) continue;
        if (border[u] && border[v] && shared != 1) continue;
        bool bad = false;
        for (int s = 0; s < 2 && !bad; s++) { int a = s ? v : u, o = s ? u : v; for (int t : vt[a]) { if (dead[t]) continue; int *q = f + 3 * t; if (q[0] == o || q[1] == o || q[2] == o) continue;
            double n0[3]; double A0 = fn(t, n0); double old[3]; memcpy(old, &V[3 * (zt)a], 24); memcpy(&V[3 * (zt)a], e.p, 24); double n1[3]; double A1 = fn(t, n1);
            double l = 0; for (int k = 0; k < 3; k++) { const double *x = &V[3 * (zt)q[k]], *y = &V[3 * (zt)q[(k + 1) % 3]]; double m = (x[0] - y[0]) * (x[0] - y[0]) + (x[1] - y[1]) * (x[1] - y[1]) + (x[2] - y[2]) * (x[2] - y[2]); l = std::max(l, m); }
            memcpy(&V[3 * (zt)a], old, 24);
            if (n0[0] * n1[0] + n0[1] * n1[1] + n0[2] * n1[2] < 0.2 || (A1 < l * 0.03 && A1 < A0)) { bad = true; break; } } }
        if (bad) continue;
        memcpy(&V[3 * (zt)u], e.p, 24); for (int i = 0; i < 10; i++) Q[u].a[i] += Q[v].a[i];
        W[u] = std::max(W[u], W[v]); border[u] |= border[v]; rep[v] = u; stamp[u]++;
        for (int t : vt[v]) { if (dead[t]) continue; int *q = f + 3 * t; if (q[0] == u || q[1] == u || q[2] == u) { dead[t] = 1; alive--; } else { for (int k = 0; k < 3; k++) if (q[k] == v) q[k] = u; vt[u].push_back(t); } }
        std::vector<int>().swap(vt[v]); std::vector<int> keep; for (int t : vt[u]) if (!dead[t]) keep.push_back(t);
        vt[u].swap(keep);
        mk += 2; for (int t : vt[u]) for (int k = 0; k < 3; k++) { int w = f[3 * t + k]; if (w != u && mark[w] != mk) { mark[w] = mk; push(u, w); } }
    }
    int m = 0; for (int t = 0; t < nf; t++) if (!dead[t]) { for (int k = 0; k < 3; k++) f[3 * m + k] = f[3 * t + k]; m++; }
    for (zt i = 0; i < 3 * (zt)nv; i++) vf[i] = (float)V[i];
    if (vmap) for (int i = 0; i < nv; i++) { int r = i; while (rep[r] != r) r = rep[r]; vmap[i] = r; }
    return m;
}

// Half-edge collapse for LODs: every surviving vertex is an original one, so normals, weights and uvs carry over untouched.
// w: wedge (unique vertex + uv) per corner. A collapse is only allowed when it keeps uv seams whole.
API int decimate_uv(int nv, const float *vf, int nf, int32_t *f, int32_t *w, const float *imp, int target) {
    std::vector<Q4> Q(nv); memset((void *)Q.data(), 0, sizeof(Q4) * nv); std::vector<std::vector<int>> vt(nv); std::vector<uint8_t> dead(nf, 0), gone(nv, 0); std::vector<int> stamp(nv, 0);
    auto P = [&](int v) { return vf + 3 * (zt)v; };
    auto nrm = [&](const float *a, const float *b, const float *c, double *n) { double e[3] = {b[0] - a[0], b[1] - a[1], b[2] - a[2]}, g[3] = {c[0] - a[0], c[1] - a[1], c[2] - a[2]};
        n[0] = e[1] * g[2] - e[2] * g[1]; n[1] = e[2] * g[0] - e[0] * g[2]; n[2] = e[0] * g[1] - e[1] * g[0]; double l = sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]); if (l > 0) { n[0] /= l; n[1] /= l; n[2] /= l; } return l / 2; };
    std::vector<std::pair<uint64_t, int>> ed;
    for (int t = 0; t < nf; t++) { double n[3], ar = nrm(P(f[3 * t]), P(f[3 * t + 1]), P(f[3 * t + 2]), n); const float *a = P(f[3 * t]); double d = -(n[0] * a[0] + n[1] * a[1] + n[2] * a[2]);
        for (int k = 0; k < 3; k++) { int v = f[3 * t + k]; vt[v].push_back(t); addplane(Q[v], n[0], n[1], n[2], d, ar * (imp ? imp[v] : 1)); uint64_t x = f[3 * t + k], y = f[3 * t + (k + 1) % 3]; ed.push_back({(std::min(x, y) << 32) | std::max(x, y), t}); } }
    std::sort(ed.begin(), ed.end()); std::vector<uint8_t> border(nv, 0);
    for (zt i = 0; i < ed.size();) { zt j = i; while (j < ed.size() && ed[j].first == ed[i].first) j++; if (j - i == 1) border[ed[i].first >> 32] = border[ed[i].first & 0xffffffff] = 1; i = j; }
    std::priority_queue<Edge> H;
    auto push = [&](int u, int v) { Edge e; e.u = u; e.v = v; e.su = stamp[u]; e.sv = stamp[v]; Q4 q; for (int i = 0; i < 10; i++) q.a[i] = Q[u].a[i] + Q[v].a[i]; double p[3] = {P(v)[0], P(v)[1], P(v)[2]}, L = 0; for (int k = 0; k < 3; k++) L += (P(u)[k] - p[k]) * (P(u)[k] - p[k]);
        e.c = std::max(0.0, qerr(q, p)) + 1e-5 * L * L; H.push(e); };
    for (zt i = 0; i < ed.size(); i++) if (i == 0 || ed[i].first != ed[i - 1].first) { int a = (int)(ed[i].first >> 32), b = (int)(ed[i].first & 0xffffffff); push(a, b); push(b, a); }
    int alive = nf; std::vector<int> mark(nv, -1); int mk = 0;
    while (alive > target && !H.empty()) {
        Edge e = H.top(); H.pop(); int u = e.u, v = e.v; if (gone[u] || gone[v] || stamp[u] != e.su || stamp[v] != e.sv) continue;
        int from[4], to[4], m = 0, shared = 0; bool ok = true;
        for (int t : vt[u]) if (!dead[t]) { int ku = -1, kv = -1; for (int k = 0; k < 3; k++) { if (f[3 * t + k] == u) ku = k; if (f[3 * t + k] == v) kv = k; } if (kv >= 0) { shared++; if (m < 4) { from[m] = w[3 * t + ku]; to[m] = w[3 * t + kv]; m++; } } }
        if (shared == 0 || shared > 2 || (border[u] && (shared != 1 || !border[v]))) continue;
        for (int t : vt[u]) if (!dead[t]) for (int k = 0; k < 3; k++) if (f[3 * t + k] == u) { bool have = false; for (int i = 0; i < m; i++) have |= from[i] == w[3 * t + k]; ok &= have; }
        for (int i = 0; i < m; i++) for (int j = 0; j < i; j++) if (from[i] == from[j] && to[i] != to[j]) ok = false;
        if (!ok) continue;
        mk += 2; int common = 0; for (int t : vt[u]) if (!dead[t]) for (int k = 0; k < 3; k++) mark[f[3 * t + k]] = mk;
        for (int t : vt[v]) if (!dead[t]) for (int k = 0; k < 3; k++) { int x = f[3 * t + k]; if (x != u && x != v && mark[x] == mk) { mark[x] = mk + 1; common++; } }
        if (common != shared) continue;
        for (int t : vt[u]) { if (dead[t]) continue; int *q = f + 3 * t; if (q[0] == v || q[1] == v || q[2] == v) continue; const float *a[3], *b[3]; for (int k = 0; k < 3; k++) { a[k] = P(q[k]); b[k] = q[k] == u ? P(v) : a[k]; }
            double n0[3], n1[3]; nrm(a[0], a[1], a[2], n0); double A1 = nrm(b[0], b[1], b[2], n1), l = 0; for (int k = 0; k < 3; k++) { double s = 0; for (int c = 0; c < 3; c++) s += (b[k][c] - b[(k + 1) % 3][c]) * (b[k][c] - b[(k + 1) % 3][c]); l = std::max(l, s); }
            if (n0[0] * n1[0] + n0[1] * n1[1] + n0[2] * n1[2] < 0.25 || A1 < l * 0.02) { ok = false; break; } }
        if (!ok) continue;
        for (int t : vt[u]) { if (dead[t]) continue; int *q = f + 3 * t; if (q[0] == v || q[1] == v || q[2] == v) { dead[t] = 1; alive--; continue; }
            for (int k = 0; k < 3; k++) if (q[k] == u) { q[k] = v; for (int i = 0; i < m; i++) if (from[i] == w[3 * t + k]) { w[3 * t + k] = to[i]; break; } }
            vt[v].push_back(t); }
        for (int i = 0; i < 10; i++) Q[v].a[i] += Q[u].a[i];
        gone[u] = 1; stamp[v]++; std::vector<int> keep; for (int t : vt[v]) if (!dead[t]) keep.push_back(t);
        vt[v].swap(keep); mk += 2; for (int t : vt[v]) for (int k = 0; k < 3; k++) { int x = f[3 * t + k]; if (x != v && mark[x] != mk) { mark[x] = mk; push(v, x); push(x, v); } }
    }
    int m = 0; for (int t = 0; t < nf; t++) if (!dead[t]) { for (int k = 0; k < 3; k++) { f[3 * m + k] = f[3 * t + k]; w[3 * m + k] = w[3 * t + k]; } m++; }
    return m;
}
