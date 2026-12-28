using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// The arms and legs of half bodies. Nothing holds them up any more: each is two points, the elbow and the wrist or the knee and the ankle, that hang from
    /// the trunk, are left behind when it is thrown about, and are carried by the water. No joint turns further than it did in life.
    /// </summary>
    public sealed class LooseLimbs
    {
        public const int Most = 20;
        public readonly LimbPose[] Poses = new LimbPose[Most];
        readonly Vector3[] at = new Vector3[Most * 4], was = new Vector3[Most * 4]; float time, dt, step;

        // Cosines of how far a joint gives, and which way it is bent in the middle of that: arms forwards, knees backwards.
        const float ShoulderGives = -0.36f, HipGives = 0.55f, ElbowGives = 0.36f, KneeGives = 0.62f, Thick = 0.045f;
        static readonly Vector3 elbowBends = new Vector3(0, 0, 1.25f), kneeBends = new Vector3(0, 0, -0.55f);

        /// <summary>Puts the limbs of a new half where the living body had them. place: where a bone of a player's ape is, null when nobody can say.</summary>
        public void Start(int slot, in Chunk c, int player, Func<int, string, Vector3?> place)
        {
            ref readonly var h = ref HalfBody.Of(c.Mesh);
            for (int k = 0; k < 2; k++)
            {
                ref readonly var l = ref k == 0 ? ref h.First : ref h.Second; int i = slot * 4 + k * 2;
                at[i] = place?.Invoke(player, l.BendBone) ?? World(c, h, l.Bend); at[i + 1] = place?.Invoke(player, l.TipBone) ?? World(c, h, l.Tip); was[i] = at[i]; was[i + 1] = at[i + 1];
            }
            Poses[slot] = LimbPose.Straight;
        }

        static Vector3 World(in Chunk c, in HalfBody.Half h, Vector3 inApe) => c.Position + Vector3.Transform((inApe - h.InApe) * c.Scale, c.Rotation);

        /// <summary>Once per frame, before any <see cref="Swing"/>. step: this frame's length over the last one's.</summary>
        public void Tick(float dt, float step) { this.dt = dt; this.step = step; time += dt; }

        /// <summary>held: teeth have it. still: it has come to rest, and lies as it lies. eye, room: what must stay clear.</summary>
        public void Swing(int slot, in Chunk c, bool held, bool still, IGoreWorld world, Vector3 eye, float room)
        {
            ref readonly var h = ref HalfBody.Of(c.Mesh); ref var p = ref Poses[slot];
            if (still) { Lie(slot * 4, c, h, h.First, p.Upper0, p.Lower0); Lie(slot * 4 + 2, c, h, h.Second, p.Upper1, p.Lower1); return; }
            One(slot * 4, c, h, h.First, held && h.HeldByFirst, world, eye, room, ref p.Upper0, ref p.Lower0); One(slot * 4 + 2, c, h, h.Second, false, world, eye, room, ref p.Upper1, ref p.Lower1);
        }

        void Lie(int i, in Chunk c, in HalfBody.Half h, in HalfBody.Limb l, Quaternion upper, Quaternion lower)
        { var bend = l.Root + Vector3.Transform(l.Bend - l.Root, upper); at[i] = was[i] = World(c, h, bend); at[i + 1] = was[i + 1] = World(c, h, bend + Vector3.Transform(l.Tip - l.Bend, lower)); }

        void One(int i, in Chunk c, in HalfBody.Half h, in HalfBody.Limb l, bool stiff, IGoreWorld world, Vector3 eye, float room, ref Quaternion upper, ref Quaternion lower)
        {
            Vector3 d1 = l.Bend - l.Root, d2 = l.Tip - l.Bend; float l1 = d1.Length(), l2 = d2.Length(); d1 /= l1; d2 /= l2;
            if (stiff)
            {
                // This one is what the teeth have hold of: it goes with them.
                was[i] = at[i]; was[i + 1] = at[i + 1]; at[i] = World(c, h, l.Bend); at[i + 1] = World(c, h, l.Tip); upper = lower = Quaternion.Identity; return;
            }
            for (int k = 0; k < 2; k++)
            {
                var a = at[i + k]; bool wet = a.Y < world.WaterHeight(a.X, a.Z); var v = Limit((a - was[i + k]) * step, 12 * dt) * MathF.Exp((wet ? -2.8f : -0.25f) * dt); was[i + k] = a;
                // A dead arm floats a little, and never quite the way the other one does.
                var pull = wet ? new Vector3(0.22f * MathF.Sin(time * 1.1f + i * 1.7f), l.Arm ? 0.40f : -0.25f, 0.22f * MathF.Cos(time * 0.9f + i * 2.3f)) : new Vector3(0, -9.81f, 0); a += v + pull * (dt * dt);
                if (!wet && world.Sweep(was[i + k], a, Thick, out var on, out var normal, out _)) { a = on + normal * Thick; was[i + k] = Vector3.Lerp(was[i + k], a, 0.5f); }
                at[i + k] = a;
            }
            var back = Quaternion.Conjugate(c.Rotation); float gives = l.Arm ? ShoulderGives : HipGives, bends = l.Arm ? ElbowGives : KneeGives; var mid = Vector3.Normalize(d2 + (l.Arm ? elbowBends : kneeBends)); upper = lower = Quaternion.Identity;
            for (int n = 0; n < 3; n++)
            {
                // From here on in the ape's own space, where its trunk stands still.
                Vector3 r = l.Root, b = Inside(at[i], c, h, back), t = Inside(at[i + 1], c, h, back); Out(ref b, h, l.Arm); Out(ref t, h, l.Arm);
                var way = Cone(Unit(b - r, d1), d1, gives); b = r + way * l1; upper = Between(d1, way); var on = Vector3.Transform(d2, upper); var along = Cone(Unit(t - b, on), Vector3.Transform(mid, upper), bends); t = b + along * l2; lower = Quaternion.Normalize(Between(on, along) * upper);
                at[i] = World(c, h, b); at[i + 1] = World(c, h, t); if (Vector3.DistanceSquared(at[i + 1], eye) > room * room && Vector3.DistanceSquared(at[i], eye) > room * room) break;
                for (int k = 0; k < 2; k++) { var from = at[i + k] - eye; float far = from.Length(); if (far < room && far > 1e-3f) at[i + k] = eye + from * (room / far); }
            }
        }

        static Vector3 Inside(Vector3 at, in Chunk c, in HalfBody.Half h, Quaternion back) => Vector3.Transform(at - c.Position, back) / c.Scale + h.InApe;

        /// <summary>Keeps a point out of the trunk and the head it hangs from.</summary>
        static void Out(ref Vector3 p, in HalfBody.Half h, bool arm)
        {
            if (!arm) return; // a leg is too short to reach its own trunk
            float side = h.InApe.X; var middle = new Vector3(side * 0.8f, side == 0 ? 0.36f : 0.31f, 0); var wide = new Vector3(side == 0 ? 0.16f : 0.10f, side == 0 ? 0.13f : 0.19f, 0.135f) + new Vector3(Thick); Push(ref p, middle, wide); Push(ref p, new Vector3(side * 0.7f, 0.57f, 0.01f), new Vector3(side == 0 ? 0.15f : 0.09f, 0.14f, 0.15f) + new Vector3(Thick));
        }
        static void Push(ref Vector3 p, Vector3 middle, Vector3 wide) { var q = (p - middle) / wide; float far = q.Length(); if (far < 1 && far > 1e-4f) p = middle + q * wide / far; }

        /// <summary>The nearest direction to d that is no further from the middle than its cosine allows.</summary>
        static Vector3 Cone(Vector3 d, Vector3 middle, float cos)
        {
            float c = Vector3.Dot(d, middle); if (c >= cos) return d; var off = d - middle * c; float l = off.Length(); if (l < 1e-4f) { off = Vector3.Cross(middle, MathF.Abs(middle.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX); l = off.Length(); }
            return middle * cos + off * (MathF.Sqrt(1 - cos * cos) / l);
        }

        /// <summary>The shortest turn that takes one direction to another.</summary>
        static Quaternion Between(Vector3 a, Vector3 b) { float w = 1 + Vector3.Dot(a, b); if (w < 1e-4f) return Quaternion.CreateFromAxisAngle(Unit(Vector3.Cross(a, MathF.Abs(a.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX), Vector3.UnitZ), MathF.PI); return Quaternion.Normalize(new Quaternion(Vector3.Cross(a, b), w)); }
        static Vector3 Unit(Vector3 v, Vector3 otherwise) { float l = v.LengthSquared(); return l > 1e-10f && !float.IsInfinity(l) ? v / MathF.Sqrt(l) : otherwise; }
        static Vector3 Limit(Vector3 v, float max) { float l = v.Length(); return l > max ? v * (max / l) : l >= 0 ? v : Vector3.Zero; }
    }
}
