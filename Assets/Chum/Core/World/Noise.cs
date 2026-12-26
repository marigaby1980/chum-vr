using System;
using System.Runtime.CompilerServices;

namespace Chum.Core
{
    /// <summary>
    /// Hashing and noise that give the same answer on .NET, Mono and IL2CPP. Everything is computed in double: where one
    /// compiler fuses a multiply-add and another does not, results differ by about 1e-15, far too little to flip any
    /// placement decision, whereas floats would eventually leave two players with different trees.
    /// </summary>
    public static class Noise
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Hash(int x, int y, uint seed)
        {
            unchecked
            {
                uint h = seed ^ ((uint)x * 0x9E3779B1u) ^ ((uint)y * 0x85EBCA77u);
                h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
                return h;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Hash01(int x, int y, uint seed) => Hash(x, y, seed) * (1.0 / 4294967296.0);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static int Floor(double v) { int i = (int)v; return v < i ? i - 1 : i; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static double Corner(int x, int y, uint seed, double dx, double dy)
        {
            uint h = Hash(x, y, seed);
            return ((int)(h & 0xFFFF) - 32768) * (1 / 32768.0) * dx + ((int)(h >> 16) - 32768) * (1 / 32768.0) * dy;
        }

        /// <summary>Gradient noise, roughly -1..1 with a standard deviation near 0.3, twice differentiable.</summary>
        public static double Gradient(double x, double y, uint seed)
        {
            int xi = Floor(x), yi = Floor(y);
            double fx = x - xi, fy = y - yi;
            double u = fx * fx * fx * (fx * (fx * 6 - 15) + 10), v = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
            double a = Corner(xi, yi, seed, fx, fy), b = Corner(xi + 1, yi, seed, fx - 1, fy);
            double c = Corner(xi, yi + 1, seed, fx, fy - 1), d = Corner(xi + 1, yi + 1, seed, fx - 1, fy - 1);
            double top = a + (b - a) * u, bottom = c + (d - c) * u;
            return (top + (bottom - top) * v) * 1.35;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Smooth(double t) => t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Ramp(double from, double to, double v) => Smooth((v - from) / (to - from));

        /// <summary>Maximum of two surfaces with a rounded seam k metres wide.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double SmoothMax(double a, double b, double k)
        {
            double h = k - Math.Abs(a - b);
            return (a > b ? a : b) + (h > 0 ? h * h / (4 * k) : 0);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double SmoothMin(double a, double b, double k) => -SmoothMax(-a, -b, k);
    }

    /// <summary>Small, fast, saveable random numbers (PCG). The whole simulation draws from one of these.</summary>
    public struct Rng
    {
        public ulong State;

        public Rng(ulong seed) { State = unchecked(seed * 6364136223846793005UL + 1442695040888963407UL); Next(); Next(); }

        public uint Next()
        {
            ulong old = State;
            State = unchecked(old * 6364136223846793005UL + 1442695040888963407UL);
            uint x = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (x >> rot) | (x << ((-rot) & 31));
        }

        public double Next01d() => Next() * (1.0 / 4294967296.0);
        /// <summary>0 inclusive to 1 exclusive.</summary>
        public float Next01() => (Next() >> 8) * (1f / 16777216f);
        public float Range(float min, float max) => min + (max - min) * Next01();
        /// <summary>min inclusive, max exclusive.</summary>
        public int Range(int min, int max) => max <= min ? min : min + (int)(Next() % (uint)(max - min));
        public bool Chance(float p) => Next01() < p;
    }
}
