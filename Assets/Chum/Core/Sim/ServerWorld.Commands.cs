using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // What players ask for. Each request is checked completely before anything changes, so a refusal leaves no trace.
    public sealed partial class ServerWorld
    {
        void Execute(Player p, in ClientCommand c)
        {
            if (p.CommandBudget < 1) return; // more than hands can do in a second: not even worth an answer
            p.CommandBudget--;
            var why = SimMath.IsFinite(c.F) && SimMath.IsFinite(c.P) && SimMath.IsFinite(c.V) && SimMath.IsFinite(c.Q) ? Do(p, c) : RejectReason.BadPlacement;
            if (why != RejectReason.None) EmitTo(p, new GameEvent { Type = EventType.CommandRejected, A = (int)c.Type, B = (int)why, C = unchecked((int)c.Seq) });
        }

        RejectReason Do(Player p, in ClientCommand c)
        {
            if (c.Type == CommandType.SetLook) return SetLook(p, c.Text, unchecked((uint)c.A));
            if (c.Type >= CommandType.DebugGive) return Config.AllowDebug ? DoDebug(p, c) : RejectReason.WrongTool;
            if (!p.Alive) return RejectReason.NotAlive;
            if (p.S.GrabbedBy != 0)
                switch (c.Type)
                {
                    // In the jaws there is only so much one can do.
                    case CommandType.ShakeFree: case CommandType.GiveUp: case CommandType.HitMonster: case CommandType.Use: case CommandType.Drop: case CommandType.MoveStack: case CommandType.CloseContainer: break;
                    default: return RejectReason.Cooldown;
                }
            switch (c.Type)
            {
                case CommandType.PickUp: return PickUp(p, c.A, c.B);
                case CommandType.Drop: return DropHeld(p, c);
                case CommandType.MoveStack: return MoveStack(p, c.From, c.To, c.A);
                case CommandType.Use: return UseItem(p, c.From);
                case CommandType.Craft: return StartCraft(p, c.A, c.B);
                case CommandType.CancelCraft: return CancelCraft(p, c.A);
                case CommandType.SmashCraft: return SmashCraft(p);
                case CommandType.HitNode: return HitNode(p, c.A, c.B, c.P, c.F);
                case CommandType.PullNode: return PullNode(p, c.A, c.B);
                case CommandType.HitMonster: return HitMonster(p, c.A, c.B, c.C, c.P, c.F);
                case CommandType.Butcher: return Butcher(p, c.A, c.B, c.P);
                case CommandType.PlaceCell: return PlaceCell(p, c.A, c.B, c.C, c.P, c.F);
                case CommandType.UpgradeCell: return UpgradeCell(p, c.A, c.B, c.C);
                case CommandType.PlaceStructure: return PlaceStructure(p, c.A, c.B, c.P, c.Q);
                case CommandType.RepairRaft: return Repair(p, c.A, GameEvent.UnpackCell(c.B), c.C);
                case CommandType.Dismantle: return Dismantle(p, c.A, GameEvent.UnpackCell(c.B), c.C);
                case CommandType.Interact: return Interact(p, c.A, c.B, c.C, c.F);
                case CommandType.PaddleStroke: return Paddle(p, c.A, c.P, c.V);
                case CommandType.AimBallista: return AimBallista(p, c.A, c.P.X, c.P.Y);
                case CommandType.FireBallista: return FireBallista(p, c.A);
                case CommandType.ReelTether: return Reel(p, c.A, c.F);
                case CommandType.CutTether: { var l = FindLine(c.A); if (l == null) return RejectReason.AlreadyTaken; if (!MayPull(p, l)) return RejectReason.TooFar; DropLine(l); return RejectReason.None; }
                case CommandType.TieTether: return Tie(p, c.A, c.B);
                case CommandType.OpenContainer: if (!CanReachContainer(p, c.A)) return RejectReason.TooFar; p.OpenContainer = c.A; return RejectReason.None;
                case CommandType.CloseContainer: if (p.OpenContainer == c.A) p.OpenContainer = 0; return RejectReason.None;
                case CommandType.GiveUp: Die(p, DeathCause.GaveUp, 0, Vector3.Zero); return RejectReason.None;
                case CommandType.ShakeFree: if (p.S.GrabbedBy == 0) return RejectReason.AlreadyTaken; ShakeFree(p, c.F); return RejectReason.None;
                default: return RejectReason.BadPlacement;
            }
        }

        static bool Near(Player p, Vector3 at, float reach = Tuning.InteractReach) => Vector3.DistanceSquared(p.Head, at) <= (reach + SimTuning.ReachSlack) * (reach + SimTuning.ReachSlack);

        /// <summary>Is this a hand that exists and is still attached?</summary>
        static RejectReason CheckHand(Player p, int hand) => (uint)hand > 1 ? RejectReason.BadPlacement : p.HasArm((Hand)hand) ? RejectReason.None : RejectReason.LimbMissing;

        bool Holds(Player p, ToolClass tool) => HandWith(p, tool) >= 0;
        static int HandWith(Player p, ToolClass tool)
        {
            for (int h = 1; h >= 0; h--) { var d = p.Inv.Hands[h].IsEmpty ? null : ItemTable.Get(p.Inv.Hands[h].Id); if (d != null && (d.Tool & tool) != 0 && p.HasArm((Hand)h)) return h; }
            return -1;
        }

        void WearHeld(Player p, int hand)
        { Wear(ref p.Inv.Hands[hand]); InventoryOps.Touch(p.Inv); MirrorHands(p); }

        static float SwingPower(float speed) => Math.Clamp(speed / SimTuning.SwingFull, 0.5f, 1.25f);

        // ------------------------------------------------------------------ items in hand

        RejectReason PickUp(Player p, int entity, int hand)
        {
            var why = CheckHand(p, hand); if (why != RejectReason.None) return why;
            var l = FindLoose(entity); if (l == null) return RejectReason.AlreadyTaken;
            if (!Near(p, PlaceOf(l))) return RejectReason.TooFar;
            if (l.S.ContainerId != 0) { p.OpenContainer = l.S.ContainerId; return RejectReason.None; }
            var rope = LineIn(p, (Hand)hand); if (rope != null && rope.Head != l) return RejectReason.NoRoom; // that hand has a rope in it
            int had = l.S.Stack.Count; var what = l.S.Stack; int left = InventoryOps.AddToHand(p.Inv, (Hand)hand, what);
            if (left == had) return RejectReason.NoRoom;
            if (left > 0) l.S.Stack.Count = (ushort)left; else Vanish(l);
            MirrorHands(p); Tell(p, what.Id, had - left);
            return RejectReason.None;
        }

        RejectReason DropHeld(Player p, in ClientCommand c)
        {
            var why = CheckHand(p, c.A); if (why != RejectReason.None) return why;
            var held = p.Inv.Hands[c.A]; if (held.IsEmpty) return RejectReason.AlreadyTaken;
            int n = c.B <= 0 ? held.Count : Math.Min(c.B, held.Count);
            var at = p.Head + SimMath.ClampLength(c.P - p.Head, Tuning.ReachMax + SimTuning.ReachSlack); at.Y = MathF.Max(at.Y, WorldGen.Height(at.X, at.Z) + 0.06f);
            var v = SimMath.ClampLength(c.V, SimTuning.ThrowSpeedMax); bool thrown = v.LengthSquared() > 2.5f * 2.5f; var def = ItemTable.Get(held.Id);
            if (n >= held.Count) p.Inv.Hands[c.A] = ItemStack.Empty; else p.Inv.Hands[c.A].Count -= (ushort)n;
            InventoryOps.Touch(p.Inv); MirrorHands(p);
            var l = SpawnLoose(new ItemStack(held.Id, n, held.Durability), at, SimMath.SafeRotation(c.Q), v, p.Id);
            if (!thrown) return RejectReason.None;
            l.Damage = def.ThrowDamage; if (def.Id == ItemId.BoomCoconut) l.Damage = def.MeleeDamage; // its table number is the blast
            if ((def.Tool & ToolClass.Tethered) != 0) { CutTethersOf(p, (Hand)c.A); PayOut(p.Id, (Hand)c.A, l, 0); }
            return RejectReason.None;
        }

        bool MayTouch(Player p, SlotRef s) => s.Area != SlotArea.Container || CanReachContainer(p, s.ContainerId);

        RejectReason MoveStack(Player p, SlotRef from, SlotRef to, int count)
        {
            if (!MayTouch(p, from) || !MayTouch(p, to)) return RejectReason.TooFar;
            if (to.Area == SlotArea.Hand)
            {
                var why = CheckHand(p, to.Index); if (why != RejectReason.None) return why;
                if (LineIn(p, (Hand)to.Index) != null) return RejectReason.NoRoom;
            }
            // Bags and crates only ever get emptied.
            if (to.Area == SlotArea.Container && State.Containers[to.ContainerId].Kind != ContainerKind.StashChest) return RejectReason.BadPlacement;
            var what = InventoryOps.Get(p.Inv, from, State.Containers); var there = InventoryOps.Get(p.Inv, to, State.Containers);
            if (from.Area == SlotArea.Container && State.Containers[from.ContainerId].Kind != ContainerKind.StashChest && !there.IsEmpty && !InventoryOps.CanStack(what, there)) return RejectReason.NoRoom;
            spill.Clear(); var no = InventoryOps.Move(p.Inv, from, to, count, State.Containers, spill);
            if (no != RejectReason.None) return no;
            SpillAtFeet(p); MirrorHands(p);
            if (from.Area == SlotArea.Container && to.Area != SlotArea.Container) Learn(p, what.Id);
            if (from.Area == SlotArea.Container) ThrowAwayIfBare(from.ContainerId);
            return RejectReason.None;
        }

        readonly Ingredient[] price = new Ingredient[1];

        RejectReason UseItem(Player p, SlotRef slot)
        {
            if (slot.Area == SlotArea.Container || slot.Area == SlotArea.None || !InventoryOps.IsValid(p.Inv, slot)) return RejectReason.BadPlacement;
            var item = InventoryOps.Get(p.Inv, slot); if (item.IsEmpty) return RejectReason.AlreadyTaken;
            var d = ItemTable.Get(item.Id); var s = p.S;
            switch (d.Use)
            {
                case UseKind.Eat: case UseKind.Drink:
                    if (s.Hunger > 99 && s.Thirst > 99) return RejectReason.Cooldown; // full
                    TakeOne(p, slot, item); s.Hunger = MathF.Min(100, s.Hunger + d.Food); s.Thirst = MathF.Min(100, s.Thirst + d.Water);
                    if (d.Heal > 0) Heal(p, d.Heal); else if (d.Heal < 0) s.Health = MathF.Max(1, s.Health + d.Heal); // unpleasant, never fatal
                    break;
                case UseKind.Heal:
                    if (s.Bleeding <= 0 && s.Health >= 100) return RejectReason.Cooldown;
                    TakeOne(p, slot, item); s.Bleeding = 0; Heal(p, d.Heal);
                    break;
                case UseKind.Regrow:
                    if (s.LostLimbs == LimbFlags.None && s.Health >= 100) return RejectReason.Cooldown;
                    TakeOne(p, slot, item); s.Bleeding = 0; s.Hunger = MathF.Min(100, s.Hunger + d.Food); Heal(p, d.Heal);
                    if (s.LostLimbs != LimbFlags.None) { var back = s.LostLimbs; s.LostLimbs = LimbFlags.None; Emit(new GameEvent { Type = EventType.LimbRegrown, A = p.Id, C = (int)back }); }
                    break;
                case UseKind.Wear:
                    if (slot.Area == SlotArea.Worn) return RejectReason.NoRoom;
                    spill.Clear(); var no = InventoryOps.Move(p.Inv, slot, SlotRef.OfWorn(d.WornSlot), 0, State.Containers, spill); if (no != RejectReason.None) return no;
                    SpillAtFeet(p);
                    break;
                case UseKind.Ignite:
                    if (slot.Area != SlotArea.Hand) return RejectReason.WrongTool;
                    if (!HeldLight.IsLit(item) && p.Wet && p.HandAt((Hand)slot.Index).Y < p.Surface) return RejectReason.BadPlacement;
                    InventoryOps.Set(p.Inv, slot, HeldLight.WithTorchLit(item, !HeldLight.IsLit(item)));
                    break;
                case UseKind.Arm:
                    if (slot.Area != SlotArea.Hand) return RejectReason.WrongTool;
                    if (Fuse.IsLit(item)) return RejectReason.Cooldown;
                    InventoryOps.Set(p.Inv, slot, Fuse.With(new ItemStack(item.Id), Fuse.Seconds)); Stow(p, new ItemStack(item.Id, item.Count - 1, item.Durability));
                    break;
                case UseKind.VoiceBoost: break;
                default:
                    // A worn tool "used" on a workbench gets mended.
                    var material = CraftingRules.RepairMaterial(item.Id);
                    if (material == ItemId.None || item.Durability >= 1000) return RejectReason.WrongTool;
                    if (CraftingRules.FindStation(State, Station.Workbench, p.Head, SimTuning.BenchReach) == null) return RejectReason.NeedsStation;
                    price[0] = new Ingredient(material, 1); if (!CraftingRules.Pay(State, p.Inv, p.Head, price, 1)) return RejectReason.MissingIngredients;
                    item.Durability = (ushort)Math.Min(1000, item.Durability + CraftingRules.RepairStep); InventoryOps.Set(p.Inv, slot, item);
                    break;
            }
            MirrorHands(p); Emit(new GameEvent { Type = EventType.ItemUsed, A = p.Id, B = (int)item.Id });
            return RejectReason.None;
        }

        void TakeOne(Player p, SlotRef slot, ItemStack s) { s.Count--; InventoryOps.Set(p.Inv, slot, s); }

        // ------------------------------------------------------------------ gathering

        RejectReason HitNode(Player p, int node, int hand, Vector3 at, float speed)
        {
            var why = CheckNode(p, node, hand); if (why != RejectReason.None) return why;
            var def = NodeTable.Get(WorldGen.Nodes[node].Kind); var held = p.Inv.Hands[hand]; var tool = held.IsEmpty ? null : ItemTable.Get(held.Id);
            if (def.Needs == ToolClass.None || tool == null || (tool.Tool & def.Needs) == 0) return RejectReason.WrongTool;
            if (!Near(p, at, Tuning.ReachMax + tool.Reach)) return RejectReason.TooFar;
            if (Now < p.NextSwing[hand] || speed < SimTuning.SwingLeast) return RejectReason.Cooldown;
            p.NextSwing[hand] = Now + SimTuning.SwingInterval;
            WorkNode(p, node, tool.MeleeDamage * tool.HarvestPower * SwingPower(speed) / def.Health, at);
            WearHeld(p, hand);
            return RejectReason.None;
        }

        RejectReason CheckNode(Player p, int node, int hand)
        {
            var why = CheckHand(p, hand); if (why != RejectReason.None) return why;
            if ((uint)node >= (uint)State.Nodes.Length) return RejectReason.BadPlacement;
            if (State.Nodes[node].Health01 <= 0) return RejectReason.AlreadyTaken;
            var place = WorldGen.Nodes[node]; var def = NodeTable.Get(place.Kind); float up = p.Head.Y - place.Position.Y, reach = Tuning.InteractReach + SimTuning.ReachSlack;
            return SimMath.FlatDistance(p.Head, place.Position) > reach + def.Radius * place.Scale || up < -reach || up > def.Height * place.Scale + reach ? RejectReason.TooFar : RejectReason.None;
        }

        RejectReason PullNode(Player p, int node, int hand)
        {
            var why = CheckNode(p, node, hand); if (why != RejectReason.None) return why;
            if (Now < p.NextPull[hand]) return RejectReason.Cooldown;
            var place = WorldGen.Nodes[node]; var def = NodeTable.Get(place.Kind);
            if (place.Kind == NodeKind.PalmTree)
            {
                if (State.Nodes[node].RegrowAt > Now) return RejectReason.AlreadyTaken;
                float crown = place.Position.Y + def.Height * place.Scale; if (p.Head.Y < crown - SimTuning.PalmPickBelowCrown) return RejectReason.TooFar;
                p.NextPull[hand] = Now + SimTuning.PullInterval; State.Nodes[node].RegrowAt = Now + def.RegrowSeconds;
                var nuts = new ItemStack(ItemId.Coconut, NodeTable.CoconutsPerPalm); int over = LineIn(p, (Hand)hand) == null ? InventoryOps.AddToHand(p.Inv, (Hand)hand, nuts) : nuts.Count;
                if (over > 0) Stow(p, new ItemStack(ItemId.Coconut, over));
                MirrorHands(p); Emit(new GameEvent { Type = EventType.NodeHit, A = node, B = p.Id, P = p.HandAt((Hand)hand) }); Tell(p, ItemId.Coconut, nuts.Count);
                return RejectReason.None;
            }
            if (def.Needs != ToolClass.None) return RejectReason.WrongTool;
            p.NextPull[hand] = Now + SimTuning.PullInterval;
            WorkNode(p, node, 1 / def.Health, p.HandAt((Hand)hand));
            return RejectReason.None;
        }

        // ------------------------------------------------------------------ fighting

        RejectReason HitMonster(Player p, int id, int hand, int claimed, Vector3 bind, float speed)
        {
            var why = CheckHand(p, hand); if (why != RejectReason.None) return why;
            var m = FindMonster(id); if (m == null) return RejectReason.AlreadyTaken;
            if (m.Dead) return Butcher(p, id, hand, bind);
            if ((uint)claimed > (uint)MonsterPart.MouthInside || bind.Length() > m.Def.Length + 1) return RejectReason.BadPlacement;
            if (Now < p.NextSwing[hand] || speed < SimTuning.SwingLeast) return RejectReason.Cooldown;
            var held = p.Inv.Hands[hand]; var tool = held.IsEmpty ? null : ItemTable.Get(held.Id);
            // The client saw this animal a moment ago, so allow for how far it has moved since.
            var world = MonsterBody.ToWorld(m.S, m.Trail, bind); float reach = (tool?.Reach ?? 0.25f) + 1.2f + 0.2f * m.S.Velocity.Length();
            if (p.S.GrabbedBy != id && Vector3.Distance(p.HandAt((Hand)hand), world) > reach) return RejectReason.TooFar;
            p.NextSwing[hand] = Now + SimTuning.SwingInterval;
            Wound(m, PartNear(m, (MonsterPart)claimed, bind), (tool == null ? SimTuning.FistDamage : tool.MeleeDamage) * SwingPower(speed), p.Id, bind, SimMath.SafeNormalize(world - p.Head, m.Dir));
            if (tool != null) WearHeld(p, hand);
            return RejectReason.None;
        }

        /// <summary>The part they say they hit if that is believable, otherwise the one that is really there.</summary>
        static MonsterPart PartNear(Monster m, MonsterPart claimed, Vector3 bind)
        {
            var best = MonsterPart.Body; float near = float.MaxValue;
            for (int i = 0; i < m.Def.Parts.Length; i++)
            {
                var ps = m.Def.Parts[i];
                if (m.S.HasLost(ps.Part) || (ps.Part == MonsterPart.MouthInside && !m.MouthOpen)) continue;
                float d = Vector3.Distance(ps.Centre, bind) - ps.Radius;
                if (ps.Part == claimed && d < 0.15f + 0.25f * m.Def.BodyRadius) return claimed;
                if (d < near) { near = d; best = ps.Part; }
            }
            return best;
        }

        RejectReason Butcher(Player p, int id, int hand, Vector3 bind)
        {
            var why = CheckHand(p, hand); if (why != RejectReason.None) return why;
            var m = FindMonster(id); if (m == null || m.S.ButcherStage >= 4) return RejectReason.AlreadyTaken;
            if (m.S.Action != MonsterAction.Carcass) return m.Dead ? RejectReason.Cooldown : RejectReason.BadPlacement;
            var tool = p.Inv.Hands[hand].IsEmpty ? null : ItemTable.Get(p.Inv.Hands[hand].Id);
            float work = tool == null ? 0 : (tool.Tool & ToolClass.Butcher) != 0 ? tool.HarvestPower : (tool.Tool & (ToolClass.Slash | ToolClass.Stab)) != 0 ? tool.HarvestPower * SimTuning.ClumsyButcher : 0;
            if (work <= 0) return RejectReason.WrongTool;
            if (bind.Length() > m.Def.Length + 1 || !Near(p, MonsterBody.ToWorld(m.S, m.Trail, bind), Tuning.InteractReach + m.Radius)) return RejectReason.TooFar;
            if (Now < p.NextSwing[hand]) return RejectReason.Cooldown;
            p.NextSwing[hand] = Now + SimTuning.SwingInterval; m.ButcherWork += work;
            float need = m.S.Kind == MonsterKind.Ripjaw ? 4 : m.S.Kind == MonsterKind.Hookmaw ? 8 : 16;
            if (m.ButcherWork >= need)
            {
                m.ButcherWork = 0; int stage = ++m.S.ButcherStage;
                foreach (var l in m.Def.Loot) { int n = l.Count * stage / 4 - l.Count * (stage - 1) / 4; if (n > 0) Got(p, new ItemStack(l.Id, n)); }
                SpillBlood(MonsterBody.ToWorld(m.S, m.Trail, bind), 20); CallToCarcass(m);
                m.Until = stage == 4 ? Now + 12 : Math.Max(m.Until, Now + 60);
            }
            Emit(new GameEvent { Type = EventType.ButcherCut, A = id, B = p.Id, C = m.S.ButcherStage, P = bind, Seed = NewSeed() });
            WearHeld(p, hand);
            return RejectReason.None;
        }

        // ------------------------------------------------------------------ building

        static bool IsCell(int x, int z) => Math.Abs(x) <= RaftBuilding.MaxCoord && Math.Abs(z) <= RaftBuilding.MaxCoord;

        RejectReason PlaceCell(Player p, int raft, int x, int z, Vector3 at, float yaw)
        {
            if (!Holds(p, ToolClass.Build)) return RejectReason.WrongTool;
            if (!IsCell(x, z)) return RejectReason.BadPlacement;
            var cost = CellTable.Get(CellKind.LogFloat).Cost; var cell = new CellCoord(x, z); RejectReason why; Raft r = null;
            if (raft == 0) { cell = default; at.Y = 0; why = RaftBuilding.CanStartRaft(State, at, yaw); }
            else { r = FindRaft(raft); why = r == null ? RejectReason.BadPlacement : RaftBuilding.CanPlaceCell(State, raft, cell); if (r != null) at = r.S.ToWorld(cell.LocalCentre); }
            if (why != RejectReason.None) return why;
            if (!Near(p, at, RaftBuilding.BuildReach)) return RejectReason.TooFar;
            if (!CraftingRules.Pay(State, p.Inv, p.Head, cost, 1)) return RejectReason.MissingIngredients;
            if (r == null) r = LaunchRaft(at, yaw); else { r.S.Cells[cell] = new RaftCell { Kind = CellKind.LogFloat, Health01 = 1 }; Measure(r); }
            MirrorHands(p); Emit(new GameEvent { Type = EventType.CellPlaced, A = r.S.Id, B = GameEvent.PackCell(cell), C = (int)CellKind.LogFloat, P = at });
            return RejectReason.None;
        }

        RejectReason UpgradeCell(Player p, int raft, int x, int z)
        {
            if (!Holds(p, ToolClass.Build)) return RejectReason.WrongTool;
            var r = FindRaft(raft); if (r == null || !IsCell(x, z)) return RejectReason.BadPlacement;
            var cell = new CellCoord(x, z); if (!r.S.Cells.TryGetValue(cell, out var c)) return RejectReason.NeedsCell;
            var next = CellTable.NextUpgrade(c.Kind); if (next == null) return RejectReason.AlreadyTaken;
            var at = r.S.ToWorld(cell.LocalCentre); if (!Near(p, at, RaftBuilding.BuildReach)) return RejectReason.TooFar;
            if (!CraftingRules.Pay(State, p.Inv, p.Head, next.Cost, 1)) return RejectReason.MissingIngredients;
            r.S.Cells[cell] = new RaftCell { Kind = next.Kind, Health01 = 1 }; Measure(r);
            MirrorHands(p); Emit(new GameEvent { Type = EventType.CellPlaced, A = raft, B = GameEvent.PackCell(cell), C = (int)next.Kind, P = at });
            return RejectReason.None;
        }

        RejectReason PlaceStructure(Player p, int kind, int raft, Vector3 pos, Quaternion rot)
        {
            if (!Holds(p, ToolClass.Build)) return RejectReason.WrongTool;
            if ((uint)kind > 255) return RejectReason.BadPlacement;
            var k = (StructureKind)kind; var why = RaftBuilding.CanPlaceStructure(State, k, raft, pos, SimMath.SafeRotation(rot), out var at, out var turned); if (why != RejectReason.None) return why;
            var r = raft != 0 ? FindRaft(raft) : null; if (raft != 0 && r == null) return RejectReason.BadPlacement;
            if (!Near(p, r != null ? r.S.ToWorld(at) : at, RaftBuilding.BuildReach)) return RejectReason.TooFar;
            var def = StructureTable.Get(k); if (!CraftingRules.Pay(State, p.Inv, p.Head, def.Cost, 1)) return RejectReason.MissingIngredients;
            var s = SpawnStructure(k, raft, at, turned); if (r != null) Measure(r);
            // A new fire already has its own logs in it.
            if (k == StructureKind.Campfire || k == StructureKind.Forge) foreach (var c in def.Cost) s.ValueA += ItemTable.Get(c.Id).FuelSeconds * c.Count;
            MirrorHands(p); Emit(new GameEvent { Type = EventType.StructurePlaced, A = s.Id, B = p.Id, P = State.WorldPosition(s) });
            return RejectReason.None;
        }

        RejectReason Repair(Player p, int raft, CellCoord cell, int structure)
        {
            int hand = HandWith(p, ToolClass.Build); if (hand < 0) return RejectReason.WrongTool;
            if (Now < p.NextSwing[hand]) return RejectReason.Cooldown;
            price[0] = new Ingredient(ItemId.Wood, 1);
            if (structure != 0)
            {
                if (!State.Structures.TryGetValue(structure, out var s) || s.Kind == StructureKind.Idol) return RejectReason.BadPlacement;
                if (!Near(p, State.WorldPosition(s), RaftBuilding.BuildReach)) return RejectReason.TooFar;
                if (s.Health01 >= 1) return RejectReason.AlreadyTaken;
                if (!CraftingRules.Pay(State, p.Inv, p.Head, price, 1)) return RejectReason.MissingIngredients;
                s.Health01 = MathF.Min(1, s.Health01 + SimTuning.RepairPerWood);
            }
            else
            {
                var r = FindRaft(raft); if (r == null || !r.S.Cells.TryGetValue(cell, out var c)) return RejectReason.BadPlacement;
                if (!Near(p, r.S.ToWorld(cell.LocalCentre), RaftBuilding.BuildReach)) return RejectReason.TooFar;
                if (c.Health01 >= 1) return RejectReason.AlreadyTaken;
                bool iron = c.Kind == CellKind.IronHull; if (iron) price[0] = new Ingredient(ItemId.MetalIngot, 1);
                if (!CraftingRules.Pay(State, p.Inv, p.Head, price, 1)) return RejectReason.MissingIngredients;
                c.Health01 = MathF.Min(1, c.Health01 + (iron ? SimTuning.RepairPerIngot : SimTuning.RepairPerWood)); r.S.Cells[cell] = c; r.S.Version++;
            }
            p.NextSwing[hand] = Now + SimTuning.SwingInterval; MirrorHands(p);
            return RejectReason.None;
        }

        RejectReason Dismantle(Player p, int raft, CellCoord cell, int structure)
        {
            if (!Holds(p, ToolClass.Build)) return RejectReason.WrongTool;
            if (structure != 0)
            {
                if (!State.Structures.TryGetValue(structure, out var s) || s.Kind == StructureKind.Idol) return RejectReason.BadPlacement;
                if (!Near(p, State.WorldPosition(s), RaftBuilding.BuildReach)) return RejectReason.TooFar;
                RemoveStructure(s, Vector3.Zero); GiveHalf(p, StructureTable.Get(s.Kind).Cost);
                return RejectReason.None;
            }
            var r = FindRaft(raft); if (r == null || !r.S.Cells.TryGetValue(cell, out var c)) return RejectReason.BadPlacement;
            if (!Near(p, r.S.ToWorld(cell.LocalCentre), RaftBuilding.BuildReach)) return RejectReason.TooFar;
            if (StructureOn(raft, cell) != null) return RejectReason.BadPlacement; // clear the deck first
            r.S.Cells.Remove(cell); RehomeItems(r);
            for (var k = c.Kind; k != CellKind.None; k--) GiveHalf(p, CellTable.Get(k).Cost);
            if (r.S.Cells.Count == 0) SinkRaft(r); else { SplitIfBroken(r); Measure(r); }
            return RejectReason.None;
        }

        void GiveHalf(Player p, Ingredient[] cost) { foreach (var c in cost) if (c.Count > 1) Stow(p, new ItemStack(c.Id, c.Count / 2)); }

        // ------------------------------------------------------------------ working what has been built

        RejectReason Interact(Player p, int id, int action, int hand, float value)
        {
            if (!State.Structures.TryGetValue(id, out var s)) return RejectReason.BadPlacement;
            var at = State.WorldPosition(s); if (!Near(p, at, 3)) return RejectReason.TooFar;
            bool fire = s.Kind == StructureKind.Campfire || s.Kind == StructureKind.Forge;
            switch (action)
            {
                case 0: if (!fire && s.Kind != StructureKind.LanternPost) return RejectReason.BadPlacement; s.Active = false; return RejectReason.None;
                case 1:
                    if (s.Kind == StructureKind.LanternPost) { s.Active = true; return RejectReason.None; }
                    if (!fire) return RejectReason.BadPlacement;
                    if (s.ValueA <= 0) return RejectReason.MissingIngredients;
                    s.Active = true; return RejectReason.None;
                case 2:
                {
                    if (!fire) return RejectReason.BadPlacement;
                    var why = CheckHand(p, hand); if (why != RejectReason.None) return why;
                    var held = p.Inv.Hands[hand]; float burns = held.IsEmpty ? 0 : ItemTable.Get(held.Id).FuelSeconds;
                    if (burns <= 0) return RejectReason.WrongTool;
                    if (s.ValueA + burns > SimTuning.FuelMax) return RejectReason.NoRoom;
                    TakeOne(p, SlotRef.OfHand((Hand)hand), held); MirrorHands(p); s.ValueA += burns;
                    return RejectReason.None;
                }
                case 3:
                    if (s.Kind == StructureKind.Mast) s.ValueA = Math.Clamp(value, 0, 1); else if (s.Kind == StructureKind.Rudder) s.ValueA = Math.Clamp(value, -1, 1); else return RejectReason.BadPlacement;
                    return RejectReason.None;
                case 4: if (s.Kind != StructureKind.Anchor) return RejectReason.BadPlacement; s.Active = !s.Active; return RejectReason.None;
                case 5:
                {
                    if (s.Kind != StructureKind.Ballista) return RejectReason.BadPlacement;
                    var why = CheckHand(p, hand); if (why != RejectReason.None) return why;
                    if (s.Active) return RejectReason.NoRoom;
                    var held = p.Inv.Hands[hand]; if (held.Id != ItemId.BallistaBolt || held.IsEmpty) return RejectReason.MissingIngredients;
                    TakeOne(p, SlotRef.OfHand((Hand)hand), held); MirrorHands(p); s.Active = true;
                    return RejectReason.None;
                }
                case 6:
                    if (s.Kind != StructureKind.Ballista) return RejectReason.BadPlacement;
                    if (s.UsedBy == p.Id) { s.UsedBy = 0; return RejectReason.None; }
                    if (s.UsedBy != 0) return RejectReason.AlreadyTaken;
                    s.UsedBy = p.Id; return RejectReason.None;
                case 7:
                    if (s.Kind != StructureKind.RainCatcher) return RejectReason.BadPlacement;
                    if (s.ValueA < SimTuning.SipShare) return RejectReason.AlreadyTaken;
                    if (p.S.Thirst > 99) return RejectReason.Cooldown;
                    s.ValueA -= SimTuning.SipShare; p.S.Thirst = MathF.Min(100, p.S.Thirst + SimTuning.SipWater);
                    return RejectReason.None;
                case 8:
                {
                    if (s.Kind != StructureKind.Idol) return RejectReason.BadPlacement;
                    var why = CheckHand(p, hand); if (why != RejectReason.None) return why;
                    if (State.BeaconLit) return RejectReason.AlreadyTaken;
                    var held = p.Inv.Hands[hand]; if (held.Id != ItemId.LeviathanHeart || held.IsEmpty) return RejectReason.MissingIngredients;
                    TakeOne(p, SlotRef.OfHand((Hand)hand), held); MirrorHands(p); State.BeaconLit = true; s.Active = true;
                    Emit(new GameEvent { Type = EventType.BeaconLit, A = s.Id, B = p.Id, P = at });
                    return RejectReason.None;
                }
                default: return RejectReason.BadPlacement;
            }
        }

        RejectReason Paddle(Player p, int raft, Vector3 local, Vector3 impulse)
        {
            var r = FindRaft(raft); if (r == null) return RejectReason.BadPlacement;
            if (Now < p.NextStroke) return RejectReason.Cooldown;
            var at = r.S.ToWorld(local); if (!Near(p, at, Tuning.ReachMax + 1)) return RejectReason.TooFar;
            if (WorldGen.Depth(at.X, at.Z) <= 0) return RejectReason.BadPlacement;
            p.NextStroke = Now + SimTuning.StrokeInterval; float most = Holds(p, ToolClass.Paddle) ? SimTuning.StrokeMax : SimTuning.HandStrokeMax;
            PushRaft(r, at, SimMath.ClampLength(SimMath.Flat(Vector3.Transform(impulse, r.S.Rotation)), most));
            HearSplash(at, 0.1f, p);
            return RejectReason.None;
        }

        RejectReason AimBallista(Player p, int id, float yaw, float pitch)
        {
            if (!State.Structures.TryGetValue(id, out var s) || s.Kind != StructureKind.Ballista) return RejectReason.BadPlacement;
            if (s.UsedBy != p.Id) return RejectReason.AlreadyTaken;
            s.ValueA = SimMath.WrapAngle(yaw); s.ValueB = Math.Clamp(pitch, -0.6f, 0.9f);
            return RejectReason.None;
        }

        RejectReason FireBallista(Player p, int id)
        {
            if (!State.Structures.TryGetValue(id, out var s) || s.Kind != StructureKind.Ballista) return RejectReason.BadPlacement;
            if (s.UsedBy != p.Id) return RejectReason.AlreadyTaken;
            if (!s.Active) return RejectReason.MissingIngredients;
            float c = MathF.Cos(s.ValueB); var dir = Vector3.Transform(new Vector3(MathF.Sin(s.ValueA) * c, MathF.Sin(s.ValueB), MathF.Cos(s.ValueA) * c), State.WorldRotation(s));
            var from = State.WorldPosition(s) + Vector3.Transform(new Vector3(0, 0.95f, 0), State.WorldRotation(s)) + dir * 0.9f; var r = FindRaft(s.RaftId);
            var l = SpawnLoose(new ItemStack(ItemId.BallistaBolt), from, PointAlong(dir), dir * SimTuning.BoltSpeed + (r != null ? r.S.Velocity : Vector3.Zero), p.Id);
            l.Bolt = true; l.Damage = ItemTable.Get(ItemId.BallistaBolt).ThrowDamage; s.Active = false; PayOut(p.Id, Hand.Right, l, s.Id);
            if (r != null) PushRaft(r, from, dir * -60);
            return RejectReason.None;
        }

        // ------------------------------------------------------------------ ropes

        bool MayPull(Player p, Line l) => l.S.TiedToStructure == 0 ? l.S.Player == p.Id && p.HasArm(l.S.Hand) : State.Structures.TryGetValue(l.S.TiedToStructure, out var s) && Near(p, State.WorldPosition(s), 3);

        RejectReason Reel(Player p, int tether, float metres)
        {
            var l = FindLine(tether); if (l == null) return RejectReason.AlreadyTaken;
            if (!MayPull(p, l)) return RejectReason.TooFar;
            if (metres > 0) { metres = MathF.Min(metres, l.ReelLeft); l.ReelLeft -= metres; }
            l.S.RestLength = Math.Clamp(l.S.RestLength - Math.Clamp(metres, -2, 2), 0.8f, SimTuning.RopeLength);
            return RejectReason.None;
        }

        RejectReason Tie(Player p, int tether, int structure)
        {
            var l = FindLine(tether); if (l == null) return RejectReason.AlreadyTaken;
            if (!MayPull(p, l)) return RejectReason.TooFar;
            if (!State.Structures.TryGetValue(structure, out var s)) return RejectReason.BadPlacement;
            var at = State.WorldPosition(s); if (!Near(p, at, 3)) return RejectReason.TooFar;
            l.S.TiedToStructure = structure; l.S.RestLength = Math.Clamp(Vector3.Distance(PlaceOf(l.Head), at + new Vector3(0, 0.6f, 0)), 0.8f, SimTuning.RopeLength);
            return RejectReason.None;
        }

        // ------------------------------------------------------------------ names, and tools for testers

        RejectReason SetLook(Player p, string name, uint fur)
        {
            p.S.FurColor = 0xFF000000u | fur; name = string.IsNullOrWhiteSpace(name) ? p.S.Name : CleanName(name);
            if (name == p.S.Name) return RejectReason.None;
            // Belongings are kept by name, so nobody may slip into one that is in use or waiting for its owner.
            if (remembered.ContainsKey(name)) return RejectReason.AlreadyTaken;
            for (int i = 0; i < active.Count; i++) if (active[i].S.Name == name) return RejectReason.AlreadyTaken;
            p.S.Name = name;
            return RejectReason.None;
        }

        RejectReason DoDebug(Player p, in ClientCommand c)
        {
            switch (c.Type)
            {
                case CommandType.DebugGive:
                {
                    var id = (uint)c.A <= ushort.MaxValue ? (ItemId)c.A : ItemId.None; if (ItemTable.Get(id) == null || !p.Alive) return RejectReason.BadPlacement;
                    var s = new ItemStack(id, Math.Clamp(c.B, 1, 200)); int over = s.Count;
                    for (int h = 1; h >= 0 && over > 0; h--) if (p.Inv.Hands[h].IsEmpty && p.HasArm((Hand)h) && LineIn(p, (Hand)h) == null) { over = InventoryOps.AddToHand(p.Inv, (Hand)h, s); break; }
                    if (over > 0) Stow(p, new ItemStack(id, over));
                    MirrorHands(p); Tell(p, id, s.Count);
                    return RejectReason.None;
                }
                case CommandType.DebugSpawnMonster:
                {
                    var def = (uint)c.A <= 255 ? MonsterTable.Get((MonsterKind)c.A) : null; if (def == null || monsters.Count > 60) return RejectReason.BadPlacement;
                    float depth = WorldGen.Depth(c.P.X, c.P.Z); if (depth < def.MinDepth) return RejectReason.BadPlacement;
                    if (def.Kind == MonsterKind.Leviathan) { if (leviathan != 0) return RejectReason.AlreadyTaken; SummonLeviathan(c.P); return leviathan != 0 ? RejectReason.None : RejectReason.BadPlacement; }
                    var at = new Vector3(c.P.X, Math.Clamp(c.P.Y, -depth + def.BodyRadius, -def.BodyRadius), c.P.Z);
                    var m = SpawnMonster(def.Kind, at, SimMath.SafeNormalize(SimMath.Flat(p.Head - at), Vector3.UnitZ), 1); m.Pack = NewPack(def.Kind, at);
                    return RejectReason.None;
                }
                case CommandType.DebugSetHour: State.Hour = Math.Clamp(c.F, 0, 23.99f); return RejectReason.None;
                case CommandType.DebugTeleport:
                    if (!p.Alive || p.S.GrabbedBy != 0) return RejectReason.NotAlive;
                    MoveBody(p, new Vector3(Math.Clamp(c.P.X, -1000, 1000), Math.Clamp(c.P.Y, -60, 200), Math.Clamp(c.P.Z, -1000, 1000))); return RejectReason.None;
                default: return RejectReason.BadPlacement;
            }
        }
    }
}
