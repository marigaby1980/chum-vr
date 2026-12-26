using System;
using System.Numerics;
using System.Threading.Tasks;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// The whole map seen from above, for shaders: ground height and distance to the waterline (the sea needs both for depth,
    /// colour, foam and wave damping), what the ground is made of, and its average colour (so the sea knows what lies under it
    /// without looking). Baked once at start-up from WorldGen on all cores.
    /// </summary>
    public sealed class WorldMap
    {
        public const int Size = 1024, GroundSize = 512;
        public const float Extent = 416f;                    // metres from the centre to each edge; beyond is deep water
        public const float Texel = 2 * Extent / Size, GroundTexel = 2 * Extent / GroundSize;

        /// <summary>x = height in metres, y = signed distance to the waterline (positive inland), row 0 in the south.</summary>
        public readonly Vector2[] Height = new Vector2[Size * Size];
        /// <summary>One SurfaceKind per ground texel.</summary>
        public readonly byte[] Kind = new byte[GroundSize * GroundSize];
        /// <summary>sRGB colour of the ground, alpha = how much of it is reef.</summary>
        public readonly byte[] Ground = new byte[GroundSize * GroundSize * 4];

        static readonly object gate = new object();
        static WorldMap shared;

        /// <summary>Baked on first use; every caller gets the same one.</summary>
        public static WorldMap Shared { get { lock (gate) return shared ??= new WorldMap(); } }

        WorldMap()
        {
            Parallel.For(0, Size, z =>
            {
                float wz = (z + 0.5f) * Texel - Extent;
                for (int x = 0; x < Size; x++) Height[z * Size + x].X = WorldGen.Height((x + 0.5f) * Texel - Extent, wz);
            });
            ShoreDistance();
            Parallel.For(0, GroundSize, z =>
            {
                float wz = (z + 0.5f) * GroundTexel - Extent;
                for (int x = 0; x < GroundSize; x++) Kind[z * GroundSize + x] = (byte)WorldGen.Surface((x + 0.5f) * GroundTexel - Extent, wz);
            });
            Colours();
        }

        /// <summary>Exact distance transform (Felzenszwalb and Huttenlocher) from the texels nearest the waterline, then refined with the slope there.</summary>
        void ShoreDistance()
        {
            var land = Squared(true); var sea = Squared(false);
            Parallel.For(0, Size, z =>
            {
                for (int x = 0; x < Size; x++)
                {
                    int i = z * Size + x;
                    float h = Height[i].X;
                    float d = h > 0 ? MathF.Sqrt(sea[i]) - 0.5f : 0.5f - MathF.Sqrt(land[i]);
                    d *= Texel;
                    if (MathF.Abs(d) < 3 && x > 0 && z > 0 && x < Size - 1 && z < Size - 1)
                    {
                        float gx = (Height[i + 1].X - Height[i - 1].X) / (2 * Texel), gz = (Height[i + Size].X - Height[i - Size].X) / (2 * Texel);
                        float fine = h / MathF.Max(0.04f, MathF.Sqrt(gx * gx + gz * gz));
                        d = Math.Clamp(fine, d - 1.2f, d + 1.2f);
                    }
                    Height[i].Y = Math.Clamp(d, -60, 60);
                }
            });
        }

        /// <summary>Squared distance, in texels, to the nearest texel that is land (or sea).</summary>
        float[] Squared(bool land)
        {
            var g = new float[Size * Size];
            Parallel.For(0, Size, () => new Scratch(), (z, _, s) =>
            {
                for (int x = 0; x < Size; x++) s.F[x] = Height[z * Size + x].X > 0 == land ? 0 : 1e9f;
                s.Run();
                Array.Copy(s.D, 0, g, z * Size, Size);
                return s;
            }, s => { });
            Parallel.For(0, Size, () => new Scratch(), (x, _, s) =>
            {
                for (int z = 0; z < Size; z++) s.F[z] = g[z * Size + x];
                s.Run();
                for (int z = 0; z < Size; z++) g[z * Size + x] = s.D[z];
                return s;
            }, s => { });
            return g;
        }

        sealed class Scratch
        {
            public readonly float[] F = new float[Size], D = new float[Size];
            readonly int[] v = new int[Size]; readonly float[] edge = new float[Size + 1];

            public void Run()
            {
                int k = 0; v[0] = 0; edge[0] = float.MinValue; edge[1] = float.MaxValue;
                for (int q = 1; q < Size; q++)
                {
                    float s = Cross(q, v[k]);
                    while (s <= edge[k]) { k--; s = Cross(q, v[k]); }
                    v[++k] = q; edge[k] = s; edge[k + 1] = float.MaxValue;
                }
                k = 0;
                for (int q = 0; q < Size; q++) { while (edge[k + 1] < q) k++; float dx = q - v[k]; D[q] = dx * dx + F[v[k]]; }
            }

            float Cross(int q, int p) => (float)(((double)F[q] + (double)q * q - (F[p] + (double)p * p)) / (2.0 * (q - p)));
        }

        // Average look of each terrain set as the sea would see it, sRGB. Same order as SurfaceKind up to DeepSilt.
        static readonly byte[] tones =
        {
            233, 211, 161,   214, 192, 146,   110, 132, 62,   92, 72, 48,   125, 119, 108,   40, 39, 48,   134, 128, 96,   120, 116, 98,
        };

        void Colours()
        {
            Parallel.For(0, GroundSize, z =>
            {
                for (int x = 0; x < GroundSize; x++)
                {
                    // A small tent filter, because the kinds are hard-edged and the sea shows this at a grazing angle.
                    float r = 0, g = 0, b = 0, reef = 0, sum = 0;
                    for (int dz = -2; dz <= 2; dz++)
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int xx = Math.Clamp(x + dx, 0, GroundSize - 1), zz = Math.Clamp(z + dz, 0, GroundSize - 1);
                            float w = (3 - Math.Abs(dx)) * (3 - Math.Abs(dz));
                            int k = Math.Min((int)Kind[zz * GroundSize + xx], 7);
                            r += w * tones[k * 3]; g += w * tones[k * 3 + 1]; b += w * tones[k * 3 + 2]; sum += w;
                            if (k == (int)SurfaceKind.Reef) reef += w;
                        }
                    int o = (z * GroundSize + x) * 4;
                    Ground[o] = (byte)(r / sum); Ground[o + 1] = (byte)(g / sum); Ground[o + 2] = (byte)(b / sum); Ground[o + 3] = (byte)(255 * reef / sum);
                }
            });
        }

        /// <summary>Share of each terrain layer around a point: x grass, y jungle soil, z rock, w reef; the rest is sand. dark = obsidian.</summary>
        public Vector4 Layers(float x, float z, out float dark, out float wet)
        {
            // Bilinear over a 4 x 4 cubic B-spline footprint: about 3 m of blend, which the shader then sharpens with the textures' own height.
            float gx = (x + Extent) / GroundTexel - 0.5f, gz = (z + Extent) / GroundTexel - 0.5f;
            int xi = (int)MathF.Floor(gx), zi = (int)MathF.Floor(gz);
            float tx = gx - xi, tz = gz - zi;
            Spline(tx, out float a0, out float a1, out float a2, out float a3);
            Spline(tz, out float b0, out float b1, out float b2, out float b3);
            var sum = Vector4.Zero; dark = 0; wet = 0;
            for (int j = 0; j < 4; j++)
            {
                float wz = j == 0 ? b0 : j == 1 ? b1 : j == 2 ? b2 : b3;
                int zz = Math.Clamp(zi - 1 + j, 0, GroundSize - 1) * GroundSize;
                for (int i = 0; i < 4; i++)
                {
                    float w = wz * (i == 0 ? a0 : i == 1 ? a1 : i == 2 ? a2 : a3);
                    switch ((SurfaceKind)Kind[zz + Math.Clamp(xi - 1 + i, 0, GroundSize - 1)])
                    {
                        case SurfaceKind.Grass: sum.X += w; break;
                        case SurfaceKind.JungleSoil: sum.Y += w; break;
                        case SurfaceKind.Rock: sum.Z += w; break;
                        case SurfaceKind.Obsidian: sum.Z += w; dark += w; break;
                        case SurfaceKind.Reef: sum.W += w; break;
                        case SurfaceKind.WetSand: wet += w; break;
                    }
                }
            }
            return sum;
        }

        static void Spline(float t, out float w0, out float w1, out float w2, out float w3)
        {
            float t2 = t * t, t3 = t2 * t;
            w0 = (1 - 3 * t + 3 * t2 - t3) / 6; w1 = (4 - 6 * t2 + 3 * t3) / 6; w2 = (1 + 3 * t + 3 * t2 - 3 * t3) / 6; w3 = t3 / 6;
        }

        /// <summary>Bilinear height; quicker than WorldGen.Height and good enough for anything that is only looked at.</summary>
        public float HeightAt(float x, float z)
        {
            float gx = Math.Clamp((x + Extent) / Texel - 0.5f, 0, Size - 1.001f), gz = Math.Clamp((z + Extent) / Texel - 0.5f, 0, Size - 1.001f);
            int xi = (int)gx, zi = (int)gz, i = zi * Size + xi;
            float tx = gx - xi, tz = gz - zi;
            float a = Height[i].X + (Height[i + 1].X - Height[i].X) * tx, b = Height[i + Size].X + (Height[i + Size + 1].X - Height[i + Size].X) * tx;
            return a + (b - a) * tz;
        }
    }
}
