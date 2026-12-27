using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>How Chum/Fx draws a particle. The shader counts on this order.</summary>
    public enum ParticleLook : byte { Puff, Drop, Flame, Spark, Bubble, Chip, Flash, Smoke }

    /// <summary>Everything that flies about and is not gore. Same order as Chum.Rendering.FxKind.</summary>
    public enum FxBurst : byte { SplashSmall, SplashBig, BreachColumn, Bubbles, WoodChips, StoneChips, Leaves, Sparks, SandPuff, Smoke, Explosion, ExplosionUnderwater, Rain, FireFlame, CraftPuff, HitFlash }

    /// <summary>One particle system for the whole game, so that all of it is one draw call. No allocation after the constructor.</summary>
    public sealed class FxSim
    {
        struct Particle { public Vector3 At, V; public Vector4 Color; public float Age, Life, Size, Grow, Fall, Drag, Spin, Turn; public ParticleLook Look; }
        struct Loop { public int Id; public FxBurst Kind; public Vector3 At; public float Size, Smoke, Spark; }
        public struct Ring { public Vector3 At; public float Age, Life, Size; }

        readonly Particle[] all; int count;
        readonly Loop[] loops = new Loop[48]; int loopCount, nextId = 1;
        public readonly Ring[] Rings = new Ring[12]; public int RingCount;
        readonly float[] distance; readonly int[] order;
        uint seed = 0x9E3779B9;
        double time; float storm;

        public FxSim(bool desktop) { int n = desktop ? 1600 : 600; all = new Particle[n]; distance = new float[n]; order = new int[n]; }
        public int Count => count;

        float R() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed & 0xFFFFFF) / 16777216f; }
        float R(float a, float b) => a + (b - a) * R();
        Vector3 Ball() { float z = R(-1, 1), a = R(0, 6.2832f), s = MathF.Sqrt(1 - z * z); return new Vector3(s * MathF.Cos(a), z, s * MathF.Sin(a)); }

        void Add(ParticleLook look, Vector3 at, Vector3 v, Vector4 color, float size, float life, float grow = 0, float fall = 9.8f, float drag = 0.4f)
        {
            // When full, the newest matters more than some old one.
            int i = count < all.Length ? count++ : (int)(R() * (all.Length - 1));
            all[i] = new Particle { At = at, V = v, Color = color, Size = size, Life = life, Grow = grow, Fall = fall, Drag = drag, Spin = R(0, 6.2832f), Turn = R(-1, 1), Look = look };
        }

        static readonly Vector4 White = new Vector4(0.90f, 0.94f, 0.95f, 1), Water = new Vector4(0.80f, 0.92f, 0.95f, 0.9f), Sand = new Vector4(0.62f, 0.50f, 0.33f, 0.55f),
            Soot = new Vector4(0.05f, 0.05f, 0.055f, 0.55f), Glow = new Vector4(1.0f, 0.50f, 0.15f, 1);

        void Splash(Vector3 at, float s, int drops, int puffs, float rise)
        {
            for (int i = 0; i < drops; i++)
            {
                float a = R(0, 6.2832f), up = rise * R(0.35f, 1) , outward = rise * R(0.12f, 0.45f); var o = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                Add(ParticleLook.Drop, at + o * (s * R(0.2f, 0.7f)), o * outward + Vector3.UnitY * up, Water, s * R(0.012f, 0.045f), R(0.6f, 1.2f) * MathF.Sqrt(rise) * 0.5f, 0, 9.8f, 0.15f);
            }
            for (int i = 0; i < puffs; i++)
            {
                float a = R(0, 6.2832f); var o = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                Add(ParticleLook.Puff, at + o * (s * R(0, 0.6f)), o * (rise * R(0.05f, 0.3f)) + Vector3.UnitY * (rise * R(0.2f, 0.75f)), new Vector4(White.X, White.Y, White.Z, R(0.55f, 0.95f)), s * R(0.16f, 0.42f), R(0.5f, 1.1f) * MathF.Sqrt(rise) * 0.5f, 1.1f, 7.5f, 0.9f);
            }
            if (RingCount == Rings.Length) { Array.Copy(Rings, 1, Rings, 0, Rings.Length - 1); RingCount--; }
            Rings[RingCount++] = new Ring { At = at, Life = 1.6f + s * 0.8f, Size = s };
        }

        public void Play(FxBurst kind, Vector3 at, Vector3 dir, float size = 1)
        {
            float s = size;
            switch (kind)
            {
                case FxBurst.SplashSmall: Splash(at, 0.5f * s, 18, 7, 2.2f * MathF.Sqrt(s)); break;
                case FxBurst.SplashBig: Splash(at, 1.2f * s, 60, 26, 4.8f * MathF.Sqrt(s)); break;
                case FxBurst.BreachColumn: Splash(at, 2.6f * s, 190, 85, 8.5f * MathF.Sqrt(s)); break;
                case FxBurst.Bubbles: for (int i = 0; i < 14 * s + 4; i++) Add(ParticleLook.Bubble, at + Ball() * (0.22f * s), Ball() * 0.5f + dir * 0.4f, new Vector4(1, 1, 1, 0.9f), R(0.006f, 0.030f) * MathF.Sqrt(s), R(1.2f, 2.8f), 0.05f, -2.2f, 2.4f); break;
                case FxBurst.WoodChips: for (int i = 0; i < 16; i++) Add(ParticleLook.Chip, at, (dir + Ball() * 0.9f) * R(1.2f, 3.4f) + Vector3.UnitY * 1.2f, new Vector4(0.52f, 0.33f, 0.17f, 1) * R(0.7f, 1.2f), 0.022f * s * R(0.5f, 1.4f), R(0.5f, 1.0f)); Add(ParticleLook.Puff, at, dir * 0.6f, new Vector4(0.6f, 0.45f, 0.28f, 0.25f), 0.10f * s, 0.5f, 1.6f, 0.4f, 2); break;
                case FxBurst.StoneChips: for (int i = 0; i < 13; i++) Add(ParticleLook.Chip, at, (dir + Ball() * 0.8f) * R(1.5f, 4) + Vector3.UnitY, new Vector4(0.33f, 0.33f, 0.34f, 1) * R(0.6f, 1.3f), 0.016f * s * R(0.5f, 1.4f), R(0.4f, 0.9f)); for (int i = 0; i < 6; i++) Add(ParticleLook.Spark, at, (dir + Ball()) * R(2, 5), Glow, 0.010f * s, R(0.15f, 0.4f)); Add(ParticleLook.Puff, at, dir * 0.5f, new Vector4(0.5f, 0.5f, 0.5f, 0.3f), 0.10f * s, 0.6f, 1.6f, 0.4f, 2); break;
                case FxBurst.Leaves: for (int i = 0; i < 14; i++) Add(ParticleLook.Chip, at + Ball() * 0.35f * s, Ball() * 1.2f + dir, new Vector4(0.10f, 0.26f, 0.04f, 1) * R(0.6f, 1.6f), 0.035f * s * R(0.6f, 1.3f), R(1.2f, 2.4f), 0, 2.2f, 2.6f); break;
                case FxBurst.Sparks: for (int i = 0; i < 24 * MathF.Sqrt(s); i++) Add(ParticleLook.Spark, at, (dir + Ball() * 0.7f) * R(1.5f, 5), Glow, 0.011f * R(0.6f, 1.5f), R(0.25f, 0.9f), 0, 6, 0.6f); break;
                case FxBurst.SandPuff: for (int i = 0; i < 6; i++) Add(ParticleLook.Puff, at, (dir + Ball() * 0.6f) * R(0.2f, 0.8f), Sand, 0.10f * s * R(0.6f, 1.3f), R(0.35f, 0.8f), 1.5f, 0.8f, 2.5f); break;
                case FxBurst.Smoke: for (int i = 0; i < 5; i++) Add(ParticleLook.Smoke, at + Ball() * 0.1f * s, Vector3.UnitY * R(0.4f, 0.9f), Soot, 0.18f * s, R(1.2f, 2.4f), 0.9f, -0.3f, 0.6f); break;
                case FxBurst.Explosion:
                    Add(ParticleLook.Flash, at, Vector3.Zero, new Vector4(1, 0.72f, 0.38f, 1), 3.2f * s, 0.14f, 1, 0);
                    for (int i = 0; i < 16; i++) { var o = Ball(); Add(ParticleLook.Flash, at + o * 0.3f * s, o * R(1, 4) * s, new Vector4(1, 0.36f, 0.07f, 0.9f), 0.55f * s * R(0.6f, 1.3f), R(0.18f, 0.45f), 1.8f, -1, 3); }
                    for (int i = 0; i < 24; i++) { var o = Ball(); Add(ParticleLook.Smoke, at + o * 0.4f * s, o * R(0.6f, 3) * s + Vector3.UnitY, Soot, 0.45f * s * R(0.6f, 1.3f), R(1.2f, 3), 0.9f, -0.5f, 1.6f); }
                    for (int i = 0; i < 46; i++) Add(ParticleLook.Spark, at, Ball() * R(3, 12) * MathF.Sqrt(s), Glow, 0.022f * R(0.6f, 1.6f), R(0.4f, 1.3f), 0, 7, 0.8f);
                    break;
                case FxBurst.ExplosionUnderwater:
                    Add(ParticleLook.Flash, at, Vector3.Zero, new Vector4(0.5f, 0.95f, 1, 1), 3 * s, 0.16f, 1, 0);
                    for (int i = 0; i < 70; i++) { var o = Ball(); Add(ParticleLook.Bubble, at + o * 0.4f * s, o * R(1, 7) * s, Vector4.One, R(0.02f, 0.11f) * s, R(1, 3), 0.1f, -2.6f, 3); }
                    for (int i = 0; i < 18; i++) { var o = Ball(); Add(ParticleLook.Puff, at + o * 0.3f * s, o * R(1, 4) * s, new Vector4(0.8f, 0.95f, 1, 0.6f), 0.4f * s, R(0.6f, 1.4f), 1.2f, -1.5f, 3); }
                    break;
                case FxBurst.CraftPuff: for (int i = 0; i < 9; i++) { var o = Ball(); Add(ParticleLook.Puff, at + o * 0.05f, o * R(0.3f, 0.9f), new Vector4(0.95f, 0.88f, 0.72f, 0.5f), 0.07f * s, R(0.3f, 0.6f), 1.4f, -0.2f, 3); } for (int i = 0; i < 10; i++) Add(ParticleLook.Spark, at, Ball() * R(0.5f, 1.8f), new Vector4(1, 0.75f, 0.35f, 1), 0.007f, R(0.3f, 0.7f), 0, 1.5f, 1); break;
                case FxBurst.HitFlash: Add(ParticleLook.Flash, at, Vector3.Zero, new Vector4(1, 0.85f, 0.7f, 0.8f), 0.28f * s, 0.10f, 1, 0); break;
                case FxBurst.FireFlame: Flame(at, s, 0.02f); break;
                case FxBurst.Rain: break;               // drawn by Chum/Rain, not as particles
            }
        }

        // ------------------------------------------------------------------ loops
        /// <summary>A flame, a smoking or bubbling place. Move it with Place, end it with Remove.</summary>
        public int Attach(FxBurst kind, Vector3 at, float size)
        {
            if (loopCount == loops.Length) return 0;
            loops[loopCount++] = new Loop { Id = nextId, Kind = kind, At = at, Size = size, Smoke = R(), Spark = R() };
            return nextId++;
        }

        public void Place(int id, Vector3 at) { for (int i = 0; i < loopCount; i++) if (loops[i].Id == id) { loops[i].At = at; return; } }
        public void Remove(int id) { for (int i = 0; i < loopCount; i++) if (loops[i].Id == id) { loops[i] = loops[--loopCount]; return; } }

        void Flame(Vector3 at, float s, float dt) { if (R() < dt * 9) Add(ParticleLook.Spark, at + Ball() * 0.05f * s, new Vector3(R(-0.3f, 0.3f), R(0.8f, 1.8f), R(-0.3f, 0.3f)), Glow, 0.006f * MathF.Sqrt(s), R(0.4f, 1.1f), 0, -0.6f, 0.5f); }

        public void Step(float dt, double now, float storm01, float windHeading, float windSpeed)
        {
            time = now; storm = storm01;
            var wind = new Vector3(MathF.Sin(windHeading), 0, MathF.Cos(windHeading)) * windSpeed;
            for (int i = 0; i < loopCount; i++)
            {
                ref var l = ref loops[i];
                if (l.Kind == FxBurst.FireFlame)
                {
                    Flame(l.At, l.Size, dt);
                    l.Smoke += dt * 3; if (l.Smoke > 1) { l.Smoke = 0; if (l.Size > 0.6f) Add(ParticleLook.Smoke, l.At + Vector3.UnitY * (0.45f * l.Size), Vector3.UnitY * R(0.5f, 0.9f), new Vector4(0.10f, 0.095f, 0.09f, 0.22f), 0.13f * l.Size, R(1.8f, 3.2f), 0.8f, -0.25f, 0.4f); }
                }
                else { l.Smoke += dt * 6; if (l.Smoke > 1) { l.Smoke = 0; Play(l.Kind, l.At, Vector3.UnitY, l.Size); } }
            }
            for (int i = 0; i < count; i++)
            {
                ref var p = ref all[i]; p.Age += dt;
                if (p.Age >= p.Life) { all[i--] = all[--count]; continue; }
                bool airy = p.Look == ParticleLook.Puff || p.Look == ParticleLook.Smoke;
                p.V.Y -= p.Fall * dt; p.V += ((airy ? wind * 0.35f : Vector3.Zero) - p.V) * MathF.Min(1, p.Drag * dt);
                p.At += p.V * dt; p.Size += p.Size * p.Grow * dt; p.Spin += p.Turn * dt * (p.Look == ParticleLook.Chip ? 9 : 0.5f);
                if (p.Look == ParticleLook.Bubble) { if (p.At.Y > OceanWaves.Height(p.At.X, p.At.Z, now, storm01)) p.Age = p.Life; }
                else if (p.V.Y < 0 && p.At.Y < 3 && (p.Look == ParticleLook.Drop || p.Look == ParticleLook.Puff && p.Fall > 2) && p.At.Y < OceanWaves.Height(p.At.X, p.At.Z, now, storm01)) p.Age = p.Life;
            }
            for (int i = 0; i < RingCount; i++) { Rings[i].Age += dt; if (Rings[i].Age >= Rings[i].Life) { Rings[i--] = Rings[--RingCount]; } }
        }

        /// <summary>A soft halo round everything that shines, stronger the darker it is. Call after Build.</summary>
        public static void Glows(Quads into, SceneLights lights, float day01, float storm01)
        {
            float k = 0.010f + 0.055f * (1 - day01) + 0.03f * storm01;
            for (int i = 0; i < lights.Count; i++)
            {
                var p = lights.Position[i]; var c = lights.Color[i]; float power = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
                into.Add(new Vector3(p.X, p.Y, p.Z), new Vector4(c.X / power, c.Y / power, c.Z / power, k), 0.42f + 0.16f * power, 0, Vector3.Zero, (float)ParticleLook.Flash);
            }
        }

        /// <summary>Writes the quads, far ones first.</summary>
        public void Build(Quads into, Vector3 eye)
        {
            into.Clear();
            for (int i = 0; i < count; i++) { distance[i] = -Vector3.DistanceSquared(all[i].At, eye); order[i] = i; }
            Array.Sort(distance, order, 0, count);
            for (int k = 0; k < count; k++)
            {
                ref var p = ref all[order[k]]; float t = p.Age / p.Life; var c = p.Color;
                c.W *= p.Look == ParticleLook.Puff || p.Look == ParticleLook.Smoke ? MathF.Min(1, t * 9) * (1 - t) * (2 - (1 - t)) : p.Look == ParticleLook.Chip || p.Look == ParticleLook.Bubble ? MathF.Min(1, (1 - t) * 5) : 1 - t * t;
                into.Add(p.At, c, p.Size, p.Spin, p.V, (float)p.Look);
            }
            for (int i = 0; i < loopCount; i++)
            {
                ref var l = ref loops[i]; if (l.Kind != FxBurst.FireFlame) continue;
                // A few tongues that stay put and breathe; the shader makes them lick.
                int tongues = l.Size > 0.6f ? 7 : 3; float s = l.Size, t = (float)(time % 1000);
                for (int k = 0; k < tongues; k++)
                {
                    float a = k * 2.399f, d = k == 0 ? 0 : 0.17f * s * MathF.Sqrt(k / (float)tongues), beat = 0.86f + 0.14f * MathF.Sin(t * (5 + k) + l.Id * 1.7f + k * 2), tall = (k == 0 ? 0.30f : 0.20f + 0.05f * MathF.Sin(k * 7.1f)) * s * beat;
                    into.Add(l.At + new Vector3(MathF.Cos(a) * d, tall * 1.05f, MathF.Sin(a) * d), Vector4.One, tall, k * 1.3f + l.Id, new Vector3(0, 1.4f, 0), (float)ParticleLook.Flame);
                }
            }
        }
    }
}
