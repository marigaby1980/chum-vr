using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>Small helpers shared by the animators. Unity axes: +X right, +Y up, +Z forward; q * v = Vector3.Transform(v, q).</summary>
    static class CreatureMath
    {
        public const float Deg = MathF.PI / 180f;

        public static Vector3 Norm(Vector3 v, Vector3 fallback) { float l = v.LengthSquared(); return l > 1e-12f && !float.IsNaN(l) && !float.IsInfinity(l) ? v / MathF.Sqrt(l) : fallback; }
        public static Vector3 Rotate(Quaternion q, Vector3 v) => Vector3.Transform(v, q);
        public static Quaternion About(Vector3 axis, float angle) => Quaternion.CreateFromAxisAngle(axis, angle);

        /// <summary>The rotation that turns +X, +Y, +Z into these three directions.</summary>
        public static Quaternion Axes(Vector3 right, Vector3 up, Vector3 forward)
        {
            var m = Matrix4x4.Identity;
            m.M11 = right.X; m.M12 = right.Y; m.M13 = right.Z; m.M21 = up.X; m.M22 = up.Y; m.M23 = up.Z; m.M31 = forward.X; m.M32 = forward.Y; m.M33 = forward.Z;
            return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m));
        }

        /// <summary>+Z along forward exactly, +Y as close to up as that allows.</summary>
        public static Quaternion Look(Vector3 forward, Vector3 up)
        {
            forward = Norm(forward, Vector3.UnitZ);
            var right = Vector3.Cross(up, forward);
            if (right.LengthSquared() < 1e-8f) right = Vector3.Cross(MathF.Abs(forward.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitZ, forward);
            right = Norm(right, Vector3.UnitX);
            return Axes(right, Vector3.Cross(forward, right), forward);
        }

        /// <summary>+Y along up exactly, +Z as close to forward as that allows.</summary>
        public static Quaternion Stand(Vector3 up, Vector3 forward)
        {
            up = Norm(up, Vector3.UnitY); forward = Perp(forward, up, MathF.Abs(up.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitY);
            return Axes(Vector3.Cross(up, forward), up, forward);
        }

        /// <summary>The part of v at right angles to a unit axis, normalised.</summary>
        public static Vector3 Perp(Vector3 v, Vector3 axis, Vector3 fallback)
        {
            var p = v - axis * Vector3.Dot(v, axis);
            if (p.LengthSquared() < 1e-8f) p = fallback - axis * Vector3.Dot(fallback, axis);
            return Norm(p, Vector3.UnitY);
        }

        /// <summary>Angle of the part of q that spins about a unit axis.</summary>
        public static float Twist(Quaternion q, Vector3 axis) => Wrap(2f * MathF.Atan2(q.X * axis.X + q.Y * axis.Y + q.Z * axis.Z, q.W));

        public static float Wrap(float a) { a %= 2 * MathF.PI; if (a > MathF.PI) a -= 2 * MathF.PI; else if (a < -MathF.PI) a += 2 * MathF.PI; return a; }
        public static float Clamp01(float x) => x < 0 ? 0 : x > 1 ? 1 : x;
        public static float Smooth(float a, float b, float x) { float t = Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        /// <summary>Moves a value towards a target, the same at any frame rate.</summary>
        public static float Ease(float x, float target, float rate, float dt) => target + (x - target) * MathF.Exp(-rate * dt);
        public static Vector3 Ease(Vector3 x, Vector3 target, float rate, float dt) => target + (x - target) * MathF.Exp(-rate * dt);

        /// <summary>Springs a vector towards a target with follow-through. omega in rad/s, damping 1 = no overshoot.</summary>
        public static void Spring(ref Vector3 x, ref Vector3 v, Vector3 target, float omega, float damping, float dt)
        {
            for (int left = 8; dt > 1e-5f && left > 0; left--)
            {
                float h = MathF.Min(dt, 1f / 90f); dt -= h;
                v += (omega * omega * (target - x) - 2 * damping * omega * v) * h; x += v * h;
            }
        }

        /// <summary>A fixed random number 0..1 for a key.</summary>
        public static float Hash(int key) { unchecked { uint h = (uint)key * 0x9E3779B1u; h ^= h >> 15; h *= 0x85EBCA77u; h ^= h >> 13; h *= 0xC2B2AE3Du; h ^= h >> 16; return (h & 0xFFFFFF) / 16777216f; } }

        /// <summary>Smooth wandering value, about -1..1.</summary>
        public static float Noise(double t, int seed)
        {
            double f = Math.Floor(t); int i = (int)(((long)f) & 0xFFFFF); float u = (float)(t - f); u = u * u * (3 - 2 * u);
            return Lerp(Hash(i * 7919 + seed * 104729), Hash((i + 1) * 7919 + seed * 104729), u) * 2 - 1;
        }

        /// <summary>The shortest turn that takes one unit vector to another.</summary>
        public static Quaternion FromTo(Vector3 a, Vector3 b)
        {
            float d = Vector3.Dot(a, b); if (d < -0.9999f) return About(Perp(MathF.Abs(a.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, a, Vector3.UnitZ), MathF.PI);
            var c = Vector3.Cross(a, b); return Quaternion.Normalize(new Quaternion(c, 1 + d));
        }

        /// <summary>
        /// The angles of a two-bone limb whose end is l away: between that line and the first bone, and between it and the second.
        /// Out of reach the limb is straight and both bones grow by the factor stretch.
        /// </summary>
        public static void Fold(float l, float a, float b, out float first, out float second, out float stretch)
        {
            first = second = 0; stretch = 1; if (l > (a + b) * 0.9995f) { stretch = MathF.Max(1, l / (a + b)); return; }
            l = MathF.Max(l, MathF.Abs(a - b) + 1e-3f); first = MathF.Acos(Math.Clamp((a * a + l * l - b * b) / (2 * a * l), -1, 1)); second = MathF.Acos(Math.Clamp((b * b + l * l - a * a) / (2 * b * l), -1, 1));
        }

        /// <summary>
        /// Turns the side a joint points to about the line d through both ends of the limb, until the first bone rises no higher than limit
        /// along up (or, with raise, sinks no lower). first is the angle between d and that bone. most keeps the turn gentle where d itself
        /// points up or down and the side hardly matters, so that a hand moving through there does not spin the joint.
        /// </summary>
        public static Vector3 Level(Vector3 side, Vector3 d, Vector3 up, float first, float limit, bool raise, float most)
        {
            float y = Vector3.Dot(d, up), s = MathF.Sqrt(MathF.Max(1 - y * y, 1e-8f)), cos = MathF.Cos(first), sin = MathF.Sin(first); var down = (d * y - up) / s; float now = Vector3.Dot(side, down), height = y * cos - s * sin * now;
            if (raise ? height >= limit : height <= limit) return side;
            float c = (y * cos - limit) / MathF.Max(s * sin, 1e-6f), push = MathF.Abs(c) > 0.999f ? MathF.Sign(c) * 9 : MathF.Sqrt(MathF.Max(0, 1 - now * now)) * c / MathF.Sqrt(1 - c * c) - now; most = MathF.Min(0.9f, most * s);
            return Norm(side + down * (raise ? Math.Clamp(push, -most, 0) : Math.Clamp(push, 0, most)), side);
        }

        /// <summary>Middle joint of a two-bone limb. When the target is out of reach both bones grow by the same share, so the end always lands on it.</summary>
        public static Vector3 Elbow(Vector3 from, Vector3 to, float a, float b, Vector3 pole, out Vector3 bend, out float stretch)
        {
            var d = to - from; float l = d.Length(); var dir = Norm(d, -Vector3.UnitY); float reach = (a + b) * 0.9995f; stretch = l > reach ? l / reach : 1f;
            a *= stretch; b *= stretch; l = MathF.Max(l, MathF.Abs(a - b) + 1e-3f);
            float x = (a * a - b * b + l * l) / (2 * l), h = MathF.Sqrt(MathF.Max(0, a * a - x * x)); bend = Perp(pole, dir, Vector3.UnitY); return from + dir * x + bend * h;
        }
    }

    /// <summary>
    /// The bones of one creature while they are being posed, in world space. Turn is the change from the bind pose, so a
    /// child hangs off its parent by the bind offset turned with the parent. Export converts to the root space of BonePose.
    /// </summary>
    sealed class Rig
    {
        public readonly SkeletonDef Def;
        public readonly BonePose[] Pose;
        public readonly Vector3[] Bind;     // root space, scale 1
        public readonly int[] Parent;
        public readonly Vector3[] At;       // world
        public readonly Quaternion[] Turn;  // world
        public readonly float[] Scale;      // 1 = normal, 0 = gone
        readonly bool[] cut;
        public float Size = 1;              // scale of the whole animal

        public Rig(SkeletonDef def)
        {
            Def = def; int n = def.Names.Length; Bind = def.BindPosition; Parent = def.Parents; Pose = new BonePose[n]; At = new Vector3[n]; Turn = new Quaternion[n]; Scale = new float[n]; cut = new bool[n];
            for (int i = 0; i < n; i++) { Pose[i] = new BonePose { Position = Bind[i], Rotation = Quaternion.Identity, Scale = 1 }; Turn[i] = Quaternion.Identity; Scale[i] = 1; }
        }

        public int Find(string name) => Def.Find(name);

        public void Place(int b, Vector3 at, Quaternion turn, float scale = 1) { if (b < 0) return; At[b] = at; Turn[b] = turn; Scale[b] = scale; }

        /// <summary>Hangs a bone off its parent with its own world turn.</summary>
        public void Hang(int b, Quaternion turn, float scale = 1)
        {
            if (b < 0) return; int p = Parent[b]; if (p < 0) { Place(b, At[b], turn, scale); return; }
            At[b] = At[p] + Vector3.Transform((Bind[b] - Bind[p]) * (Size * Scale[p]), Turn[p]); Turn[b] = turn; Scale[b] = scale;
        }

        /// <summary>Hangs a bone off its parent with a turn given in the parent's (bind-aligned) frame.</summary>
        public void Bend(int b, Quaternion local, float scale = 1) { if (b >= 0) Hang(b, Parent[b] >= 0 ? Turn[Parent[b]] * local : local, scale); }

        /// <summary>World position of a bind-pose point carried by a bone.</summary>
        public Vector3 Carry(int b, Vector3 bindPoint) => At[b] + Vector3.Transform((bindPoint - Bind[b]) * (Size * Scale[b]), Turn[b]);

        /// <summary>This bone and everything below it shrinks to nothing at its joint.</summary>
        public void Cut(int b)
        {
            if (b < 0) return; Array.Clear(cut, 0, cut.Length); cut[b] = true; Scale[b] = 0;
            for (int i = b + 1; i < Parent.Length; i++) if (Parent[i] >= 0 && cut[Parent[i]]) { cut[i] = true; At[i] = At[b]; Turn[i] = Turn[b]; Scale[i] = 0; }
        }

        public void Export(Vector3 root, Quaternion rotation)
        {
            var inv = Quaternion.Conjugate(rotation); float k = 1f / MathF.Max(Size, 1e-4f);
            for (int i = 0; i < Pose.Length; i++) { Pose[i].Position = Vector3.Transform(At[i] - root, inv) * k; Pose[i].Rotation = Quaternion.Normalize(inv * Turn[i]); Pose[i].Scale = Scale[i]; }
        }
    }
}
