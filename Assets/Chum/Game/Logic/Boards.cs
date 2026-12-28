using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;

namespace Chum.Game
{
    public enum BoardId : byte { Session, Pack, Craft, Chest, Wheel, Watch, Card, TagLeft, TagRight }

    /// <summary>One hand's relation to one board.</summary>
    public sealed class Finger { public bool Armed; public int Hover, Press; public bool OnSlot; public SlotRef Slot; public void Clear() { Armed = false; Hover = Press = 0; OnSlot = false; } }

    /// <summary>A board in the world. Rotation: the reader looks along its +Z.</summary>
    public sealed class Board
    {
        public readonly BoardId Id;
        public readonly UiDrawList List = new UiDrawList();
        public readonly Finger[] Fingers = { new Finger(), new Finger() };
        public bool Open, Pokeable;
        public float Scale = 1, OpenedAt, Pushed;
        public int WornBy = -1;         // a hand cannot poke what it wears
        public Vector3 Position; public Quaternion Rotation = Quaternion.Identity;
        internal int frame; internal Vector3 localPosition; internal Quaternion localRotation; internal float drawnAt = -10; internal UiInput input; internal string verb, name; internal uint color;

        public Board(BoardId id) { Id = id; }
        public Vector3 ToWorld(Vector3 local) => Position + Vector3.Transform(local * Scale, Rotation);
        public Vector3 ToLocal(Vector3 world) => Vector3.Transform(world - Position, Quaternion.Conjugate(Rotation)) / Scale;
        public bool Covers(Vector3 local, float margin) => MathF.Abs(local.X) <= List.Width / 2 + margin && MathF.Abs(local.Y) <= List.Height / 2 + margin;
        public void Redraw() => drawnAt = -10;
    }

    /// <summary>Every board: when it opens, where it hangs, what a finger does to it, and what it shows.</summary>
    public sealed class Boards
    {
        const int WithPlayer = -1;      // frame of a board that drifts along with a swimmer
        const float Away = 1.35f, Touch = 0.10f;

        public readonly Board[] All = new Board[Enum.GetValues(typeof(BoardId)).Length];
        public Board this[BoardId id] => All[(int)id];
        public readonly PackBoard Pack = new PackBoard(); public readonly CraftBoard Craft; public readonly CraftLedger Ledger = new CraftLedger();
        public readonly SessionBoard Session; public readonly WristWatch Watch = new WristWatch(); public readonly BuildWheel Wheel = new BuildWheel(); public readonly ChestBoard Chest = new ChestBoard();
        public readonly SessionView View = new SessionView();
        public int OpenChest { get; private set; }  // container id, 0 = none
        /// <summary>What the ghost says, for the line under the wheel.</summary>
        public bool Pointing; public RejectReason Verdict;
        /// <summary>Set when a key on the session board asks for something only the game can do.</summary>
        public Action<SessionRequest> Asked;

        public UiPainter Painter => painter;
        readonly Play play; readonly UiPainter painter; readonly List<ClientCommand> moves = new List<ClientCommand>();
        float ledgerAt = -10, peekAt = -10, lessonAt = -10; int peeked; Vector3 cardAt; bool cardPlaced, onWrist, reading;

        public Boards(Play play, UiFontAtlas atlas)
        {
            this.play = play; painter = new UiPainter(atlas); Craft = new CraftBoard(Ledger); Session = new SessionBoard(play.Settings);
            for (int i = 0; i < All.Length; i++) All[i] = new Board((BoardId)i) { Pokeable = i <= (int)BoardId.Wheel || i == (int)BoardId.Card };
            this[BoardId.Session].Scale = SessionBoard.Scale; this[BoardId.Watch].WornBy = 0; this[BoardId.Card].WornBy = 0;
        }

        public bool PackOpen => this[BoardId.Pack].Open || this[BoardId.Craft].Open;

        // ------------------------------------------------------------------ opening and closing

        /// <summary>The fixed place of the session board, from the camp mast.</summary>
        public void Nail(Vector3 at, Quaternion facing) { var b = this[BoardId.Session]; b.Position = at; b.Rotation = facing; b.Open = true; }

        public void TogglePack(BodyPose body) { if (PackOpen) ClosePack(); else Show(BoardId.Pack, body); }

        public void Show(BoardId which, BodyPose body)
        {
            bool swap = PackOpen; var from = this[this[BoardId.Craft].Open ? BoardId.Craft : BoardId.Pack]; var b = this[which];
            if (swap && b != from) { b.frame = from.frame; b.localPosition = from.localPosition; b.localRotation = from.localRotation; b.Position = from.Position; b.Rotation = from.Rotation; from.Open = false; }
            else if (!swap) { Hang(b, body); play.Sound("unstash", body.Head, 0.7f); play.Buzz(2, 0.3f, 0.05f); }
            b.Open = true; b.OpenedAt = play.Time; b.Pushed = 0; b.Redraw(); foreach (var f in b.Fingers) f.Clear();
            ledgerAt = -10;
        }

        public void ClosePack()
        {
            if (!PackOpen && OpenChest == 0) return;
            this[BoardId.Pack].Open = this[BoardId.Craft].Open = false; CloseChest(); play.SoundHere("stash", 0.5f);
        }

        public void ShowChest(int container, BodyPose body)
        {
            if (OpenChest == container) { ClosePack(); return; }
            if (OpenChest != 0) CloseChest();
            OpenChest = container; if (!PackOpen) Show(BoardId.Pack, body); else Hang(this[this[BoardId.Craft].Open ? BoardId.Craft : BoardId.Pack], body);
            var b = this[BoardId.Chest];
            b.List.Begin(ChestBoard.Width, 0.254f); b.Open = true; b.OpenedAt = play.Time; b.Pushed = 0; b.Redraw(); Stack();
        }

        void CloseChest()
        {
            if (OpenChest == 0) return;
            play.Do(ClientCommand.Close(OpenChest)); OpenChest = 0; this[BoardId.Chest].Open = false;
        }

        public void CloseAll() { this[BoardId.Pack].Open = this[BoardId.Craft].Open = this[BoardId.Chest].Open = this[BoardId.Wheel].Open = false; OpenChest = 0; }

        // In front of the face, tilted so that it is square to the eyes, with resting hands below it. Lower when a chest has to go on top. A bench
        // that would cut through it makes it come nearer, though never nearer than an arm can bend, and then climb.
        void Hang(Board b, BodyPose body)
        {
            float ahead = PackBoard.Ahead, up = OpenChest != 0 ? -0.17f : PackBoard.Up; Vector3 at; Quaternion facing;
            for (int i = 0; ; i++)
            {
                at = body.Head + new Vector3(MathF.Sin(body.Heading) * ahead, up, MathF.Cos(body.Heading) * ahead); facing = Rot.Look(at - body.Head, Vector3.UnitY);
                if (i == 6 || Free(at, facing)) break;
                ahead = MathF.Max(0.38f, ahead - 0.06f); up += 0.045f;
            }
            b.frame = body.Raft;
            if (body.Raft == 0 && (body.Wet || body.Velocity.LengthSquared() > 1)) b.frame = WithPlayer;
            if (b.frame == WithPlayer) { b.localPosition = at - body.Head; b.localRotation = facing; }
            else if (b.frame != 0 && play.World.Rafts.TryGetValue(b.frame, out var r)) { b.localPosition = r.ToLocal(at); b.localRotation = Quaternion.Conjugate(r.Rotation) * facing; }
            else { b.frame = 0; b.localPosition = at; b.localRotation = facing; }
            b.Position = at; b.Rotation = facing;
        }

        bool Free(Vector3 at, Quaternion facing)
        {
            foreach (var kv in play.World.Structures)
            {
                var s = kv.Value; var half = s.Kind == StructureKind.Workbench ? new Vector3(0.70f, 0.32f, 0.35f) : s.Kind == StructureKind.Forge ? new Vector3(0.90f, 0.51f, 0.58f) : s.Kind == StructureKind.StashChest ? new Vector3(0.55f, 0.29f, 0.34f) : default;
                if (half.X == 0) continue; var p = play.World.WorldPosition(s); if (Vector3.DistanceSquared(p, at) > 4) continue; var turn = Quaternion.Conjugate(play.World.WorldRotation(s));
                for (int i = 0; i < 15; i++)
                {
                    var v = Vector3.Transform(at + Vector3.Transform(new Vector3((i % 5 - 2) * PackBoard.Width / 4, (i / 5 - 1) * PackBoard.Height / 2, 0), facing) - p, turn);
                    if (MathF.Abs(v.X) < half.X && MathF.Abs(v.Y - half.Y) < half.Y && MathF.Abs(v.Z) < half.Z) return false;
                }
            }
            return true;
        }

        // The chest stands on the upper edge of the pack, square to the same eyes, however many rows it turns out to have.
        void Stack()
        {
            var pack = this[this[BoardId.Craft].Open ? BoardId.Craft : BoardId.Pack]; var c = this[BoardId.Chest]; const float d = 0.53f;
            float lift = MathF.Atan(PackBoard.Height / 2 / d) + 0.02f + MathF.Atan(c.List.Height / 2 / d);
            c.frame = pack.frame; c.localPosition = pack.localPosition + Vector3.Transform(new Vector3(0, MathF.Sin(lift), MathF.Cos(lift) - 1) * d, pack.localRotation);
            c.localRotation = pack.localRotation * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -lift);
        }

        // ------------------------------------------------------------------ each frame

        public void Step(BodyPose body)
        {
            Place(body); Fingers(body); Draw(body);
        }

        void Place(BodyPose body)
        {
            bool live = play.Alive; if (this[BoardId.Chest].Open && PackOpen) Stack();
            for (int i = (int)BoardId.Pack; i <= (int)BoardId.Chest; i++)
            {
                var b = All[i]; if (!b.Open) continue;
                if (!live) { b.Open = false; OpenChest = 0; continue; }
                if (b.frame == 0) { b.Position = b.localPosition; b.Rotation = b.localRotation; }
                else if (b.frame == WithPlayer) { b.Position = body.Head + b.localPosition; b.Rotation = b.localRotation; }
                else
                {
                    if (!play.World.Rafts.TryGetValue(b.frame, out var r)) { ClosePack(); return; }
                    b.Position = r.ToWorld(b.localPosition); b.Rotation = r.Rotation * b.localRotation;
                }
                if (b.Pushed > 0) b.Position += Vector3.Transform(new Vector3(0, 0, b.Pushed), b.Rotation);
                if (Vector3.Distance(b.Position, body.Head) > Away) { ClosePack(); return; } // walked away from it
            }

            // The watch sits on the back of the left wrist, twelve o'clock away from the body.
            var w = this[BoardId.Watch]; w.Open = live && play.HasArm(0);
            var wrist = body.Rotation[0]; var watch = body.Palm[0] + Vector3.Transform(new Vector3(0, 0.034f, -0.105f), wrist);
            w.Position = watch; w.Rotation = wrist * Quaternion.CreateFromRotationMatrix(new Matrix4x4(0, 0, 1, 0, -1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 0, 1));

            var c = this[BoardId.Card]; c.Open = play.Cards.Showing; bool lesson = play.Cards.Lesson;
            // The camp screen has the word while somebody stands before it and reads.
            var camp = this[BoardId.Session]; var toCamp = camp.Position - body.Head; float campFar = toCamp.Length(); reading = camp.Open && campFar < (reading ? 3.4f : 3.0f) && Vector3.Dot(toCamp, body.Forward) > (reading ? 0.72f : 0.80f) * campFar && camp.ToLocal(body.Head).Z < 0;
            if (lesson && reading && !PackOpen) c.Open = false;
            if (c.Open)
            {
                // Over the wrist while you are looking at that; otherwise it comes to where you do look.
                float half = c.List.Height / 2; var at = watch + new Vector3(0, 0.062f + half, 0); var to = at - body.Head;
                onWrist = w.Open && !body.Desktop && to.Length() < 0.95f && Vector3.Dot(Vector3.Normalize(to), body.Forward) > (onWrist ? 0.90f : 0.94f);
                var want = onWrist ? at : Floating(body, half);
                // An open pack would hide it, so it sits on its upper edge; under it when a chest is already up there.
                if (PackOpen) { var b = this[this[BoardId.Craft].Open ? BoardId.Craft : BoardId.Pack]; float edge = PackBoard.Height / 2 + half + 0.018f; want = b.ToWorld(new Vector3(0, OpenChest == 0 ? edge : -edge, -0.012f)); }
                // A lesson says its piece and goes. After that it is where you look for it: in the corner at a desk, at the watch when you raise your wrist.
                else if (lesson && !play.Cards.Step.Call)
                {
                    if (body.Desktop) want = Above(body.Head + Vector3.Transform(new Vector3(-0.46f, 0.29f, 0.62f), body.HeadRotation), body, half);
                    else { want = at; if (w.Open && Raised(watch, w.Rotation, body)) lessonAt = play.Time; else if (play.Time - lessonAt > 0.45f) c.Open = false; }
                }
                if (lesson && (play.Cards.Step.Call || PackOpen)) lessonAt = play.Time;
                cardAt = cardPlaced ? Vector3.Lerp(cardAt, want - body.Head, 1 - MathF.Exp(-play.Dt * 9)) : want - body.Head; cardPlaced = true;
                c.Position = body.Head + cardAt; c.Rotation = Rot.Look(cardAt, Vector3.UnitY);
            }
            else cardPlaced = false;

            // The wheel lies in the free palm while the other hand has a hammer.
            var h = this[BoardId.Wheel]; int hammer = !live ? -1 : play.Inv.Hands[1].Id == ItemId.BuildersHammer ? 1 : play.Inv.Hands[0].Id == ItemId.BuildersHammer ? 0 : -1;
            bool wheel = hammer >= 0 && play.HasArm(1 - hammer) && play.Inv.Hands[1 - hammer].IsEmpty;
            if (wheel && !h.Open) { h.OpenedAt = play.Time; h.Redraw(); }
            h.Open = wheel; if (!wheel) return;
            int palm = 1 - hammer; h.WornBy = palm; var q = body.Rotation[palm];
            // At a desk it floats beside the crosshair and turns with the mouse wheel; nothing there can poke it.
            if (body.Desktop) { h.Position = body.Head + Vector3.Transform(new Vector3(-0.42f, -0.05f, 0.62f), body.HeadRotation); h.Rotation = Rot.Look(h.Position - body.Head, Vector3.Transform(Vector3.UnitY, body.HeadRotation)); return; }
            h.Position = body.Palm[palm] + Vector3.Transform(new Vector3(0, -0.055f, 0.075f), q); h.Rotation = q * Quaternion.CreateFromRotationMatrix(new Matrix4x4(-1, 0, 0, 0, 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 1));
        }

        /// <summary>Where a card floats that comes to the eyes: upright, a little under the middle of the view. It does not follow a look at the feet into the sand, nor lie on the deck.</summary>
        Vector3 Floating(BodyPose body, float half)
        {
            var f = body.Forward; float yaw = f.X * f.X + f.Z * f.Z > 0.04f ? MathF.Atan2(f.X, f.Z) : body.Heading, pitch = Math.Clamp(MathF.Asin(Math.Clamp(f.Y, -1, 1)), -0.42f, 0.45f) - 0.275f, flat = 0.624f * MathF.Cos(pitch);
            return Above(body.Head + new Vector3(MathF.Sin(yaw) * flat, 0.624f * MathF.Sin(pitch), MathF.Cos(yaw) * flat), body, half);
        }

        /// <summary>The same place, but not in the ground.</summary>
        Vector3 Above(Vector3 at, BodyPose body, float half)
        {
            float floor = WorldGen.Height(at.X, at.Z); if (body.Raft != 0 && play.World.Rafts.TryGetValue(body.Raft, out var r)) { var on = r.ToLocal(at); on.Y = 0.12f; floor = MathF.Max(floor, r.ToWorld(on).Y); }
            at.Y = MathF.Max(at.Y, floor + half + 0.05f); return at;
        }

        // The way one looks at a watch: up from the ground, close by, its face towards the eyes.
        static bool Raised(Vector3 watch, Quaternion facing, BodyPose body)
        {
            var to = body.Head - watch; float d = to.Length();
            return d < 0.62f && to.Y < 0.40f && Vector3.Dot(Vector3.Transform(-Vector3.UnitZ, facing), to) > 0.35f * d && Vector3.Dot(body.Forward, to) < -0.6f * d;
        }

        /// <summary>Would this friend stand behind an open board, with nothing but an elbow showing at its edge?</summary>
        public bool Hides(Vector3 friend, BodyPose body)
        {
            if (!PackOpen) return false; var b = this[this[BoardId.Craft].Open ? BoardId.Craft : BoardId.Pack]; var n = Vector3.Transform(Vector3.UnitZ, b.Rotation); var to = friend - body.Head; float along = Vector3.Dot(to, n), t = Vector3.Dot(b.Position - body.Head, n);
            return along > t + 0.15f && t > 0.05f && b.Covers(b.ToLocal(body.Head + to * (t / along)), 0.01f);
        }

        void Fingers(BodyPose body)
        {
            for (int i = 0; i < All.Length; i++)
            {
                var b = All[i]; if (!b.Pokeable) continue;
                for (int hand = 0; hand < 2; hand++)
                {
                    var f = b.Fingers[hand];
                    if (!b.Open || b.WornBy == hand || (body.Desktop && b.Id == BoardId.Wheel) || !body.Input[hand].Tracked || (play.Live && !play.HasArm(hand))) { f.Clear(); continue; }
                    var pinch = b.ToLocal(body.Pinch[hand]);
                    f.OnSlot = b.Id != BoardId.Session && MathF.Abs(pinch.Z * b.Scale) < 0.075f && b.Covers(pinch, 0.01f) && UiHit.Slot(b.List, pinch.X, pinch.Y, 0.005f, out f.Slot);
                    if (!f.OnSlot) f.Slot = default;

                    var tip = b.ToLocal(body.Tip[hand]); float z = tip.Z * b.Scale; // negative = still in front of it
                    if (!b.Covers(tip, 0.012f) || MathF.Abs(z) > Touch * (b.Id == BoardId.Session ? 1.6f : 1)) { bool slot = f.OnSlot; f.Armed = false; f.Hover = f.Press = 0; f.OnSlot = slot; continue; }
                    UiHit.Action(b.List, tip.X, tip.Y, 0.004f, out int action, out bool enabled);
                    if (action != f.Hover) { f.Hover = action; if (action != 0 && enabled && z < 0) { play.Buzz(hand, 0.12f, 0.012f); play.Sound("ui_hover", body.Tip[hand], 0.25f); } }
                    // Only a finger that came from the front pokes, and only once until it has been pulled back out.
                    if (z < -0.010f) { f.Armed = true; f.Press = 0; }
                    else if (z >= 0 && f.Armed && b.OpenedAt + 0.25f < play.Time) { f.Armed = false; f.Press = action; if (action != 0) Poke(b, action, enabled, hand, body); }
                    if (f.Press == 0 && action == 0 && !f.OnSlot) Push(b, hand, body);
                }
            }
        }

        // A bare palm shoved through the slate pushes it away, and far enough away it swings back onto your shoulder.
        void Push(Board b, int hand, BodyPose body)
        {
            if (b.Id < BoardId.Pack || b.Id > BoardId.Chest || !play.Inv.Hands[hand].IsEmpty || body.Input[hand].Grip > 0.4f) return;
            var palm = b.ToLocal(body.Palm[hand]); if (!b.Covers(palm, 0) || palm.Z < 0.015f || palm.Z > 0.16f) return;
            b.Pushed += palm.Z; play.Rumble.Hum(hand, 0.25f);
            if (b.Pushed > 0.15f) ClosePack();
        }

        void Poke(Board b, int action, bool enabled, int hand, BodyPose body)
        {
            if (!enabled && b.Id != BoardId.Craft) { play.Buzz(hand, 0.35f, 0.04f); play.Sound("ui_error", body.Tip[hand], 0.5f); return; }
            play.Buzz(hand, 0.55f, 0.03f); play.Sound("ui_poke", body.Tip[hand], 0.7f); b.Redraw();
            switch (b.Id)
            {
                case BoardId.Session: { var r = Session.Poke(action, View); if (r.Ask != SessionAsk.None) Asked?.Invoke(r); break; }
                case BoardId.Pack: Follow(Pack.Poke(action), hand, body); break;
                case BoardId.Craft: Follow(Craft.Poke(action, play.Inv), hand, body); break;
                case BoardId.Wheel: Wheel.Poke(action); break;
                case BoardId.Card: { ushort recipe = play.Cards.Poke(action); if (recipe != 0) { Craft.Show(RecipeTable.Get(recipe)); Show(BoardId.Craft, body); } break; }
                case BoardId.Chest:
                    if (!play.Carried.Containers.TryGetValue(OpenChest, out var c)) break;
                    moves.Clear(); Chest.Poke(action, c, play.Inv, moves, out bool close);
                    foreach (var m in moves) play.Do(m);
                    if (moves.Count > 0) play.Sound("stash", b.Position);
                    if (close) CloseChest();
                    break;
            }
        }

        void Follow(in BoardResult r, int hand, BodyPose body)
        {
            if (r.Nav == BoardNav.Close) ClosePack(); else if (r.Nav == BoardNav.Craft) Show(BoardId.Craft, body); else if (r.Nav == BoardNav.Pack) Show(BoardId.Pack, body);
            if (r.Refused) play.Refuse(hand, r.Reason, this[BoardId.Craft].Open ? "craft_fail" : "ui_error");
            if (r.HasCommand) { play.Do(r.Command); play.Sound("craft_tick", body.Tip[hand], 0.6f); }
        }

        /// <summary>The inventory slot this hand is over, if any.</summary>
        public bool SlotAt(int hand, out SlotRef slot)
        {
            for (int i = (int)BoardId.Pack; i <= (int)BoardId.Chest; i++) if (All[i].Open && All[i].Fingers[hand].OnSlot) { slot = All[i].Fingers[hand].Slot; return true; }
            slot = default; return false;
        }

        /// <summary>Is this hand busy with a board, so that it should not grab things behind it?</summary>
        public bool Busy(int hand)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Open && All[i].Pokeable && (All[i].Fingers[hand].Hover != 0 || All[i].Fingers[hand].OnSlot)) return true;
            return false;
        }

        /// <summary>First open board a line of sight meets, for playing without hands. at is the point on its face.</summary>
        public Board Under(Vector3 from, Vector3 along, float reach, out Vector3 at)
        {
            Board best = null; at = default;
            for (int i = 0; i < All.Length; i++)
            {
                var b = All[i]; if (!b.Open || !b.Pokeable || b.Id == BoardId.Wheel) continue;
                var n = Vector3.Transform(Vector3.UnitZ, b.Rotation); float facing = Vector3.Dot(along, n); if (facing < 0.05f) continue;
                float t = Vector3.Dot(b.Position - from, n) / facing; if (t < 0 || t > reach) continue;
                var p = from + along * t; if (!b.Covers(b.ToLocal(p), 0.005f)) continue;
                reach = t; best = b; at = p;
            }
            return best;
        }

        // ------------------------------------------------------------------ drawing

        void Draw(BodyPose body)
        {
            if (play.Alive && (PackOpen || this[BoardId.Wheel].Open) && play.Time - ledgerAt > 0.2f)
            {
                ledgerAt = play.Time; var ahead = body.Forward; ahead.Y = 0;
                Ledger.Refresh(play.World, play.Inv, body.Head, SimMath.SafeNormalize(ahead, Vector3.UnitZ));
                // Nobody can count what is in a chest they have not looked into, so have a quiet look.
                if (OpenChest == 0 && Ledger.UnseenChests.Count > 0 && play.Time - peekAt > 1.5f) { peekAt = play.Time; play.Do(ClientCommand.Open(Ledger.UnseenChests[peeked++ % Ledger.UnseenChests.Count])); }
            }
            if (OpenChest != 0 && play.Live && !play.Carried.Containers.ContainsKey(OpenChest) && play.Time - this[BoardId.Chest].OpenedAt > 1.2f) CloseChest();

            for (int i = 0; i < All.Length; i++)
            {
                var b = All[i]; if (!b.Open || b.Id >= BoardId.TagLeft) continue;
                // The camp screen is on wherever you see it from, or its frame stands there empty. Too far off to read, once a second is plenty.
                bool distant = b.Id == BoardId.Session && Vector3.DistanceSquared(b.Position, body.Head) > 144;
                if (b.Id != BoardId.Session && b.Id != BoardId.Card && !play.Live) continue;
                var f = b.Fingers[1].Hover != 0 || b.Fingers[1].OnSlot || b.Fingers[1].Press != 0 ? b.Fingers[1] : b.Fingers[0]; int hand = f == b.Fingers[1] ? 1 : 0;
                var input = new UiInput { Hover = f.Hover, Press = f.Press, HoverSlot = f.OnSlot ? f.Slot : default, Carrying = f.OnSlot && play.Live ? play.Inv.Hands[hand] : default, Time = play.Time, Desktop = body.Desktop };
                bool moved = input.Hover != b.input.Hover || input.Press != b.input.Press || !input.HoverSlot.Equals(b.input.HoverSlot) || !input.Carrying.Equals(b.input.Carrying);
                float every = distant ? 1 : b.Id == BoardId.Watch || b.Id == BoardId.Session ? 0.1f : 0.05f;
                if (!moved && play.Time - b.drawnAt < every) continue;
                b.input = input; b.drawnAt = play.Time;
                switch (b.Id)
                {
                    case BoardId.Session: { float far = Vector3.Distance(b.Position, body.Head); View.Far = far > (View.Far ? 3.8f : 4.3f); } Session.Draw(painter, b.List, input, View); break;
                    case BoardId.Pack: Pack.Draw(painter, b.List, input, play.Inv, play.Me, Ledger.Ready); break;
                    case BoardId.Craft: Craft.Draw(painter, b.List, input, play.Inv, play.Me); break;
                    case BoardId.Chest: if (play.Carried.Containers.TryGetValue(OpenChest, out var c)) Chest.Draw(painter, b.List, input, c); break;
                    case BoardId.Wheel: Wheel.Draw(painter, b.List, input, play.World, play.Inv, body.Head, Pointing, Verdict); break;
                    case BoardId.Watch: Watch.Draw(painter, b.List, input, play.Me, play.World.Hour); break;
                    case BoardId.Card: play.Cards.Draw(painter, b.List, input); break;
                }
            }
        }

        /// <summary>The label at whatever this hand would take. Null verb hides it.</summary>
        public void Tag(int hand, Vector3 at, string verb, string name, uint color, BodyPose body) => Label(this[hand == 0 ? BoardId.TagLeft : BoardId.TagRight], at, verb, name, color, body);

        /// <summary>A small label over a point, always square to the reader and always the same apparent size.</summary>
        public void Label(Board b, Vector3 at, string verb, string name, uint color, BodyPose body)
        {
            b.Open = verb != null; if (!b.Open) return;
            var to = at - body.Head; float d = MathF.Max(0.25f, to.Length()); b.Scale = Math.Clamp(d / 0.55f, 0.8f, 9); b.Position = at + new Vector3(0, 0.075f * MathF.Min(2, b.Scale), 0); b.Rotation = Rot.Look(to, Vector3.UnitY);
            if (b.verb == verb && b.name == name && b.color == color) return;
            b.verb = verb; b.name = name; b.color = color; ItemTag.Draw(painter, b.List, verb, name ?? "", color);
        }
    }
}
