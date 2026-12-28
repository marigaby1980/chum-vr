using System;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;

namespace Chum.Game
{
    /// <summary>Keyboard and mouse this frame. Buttons are "held"; the body finds the moments they go down.</summary>
    public struct Keys
    {
        public Vector2 Move, Look;      // Look in degrees: right and up positive
        public bool Jump, ClickLeft, ClickRight, Swing, Throw, TriggerRight, TriggerLeft, Pack, Craft, Clap, Turn, Talk;
        public int Holster, Wheel;      // 1..4 while pressed, 0 = none; notches this frame
    }

    /// <summary>
    /// A stand-in for a headset and two hands, so the whole game can be played and tested at a desk. It only moves a head and two palms about:
    /// what they do is decided by the same Hands and Boards as in VR.
    /// </summary>
    public sealed class DesktopBody
    {
        const float WalkSpeed = 3.2f, JumpSpeed = 5f, Arm = 0.42f;
        enum Act : byte { None, Swing, Throw, Clap, Stroke }

        public float Yaw, Pitch;                                    // radians
        public Quaternion HeadRotation => Rot.Yaw(Yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, Pitch);
        /// <summary>Where the crosshair rests on a board, for drawing a finger there.</summary>
        public bool OnBoard { get; private set; }

        Keys was; Act act; float actFor; readonly float[] grip = new float[2], reachOut = new float[2], hang = new float[2]; readonly float[] pressed = { -10, -10 }, wish = { -1, -1 };
        readonly bool[] poke = new bool[2]; readonly float[] reachTo = new float[2]; float thought; bool grounded;

        public void Forget() { act = Act.None; grip[0] = grip[1] = 0; hang[0] = hang[1] = 0; wish[0] = wish[1] = -1; was = default; }

        public void Look(in Keys k)
        {
            Yaw += k.Look.X * MathF.PI / 180; Pitch = Math.Clamp(Pitch - k.Look.Y * MathF.PI / 180, -1.45f, 1.45f);
            if (Yaw > MathF.PI) Yaw -= MathF.PI * 2; if (Yaw < -MathF.PI) Yaw += MathF.PI * 2;
        }

        /// <summary>
        /// New velocity, relative to whatever is underfoot. gap: from the eyes down to solid ground, large when there is none. In the water
        /// the swimming model takes over from here.
        /// </summary>
        public Vector3 Walk(Vector3 velocity, in Keys k, float gap, bool swimming, float dt)
        {
            bool jump = k.Jump && !was.Jump; if (swimming) { grounded = false; return velocity; }
            var want = Vector3.Transform(new Vector3(k.Move.X, 0, k.Move.Y), Rot.Yaw(Yaw)); if (want.LengthSquared() > 1) want = Vector3.Normalize(want); want *= WalkSpeed;
            grounded = gap < Tuning.EyeToFeet + (grounded ? 0.12f : 0.02f) && velocity.Y < 2.5f; float quick = 1 - MathF.Exp(-dt * (grounded ? 12 : 1.5f));
            velocity.X += (want.X - velocity.X) * quick; velocity.Z += (want.Z - velocity.Z) * quick;
            if (!grounded) { velocity.Y -= 9.81f * dt; return velocity; }
            // Legs: a stiff spring that keeps the eyes at standing height, and so walks up steps by itself.
            velocity.Y = jump ? JumpSpeed : Math.Clamp((Tuning.EyeToFeet - gap) * 14, -3, 4); if (jump) grounded = false;
            return velocity;
        }

        /// <summary>For the swimming model: the way this swimmer pushes, and the two-handed slap that throws an ape out of the water.</summary>
        public Vector3 Push(in Keys k) => Vector3.Transform(new Vector3(k.Move.X, 0, k.Move.Y), HeadRotation) + new Vector3(0, k.Jump ? 0.6f : 0, 0);
        public bool Slap(in Keys k) => k.Jump && !was.Jump;

        /// <summary>Fills in head and hands for this frame. Call after the body has moved.</summary>
        public void Pose(BodyPose body, in Keys k, Play play, Boards boards, Hands hands)
        {
            float dt = play.Dt; body.Desktop = true; body.HeadRotation = HeadRotation; body.Heading = Yaw; body.HasAim = true; body.AimFrom = body.Head; body.AimAlong = body.Forward; var along = body.Forward;
            bool live = play.Alive;
            Shortcuts(k, body, play, boards);
            if (act == Act.None && live)
            {
                if (k.Swing && !was.Swing) Start((ItemTable.Get(play.Inv.Hands[1].Id)?.Tool & ToolClass.Paddle) != 0 && play.Inv.Hands[1].Id != ItemId.None && body.Raft != 0 ? Act.Stroke : Act.Swing);
                else if (k.Throw && !was.Throw && !play.Inv.Hands[1].IsEmpty) Start(Act.Throw);
                else if (k.Clap && !was.Clap) Start(Act.Clap);
            }
            var on = boards.Under(body.Head, along, 1.9f * (live ? 1 : 2), out var spot); OnBoard = on != null;
            // Looking for something to take costs a dozen queries, so not every frame.
            if (live && on == null && play.Time - thought > 0.05f) { thought = play.Time; for (int i = 0; i < 2; i++) reachTo[i] = play.Inv.Hands[i].IsEmpty && !hands[i].Fixed ? Search(i, body, play) : reachTo[i] > 0 && hands[i].Fixed ? reachTo[i] : 0; }
            actFor += dt; body.MayClap = act == Act.Clap;

            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1 : 1; ref var input = ref body.Input[i]; input = default; input.Tracked = true; bool click = i == 0 ? k.ClickRight : k.ClickLeft, had = i == 0 ? was.ClickRight : was.ClickLeft, trigger = i == 0 ? k.TriggerLeft : k.TriggerRight;
                bool full = live && (!play.Inv.Hands[i].IsEmpty || hands[i].Fixed); var held = live ? play.Inv.Hands[i] : default; var def = ItemTable.Get(held.Id);
                // Click to take, click again to let go. A click that took nothing opens the hand again by itself.
                if (click && !had) { pressed[i] = play.Time; poke[i] = on != null && !(full && SlotUnder(on, spot)); if (!poke[i] || (on != null && SlotUnder(on, spot))) wish[i] = full ? 0 : 1; }
                // The hand gets there before it closes or opens.
                if (wish[i] >= 0 && play.Time - pressed[i] > 0.06f) { grip[i] = wish[i]; wish[i] = -1; }
                if (grip[i] > 0 && !full && play.Time - pressed[i] > 0.3f) grip[i] = 0; else if (full && play.Time - pressed[i] > 0.3f) grip[i] = 1;
                input.Grip = grip[i]; input.Trigger = trigger ? 1 : 0; input.Primary = i == 1 && k.Turn && held.Id == ItemId.BuildersHammer || i == 0 && k.Turn && held.Id == ItemId.BuildersHammer;

                // At rest the fists hang at the lower edge of the view, thumbs up, tools upright and turned inwards: an axe shows its side and not its back.
                var head = body.HeadRotation; var place = new Vector3(0.24f * side, -0.27f, Arm); float tilt = 0.25f, roll = -side * MathF.PI / 2, inward = 0; bool world = false; var palm = Vector3.Zero;
                bool mouth = trigger && def != null && (def.Use == UseKind.Eat || def.Use == UseKind.Drink || def.Use == UseKind.Regrow || def.Use == UseKind.VoiceBoost);
                float near = 0;
                if (mouth) { palm = BodyZones.Centre(BodyZone.Mouth, body.Head, head); world = true; }
                else if (hands[i].Hanging) { Climb(i, k, dt, hands, ref place); roll = 0; tilt = -0.6f; }
                else if (act == Act.Swing && i == 1) { float t = MathF.Min(1, actFor / 0.17f); place = Vector3.Lerp(new Vector3(0.24f, 0.06f, 0.30f), new Vector3(0.06f, -0.20f, 0.80f), t * t); tilt = -0.5f + t * 2.3f; if (actFor > 0.26f) act = Act.None; }
                else if (act == Act.Throw && i == 1) { float t = MathF.Min(1, actFor / 0.13f); place = Vector3.Lerp(new Vector3(0.24f, 0.05f, -0.15f), new Vector3(0.12f, 0.10f, 1.25f), t); if (t > 0.75f) grip[1] = input.Grip = 0; if (actFor > 0.2f) act = Act.None; }
                else if (act == Act.Clap) { float t = MathF.Min(1, actFor / 0.12f); place = new Vector3(side * (0.42f - 0.40f * t), -0.12f, 0.45f); if (actFor > 0.22f && i == 1) act = Act.None; }
                else if (act == Act.Stroke && i == 1) { float t = MathF.Min(1, actFor / 0.55f); head = Rot.Yaw(Yaw); place = new Vector3(0.55f, -0.35f, 0.75f - 1.15f * t); roll = MathF.PI / 2; tilt = 0; if (t >= 1) act = Act.None; }
                else if (on != null && (i == 1 || play.Time - pressed[0] < 0.3f || (full && SlotUnder(on, spot)))) near = 1;
                else if (reachTo[i] > 0 && (play.Time - pressed[i] < 0.25f || (i == 1 && grip[i] <= 0))) { palm = body.Head + along * reachTo[i]; world = true; roll = 0; tilt = 0; }
                else inward = 0.8f;

                var rotation = head * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -side * inward) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, tilt) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll);
                var target = world ? palm : body.Head + Vector3.Transform(place, head);
                reachOut[i] += ((near > 0 ? 1 : 0) - reachOut[i]) * (1 - MathF.Exp(-dt * 25));
                if (near > 0)
                {
                    // The finger stops short of the board until the click pushes it through.
                    float since = play.Time - pressed[i]; var n = Vector3.Transform(Vector3.UnitZ, on.Rotation); var tip = spot + n * (poke[i] && since > 0.04f && since < 0.14f ? 0.006f : -0.028f);
                    rotation = on.Rotation; target = tip - Vector3.Transform(new Vector3(0, 0, 0.10f), rotation); body.Tip[i] = tip; body.Pinch[i] = spot;
                }
                // A swing has to arrive when it arrives; everything else glides.
                bool exact = near > 0 || act != Act.None || hands[i].Hanging || mouth; var before = body.Palm[i]; var glide = exact || Vector3.DistanceSquared(before, target) > 4 ? target : Vector3.Lerp(before + body.Velocity * dt, target, 1 - MathF.Exp(-dt * 30));
                if (!exact) rotation = Quaternion.Normalize(Quaternion.Slerp(body.Rotation[i], rotation, 1 - MathF.Exp(-dt * 30)));
                body.Palm[i] = glide; body.Rotation[i] = rotation;
                if (near <= 0) { body.Tip[i] = glide + Vector3.Transform(new Vector3(0, 0, 0.10f), rotation); body.Pinch[i] = glide + Vector3.Transform(new Vector3(0, -0.03f, 0.05f), rotation); }
            }
            was = k;
        }

        void Start(Act a) { act = a; actFor = 0; }

        static bool SlotUnder(Board b, Vector3 spot) { var p = b.ToLocal(spot); return b.Id != BoardId.Session && UiHit.Slot(b.List, p.X, p.Y, 0.002f, out _); }

        static float Search(int hand, BodyPose body, Play play)
        {
            float found = 0, best = float.MaxValue;
            for (float t = 0.35f; t < 1.75f; t += 0.14f)
            {
                var me = new Reach { Head = body.Head, HeadRotation = body.HeadRotation, Palm = body.Head + body.Forward * t, Rotation = body.HeadRotation, Player = play.Me.Id, Inventory = play.Inv, Taken = play.Carried.TakenItems };
                var g = GrabPicker.Pick(me, play.World); if (g.Kind == GrabKind.None || g.Kind == GrabKind.Holster || g.Kind == GrabKind.Pack) continue;
                float score = g.Score + t * 0.15f; if (score < best) { best = score; found = t; }
            }
            return found;
        }

        // Hanging from a rim or a ladder, W or Space pulls the body up past the hands.
        void Climb(int i, in Keys k, float dt, Hands hands, ref Vector3 place)
        {
            float h = hang[i]; bool up = k.Jump || k.Move.Y > 0.1f, down = k.Move.Y < -0.1f; if (act != Act.None) act = Act.None;
            h = Math.Clamp(h + (up ? 1.5f : down ? -1.5f : 0) * dt, -0.2f, 1); hang[i] = h;
            place = new Vector3(i == 0 ? -0.18f : 0.18f, 0.12f - 0.85f * MathF.Max(0, h) - 0.3f * MathF.Min(0, h), 0.45f - 0.75f * MathF.Max(0, h - 0.4f));
            if (h >= 1) { grip[i] = 0; hang[i] = 0; pressed[i] = -10; }
        }

        void Shortcuts(in Keys k, BodyPose body, Play play, Boards boards)
        {
            if (!play.Alive) return;
            if (k.Pack && !was.Pack) boards.TogglePack(body);
            if (k.Craft && !was.Craft) { if (boards[BoardId.Craft].Open) boards.ClosePack(); else boards.Show(BoardId.Craft, body); }
            if (k.Wheel != 0 && boards[BoardId.Wheel].Open) { boards.Wheel.Step(k.Wheel > 0 ? 1 : -1); boards[BoardId.Wheel].Redraw(); play.Sound("ui_hover", body.Palm[0], 0.4f); }
            if (k.Holster == 0 || k.Holster == was.Holster) return;
            var slot = SlotRef.OfBelt(k.Holster - 1); var hand = SlotRef.OfHand(Hand.Right); var held = play.Inv.Hands[1]; var there = play.Inv.Belt[k.Holster - 1];
            if (held.IsEmpty && there.IsEmpty) return;
            if (!held.IsEmpty && !InventoryOps.Accepts(slot, held.Id)) { play.Refuse(1, "That does not go there."); return; }
            play.Do(held.IsEmpty ? ClientCommand.Move(slot, hand) : ClientCommand.Move(hand, slot)); play.Sound(held.IsEmpty ? "unstash" : "stash", body.Palm[1], 0.7f); pressed[1] = play.Time - 1; grip[1] = play.Inv.Hands[1].IsEmpty ? 0 : 1;
        }
    }
}
