using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;

namespace Chum.Game
{
    /// <summary>One hand and what it is up to.</summary>
    public sealed class Grip
    {
        public readonly int Index;              // 0 left, 1 right
        public bool Closed;                     // fingers shut, after the "press again to let go" option
        public GrabTarget Target;               // what it would take now
        public GrabTarget Held;                 // something fixed it is holding: a rim, a ladder, a lever, a friend
        public readonly HandMotion Motion = new HandMotion(); public readonly SwingDetector Swing = new SwingDetector();
        public float ThrownAt = -10;            // for the views: an item has just left this hand

        internal bool shut, trigger, primary, secondary;
        internal bool triggerEdge, primaryEdge, secondaryEdge;
        internal Vector3 anchor; internal float start, sent, sentAt = -10; internal Vector3 grabbedAt;
        internal float mouthSince = -1, eatAgainAt, reelAt, strokeAt, tagAt; internal Vector3 blade; internal bool bladeKnown; internal GrabTarget felt;

        public Grip(int index) { Index = index; }
        public bool Fixed => Held.Kind != GrabKind.None;
        /// <summary>Holding on to something that carries the body.</summary>
        public bool Hanging => Held.Kind == GrabKind.Edge || Held.Kind == GrabKind.Ladder || Held.Kind == GrabKind.Pole || Held.Kind == GrabKind.Friend;
    }

    /// <summary>
    /// Everything two hands do to the world: grab, throw, stow, swing, smash things together, build, paddle, climb, eat. Plain arithmetic
    /// on the world state; the server has the last word on all of it.
    /// </summary>
    public sealed class Hands
    {
        public readonly Grip Left = new Grip(0), Right = new Grip(1);
        public Grip this[int i] => i == 0 ? Left : Right;
        public Ghost Ghost;                     // what the hammer shows
        public RecipeDef SmashHint;             // what knocking both hands together would make
        /// <summary>The bent shape of an animal's body, by monster id.</summary>
        public SwimTrail TrailOf(int monster) => trails.TryGetValue(monster, out var t) ? t : null;

        readonly Play play; readonly Boards boards; readonly SmashDetector smash = new SmashDetector(); readonly ShakeDetector shake = new ShakeDetector();
        readonly Dictionary<int, SwimTrail> trails = new Dictionary<int, SwimTrail>(); readonly List<int> scratch = new List<int>(); readonly List<ClientCommand> moves = new List<ClientCommand>();
        float turn, hintAt; string lastWrong; float wrongAt = -10;

        public Hands(Play play, Boards boards) { this.play = play; this.boards = boards; }

        public void Forget()
        {
            for (int i = 0; i < 2; i++) { var g = this[i]; g.Held = g.Target = default; g.Motion.Forget(); g.Swing.Forget(); g.bladeKnown = false; g.mouthSince = -1; }
            smash.Forget(); Ghost = default; SmashHint = null; trails.Clear();
        }

        // ------------------------------------------------------------------ holding on

        /// <summary>
        /// While a hand holds on to something solid the body follows it: how far the body has to move this frame for the hand to stay put.
        /// </summary>
        public bool Climb(BodyPose body, out Vector3 move, out Vector3 solidSpeed)
        {
            move = solidSpeed = default; if (!play.Alive) return false;
            int n = 0;
            for (int i = 0; i < 2; i++)
            {
                var g = this[i]; if (!g.Hanging) continue;
                if (!Anchor(g, out var at, out var speed)) { g.Held = default; continue; }
                var d = at - body.Palm[i]; if (d.Length() > 1.2f) { g.Held = default; play.Buzz(i, 0.4f, 0.05f); continue; } // torn off
                move += d; solidSpeed += speed; n++;
            }
            if (n == 0) return false;
            move /= n; solidSpeed /= n; return true;
        }

        bool Anchor(Grip g, out Vector3 at, out Vector3 speed)
        {
            var w = play.World; at = speed = default;
            switch (g.Held.Kind)
            {
                case GrabKind.Edge: if (!w.Rafts.TryGetValue(g.Held.Id, out var r)) return false; at = r.ToWorld(g.anchor); speed = SpeedOf(r, at); return true;
                case GrabKind.Ladder: case GrabKind.Pole:
                    if (!w.Structures.TryGetValue(g.Held.Id, out var s)) return false;
                    at = w.WorldPosition(s) + Vector3.Transform(g.anchor, w.WorldRotation(s)); if (s.RaftId != 0 && w.Rafts.TryGetValue(s.RaftId, out var on)) speed = SpeedOf(on, at); return true;
                case GrabKind.Friend:
                    if (!w.Players.TryGetValue((byte)(g.Held.Id / 2), out var p) || p.Life != LifeState.Alive) return false;
                    at = (g.Held.Id & 1) == 0 ? p.Pose.HandL : p.Pose.HandR; speed = p.Pose.Velocity; return true;
            }
            return false;
        }
        static Vector3 SpeedOf(RaftState r, Vector3 at) => r.Velocity + Vector3.Cross(r.AngularVelocity, at - r.Position);

        // ------------------------------------------------------------------ each frame

        public void Step(BodyPose body)
        {
            if (!play.Alive) { Forget(); return; }
            Trails(); Ghost = default; bool toggle = play.Settings.GripToggle && !body.Desktop;
            for (int i = 0; i < 2; i++)
            {
                var g = this[i]; var input = body.Input[i];
                if (!input.Tracked || !play.HasArm(i)) { g.Held = g.Target = default; g.Swing.Forget(); g.Motion.Forget(); g.shut = g.trigger = g.primary = g.secondary = false; boards.Tag(i, default, null, null, 0, body); continue; }
                g.Motion.Add(body.Palm[i], body.Rotation[i], play.Time);
                bool was = g.shut; g.shut = input.Grip > (was ? 0.35f : 0.55f); bool down = g.shut && !was, up = !g.shut && was;
                bool t = input.Trigger > (g.trigger ? 0.35f : 0.6f); g.triggerEdge = t && !g.trigger; g.trigger = t;
                g.primaryEdge = input.Primary && !g.primary; g.primary = input.Primary; g.secondaryEdge = input.Secondary && !g.secondary; g.secondary = input.Secondary;
                Aim(g, body);
                bool full = g.Fixed || !play.Inv.Hands[i].IsEmpty;
                if (toggle) { if (down) { if (full) LetGo(g, body); else Take(g, body); } }
                else if (down && !full) Take(g, body);
                else if (up && full) LetGo(g, body);
                g.Closed = toggle ? g.shut || g.Fixed || !play.Inv.Hands[i].IsEmpty : g.shut;
                if (g.Held.Kind == GrabKind.Structure) Work(g, body);
            }
            for (int i = 0; i < 2; i++) if (body.Input[i].Tracked && play.HasArm(i)) { Fingers(this[i], body); Tether(this[i], body); Paddle(this[i], body); Strike(this[i], body); }
            Together(body); Hammer(body);
            if (play.Me.GrabbedBy != 0)
            {
                float s = shake.Step(Left.Motion.Velocity() - body.Velocity, Right.Motion.Velocity() - body.Velocity, play.Time);
                if (s > 0) { play.Do(ClientCommand.ShakeFree(s)); play.Buzz(2, 0.7f, 0.05f); }
            }
        }

        // Every animal's bent body, rebuilt here the way the server builds it, so that blows land where they are seen to.
        float trailed;
        void Trails()
        {
            float dt = Math.Clamp(play.Time - trailed, 0, 0.1f); trailed = play.Time;
            foreach (var kv in play.World.Monsters)
            {
                var m = kv.Value; var def = MonsterTable.Get(m.Kind); if (def == null) continue;
                if (!trails.TryGetValue(kv.Key, out var t)) { trails[kv.Key] = t = SwimTrail.Of(def, m.Scale); t.Reset(m.Position, Vector3.Transform(Vector3.UnitZ, m.Rotation)); }
                t.Follow(m, dt);
            }
            if (trails.Count <= play.World.Monsters.Count) return;
            scratch.Clear(); foreach (var kv in trails) if (!play.World.Monsters.ContainsKey(kv.Key)) scratch.Add(kv.Key);
            foreach (int id in scratch) trails.Remove(id);
        }

        // ------------------------------------------------------------------ reaching

        void Aim(Grip g, BodyPose body)
        {
            int i = g.Index; var held = play.Inv.Hands[i]; g.Target = default;
            if (!g.Fixed && !boards.Busy(i))
            {
                bool other = !play.Inv.Hands[1 - i].IsEmpty; Vector3 near = default;
                if (other) Shaft(1 - i, body, out var a, out var b, body.Palm[i], out near);
                var me = new Reach { Head = body.Head, HeadRotation = body.HeadRotation, Palm = body.Palm[i], Rotation = body.Rotation[i], Player = play.Me.Id, Inventory = play.Inv, Taken = play.Carried.TakenItems, OtherHolds = other && held.IsEmpty, OtherNearest = near };
                var t = GrabPicker.Pick(me, play.World);
                // A full hand only cares for more of the same, and a trigger pull picks that up.
                if (!held.IsEmpty && !(t.Kind == GrabKind.Item && play.World.Items.TryGetValue(t.Id, out var more) && InventoryOps.CanStack(held, more.Stack) && held.Count < InventoryOps.MaxStack(held.Id))) t = default;
                g.Target = t;
            }
            if (!g.Target.Is(g.felt)) { g.felt = g.Target; g.tagAt = play.Time; if (g.Target.Kind != GrabKind.None && !g.shut) play.Buzz(i, 0.15f, 0.015f); }
            Label(g, body);
        }

        void Label(Grip g, BodyPose body)
        {
            string verb = null, name = null; uint color = UiTheme.Bone; var t = g.Target; var w = play.World; var at = t.Point;
            // Labels wait a moment, or they flicker by whenever a hand passes something while walking on it.
            bool calm = play.Time - g.tagAt > 0.12f && body.Velocity.LengthSquared() < 9;
            if (calm && (!g.shut || play.Inv.Hands[g.Index].IsEmpty == false))
                switch (t.Kind)
                {
                    case GrabKind.Item: if (w.Items.TryGetValue(t.Id, out var item)) { verb = "Take"; name = NameOf(item.Stack); } break;
                    case GrabKind.Container: if (w.Items.TryGetValue(t.Id, out var box)) { verb = "Open"; name = box.ContainerKind == ContainerKind.ChumBag ? "Chum Bag" : box.ContainerKind == ContainerKind.FlotsamBarrel ? "Barrel" : "Crate"; color = UiTheme.Gold; } break;
                    case GrabKind.Node: verb = "Pull"; name = NodeTable.Get(WorldGen.Nodes[t.Id].Kind).Name; break;
                    case GrabKind.Coconut: verb = "Pick"; name = "Coconut"; break;
                    case GrabKind.OtherHand: verb = "Take"; name = NameOf(play.Inv.Hands[1 - g.Index]); break;
                    case GrabKind.Holster: verb = "Draw"; name = NameOf(play.Inv.Belt[t.Id]); at = body.Head + Vector3.Transform(new Vector3(0, -0.28f, 0.5f), body.HeadRotation); break;
                    case GrabKind.Friend: if (w.Players.TryGetValue((byte)(t.Id / 2), out var p)) { verb = "Hold on to"; name = p.Name; } break;
                    case GrabKind.Structure:
                        if (w.Structures.TryGetValue(t.Id, out var s) && Lever.Of(s.Kind, out var lever))
                        {
                            verb = lever.Verb; name = lever.Name;
                            if (verb == "Light" && s.Active) verb = "Put out"; if (s.Kind == StructureKind.Anchor) verb = Anchored(s) ? "Raise" : "Drop"; if (s.Kind == StructureKind.RainCatcher && s.ValueA <= 0.02f) { verb = "Empty"; color = UiTheme.Muted; }
                        }
                        break;
                }
            var held = play.Inv.Hands[g.Index];
            if (verb == null && !held.IsEmpty && calm && Feeds(held, body.Palm[g.Index], out var into, out int action)) { verb = action == 5 ? "Load" : action == 8 ? "Offer to" : "Let go to feed"; name = StructureTable.Get(into.Kind).Name; at = body.Palm[g.Index]; color = UiTheme.Teal; }
            boards.Tag(g.Index, at, verb, name, color, body);
        }

        static string NameOf(in ItemStack s) { var d = ItemTable.Get(s.Id); return d == null ? "" : s.Count > 1 ? d.Name + " ×" + s.Count : d.Name; }
        bool Anchored(StructureState s) => s.RaftId != 0 && play.World.Rafts.TryGetValue(s.RaftId, out var r) && r.AnchorDown;

        void Take(Grip g, BodyPose body)
        {
            int i = g.Index; var hand = SlotRef.OfHand((Hand)i); var w = play.World;
            if (boards.SlotAt(i, out var slot))
            {
                var there = InventoryOps.Get(play.Inv, slot, play.Carried.Containers); if (there.IsEmpty) return;
                play.Do(ClientCommand.Move(slot, hand, g.trigger && there.Count > 1 ? (there.Count + 1) / 2 : 0)); play.Sound("unstash", body.Palm[i], 0.8f); play.Buzz(i, 0.5f, 0.04f); return;
            }
            var t = g.Target;
            if (Rope(i) is TetherState rope && (t.Kind == GrabKind.Structure || t.Kind == GrabKind.Pole)) { play.Do(ClientCommand.TieTether(rope.Id, t.Id)); play.Sound("rope_creak", body.Palm[i]); play.Buzz(i, 0.6f, 0.06f); return; }
            switch (t.Kind)
            {
                case GrabKind.None: return;
                case GrabKind.Item: play.Do(ClientCommand.PickUp(t.Id, (Hand)i)); break;
                case GrabKind.Container: if (w.Items.TryGetValue(t.Id, out var box)) { boards.ShowChest(box.ContainerId, body); play.Do(ClientCommand.Open(box.ContainerId)); } break;
                case GrabKind.Node: case GrabKind.Coconut: play.Do(ClientCommand.PullNode(t.Id, (Hand)i)); play.Sound(t.Kind == GrabKind.Node ? "pull_fiber" : "pickup", body.Palm[i], 0.8f); break;
                case GrabKind.OtherHand: { int n = play.Inv.Hands[1 - i].Count; play.Do(ClientCommand.Move(SlotRef.OfHand((Hand)(1 - i)), hand, n > 1 && (g.trigger || this[1 - i].trigger) ? (n + 1) / 2 : 0)); break; }
                case GrabKind.Holster: play.Do(ClientCommand.Move(SlotRef.OfBelt(t.Id), hand)); play.Sound("unstash", body.Palm[i], 0.7f); break;
                case GrabKind.Pack: boards.TogglePack(body); break;
                case GrabKind.Structure: if (w.Structures.TryGetValue(t.Id, out var s)) Seize(g, s, body); break;
                default:
                    g.Held = t; g.anchor = t.Kind == GrabKind.Edge ? w.Rafts[t.Id].ToLocal(body.Palm[i]) : t.Kind == GrabKind.Friend ? default : Vector3.Transform(body.Palm[i] - w.WorldPosition(w.Structures[t.Id]), Quaternion.Conjugate(w.WorldRotation(w.Structures[t.Id])));
                    play.Sound("hand_slap_wood", body.Palm[i], 0.5f); break;
            }
            play.Buzz(i, 0.5f, 0.04f);
        }

        // ------------------------------------------------------------------ letting go

        void LetGo(Grip g, BodyPose body)
        {
            int i = g.Index; var hand = SlotRef.OfHand((Hand)i);
            if (g.Fixed)
            {
                if (g.Held.Kind == GrabKind.Structure && play.World.Structures.TryGetValue(g.Held.Id, out var s) && s.Kind == StructureKind.Ballista) play.Do(ClientCommand.Interact(s.Id, 6, 0, (Hand)i));
                g.Held = default; return;
            }
            var held = play.Inv.Hands[i]; if (held.IsEmpty) return;
            if (boards.SlotAt(i, out var slot)) { Put(g, slot, held, body, true); return; }
            // A quick movement is a throw, wherever the hand happens to be when it opens.
            var speed = g.Motion.Throw(out _); bool thrown = (speed - body.Velocity).Length() > 1.8f;
            if (!thrown)
            {
                var zone = BodyZones.At(body.Palm[i], body.Head, body.HeadRotation, 0.02f); int belt = BodyZones.BeltSlot(zone);
                if (belt >= 0 && InventoryOps.Accepts(SlotRef.OfBelt(belt), held.Id)) { Put(g, SlotRef.OfBelt(belt), held, body, false); return; }
                if (belt >= 0 || zone == BodyZone.Pack || zone == BodyZone.Pocket)
                {
                    moves.Clear();
                    if (InventoryPredictor.Stow(play.Inv, (Hand)i, moves)) { foreach (var m in moves) play.Do(m); play.Sound("stash", body.Palm[i], 0.8f); play.Buzz(i, 0.5f, 0.05f); if (play.Inv.Hands[i].IsEmpty) return; }
                    play.Refuse(i, "Your pack is full.");
                }
                if (Feeds(held, body.Palm[i], out var into, out int action)) { play.Do(ClientCommand.Interact(into.Id, action, 0, (Hand)i)); play.Buzz(i, 0.6f, 0.06f); return; }
            }
            Rot.InHand(i == 0, body.Palm[i], body.Rotation[i], out var at, out var rotation);
            if (speed.Length() > SimTuning.ThrowSpeedMax) speed *= SimTuning.ThrowSpeedMax / speed.Length();
            play.Do(ClientCommand.Drop((Hand)i, at, rotation, speed)); g.ThrownAt = play.Time; g.Swing.Forget();
            if (thrown) { play.Sound("throw_whoosh", at, Math.Clamp(speed.Length() / 12, 0.2f, 1)); play.Buzz(i, 0.35f, 0.04f); } else play.Buzz(i, 0.15f, 0.02f);
        }

        void Put(Grip g, SlotRef slot, in ItemStack held, BodyPose body, bool onBoard)
        {
            if (!InventoryOps.Accepts(slot, held.Id)) { play.Refuse(g.Index, slot.Area == SlotArea.Worn ? "That is not something you wear there." : "That does not go there."); return; }
            play.Do(ClientCommand.Move(SlotRef.OfHand((Hand)g.Index), slot, onBoard && g.trigger && held.Count > 1 ? (held.Count + 1) / 2 : 0));
            play.Sound("stash", body.Palm[g.Index], 0.8f); play.Buzz(g.Index, 0.5f, 0.05f);
        }

        /// <summary>Does something close by take what this hand holds: fuel for a fire, a bolt for the ballista, the heart for the idol?</summary>
        bool Feeds(in ItemStack held, Vector3 palm, out StructureState into, out int action)
        {
            into = null; action = 0; var def = ItemTable.Get(held.Id); if (def == null) return false;
            foreach (var kv in play.World.Structures)
            {
                var s = kv.Value; int a = 0;
                if ((s.Kind == StructureKind.Campfire || s.Kind == StructureKind.Forge || s.Kind == StructureKind.LanternPost) && def.FuelSeconds > 0) a = 2;
                else if (s.Kind == StructureKind.Ballista && (held.Id == ItemId.BallistaBolt || held.Id == ItemId.Harpoon || held.Id == ItemId.IronHarpoon)) a = 5;
                else if (s.Kind == StructureKind.Idol && held.Id == ItemId.LeviathanHeart) a = 8;
                if (a == 0) continue;
                float reach = a == 8 ? 1.3f : 0.75f; if (Vector3.DistanceSquared(play.World.WorldPosition(s) + new Vector3(0, a == 2 ? 0.3f : 0.8f, 0), palm) > reach * reach) continue;
                into = s; action = a; return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ levers

        void Seize(Grip g, StructureState s, BodyPose body)
        {
            var hand = (Hand)g.Index; var local = Local(s, body.Palm[g.Index]);
            switch (s.Kind)
            {
                case StructureKind.StashChest: boards.ShowChest(s.ContainerId, body); play.Do(ClientCommand.Open(s.ContainerId)); return;
                case StructureKind.Anchor: play.Do(ClientCommand.Interact(s.Id, 4, 0, hand)); return;
                case StructureKind.RainCatcher: play.Do(ClientCommand.Interact(s.Id, 7, 0, hand)); return;
                case StructureKind.Campfire: case StructureKind.Forge: case StructureKind.LanternPost: play.Do(ClientCommand.Interact(s.Id, s.Active ? 0 : 1, 0, hand)); return;
                case StructureKind.Ballista: play.Do(ClientCommand.Interact(s.Id, 6, 0, hand)); break;
                case StructureKind.Mast: g.start = play.World.Rafts.TryGetValue(s.RaftId, out var r) ? r.SailSet : 0; break;
                case StructureKind.Rudder: g.start = play.World.Rafts.TryGetValue(s.RaftId, out var q) ? q.Rudder : 0; break;
                default: return;
            }
            g.Held = g.Target; g.grabbedAt = local; g.sent = g.start; g.sentAt = play.Time;
        }

        Vector3 Local(StructureState s, Vector3 world) => Vector3.Transform(world - play.World.WorldPosition(s), Quaternion.Conjugate(play.World.WorldRotation(s)));

        void Work(Grip g, BodyPose body)
        {
            if (!play.World.Structures.TryGetValue(g.Held.Id, out var s)) { g.Held = default; return; }
            var local = Local(s, body.Palm[g.Index]); var moved = local - g.grabbedAt;
            if (moved.Length() > 1.5f) { LetGo(g, body); return; }
            float since = play.Time - g.sentAt;
            if (s.Kind == StructureKind.Ballista)
            {
                var way = body.HasAim ? Vector3.Transform(body.AimAlong, Quaternion.Conjugate(play.World.WorldRotation(s))) : new Vector3(0, 0.85f, 0) - local;
                if (since > 0.066f) { play.Do(ClientCommand.AimBallista(s.Id, MathF.Atan2(way.X, way.Z), MathF.Atan2(way.Y, MathF.Sqrt(way.X * way.X + way.Z * way.Z)))); g.sentAt = play.Time; }
                if (g.triggerEdge) { play.Do(ClientCommand.FireBallista(s.Id)); play.Buzz(2, 1, 0.15f); }
                return;
            }
            // Pulling the rope down hoists the sail. The tiller points aft, so its left is the raft's right.
            bool sail = s.Kind == StructureKind.Mast; float want = sail ? Math.Clamp(g.start - moved.Y / 0.8f, 0, 1) : Math.Clamp(g.start - moved.X / 0.4f, -1, 1);
            if (MathF.Abs(want - g.sent) < 0.03f || since < 0.11f) return;
            play.Do(ClientCommand.Interact(s.Id, 3, want, (Hand)g.Index)); if ((int)(want * 8) != (int)(g.sent * 8)) { play.Buzz(g.Index, 0.3f, 0.03f); play.Sound("rope_creak", body.Palm[g.Index], 0.35f); }
            g.sent = want; g.sentAt = play.Time;
        }

        // ------------------------------------------------------------------ fingers, mouth and rope

        void Fingers(Grip g, BodyPose body)
        {
            int i = g.Index; var held = play.Inv.Hands[i]; var slot = SlotRef.OfHand((Hand)i);
            if (g.primaryEdge) { if (held.Id == ItemId.BuildersHammer) { turn += MathF.PI / 4; play.Buzz(i, 0.25f, 0.02f); play.Sound("ui_hover", body.Palm[i], 0.5f); } else boards.TogglePack(body); }
            if (held.IsEmpty) { g.mouthSince = -1; return; }
            var def = ItemTable.Get(held.Id); if (def == null) return;

            bool swallow = def.Use == UseKind.Eat || def.Use == UseKind.Drink || def.Use == UseKind.Regrow;
            if (swallow && BodyZones.AtMouth(body.Palm[i], body.Head, body.HeadRotation))
            {
                if (g.mouthSince < 0) g.mouthSince = play.Time;
                if (play.Time - g.mouthSince > 0.25f && play.Time > g.eatAgainAt) { g.eatAgainAt = play.Time + 0.9f; play.Do(ClientCommand.Use(slot)); play.Buzz(i, 0.6f, 0.12f); }
            }
            else g.mouthSince = -1;
            if (!g.triggerEdge || boards.Busy(i) || held.Id == ItemId.BuildersHammer) return;
            if (g.Target.Kind == GrabKind.Item) { play.Do(ClientCommand.PickUp(g.Target.Id, (Hand)i)); play.Buzz(i, 0.5f, 0.04f); return; }
            if (swallow) { play.Refuse(i, "Hold it to your mouth."); return; }
            if (def.Use != UseKind.None) { play.Do(ClientCommand.Use(slot)); play.Buzz(i, 0.5f, 0.05f); return; }
            // A worn tool next to a workbench gets mended.
            if (def.MaxDurability > 0 && held.Durability < def.MaxDurability && CraftingRules.FindStation(play.World, Station.Workbench, body.Head) != null) { play.Do(ClientCommand.Use(slot)); play.Buzz(i, 0.4f, 0.05f); }
        }

        TetherState Rope(int hand) { foreach (var kv in play.World.Tethers) if (kv.Value.Player == play.Me.Id && (int)kv.Value.Hand == hand && kv.Value.TiedToStructure == 0) return kv.Value; return null; }

        void Tether(Grip g, BodyPose body)
        {
            var rope = Rope(g.Index); if (rope == null) return;
            if (rope.Tension01 > 0.1f) play.Rumble.Hum(g.Index, 0.15f + rope.Tension01 * 0.7f);
            if (g.trigger && play.Time - g.reelAt >= 0.2f) { g.reelAt = play.Time; play.Do(ClientCommand.Reel(rope.Id, 0.7f)); play.Sound("rope_creak", body.Palm[g.Index], 0.4f); }
            if (g.secondaryEdge) { play.Do(ClientCommand.CutTether(rope.Id)); play.Buzz(g.Index, 0.5f, 0.05f); }
        }

        // ------------------------------------------------------------------ swinging

        /// <summary>The line of whatever a hand holds, from the fist to its business end, and the point on it nearest to 'to'.</summary>
        void Shaft(int hand, BodyPose body, out Vector3 grip, out Vector3 tip, Vector3 to, out Vector3 nearest)
        {
            Rot.InHand(hand == 0, body.Palm[hand], body.Rotation[hand], out grip, out var q); var def = ItemTable.Get(play.Inv.Hands[hand].Id);
            tip = def == null ? body.Palm[hand] + Vector3.Transform(new Vector3(0, 0, 0.07f), body.Rotation[hand]) : grip + Vector3.Transform(Vector3.UnitY, q) * MathF.Max(0.06f, def.Reach);
            var d = tip - grip; float t = Math.Clamp(Vector3.Dot(to - grip, d) / MathF.Max(1e-5f, d.LengthSquared()), 0, 1); nearest = grip + d * t;
        }

        void Strike(Grip g, BodyPose body)
        {
            int i = g.Index; var held = play.Inv.Hands[i]; var def = ItemTable.Get(held.Id); Shaft(i, body, out var grip, out var tip, default, out _);
            bool armed = def != null && (def.MeleeDamage > 0 || def.Tool != ToolClass.None);
            g.Swing.Step(grip, tip, body.Velocity, armed, play.Time, play.Dt);
            if (g.Fixed || boards.Busy(i) || !g.Swing.CanHit(play.Time) || (!armed && !g.shut)) return; // an open hand slaps, a fist hits
            var tool = def != null ? def.Tool : ToolClass.None;
            if (HitAnimal(g, grip, tip, tool) || HitNode(g, grip, tip, tool, def) || (tool & ToolClass.Build) != 0 && HitRaft(g, tip, body)) { g.Swing.Landed(play.Time); play.Buzz(i, Math.Clamp(0.35f + g.Swing.Speed * 0.08f, 0, 1), 0.07f); }
        }

        bool HitAnimal(Grip g, Vector3 grip, Vector3 tip, ToolClass tool)
        {
            MonsterState best = null; PartSphere where = default; float depth = 0; Vector3 at = default;
            foreach (var kv in play.World.Monsters)
            {
                var m = kv.Value; var def = MonsterTable.Get(m.Kind); if (def == null) continue;
                float far = def.Length * m.Scale + 2; if (Vector3.DistanceSquared(m.Position, tip) > far * far) continue;
                var trail = TrailOf(m.Id);
                foreach (var part in def.Parts)
                {
                    if (m.HasLost(part.Part) || part.Part == MonsterPart.MouthInside) continue;
                    var c = MonsterBody.ToWorld(m, trail, part.Centre); float r = part.Radius * m.Scale + 0.05f, d = MathF.Min(SmashDetector.SegmentDistance(g.Swing.LastTip, tip, c, c), SmashDetector.SegmentDistance(grip, tip, c, c));
                    if (r - d <= depth) continue;
                    depth = r - d; best = m; where = part; at = c + SimMath.SafeNormalize(tip - c, -g.Swing.Direction) * part.Radius * m.Scale;
                }
            }
            if (best == null) return false;
            var root = MonsterBody.ToBind(best, TrailOf(best.Id), at, where.Centre.Z);
            if (best.Action == MonsterAction.Carcass)
            {
                if ((tool & ToolClass.Butcher) == 0) { Wrong(g, "Cut it up with a knife."); return true; }
                play.Do(ClientCommand.Butcher(best.Id, (Hand)g.Index, root));
            }
            else play.Do(ClientCommand.HitMonster(best.Id, (Hand)g.Index, where.Part, root, g.Swing.Speed));
            return true;
        }

        readonly List<int> near = new List<int>();
        bool HitNode(Grip g, Vector3 grip, Vector3 tip, ToolClass tool, ItemDef held)
        {
            GrabPicker.NodesNear(tip, 0.4f, near); var nodes = WorldGen.Nodes;
            for (int k = 0; k < near.Count; k++)
            {
                int i = near[k]; if (i >= play.World.Nodes.Length || play.World.Nodes[i].Health01 <= 0) continue;
                var n = nodes[i]; var def = NodeTable.Get(n.Kind); if (def.Needs == ToolClass.None) continue; // those are pulled, not hit
                var middle = (grip + tip) / 2; if (!Inside(tip) && !Inside(middle)) continue;
                if ((def.Needs & tool) == 0) { if (held != null) Wrong(g, (def.Needs & ToolClass.Mine) != 0 ? "That needs a pick." : "That needs an axe."); return held != null; }
                play.Do(ClientCommand.HitNode(i, (Hand)g.Index, tip, g.Swing.Speed)); return true;

                bool Inside(Vector3 p) { float x = p.X - n.Position.X, z = p.Z - n.Position.Z, r = def.Radius * n.Scale + 0.12f, y = p.Y - n.Position.Y; return x * x + z * z < r * r && y > -0.3f && y < def.Height * n.Scale + 0.15f; }
            }
            return false;
        }

        // The hammer mends what it hits, or takes it apart when that is what the wheel says.
        bool HitRaft(Grip g, Vector3 tip, BodyPose body)
        {
            RaftState on = null; foreach (var kv in play.World.Rafts) { var p = kv.Value.ToLocal(tip); if (p.Y < 1.7f && p.Y > -0.35f && RaftBuilding.OverDeck(kv.Value, p, 0.2f)) { on = kv.Value; break; } }
            var hit = new Ghost(); bool solid = on != null ? on.ToLocal(tip).Y < 0.12f : tip.Y < WorldGen.Height(tip.X, tip.Z) + 1.2f; if (!GhostPlacer.Target(play.World, on, tip, ref hit)) return false;
            if (hit.Structure == 0 && !solid) return false; // in the air over a bare deck
            if (boards.Wheel.Selected.Dismantle) { play.Do(hit.Command); return true; }
            play.Do(ClientCommand.Repair(hit.Raft, hit.Cell, hit.Structure)); return true;
        }

        void Wrong(Grip g, string why) { if (why == lastWrong && play.Time - wrongAt < 4) return; lastWrong = why; wrongAt = play.Time; play.Refuse(g.Index, why); }

        // ------------------------------------------------------------------ paddling

        void Paddle(Grip g, BodyPose body)
        {
            var def = ItemTable.Get(play.Inv.Hands[g.Index].Id); if (def == null || (def.Tool & ToolClass.Paddle) == 0 || body.Raft == 0 || !play.World.Rafts.TryGetValue(body.Raft, out var raft)) { g.bladeKnown = false; return; }
            Shaft(g.Index, body, out _, out var tip, default, out _);
            var local = raft.ToLocal(tip); var moved = local - g.blade; bool known = g.bladeKnown; g.blade = local; g.bladeKnown = true;
            bool under = tip.Y < SeaAt(tip); if (!under || !known) { g.strokeAt = play.Time - SimTuning.StrokeInterval * 0.5f; g.anchor = local; return; }
            // Water pushes back on the blade, so the raft goes the other way.
            float since = play.Time - g.strokeAt; if (since < SimTuning.StrokeInterval) return;
            var pull = (local - g.anchor) / since; pull.Y = 0; g.anchor = local; g.strokeAt = play.Time; float speed = pull.Length(); if (speed < 0.35f) return;
            play.Do(ClientCommand.PaddleStroke(raft.Id, local, -pull * (MathF.Min(speed, 2.4f) / speed) * 45)); play.Sound("swim_stroke", tip, Math.Clamp(speed / 2.4f, 0.3f, 1)); play.Buzz(g.Index, Math.Clamp(speed * 0.25f, 0.15f, 0.8f), 0.12f);
        }

        float SeaAt(Vector3 p) => OceanWaves.Height(p.X, p.Z, (float)play.Session.RenderTime, play.World.Storm01);

        // ------------------------------------------------------------------ both hands

        void Together(BodyPose body)
        {
            Shaft(0, body, out var a, out var aEnd, default, out _); Shaft(1, body, out var b, out var bEnd, default, out _);
            bool full = !play.Inv.Hands[0].IsEmpty || !play.Inv.Hands[1].IsEmpty; if (!full || !body.MayClap || boards.Busy(0) || boards.Busy(1) || !body.Input[0].Tracked || !body.Input[1].Tracked) { smash.Forget(); SmashHint = null; return; }
            bool hit = smash.Step(a, aEnd, b, bEnd, play.Time, play.Dt); float gap = SmashDetector.SegmentDistance(a, aEnd, b, bEnd);
            var could = gap < 0.4f || hit ? CraftingRules.EvaluateSmash(play.Inv, out _) : null; SmashHint = could; string missing = could != null ? Lacking(could) : null;
            if (could != null && play.Time > hintAt)
            {
                hintAt = play.Time + 9; string what = ItemTable.Get(could.Output).Name;
                play.Tell(missing == null ? new Card { Title = "Smash them together", Text = "Makes " + what + ".", Icon = "icon_tools", Item = could.Output, Color = UiTheme.Teal, Seconds = 3, Group = 4 } : new Card { Title = what + "?", Text = "You also need " + missing + ".", Icon = "icon_tools", Item = could.Output, Color = UiTheme.Gold, Seconds = 4, Group = 4 });
            }
            if (!hit) return;
            if (could != null && missing == null) { play.Do(ClientCommand.SmashCraft()); play.Buzz(2, 1, 0.12f); play.Sound("smash_craft", (a + b) / 2); hintAt = play.Time + 30; }
            else if (could != null) play.Refuse(2, "You also need " + missing + ".", "craft_fail");
            else if (!play.Inv.Hands[0].IsEmpty && !play.Inv.Hands[1].IsEmpty) { play.Buzz(2, 0.35f, 0.04f); play.Sound("hand_slap_wood", (a + b) / 2, 0.5f); }
        }

        string Lacking(RecipeDef r)
        {
            foreach (var need in r.Inputs) { int gap = need.Count - InventoryOps.Count(play.Inv, need.Id); if (gap > 0) return gap + " more " + ItemTable.Get(need.Id).Name; }
            return null;
        }

        void Hammer(BodyPose body)
        {
            var wheel = boards[BoardId.Wheel]; boards.Pointing = false; if (!wheel.Open) return;
            int i = play.Inv.Hands[1].Id == ItemId.BuildersHammer ? 1 : 0; Shaft(i, body, out _, out var tip, default, out _); if (boards.Busy(i)) return;
            var from = body.HasAim ? body.AimFrom : body.Head; var along = body.HasAim ? body.AimAlong : tip - body.Head;
            Ghost = GhostPlacer.Place(play.World, play.Inv, boards.Wheel.Selected, body.Head, from, along, turn); boards.Pointing = Ghost.Show; boards.Verdict = Ghost.Verdict;
            if (!this[i].triggerEdge || !Ghost.Show || boards.Wheel.Selected.Dismantle) return;
            if (Ghost.Good) { play.Do(Ghost.Command); play.Buzz(i, 0.8f, 0.08f); play.Sound("hammer_place", Ghost.Position); }
            else { play.Refuse(i, Card.Reason(Ghost.Verdict)); }
        }
    }
}
