using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Game
{
    // What hands mean, worked out from nothing but their recent path. No Unity in here, so Tools/dotnet/Game.Tests can wave them about.

    /// <summary>The last fifth of a second of one hand.</summary>
    public sealed class HandMotion
    {
        const int Size = 24;
        const float ThrowWindow = 0.13f, ThrowSpan = 0.034f;
        readonly Vector3[] position = new Vector3[Size]; readonly Quaternion[] rotation = new Quaternion[Size]; readonly float[] at = new float[Size];
        int newest = -1, count;

        /// <summary>After a teleport or a snap turn the old path means nothing.</summary>
        public void Forget() { count = 0; }

        public void Add(Vector3 p, Quaternion r, float time)
        {
            if (count > 0 && time <= at[newest]) return;
            newest = (newest + 1) % Size; position[newest] = p; rotation[newest] = r; at[newest] = time; if (count < Size) count++;
        }

        int Back(int i) => (newest - i + Size * 2) % Size;

        /// <summary>Average velocity over the last few hundredths of a second.</summary>
        public Vector3 Velocity(float window = 0.04f)
        {
            if (count < 2) return Vector3.Zero;
            int i = 1; while (i < count - 1 && at[newest] - at[Back(i)] < window) i++;
            return (position[newest] - position[Back(i)]) / MathF.Max(1e-4f, at[newest] - at[Back(i)]);
        }

        /// <summary>
        /// What an item should fly off with. Fingers open a few frames after the arm has already begun to slow down, so this looks for the
        /// fastest stretch of the last eighth of a second instead of the last frame, and gives a real throw a little extra.
        /// </summary>
        public Vector3 Throw(out Vector3 spin)
        {
            spin = Vector3.Zero;
            if (count < 3) return Vector3.Zero;
            Vector3 best = Vector3.Zero; float bestSpeed = -1;
            for (int i = 0; i < count - 1 && at[newest] - at[Back(i)] <= ThrowWindow; i++)
            {
                int j = i + 1; while (j < count - 1 && at[Back(i)] - at[Back(j)] < ThrowSpan) j++;
                float span = at[Back(i)] - at[Back(j)]; if (span < ThrowSpan * 0.5f) continue;
                var v = (position[Back(i)] - position[Back(j)]) / span; float s = v.Length();
                if (s <= bestSpeed) continue;
                best = v; bestSpeed = s; spin = SpinBetween(rotation[Back(j)], rotation[Back(i)], span);
            }
            if (bestSpeed <= 0) return Vector3.Zero;
            // A gentle hand-over stays gentle; a full swing carries a good third further.
            float boost = 1 + 0.35f * Math.Clamp((bestSpeed - 2f) / 3f, 0, 1), speed = MathF.Min(bestSpeed * boost, SimTuning.ThrowSpeedMax - 1);
            return best * (speed / bestSpeed);
        }

        static Vector3 SpinBetween(Quaternion a, Quaternion b, float dt)
        {
            var q = b * Quaternion.Conjugate(a); if (q.W < 0) q = -q;
            var axis = new Vector3(q.X, q.Y, q.Z); float s = axis.Length();
            return s < 1e-4f ? Vector3.Zero : axis * (2 * MathF.Atan2(s, q.W) / (s * dt));
        }
    }

    /// <summary>Tells a blow from a wave: the business end has to move fast, and has to be pulled back before it counts again.</summary>
    public sealed class SwingDetector
    {
        public const float ToolSpeed = 2.3f, FistSpeed = 1.9f;
        public bool Live { get; private set; }
        public float Speed { get; private set; }
        public Vector3 Grip { get; private set; }
        public Vector3 Tip { get; private set; }
        public Vector3 LastTip { get; private set; }
        public Vector3 Direction { get; private set; }
        bool spent, known; Vector3 spentAlong; float readyAt = -1;

        public void Forget() { known = false; Live = false; }

        /// <summary>carrier = velocity of whatever the player rides or falls with; being carried past something is not hitting it.</summary>
        public void Step(Vector3 grip, Vector3 tip, Vector3 carrier, bool armed, float time, float dt)
        {
            if (!known || dt <= 0) { known = true; Grip = grip; Tip = LastTip = tip; Speed = 0; Live = false; return; }
            LastTip = Tip; Tip = tip; Grip = grip;
            var v = (Tip - LastTip) / dt - carrier; Speed = v.Length();
            Direction = Speed > 1e-4f ? v / Speed : Vector3.Zero;
            float need = armed ? ToolSpeed : FistSpeed;
            if (spent && (Speed < need * 0.55f || Vector3.Dot(Direction, spentAlong) < -0.2f)) spent = false;
            Live = Speed >= need && Speed < 40;
        }

        public bool CanHit(float time) => Live && !spent && time >= readyAt;
        public void Landed(float time) { spent = true; spentAlong = Direction; readyAt = time + SimTuning.SwingInterval + 0.02f; }
    }

    /// <summary>Two held things clapped together, as opposed to passed from hand to hand.</summary>
    public sealed class SmashDetector
    {
        const float Touch = 0.17f, Rearm = 0.27f, ClosingSpeed = 0.95f, Memory = 0.14f;
        float last = 10, fastAt = -1; bool armed = true;

        public void Forget() { last = 10; armed = false; fastAt = -1; }

        /// <summary>Each item is a line from the palm to its far end. True on the frame they meet hard enough.</summary>
        public bool Step(Vector3 palmA, Vector3 endA, Vector3 palmB, Vector3 endB, float time, float dt)
        {
            float d = SegmentDistance(palmA, endA, palmB, endB);
            float closing = dt > 0 && last < 5 ? (last - d) / dt : 0; last = d;
            if (closing > ClosingSpeed) fastAt = time;
            if (d > Rearm) armed = true;
            if (!armed || d > Touch || time - fastAt > Memory) return false;
            armed = false; return true;
        }

        public static float SegmentDistance(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
        {
            var u = a1 - a0; var v = b1 - b0; var w = a0 - b0; float a = Vector3.Dot(u, u), b = Vector3.Dot(u, v), c = Vector3.Dot(v, v), d = Vector3.Dot(u, w), e = Vector3.Dot(v, w), det = a * c - b * b;
            float s = det > 1e-8f ? Math.Clamp((b * e - c * d) / det, 0, 1) : 0, t = c > 1e-8f ? Math.Clamp((b * s + e) / c, 0, 1) : 0;
            if (a > 1e-8f) s = Math.Clamp((b * t - d) / a, 0, 1);
            return (w + u * s - v * t).Length();
        }
    }

    public enum BodyZone : byte { None, HipLeft, HipRight, Chest, Sling, Pocket, Pack, Mouth }

    /// <summary>
    /// Where things hang on a body we can only see the head of. Heights are for a person's real arms, not the ape's: a hand at your own hip is
    /// a good 60 cm below your eyes, so the hip zones are tall.
    /// </summary>
    public static class BodyZones
    {
        struct Zone { public BodyZone Id; public Vector3 A, B; public float Radius; }
        // Right, up, forward from between the eyes, turned with the heading only.
        static readonly Zone[] zones =
        {
            new Zone { Id = BodyZone.HipLeft, A = new Vector3(-0.21f, -0.44f, 0), B = new Vector3(-0.23f, -0.68f, 0.02f), Radius = 0.13f },
            new Zone { Id = BodyZone.HipRight, A = new Vector3(0.21f, -0.44f, 0), B = new Vector3(0.23f, -0.68f, 0.02f), Radius = 0.13f },
            new Zone { Id = BodyZone.Chest, A = new Vector3(-0.13f, -0.20f, 0.06f), B = new Vector3(-0.13f, -0.24f, 0.09f), Radius = 0.095f },
            new Zone { Id = BodyZone.Sling, A = new Vector3(0.17f, -0.02f, -0.14f), B = new Vector3(0.19f, -0.14f, -0.20f), Radius = 0.15f },
            new Zone { Id = BodyZone.Pack, A = new Vector3(-0.17f, -0.02f, -0.14f), B = new Vector3(-0.19f, -0.14f, -0.20f), Radius = 0.15f },
            new Zone { Id = BodyZone.Pocket, A = new Vector3(0.02f, -0.32f, 0.05f), B = new Vector3(0.02f, -0.42f, 0.07f), Radius = 0.13f },
        };

        /// <summary>Which way the body faces. Looking straight at your feet must not spin your belt round, so then the top of the head decides.</summary>
        public static float Heading(Quaternion head)
        {
            var f = Vector3.Transform(Vector3.UnitZ, head); var u = Vector3.Transform(Vector3.UnitY, head);
            float k = Math.Clamp((MathF.Abs(f.Y) - 0.55f) / 0.35f, 0, 1);
            var d = f * (1 - k) + u * (f.Y < 0 ? k : -k);
            return MathF.Atan2(d.X, d.Z);
        }

        public static Quaternion Facing(Quaternion head) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Heading(head));

        /// <summary>The zone a hand is in, nearest first. margin widens them all, for a hand that is already carrying something there.</summary>
        public static BodyZone At(Vector3 hand, Vector3 head, Quaternion headRotation, float margin = 0)
        {
            if (AtMouth(hand, head, headRotation)) return BodyZone.Mouth;
            var local = Vector3.Transform(hand - head, Quaternion.Conjugate(Facing(headRotation)));
            var best = BodyZone.None; float bestShare = 1;
            foreach (var z in zones)
            {
                var ab = z.B - z.A; float t = Math.Clamp(Vector3.Dot(local - z.A, ab) / ab.LengthSquared(), 0, 1);
                float share = Vector3.Distance(local, z.A + ab * t) / (z.Radius + margin);
                if (share < bestShare) { bestShare = share; best = z.Id; }
            }
            return best;
        }

        public static bool AtMouth(Vector3 hand, Vector3 head, Quaternion rotation) =>
            Vector3.DistanceSquared(hand, head + Vector3.Transform(new Vector3(0, -0.085f, 0.075f), rotation)) < 0.125f * 0.125f;

        /// <summary>Middle of a zone in the world, for the ring that shows it.</summary>
        public static Vector3 Centre(BodyZone zone, Vector3 head, Quaternion headRotation)
        {
            foreach (var z in zones) if (z.Id == zone) return head + Vector3.Transform(z.A, Facing(headRotation));
            return head;
        }

        /// <summary>Belt slot of a holster zone, or -1.</summary>
        public static int BeltSlot(BodyZone z) => z == BodyZone.HipLeft ? 0 : z == BodyZone.HipRight ? 1 : z == BodyZone.Chest ? 2 : z == BodyZone.Sling ? 3 : -1;
        public static BodyZone OfBelt(int slot) => slot == 0 ? BodyZone.HipLeft : slot == 1 ? BodyZone.HipRight : slot == 2 ? BodyZone.Chest : BodyZone.Sling;
    }

    /// <summary>Frantic shaking, for prising open a jaw.</summary>
    public sealed class ShakeDetector
    {
        Vector3 last; float next;
        /// <summary>0 = nothing to report; otherwise 0..1 how hard this shake was.</summary>
        public float Step(Vector3 leftVelocity, Vector3 rightVelocity, float time)
        {
            var v = leftVelocity.LengthSquared() > rightVelocity.LengthSquared() ? leftVelocity : rightVelocity; float speed = v.Length();
            if (speed < 1.2f || time < next || Vector3.Dot(v, last) > 0) return 0;
            last = v; next = time + SimTuning.ShakeInterval;
            return Math.Clamp(speed / 4f, 0.2f, 1);
        }
    }
}
