using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Game
{
    /// <summary>One hand as the water feels it.</summary>
    public struct SwimHand
    {
        public Vector3 Position;
        public Vector3 Velocity;    // of the hand itself, without the body's own movement
        public Vector3 Palm;        // unit vector out of the palm
        public bool Present;
    }

    public struct SwimCue
    {
        public float SplashIn;      // m/s straight down when hitting the water, 0 otherwise
        public bool Left;           // out of the water since this frame
        public float StrokeL, StrokeR; // 0..1 how hard each hand is pushing
        public float Breach;        // 0..1 strength of a breach jump that began this frame
    }

    /// <summary>
    /// The body in the water: floats by weight, dragged by water, pushed by palms, and leaps when both hands slap down. The server only
    /// decides whether you are wet and what then comes for you; this uses its rule for being wet, so the two never disagree.
    /// </summary>
    public sealed class SwimModel
    {
        const float Feet = Tuning.EyeToFeet, Top = 0.12f, Gravity = 9.81f;
        const float StrokePower = 0.85f, LinearDrag = 0.9f, SquareDrag = 0.33f, BobDrag = 1.1f;
        const float SlapFrom = 1.5f, SlapFull = 2.7f, SlapEvery = 0.9f, SlapJoin = 0.22f, Airborne = 0.4f;

        public bool Wet { get; private set; }           // the server's rule: hunted when this is true
        public bool HeadUnder { get; private set; }
        public float Submersion { get; private set; }   // 0..1 share of the body under water
        public float Surface { get; private set; }
        public float Depth { get; private set; }
        /// <summary>True while this model, and not ordinary gravity, moves the body.</summary>
        public bool InCharge => Submersion > 0.02f;

        float lastSurface, rise, flyingUntil = -1, slapAt = -10, slapped, slapL, slapR; bool wasWet, wasIn;

        public void Forget() { wasWet = wasIn = Wet = HeadUnder = false; Submersion = 0; flyingUntil = -1; slapAt = -10; rise = 0; }

        /// <summary>Exactly ServerWorld.FeelWater.</summary>
        public static bool IsWet(Vector3 head, float surface, float depth, bool overDeck) => !overDeck && depth > 0.05f && head.Y - SimTuning.WadeBelowHead < surface;

        /// <summary>Upward pull per g of a fully covered body. 1.43 floats with the eyes well clear, 1 hangs in the water, less goes down.</summary>
        public static float Lift(float kg) => MathF.Max(0.86f, 1.43f - 0.43f * kg / Tuning.SinkWeight);

        /// <summary>
        /// Velocity after dt, gravity included while InCharge. push is an extra swimming direction (0..1 long) and slap an extra jump
        /// (0..1), both for playing with a keyboard.
        /// </summary>
        public Vector3 Step(Vector3 head, Vector3 velocity, in SwimHand left, in SwimHand right, float kg, float breachSpeed, float heading, Vector3 current,
            float surface, float depth, bool overDeck, Vector3 push, float slap, float time, float dt, out SwimCue cue)
        {
            cue = default;
            if (dt <= 0) return velocity;
            Depth = depth; Surface = depth > 0 ? surface : -100;
            // How fast the wave under us rises. Only meaningful from one wet frame to the next.
            rise = wasIn ? rise + (Math.Clamp((Surface - lastSurface) / dt, -3, 3) - rise) * MathF.Min(1, dt * 12) : 0; lastSurface = Surface;
            Wet = IsWet(head, Surface, depth, overDeck);
            HeadUnder = depth > 0 && !overDeck && head.Y < Surface - 0.02f;
            Submersion = overDeck || depth <= 0 ? 0 : Math.Clamp((Surface - (head.Y - Feet)) / (Feet + Top), 0, 1);
            if (Wet && !wasWet && velocity.Y < -0.6f) cue.SplashIn = -velocity.Y;
            cue.Left = !Wet && wasWet; wasWet = Wet; wasIn = InCharge;
            if (!InCharge) return velocity;

            // Slapping the water down with both hands. The two hands never land on the same frame, so a second one may still add to the first.
            bool atSurface = head.Y > Surface - 0.42f && head.Y < Surface + 0.75f && Submersion > 0.12f;
            float l = Slap(left, atSurface), r = Slap(right, atSurface), k = atSurface ? slap : 0;
            bool joining = time - slapAt < SlapJoin;
            if (joining || time - slapAt > SlapEvery)
            {
                if (!joining) slapL = slapR = slapped = 0;
                slapL = MathF.Max(slapL, l); slapR = MathF.Max(slapR, r);
                float power = MathF.Min(1, MathF.Max(k, 0.5f * (slapL + slapR)));
                if (power > 0.3f && power > slapped + 0.04f)
                {
                    if (!joining) slapAt = time;
                    // The water pushed back goes one way, you go the other; with no sideways slap you still lean forward a little.
                    if (slapped == 0)
                    {
                        var away = -(left.Present ? left.Velocity : Vector3.Zero) - (right.Present ? right.Velocity : Vector3.Zero); away.Y = 0;
                        var side = SimMath.ClampLength(away * 0.3f, 1.4f) + new Vector3(MathF.Sin(heading), 0, MathF.Cos(heading)) * 0.7f + push * 1.6f;
                        velocity.X = velocity.X * 0.8f + side.X * power; velocity.Z = velocity.Z * 0.8f + side.Z * power;
                    }
                    cue.Breach = power; slapped = power; flyingUntil = time + Airborne;
                    velocity.Y = MathF.Max(velocity.Y, breachSpeed * power - Gravity * (time - slapAt));
                }
            }
            if (time < flyingUntil) { velocity.Y -= Gravity * dt; return velocity; }

            // Weight against lift, and drag against the moving water: the current sideways, the waves up and down (less so deeper down).
            var water = new Vector3(current.X, rise * Math.Clamp(1.2f - (Surface - head.Y) * 0.4f, 0, 1), current.Z);
            velocity.Y += Gravity * (Lift(kg) * Submersion - 1) * dt;
            var rel = velocity - water; float drag = (LinearDrag + SquareDrag * rel.Length()) * Submersion;
            float along = MathF.Exp(-drag * dt), up = MathF.Exp(-(drag + BobDrag * Submersion) * dt);
            rel = new Vector3(rel.X * along, rel.Y * up, rel.Z * along);
            velocity = water + rel + (Push(left, rel, ref cue.StrokeL) + Push(right, rel, ref cue.StrokeR)) * dt;
            if (push != Vector3.Zero) velocity += push * (3.4f * Submersion * dt);
            return velocity;
        }

        float Slap(in SwimHand h, bool atSurface)
        {
            if (!h.Present || !atSurface || h.Position.Y > Surface + 0.22f || h.Position.Y < Surface - 0.5f) return 0;
            return Math.Clamp((-h.Velocity.Y - SlapFrom) / (SlapFull - SlapFrom), 0, 1);
        }

        // A flat palm grips the water, an edge slips through it; that is the whole of swimming.
        Vector3 Push(in SwimHand h, Vector3 bodyThroughWater, ref float stroke)
        {
            if (!h.Present || h.Position.Y > Surface - 0.01f || h.Velocity.LengthSquared() < 0.09f) return Vector3.Zero;
            var v = h.Velocity + bodyThroughWater * 0.5f; float speed = v.Length();
            if (speed < 0.25f) return Vector3.Zero;
            float flat = Vector3.Dot(v / speed, h.Palm), grip = flat > 0 ? 0.25f + 0.75f * flat : 0.22f;
            var a = SimMath.ClampLength(-v * (MathF.Min(speed, 4.5f) * StrokePower * grip), 13);
            stroke = Math.Clamp(a.Length() / 7f, 0, 1);
            return a;
        }
    }
}
