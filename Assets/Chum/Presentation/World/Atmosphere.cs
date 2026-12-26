using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// Light scattered by a clear, humid tropical sky, after Hillaire, "A Scalable and Production Ready Sky and Atmosphere
    /// Rendering Technique" (2020), small enough to run on the CPU a few rows a frame. Everything that needs to agree with
    /// the sky (haze, ambient light, sunlight colour, clouds, reflections) reads the same table.
    /// Distances in kilometres. Radiance is per unit of light arriving at the top of the atmosphere.
    /// </summary>
    public sealed class Atmosphere
    {
        public const int Width = 64, Height = 48;
        const int TransW = 128, TransH = 32, MultiW = 32, MultiH = 8;
        const double Ground = 6360, Top = 6460;
        const float RayleighHeight = 8f, MieHeight = 1.2f, MieScatter = 9e-3f, MieExtinct = 10e-3f, MieG = 0.78f;
        static readonly Vector3 rayleigh = new Vector3(5.802e-3f, 13.558e-3f, 33.1e-3f), ozone = new Vector3(0.650e-3f, 1.881e-3f, 0.085e-3f) * 1.25f;

        /// <summary>
        /// Sky radiance. Column u: angle from the light's bearing, pi * u * u. Row v: angle above the horizon, 90 degrees * v * v.
        /// The squares put the detail where the sky changes fastest: around the light and along the horizon.
        /// </summary>
        public readonly Vector3[] Radiance = new Vector3[Width * Height];

        /// <summary>Work out rows [first, last) for a light this high above the horizon (radians).</summary>
        public void Compute(float lightElevation, int first = 0, int last = Height)
        {
            float ls = MathF.Sin(lightElevation), lc = MathF.Cos(lightElevation);
            for (int y = first; y < last; y++)
            {
                float v = y / (float)(Height - 1), elevation = v * v * (MathF.PI / 2), vs = MathF.Sin(elevation), vc = MathF.Cos(elevation);
                for (int x = 0; x < Width; x++)
                {
                    float u = x / (float)(Width - 1);
                    Radiance[y * Width + x] = March(vs, vs * ls + vc * lc * MathF.Cos(MathF.PI * u * u), ls);
                }
            }
        }

        static Vector3 March(float viewSin, float viewLight, float lightSin)
        {
            const int steps = 28; const double r0 = Ground + 0.02;
            double far = Exit(r0, viewSin);
            float phaseR = 3 / (16 * MathF.PI) * (1 + viewLight * viewLight);
            const float g = MieG, g2 = g * g;
            float phaseM = 3 / (8 * MathF.PI) * ((1 - g2) * (1 + viewLight * viewLight)) / ((2 + g2) * MathF.Pow(1 + g2 - 2 * g * viewLight, 1.5f));
            Vector3 light = default, through = Vector3.One;
            double before = 0;
            for (int i = 0; i < steps; i++)
            {
                double e = (i + 1) / (double)steps, to = far * e * e, t = (before + to) / 2, dt = to - before; before = to;
                double r = Math.Sqrt(r0 * r0 + t * t + 2 * r0 * t * viewSin);
                float h = (float)(r - Ground), ls = (float)((r0 * lightSin + t * viewLight) / r);
                Medium(h, out var sr, out float sm, out var ext);
                var sun = Transmittance(h, ls);
                var s = (sr * phaseR + new Vector3(sm * phaseM)) * sun + (sr + new Vector3(sm)) * Multiple(h, ls);
                var step = Exp(ext * -(float)dt);
                light += through * (s - s * step) / ext;
                through *= step;
            }
            return light;
        }

        // ------------------------------------------------------------------ the air

        static void Medium(float h, out Vector3 scatterR, out float scatterM, out Vector3 extinction)
        {
            h = MathF.Max(h, 0);
            scatterR = rayleigh * MathF.Exp(-h / RayleighHeight);
            float m = MathF.Exp(-h / MieHeight);
            scatterM = MieScatter * m;
            extinction = scatterR + new Vector3(MieExtinct * m) + ozone * MathF.Max(0, 1 - MathF.Abs(h - 25) / 15);
        }

        static Vector3 Exp(Vector3 v) => new Vector3(MathF.Exp(v.X), MathF.Exp(v.Y), MathF.Exp(v.Z));
        static double Exit(double r, double sin) => -r * sin + Math.Sqrt(r * r * (sin * sin - 1) + Top * Top);

        static Vector3 Through(double r, double sin, int steps)
        {
            double far = Exit(r, sin), dt = far / steps; var depth = Vector3.Zero;
            for (int i = 0; i < steps; i++)
            {
                double t = (i + 0.5) * dt;
                Medium((float)(Math.Sqrt(r * r + t * t + 2 * r * t * sin) - Ground), out _, out _, out var e);
                depth += e * (float)dt;
            }
            return Exp(-depth);
        }

        // Filled in once, by the type initialiser, so any thread may read them.
        static readonly Vector3[] trans = Precompute(), multi = PrecomputeMultiple();

        static Vector3[] Precompute()
        {
            var t = new Vector3[TransW * TransH];
            for (int y = 0; y < TransH; y++)
                for (int x = 0; x < TransW; x++)
                {
                    double v = y / (TransH - 1.0), h = v * v * (Top - Ground), sin = -0.2 + 1.2 * x / (TransW - 1.0), r = Ground + h;
                    // Behind the planet: fade over the half degree the sun is wide instead of switching off.
                    double horizon = -Math.Sqrt(Math.Max(0, 1 - Ground / r * (Ground / r)));
                    double seen = Math.Clamp((sin - horizon) / 0.0093 + 0.5, 0, 1);
                    t[y * TransW + x] = seen <= 0 ? Vector3.Zero : Through(r, Math.Max(sin, horizon + 1e-4), 48) * (float)seen;
                }
            return t;
        }

        /// <summary>Share of the light that makes it down to height h from an angle above the horizon with this sine.</summary>
        public static Vector3 Transmittance(float h, float sin)
        {
            float x = Math.Clamp((sin + 0.2f) / 1.2f, 0, 1) * (TransW - 1), y = MathF.Sqrt(Math.Clamp(h / (float)(Top - Ground), 0, 1)) * (TransH - 1);
            if (sin < -0.2f) return Vector3.Zero;
            return Bilinear(trans, TransW, TransH, x, y);
        }

        static Vector3 Multiple(float h, float sin)
        {
            float x = Math.Clamp((sin + 0.35f) / 1.35f, 0, 1) * (MultiW - 1), y = MathF.Sqrt(Math.Clamp(h / 60, 0, 1)) * (MultiH - 1);
            return Bilinear(multi, MultiW, MultiH, x, y);
        }

        static Vector3 Bilinear(Vector3[] t, int w, int h, float x, float y)
        {
            int xi = Math.Min((int)x, w - 2), yi = Math.Min((int)y, h - 2), i = yi * w + xi; float fx = x - xi, fy = y - yi;
            return Vector3.Lerp(Vector3.Lerp(t[i], t[i + 1], fx), Vector3.Lerp(t[i + w], t[i + w + 1], fx), fy);
        }

        /// <summary>Light that has bounced twice or more, treated as coming evenly from everywhere.</summary>
        static Vector3[] PrecomputeMultiple()
        {
            var o = new Vector3[MultiW * MultiH];
            const int around = 8, up = 8, steps = 14; const float uniform = 1 / (4 * MathF.PI);
            for (int y = 0; y < MultiH; y++)
                for (int x = 0; x < MultiW; x++)
                {
                    float v = y / (MultiH - 1f), h0 = v * v * 60, ls = -0.35f + 1.35f * x / (MultiW - 1f), lc = MathF.Sqrt(MathF.Max(0, 1 - ls * ls));
                    double r0 = Ground + Math.Max(h0, 0.01);
                    Vector3 second = default, share = default;
                    for (int j = 0; j < up; j++)
                        for (int i = 0; i < around; i++)
                        {
                            float vs = -1 + (j + 0.5f) * 2 / up, vc = MathF.Sqrt(1 - vs * vs), vl = vs * ls + vc * lc * MathF.Cos((i + 0.5f) * 2 * MathF.PI / around);
                            double inside = r0 * r0 * (vs * vs - 1) + Ground * Ground; bool hits = vs < 0 && inside > 0;
                            double far = hits ? -r0 * vs - Math.Sqrt(inside) : Exit(r0, vs), dt = far / steps;
                            Vector3 through = Vector3.One, l = default, f = default;
                            for (int k = 0; k < steps; k++)
                            {
                                double t = (k + 0.5) * dt, r = Math.Sqrt(r0 * r0 + t * t + 2 * r0 * t * vs); float h = (float)(r - Ground);
                                Medium(h, out var sr, out float sm, out var ext);
                                var s = sr + new Vector3(sm); var step = Exp(ext * -(float)dt); var part = through * (s - s * step) / ext;
                                l += part * Transmittance(h, (float)((r0 * ls + t * vl) / r)) * uniform; f += part; through *= step;
                            }
                            if (hits) { float gs = (float)((r0 * ls + far * vl) / Ground); l += through * Transmittance(0, gs) * (MathF.Max(0, gs) * 0.09f / MathF.PI); }
                            second += l; share += f;
                        }
                    second /= around * up; share /= around * up;
                    o[y * MultiW + x] = second / (Vector3.One - Vector3.Min(share, new Vector3(0.95f)));
                }
            return o;
        }

        /// <summary>Read the finished table back, for ambient light and haze.</summary>
        public Vector3 Sample(float fromLight, float elevation)
        {
            float x = MathF.Sqrt(Math.Clamp(fromLight / MathF.PI, 0, 1)) * (Width - 1), y = MathF.Sqrt(Math.Clamp(elevation / (MathF.PI / 2), 0, 1)) * (Height - 1);
            return Bilinear(Radiance, Width, Height, x, y);
        }
    }
}
