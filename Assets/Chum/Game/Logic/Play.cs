using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;
using Chum.Net;
using Chum.Presentation;

namespace Chum.Game
{
    /// <summary>One tracked hand (or its stand-in) as the controls report it, in tracking space.</summary>
    public struct HandInput
    {
        public bool Tracked;
        public Vector3 Position; public Quaternion Rotation; // palm centre; identity = fingers forward, palm down
        public float Grip, Trigger;
        public Vector2 Stick;
        public bool Primary, Secondary, StickClick;
    }

    /// <summary>The player's body in the world this frame, after locomotion has had its say. Index 0 is the left hand.</summary>
    public sealed class BodyPose
    {
        public Vector3 Head; public Quaternion HeadRotation = Quaternion.Identity;
        public float Heading;
        public readonly Vector3[] Palm = new Vector3[2], Tip = new Vector3[2], Pinch = new Vector3[2]; // Tip = index fingertip, Pinch = where a slot is taken from
        public readonly Quaternion[] Rotation = { Quaternion.Identity, Quaternion.Identity };
        public readonly HandInput[] Input = new HandInput[2];
        public Vector3 Velocity;        // of the body, in the world
        public int Raft;                // the raft it rides, 0 = none
        public bool Wet, HeadUnder, Desktop;
        public Vector3 AimFrom, AimAlong; public bool HasAim; // where the wearer looks when there is no real hand to point with
        public bool MayClap = true;     // at a desk hands meet all the time without meaning to
        public Vector3 Forward => Vector3.Transform(Vector3.UnitZ, HeadRotation);
    }

    /// <summary>A sound and a buzz that belong together. The Unity side plays them.</summary>
    public struct Cue { public string Sound; public Vector3 At; public float Volume, Pitch; public bool InHead; }

    /// <summary>Vibration for both hands: short pulses that fade, over any steady hum.</summary>
    public sealed class Rumble
    {
        struct Pulse { public float Strength, Left, Length; }
        readonly Pulse[] pulses = new Pulse[8]; readonly float[] hum = new float[2];

        /// <summary>hand: 0 left, 1 right, anything else both.</summary>
        public void Hit(int hand, float strength, float seconds)
        {
            if (hand != 1) Put(0, strength, seconds);
            if (hand != 0) Put(1, strength, seconds);
        }

        void Put(int hand, float strength, float seconds)
        {
            int slot = hand * 4; float weakest = float.MaxValue;
            for (int i = hand * 4; i < hand * 4 + 4; i++) { float s = pulses[i].Left <= 0 ? 0 : pulses[i].Strength; if (s < weakest) { weakest = s; slot = i; } }
            if (strength >= weakest) pulses[slot] = new Pulse { Strength = Math.Clamp(strength, 0, 1), Left = seconds, Length = MathF.Max(0.01f, seconds) };
        }

        /// <summary>Lasts for this frame only; call it every frame while it should go on.</summary>
        public void Hum(int hand, float strength) { if (hand != 1) hum[0] = MathF.Max(hum[0], strength); if (hand != 0) hum[1] = MathF.Max(hum[1], strength); }

        public Vector2 Step(float dt)
        {
            float l = hum[0], r = hum[1]; hum[0] = hum[1] = 0;
            for (int i = 0; i < pulses.Length; i++)
            {
                ref var p = ref pulses[i]; if (p.Left <= 0) continue;
                float now = p.Strength * MathF.Min(1, 0.35f + p.Left / p.Length); p.Left -= dt;
                if (i < 4) l = MathF.Max(l, now); else r = MathF.Max(r, now);
            }
            return new Vector2(Math.Clamp(l, 0, 1), Math.Clamp(r, 0, 1));
        }
    }

    /// <summary>What hands and boards share: the session, the inventory as the hands see it, and the ways to answer back.</summary>
    public sealed class Play
    {
        public IClientSession Session;
        public readonly PlayerSettings Settings;
        public readonly InventoryPredictor Carried = new InventoryPredictor();
        public readonly List<Cue> Cues = new List<Cue>();
        public readonly WristCard Cards = new WristCard();
        public readonly Rumble Rumble = new Rumble();
        public float Time, Dt;
        float lastRefusal = -10;

        public Play(PlayerSettings settings) { Settings = settings; }

        public WorldState World => Session.World;
        public PlayerState Me => Session?.LocalPlayer;
        public Inventory Inv => Carried.View;
        /// <summary>In a world, with a body.</summary>
        public bool Live => Session != null && Session.Status == SessionStatus.InGame && Session.LocalPlayer != null;
        public bool Alive => Live && Me.Life == LifeState.Alive;
        public bool HasArm(int hand) => (Me.LostLimbs & (hand == 0 ? LimbFlags.ArmLeft : LimbFlags.ArmRight)) == 0;

        public uint Do(in ClientCommand c) { if (!Live) return 0; uint seq = Session.Send(c); Carried.Sent(seq, c, World, Time); if (seq != 0) Carried.Refresh(Session.Inventory, Session.LastProcessedCommand, World, Time); return seq; }

        public void Sound(string name, Vector3 at, float volume = 1, float pitch = 1) => Cues.Add(new Cue { Sound = name, At = at, Volume = volume, Pitch = pitch });
        public void SoundHere(string name, float volume = 1) => Cues.Add(new Cue { Sound = name, Volume = volume, Pitch = 1, InHead = true });
        public void Buzz(int hand, float strength, float seconds) => Rumble.Hit(hand, strength, seconds);
        public void Tell(in Card card) => Cards.Push(card, Time);

        /// <summary>No, and why. Quiet when the same thing is tried again and again.</summary>
        public void Refuse(int hand, string why, string sound = "ui_error")
        {
            Buzz(hand, 0.5f, 0.05f);
            if (Time - lastRefusal < 0.6f) return;
            lastRefusal = Time; SoundHere(sound, 0.6f);
            if (!string.IsNullOrEmpty(why)) Tell(new Card { Title = "No.", Text = why, Icon = "icon_close", Color = UiTheme.Gold, Seconds = 2.5f, Group = 3 });
        }
    }

    public static class Rot
    {
        /// <summary>The rotation whose +Z is forward and whose +Y is as close to up as it can be.</summary>
        public static Quaternion Look(Vector3 forward, Vector3 up)
        {
            var z = SimMath.SafeNormalize(forward, Vector3.UnitZ); var x = Vector3.Cross(up, z);
            if (x.LengthSquared() < 1e-6f) x = Vector3.Cross(MathF.Abs(z.Y) > 0.9f ? Vector3.UnitZ * -MathF.Sign(z.Y) : Vector3.UnitY, z);
            x = Vector3.Normalize(x); var y = Vector3.Cross(z, x);
            // Matrix4x4 rows are the images of the axes, which is what CreateFromRotationMatrix expects.
            return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
        }
        public static Quaternion Yaw(float radians) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians);

        static readonly Quaternion inLeft = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2), inRight = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);

        /// <summary>
        /// Where a held item sits: its handle (+Y) leaves the fist on the thumb's side, its edge (+Z) looks where the fingers would point, and
        /// it lies against the palm.
        /// </summary>
        public static void InHand(bool left, Vector3 palm, Quaternion hand, out Vector3 position, out Quaternion rotation)
        { position = palm + Vector3.Transform(new Vector3(0, -0.035f, 0), hand); rotation = hand * (left ? inLeft : inRight); }
    }

    /// <summary>Turns the right stick into degrees.</summary>
    public sealed class TurnControl
    {
        bool ready = true;
        public float Step(Vector2 stick, PlayerSettings s, float dt)
        {
            if (s.Turn == TurnMode.Smooth) { float x = MathF.Abs(stick.X) < 0.2f ? 0 : (stick.X - MathF.Sign(stick.X) * 0.2f) / 0.8f; return x * s.SmoothSpeed * dt; }
            if (MathF.Abs(stick.X) < 0.45f) { ready = true; return 0; }
            if (!ready || MathF.Abs(stick.X) < 0.7f || MathF.Abs(stick.X) < MathF.Abs(stick.Y)) return 0;
            ready = false; return MathF.Sign(stick.X) * s.SnapDegrees;
        }
    }

    /// <summary>
    /// Dark edges while something other than your own hands moves the picture. Quick to come, slow to go, and never there while you are
    /// holding on to solid things.
    /// </summary>
    public sealed class Blinkers
    {
        public float Now { get; private set; }
        /// <summary>carrier = speed of the raft underfoot; adrift = own speed relative to it; hands = something is being held or pushed; turning in degrees a second.</summary>
        public float Step(int setting, float carrier, float adrift, bool hands, float turning, bool dragged, float dt)
        {
            float want = Math.Clamp((carrier - 1.5f) / 6f, 0, 0.45f);
            if (!hands) want = MathF.Max(want, Math.Clamp((adrift - 2.5f) / 6f, 0, 0.8f));
            if (MathF.Abs(turning) > 5) want = MathF.Max(want, 0.65f);
            if (dragged) want = MathF.Max(want, 0.62f); // more would hide what is eating you
            want *= setting == 0 ? 0 : setting == 1 ? 0.55f : 1;
            Now += (want - Now) * (1 - MathF.Exp(-dt * (want > Now ? 10 : 3)));
            return Now < 0.01f ? 0 : Now;
        }
    }
}
