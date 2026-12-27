using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>White water made by things: the seam round a raft, its wake, the cut of a fin, the ring of a splash. A flat mesh; Chum/Foam lifts it onto the waves.</summary>
    public sealed class SeaFoam
    {
        public readonly MeshData Mesh = new MeshData(6000, 12000, false, false, 1);

        int V(Vector3 p, float across, float amount, float blood = 0, float hull = 0) { int i = Mesh.VertexCount++; Mesh.Positions[i] = p; Mesh.Uv0[i] = new Vector4(across, amount, blood, hull); return i; }

        /// <summary>A ring round something long: half its width and length, how far the foam reaches out, how much of it on the two sides.</summary>
        void Collar(Vector3 at, Vector3 ahead, float wide, float length, float reach, float front, float rear, int n = 20)
        {
            if (!Room((n + 1) * 3)) return; var right = Vector3.Cross(Vector3.UnitY, ahead);
            for (int k = 0; k <= n; k++)
            {
                float a = k * 2 * MathF.PI / n, s = MathF.Sin(a), c = MathF.Cos(a), amount = rear + (front - rear) * (0.5f + 0.5f * c); var o = right * s + ahead * c; var p = at + right * (s * wide) + ahead * (c * length);
                int v = V(p - o * 0.05f, 0.05f, amount); V(p + o * (reach * 0.35f), 0.35f, amount); V(p + o * reach, 1, amount); if (k > 0) { Mesh.Quad(v - 3, v, v + 1, v - 2); Mesh.Quad(v - 2, v + 1, v + 2, v - 1); }
            }
        }

        /// <summary>Blood on the water round a body, thick against it and fading out over reach metres.</summary>
        void Slick(Vector3 at, Vector3 ahead, float wide, float length, float reach, float amount)
        {
            const int n = 24, rings = 3; if (!Room((n + 1) * (rings + 1) * 2)) return; var right = Vector3.Cross(Vector3.UnitY, ahead);
            for (int k = 0; k <= n; k++)
            {
                float a = k * 2 * MathF.PI / n, s = MathF.Sin(a), c = MathF.Cos(a); var o = right * s + ahead * c; int v = 0;
                for (int j = 0; j <= rings; j++) { float t = j / (float)rings; int i = V(at + (right * (s * wide) + ahead * (c * length)) * (j == 0 ? 0.2f : 1) + o * (reach * t * t), t, amount, 1); if (j == 0) v = i; }
                if (k > 0) for (int j = 0; j < rings; j++) Mesh.Quad(v - rings - 1 + j, v + j, v + j + 1, v - rings + j);
            }
        }
        bool Room(int vertices) => Mesh.VertexCount + vertices <= Mesh.Positions.Length && Mesh.IndexCount + vertices * 6 <= Mesh.Indices.Length;

        /// <summary>A band: a is the solid edge, b where the foam has thinned out.</summary>
        void Band(Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1, float amount0, float amount1, int steps, float hull = 0)
        {
            if (!Room((steps + 1) * 3)) return;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps, amount = amount0 + (amount1 - amount0) * t; var a = Vector3.Lerp(a0, a1, t); var b = Vector3.Lerp(b0, b1, t);
                int v = V(a, 0.02f, amount, 0, hull); V(Vector3.Lerp(a, b, 0.4f), 0.4f, amount, 0, hull); V(b, 1, amount, 0, hull);
                if (i > 0) { Mesh.Quad(v - 3, v, v + 1, v - 2); Mesh.Quad(v - 2, v + 1, v + 2, v - 1); }
            }
        }

        public void Build(WorldState w, FxSim fx, Vector3 eye)
        {
            Mesh.Clear();
            foreach (var kv in w.Rafts)
            {
                var r = kv.Value; if (Vector3.DistanceSquared(r.Position, eye) > 90 * 90) continue;
                float speed = new Vector2(r.Velocity.X, r.Velocity.Z).Length(), h = Tuning.CellSize / 2;
                float minX = 1e9f, maxX = -1e9f, minZ = 1e9f;
                var back = speed > 0.3f ? -Vector3.Normalize(new Vector3(r.Velocity.X, 0, r.Velocity.Z)) : Vector3.Zero; var right = Vector3.Cross(Vector3.UnitY, back);
                foreach (var c in r.Cells)
                {
                    var m = c.Key.LocalCentre; var world = r.ToWorld(m) - r.Position;
                    if (speed > 0.3f) { float x = Vector3.Dot(world, right), z = Vector3.Dot(world, back); minX = MathF.Min(minX, x - h); maxX = MathF.Max(maxX, x + h); minZ = MathF.Min(minZ, -z); }
                    for (int s = 0; s < 4; s++)
                    {
                        if (r.Cells.ContainsKey(RaftBuilding.Side(c.Key, s))) continue;
                        var o = RaftBuilding.SideDirection(s); var t = new Vector3(o.Z, 0, -o.X);
                        var a = m + o * (h - 0.10f); var into = Vector3.Transform(o, r.Rotation);
                        float push = 0.5f + 0.5f * Vector3.Dot(into, -back), wide = 0.52f + 0.14f * MathF.Min(speed, 4) * push, amount = MathF.Min(0.95f, 0.50f + 0.14f * speed * push + 0.25f * w.Storm01);
                        Band(r.ToWorld(a - t * h), r.ToWorld(a - t * (h + wide * 0.6f) + o * wide), r.ToWorld(a + t * h), r.ToWorld(a + t * (h + wide * 0.6f) + o * wide), amount, amount, 4, 1);
                    }
                }
                if (speed > 0.3f)
                {
                    // The wake: churned water straight behind, thinning out.
                    float length = MathF.Min(speed * 5, 16), widen = 0.22f; var from = r.Position + back * -minZ;
                    for (int k = 0; k < 5; k++)
                    {
                        float x0 = minX + (maxX - minX) * k / 5, x1 = minX + (maxX - minX) * (k + 1) / 5, e0 = x0 * (1 + widen * length / (maxX - minX) * 0.5f), e1 = x1 * (1 + widen * length / (maxX - minX) * 0.5f), amount = MathF.Min(0.9f, 0.32f + speed * 0.13f) * (k == 0 || k == 4 ? 1 : 0.8f);
                        if (!Room(39)) break;
                        for (int i = 0; i <= 12; i++)
                        {
                            float t = i / 12f; int v = V(from + back * (length * t - 0.2f) + right * (x0 + (e0 - x0) * t), 0.18f, amount * (1 - t) + 0.02f); V(from + back * (length * t - 0.2f) + right * (x1 + (e1 - x1) * t), 0.18f, amount * (1 - t) + 0.02f);
                            if (i > 0) Mesh.Quad(v - 2, v, v + 1, v - 1);
                        }
                    }
                }
            }
            foreach (var kv in w.Monsters)
            {
                var m = kv.Value; if (m.Action == MonsterAction.Carcass && Vector3.DistanceSquared(m.Position, eye) < 60 * 60)
                {
                    // A carcass alongside: it bleeds, and the sea laps at it.
                    var d = MonsterTable.Get(m.Kind); var ahead = Vector3.Transform(Vector3.UnitZ, m.Rotation); ahead.Y = 0; ahead = ahead.LengthSquared() > 1e-4f ? Vector3.Normalize(ahead) : Vector3.UnitZ; float half = d.Length * m.Scale * 0.5f, girth = d.BodyRadius * m.Scale; var mid = m.Position - ahead * ((d.TailLength - d.Length * 0.5f) * m.Scale);
                    Slick(mid, ahead, girth, half * 0.8f, 1.3f + 1.2f * MathF.Sqrt(girth) + 0.35f * m.ButcherStage, 0.45f + 0.13f * m.ButcherStage); Collar(mid, ahead, girth * 0.9f, half * 0.92f, 0.30f, 0.62f, 0.62f, 28); continue;
                }
                float deep = OceanWaves.Height(m.Position.X, m.Position.Z, w.Time, w.Storm01) - m.Position.Y, speed = new Vector2(m.Velocity.X, m.Velocity.Z).Length(), size = MonsterTable.Get(m.Kind).Length * m.Scale;
                if (deep > size * 0.24f || deep < -size * 0.2f || speed < 0.4f || Vector3.DistanceSquared(m.Position, eye) > 90 * 90) continue;
                var back = -Vector3.Normalize(new Vector3(m.Velocity.X, 0, m.Velocity.Z)); var right = Vector3.Cross(Vector3.UnitY, back); var at = m.Position + back * (size * 0.30f);
                float length = MathF.Min(speed * 1.1f, 5) + size * 0.4f, amount = MathF.Min(0.95f, 0.45f + speed * 0.09f);
                // Where head and neck come through the surface the water piles up in front and closes behind.
                float round = MonsterTable.Get(m.Kind).BodyRadius * m.Scale; if (deep < round * 1.1f) Collar(m.Position - back * (size * 0.02f), -back, round * 0.85f, round * 1.5f, 0.10f + 0.5f * round, amount, amount * 0.6f);
                for (int s = -1; s <= 1; s += 2) Band(at + right * (s * 0.02f), at + right * (s * 0.10f), at + back * length + right * (s * length * 0.30f), at + back * length + right * (s * (length * 0.30f + 0.65f)), amount, 0.05f, 8);
                Band(at - right * 0.10f, at + right * 0.10f, at + back * length * 0.6f - right * 0.22f, at + back * length * 0.6f + right * 0.22f, amount, 0.1f, 5);
            }
            for (int i = 0; i < fx.RingCount; i++)
            {
                var g = fx.Rings[i]; float t = g.Age / g.Life, outer = g.Size * (0.9f + 2.6f * MathF.Sqrt(t)), inner = outer * (0.15f + 0.65f * t), amount = (1 - t) * 0.90f; const int n = 30;
                if (!Room((n + 1) * 3)) break;
                for (int k = 0; k <= n; k++)
                {
                    float a = k * 2 * MathF.PI / n; var o = new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * (1 + 0.17f * MathF.Sin(3 * a + g.At.X) + 0.12f * MathF.Sin(7 * a + g.At.Z) + 0.08f * MathF.Sin(11 * a));
                    int v = V(g.At + o * inner, 0.03f, amount * (1 - t * 0.5f)); V(g.At + o * (inner + (outer - inner) * 0.5f), 0.25f, amount); V(g.At + o * outer, 1, amount);
                    if (k > 0) { Mesh.Quad(v - 3, v, v + 1, v - 2); Mesh.Quad(v - 2, v + 1, v + 2, v - 1); }
                }
            }
        }
    }
}
