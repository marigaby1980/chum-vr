using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// Soft dark patches on wood and sand under whatever stands there or hovers just above. They tell the eye what stands and what floats, and a player how far
    /// a hand is from what it is about to push against, also at hours when the sun throws no clear shadow. They are quads of the effects mesh, so they cost no
    /// draw call. On a raft each patch is cut along the cells of the deck: nothing dark hangs over the water beside it.
    /// </summary>
    public sealed class ContactShade
    {
        /// <summary>half: size of what stands there, from its middle, along Along and across; soft: how far the dark reaches beyond it.</summary>
        struct Patch { public RaftState Raft; public Vector3 At; public Vector2 Along, Half; public float Soft, Strength; }

        const float Far = 12, Fading = 4, OnDeck = 0.006f, OnSand = 0.022f;
        readonly Patch[] all = new Patch[72]; int count;
        public int Count => count;
        public void Clear() => count = hullCount = 0;

        // ------------------------------------------------------------------ who throws one

        /// <summary>The body and both hands. Call it with the pose that is drawn.</summary>
        public void Ape(WorldState w, PlayerState p, Vector3 eye)
        {
            if ((p.LostLimbs & (LimbFlags.Burst | LimbFlags.Halved)) != 0 || Vector3.DistanceSquared(p.Pose.Head, eye) > Far * Far) return;
            Under(w, p.Pose.Head - Vector3.UnitY * 0.50f, eye, 0.46f, 0.80f, 0.56f);
            if ((p.LostLimbs & LimbFlags.ArmLeft) == 0) Under(w, p.Pose.HandL, eye, 0.16f, 0.38f, 0.62f);
            if ((p.LostLimbs & LimbFlags.ArmRight) == 0) Under(w, p.Pose.HandR, eye, 0.16f, 0.38f, 0.62f);
        }

        /// <summary>Under something that moves: darkest where it touches, wider and fainter the higher it is, gone at reach.</summary>
        public void Under(WorldState w, Vector3 from, Vector3 eye, float radius, float reach, float strength)
        {
            float far = Vector3.Distance(from, eye); if (far > Far || !Below(w, from, reach, out var raft, out var at, out float height)) return;
            float h = Math.Clamp(height / reach, 0, 1);
            Add(new Patch { Raft = raft, At = at, Along = Vector2.UnitX, Soft = radius * (1 + 1.3f * h), Strength = strength * (1 - h) * (1 - h) * Fade(far) });
        }

        public void Structure(WorldState w, StructureState s, Vector3 eye)
        {
            var (middle, half, soft, strength) = Foot(s.Kind); if (strength == 0) return;
            float far = Vector3.Distance(w.WorldPosition(s), eye); if (far > Far) return;
            RaftState raft = null; if (s.RaftId != 0 && !w.Rafts.TryGetValue(s.RaftId, out raft)) return;
            var x = Vector3.Transform(Vector3.UnitX, s.Rotation); var along = new Vector2(x.X, x.Z); along = along.LengthSquared() > 1e-6f ? Vector2.Normalize(along) : Vector2.UnitX;
            Add(new Patch { Raft = raft, At = s.Position + Vector3.Transform(new Vector3(middle.X, 0, middle.Y), s.Rotation), Along = along, Half = half, Soft = soft, Strength = strength * Fade(far) });
        }

        static float Fade(float far) => Math.Clamp((Far - far) / Fading, 0, 1);

        /// <summary>What touches the ground, measured on the models. A fire lights its surroundings; a ladder and spikes hang over the side.</summary>
        static (Vector2 middle, Vector2 half, float soft, float strength) Foot(StructureKind kind) => kind switch
        {
            StructureKind.Workbench => (default, new Vector2(0.54f, 0.25f), 0.42f, 0.60f), StructureKind.Forge => (new Vector2(0, -0.06f), new Vector2(0.60f, 0.42f), 0.50f, 0.64f),
            StructureKind.StashChest => (default, new Vector2(0.48f, 0.24f), 0.40f, 0.70f), StructureKind.Mast => (default, new Vector2(0.14f, 0.14f), 0.62f, 0.62f),
            StructureKind.Rudder => (default, new Vector2(0.12f, 0.34f), 0.34f, 0.48f), StructureKind.Anchor => (new Vector2(0, 0.08f), new Vector2(0.16f, 0.22f), 0.32f, 0.52f),
            StructureKind.Railing => (new Vector2(0, -0.04f), new Vector2(0.72f, 0.02f), 0.28f, 0.44f), StructureKind.WallPanel => (new Vector2(0, -0.10f), new Vector2(0.72f, 0.05f), 0.55f, 0.62f),
            StructureKind.Ballista => (default, new Vector2(0.28f, 0.28f), 0.52f, 0.58f), StructureKind.LanternPost => (default, new Vector2(0.08f, 0.08f), 0.44f, 0.56f),
            StructureKind.RainCatcher => (default, new Vector2(0.32f, 0.32f), 0.60f, 0.48f), StructureKind.Idol => (default, new Vector2(0.62f, 0.58f), 0.65f, 0.62f),
            _ => default,
        };

        void Add(in Patch p) { if (p.Strength > 0.01f && count < all.Length) all[count++] = p; }

        const int MostHulls = 6, MostSquares = 160; const float HullSoft = 0.24f, HullDark = 0.86f;
        readonly RaftState[] hulls = new RaftState[MostHulls]; int hullCount;

        /// <summary>Rafts seen from under water. The sea hides what is above its surface, so between the waves only a few loose logs would be left of the way out.
        /// One soft dark shape just below the surface, wherever that is at the moment, makes a raft of them again.</summary>
        public void Hulls(WorldState w, Vector3 eye)
        {
            hullCount = 0; if (eye.Y > OceanWaves.Height(eye.X, eye.Z, w.Time, w.Storm01) + 0.1f) return;
            foreach (var kv in w.Rafts) if (hullCount < MostHulls && Vector3.DistanceSquared(kv.Value.Position, eye) < 50 * 50) hulls[hullCount++] = kv.Value;
        }

        void Hull(Quads into, RaftState r, ref int left)
        {
            const float h = Tuning.CellSize / 2;
            foreach (var kv in r.Cells)
            {
                if (left-- <= 0) return; var c = kv.Key.LocalCentre; Span<float> cut = stackalloc float[4], box = stackalloc float[4]; // -x +x -z +z
                for (int i = 0; i < 4; i++)
                {
                    int side = (i & 1) * 2 - 1; bool on = r.Cells.ContainsKey(new CellCoord(kv.Key.X + (i < 2 ? side : 0), kv.Key.Z + (i < 2 ? 0 : side))); float at = i < 2 ? c.X : c.Z;
                    cut[i] = at + side * (on ? h : h + HullSoft); box[i] = at + side * (on ? h * 3 : h); // where it goes on, the edge is out of sight behind the neighbour
                }
                float mx = (box[0] + box[1]) / 2, mz = (box[2] + box[3]) / 2; var shape = new Vector4((box[1] - box[0]) / 2, (box[3] - box[2]) / 2, HullSoft, HullDark);
                for (int k = 0; k < 4; k++) { float x = cut[k == 1 || k == 2 ? 1 : 0], z = cut[k > 1 ? 3 : 2]; into.Corner(k, r.ToWorld(new Vector3(x, 0, z)), -Vector3.UnitY, x - mx, z - mz, x, shape, (float)ParticleLook.Shade); }
            }
        }

        // ------------------------------------------------------------------ what lies below

        /// <summary>The deck or the ground straight under a point, if it is within reach. at is in the raft's own space on a raft.</summary>
        static bool Below(WorldState w, Vector3 from, float reach, out RaftState raft, out Vector3 at, out float height)
        {
            foreach (var kv in w.Rafts)
            {
                var r = kv.Value; if (Vector3.DistanceSquared(r.Position, from) > 40 * 40) continue;
                var l = r.ToLocal(from); if (l.Y > reach || l.Y < -0.25f || !r.Cells.ContainsKey(RaftBuilding.CellAt(l))) continue;
                raft = r; at = new Vector3(l.X, 0, l.Z); height = MathF.Max(0, l.Y); return true;
            }
            raft = null; float ground = WorldGen.Height(from.X, from.Z); at = new Vector3(from.X, ground, from.Z); height = MathF.Max(0, from.Y - ground); return from.Y - ground < reach && from.Y - ground > -0.4f;
        }

        // ------------------------------------------------------------------ drawing

        /// <summary>Writes the patches and forgets them. They belong under everything else that is in the mesh.</summary>
        public void Build(Quads into)
        {
            const float s = Tuning.CellSize; int left = MostSquares; for (int i = 0; i < hullCount; i++) { Hull(into, hulls[i], ref left); hulls[i] = null; } hullCount = 0;
            for (int i = 0; i < count; i++)
            {
                ref var p = ref all[i]; float hx = p.Half.X + p.Soft, hz = p.Half.Y + p.Soft, c = p.Along.X, d = p.Along.Y, ex = MathF.Abs(c) * hx + MathF.Abs(d) * hz, ez = MathF.Abs(d) * hx + MathF.Abs(c) * hz;
                if (p.Raft == null) { Piece(into, p, p.At.X - ex, p.At.X + ex, p.At.Z - ez, p.At.Z + ez); continue; }
                var lo = RaftBuilding.CellAt(new Vector3(p.At.X - ex, 0, p.At.Z - ez)); var hi = RaftBuilding.CellAt(new Vector3(p.At.X + ex, 0, p.At.Z + ez));
                for (int z = lo.Z; z <= hi.Z; z++)
                    for (int x = lo.X; x <= hi.X; x++)
                        if (p.Raft.Cells.ContainsKey(new CellCoord((sbyte)x, (sbyte)z)))
                            Piece(into, p, MathF.Max(p.At.X - ex, (x - 0.5f) * s), MathF.Min(p.At.X + ex, (x + 0.5f) * s), MathF.Max(p.At.Z - ez, (z - 0.5f) * s), MathF.Min(p.At.Z + ez, (z + 0.5f) * s));
            }
            count = 0;
        }

        static void Piece(Quads into, in Patch p, float x0, float x1, float z0, float z1)
        {
            if (x1 - x0 < 0.002f || z1 - z0 < 0.002f) return;
            var shape = new Vector4(p.Half.X, p.Half.Y, p.Soft, p.Strength); var up = p.Raft != null ? Vector3.Transform(Vector3.UnitY, p.Raft.Rotation) : Vector3.UnitY;
            for (int k = 0; k < 4; k++)
            {
                float x = k == 1 || k == 2 ? x1 : x0, z = k > 1 ? z1 : z0, dx = x - p.At.X, dz = z - p.At.Z;
                var at = p.Raft != null ? p.Raft.ToWorld(new Vector3(x, OnDeck, z)) : new Vector3(x, WorldGen.Height(x, z) + OnSand, z);
                into.Corner(k, at, up, dx * p.Along.X + dz * p.Along.Y, dz * p.Along.X - dx * p.Along.Y, 0, shape, (float)ParticleLook.Shade);
            }
        }
    }
}
