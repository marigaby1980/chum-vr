using System;
using System.Numerics;

namespace Chum.Core
{
    /// <summary>
    /// The one world everybody plays in. Pure functions of position plus fixed placement lists, so server, clients and
    /// tools all agree without sending terrain over the network. Heights live here, placements in WorldGen.Placement.cs.
    ///
    /// The island is authored, not rolled: a table of coastline profiles by compass bearing and a coarse grid of jungle
    /// floor heights, with the peak, crater, lagoon, stream and outer reefs cut in by hand. Noise only roughens it.
    /// Safe to call from several threads: nothing in here is ever written after start-up.
    /// </summary>
    public static partial class WorldGen
    {
        // ------------------------------------------------------------------ authored shape

        /// <summary>Coast profile every 15 degrees, counter-clockwise from east.</summary>
        static readonly double[] coast =
        {
            // radius rough slope bankH bankAt bankW inAt inOver shelf run ease drop beach
            85,  0.8, 0.10, 11.5, 0, 4.0,  3, 14, 10.0,  9, 0.0, 120, 0.0, //   0 E   cliffs
            90,  0.9, 0.10, 12.0, 0, 4.0,  3, 14, 10.0,  9, 0.0, 122, 0.0, //  15
            106, 1.0, 0.10, 11.5, 0, 4.5,  3, 14,  9.5, 10, 0.0, 132, 0.0, //  30 NE  headland
            98,  1.0, 0.12,  9.0, 0, 5.0,  3, 16,  8.0, 14, 0.0, 132, 0.0, //  45
            86,  1.0, 0.20,  6.0, 1, 7.0,  4, 18,  7.0, 18, 0.0, 134, 0.0, //  60
            100, 1.0, 0.25,  4.0, 2, 9.0,  5, 20,  7.0, 22, 0.0, 140, 0.0, //  75
            108, 1.0, 0.25,  3.5, 2, 9.0,  5, 20,  7.0, 24, 0.1, 146, 0.0, //  90 N   black rocks
            104, 1.0, 0.20,  3.0, 3, 10,   6, 22,  6.5, 28, 0.2, 142, 0.0, // 105
            70,  0.7, 0.12,  2.0, 8, 12,  10, 20,  5.5, 32, 0.4, 134, 0.8, // 120 NW  hidden cove
            64,  0.6, 0.10,  1.5, 10, 12, 12, 20,  5.0, 36, 0.5, 134, 1.2, // 135
            90,  0.8, 0.08,  1.0, 12, 14, 16, 28,  4.5, 44, 0.7, 144, 1.0, // 150
            100, 1.0, 0.03,  0.8, 22, 16, 22, 30,  4.0, 52, 1.0, 152, 1.0, // 165
            104, 1.0, 0.02,  0.8, 26, 16, 26, 32,  4.0, 56, 1.0, 156, 1.0, // 180 W   tidal flats
            108, 1.0, 0.02,  0.8, 26, 16, 26, 32,  4.0, 56, 1.0, 158, 1.0, // 195
            98,  0.9, 0.03,  0.9, 22, 14, 22, 30,  4.2, 50, 1.0, 152, 1.0, // 210
            100, 0.7, 0.06,  1.2, 18, 12, 20, 28,  4.5, 44, 0.8, 154, 1.0, // 225
            140, 0.6, 0.08,  1.3, 16, 12, 18, 24,  5.0, 36, 0.6, 172, 1.0, // 240 SW  spit
            104, 0.35,0.10,  1.2, 24, 10, 26, 24,  5.0, 40, 0.5, 170, 1.0, // 255
            93,  0.2, 0.105, 1.2, 24, 10, 26, 24,  5.0, 40, 0.5, 170, 1.0, // 270 S   camp beach
            100, 0.25,0.105, 1.2, 24, 10, 26, 24,  5.0, 40, 0.5, 172, 1.0, // 285
            144, 0.6, 0.09,  1.3, 16, 11, 18, 24,  5.5, 34, 0.4, 172, 1.0, // 300 SE  spit
            100, 0.7, 0.12,  2.5, 10, 10, 12, 22,  6.5, 28, 0.2, 152, 0.8, // 315
            84,  0.8, 0.12,  7.0, 2, 6.0,  5, 16,  8.5, 16, 0.0, 134, 0.0, // 330
            78,  0.8, 0.10, 10.5, 0, 4.0,  3, 14,  9.5, 10, 0.0, 120, 0.0, // 345
        };
        const int CoastFields = 13, CoastSteps = 24;

        /// <summary>Jungle floor before noise and terraces, every 20 m; rows run north (+100) to south (-100), columns west to east.</summary>
        static readonly double[] ground =
        {
            1, 2, 3, 4,    5,   6,   6,   6,  6,  6,  6,
            1, 2, 4, 6,    8,   9,   9,   9,  9,  9,  8,
            1, 2, 5, 8,   11,  13,  13,  12, 12, 12, 11,
            1, 2, 5, 8,   12,  14,  14,  13, 12, 12, 12,
            1, 2, 4, 7,   10,  12,  13,  12, 12, 13, 13,
            1, 2, 3, 5,    7,   9,  10,  10, 11, 13, 13,
            1, 2, 3, 4,    6,   7,   8,   8, 10, 12, 12,
            1, 2, 3, 4,    5,   5,   6,   6,  8, 10, 10,
            1, 2, 3, 3.5,  4,   4,   4,   5,  6,  7,  7,
            1, 2, 2, 2.5, 2.5, 2.5, 2.5,  3, 3.5, 4,  4,
            1, 1, 1, 1,    1,   1,   1,   1,  2,  2,  2,
        };
        const int GroundSize = 11;

        const double PeakX = 8, PeakZ = 48, RimHeight = 34, RimRadius = 10;

        /// <summary>Stream bed from the spring under the peak to the lagoon: x, z, bed height, half width.</summary>
        static readonly double[] stream =
        {
            -6, 24, 11.4, 1.5,   -16, 16, 10.4, 0.7,   -20, 4, 8.4, 0.7,   -11, -8, 7.0, 0.8,   -14, -22, 5.2, 0.8,   -26, -33, 4.0, 0.8,
            -30, -47, 2.9, 0.9,   -27, -60, 1.9, 0.9,   -34, -73, 1.1, 1.0,   -39, -86, 0.35, 1.1,   -36, -99, -0.5, 1.6,
        };

        /// <summary>The one deep way out of the lagoon.</summary>
        static readonly double[] channel = { 6, -106, -1.0, 3, 16, -118, -2.4, 4, 27, -135, -3.8, 5, 38, -162, -6.5, 8 };

        /// <summary>Fern hollows: x, z, radius, depth.</summary>
        static readonly double[] hollows = { -34, -14, 12, 2.8,   30, -30, 11, 2.4,   38, 10, 10, 2.2,   -36, 34, 11, 2.4,   4, -42, 9, 1.6 };

        /// <summary>Rock pedestals of the Stacks, relative to their centre: x, z, radius, top height, cosine and sine of their turn.</summary>
        static readonly double[] pedestals =
        {
            0, 0, 9, 2.4, 1, 0,   -17, 12, 6.8, 1.8, 0.94, 0.342,   14, 15, 6.4, 1.6, 0.985, 0.174,   19, -9, 7.2, 2.0, 0.966, 0.259,
            -10, -18, 6.2, 1.5, 0.906, 0.423,   -28, -6, 6.6, 2.2, 0.998, 0.070,   3, 32, 6.2, 1.7, 0.954, 0.30,
        };
        const int PedestalFields = 6;

        const double WreckX = 250, WreckZ = -130, BoneX = -170, BoneZ = -300, StacksX = -300, StacksZ = 190;
        const double OuterReach = 105; // each outer reef has blended back into the sea floor by here
        const double LagoonX = 3, LagoonZ = -60, LagoonR = 75;

        // ------------------------------------------------------------------ height

        /// <summary>What the ground is made of, worked out alongside its height. All 0..1 unless noted.</summary>
        struct Masks
        {
            public double Inland;   // metres from the shoreline, negative at sea
            public double Reef, Rock, Obsidian, Stream, Jungle, Cay, Beach;
        }

        /// <summary>Ground height in metres, sea floor included. Sea level is 0.</summary>
        public static float Height(float x, float z) => (float)Evaluate(x, z, out _);

        /// <summary>Metres of still water over the ground; negative on dry land.</summary>
        public static float Depth(float x, float z) => -(float)Evaluate(x, z, out _);

        static double Evaluate(double x, double z, out Masks m)
        {
            m = default;
            m.Inland = -100;
            double sea = -60 + 6 * Noise.Gradient(x / 88, z / 88, 11) + 2.2 * Noise.Gradient(x / 27, z / 27, 12);
            double h = sea, r2 = x * x + z * z;
            if (r2 < 236 * 236) h = Island(x, z, Math.Sqrt(r2), sea, ref m);
            // The outer reefs rise out of whatever is there, so nothing seams where they meet the island's slope.
            double dx = x - WreckX, dz = z - WreckZ;
            if (dx * dx + dz * dz < OuterReach * OuterReach) return h + WreckReef(x, z, dx, dz, sea, ref m) - sea;
            dx = x - BoneX; dz = z - BoneZ;
            if (dx * dx + dz * dz < OuterReach * OuterReach) return h + BoneReef(x, z, dx, dz, sea, ref m) - sea;
            dx = x - StacksX; dz = z - StacksZ;
            if (dx * dx + dz * dz < OuterReach * OuterReach) return h + Stacks(x, z, dx, dz, sea, ref m) - sea;
            return h;
        }

        static double Island(double x, double z, double r, double sea, ref Masks m)
        {
            // Coast parameters for this bearing, blended with a cubic B-spline so they never kink.
            double a = Math.Atan2(z, x) * (CoastSteps / (2 * Math.PI));
            if (a < 0) a += CoastSteps;
            int i = (int)a; double t = a - i, t2 = t * t, t3 = t2 * t;
            double w0 = (1 - 3 * t + 3 * t2 - t3) / 6, w1 = (4 - 6 * t2 + 3 * t3) / 6, w2 = (1 + 3 * t + 3 * t2 - 3 * t3) / 6, w3 = t3 / 6;
            int i0 = (i + CoastSteps - 1) % CoastSteps * CoastFields, i1 = i % CoastSteps * CoastFields, i2 = (i + 1) % CoastSteps * CoastFields, i3 = (i + 2) % CoastSteps * CoastFields;
            var c = coast;
            double radius = c[i0] * w0 + c[i1] * w1 + c[i2] * w2 + c[i3] * w3;
            double rough = c[i0 + 1] * w0 + c[i1 + 1] * w1 + c[i2 + 1] * w2 + c[i3 + 1] * w3;

            double wide = Noise.Gradient(x / 34 + 0.3, z / 34, 21), fine = Noise.Gradient(x / 11.5, z / 11.5, 22);
            double d = radius - r + rough * (7 * wide + 2.4 * fine);
            m.Inland = d;
            m.Beach = c[i0 + 12] * w0 + c[i1 + 12] * w1 + c[i2 + 12] * w2 + c[i3 + 12] * w3;
            double h;
            if (d < 0)
            {
                double shelf = c[i0 + 8] * w0 + c[i1 + 8] * w1 + c[i2 + 8] * w2 + c[i3 + 8] * w3;
                double run = c[i0 + 9] * w0 + c[i1 + 9] * w1 + c[i2 + 9] * w2 + c[i3 + 9] * w3;
                double ease = c[i0 + 10] * w0 + c[i1 + 10] * w1 + c[i2 + 10] * w2 + c[i3 + 10] * w3;
                double drop = c[i0 + 11] * w0 + c[i1 + 11] * w1 + c[i2 + 11] * w2 + c[i3 + 11] * w3;
                double u = Math.Min(1, -d / run);
                double steep = 1 - (1 - u) * (1 - u), gentle = u * u * (3 - 2 * u);
                h = -shelf * (steep + (gentle - steep) * ease) - 0.02 * Math.Max(0, -d - run) + 1.4 * fine * u;

                double over = Noise.Smooth((r - drop - 12 * wide) / 52);
                if (over < 1)
                {
                    // Sand ripples running along the shore, and coral heads where the water is a few metres deep.
                    double detail = Noise.Gradient(x / 4.3, z / 4.3, 23);
                    double coral = Noise.Smooth((Noise.Gradient(x / 19 + 3.1, z / 19, 24) - 0.10) / 0.22) * Noise.Ramp(1.6, 3.2, -h) * (1 - over);
                    h += 0.13 * detail * u * (1 - coral) + coral * (1.1 + 1.5 * detail);
                    m.Reef = coral;
                    if (z > 60) h = Skerries(x, z, d, h, ref m);
                }
                h += (sea - h) * over;
                if (z < -84) h = Lagoon(x, z, h, fine, ref m);
            }
            else
            {
                double slope = c[i0 + 2] * w0 + c[i1 + 2] * w1 + c[i2 + 2] * w2 + c[i3 + 2] * w3;
                double bankH = c[i0 + 3] * w0 + c[i1 + 3] * w1 + c[i2 + 3] * w2 + c[i3 + 3] * w3;
                double bankAt = c[i0 + 4] * w0 + c[i1 + 4] * w1 + c[i2 + 4] * w2 + c[i3 + 4] * w3;
                double bankW = c[i0 + 5] * w0 + c[i1 + 5] * w1 + c[i2 + 5] * w2 + c[i3 + 5] * w3;
                double inAt = c[i0 + 6] * w0 + c[i1 + 6] * w1 + c[i2 + 6] * w2 + c[i3 + 6] * w3;
                double inOver = c[i0 + 7] * w0 + c[i1 + 7] * w1 + c[i2 + 7] * w2 + c[i3 + 7] * w3;
                // A swash slope up to a flatter berm, then the dune bank (or the cliff).
                double berm = Math.Min(d, 12) + 0.5 * Math.Clamp(d - 12, 0, 20);
                double dune = Noise.Smooth((d - bankAt) / bankW);
                h = slope * berm + bankH * dune;
                double inland = Noise.Smooth((d - inAt) / inOver);
                m.Jungle = inland;
                if (inland > 0) h += (Interior(x, z, fine, ref m) - h) * inland;
                if (x < -56 && d < 60) h = TidePools(x, z, d, h, ref m);
                if (z < -84) h = Lagoon(x, z, h, fine, ref m);
            }
            return Carve(stream, x + 2.6 * fine, z + 2.0 * wide, h, 3.4, ref m.Stream);
        }

        static double Interior(double x, double z, double fine, ref Masks m)
        {
            double g = GroundPlan(x, z) + 3.4 * Noise.Gradient(x / 23 + 7.3, z / 23, 31) + 0.8 * fine;
            // Terraces: flat treads a few metres wide with banks you climb hand over hand.
            g = Terrace(g, 2.4, 0.42, 0.8);
            for (int i = 0; i < hollows.Length; i += 4)
            {
                double dx = x - hollows[i], dz = z - hollows[i + 1], q = (dx * dx + dz * dz) / (hollows[i + 2] * hollows[i + 2]);
                if (q < 1) g -= hollows[i + 3] * (1 - q) * (1 - q);
            }

            double px = x - PeakX, pz = z - PeakZ, pr2 = px * px + pz * pz;
            if (pr2 > 68 * 68) return g;
            double pr = Math.Sqrt(pr2), inv = pr > 1e-6 ? 1 / pr : 0, nx = px * inv, nz = pz * inv;
            double spur = Noise.Gradient(nx * 2.2 + pr * 0.018 + 40, nz * 2.2 - pr * 0.011, 41), rib = Noise.Gradient(nx * 5.2 + 17, nz * 5.2 + pr * 0.03, 43);
            double rr = pr + (10 * spur + 4 * rib) * Noise.Ramp(7, 24, pr) + 1.8 * fine;
            double u = Math.Clamp(1 - (rr - RimRadius) / 46, 0, 1);
            // The rim is a broken crown, highest to the north-east.
            double rim = RimHeight - 1.5 + 5 * Noise.Gradient(nx * 1.7 + 3.3, nz * 1.7 + 9.1, 44) * Noise.Ramp(3, 8, pr) + 4.2 * Noise.Smooth((nx * 0.6 + nz * 0.8 - 0.45) / 0.5) * Noise.Ramp(4, 9, pr);
            double cone = 1 + (rim - 1) * u * (0.34 + 0.66 * u);
            // A chute straight down the camp side: the obvious way up, and it frames the Idol from the beach.
            double chute = pz < 0 ? Noise.Smooth((4.5 - Math.Abs(px + 0.10 * pz)) / 3.5) * Noise.Ramp(5, 9, pr) * (1 - Noise.Ramp(26, 36, pr)) : 0;
            cone -= 2.8 * chute;
            // Ledges, broken up so they do not run round the mountain like a wedding cake.
            double shift = 2.6 * Noise.Gradient(x / 12, z / 12, 45);
            cone = Terrace(cone + shift, 3.2, 0.55, 0.62 * Noise.Ramp(0.03, 0.2, u)) - shift;
            if (pr < RimRadius)
            {
                double bowl = 30.4 + 0.35 * fine + 0.5 * (1 - Noise.Ramp(1.6, 2.6, pr));
                cone = bowl + (cone - bowl) * Noise.Ramp(4.6, 9.6, pr) * (1 - 0.75 * chute);
            }
            double above = cone - g;
            m.Rock = Noise.Ramp(-0.4, 1.0, above + 1.6 * fine);
            m.Jungle *= 1 - m.Rock;
            m.Obsidian = Math.Max(1 - Noise.Ramp(8, 12.5, pr + 5 * fine), Noise.Ramp(0.24, 0.34, Noise.Gradient(x / 8, z / 8, 42)) * Noise.Ramp(0.25, 0.5, u)) * m.Rock;
            return Noise.SmoothMax(g, cone, 1.6);
        }

        static double Terrace(double g, double step, double riserShare, double strength)
        {
            double k = g / step, f = Math.Floor(k);
            return g + (step * (f + Noise.Smooth((k - f - 0.5) / riserShare + 0.5)) - g) * strength;
        }

        static double GroundPlan(double x, double z)
        {
            double gx = Math.Clamp(x / 20 + 5, 0, GroundSize - 1.0001), gz = Math.Clamp(5 - z / 20, 0, GroundSize - 1.0001);
            int xi = (int)gx, zi = (int)gz;
            double t = gx - xi, t2 = t * t, t3 = t2 * t;
            double a0 = (1 - 3 * t + 3 * t2 - t3) / 6, a1 = (4 - 6 * t2 + 3 * t3) / 6, a2 = (1 + 3 * t + 3 * t2 - 3 * t3) / 6, a3 = t3 / 6;
            t = gz - zi; t2 = t * t; t3 = t2 * t;
            double b0 = (1 - 3 * t + 3 * t2 - t3) / 6, b1 = (4 - 6 * t2 + 3 * t3) / 6, b2 = (1 + 3 * t + 3 * t2 - 3 * t3) / 6, b3 = t3 / 6;
            int x0 = Math.Max(xi - 1, 0), x2 = Math.Min(xi + 1, GroundSize - 1), x3 = Math.Min(xi + 2, GroundSize - 1);
            int r0 = Math.Max(zi - 1, 0) * GroundSize, r1 = zi * GroundSize, r2 = Math.Min(zi + 1, GroundSize - 1) * GroundSize, r3 = Math.Min(zi + 2, GroundSize - 1) * GroundSize;
            var g = ground;
            return b0 * (g[r0 + x0] * a0 + g[r0 + xi] * a1 + g[r0 + x2] * a2 + g[r0 + x3] * a3)
                 + b1 * (g[r1 + x0] * a0 + g[r1 + xi] * a1 + g[r1 + x2] * a2 + g[r1 + x3] * a3)
                 + b2 * (g[r2 + x0] * a0 + g[r2 + xi] * a1 + g[r2 + x2] * a2 + g[r2 + x3] * a3)
                 + b3 * (g[r3 + x0] * a0 + g[r3 + xi] * a1 + g[r3 + x2] * a2 + g[r3 + x3] * a3);
        }

        /// <summary>Cuts a bed along a polyline of (x, z, bed height, half width), never filling anything in.</summary>
        static double Carve(double[] line, double x, double z, double h, double bank, ref double mask)
        {
            double best = 1e9, bed = 0, half = 0;
            for (int i = 0; i + 7 < line.Length; i += 4)
            {
                double ax = line[i], az = line[i + 1], bx = line[i + 4] - ax, bz = line[i + 5] - az, px = x - ax, pz = z - az;
                double t = Math.Clamp((px * bx + pz * bz) / (bx * bx + bz * bz), 0, 1);
                double ex = px - bx * t, ez = pz - bz * t, q = ex * ex + ez * ez;
                if (q < best) { best = q; bed = line[i + 2] + (line[i + 6] - line[i + 2]) * t; half = line[i + 3] + (line[i + 7] - line[i + 3]) * t; }
            }
            double reach = half + bank;
            if (best > reach * reach) return h;
            double dist = Math.Sqrt(best), w = 1 - Noise.Smooth((dist - half) / bank);
            mask = Math.Max(mask, 1 - Noise.Ramp(half, half + 0.9, dist));
            return h + (Noise.SmoothMin(h, bed, 0.8) - h) * w;
        }

        /// <summary>A crescent sandbar closes off warm, waist-deep water in front of the camp, safe to swim in except for the channel through it.</summary>
        static double Lagoon(double x, double z, double h, double fine, ref Masks m)
        {
            double dx = x - LagoonX, dz = z - LagoonZ, q = Math.Sqrt(dx * dx + dz * dz) + 3 * fine;
            double sector = Noise.Ramp(-18, -34, dz) * Noise.Ramp(92, 68, Math.Abs(dx));
            if (q < 105 && sector > 0)
            {
                double floor = -0.84 + 0.2 * fine;
                double crest = -0.12 + 1.5 * Noise.Gradient(x / 17 + 0.4, z / 17, 51);
                crest = Math.Min(crest, 0.55 + 0.1 * crest);
                double bar = q < LagoonR ? floor + (crest - floor) * Noise.Ramp(LagoonR - 11, LagoonR, q) : crest - 7.5 * Noise.Smooth((q - LagoonR) / 22);
                bar -= 14 * (1 - sector);
                m.Cay = Noise.Ramp(-1.2, -0.2, bar);
                m.Reef *= 1 - m.Cay;
                h = Noise.SmoothMax(h, bar, 0.7);
            }
            double ignored = 0;
            return Carve(channel, x + 2 * fine, z, h, 5, ref ignored);
        }

        /// <summary>Knee-deep basins in the western flats. Never deep enough for anything with teeth.</summary>
        static double TidePools(double x, double z, double d, double h, ref Masks m)
        {
            double region = Noise.Ramp(-58, -68, x) * Noise.Ramp(46, 34, Math.Abs(z + 6)) * Noise.Ramp(1.0, 6, d) * Noise.Ramp(44, 30, d);
            if (region <= 0) return h;
            double n = Noise.Gradient(x / 7.4, z / 7.4, 61);
            double pool = Noise.Ramp(0.05, 0.22, n) * region, rim = Noise.Ramp(-0.10, 0.05, n) * (1 - Noise.Ramp(0.05, 0.16, n)) * region;
            m.Rock = Math.Max(m.Rock, rim);
            return h + (Math.Min(h, -0.55) - h) * pool + 0.22 * rim;
        }

        /// <summary>Black rocks breaking the surface off the north shore.</summary>
        static double Skerries(double x, double z, double d, double h, ref Masks m)
        {
            double region = Noise.Ramp(-34, -24, d) * Noise.Ramp(-2, -7, d) * Noise.Ramp(62, 78, z);
            if (region <= 0) return h;
            double n = Noise.Smooth((Noise.Gradient(x / 9.5, z / 9.5, 71) - 0.16) / 0.26) * region;
            m.Rock = Math.Max(m.Rock, Noise.Ramp(0.05, 0.3, n)); m.Reef *= 1 - n;
            return h + (2.2 + 1.2 * Noise.Gradient(x / 4, z / 4, 72) - h) * n * 0.9;
        }

        /// <summary>Coral heads with sand gutters between them, for the tops of the outer reefs.</summary>
        static double ReefTop(double x, double z, double sand, double relief, out double coral)
        {
            coral = Noise.Smooth((Noise.Gradient(x / 11, z / 11, 121) + 0.35 * Noise.Gradient(x / 4.1, z / 4.1, 122) + 0.04) / 0.3);
            return sand + coral * (relief + 0.8 * Noise.Gradient(x / 3.1, z / 3.1, 123)) + 0.25 * Noise.Gradient(x / 6, z / 6, 124);
        }

        /// <summary>The reef the Marigold broke her back on, with a rubble cay you can stand on.</summary>
        static double WreckReef(double x, double z, double dx, double dz, double sea, ref Masks m)
        {
            const double c = 0.88, s = 0.475; // long axis points north-east
            double u = dx * c + dz * s, v = -dx * s + dz * c;
            double wide = Noise.Gradient(x / 16, z / 16, 81), fine = Noise.Gradient(x / 5, z / 5, 82);
            double e = Math.Sqrt(u * u / (46 * 46) + v * v / (30 * 30)) + 0.26 * wide + 0.06 * fine;
            double top = ReefTop(x, z, -3.6, 1.7, out double coral);
            double h = top + (sea - top) * Noise.Smooth((e - 0.85) / 0.95);
            double e2 = Math.Sqrt((u + 9) * (u + 9) / (18 * 18) + (v - 3) * (v - 3) / (10 * 10)) + 0.42 * wide + 0.16 * fine;
            double cay = 1.35 - 2.8 * e2 * Math.Abs(e2);
            m.Cay = Noise.Ramp(-1.0, 0.1, cay); m.Reef = coral * (1 - Noise.Ramp(0.9, 1.3, e)) * (1 - m.Cay);
            return cay < -8 ? h : Noise.SmoothMax(h, cay, 0.8);
        }

        /// <summary>A pale horseshoe of sand around a still pool, under the ribs of something that died here. It opens to the south-west.</summary>
        static double BoneReef(double x, double z, double dx, double dz, double sea, ref Masks m)
        {
            double wide = Noise.Gradient(x / 18, z / 18, 91), fine = Noise.Gradient(x / 5.5, z / 5.5, 92);
            double r0 = Math.Sqrt(dx * dx + dz * dz), r = r0 + 11 * wide;
            double top = ReefTop(x, z, -3.4, 1.8, out double coral);
            double h = top + (sea - top) * Noise.Smooth((r - 34) / 40);
            double open = r0 > 1e-6 ? (-dx * 0.77 - dz * 0.64) / r0 : 0; // 1 towards the mouth of the horseshoe
            double w = 6.2 + 2.6 * wide - 2.5 * Noise.Smooth((open + 0.2) / 0.9), off = (r0 - 16 + 1.6 * fine) / Math.Max(w, 2);
            double cay = 1.75 - 1.9 * off * off - 3.2 * Noise.Smooth((open - 0.45) / 0.4);
            if (r0 < 16) cay = Math.Max(cay, -0.9 + 0.2 * fine);
            m.Cay = Noise.Ramp(-1.0, 0.1, cay); m.Reef = coral * (1 - Noise.Ramp(36, 46, r)) * (1 - m.Cay);
            return cay < -8 ? h : Noise.SmoothMax(h, cay, 0.7);
        }

        /// <summary>Obsidian needles standing on stepped, six-sided pedestals, with black water in between.</summary>
        static double Stacks(double x, double z, double dx, double dz, double sea, ref Masks m)
        {
            double wide = Noise.Gradient(x / 20, z / 20, 101), fine = Noise.Gradient(x / 4.5, z / 4.5, 102);
            double r = Math.Sqrt(dx * dx + dz * dz) + 8 * wide;
            double top = -8.5 + 2.5 * wide + 0.8 * fine;
            double h = top + (sea - top) * Noise.Smooth((r - 40) / 42);
            for (int i = 0; i < pedestals.Length; i += PedestalFields)
            {
                double px = dx - pedestals[i], pz = dz - pedestals[i + 1], rad = pedestals[i + 2];
                if (px * px + pz * pz > (rad + 9) * (rad + 9)) continue;
                double qx = px * pedestals[i + 4] - pz * pedestals[i + 5], qz = pz * pedestals[i + 4] + px * pedestals[i + 5];
                double q = Math.Max(Math.Abs(qx), Math.Max(Math.Abs(0.5 * qx + 0.866 * qz), Math.Abs(-0.5 * qx + 0.866 * qz))) + 0.9 * fine;
                // A landing ledge just above the swell, then the upper step where the good glass is.
                double low = 1 - Noise.Smooth((q - rad + 1.2) / 2.4), high = 1 - Noise.Smooth((q - 0.62 * rad + 0.6) / 1.3);
                h += (0.55 + 0.2 * fine - h) * low;
                h += (pedestals[i + 3] + 0.3 * fine - h) * high;
                m.Rock = Math.Max(m.Rock, Noise.Ramp(0.1, 0.4, low)); m.Obsidian = Math.Max(m.Obsidian, Noise.Ramp(0.3, 0.6, low));
            }
            return h;
        }

        // ------------------------------------------------------------------ derived

        public static Vector3 Normal(float x, float z)
        {
            const double e = 0.25;
            return Vector3.Normalize(new Vector3(
                (float)(Evaluate(x - e, z, out _) - Evaluate(x + e, z, out _)), (float)(2 * e),
                (float)(Evaluate(x, z - e, out _) - Evaluate(x, z + e, out _))));
        }

        /// <summary>What the ground is made of here, for textures, sounds and splats.</summary>
        public static SurfaceKind Surface(float x, float z)
        {
            double h = Evaluate(x, z, out var m);
            if (h < -14) return SurfaceKind.DeepSilt;
            if (m.Obsidian > 0.5) return SurfaceKind.Obsidian;
            if (m.Rock > 0.5) return SurfaceKind.Rock;
            const double e = 0.6;
            double sx = Evaluate(x + e, z, out _) - h, sz = Evaluate(x, z + e, out _) - h, slope2 = (sx * sx + sz * sz) / (e * e);
            if (slope2 > 1.0 && m.Reef < 0.5) return SurfaceKind.Rock;
            if (h < 0) return m.Reef > 0.5 ? SurfaceKind.Reef : SurfaceKind.WetSand;
            if (h < 0.42 || m.Stream > 0.5) return SurfaceKind.WetSand;
            if (m.Cay > 0.5) return SurfaceKind.Sand;
            double patch = Noise.Gradient(x / 9, z / 9, 111);
            double beach = m.Beach + 0.7 * patch;
            if (m.Jungle < (0.32 + 0.25 * patch) * Math.Min(1, beach * 1.4)) return SurfaceKind.Sand;
            if (beach < 0.4 && m.Inland < 5 + 5 * patch && z > 40) return SurfaceKind.Rock;
            // Grass on the open eastern plateau and in a belt behind the dunes, bare soil under the trees.
            double open = Noise.Ramp(26, 62, x + 34 * Noise.Gradient(x / 24, z / 24, 112)) + Noise.Ramp(0.62, 0.40, m.Jungle) + 0.9 * patch;
            return open > 0.55 ? SurfaceKind.Grass : SurfaceKind.JungleSoil;
        }

        /// <summary>
        /// Slow surface drift in m/s (x, z) that carries flotsam and unanchored rafts: up along the south coast past the camp
        /// from west to east, on towards the wreck, and round the island the long way.
        /// </summary>
        public static Vector2 Current(float x, float z)
        {
            float r = MathF.Sqrt(x * x + z * z) + 1e-3f;
            // Counter-clockwise around the island, strongest just outside the reef.
            float ring = MathF.Exp(-(r - 150) * (r - 150) / (2 * 70 * 70));
            var tangent = new Vector2(-z, x) / r;
            float outside = Math.Clamp((r - 230) / 120, 0, 1);
            var drift = new Vector2(0.22f, 0.05f) * outside; // open sea sets gently east
            var v = tangent * (0.55f * ring) + drift;
            // Lean in towards the lagoon mouth on the south side so crates come within reach of a swimmer.
            if (z < 0) { float s = Math.Clamp(-z / r, 0, 1); v += new Vector2(0, 0.10f) * (s * s * ring * Math.Clamp((r - 120) / 30, -0.6f, 1)); }
            return v;
        }

        /// <summary>Where a player washes ashore. i spreads simultaneous arrivals along the beach.</summary>
        public static Vector3 SpawnPoint(int i)
        {
            int k = ((i % 9) + 9) % 9;
            float x = -8 + 2f * k, z = -88.5f - 0.8f * (k & 1);
            return new Vector3(x, Height(x, z) + 0.7f, z);
        }
    }
}
