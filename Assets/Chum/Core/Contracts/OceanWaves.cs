using System;
using System.Numerics;

namespace Chum.Core
{
    /// <summary>
    /// The sea surface. Physics, AI and the ocean shader all evaluate this same sum of Gerstner waves, so what you see is
    /// what you float on. The shader gets each wave's phase from <see cref="PhaseAt"/> once per frame (computed in double,
    /// so it stays smooth after hours of play) and applies the formula in <see cref="Displace"/>.
    /// </summary>
    public static class OceanWaves
    {
        public struct Wave
        {
            public float DirX, DirZ;  // unit travel direction
            public float Amplitude;   // metres in calm weather
            public float K;           // 2*pi / wavelength
            public float Omega;       // deep-water dispersion: sqrt(g * K)
            public float Phase0;
        }

        public const int Count = 6;
        public const float CalmScale = 0.75f, StormScale = 2.5f;
        public const float CalmSteepness = 0.45f, StormSteepness = 0.8f; // below 1, so crests never fold over

        public static readonly Wave[] Waves =
        {
            Make(22f, 0.32f, 34f, 0.0f), Make(-27f, 0.20f, 21f, 1.7f), Make(55f, 0.12f, 13f, 4.1f),
            Make(-63f, 0.07f, 8.3f, 2.6f), Make(101f, 0.035f, 5.1f, 5.3f), Make(6f, 0.02f, 3.2f, 0.9f),
        };

        static Wave Make(float headingDeg, float amplitude, float length, float phase)
        {
            double h = headingDeg * Math.PI / 180, k = 2 * Math.PI / length;
            return new Wave { DirX = (float)Math.Sin(h), DirZ = (float)Math.Cos(h), Amplitude = amplitude, K = (float)k, Omega = (float)Math.Sqrt(9.81 * k), Phase0 = phase };
        }

        /// <summary>Phase of wave i at a server time, wrapped to 0..2pi.</summary>
        public static float PhaseAt(int i, double time)
        {
            double p = (Waves[i].Phase0 - Waves[i].Omega * time) % (2 * Math.PI);
            return (float)(p < 0 ? p + 2 * Math.PI : p);
        }

        public static float HeightScale(float storm01) => CalmScale + (StormScale - CalmScale) * storm01;
        public static float Steepness(float storm01) => CalmSteepness + (StormSteepness - CalmSteepness) * storm01;

        /// <summary>Waves die out over shallow ground. depth is metres of still water; 0 at the shoreline.</summary>
        public static float ShoreFactor(float depth)
        {
            float t = Math.Clamp((depth - 0.1f) / 6f, 0f, 1f);
            return 0.12f + 0.88f * t * t * (3 - 2 * t);
        }

        /// <summary>Where the surface particle that rests at (x, 0, z) is right now, as an offset from its rest position.</summary>
        public static Vector3 Displace(float x, float z, double time, float storm01, float shore)
        {
            float amp = HeightScale(storm01) * shore, steep = Steepness(storm01) * shore, ox = 0, oy = 0, oz = 0;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var w = ref Waves[i];
                float a = w.K * (w.DirX * x + w.DirZ * z) + PhaseAt(i, time);
                float c = MathF.Cos(a), h = steep / (w.K * Count);
                ox += w.DirX * h * c; oz += w.DirZ * h * c; oy += w.Amplitude * amp * MathF.Sin(a);
            }
            return new Vector3(ox, oy, oz);
        }

        /// <summary>Height of the water at a fixed world position (undoes the sideways drift of the crests).</summary>
        public static float Height(float x, float z, double time, float storm01)
        {
            float shore = ShoreFactor(-WorldGen.Height(x, z)), px = x, pz = z;
            Vector3 d = default;
            for (int it = 0; it < 3; it++) { d = Displace(px, pz, time, storm01, shore); px = x - d.X; pz = z - d.Z; }
            return d.Y;
        }

        public static Vector3 Normal(float x, float z, double time, float storm01)
        {
            const float e = 0.35f;
            float hx = Height(x + e, z, time, storm01) - Height(x - e, z, time, storm01);
            float hz = Height(x, z + e, time, storm01) - Height(x, z - e, time, storm01);
            return Vector3.Normalize(new Vector3(-hx, 2 * e, -hz));
        }
    }
}
