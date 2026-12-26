using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>Ropes and guts: a round skin drawn along a row of points.</summary>
    public static class Tubes
    {
        public const int RopeSides = 6, RopeSteps = 22, GutSides = 7;
        public const float RopeLayer = 4;           // "rope" in Materials.PropLayers

        /// <summary>A rope between two ends. Slack hangs as a shallow arc; a tight one is straight and trembles.</summary>
        public static void Rope(MeshData m, Vector3 from, Vector3 to, float restLength, float tension, double now, float radius = 0.014f)
        {
            Span<Vector3> points = stackalloc Vector3[RopeSteps + 1];
            var d = to - from; float length = d.Length(); if (length < 1e-3f) return;
            float sag = restLength > length ? MathF.Min(MathF.Sqrt(3 * length * (restLength - length) / 8), restLength * 0.5f) : 0;
            var side = Vector3.Cross(d / length, Vector3.UnitY); side = side.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(side);
            float tremble = 0.012f * Math.Clamp(tension, 0, 1) * MathF.Sin((float)(now * 95 % (Math.PI * 2)));
            for (int i = 0; i <= RopeSteps; i++)
            {
                float t = i / (float)RopeSteps, belly = 4 * t * (1 - t);
                points[i] = from + d * t - Vector3.UnitY * (sag * belly) + side * (tremble * MathF.Sin(t * MathF.PI * 5) * belly);
            }
            Along(m, points, radius, RopeSides, 0, RopeLayer, 1 / 0.11f);
        }

        /// <summary>bulge: how lumpy, 0 for a rope. repeat: texture repeats per metre.</summary>
        public static void Along(MeshData m, ReadOnlySpan<Vector3> p, float radius, int sides, float bulge, float layer, float repeat)
        {
            int n = p.Length, first = m.VertexCount; if (n < 2 || first + n * (sides + 1) > m.Positions.Length || m.IndexCount + (n - 1) * sides * 6 > m.Indices.Length) return;
            var up = Vector3.UnitY; float along = 0;
            for (int i = 0; i < n; i++)
            {
                var t = p[Math.Min(i + 1, n - 1)] - p[Math.Max(i - 1, 0)]; t = t.LengthSquared() < 1e-10f ? Vector3.UnitZ : Vector3.Normalize(t);
                // Carry the frame along so that the skin does not twist.
                var side = Vector3.Cross(up, t); side = side.LengthSquared() < 1e-6f ? Vector3.Normalize(Vector3.Cross(MathF.Abs(t.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ, t)) : Vector3.Normalize(side);
                up = Vector3.Cross(t, side);
                if (i > 0) along += Vector3.Distance(p[i], p[i - 1]);
                float r = radius * (1 + bulge * MathF.Sin(along / radius * 0.9f) * MathF.Sin(along / radius * 0.37f + 1)); if (bulge > 0 && (i == 0 || i == n - 1)) r *= 0.35f;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * 2 * MathF.PI / sides; var o = side * MathF.Cos(a) + up * MathF.Sin(a);
                    int v = m.VertexCount++;
                    m.Positions[v] = p[i] + o * r; m.Normals[v] = o; m.Uv0[v] = new Vector4(k / (float)sides, along * repeat, i / (float)(n - 1), 0);
                    if (m.Uv1.Length > 0) m.Uv1[v] = new Vector4(layer, 0, 0, 0);
                    if (m.Colors.Length > 0) m.Colors[v] = new Vector4(1, 1, 1, 0);
                    if (m.Tangents.Length > 0) m.Tangents[v] = new Vector4(up * MathF.Cos(a) - side * MathF.Sin(a), 1);
                }
            }
            for (int i = 0; i + 1 < n; i++) for (int k = 0; k < sides; k++) { int v = first + i * (sides + 1) + k; m.Quad(v, v + 1, v + sides + 2, v + sides + 1); }
        }

        public static MeshData NewRope() { int v = (RopeSteps + 1) * (RopeSides + 1); return new MeshData(v, RopeSteps * RopeSides * 6, true, true, 2) { Tangents = new Vector4[v] }; }
        public static MeshData NewGuts(int points) => new MeshData(points * (GutSides + 1), points * GutSides * 6, true, false, 1);
    }
}
