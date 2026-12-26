using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Chum.Core
{
    /// <summary>Small vector helpers the simulation leans on. Same handedness and rotation conventions as Unity.</summary>
    public static class SimMath
    {
        public static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        public static bool IsFinite(Vector3 v) => IsFinite(v.X) && IsFinite(v.Y) && IsFinite(v.Z);
        public static bool IsFinite(Quaternion q) => IsFinite(q.X) && IsFinite(q.Y) && IsFinite(q.Z) && IsFinite(q.W);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 Flat(Vector3 v) => new Vector3(v.X, 0, v.Z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float FlatDistance(Vector3 a, Vector3 b) { float x = a.X - b.X, z = a.Z - b.Z; return MathF.Sqrt(x * x + z * z); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float FlatDistanceSquared(Vector3 a, Vector3 b) { float x = a.X - b.X, z = a.Z - b.Z; return x * x + z * z; }

        public static Vector3 SafeNormalize(Vector3 v, Vector3 fallback) { float l = v.LengthSquared(); return l > 1e-10f && IsFinite(l) ? v / MathF.Sqrt(l) : fallback; }
        /// <summary>A usable rotation out of whatever a client sent.</summary>
        public static Quaternion SafeRotation(Quaternion q) { float l = IsFinite(q) ? q.LengthSquared() : 0; return l > 1e-4f && l < 1e6f ? Quaternion.Normalize(q) : Quaternion.Identity; }
        public static Vector3 ClampLength(Vector3 v, float max) { float l = v.LengthSquared(); return l > max * max ? v * (max / MathF.Sqrt(l)) : v; }

        public static Quaternion Yaw(float radians) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians);
        /// <summary>Heading of a rotation: 0 = +Z, pi/2 = +X.</summary>
        public static float YawOf(Quaternion q) { var f = Vector3.Transform(Vector3.UnitZ, q); return MathF.Atan2(f.X, f.Z); }

        /// <summary>Rotation that points +Z along dir, keeps +Y up, and rolls by 'roll' radians (positive leans left).</summary>
        public static Quaternion Look(Vector3 dir, float roll = 0)
        {
            float yaw = MathF.Atan2(dir.X, dir.Z), pitch = -MathF.Asin(Math.Clamp(dir.Y, -1f, 1f));
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
            return roll == 0 ? q : q * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll);
        }

        /// <summary>Shortest rotation taking straight up to n.</summary>
        public static Quaternion Tilt(Vector3 n) => Quaternion.Normalize(new Quaternion(n.Z, 0, -n.X, 1 + n.Y));

        /// <summary>Turns unit vector a towards unit vector b by at most maxRadians.</summary>
        public static Vector3 RotateTowards(Vector3 a, Vector3 b, float maxRadians)
        {
            float dot = Math.Clamp(Vector3.Dot(a, b), -1f, 1f), angle = MathF.Acos(dot);
            if (angle <= maxRadians || angle < 1e-4f) return b;
            var axisless = b - a * dot;
            // Pointing exactly backwards: any sideways direction will do, take the level one.
            if (axisless.LengthSquared() < 1e-8f) axisless = MathF.Abs(a.Y) < 0.9f ? new Vector3(a.Z, 0, -a.X) : Vector3.UnitX;
            axisless = Vector3.Normalize(axisless);
            return Vector3.Normalize(a * MathF.Cos(maxRadians) + axisless * MathF.Sin(maxRadians));
        }

        public static float Approach(float v, float target, float maxStep) => v < target ? MathF.Min(target, v + maxStep) : MathF.Max(target, v - maxStep);
        public static float WrapAngle(float a) { a %= 2 * MathF.PI; return a > MathF.PI ? a - 2 * MathF.PI : a < -MathF.PI ? a + 2 * MathF.PI : a; }
        public static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3 - 2 * t); }

        /// <summary>Squared distance from p to the segment ab, and how far along (0..1) the nearest point is.</summary>
        public static float SegmentDistanceSquared(Vector3 p, Vector3 a, Vector3 b, out float t)
        {
            var ab = b - a; float l = ab.LengthSquared();
            t = l > 1e-9f ? Math.Clamp(Vector3.Dot(p - a, ab) / l, 0f, 1f) : 0;
            return Vector3.DistanceSquared(p, a + ab * t);
        }
    }

    /// <summary>
    /// The sea for one tick: the same waves as OceanWaves with the phases worked out once, so that sampling hundreds of points
    /// is cheap. One instance per simulation; never shared between threads.
    /// </summary>
    public sealed class WaveField
    {
        readonly float[] phase = new float[OceanWaves.Count];
        float amp, steep;

        public void Set(double time, float storm01)
        {
            for (int i = 0; i < phase.Length; i++) phase[i] = OceanWaves.PhaseAt(i, time);
            amp = OceanWaves.HeightScale(storm01); steep = OceanWaves.Steepness(storm01);
        }

        /// <summary>Height of the water at a fixed spot. shore comes from OceanWaves.ShoreFactor(depth).</summary>
        public float Height(float x, float z, float shore)
        {
            float px = x, pz = z, y = 0; float a0 = amp * shore, s0 = steep * shore; var waves = OceanWaves.Waves;
            for (int it = 0; it < 2; it++)
            {
                float ox = 0, oz = 0; y = 0;
                for (int i = 0; i < phase.Length; i++)
                {
                    ref readonly var w = ref waves[i];
                    float a = w.K * (w.DirX * px + w.DirZ * pz) + phase[i];
                    float h = s0 / (w.K * OceanWaves.Count) * MathF.Cos(a);
                    ox += w.DirX * h; oz += w.DirZ * h; y += w.Amplitude * a0 * MathF.Sin(a);
                }
                px = x - ox; pz = z - oz;
            }
            return y;
        }

        public float Height(float x, float z) => Height(x, z, OceanWaves.ShoreFactor(WorldGen.Depth(x, z)));
    }
}
