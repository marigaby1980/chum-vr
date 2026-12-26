using System;
using System.Numerics;

namespace Chum.Core
{
    /// <summary>
    /// The path a head has swum, which is also the shape of the body behind it. Points are kept a fixed distance apart, so
    /// asking for the spine at some distance behind the head is a lookup and a lerp.
    /// </summary>
    public sealed class SwimTrail
    {
        readonly Vector3[] points;
        readonly float spacing;
        int newest;

        public SwimTrail(float length, int count) { points = new Vector3[count]; spacing = length / (count - 2); }

        /// <summary>Lays the body out straight behind the head.</summary>
        public void Reset(Vector3 head, Vector3 dir)
        { newest = points.Length - 1; for (int i = 0; i < points.Length; i++) points[newest - i] = head - dir * (spacing * (i + 1)); }

        /// <summary>Lets a limp body stretch out behind the head, a little more each tick.</summary>
        public void Straighten(Vector3 head, Vector3 dir, float share)
        {
            float first = MathF.Min(spacing * 2, Vector3.Distance(head, points[newest]));
            for (int i = 0; i < points.Length; i++)
            {
                int k = newest - i; if (k < 0) k += points.Length;
                points[k] = Vector3.Lerp(points[k], head - dir * (first + spacing * i), share);
            }
        }

        public void Follow(Vector3 head)
        {
            // Usually zero or one new point a tick; the loop covers a rushing head.
            for (int guard = 0; guard < 8; guard++)
            {
                var d = head - points[newest]; float l = d.Length();
                if (l < spacing * 2) return;
                int next = (newest + 1) % points.Length;
                points[next] = points[newest] + d * (spacing / l); newest = next;
            }
            // Moved further than a body can swim in one tick: it was put here, so start afresh.
            var dir = SimMath.SafeNormalize(head - points[newest], Vector3.UnitZ);
            Reset(head, dir);
        }

        /// <summary>Spine position this many metres behind the head joint, and the way it points (towards the head).</summary>
        public Vector3 At(Vector3 head, float behind, out Vector3 forward)
        {
            var a = head; var b = points[newest]; float first = Vector3.Distance(a, b);
            if (behind <= first || first < 1e-4f)
            {
                forward = SimMath.SafeNormalize(a - b, Vector3.UnitZ);
                return first < 1e-4f ? a : Vector3.Lerp(a, b, behind / first);
            }
            float s = (behind - first) / spacing; int i = (int)s;
            if (i >= points.Length - 1)
            {
                int last = (newest + 1) % points.Length, before = (newest + 2) % points.Length;
                forward = SimMath.SafeNormalize(points[before] - points[last], Vector3.UnitZ);
                return points[last] - forward * ((s - (points.Length - 1)) * spacing);
            }
            int p0 = newest - i; if (p0 < 0) p0 += points.Length;
            int p1 = p0 - 1; if (p1 < 0) p1 += points.Length;
            forward = SimMath.SafeNormalize(points[p0] - points[p1], Vector3.UnitZ);
            return Vector3.Lerp(points[p0], points[p1], s - i);
        }
    }

    /// <summary>
    /// Maps between the straight bind pose that parts, wounds and hit points are described in and the bent animal in the water.
    /// </summary>
    public static class MonsterBody
    {
        /// <summary>Where a bind-pose point (metres, scale 1) is in the world right now.</summary>
        public static Vector3 ToWorld(MonsterState m, SwimTrail trail, Vector3 bind)
        {
            if (bind.Z >= -0.05f || trail == null) return m.Position + Vector3.Transform(bind * m.Scale, m.Rotation);
            var p = trail.At(m.Position, -bind.Z * m.Scale, out var forward);
            Frame(m, forward, out var right, out var up);
            return p + right * (bind.X * m.Scale) + up * (bind.Y * m.Scale);
        }

        /// <summary>The bind-pose point of a world position near the spine slice at 'slice' metres (bind Z, negative towards the tail).</summary>
        public static Vector3 ToBind(MonsterState m, SwimTrail trail, Vector3 world, float slice)
        {
            float scale = MathF.Max(0.01f, m.Scale);
            if (slice >= -0.05f || trail == null) return Vector3.Transform(world - m.Position, Quaternion.Conjugate(m.Rotation)) / scale;
            var p = trail.At(m.Position, -slice * scale, out var forward);
            Frame(m, forward, out var right, out var up);
            var d = world - p;
            return new Vector3(Vector3.Dot(d, right) / scale, Vector3.Dot(d, up) / scale, slice + Vector3.Dot(d, forward) / scale);
        }

        static void Frame(MonsterState m, Vector3 forward, out Vector3 right, out Vector3 up)
        {
            var rootUp = Vector3.Transform(Vector3.UnitY, m.Rotation);
            right = SimMath.SafeNormalize(Vector3.Cross(rootUp, forward), Vector3.UnitX); up = Vector3.Cross(forward, right);
        }
    }
}
