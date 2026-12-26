// Native helpers for the world art scripts: ray-cast ambient occlusion and quadric edge-collapse simplification.
// Built on first use by kit.py (g++ -O3 -shared). Nothing here ships with the game.
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <queue>
#include <set>
#include <unordered_map>
#include <vector>

struct V3 { double x, y, z; };
static V3 operator+(V3 a, V3 b) { return {a.x + b.x, a.y + b.y, a.z + b.z}; }
static V3 operator-(V3 a, V3 b) { return {a.x - b.x, a.y - b.y, a.z - b.z}; }
static V3 operator*(V3 a, double s) { return {a.x * s, a.y * s, a.z * s}; }
static double dot(V3 a, V3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
static V3 cross(V3 a, V3 b) { return {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x}; }
static double len(V3 a) { return std::sqrt(dot(a, a)); }
static V3 norm(V3 a) { double l = len(a); return l > 1e-15 ? a * (1 / l) : V3{0, 1, 0}; }

// ---------------------------------------------------------------- BVH

struct Box { V3 lo{1e30, 1e30, 1e30}, hi{-1e30, -1e30, -1e30};
    void add(V3 p) { lo = {std::min(lo.x, p.x), std::min(lo.y, p.y), std::min(lo.z, p.z)}; hi = {std::max(hi.x, p.x), std::max(hi.y, p.y), std::max(hi.z, p.z)}; } };
struct Node { Box b; int left = -1, right = -1, first = 0, count = 0; };
struct Bvh {
    std::vector<V3> v; std::vector<int> f, order; std::vector<Node> n;
    int build(int a, int b, std::vector<V3>& c) {
        int id = (int)n.size(); n.push_back({});
        Box box, cb; for (int i = a; i < b; i++) { int t = order[i]; for (int k = 0; k < 3; k++) box.add(v[f[t * 3 + k]]); cb.add(c[t]); }
        n[id].b = box;
        if (b - a <= 4) { n[id].first = a; n[id].count = b - a; return id; }
        V3 e = cb.hi - cb.lo; int ax = e.x > e.y ? (e.x > e.z ? 0 : 2) : (e.y > e.z ? 1 : 2);
        auto key = [&](int t) { return ax == 0 ? c[t].x : ax == 1 ? c[t].y : c[t].z; };
        int m = (a + b) / 2;
        std::nth_element(order.begin() + a, order.begin() + m, order.begin() + b, [&](int p, int q) { return key(p) < key(q); });
        int l = build(a, m, c), r = build(m, b, c);
        n[id].left = l; n[id].right = r; return id;
    }
    Bvh(const double* vs, int nv, const int* fs, int nf) {
        v.resize(nv); for (int i = 0; i < nv; i++) v[i] = {vs[i * 3], vs[i * 3 + 1], vs[i * 3 + 2]};
        f.assign(fs, fs + nf * 3); order.resize(nf); std::vector<V3> c(nf);
        for (int i = 0; i < nf; i++) { order[i] = i; c[i] = (v[f[i * 3]] + v[f[i * 3 + 1]] + v[f[i * 3 + 2]]) * (1 / 3.0); }
        n.reserve(nf); if (nf) build(0, nf, c);
    }
    // Nearest hit distance, or tmax.
    double hit(V3 o, V3 d, double tmax, int* which = nullptr) const {
        if (n.empty()) return tmax;
        V3 inv{1 / (std::fabs(d.x) > 1e-12 ? d.x : 1e-12), 1 / (std::fabs(d.y) > 1e-12 ? d.y : 1e-12), 1 / (std::fabs(d.z) > 1e-12 ? d.z : 1e-12)};
        int st[64], sp = 0; st[sp++] = 0;
        while (sp) {
            const Node& q = n[st[--sp]];
            double t0 = 0, t1 = tmax;
            double a = (q.b.lo.x - o.x) * inv.x, b = (q.b.hi.x - o.x) * inv.x; t0 = std::max(t0, std::min(a, b)); t1 = std::min(t1, std::max(a, b));
            a = (q.b.lo.y - o.y) * inv.y; b = (q.b.hi.y - o.y) * inv.y; t0 = std::max(t0, std::min(a, b)); t1 = std::min(t1, std::max(a, b));
            a = (q.b.lo.z - o.z) * inv.z; b = (q.b.hi.z - o.z) * inv.z; t0 = std::max(t0, std::min(a, b)); t1 = std::min(t1, std::max(a, b));
            if (t0 > t1) continue;
            if (q.count) {
                for (int i = q.first; i < q.first + q.count; i++) {
                    int t = order[i]; V3 p0 = v[f[t * 3]], e1 = v[f[t * 3 + 1]] - p0, e2 = v[f[t * 3 + 2]] - p0, h = cross(d, e2);
                    double det = dot(e1, h); if (std::fabs(det) < 1e-14) continue;
                    double iv = 1 / det; V3 s = o - p0; double u = dot(s, h) * iv; if (u < 0 || u > 1) continue;
                    V3 qq = cross(s, e1); double w = dot(d, qq) * iv; if (w < 0 || u + w > 1) continue;
                    double tt = dot(e2, qq) * iv; if (tt > 1e-7 && tt < tmax) { tmax = tt; if (which) *which = t; }
                }
            } else { st[sp++] = q.left; st[sp++] = q.right; }
        }
        return tmax;
    }
};

static double halton(int i, int b) { double f = 1, r = 0; while (i > 0) { f /= b; r += f * (i % b); i /= b; } return r; }

extern "C" {

// Cosine-weighted ambient occlusion. A hit at distance t blocks (1 - t/range)^0.7 of its ray, so far things only whisper.
// floor_y: an infinite ground plane that also occludes (use -1e30 for none), blocking at most floor_k of a ray.
void ao(const double* vs, int nv, const int* fs, int nf, const double* pts, const double* nrm, int np, int rays, double range, double bias, double floor_y, double floor_k, double* out) {
    Bvh bvh(vs, nv, fs, nf);
    #pragma omp parallel for schedule(dynamic, 64) num_threads(2)
    for (int i = 0; i < np; i++) {
        V3 p{pts[i * 3], pts[i * 3 + 1], pts[i * 3 + 2]}, z = norm({nrm[i * 3], nrm[i * 3 + 1], nrm[i * 3 + 2]});
        V3 x = norm(cross(std::fabs(z.y) < 0.9 ? V3{0, 1, 0} : V3{1, 0, 0}, z)), y = cross(z, x);
        V3 o = p + z * bias;
        double rot = halton(i + 1, 7) * 6.283185307, open = 0;
        for (int r = 0; r < rays; r++) {
            double u = (r + 0.5) / rays, a = halton(r + 1, 2) * 6.283185307 + rot, s = std::sqrt(u), c = std::sqrt(1 - u);
            V3 d = x * (s * std::cos(a)) + y * (s * std::sin(a)) + z * c;
            double t = bvh.hit(o, d, range), block = t < range ? std::pow(1 - t / range, 0.7) : 0;
            if (floor_y > -1e29 && d.y < -1e-4) { double tf = (o.y - floor_y) / -d.y; if (tf < t && tf < range * 2) block = std::max(block, floor_k * std::pow(1 - std::max(tf, 0.0) / (range * 2), 0.7)); }
            open += 1 - block;
        }
        out[i] = open / rays;
    }
}

// Nearest hit per ray: distance (range if none) and triangle index (-1 if none).
void cast(const double* vs, int nv, const int* fs, int nf, const double* org, const double* dir, int n, double range, double* dist, int* tri) {
    Bvh bvh(vs, nv, fs, nf);
    for (int i = 0; i < n; i++) { tri[i] = -1; dist[i] = bvh.hit({org[i * 3], org[i * 3 + 1], org[i * 3 + 2]}, norm({dir[i * 3], dir[i * 3 + 1], dir[i * 3 + 2]}), range, &tri[i]); }
}

// ---------------------------------------------------------------- simplification

struct Q { double a[10] = {0};
    void plane(V3 n, double d, double w) { double p[4] = {n.x, n.y, n.z, d}; int k = 0; for (int i = 0; i < 4; i++) for (int j = i; j < 4; j++) a[k++] += w * p[i] * p[j]; }
    void add(const Q& o) { for (int i = 0; i < 10; i++) a[i] += o.a[i]; }
    double err(V3 v) const { return a[0] * v.x * v.x + 2 * a[1] * v.x * v.y + 2 * a[2] * v.x * v.z + 2 * a[3] * v.x + a[4] * v.y * v.y + 2 * a[5] * v.y * v.z + 2 * a[6] * v.y + a[7] * v.z * v.z + 2 * a[8] * v.z + a[9]; }
    bool best(V3& o) const {
        double m[3][3] = {{a[0], a[1], a[2]}, {a[1], a[4], a[5]}, {a[2], a[5], a[7]}}, b[3] = {-a[3], -a[6], -a[8]};
        double det = m[0][0] * (m[1][1] * m[2][2] - m[1][2] * m[2][1]) - m[0][1] * (m[1][0] * m[2][2] - m[1][2] * m[2][0]) + m[0][2] * (m[1][0] * m[2][1] - m[1][1] * m[2][0]);
        double tr = a[0] + a[4] + a[7]; if (std::fabs(det) < 1e-6 * tr * tr * tr) return false;
        auto d3 = [&](int c) { double t[3][3]; std::memcpy(t, m, sizeof t); for (int i = 0; i < 3; i++) t[i][c] = b[i];
            return t[0][0] * (t[1][1] * t[2][2] - t[1][2] * t[2][1]) - t[0][1] * (t[1][0] * t[2][2] - t[1][2] * t[2][0]) + t[0][2] * (t[1][0] * t[2][1] - t[1][1] * t[2][0]); };
        o = {d3(0) / det, d3(1) / det, d3(2) / det}; return true;
    } };

// Collapses edges until about target triangles are left. Vertices and faces are rewritten in place; returns the new face count.
int simplify(double* vs, int* nv_io, int* fs, int nf, int target, double sharp) {
    int nv = *nv_io; std::vector<V3> v(nv); for (int i = 0; i < nv; i++) v[i] = {vs[i * 3], vs[i * 3 + 1], vs[i * 3 + 2]};
    std::vector<std::vector<int>> vf(nv); std::vector<char> dead(nf, 0), gone(nv, 0); std::vector<Q> q(nv); std::vector<int> ver(nv, 0);
    std::vector<int> f(fs, fs + nf * 3);
    std::unordered_map<uint64_t, int> edges; edges.reserve(nf * 2);
    auto ek = [](int a, int b) { if (a > b) std::swap(a, b); return (uint64_t)a << 32 | (uint32_t)b; };
    for (int t = 0; t < nf; t++) {
        V3 a = v[f[t * 3]], b = v[f[t * 3 + 1]], c = v[f[t * 3 + 2]], n = cross(b - a, c - a); double ar = len(n) * 0.5; n = norm(n);
        for (int k = 0; k < 3; k++) { vf[f[t * 3 + k]].push_back(t); q[f[t * 3 + k]].plane(n, -dot(n, a), std::pow(ar, sharp) + 1e-12); edges[ek(f[t * 3 + k], f[t * 3 + (k + 1) % 3])]++; }
    }
    // Open borders keep their outline.
    for (int t = 0; t < nf; t++) for (int k = 0; k < 3; k++) { int a = f[t * 3 + k], b = f[t * 3 + (k + 1) % 3]; if (edges[ek(a, b)] == 1) {
        V3 n = norm(cross(v[f[t * 3 + 1]] - v[f[t * 3]], v[f[t * 3 + 2]] - v[f[t * 3]])), e = v[b] - v[a], m = norm(cross(e, n)); double w = 8 * dot(e, e) + 1e-9; q[a].plane(m, -dot(m, v[a]), w); q[b].plane(m, -dot(m, v[a]), w); } }
    struct E { double c; int a, b, va, vb; V3 p; bool operator<(const E& o) const { return c > o.c; } };
    std::priority_queue<E> pq;
    auto push = [&](int a, int b) {
        Q s = q[a]; s.add(q[b]); V3 p, mid = (v[a] + v[b]) * 0.5; double l = len(v[a] - v[b]);
        if (!s.best(p) || len(p - mid) > 1.5 * l) { double ea = s.err(v[a]), eb = s.err(v[b]), em = s.err(mid); p = ea < eb ? (ea < em ? v[a] : mid) : (eb < em ? v[b] : mid); }
        pq.push({std::max(s.err(p), 0.0) + 1e-9 * l * l, a, b, ver[a], ver[b], p}); };
    for (auto& e : edges) push((int)(e.first >> 32), (int)(e.first & 0xffffffff));
    int alive = nf;
    while (alive > target && !pq.empty()) {
        E e = pq.top(); pq.pop(); int a = e.a, b = e.b; if (gone[a] || gone[b] || ver[a] != e.va || ver[b] != e.vb) continue;
        // Link condition: the ends may only share the two vertices opposite this edge.
        std::set<int> na, nb; int shared = 0, common = 0;
        for (int t : vf[a]) if (!dead[t]) for (int k = 0; k < 3; k++) na.insert(f[t * 3 + k]);
        for (int t : vf[b]) if (!dead[t]) { bool has = false; for (int k = 0; k < 3; k++) { nb.insert(f[t * 3 + k]); if (f[t * 3 + k] == a) has = true; } if (has) shared++; }
        for (int x : na) if (x != a && x != b && nb.count(x)) common++;
        if (common != shared) continue;
        bool bad = false;
        for (int s = 0; s < 2 && !bad; s++) for (int t : vf[s ? b : a]) if (!dead[t]) {
            int* g = &f[t * 3]; bool ha = g[0] == a || g[1] == a || g[2] == a, hb = g[0] == b || g[1] == b || g[2] == b; if (ha && hb) continue;
            V3 o[3], n[3]; for (int k = 0; k < 3; k++) { o[k] = v[g[k]]; n[k] = g[k] == a || g[k] == b ? e.p : o[k]; }
            V3 n0 = cross(o[1] - o[0], o[2] - o[0]), n1 = cross(n[1] - n[0], n[2] - n[0]);
            if (dot(norm(n0), norm(n1)) < 0.25 || len(n1) < 1e-14) { bad = true; break; } }
        if (bad) continue;
        v[a] = e.p; q[a].add(q[b]); gone[b] = 1; ver[a]++;
        for (int t : vf[b]) if (!dead[t]) { int* g = &f[t * 3]; for (int k = 0; k < 3; k++) if (g[k] == b) g[k] = a; if (g[0] == g[1] || g[1] == g[2] || g[0] == g[2]) { dead[t] = 1; alive--; } else vf[a].push_back(t); }
        vf[b].clear();
        std::vector<int> keep; std::set<int> nb2; for (int t : vf[a]) if (!dead[t]) { keep.push_back(t); for (int k = 0; k < 3; k++) if (f[t * 3 + k] != a) nb2.insert(f[t * 3 + k]); }
        vf[a] = keep; for (int x : nb2) push(a, x);
    }
    std::vector<int> map(nv, -1); int n2 = 0, m = 0;
    for (int t = 0; t < nf; t++) if (!dead[t]) { for (int k = 0; k < 3; k++) { int& r = map[f[t * 3 + k]]; if (r < 0) r = n2++; fs[m * 3 + k] = r; } m++; }
    for (int i = 0; i < nv; i++) if (map[i] >= 0) { vs[map[i] * 3] = v[i].x; vs[map[i] * 3 + 1] = v[i].y; vs[map[i] * 3 + 2] = v[i].z; }
    *nv_io = n2; return m;
}

}
