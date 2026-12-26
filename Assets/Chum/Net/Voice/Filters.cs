using System;

namespace Chum.Net
{
    /// <summary>A two-pole filter that stays calm while its cutoff is being moved (Simper's state variable filter). Low and Band come out together.</summary>
    struct Svf
    {
        float a1, a2, a3, k, s1, s2;
        public float Band;

        public void Set(float hz, float q, float sampleRate)
        {
            float g = MathF.Tan(MathF.PI * Math.Clamp(hz, 10, sampleRate * 0.45f) / sampleRate);
            k = 1 / q; a1 = 1 / (1 + g * (g + k)); a2 = g * a1; a3 = g * a2;
        }

        public float Low(float x)
        {
            float v3 = x - s2, v1 = a1 * s1 + a2 * v3, v2 = s2 + a2 * s1 + a3 * v3;
            s1 = 2 * v1 - s1; s2 = 2 * v2 - s2;
            Band = v1 * k;
            return v2;
        }

        public float High(float x) { float low = Low(x); return x - Band - low; }
    }

    /// <summary>One pole: 6 dB per octave.</summary>
    struct OnePole
    {
        float a, s;
        public void Set(float hz, float sampleRate) => a = 1 - MathF.Exp(-2 * MathF.PI * Math.Min(hz, sampleRate * 0.49f) / sampleRate);
        public float Low(float x) => s += (x - s) * a;
    }

    /// <summary>Small and quick random numbers for the audio thread.</summary>
    struct Dice
    {
        uint s;
        public Dice(uint seed) { s = seed * 2654435761u | 1; }
        public float Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFF) / 16777216f; }
        public float Between(float a, float b) => a + (b - a) * Next();
    }

    static class Loud
    {
        public static float Db(float db) => MathF.Pow(10, db / 20);
        public static float ToDb(float x) => 20 * MathF.Log10(Math.Max(x, 1e-6f));
        /// <summary>Leaves everything below 0.7 alone and bends the rest so that it never reaches 1.</summary>
        public static float Limit(float x)
        {
            float a = Math.Abs(x);
            if (a <= 0.7f) return x;
            a = 0.7f + 0.3f * MathF.Tanh((a - 0.7f) / 0.3f);
            return x < 0 ? -a : a;
        }
    }
}
