using System;
using System.Numerics;

namespace Chum.Net
{
    /// <summary>The last second or so of what was heard about one thing, oldest first, whatever order it arrived in.</summary>
    sealed class Track<T> where T : struct
    {
        const int Size = 32;
        public readonly double[] Time = new double[Size];
        public readonly T[] Data = new T[Size];
        readonly bool[] still = new bool[Size];     // at rest when this was sampled
        public int Count;

        // Left over from having guessed wrong: added to what is drawn, and gone again within a few frames.
        public Vector3 Slip;
        public Quaternion Twist = Quaternion.Identity;

        public double Newest => Count > 0 ? Time[Count - 1] : double.NegativeInfinity;

        /// <summary>Usual time between samples: short for things nearby, half a second and more for a shape on the horizon.</summary>
        public float Gap { get; private set; } = 0.05f;
        /// <summary>How long to carry on in a straight line when nothing is heard, before standing still.</summary>
        public float Patience => Math.Clamp(Gap * 1.5f + 0.15f, 0.3f, 1.2f);

        public void Add(double time, in T sample, bool resting = false)
        {
            int at = Count;
            while (at > 0 && Time[at - 1] > time) at--;
            if (at > 0 && Time[at - 1] == time) { Data[at - 1] = sample; still[at - 1] = resting; return; }
            if (at > 0 && at == Count && !still[at - 1]) Gap += ((float)Math.Min(2.5, time - Time[at - 1]) - Gap) * 0.3f;
            if (Count == Size)
            {
                const int drop = Size / 4;
                if (at < drop) return; // older than anything that still matters
                Array.Copy(Time, drop, Time, 0, Size - drop); Array.Copy(Data, drop, Data, 0, Size - drop); Array.Copy(still, drop, still, 0, Size - drop);
                Count -= drop; at -= drop;
            }
            if (at < Count) { Array.Copy(Time, at, Time, at + 1, Count - at); Array.Copy(Data, at, Data, at + 1, Count - at); Array.Copy(still, at, still, at + 1, Count - at); }
            Time[at] = time; Data[at] = sample; still[at] = resting; Count++;
        }

        /// <summary>Forgets everything from before a moment, because it described something else (another raft, another way of moving).</summary>
        public void ForgetBefore(double time)
        {
            int keep = 0; while (keep < Count && Time[keep] < time) keep++;
            if (keep == 0) return;
            Array.Copy(Time, keep, Time, 0, Count - keep); Array.Copy(Data, keep, Data, 0, Count - keep); Array.Copy(still, keep, still, 0, Count - keep);
            Count -= keep; Slip = Vector3.Zero; Twist = Quaternion.Identity;
        }

        /// <summary>Finds the samples on either side of a moment. a == b past either end; ahead is then how far past the newest it is.</summary>
        public bool Around(double time, out int a, out int b, out float t, out float span, out float ahead)
        {
            t = span = ahead = 0; a = b = Count - 1;
            if (Count == 0) return false;
            while (a > 0 && Time[a] > time) a--;
            if (Time[a] > time) { b = a; return true; }                     // before the first
            if (a == Count - 1) { b = a; ahead = (float)(time - Time[a]); return true; }
            b = a + 1;
            // Something at rest is not repeated, so an old sample of it means "still here until just before the next one".
            double from = still[a] ? Math.Max(Time[a], Time[b] - FirstStep) : Time[a];
            span = (float)(Time[b] - from);
            t = time <= from ? 0 : (float)((time - from) / (Time[b] - from));
            return true;
        }

        const double FirstStep = 0.1;
    }

    static class Blend
    {
        /// <summary>
        /// A curve through two samples that leaves and arrives at their velocities, or a straight line when those do not match
        /// the distance covered (something bumped into something).
        /// </summary>
        public static Vector3 Along(Vector3 pa, Vector3 va, Vector3 pb, Vector3 vb, float t, float span)
        {
            var step = pb - pa;
            Vector3 ma = va * span, mb = vb * span;
            float slack = step.LengthSquared() * 0.36f + 1e-6f;
            if (Vector3.DistanceSquared(ma, step) > slack || Vector3.DistanceSquared(mb, step) > slack) return pa + step * t;
            float t2 = t * t, t3 = t2 * t;
            return pa * (2 * t3 - 3 * t2 + 1) + ma * (t3 - 2 * t2 + t) + pb * (3 * t2 - 2 * t3) + mb * (t3 - t2);
        }

        public static Quaternion Turn(Quaternion q, Vector3 spin, float seconds)
        {
            float speed = spin.Length();
            return speed < 1e-4f ? q : Quaternion.Normalize(Quaternion.CreateFromAxisAngle(spin / speed, speed * seconds) * q);
        }

        public static float Lerp(float a, float b, float t) => a + (b - a) * t;

        /// <summary>Shortest way round a circle of the given size.</summary>
        public static float LerpAround(float a, float b, float t, float circle)
        {
            float d = (b - a) % circle;
            if (d > circle / 2) d -= circle; else if (d < -circle / 2) d += circle;
            float v = (a + d * t) % circle;
            return v < 0 ? v + circle : v;
        }
    }
}
