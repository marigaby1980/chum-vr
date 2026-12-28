using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>Turns what GoreSim keeps into meshes for Chum/Blood, Chum/Splat, Chum/Guts, Chum/Fx and instances of the gib models.</summary>
    public static class GoreDraw
    {
        public static void Droplets(Droplet[] d, int count, Quads into)
        {
            into.Clear();
            for (int i = 0; i < count; i++) into.Add(d[i].Position, new Vector4(1, 1, 1, d[i].Darkness), d[i].Size, 0, d[i].Velocity, d[i].Age01);
        }

        // ------------------------------------------------------------------ blood on wood

        public static MeshData NewSplats(int max) => new MeshData(max * 32, max * 90, false, true, 2);

        /// <summary>Lays every splat on what it fell on: round each log, flat on each plank, and nothing over the gaps between them.</summary>
        public static void Splats(Splat[] s, int count, GoreWorld world, MeshData into)
        {
            into.Clear(); const float cell = Tuning.CellSize; var rafts = world.State?.Rafts;
            for (int i = 0; i < count; i++)
            {
                ref var p = ref s[i];
                if (p.RaftId == 0) { Lie(into, p, world); continue; }
                if (rafts == null || !rafts.TryGetValue(p.RaftId, out var r)) continue;
                int x0 = (int)MathF.Round((p.Position.X - p.Size) / cell), x1 = (int)MathF.Round((p.Position.X + p.Size) / cell), z0 = (int)MathF.Round((p.Position.Z - p.Size) / cell), z1 = (int)MathF.Round((p.Position.Z + p.Size) / cell);
                for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) if (r.Cells.TryGetValue(new CellCoord(x, z), out var c)) Cell(into, p, r, c.Kind, x * cell, z * cell);
            }
        }

        // The boards of raft_plank_deck, measured on the model: where one ends and the next begins, from the middle of the cell.
        static readonly float[] seams = { -0.75f, -0.478f, -0.236f, 0.066f, 0.287f, 0.549f, 0.75f };
        const float LogStep = 0.3f, LogRadius = 0.15f, LogSide = 0.1485f, Seam = 0.011f, HalfCell = Tuning.CellSize / 2;

        static void Cell(MeshData into, in Splat p, RaftState r, CellKind kind, float mx, float mz)
        {
            float x0 = MathF.Max(mx - HalfCell, p.Position.X - p.Size), x1 = MathF.Min(mx + HalfCell, p.Position.X + p.Size), z0 = MathF.Max(mz - HalfCell, p.Position.Z - p.Size), z1 = MathF.Min(mz + HalfCell, p.Position.Z + p.Size); if (x1 <= x0 || z1 <= z0) return;
            if (kind == CellKind.LogFloat)
            {
                for (int k = -2; k <= 2; k++)
                {
                    float mid = mx + k * LogStep, a = MathF.Max(mid - LogSide, x0), b = MathF.Min(mid + LogSide, x1); if (b - a < 0.004f) continue;
                    // Even steps round the log, down to where it touches the next one: a smear has no bare strips in it.
                    float turn = MathF.Asin((a - mid) / LogRadius), end = MathF.Asin((b - mid) / LogRadius); int n = 1 + (int)((end - turn) / 0.42f); if (into.VertexCount + 2 * n + 2 > into.Positions.Length || into.IndexCount + 6 * n > into.Indices.Length) return;
                    for (int i = 0; i <= n; i++)
                    {
                        float q = turn + (end - turn) * i / n, x = mid + LogRadius * MathF.Sin(q), y = LogRadius * MathF.Cos(q) - LogRadius - 0.004f; var normal = new Vector3(MathF.Sin(q), MathF.Cos(q), 0);
                        int v = Vertex(into, p, r, new Vector3(x, y, z0), normal); Vertex(into, p, r, new Vector3(x, y, z1), normal); if (i > 0) into.Quad(v - 2, v - 1, v + 1, v);
                    }
                }
                return;
            }
            bool planks = kind == CellKind.PlankDeck;
            for (int k = 0; k < (planks ? seams.Length - 1 : 1); k++)
            {
                float a = planks ? MathF.Max(z0, mz + seams[k] + Seam) : z0, b = planks ? MathF.Min(z1, mz + seams[k + 1] - Seam) : z1; if (b - a < 0.004f) continue;
                if (into.VertexCount + 4 > into.Positions.Length || into.IndexCount + 6 > into.Indices.Length) return;
                int v = Vertex(into, p, r, new Vector3(x0, 0.003f, a), Vector3.UnitY); Vertex(into, p, r, new Vector3(x0, 0.003f, b), Vector3.UnitY); Vertex(into, p, r, new Vector3(x1, 0.003f, b), Vector3.UnitY); Vertex(into, p, r, new Vector3(x1, 0.003f, a), Vector3.UnitY); into.Quad(v, v + 1, v + 2, v + 3);
            }
        }

        static int Vertex(MeshData into, in Splat p, RaftState r, Vector3 local, Vector3 normal) => Vertex(into, p, r.ToWorld(local), Vector3.Transform(normal, r.Rotation), local.X - p.Position.X, local.Z - p.Position.Z, r.Rotation);

        static int Vertex(MeshData into, in Splat p, Vector3 at, Vector3 normal, float dx, float dz, Quaternion turn)
        {
            float s = MathF.Sin(p.Spin), c = MathF.Cos(p.Spin); int v = into.VertexCount++; var side = Vector3.Transform(new Vector3(c, 0, -s), turn);
            into.Positions[v] = at; into.Colors[v] = new Vector4(p.Wetness, side.X, side.Z, 1); into.Uv1[v] = new Vector4(normal, 0);
            into.Uv0[v] = new Vector4(Math.Clamp((dx * c - dz * s) / p.Size, -1, 1), Math.Clamp((dx * s + dz * c) / p.Size, -1, 1), p.Size, p.Shape); return v;
        }

        /// <summary>On the ground: a small carpet that follows its rise and fall.</summary>
        static void Lie(MeshData into, in Splat p, GoreWorld world)
        {
            const int n = 2; if (into.VertexCount + (n + 1) * (n + 1) > into.Positions.Length || into.IndexCount + 6 * n * n > into.Indices.Length) return;
            int first = into.VertexCount;
            for (int i = 0; i <= n; i++)
                for (int k = 0; k <= n; k++)
                {
                    float dx = (i * 2f / n - 1) * p.Size, dz = (k * 2f / n - 1) * p.Size; var at = new Vector3(p.Position.X + dx, 0, p.Position.Z + dz); at.Y = world.Ground(at.X, at.Z) + 0.008f;
                    Vertex(into, p, at, p.Normal, dx, dz, Quaternion.Identity); if (i > 0 && k > 0) { int v = first + i * (n + 1) + k; into.Quad(v - n - 2, v - n - 1, v, v - 1); }
                }
        }

        // ------------------------------------------------------------------ guts

        const int SinewPoints = 13, SinewSides = 5, GutSteps = 4, GutSides = 8;
        public static MeshData NewGuts(GoreSim sim) { int g = sim.GutPoints.Length, k = sim.Sinews.Length * 2 * SinewPoints; return new MeshData(g * GutSteps * (GutSides + 1) + k * (SinewSides + 1), g * GutSteps * GutSides * 6 + k * SinewSides * 6, true, false, 1); }

        public static void Guts(GoreSim sim, MeshData into)
        {
            into.Clear();
            for (int i = 0; i < sim.GutCount; i++) { ref var g = ref sim.Guts[i]; if (g.Count > 1) Gut(into, new ReadOnlySpan<Vector3>(sim.GutPoints, g.First, g.Count), g.Radius, i * 2.7f, sim.Settings.MaxDroplets < 1000 ? 2 : GutSteps); }
            for (int i = 0; i < sim.SinewCount; i++) { Strand(into, sim.Sinews[i], 0); Strand(into, sim.Sinews[i], 1); }
        }

        static void Gut(MeshData m, ReadOnlySpan<Vector3> p, float radius, float seed, int steps)
        {
            int n = p.Length, rings = (n - 1) * steps + 1, first = m.VertexCount; if (first + rings * (GutSides + 1) > m.Positions.Length || m.IndexCount + (rings - 1) * GutSides * 6 > m.Indices.Length) return;
            var up = Vector3.UnitY; float along = 0; var last = p[0];
            for (int j = 0; j < rings; j++)
            {
                // A uniform B-spline: rounder than the points it follows, so that no joint of the rope shows.
                int i = Math.Min(j / steps, n - 2); float u = j / (float)steps - i, v = 1 - u; Vector3 b = p[i], c = p[i + 1], a = i > 0 ? p[i - 1] : 2 * b - c, d = i + 2 < n ? p[i + 2] : 2 * c - b;
                float wa = v * v * v / 6, wb = (3 * u * u * u - 6 * u * u + 4) / 6, wc = (3 * v * v * v - 6 * v * v + 4) / 6, wd = u * u * u / 6; var at = a * wa + b * wb + c * wc + d * wd;
                var t = (c - a) * (v * v * 0.5f + u * v * 0.5f) + (d - b) * (u * u * 0.5f + u * v * 0.5f); t = t.LengthSquared() < 1e-12f ? Vector3.UnitZ : Vector3.Normalize(t);
                var side = Vector3.Cross(up, t); side = Vector3.Normalize(side.LengthSquared() < 1e-6f ? Vector3.Cross(MathF.Abs(t.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ, t) : side); up = Vector3.Cross(t, side); along += Vector3.Distance(at, last); last = at;
                float x = along / radius, pinch = MathF.Pow(0.5f + 0.5f * MathF.Sin(x * 0.62f + seed + 1.3f * MathF.Sin(x * 0.21f)), 6), r = radius * (1.10f + 0.22f * MathF.Sin(x * 0.29f + seed * 2) - 0.42f * pinch) * MathF.Min(1, 0.35f + 0.65f * MathF.Min(j, rings - 1 - j) / steps);
                for (int k = 0; k <= GutSides; k++) { float q = k * 2 * MathF.PI / GutSides; var o = side * MathF.Cos(q) + up * MathF.Sin(q); int w = m.VertexCount++; m.Positions[w] = at + o * r; m.Normals[w] = o; m.Uv0[w] = new Vector4(k / (float)GutSides, along, j / (float)(rings - 1), 0); }
                if (j > 0) for (int k = 0; k < GutSides; k++) { int w = first + (j - 1) * (GutSides + 1) + k; m.Quad(w, w + 1, w + GutSides + 2, w + GutSides + 1); }
            }
        }

        /// <summary>Flesh under strain: thick where it is still attached, thin in the middle, slack when nothing pulls.</summary>
        static void Strand(MeshData into, in GoreSim.Sinew s, int which)
        {
            int first = into.VertexCount; if (first + SinewPoints * (SinewSides + 1) > into.Positions.Length || into.IndexCount + (SinewPoints - 1) * SinewSides * 6 > into.Indices.Length) return;
            var d = s.B - s.A; float l = d.Length(); if (l < 1e-3f) return; var t = d / l; var side = Vector3.Normalize(Vector3.Cross(t, MathF.Abs(t.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)); var up = Vector3.Cross(t, side);
            float turn = s.Seed * 1.7f + which * 2.4f, slack = (1 - s.Stretch) * MathF.Min(0.10f, 0.32f * l) + MathF.Min(0.02f, 0.12f * l), thick = s.Radius * (which == 0 ? 1 : 0.45f);
            for (int i = 0; i < SinewPoints; i++)
            {
                float u = i / (SinewPoints - 1f), belly = 4 * u * (1 - u), a = turn + u * 2.2f; var p = s.A + d * u + (side * MathF.Cos(a) + up * MathF.Sin(a)) * (belly * slack * (which == 0 ? 0.6f : 1.4f));
                float r = thick * (1.25f - belly * (0.45f + 0.45f * s.Stretch));
                for (int k = 0; k <= SinewSides; k++)
                {
                    float b = k * 2 * MathF.PI / SinewSides; var o = side * MathF.Cos(b) + up * MathF.Sin(b); int v = into.VertexCount++;
                    into.Positions[v] = p + o * r; into.Normals[v] = o; into.Uv0[v] = new Vector4(k / (float)SinewSides, u * l, 1, 1); // w: raw flesh instead of gut
                }
                if (i > 0) for (int k = 0; k < SinewSides; k++) { int v = first + (i - 1) * (SinewSides + 1) + k; into.Quad(v, v + 1, v + SinewSides + 2, v + SinewSides + 1); }
            }
        }

        /// <summary>_Chunk in Chum/Gore: fur colour and how bloody.</summary>
        public static Vector4 Look(in Chunk c) => new Vector4(c.Tint == 0 ? new Vector3(0.2f, 0.1f, 0.05f) : Materials.Linear(c.Tint), c.Blood);
        /// <summary>The models of one loose piece and where each goes. Half bodies have limbs that swing: those come with poses, GoreSim.Limbs.Poses. Returns how many were written.</summary>
        public static int Pieces(in Chunk c, LimbPose[] poses, GorePiece[] into)
        {
            var at = Place(c); into[0] = new GorePiece { Mesh = c.Mesh, At = at }; if (!HalfBody.Is(c.Mesh)) return 1;
            ref readonly var h = ref HalfBody.Of(c.Mesh); var p = c.Limbs > 0 ? poses[c.Limbs - 1] : LimbPose.Straight; into[1] = Limb(c, h, h.First, p.Upper0, p.Lower0, at); into[2] = Limb(c, h, h.Second, p.Upper1, p.Lower1, at); return 3;
        }
        static GorePiece Limb(in Chunk c, in HalfBody.Half h, in HalfBody.Limb l, Quaternion upper, Quaternion lower, in Matrix4x4 trunk)
        {
            var at = Matrix4x4.CreateFromQuaternion(upper); at.Translation = l.Root - h.InApe; var limb = new GorePiece { Mesh = l.Torn, At = at * trunk }; if ((c.Gone & l.Flag) != 0) return limb;
            var bend = Quaternion.Conjugate(upper) * lower; if (bend.W < 0) bend = -bend;   // the short way round
            limb.Mesh = l.Whole; limb.Hinge = new Vector4(l.Bend - l.Root, l.Reach); limb.Bend = new Vector4(bend.X, bend.Y, bend.Z, bend.W); return limb;
        }
        static Matrix4x4 Place(in Chunk c) => Matrix4x4.CreateScale(c.Scale * (1 + 0.08f * c.Crush), c.Scale * (1 + 0.08f * c.Crush), c.Scale * (1 - 0.32f * c.Crush)) * Matrix4x4.CreateFromQuaternion(c.Rotation) * Matrix4x4.CreateTranslation(c.Position);
    }
}
