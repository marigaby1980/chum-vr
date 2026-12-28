using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// Blood under water. A wound pours out strands: dark cords that the jet carries off, that a slow turbulence curls and widens, and
    /// that thin out until nothing is left. A few dense billows sit where they begin. Drawn by Chum/Ink as strips, so a strand
    /// covers only the pixels it is seen on.
    /// </summary>
    public sealed class BloodInk
    {
        public delegate bool Finder(int id, out Vector3 at);

        const int Points = 14;
        struct Strand { public Vector3 Source, Drift, Jet; public float Age, Feed, Life, Width, Gap, Since, Seed, Strength; public int Count, Owner, Born; }
        struct Bead { public Vector3 At, V; public float Age, Along; }
        struct Billow { public Vector3 At, V; public float Age, Life, Size, Ink, Seed; }

        readonly Strand[] strands; readonly Bead[] beads; readonly Billow[] billows; readonly Finder find; readonly int smooth;
        int strandCount, billowCount; uint seed = 0x51ED270B; float clock;

        /// <summary>find: where the piece with this id is now, for strands that trail behind something.</summary>
        public BloodInk(bool rich, Finder find) { int n = rich ? 80 : 28; strands = new Strand[n]; beads = new Bead[n * Points]; billows = new Billow[rich ? 40 : 14]; smooth = rich ? 2 : 1; this.find = find; }

        public static int QuadsNeeded(bool rich) => rich ? 80 * (Points - 1) * 2 + 40 : 28 * (Points - 1) + 14;
        public int StrandCount => strandCount;
        public void Clear() => strandCount = billowCount = 0;

        float R() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed & 0xFFFFFF) / 16777216f; }
        Vector3 Ball() { float z = 2 * R() - 1, a = 6.2832f * R(), s = MathF.Sqrt(1 - z * z); return new Vector3(s * MathF.Cos(a), z, s * MathF.Sin(a)); }

        /// <summary>One strand. feed: seconds it keeps pouring; owner: the piece it hangs on, 0 = a place in the water.</summary>
        public void Pour(Vector3 at, Vector3 jet, float width, float feed, float life, float strength = 1, int owner = 0)
        {
            int i = strandCount;
            if (i < strands.Length) strandCount++;
            else { float old = -1; for (int k = 0; k < strandCount; k++) { float a = strands[k].Age / (strands[k].Feed + strands[k].Life); if (a > old) { old = a; i = k; } } }
            strands[i] = new Strand { Source = at, Jet = jet, Feed = feed, Life = life, Width = width, Gap = MathF.Max(0.05f, feed / (Points - 2)) * (0.8f + 0.4f * R()), Seed = R(), Strength = strength, Owner = owner };
        }

        /// <summary>A wound opening: strands fanned out round a direction, and billows that hide where they start. fog: how much those hide, 0 for none.</summary>
        public void Burst(Vector3 at, Vector3 dir, float spread, int count, float speed, float width, float feed, float life, float fog = 0.95f)
        {
            for (int i = 0; i < count; i++) Pour(at + Ball() * (width * 1.5f), (dir + Ball() * spread) * (speed * (0.25f + 0.75f * R())), width * (0.45f + 0.9f * R()), feed * (0.5f + R()), life * (0.7f + 0.6f * R()));
            if (fog > 0) for (int i = 0; i < 1 + count / 4; i++) Puff(at + Ball() * (width * 3.5f), (dir * 0.35f + Ball() * 0.45f) * speed, width * (4 + 5 * R()), life * 0.8f, fog);
        }

        public void Puff(Vector3 at, Vector3 v, float size, float life, float ink)
        {
            int i = billowCount;
            if (i < billows.Length) billowCount++;
            else { float old = -1; for (int k = 0; k < billowCount; k++) if (billows[k].Age / billows[k].Life > old) { old = billows[k].Age / billows[k].Life; i = k; } }
            billows[i] = new Billow { At = at, V = v, Size = size, Life = life, Ink = ink, Seed = R() };
        }

        /// <summary>A flow that swirls but neither gathers nor thins the water (two ABC flows), so strands curl instead of bunching up.</summary>
        static Vector3 Swirl(Vector3 p, float t)
        {
            var a = p * 6.1f; float u = t * 0.43f;
            var f = new Vector3(MathF.Sin(a.Z + u) + MathF.Cos(a.Y * 1.13f - u), MathF.Sin(a.X * 0.91f + 1.7f * u) + MathF.Cos(a.Z + 2.1f), MathF.Sin(a.Y + 4.2f) + MathF.Cos(a.X * 1.07f + u)) * 0.26f;
            a = p * 15.7f; u = t * 0.9f;
            return f + new Vector3(MathF.Sin(a.Z - u) + MathF.Cos(a.Y + 1.1f), MathF.Sin(a.X + u) + MathF.Cos(a.Z * 1.21f), MathF.Sin(a.Y * 0.87f + 0.6f) + MathF.Cos(a.X - u)) * 0.12f;
        }

        /// <summary>The jet swings to and fro like a loose hose, so that no strand is straight.</summary>
        static Vector3 Wander(in Strand k)
        {
            var side = Vector3.Cross(k.Jet, MathF.Abs(k.Jet.Y) > MathF.Abs(k.Jet.X) ? Vector3.UnitX : Vector3.UnitY); var up = k.Jet.LengthSquared() > 1e-6f ? Vector3.Cross(side, Vector3.Normalize(k.Jet)) : side;
            return k.Jet + side * (0.75f * MathF.Sin(k.Age * 5.5f + k.Seed * 40)) + up * (0.75f * MathF.Cos(k.Age * 4.1f + k.Seed * 70));
        }

        public void Step(IGoreWorld world, float dt)
        {
            clock = (clock + dt) % 1000; float slow = MathF.Exp(-2.4f * dt);
            for (int s = strandCount - 1; s >= 0; s--)
            {
                ref var k = ref strands[s]; k.Age += dt; int first = s * Points;
                if (k.Age > k.Feed + k.Life) { int last = --strandCount; if (last != s) { strands[s] = strands[last]; Array.Copy(beads, last * Points, beads, first, Points); } continue; }
                if (k.Age < k.Feed)
                {
                    if (k.Owner != 0) { if (find(k.Owner, out var at)) k.Source = at; else k.Feed = k.Age; }
                    k.Since += dt;
                    if (k.Count == 0 || k.Since >= k.Gap)
                    {
                        k.Since = 0; Array.Copy(beads, first, beads, first + 1, Points - 1); k.Count = Math.Min(Points, k.Count + 1); k.Born++;
                        beads[first] = new Bead { At = k.Source, V = Wander(k) * (0.92f + 0.16f * R()), Along = k.Born };
                    }
                    beads[first].At = k.Source; beads[first].Age = 0;
                }
                // Blood in water holds together: a kink straightens out into a curl.
                float ease = MathF.Min(0.45f, 5 * dt);
                for (int i = first + 1; i + 1 < first + k.Count; i++) beads[i].At += ((beads[i - 1].At + beads[i + 1].At) * 0.5f - beads[i].At) * ease;
                for (int i = first + (k.Age < k.Feed ? 1 : 0); i < first + k.Count; i++)
                {
                    ref var b = ref beads[i]; b.Age += dt; b.V *= slow; b.At += (b.V + Swirl(b.At, clock) * MathF.Min(1, 0.25f + b.Age * 1.2f)) * dt;
                    float top = world.WaterHeight(b.At.X, b.At.Z) - 0.06f; if (b.At.Y > top) { b.At.Y = top; b.V.Y = 0; }
                }
            }
            for (int i = billowCount - 1; i >= 0; i--)
            {
                ref var b = ref billows[i]; b.Age += dt; if (b.Age > b.Life) { billows[i] = billows[--billowCount]; continue; }
                b.V *= slow; b.At += (b.V + Swirl(b.At, clock) * 0.7f) * dt; b.Size += b.Size * 0.55f * dt / (1 + b.Age);
                float top = world.WaterHeight(b.At.X, b.At.Z) - b.Size * 0.3f; if (b.At.Y > top) b.At.Y = top;
            }
        }

        static Vector3 Curve(in Vector3 a, in Vector3 b, in Vector3 c, in Vector3 d, float t) => 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (3 * b - a - 3 * c + d) * (t * t * t));

        /// <summary>Adds the billows and strands to a mesh for Chum/Ink, billows first.</summary>
        public void Build(Quads into)
        {
            for (int i = 0; i < billowCount; i++)
            {
                ref var b = ref billows[i]; float t = b.Age / b.Life;
                into.Add(b.At, new Vector4(1 - t, 0, 0, b.Ink * MathF.Min(1, b.Age * 8) * (1 - t) * (1 - t)), b.Size, b.Seed * 6.28f, Vector3.Zero, (float)ParticleLook.Ink);
            }
            for (int s = 0; s < strandCount; s++)
            {
                ref var k = ref strands[s]; int first = s * Points, n = k.Count; if (n < 2) continue; float end = MathF.Min(1, (k.Feed + k.Life - k.Age) * 0.8f); if (k.Age > k.Feed) { float gone = (k.Age - k.Feed) / k.Life; end *= (1 - gone) * (1 - gone); }     // cut off from its wound it melts, it does not drift about as a spindle
                Vector3 p0 = default, t0 = default; Vector4 c0 = default; float w0 = 0, y0 = 0; bool any = false; int steps = (n - 1) * smooth;
                for (int j = 0; j <= steps; j++)
                {
                    int i = Math.Min(j / smooth, n - 2); float u = j / (float)smooth - i; ref var a = ref beads[first + i]; ref var b = ref beads[first + i + 1];
                    ref var before = ref beads[first + Math.Max(i - 1, 0)]; ref var after = ref beads[first + Math.Min(i + 2, n - 1)];
                    var p = Curve(before.At, a.At, b.At, after.At, u); var ahead = Vector3.Lerp(b.At - before.At, after.At - a.At, u); float l = ahead.Length(); var t = l > 1e-5f ? ahead / l : Vector3.UnitY;
                    float age = a.Age + (b.Age - a.Age) * u, y = a.Along + (b.Along - a.Along) * u, thin = age / (0.7f + age), tail = MathF.Min(1, (steps - j) / (7f * smooth)), head = k.Owner != 0 || k.Age > k.Feed ? MathF.Min(1, j / (3f * smooth)) : 1;
                    float w = k.Width * (0.40f + 2.3f * age) * (0.35f + 0.65f * tail) * (0.3f + 0.7f * head); var c = new Vector4(1 - thin, 0, 0, k.Strength * end * tail * (0.4f + 0.6f * tail) * (0.15f + 0.85f * head) * (1 - 0.78f * thin));
                    if (any) into.Strip(p0, t0, w0, y0, c0, p, t, w, y, c, k.Seed, (float)ParticleLook.Ribbon);
                    p0 = p; t0 = t; w0 = w; y0 = y; c0 = c; any = true;
                }
            }
        }
    }
}
