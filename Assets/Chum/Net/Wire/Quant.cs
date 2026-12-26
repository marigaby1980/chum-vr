using System;
using System.Numerics;

namespace Chum.Net
{
    /// <summary>
    /// How exact each kind of number has to be on the wire. Out-of-range values clamp and NaN becomes the minimum, so nothing
    /// a client sends can put a NaN into the world.
    /// </summary>
    public static class Quant
    {
        // World positions: 1/128 m (0.8 cm), 4 km across, 256 m top to bottom. 53 bits.
        const float WorldStep = 128, WorldHalf = 2048, WorldLow = 128;
        // Things people stand on or build: 1/512 m, so a deck under your hands never shivers. 60 bits.
        const float FineStep = 512, FineLow = 128;
        // On a raft: 1/256 m within 64 m of its origin. 43 bits.
        const float DeckStep = 256, DeckHalf = 64, DeckLow = 16;
        public const float DeckReach = 63, DeckHeight = 15;

        public static uint Pack(float v, float min, float step, int bits)
        {
            float q = (v - min) * step + 0.5f;
            uint max = bits >= 32 ? uint.MaxValue : (1u << bits) - 1;
            return !(q > 0) ? 0 : q >= max ? max : (uint)q;
        }

        public static float Unpack(uint q, float min, float step) => q / step + min;

        public static void World(NetWriter w, Vector3 p)
        {
            w.Bits(Pack(p.X, -WorldHalf, WorldStep, 19), 19);
            w.Bits(Pack(p.Y, -WorldLow, WorldStep, 15), 15);
            w.Bits(Pack(p.Z, -WorldHalf, WorldStep, 19), 19);
        }

        public static Vector3 World(ref NetReader r)
        {
            float x = Unpack(r.Bits(19), -WorldHalf, WorldStep), y = Unpack(r.Bits(15), -WorldLow, WorldStep);
            return new Vector3(x, y, Unpack(r.Bits(19), -WorldHalf, WorldStep));
        }

        public static void Fine(NetWriter w, Vector3 p)
        {
            w.Bits(Pack(p.X, -WorldHalf, FineStep, 21), 21);
            w.Bits(Pack(p.Y, -FineLow, FineStep, 17), 17);
            w.Bits(Pack(p.Z, -WorldHalf, FineStep, 21), 21);
        }

        public static Vector3 Fine(ref NetReader r)
        {
            float x = Unpack(r.Bits(21), -WorldHalf, FineStep), y = Unpack(r.Bits(17), -FineLow, FineStep);
            return new Vector3(x, y, Unpack(r.Bits(21), -WorldHalf, FineStep));
        }

        public static bool FitsDeck(Vector3 p) => MathF.Abs(p.X) < DeckReach && MathF.Abs(p.Z) < DeckReach && MathF.Abs(p.Y) < DeckHeight;

        public static void Deck(NetWriter w, Vector3 p)
        {
            w.Bits(Pack(p.X, -DeckHalf, DeckStep, 15), 15);
            w.Bits(Pack(p.Y, -DeckLow, DeckStep, 13), 13);
            w.Bits(Pack(p.Z, -DeckHalf, DeckStep, 15), 15);
        }

        public static Vector3 Deck(ref NetReader r)
        {
            float x = Unpack(r.Bits(15), -DeckHalf, DeckStep), y = Unpack(r.Bits(13), -DeckLow, DeckStep);
            return new Vector3(x, y, Unpack(r.Bits(15), -DeckHalf, DeckStep));
        }

        /// <summary>A vector whose parts stay within +-half, at the given number of bits each. Zero survives exactly.</summary>
        public static void Vector(NetWriter w, Vector3 v, float half, int bits)
        {
            float step = ((1 << (bits - 1)) - 1) / half;
            w.Bits(Pack(v.X, -half, step, bits), bits); w.Bits(Pack(v.Y, -half, step, bits), bits); w.Bits(Pack(v.Z, -half, step, bits), bits);
        }

        public static Vector3 Vector(ref NetReader r, float half, int bits)
        {
            int middle = (1 << (bits - 1)) - 1;
            float scale = half / middle, x = ((int)r.Bits(bits) - middle) * scale, y = ((int)r.Bits(bits) - middle) * scale;
            return new Vector3(x, y, ((int)r.Bits(bits) - middle) * scale);
        }

        /// <summary>One bit when standing still.</summary>
        public static void Velocity(NetWriter w, Vector3 v, float half, int bits)
        {
            bool moving = v.LengthSquared() > 1e-4f;
            w.Bool(moving);
            if (moving) Vector(w, v, half, bits);
        }

        public static Vector3 Velocity(ref NetReader r, float half, int bits) => r.Bool() ? Vector(ref r, half, bits) : Vector3.Zero;

        const float Root = 0.70710678f;

        /// <summary>Smallest-three: the biggest component is implied by unit length. 2 + 3 x bits.</summary>
        public static void Rotation(NetWriter w, Quaternion q, int bits)
        {
            float len = q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W;
            if (!(len > 1e-8f) || float.IsInfinity(len)) q = Quaternion.Identity;
            else { len = 1 / MathF.Sqrt(len); q = new Quaternion(q.X * len, q.Y * len, q.Z * len, q.W * len); }
            float ax = MathF.Abs(q.X), ay = MathF.Abs(q.Y), az = MathF.Abs(q.Z), aw = MathF.Abs(q.W);
            uint big = aw >= ax && aw >= ay && aw >= az ? 3u : ax >= ay && ax >= az ? 0u : ay >= az ? 1u : 2u;
            float a = big == 0 ? q.Y : q.X, b = big <= 1 ? q.Z : q.Y, c = big == 3 ? q.Z : q.W;
            if ((big == 0 ? q.X : big == 1 ? q.Y : big == 2 ? q.Z : q.W) < 0) { a = -a; b = -b; c = -c; }
            float step = ((1 << (bits - 1)) - 1) / Root;
            w.Bits(big, 2);
            w.Bits(Pack(a, -Root, step, bits), bits); w.Bits(Pack(b, -Root, step, bits), bits); w.Bits(Pack(c, -Root, step, bits), bits);
        }

        public static Quaternion Rotation(ref NetReader r, int bits)
        {
            uint big = r.Bits(2);
            int middle = (1 << (bits - 1)) - 1;
            float scale = Root / middle;
            float a = ((int)r.Bits(bits) - middle) * scale, b = ((int)r.Bits(bits) - middle) * scale, c = ((int)r.Bits(bits) - middle) * scale;
            float d = MathF.Sqrt(MathF.Max(0, 1 - a * a - b * b - c * c));
            var q = big == 0 ? new Quaternion(d, a, b, c) : big == 1 ? new Quaternion(a, d, b, c) : big == 2 ? new Quaternion(a, b, d, c) : new Quaternion(a, b, c, d);
            return Quaternion.Normalize(q);
        }

        public static uint Unit(float v, int bits) => Pack(v, 0, (1 << bits) - 1, bits);
        public static float Unit(uint q, int bits) => q / (float)((1 << bits) - 1);

        /// <summary>-1..1 with an exact zero.</summary>
        public static void Signed(NetWriter w, float v, int bits) { int m = (1 << (bits - 1)) - 1; w.Bits(Pack(v, -1, m, bits), bits); }
        public static float Signed(ref NetReader r, int bits) { int m = (1 << (bits - 1)) - 1; return Math.Clamp(((int)r.Bits(bits) - m) / (float)m, -1, 1); }

        /// <summary>Any vector, near or far, in steps of 1/step. Short ones are cheap. For events and wounds.</summary>
        public static void Loose(NetWriter w, Vector3 v, float step) { w.VarInt(Whole(v.X * step)); w.VarInt(Whole(v.Y * step)); w.VarInt(Whole(v.Z * step)); }
        public static Vector3 Loose(ref NetReader r, float step) { float x = r.VarInt() / step, y = r.VarInt() / step; return new Vector3(x, y, r.VarInt() / step); }

        public static int Whole(float v) => float.IsNaN(v) ? 0 : v > 1e9f ? 1000000000 : v < -1e9f ? -1000000000 : (int)MathF.Round(v);

        public static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        public static bool Finite(Vector3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);
        public static bool Finite(Quaternion q) => Finite(q.X) && Finite(q.Y) && Finite(q.Z) && Finite(q.W);

        // Moments are sent as a wrapping count of 1/128 s and rebuilt around the packet's own time, so an action keeps exactly
        // the same start in every packet that mentions it.
        const double MomentStep = 128;
        const int MomentBits = 17;

        public static uint Moment(double t) => (uint)((long)Math.Round(t * MomentStep) & ((1 << MomentBits) - 1));
        public static void Moment(NetWriter w, double t) => w.Bits(Moment(t), MomentBits);

        /// <summary>The latest moment with these bits that is not more than a few seconds after now.</summary>
        public static double Moment(ref NetReader r, double now)
        {
            long bits = r.Bits(MomentBits), latest = (long)Math.Round((now + 8) * MomentStep), span = 1 << MomentBits;
            long back = (latest - bits) % span; if (back < 0) back += span;
            return (latest - back) / MomentStep;
        }
    }
}
