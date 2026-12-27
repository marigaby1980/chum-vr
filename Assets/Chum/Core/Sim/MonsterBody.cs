using System;
using System.Numerics;

namespace Chum.Core
{
    /// <summary>
    /// The path a monster's head has swum, and the body that is laid along it. Server hit tests, the spear in the player's hand and the
    /// animator all ask here, so what is hit is what is seen. A body is no rope: where the path turns tighter than a spine can bend, is
    /// folded back on itself or crosses its own tail, the bend is spread over the length of the animal and the rest swings wide.
    /// One owner, one thread: the laid body is kept until the head moves.
    /// </summary>
    public sealed class SwimTrail
    {
        /// <summary>Radius of the tightest circle a spine bends to, in widths of the body.</summary>
        public const float TightestBend = 1.5f;

        readonly Vector3[] points;
        readonly float spacing;
        int newest, filled;
        readonly Vector3[] spine, along, back;      // joints from head to tail, which way each looks (towards the head), and where its back is
        bool laid; Vector3 laidAt, swing = Vector3.UnitY, axis; Quaternion laidTurn; float seconds = 1; bool timed;

        /// <summary>The body of this animal. The server, the hands and the picture all get theirs here, joint for joint the same.</summary>
        public static SwimTrail Of(MonsterDef def, float scale) => new SwimTrail(def.TailLength * scale, def.Kind == MonsterKind.Leviathan ? 72 : 24);

        SwimTrail(float length, int count)
        { points = new Vector3[count]; spacing = length / (count - 2); spine = new Vector3[count - 1]; along = new Vector3[count - 1]; back = new Vector3[count - 1]; }

        /// <summary>All the turning between head and tail, in radians, as the body was last laid.</summary>
        public float Bend { get; private set; }

        /// <summary>Lays the body out straight behind the head.</summary>
        public void Reset(Vector3 head, Vector3 dir)
        { newest = points.Length - 1; filled = points.Length; laid = false; Bend = 0; for (int i = 0; i < along.Length; i++) along[i] = dir; for (int i = 0; i < points.Length; i++) points[newest - i] = head - dir * (spacing * (i + 1)); }

        /// <summary>Lets a limp body stretch out behind the head, a little more each tick.</summary>
        public void Straighten(Vector3 head, Vector3 dir, float share)
        {
            float first = MathF.Min(spacing * 2, Vector3.Distance(head, points[newest]));
            for (int i = 0; i < points.Length; i++) points[Index(i)] = Vector3.Lerp(Swum(i), head - dir * (first + spacing * i), share);
            filled = points.Length; laid = false;
        }

        /// <summary>One tick of a living animal. A body cannot change sides from one frame to the next, so it needs to know how long the tick was.
        /// The body itself is laid when somebody asks for it: on the server nobody does while nothing is near the animal.</summary>
        public void Follow(MonsterState m, float dt) { timed = true; seconds = MathF.Min(seconds, 1) + dt; Follow(m.Position); laid = false; }

        /// <summary>For those who only know where the head is. Without a clock the body goes straight to where the path wants it.</summary>
        public void Follow(Vector3 head)
        {
            // Usually zero or one new point a tick; the loop covers a rushing head.
            for (int guard = 0; guard < 8; guard++)
            {
                var d = head - points[newest]; float l = d.Length();
                if (l < spacing * 2) return;
                int next = (newest + 1) % points.Length;
                points[next] = points[newest] + d * (spacing / l); newest = next; filled = Math.Min(filled + 1, points.Length); laid = false;
            }
            // Moved further than a body can swim in one tick: it was put here, so start afresh.
            var dir = SimMath.SafeNormalize(head - points[newest], Vector3.UnitZ);
            Reset(head, dir);
        }

        int Index(int i) { int k = newest - i; return k < 0 ? k + points.Length : k; }

        /// <summary>The i-th point swum, newest first; straight on beyond the oldest.</summary>
        Vector3 Swum(int i)
        {
            if (i < filled) return points[Index(i)];
            var last = points[Index(filled - 1)]; return last + SimMath.SafeNormalize(last - points[Index(filled - 2)], -Vector3.UnitZ) * (spacing * (i - filled + 1));
        }

        /// <summary>The path itself, this many metres back from the head; ahead of it, where the head is looking.</summary>
        Vector3 Path(Vector3 head, Vector3 ahead, float metres)
        {
            if (metres <= 0) return head - ahead * metres;
            float first = Vector3.Distance(head, points[newest]); if (metres <= first) return Vector3.Lerp(head, points[newest], metres / first);
            float s = (metres - first) / spacing; int i = (int)s; return Vector3.Lerp(Swum(i), Swum(i + 1), s - i);
        }

        /// <summary>About where the body is, from the path alone and without laying it: enough for animals that push each other aside, which happens all the time.</summary>
        public Vector3 Roughly(Vector3 head, float behind) => Path(head, default, MathF.Max(behind, 0.001f));

        /// <summary>Spine position this many metres behind the head joint, and the way it points (towards the head).</summary>
        public Vector3 At(MonsterState m, float behind, out Vector3 forward) { Frame(m, behind, out var at, out forward, out _, out _); return at; }

        /// <summary>The slice of the body this many metres behind the head joint.</summary>
        public void Frame(MonsterState m, float behind, out Vector3 at, out Vector3 forward, out Vector3 right, out Vector3 up)
        {
            if (!laid || m.Position != laidAt || m.Rotation != laidTurn) Lay(m);
            float s = MathF.Max(behind, 0) / spacing; int last = spine.Length - 1, i = Math.Min((int)s, last - 1); float t = s - i, k = MathF.Min(t, 1);
            forward = SimMath.SafeNormalize(Vector3.Lerp(along[i], along[i + 1], k), along[i]);
            at = t <= 1 ? Vector3.Lerp(spine[i], spine[i + 1], t) : spine[last] - along[last] * ((t - 1) * spacing);
            right = SimMath.SafeNormalize(Vector3.Cross(Vector3.Lerp(back[i], back[i + 1], k), forward), Vector3.UnitX); up = Vector3.Cross(forward, right);
        }

        void Lay(MonsterState m)
        {
            laid = true; laidAt = m.Position; laidTurn = m.Rotation; var def = MonsterTable.Get(m.Kind); int n = spine.Length - 1; var head = m.Position;
            var turn = m.Rotation.LengthSquared() > 1e-6f ? Quaternion.Normalize(m.Rotation) : Quaternion.Identity; var ahead = Vector3.Transform(Vector3.UnitZ, turn); var top = Vector3.Transform(Vector3.UnitY, turn);
            float width = def == null ? spacing * 4 : 2 * def.BodyRadius * MathF.Max(0.01f, m.Scale), round = TightestBend * 1.05f * width, most = spacing / round; DropWhatIsAhead(head, ahead, width);
            float whip = def == null || !timed ? 9 : 2.6f * def.TurnRate * seconds; seconds = 0; int apart = n * most > 3.2f ? (int)(2.4f / most) : n; // only a body this long can meet itself
            var dir = -ahead; spine[0] = head; back[0] = top; Bend = 0; var turned = Vector3.Zero; var before = along[0]; along[0] = ahead;
            for (int i = 0; i < n; i++)
            {
                // The path's own direction over one radius' length: small shoves to the side do not swing the whole animal.
                float s = (i + 0.5f) * spacing; var want = Path(head, ahead, s + round * 0.5f) - Path(head, ahead, s - round * 0.5f); float l = want.Length(); want = l > 1e-3f * round ? want / l : dir;
                if (i >= apart) want = Dodge(i, apart, want, width, turned);
                want = Towards(-Vector3.Lerp(before, along[i + 1], 0.5f), want, whip, out _); before = along[i + 1];
                var next = Towards(dir, want, i == 0 ? most * 0.5f : most, out float by); Bend += by; turned += axis * by;
                spine[i + 1] = spine[i] + next * spacing; if (i > 0) along[i] = -Vector3.Normalize(dir + next); dir = next;
                // The back is handed down from joint to joint, so that no path can wring it, and eases to where the head has its own.
                var up = SimMath.SafeNormalize(back[i] - dir * Vector3.Dot(back[i], dir), top); var level = top - dir * Vector3.Dot(top, dir); float clear = level.LengthSquared();
                if (clear > 0.05f) up = SimMath.SafeNormalize(up + level * (0.25f * clear), up); back[i + 1] = up;
            }
            along[n] = -dir; if (!(spine[n].LengthSquared() < 1e12f)) Reset(head, ahead);
        }

        /// <summary>Shoved backwards, the animal slides back along its own path; it does not turn round into itself.</summary>
        void DropWhatIsAhead(Vector3 head, Vector3 ahead, float width)
        {
            if (Vector3.Dot(points[newest] - head, ahead) <= 0) return;
            for (int i = 1; i < filled - 2; i++)
            {
                var r = Swum(i) - head; float x = Vector3.Dot(r, ahead); if (x > 0) continue;
                if (Vector3.Dot(Swum(i) - Swum(i - 1), ahead) < -0.5f * spacing && r.LengthSquared() - x * x < 1.5f * width * width) { newest = Index(i); filled -= i; }
                return;
            }
        }

        /// <summary>Turns one direction towards another by at most this much. Right about, it keeps to the side it chose last time.</summary>
        Vector3 Towards(Vector3 dir, Vector3 want, float most, out float by)
        {
            dir = SimMath.SafeNormalize(dir, want); float cos = Vector3.Dot(dir, want); axis = Vector3.Cross(dir, want); float sin = axis.Length(); by = MathF.Min(MathF.Atan2(sin, cos), most); if (by < 1e-5f) return dir;
            if (sin > 1e-4f) axis /= sin;
            if (cos < -0.3f)
            {
                if (sin < 0.02f || cos < -0.85f && Vector3.Dot(axis, swing) < 0) axis = SimMath.SafeNormalize(swing - dir * Vector3.Dot(swing, dir), SimMath.SafeNormalize(Vector3.Cross(dir, MathF.Abs(dir.X) < 0.7f ? Vector3.UnitX : Vector3.UnitZ), Vector3.UnitY));
                swing = axis;
            }
            return Vector3.Normalize(dir * MathF.Cos(by) + Vector3.Cross(axis, dir) * MathF.Sin(by));
        }

        /// <summary>A long body that would cross itself passes underneath, or beside itself in an upright loop.</summary>
        Vector3 Dodge(int i, int apart, Vector3 want, float width, Vector3 turned)
        {
            var under = SimMath.SafeNormalize(turned, Vector3.UnitY); if (under.Y > 0.1f) under = -under; var at = spine[i]; var push = Vector3.Zero; float far = 3.2f * width;
            for (int k = i - apart; k >= 0; k--)
            {
                var d = at - spine[k]; float l2 = d.LengthSquared(); if (l2 > far * far) continue;
                float l = MathF.Max(MathF.Sqrt(l2), 1e-3f), w = 1 - l / far; d /= l; if (Vector3.Dot(d, under) > -0.5f) d += under * 1.6f; push += d * (w * w);
            }
            return SimMath.SafeNormalize(want + push * (7 * spacing / width), want);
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
            trail.Frame(m, -bind.Z * m.Scale, out var p, out _, out var right, out var up);
            return p + right * (bind.X * m.Scale) + up * (bind.Y * m.Scale);
        }

        /// <summary>The bind-pose point of a world position near the spine slice at 'slice' metres (bind Z, negative towards the tail).</summary>
        public static Vector3 ToBind(MonsterState m, SwimTrail trail, Vector3 world, float slice)
        {
            float scale = MathF.Max(0.01f, m.Scale);
            if (slice >= -0.05f || trail == null) return Vector3.Transform(world - m.Position, Quaternion.Conjugate(m.Rotation)) / scale;
            trail.Frame(m, -slice * scale, out var p, out var forward, out var right, out var up);
            var d = world - p;
            return new Vector3(Vector3.Dot(d, right) / scale, Vector3.Dot(d, up) / scale, slice + Vector3.Dot(d, forward) / scale);
        }
    }
}
