using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>How Chum/Fx draws a particle. The shader counts on this order.</summary>
    public enum ParticleLook : byte { Puff, Drop, Flame, Spark, Bubble, Chip, Flash, Smoke, Ink, Ribbon, Sheet, Spray, Shade, Halo }

    /// <summary>Everything that flies about and is not gore. Same order as Chum.Rendering.FxKind.</summary>
    public enum FxBurst : byte { SplashSmall, SplashBig, BreachColumn, Bubbles, WoodChips, StoneChips, Leaves, Sparks, SandPuff, Smoke, Explosion, ExplosionUnderwater, Rain, FireFlame, CraftPuff, HitFlash }

    /// <summary>One particle system for the whole game, so that all of it is one draw call. No allocation after the constructor.</summary>
    public sealed class FxSim
    {
        struct Particle { public Vector3 At, V; public Vector4 Color; public float Age, Life, Size, Grow, Fall, Drag, Spin, Turn; public ParticleLook Look; }
        /// <summary>A curtain of water thrown up round a splash. Each row left the sea a little later than the one above it, so it curves, stretches and falls by itself.</summary>
        struct Curtain { public Vector3 At; public float Angle, Span, Radius, Out, Up, Age, Life, Feed, Seed, Strength; }
        struct Loop { public int Id; public FxBurst Kind; public Vector3 At; public float Size, Smoke, Spark; }
        public struct Ring { public Vector3 At; public float Age, Life, Size; }

        readonly Particle[] all; int count;
        readonly Loop[] loops = new Loop[48]; int loopCount, nextId = 1;
        public readonly Ring[] Rings = new Ring[12]; public int RingCount;
        /// <summary>What stands on the ground this frame; fill it before Build.</summary>
        public readonly ContactShade Shade = new ContactShade();
        readonly float[] distance; readonly int[] order;
        readonly Curtain[] curtains; int curtainCount; float shed, gale; double clock;
        uint seed = 0x9E3779B9;
        double time; float storm;

        public FxSim(bool desktop) { int n = desktop ? 1600 : 600; all = new Particle[n]; distance = new float[n]; order = new int[n]; curtains = new Curtain[desktop ? 60 : 18]; }
        public int Count => count;

        float R() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed & 0xFFFFFF) / 16777216f; }
        float R(float a, float b) => a + (b - a) * R();
        /// <summary>Sizes of drops: nearly all are small, one in twenty is a blob. That is what makes a splash look big.</summary>
        float Bead() { float k = R(); k *= k; k *= k; return 0.26f + 0.24f * R() + 2.2f * k * k; }
        Vector3 Ball() { float z = R(-1, 1), a = R(0, 6.2832f), s = MathF.Sqrt(1 - z * z); return new Vector3(s * MathF.Cos(a), z, s * MathF.Sin(a)); }

        void Add(ParticleLook look, Vector3 at, Vector3 v, Vector4 color, float size, float life, float grow = 0, float fall = 9.8f, float drag = 0.4f)
        {
            // When full, the newest matters more than some old one.
            int i = count < all.Length ? count++ : (int)(R() * (all.Length - 1));
            all[i] = new Particle { At = at, V = v, Color = color, Size = size, Life = life, Grow = grow, Fall = fall, Drag = drag, Spin = R(0, 6.2832f), Turn = R(-1, 1), Look = look };
        }

        static readonly Vector4 White = new Vector4(0.90f, 0.94f, 0.95f, 1), Water = new Vector4(0.80f, 0.92f, 0.95f, 0.9f), Sand = new Vector4(0.62f, 0.50f, 0.33f, 0.55f),
            Soot = new Vector4(0.05f, 0.05f, 0.055f, 0.55f), Glow = new Vector4(1.0f, 0.50f, 0.15f, 1);

        /// <summary>s: how wide the hole in the water is, rise: how fast the water leaves, m/s. way: where the thing that made it was going, zero = straight down.</summary>
        void Splash(Vector3 at, float s, int sheets, int drops, int clusters, int puffs, float rise, Vector3 way = default)
        {
            // An event says where a body was; the water may be metres above or below that, in a storm most of all.
            float sea = OceanWaves.Height(at.X, at.Z, clock, gale); if (MathF.Abs(at.Y - sea) < 5) at.Y = sea;
            float first = R(0, 6.2832f);
            for (int i = 0; i < sheets; i++)
            {
                // Two rings: a tall steep one inside, a low one that is thrown further out.
                bool low = i % 3 == 2; float a = first + i * 6.2832f / sheets + R(-0.25f, 0.25f), up = rise * (low ? R(0.40f, 0.60f) : R(0.62f, 1.0f)); int k = curtainCount; if (k < curtains.Length) curtainCount++; else k = (int)(R() * (curtains.Length - 1));
                curtains[k] = new Curtain { At = at + way * (R(-0.2f, 0.5f) * s), Angle = a, Span = R(0.75f, 1.35f) * (low ? 1.3f : 1), Radius = s * (low ? 0.62f : 0.45f), Out = rise * (low ? R(0.40f, 0.62f) : R(0.16f, 0.34f)), Up = up, Feed = up * R(0.030f, 0.050f), Life = up * 0.2f + 0.25f, Seed = R(), Strength = R(0.75f, 1) };
                // The lip tears into drops that fly on just ahead of it.
                for (int q = drops > 20 ? 8 : 4; q > 0; q--)
                {
                    var v = Throw(curtains[k], R(-0.95f, 0.95f), out var lip); bool fine = q % 4 == 0;
                    Add(fine ? ParticleLook.Spray : ParticleLook.Drop, at + lip * curtains[k].Radius, v * R(0.94f, 1.12f), fine ? new Vector4(White.X, White.Y, White.Z, 0.9f) : Water, fine ? 0.06f + 0.05f * s : (0.007f + 0.006f * MathF.Sqrt(s)) * Bead(), v.Y * 0.2f + R(0.1f, 0.3f), fine ? 0.6f : 0, 9.8f, 0.1f);
                }
            }
            // Round a big body the sea stands up as a collar: low, wide, fed for as long as the body still pushes through.
            for (int i = 0; i < 9 && s > 1; i++)
            {
                float up = rise * R(0.24f, 0.40f); int k = curtainCount; if (k < curtains.Length) curtainCount++; else k = (int)(R() * (curtains.Length - 1));
                curtains[k] = new Curtain { At = at + way * (0.3f * s), Angle = first + i * 0.698f + R(-0.2f, 0.2f), Span = R(0.8f, 1.2f), Radius = s * R(0.62f, 0.80f), Out = rise * R(0.10f, 0.20f), Up = up, Feed = 0.42f, Life = up * 0.2f + 0.60f, Seed = R(), Strength = 1 };
            }
            // Drops stay the size of a fist or less however big the splash is; a bigger one has more of them.
            float bead = 0.007f + 0.006f * MathF.Sqrt(s);
            for (int i = 0; i < drops; i++)
            {
                float a = R(0, 6.2832f), k = R(), up = rise * (0.35f + 0.85f * k), outward = rise * R(0.12f, 0.55f) * (1.2f - 0.5f * k); var o = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                Add(ParticleLook.Drop, at + o * (s * R(0.35f, 0.75f)), o * outward + way * (rise * 0.2f) + Vector3.UnitY * up, Water, bead * Bead(), up * 0.2f + R(0.1f, 0.4f), 0, 9.8f, 0.12f);
            }
            for (int i = 0; i < clusters; i++)
            {
                float a = R(0, 6.2832f), k = R(), up = rise * (0.45f + 0.75f * k), outward = rise * R(0.10f, 0.50f); var o = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                Add(ParticleLook.Spray, at + o * (s * R(0.3f, 0.7f)), o * outward + way * (rise * 0.2f) + Vector3.UnitY * up, new Vector4(White.X, White.Y, White.Z, 0.9f), (0.07f + 0.05f * s) * R(0.7f, 1.4f), up * 0.2f + 0.2f, 0.9f, 9.8f, 0.25f);
            }
            for (int i = 0; i < puffs; i++)
            {
                float a = R(0, 6.2832f); var o = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                Add(ParticleLook.Puff, at + o * (s * R(0.2f, 0.9f)), o * (rise * R(0.05f, 0.3f)) + Vector3.UnitY * (rise * R(0.10f, 0.45f)), new Vector4(White.X, White.Y, White.Z, R(0.10f, 0.26f)), s * R(0.14f, 0.34f), R(0.6f, 1.2f) * MathF.Sqrt(rise) * 0.5f, 1.0f, 6, 0.9f);
            }
            if (RingCount == Rings.Length) { Array.Copy(Rings, 1, Rings, 0, Rings.Length - 1); RingCount--; }
            Rings[RingCount++] = new Ring { At = at, Life = 1.6f + s * 0.8f, Size = s };
        }

        public void Play(FxBurst kind, Vector3 at, Vector3 dir, float size = 1)
        {
            float s = size;
            switch (kind)
            {
                case FxBurst.SplashSmall: Splash(at, 0.30f * s, 4, 14, 4, 2, 2.3f * MathF.Sqrt(s)); break;
                case FxBurst.SplashBig: Splash(at, 0.75f * s, 9, 50, 16, 6, 4.6f * MathF.Sqrt(s), Flat(dir)); break;
                case FxBurst.BreachColumn: Splash(at, 1.9f * s, 13, 230, 84, 16, 8.2f * MathF.Sqrt(s), Flat(dir)); break;
                case FxBurst.Bubbles:
                    // Air that leaves a mouth: one after the other from the same place, so they climb as a thin column. Most are tiny.
                    int n = (int)(7 * s) + 3; for (int i = 0; i < n; i++) Bubble(at + Ball() * (0.02f * s), dir * 0.5f + Ball() * 0.12f, (0.0030f + 0.0210f * MathF.Pow(R(), 4)) * MathF.Sqrt(s), R(1.6f, 3.2f), i * 0.55f / n * R(0.7f, 1.3f)); break;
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
                    for (int i = 0; i < 70; i++) { var o = Ball(); Bubble(at + o * 0.4f * s, o * R(1, 7) * s, (0.006f + 0.07f * MathF.Pow(R(), 4)) * s, R(1, 3), 0); }
                    for (int i = 0; i < 18; i++) { var o = Ball(); Add(ParticleLook.Puff, at + o * 0.3f * s, o * R(1, 4) * s, new Vector4(0.8f, 0.95f, 1, 0.6f), 0.4f * s, R(0.6f, 1.4f), 1.2f, -1.5f, 3); }
                    break;
                case FxBurst.CraftPuff: for (int i = 0; i < 9; i++) { var o = Ball(); Add(ParticleLook.Puff, at + o * 0.05f, o * R(0.3f, 0.9f), new Vector4(0.95f, 0.88f, 0.72f, 0.5f), 0.07f * s, R(0.3f, 0.6f), 1.4f, -0.2f, 3); } for (int i = 0; i < 10; i++) Add(ParticleLook.Spark, at, Ball() * R(0.5f, 1.8f), new Vector4(1, 0.75f, 0.35f, 1), 0.007f, R(0.3f, 0.7f), 0, 1.5f, 1); break;
                case FxBurst.HitFlash: Add(ParticleLook.Flash, at, Vector3.Zero, new Vector4(1, 0.85f, 0.7f, 0.8f), 0.28f * s, 0.10f, 1, 0); break;
                case FxBurst.FireFlame: Flame(at, s, 0.02f); break;
                case FxBurst.Rain: break;               // drawn by Chum/Rain, not as particles
            }
        }

        static Vector3 Flat(Vector3 v) { v.Y = 0; float l = v.Length(); return l > 1 ? v / l : v; }

        /// <summary>later: seconds until it leaves; until then it is neither moved nor drawn.</summary>
        void Bubble(Vector3 at, Vector3 v, float size, float life, float later) { Add(ParticleLook.Bubble, at, v, new Vector4(1, 1, 1, R(0.6f, 1)), size, life, 0.06f, -1.5f - 90 * size, 3.2f); if (count < all.Length || later <= 0) all[count - 1].Age = -later; }

        /// <summary>
        /// Water that runs off whatever has just come out of the sea: jaws, flippers, tail. Call once per frame. place turns a point of a
        /// monster's bind pose into where it is now.
        /// </summary>
        public void Shed(WorldState w, double now, float dt, Func<MonsterState, Vector3, Vector3> place)
        {
            shed += dt * 60; int turns = Math.Min(3, (int)shed); shed -= (int)shed; if (turns == 0) return;
            foreach (var kv in w.Monsters)
            {
                var m = kv.Value; if (m.Action >= MonsterAction.Dying) continue; var def = MonsterTable.Get(m.Kind); float girth = def.BodyRadius * m.Scale, sea = OceanWaves.Height(m.Position.X, m.Position.Z, now, w.Storm01), pace = m.Velocity.Length();
                // All along something big that runs in the surface the sea breaks.
                if (girth > 0.8f && pace > 2) for (int t = turns * 2; t > 0; t--)
                {
                    var c = place(m, new Vector3(0, 0, def.HeadLength * 0.5f - R() * def.TailLength * 0.9f)); float h = OceanWaves.Height(c.X, c.Z, now, w.Storm01), down = h - c.Y; if (MathF.Abs(down) >= girth || R() > 0.25f + pace * 0.07f) continue;
                    var on = m.Velocity / pace; var side = new Vector3(on.Z, 0, -on.X) * (R() < 0.5f ? -1 : 1); var at = new Vector3(c.X, h, c.Z) + side * MathF.Sqrt(girth * girth - down * down); var v = side * R(0.4f, 1.6f) + on * (pace * 0.25f) + Vector3.UnitY * R(0.8f, 1.6f + 0.22f * pace); float up = v.Y * 0.2f + 0.15f;
                    if (R() < 0.4f) Add(ParticleLook.Drop, at, v, Water, 0.012f * Bead(), up, 0, 9.8f, 0.1f); else Add(ParticleLook.Spray, at, v, new Vector4(White.X, White.Y, White.Z, 0.8f), 0.13f * R(0.7f, 1.4f), up, 0.9f, 9.8f, 0.25f);
                }
                if (m.Position.Y < sea + girth * 0.8f) continue;
                float soaked = m.Kind == MonsterKind.Leviathan ? 0.7f : MathF.Exp(-0.35f * MathF.Max(0, (float)(now - m.ActionStart) - 1)); if (soaked < 0.06f) continue;
                for (int t = 0; t < turns; t++)
                    for (int k = 0; k < def.Parts.Length; k++)
                    {
                        var part = def.Parts[k]; if (part.Part == MonsterPart.Lure || part.Part == MonsterPart.MouthInside || R() > soaked * 0.8f) continue;
                        // From the underside of the part, a little ahead or behind.
                        var bind = part.Centre + new Vector3(R(-0.8f, 0.8f), part.Part == MonsterPart.Jaw ? -0.4f : -0.6f, R(-0.9f, 0.9f)) * part.Radius; var at = place(m, bind); if (at.Y < sea + 0.2f) continue;
                        var v = m.Velocity * 0.55f + Ball() * (0.25f * MathF.Sqrt(girth)); float bead = 0.006f + 0.008f * MathF.Sqrt(girth), fall = MathF.Sqrt(MathF.Max(0.1f, at.Y - sea) * 0.2f) + 0.15f;
                        if (R() < 0.45f) Add(ParticleLook.Drop, at, v, Water, bead * R(0.6f, 1.6f), fall, 0, 9.8f, 0.1f); else Add(ParticleLook.Spray, at, v, new Vector4(White.X, White.Y, White.Z, 0.7f), (0.06f + 0.05f * girth) * R(0.7f, 1.3f), fall, 0.7f, 9.8f, 0.2f);
                    }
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

        int[] torches;
        /// <summary>Lights the torches by the session board or puts them out. Call before Step, as often as you like.</summary>
        public void Torches(bool lit)
        {
            if (lit == (torches != null)) return;
            if (!lit) { foreach (int id in torches) Remove(id); torches = null; return; }
            torches = new int[CampTorches.Flames.Length];
            for (int i = 0; i < torches.Length; i++) torches[i] = Attach(FxBurst.FireFlame, CampTorches.Flames[i], 0.55f);
        }

        void Flame(Vector3 at, float s, float dt) { if (R() < dt * 9) Add(ParticleLook.Spark, at + Ball() * 0.05f * s, new Vector3(R(-0.3f, 0.3f), R(0.8f, 1.8f), R(-0.3f, 0.3f)), Glow, 0.006f * MathF.Sqrt(s), R(0.4f, 1.1f), 0, -0.6f, 0.5f); }

        public void Step(float dt, double now, float storm01, float windHeading, float windSpeed)
        { clock = now; gale = storm01;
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
                ref var p = ref all[i]; p.Age += dt; if (p.Age < 0) continue;
                if (p.Age >= p.Life) { all[i--] = all[--count]; continue; }
                bool airy = p.Look == ParticleLook.Puff || p.Look == ParticleLook.Smoke;
                p.V.Y -= p.Fall * dt; p.V += ((airy ? wind * 0.35f : Vector3.Zero) - p.V) * MathF.Min(1, p.Drag * dt);
                if (p.Look == ParticleLook.Bubble) { float sway = (0.05f + 3 * p.Size) * MathF.Min(1, p.Age * 2); p.V.X += sway * 7 * MathF.Cos(p.Age * 7 + p.Spin) * dt * p.Drag; p.V.Z += sway * 6 * MathF.Sin(p.Age * 6 + p.Turn * 3) * dt * p.Drag; }
                p.At += p.V * dt; p.Size += p.Size * p.Grow * dt; p.Spin += p.Turn * dt * (p.Look == ParticleLook.Chip ? 9 : 0.5f);
                if (p.Look == ParticleLook.Bubble) { if (p.At.Y > OceanWaves.Height(p.At.X, p.At.Z, now, storm01)) p.Age = p.Life; }
                else if (p.V.Y < 0 && p.At.Y < 3 && (p.Look == ParticleLook.Drop || p.Look == ParticleLook.Spray || p.Look == ParticleLook.Puff && p.Fall > 2) && p.At.Y < OceanWaves.Height(p.At.X, p.At.Z, now, storm01)) p.Age = p.Life;
            }
            for (int i = 0; i < curtainCount; i++) { curtains[i].Age += dt; if (curtains[i].Age >= curtains[i].Life) curtains[i--] = curtains[--curtainCount]; }
            for (int i = 0; i < RingCount; i++) { Rings[i].Age += dt; if (Rings[i].Age >= Rings[i].Life) { Rings[i--] = Rings[--RingCount]; } }
        }

        /// <summary>A soft halo round everything that shines, stronger the darker it is. Call after Build.</summary>
        public static void Glows(Quads into, SceneLights lights, float day01, float storm01)
        {
            float k = 0.010f + 0.055f * (1 - day01) + 0.03f * storm01;
            for (int i = 0; i < lights.Count; i++)
            {
                var p = lights.Position[i]; var c = lights.Color[i]; float power = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
                into.Add(new Vector3(p.X, p.Y, p.Z), new Vector4(c.X / power, c.Y / power, c.Z / power, k), 0.50f + 0.20f * power, 0, Vector3.Zero, (float)ParticleLook.Halo);
            }
        }

        const int Columns = 7, Rows = 5;
        readonly Vector3[] net = new Vector3[Columns * Rows], across = new Vector3[Columns * Rows]; readonly float[] left = new float[Rows];

        /// <summary>How the water leaves at one place along a sheet, u = -1 .. 1: every place a little differently, the middle hardest.</summary>
        static Vector3 Throw(in Curtain c, float u, out Vector3 o)
        {
            float k = (u + 1) * 0.5f * (Columns - 1), wild = MathF.Sin(k * 2.7f + c.Seed * 40) * 0.5f + MathF.Sin(k * 5.3f + c.Seed * 90) * 0.5f, a = c.Angle + c.Span * 0.5f * u + 0.05f * wild;
            o = new Vector3(MathF.Cos(a), 0, MathF.Sin(a)); return o * (c.Out * (1 + 0.15f * wild)) + Vector3.UnitY * (c.Up * (1 - 0.45f * u * u) * (1 + 0.12f * wild));
        }

        void Hang(Quads into, in Curtain c)
        {
            float age = c.Age / c.Life;
            for (int j = 0; j < Rows; j++) left[j] = MathF.Min(c.Age, c.Feed * j / (Rows - 1));
            for (int k = 0; k < Columns; k++)
            {
                var v = Throw(c, k / (Columns - 1f) * 2 - 1, out var o);
                for (int j = 0; j < Rows; j++) { float t = c.Age - left[j], power = 1 - 0.28f * j / (Rows - 1); net[k * Rows + j] = c.At + o * c.Radius + new Vector3(v.X, 0, v.Z) * t + Vector3.UnitY * (v.Y * power * t - 4.9f * t * t - 0.05f); }
            }
            for (int k = 0; k < Columns; k++)
                for (int j = 0; j < Rows; j++)
                {
                    var n = Vector3.Cross(net[Math.Min(k + 1, Columns - 1) * Rows + j] - net[Math.Max(k - 1, 0) * Rows + j], net[k * Rows + Math.Min(j + 1, Rows - 1)] - net[k * Rows + Math.Max(j - 1, 0)]);
                    float l = n.Length(); across[k * Rows + j] = l > 1e-6f ? n / l : Vector3.UnitY;
                }
            float round = (c.Radius + c.Out * c.Age * 0.6f) * c.Span / (Columns - 1), strength = c.Strength * MathF.Min(1, (1 - age) * 3.5f) * MathF.Min(1, c.Age * 14);
            for (int k = 0; k + 1 < Columns; k++)
                for (int j = 0; j + 1 < Rows; j++)
                {
                    for (int q = 0; q < 4; q++)
                    {
                        int kk = k + (q == 1 || q == 2 ? 1 : 0), jj = j + (q > 1 ? 1 : 0); float end = MathF.Min(kk, Columns - 1 - kk) / (Columns - 1f) * 2;
                        into.Corner(q, net[kk * Rows + jj], across[kk * Rows + jj], kk * round, left[jj] * c.Up, c.Seed, new Vector4(age, jj / (Rows - 1f), end, strength), (float)ParticleLook.Sheet);
                    }
                }
        }

        /// <summary>Writes the quads: patches on the ground, sheets of water, then the particles, far ones first.</summary>
        public void Build(Quads into, Vector3 eye)
        {
            into.Clear(); Shade.Build(into); for (int i = 0; i < curtainCount; i++) Hang(into, curtains[i]);
            for (int i = 0; i < count; i++) { distance[i] = -Vector3.DistanceSquared(all[i].At, eye); order[i] = i; }
            Array.Sort(distance, order, 0, count);
            for (int k = 0; k < count; k++)
            {
                ref var p = ref all[order[k]]; if (p.Age < 0) continue; float t = p.Age / p.Life; var c = p.Color;
                c.W *= p.Look == ParticleLook.Puff || p.Look == ParticleLook.Smoke ? MathF.Min(1, t * 9) * (1 - t) * (2 - (1 - t)) : p.Look == ParticleLook.Chip || p.Look == ParticleLook.Bubble ? MathF.Min(1, (1 - t) * 5) * MathF.Min(1, p.Age * 12) : 1 - t * t;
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
