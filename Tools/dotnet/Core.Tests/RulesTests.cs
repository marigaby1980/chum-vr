using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Xunit;
using Xunit.Abstractions;

public class RulesTests
{
    readonly ITestOutputHelper log;
    public RulesTests(ITestOutputHelper log) { this.log = log; }

    /// <summary>The promise of the game: nothing bites before the window is over, and then it does not take long.</summary>
    [Fact]
    public void The_safe_window_is_kept()
    {
        var late = new List<double>();
        for (int run = 0; run < 48; run++)
        {
            var rnd = new Random(run); bool night = run % 4 == 3; var g = new Game(new ServerWorld(new WorldConfig { Seed = (uint)run + 1, AllowDebug = true, FreezeTime = true, StartHour = night ? 1 : 12 })); var a = g.Join("Ape");
            float want = new[] { 1.3f, 1.6f, 2.5f, 5f, 12f, 40f }[run % 6], depth; Vector3 at;
            do { double t = rnd.NextDouble() * 6.283, d = rnd.NextDouble() * 260; at = new Vector3((float)(Math.Sin(t) * d), 0, (float)(Math.Cos(t) * d)); depth = WorldGen.Depth(at.X, at.Z); } while (depth < want || depth > want * 1.35f + 0.1f);
            a.Teleport(at with { Y = 40 }); g.Run(5); double wet = -1, full = -1, bite = -1;
            g.On += e =>
            {
                if (e.Type == EventType.HuntPhaseChanged && e.A == a.Id && e.B != (int)HuntPhase.Safe && wet < 0) wet = e.Time;
                if (e.Type == EventType.HuntPhaseChanged && e.A == a.Id && e.B == (int)HuntPhase.Swarm && full < 0) full = e.Time;
                if ((e.Type == EventType.PlayerBitten || e.Type == EventType.Swallowed || e.Type == EventType.PlayerGrabbed) && e.A == a.Id && bite < 0) bite = e.Time;
            };
            a.Teleport(at, true); g.Until(() => bite >= 0, 14);
            Assert.True(bite >= 0, $"swim {run}: nobody came"); Assert.True(full >= 0 && bite >= full, $"swim {run}: bitten {full - bite:0.00} s early");
            double window = Tuning.SafeWindowSeconds * (night ? Tuning.WindowNightFactor : 1) * (depth > Tuning.ShelfDepth ? Tuning.WindowDeepFactor : 1); Assert.InRange(full - wet, window - 0.3, window + 0.3); late.Add(bite - full);
        }
        late.Sort(); log.WriteLine($"48 swims: first bite {late[0]:0.00} to {late[^1]:0.00} s after the window closes, usually {late[24]:0.00}"); Assert.True(late[^1] < 1.2, $"{late[^1]:0.00} s late");
    }

    [Fact]
    public void Nothing_is_made_or_lost_by_moving_things_about()
    {
        var g = new Game(true); var a = g.Join("Ape"); var r = new Random(3); a.WalkTo(WorldGen.CampFire + new Vector3(4, 0, 6), 1); a.Give(ItemId.BuildersHammer); a.Give(ItemId.Wood, 20); a.Give(ItemId.Rope, 9);
        Assert.Equal(RejectReason.None, Chest(g, a)); int chest = a.Find(StructureKind.StashChest).ContainerId; Assert.Equal(RejectReason.None, a.Do(ClientCommand.Open(chest)));
        foreach (var id in new[] { ItemId.Wood, ItemId.PalmFiber, ItemId.Stone, ItemId.StoneAxe, ItemId.HideSatchel, ItemId.BoneArmor, ItemId.Bandage, ItemId.Torch, ItemId.Coconut }) a.Give(id, id < ItemId.Rope ? 25 : 2);
        var before = ItemTable.All.ToDictionary(i => i.Id, i => g.Total(i.Id)); int done = 0;
        SlotRef Any() => r.Next(6) switch { 0 => SlotRef.OfHand((Hand)r.Next(2)), 1 => SlotRef.OfBelt(r.Next(5)), 2 => SlotRef.OfWorn(r.Next(3)), 3 => SlotRef.OfContainer(chest, r.Next(25)), _ => SlotRef.OfPack(r.Next(33)) };
        for (int i = 0; i < 4000; i++)
        {
            ClientCommand c;
            switch (r.Next(12))
            {
                case 0: c = ClientCommand.Drop((Hand)r.Next(2), a.Head + new Vector3(0, 0, 0.4f), Quaternion.Identity, new Vector3(0, 0, r.Next(3)), r.Next(5)); break;
                case 1: case 2: c = ClientCommand.PickUp(g.State.Items.Keys.Skip(r.Next(g.State.Items.Count)).FirstOrDefault(), (Hand)r.Next(2)); break;
                case 3: c = ClientCommand.Craft((ushort)r.Next(1, 8), r.Next(1, 3)); break; // paid for now, taken back below
                default: c = ClientCommand.Move(Any(), Any(), r.Next(4) == 0 ? r.Next(-2, 30) : 0); break;
            }
            if (a.Do(c) == RejectReason.None) done++; while (a.Inv.Queue.Count > 0) Assert.Equal(RejectReason.None, a.Do(ClientCommand.CancelCraft(0)));
            if (i % 3 == 0) g.Tick(); foreach (var id in before) Assert.True(id.Value == g.Total(id.Key), $"after {c.Type}: {id.Key} {id.Value} -> {g.Total(id.Key)}");
        }
        Assert.True(done > 800, $"only {done} went through"); Assert.Equal(InventoryOps.Weight(a.Inv), a.Inv.Weight, 3);
    }

    static RejectReason Chest(Game g, Ape a) => a.Do(ClientCommand.PlaceStructure(StructureKind.StashChest, 0, a.Head + new Vector3(1.6f, 0, 0), Quaternion.Identity));

    /// <summary>All three stations on the beach, burning.</summary>
    static Ape Workshop(Game g)
    {
        var a = g.Join("Smith"); a.WalkTo(WorldGen.CampFire + new Vector3(1.5f, 0, 3), 0.5f); a.Give(ItemId.BuildersHammer); foreach (var (id, n) in new[] { (ItemId.Wood, 20), (ItemId.Stone, 20), (ItemId.Rope, 4), (ItemId.ScrapMetal, 4), (ItemId.Hide, 2) }) a.Give(id, n);
        Vector3 at = a.Head; Assert.Equal(RejectReason.None, a.Do(ClientCommand.PlaceStructure(StructureKind.Workbench, 0, at + new Vector3(1.7f, 0, 0.3f), Quaternion.Identity))); Assert.Equal(RejectReason.None, a.Do(ClientCommand.PlaceStructure(StructureKind.Forge, 0, at + new Vector3(0, 0, 1.7f), Quaternion.Identity)));
        Warm(a); return a;
    }
    static void Warm(Ape a)
    { foreach (var kind in new[] { StructureKind.Campfire, StructureKind.Forge }) { var f = a.Find(kind); if (f.ValueA < 120) { a.Give(ItemId.Blubber, 2); a.Hold(ItemId.Blubber); Assert.Equal(RejectReason.None, a.Do(ClientCommand.Interact(f.Id, 2))); } if (!f.Active) Assert.Equal(RejectReason.None, a.Do(ClientCommand.Interact(f.Id, 1))); } }

    static void EmptyPockets(Ape a) { var i = a.Inv; Array.Clear(i.Hands); Array.Clear(i.Belt); Array.Clear(i.Pack); Array.Clear(i.Worn); InventoryOps.FitPack(i, null); InventoryOps.Touch(i); }

    [Fact]
    public void All_thirty_recipes_can_be_made()
    {
        var g = new Game(true); var a = Workshop(g); Assert.Equal(30, RecipeTable.All.Count);
        foreach (var r in RecipeTable.All)
        {
            Warm(a); EmptyPockets(a); Assert.NotEqual(RejectReason.None, a.Do(ClientCommand.Craft(r.Id))); foreach (var n in r.Inputs) a.Give(n.Id, n.Count);
            Assert.True(a.Make(r.Id) == RejectReason.None, $"{r.Output}"); Assert.Equal(r.OutputCount, a.Count(r.Output)); foreach (var n in r.Inputs) Assert.Equal(0, a.Count(n.Id)); Assert.Empty(a.Inv.Queue);
            if (r.SmashA == ItemId.None) continue;
            EmptyPockets(a); foreach (var n in r.Inputs) a.Give(n.Id, n.Count); a.PutAway(Hand.Left); a.PutAway(Hand.Right); if (r.SmashA == r.SmashB) a.Do(ClientCommand.Move(SlotRef.OfPack(Array.FindIndex(a.Inv.Pack, s => s.Id == r.SmashA)), SlotRef.OfHand(Hand.Left), 1)); g.Run(0.3);
            Assert.True(a.Smash(r.SmashA, r.SmashB), $"smashing {r.Output}"); Assert.Equal(r.OutputCount, a.Count(r.Output)); foreach (var n in r.Inputs) Assert.Equal(0, a.Count(n.Id));
        }
    }

    [Fact]
    public void Everything_on_the_build_wheel_can_be_built_and_taken_down_again()
    {
        var g = new Game(true); var a = g.Join("Ape"); a.Teleport(Game.Sea(1f)); a.Afloat = false; a.Head.Y = Ape.Stand(a.Head); Stock(a, 25 * 4, 25 * 2); int raft = a.Launch(Game.Sea(1.4f), 5, 5, no => Assert.Fail(no.ToString())); Assert.Equal(25, g.State.Rafts[raft].Cells.Count);
        int k = 0;
        foreach (var d in StructureTable.All)
        {
            EmptyPockets(a); a.Give(ItemId.BuildersHammer); if (d.OnRaft) Assert.Equal(RejectReason.MissingIngredients, a.Build(d.Kind, Spot(d, k), 0)); foreach (var n in d.Cost) a.Give(n.Id, n.Count);
            if (!d.OnRaft) continue;
            var spot = Spot(d, k); a.Local = SimMath.ClampLength(spot, 6) with { Y = Tuning.EyeToFeet }; a.Local.X = Math.Clamp(a.Local.X, 0, 6); a.Local.Z = Math.Clamp(a.Local.Z, 0, 6); g.Run(0.2);
            Assert.True(a.Build(d.Kind, spot) == RejectReason.None, $"{d.Kind} at {spot}"); foreach (var n in d.Cost) Assert.Equal(0, a.Count(n.Id)); var s = a.Find(d.Kind); Assert.Equal(raft, s.RaftId);
            if (d.Snap == StructureSnap.CellCenter) k++; if (d.Kind == StructureKind.Anchor) { a.Do(ClientCommand.Interact(s.Id, 4)); g.Run(1); Assert.True(g.State.Rafts[raft].AnchorDown); }
            g.Run(0.3); Assert.Equal(RejectReason.None, a.Do(ClientCommand.Dismantle(raft, default, s.Id))); foreach (var n in d.Cost) Assert.Equal(n.Count / 2, a.Count(n.Id)); Assert.False(g.State.Structures.ContainsKey(s.Id));
        }
        a.Raft = 0; a.Teleport(WorldGen.CampFire + new Vector3(5, 0.62f, 8));
        foreach (var d in StructureTable.All.Where(d => d.OnLand))
        {
            EmptyPockets(a); a.Give(ItemId.BuildersHammer); foreach (var n in d.Cost) a.Give(n.Id, n.Count);
            Assert.True(a.Do(ClientCommand.PlaceStructure(d.Kind, 0, a.Head + new Vector3(0, 0, 1.5f), Quaternion.Identity)) == RejectReason.None, $"{d.Kind} on land"); Assert.Equal(RejectReason.None, a.Do(ClientCommand.Dismantle(0, default, a.Find(d.Kind).Id)));
        }
        // From logs to planks to iron.
        a.Teleport(g.State.Rafts[raft].ToWorld(new Vector3(3, 0.62f, 3))); a.Raft = raft; a.Local = new Vector3(3, 0.62f, 3); g.Run(0.3); EmptyPockets(a); a.Give(ItemId.BuildersHammer); a.Give(ItemId.Plank, 6); a.Give(ItemId.Rope, 1); a.Give(ItemId.MetalIngot, 2);
        Assert.Equal(RejectReason.None, a.Do(ClientCommand.UpgradeCell(raft, new CellCoord(2, 2)))); Assert.Equal(RejectReason.None, a.Do(ClientCommand.UpgradeCell(raft, new CellCoord(2, 2)))); Assert.Equal(CellKind.IronHull, g.State.Rafts[raft].Cells[new CellCoord(2, 2)].Kind);
        Assert.Equal(RejectReason.AlreadyTaken, a.Do(ClientCommand.UpgradeCell(raft, new CellCoord(2, 2))));
    }
    static Vector3 Spot(StructureDef d, int k) => d.Snap == StructureSnap.CellEdge ? new Vector3(3, 0, -0.75f) : new Vector3(k % 5 * 1.5f, 0, (1 + k / 5) * 1.5f);
    static void Stock(Ape a, int wood, int rope) { a.Give(ItemId.BuildersHammer); a.Give(ItemId.Wood, wood); a.Give(ItemId.Rope, rope); }

    [Fact]
    public void A_raft_without_its_middle_is_two_rafts()
    {
        var g = new Game(true); var a = g.Join("Ape"); a.Teleport(Game.Sea(1f)); a.Afloat = false; a.Head.Y = Ape.Stand(a.Head); Stock(a, 40, 20); int raft = a.Launch(Game.Sea(2f), 5, 1); var r = g.State.Rafts[raft];
        a.Give(ItemId.Wood, 8); a.Give(ItemId.Rope, 2); a.Hold(ItemId.BuildersHammer); Assert.Equal(RejectReason.None, a.Build(StructureKind.StashChest, new Vector3(6, 0, 0))); var chest = a.Find(StructureKind.StashChest); a.Give(ItemId.Stone, 7); a.Do(ClientCommand.Open(chest.ContainerId));
        a.Do(ClientCommand.Move(SlotRef.OfHand(Hand.Left), SlotRef.OfContainer(chest.ContainerId, 0))); var was = g.State.WorldPosition(chest); int stones = g.Total(ItemId.Stone);
        Assert.Equal(RejectReason.None, a.Do(ClientCommand.Dismantle(raft, new CellCoord(2, 0), 0)));
        Assert.Equal(2, g.State.Rafts.Count); Assert.All(g.State.Rafts.Values, x => Assert.Equal(2, x.Cells.Count)); Assert.True(Vector3.Distance(was, g.State.WorldPosition(chest)) < 0.05f, "the chest jumped"); Assert.NotEqual(0, chest.RaftId); Assert.True(RaftBuilding.OverDeck(g.State.Rafts[chest.RaftId], chest.Position));
        g.Run(5); Assert.Equal(stones, g.Total(ItemId.Stone)); Assert.All(g.State.Rafts.Values, x => Assert.InRange(x.Position.Y, -1f, 1.5f));
    }

    // ------------------------------------------------------------------ saving, sameness, abuse

    [Fact]
    public void A_saved_world_comes_back_the_same_and_a_damaged_one_is_refused()
    {
        var g = new Game(false, true, 5); var a = g.Join("Ape"); var b = g.Join("Other"); a.Teleport(Game.Sea(1f)); a.Afloat = false; a.Head.Y = Ape.Stand(a.Head); Stock(a, 40, 20); int raft = a.Launch(Game.Sea(2f), 3, 2); a.Give(ItemId.Wood, 30); a.Give(ItemId.Rope, 8); a.Give(ItemId.Cloth, 4); a.Hold(ItemId.BuildersHammer);
        Assert.Equal(RejectReason.None, a.Build(StructureKind.StashChest, new Vector3(1.5f, 0, 1.5f))); Assert.Equal(RejectReason.None, a.Build(StructureKind.Mast, default)); a.Do(ClientCommand.Move(SlotRef.OfPack(0), SlotRef.OfContainer(a.Find(StructureKind.StashChest).ContainerId, 3)));
        a.Do(ClientCommand.DebugSpawn(MonsterKind.Ripjaw, Game.Sea(6))); a.Give(ItemId.PalmFiber, 9); a.Do(ClientCommand.Craft(1, 3)); a.Do(ClientCommand.Drop(Hand.Left, a.Head, Quaternion.Identity, new Vector3(0, 3, -4))); g.Run(20); b.Do(ClientCommand.GiveUp()); g.Run(3);
        var saved = g.Saved(); Assert.Equal(saved, g.Saved()); var again = new Game(ServerWorld.Load(new MemoryStream(saved), new WorldConfig { Seed = 9 })); Assert.Equal(saved, again.Saved());
        var back = again.Join("Ape"); Assert.Equal(g.State.Players[a.Id].Health, back.S.Health); Assert.Equal(a.Inv.Pack, back.Inv.Pack); Assert.Equal(a.Inv.Hands, back.Inv.Hands); Assert.True(Vector3.Distance(a.S.Pose.Head, back.S.Pose.Head) < 0.3f); back.Raft = raft; back.Local = a.Local; again.Run(30); Assert.True(back.Alive);
        var hurt = (byte[])saved.Clone(); hurt[saved.Length / 2] ^= 4; foreach (var bad in new[] { hurt, saved[..^9], saved[..10], Array.Empty<byte>(), new byte[500] }) Assert.Throws<InvalidDataException>(() => ServerWorld.Load(new MemoryStream(bad), new WorldConfig()));
    }

    /// <summary>Wanders between the beach, the rafts and the sea and presses every button there is, sensibly or not.</summary>
    static void MonkeyBusiness(Game g, Ape a, Random r, Vector3[] goals)
    {
        if (!a.Alive || a.S.GrabbedBy != 0) { if (a.Alive && r.Next(6) == 0) a.Do(ClientCommand.ShakeFree(r.NextSingle())); return; }
        if (r.Next(90) == 0) goals[a.Id] = new Vector3(r.NextSingle() * 120 - 60, 0, -60 - r.NextSingle() * 110);
        if (a.Raft == 0) { var to = SimMath.ClampLength(SimMath.Flat(goals[a.Id] - a.Head), 4 * Game.Dt); a.Head += to; a.Velocity = to / Game.Dt; a.Afloat = WorldGen.Depth(a.Head.X, a.Head.Z) > 0.6f; if (!a.Afloat) a.Head.Y = Ape.Stand(a.Head); foreach (var raft in g.State.Rafts.Values) if (RaftBuilding.OverDeck(raft, raft.ToLocal(a.Head)) && r.Next(3) == 0) { a.Raft = raft.Id; a.Local = raft.ToLocal(a.Head) with { Y = 0.62f }; break; } }
        else if (r.Next(900) == 0) { a.Raft = 0; a.Afloat = true; }
        if (r.Next(4) != 0) return;
        var st = g.State; float F() => r.Next(40) == 0 ? new[] { float.NaN, float.PositiveInfinity, -1e30f }[r.Next(3)] : (r.NextSingle() - 0.5f) * 8; Vector3 V() => new(F(), F(), F()); Hand H() => (Hand)(r.Next(30) == 0 ? r.Next(256) : r.Next(2)); int Key<T>(Dictionary<int, T> d) => d.Count == 0 || r.Next(30) == 0 ? r.Next(-5, 1000) : d.Keys.ElementAt(r.Next(d.Count));
        int Near() { int best = r.Next(WorldGen.Nodes.Count); for (int i = r.Next(7); i < WorldGen.Nodes.Count; i += 7) if (Vector3.DistanceSquared(WorldGen.Nodes[i].Position, a.Head) < Vector3.DistanceSquared(WorldGen.Nodes[best].Position, a.Head)) best = i; return best; }
        SlotRef Slot() => new((SlotArea)r.Next(7), r.Next(26), r.Next(2) == 0 ? g.W.OpenContainerOf(a.Id) : Key(st.Containers)); int raftId = a.Raft != 0 ? a.Raft : r.Next(3) == 0 ? 0 : Key(st.Rafts); var cell = new CellCoord(r.Next(-3, 4), r.Next(-3, 4)); int structure = Key(st.Structures);
        a.Do(r.Next(33) switch
        {
            0 => ClientCommand.PickUp(Key(st.Items), H()), 1 => ClientCommand.Drop(H(), a.Head + V() * 0.2f, new Quaternion(F(), F(), F(), F()), V() * 4, r.Next(-1, 4)), 2 or 3 => ClientCommand.Move(Slot(), Slot(), r.Next(-1, 9)), 4 => ClientCommand.Use(Slot()),
            5 => ClientCommand.Craft((ushort)r.Next(33), r.Next(-1, 60)), 6 => ClientCommand.CancelCraft(r.Next(-1, 4)), 7 => ClientCommand.SmashCraft(), 8 => ClientCommand.HitNode(Near(), H(), a.Head + V() * 0.2f, F()), 9 => ClientCommand.PullNode(Near(), H()), 10 or 11 => ClientCommand.HitMonster(Key(st.Monsters), H(), (MonsterPart)r.Next(12), V() * 0.2f, 4 + F()),
            12 => ClientCommand.Butcher(Key(st.Monsters), H(), V() * 0.2f), 13 or 14 => ClientCommand.PlaceCell(raftId, cell, a.Head + V() * 0.4f, F()), 15 => ClientCommand.UpgradeCell(raftId, cell), 16 or 17 => ClientCommand.PlaceStructure((StructureKind)r.Next(42), a.Raft, a.Raft != 0 ? a.Local + V() * 0.3f : a.Head + V() * 0.4f, new Quaternion(F(), F(), F(), F())),
            18 => ClientCommand.Repair(raftId, cell, r.Next(2) * structure), 19 => r.Next(12) == 0 ? ClientCommand.Dismantle(raftId, cell, r.Next(2) * structure) : ClientCommand.Close(1), 20 or 21 => ClientCommand.Interact(structure, r.Next(-1, 10), F(), H()), 22 => ClientCommand.PaddleStroke(raftId, a.Local + V() * 0.1f, V() * 30),
            23 => ClientCommand.AimBallista(structure, F(), F()), 24 => ClientCommand.FireBallista(structure), 25 => ClientCommand.Reel(Key(st.Tethers), F()), 26 => r.Next(4) == 0 ? ClientCommand.CutTether(Key(st.Tethers)) : ClientCommand.TieTether(Key(st.Tethers), structure), 27 => ClientCommand.Open(Key(st.Containers)),
            28 => ClientCommand.DebugGive((ItemId)r.Next(116), r.Next(-1, 14)), 29 => ClientCommand.DebugGive(new[] { ItemId.BuildersHammer, ItemId.Harpoon, ItemId.BoomCoconut, ItemId.Wood, ItemId.Rope, ItemId.BallistaBolt }[r.Next(6)], 12), 30 => ClientCommand.SetLook(r.Next(3) == 0 ? "<b>\u0001" : "Ape" + r.Next(5), (uint)r.Next()),
            31 => r.Next(60) == 0 ? ClientCommand.GiveUp() : ClientCommand.ShakeFree(F()), _ => new ClientCommand { Type = (CommandType)r.Next(256), A = r.Next(-3, 300), B = r.Next(-3, 300), C = r.Next(-3, 9), F = F(), P = V(), V = V(), Q = Quaternion.Identity },
        });
        if (r.Next(700) == 0) a.Do(ClientCommand.DebugSpawn((MonsterKind)r.Next(5), Game.Sea(4 + r.Next(9)) + V()));
    }

    static void Sound(WorldState s)
    {
        void Ok(bool fine, string what) { if (!fine) Assert.Fail($"{s.Time:0.0} s: {what}"); }
        foreach (var p in s.Players.Values) Ok(SimMath.IsFinite(p.Pose.Head) && SimMath.IsFinite(p.Health + p.Hunger + p.Thirst + p.Bleeding + p.HuntMeter) && p.Health <= 100 && SimMath.IsFinite(p.Pose.Velocity), $"player {p.Id}");
        foreach (var m in s.Monsters.Values) Ok(SimMath.IsFinite(m.Position) && SimMath.IsFinite(m.Velocity) && MathF.Abs(m.Rotation.Length() - 1) < 0.01f && m.Position.Y < 25 && m.Position.Length() < 1200, $"{m.Kind} {m.Id} {m.Action} at {m.Position}");
        foreach (var r in s.Rafts.Values) Ok(SimMath.IsFinite(r.Position) && SimMath.IsFinite(r.Velocity) && MathF.Abs(r.Rotation.Length() - 1) < 0.01f && r.Cells.Count > 0 && r.Velocity.Length() < 25 && MathF.Abs(r.Position.Y) < 8, $"raft {r.Id} at {r.Position} going {r.Velocity}");
        foreach (var i in s.Items.Values) Ok(SimMath.IsFinite(i.Position) && SimMath.IsFinite(i.Velocity) && (i.ContainerId == 0 ? !i.Stack.IsEmpty : s.Containers.ContainsKey(i.ContainerId)), $"item {i.Id} {i.Stack} {i.Motion} at {i.Position}");
        foreach (var t in s.Tethers.Values) Ok(s.Items.ContainsKey(t.ItemEntity) && SimMath.IsFinite(t.RestLength + t.Tension01), $"tether {t.Id}");
        foreach (var c in s.Structures.Values) Ok(SimMath.IsFinite(c.Position) && (c.RaftId == 0 || s.Rafts.ContainsKey(c.RaftId)) && SimMath.IsFinite(c.ValueA + c.ValueB), $"{c.Kind} {c.Id} on raft {c.RaftId}");
    }

    static Game Riot(uint seed, double seconds, List<double> ms = null)
    {
        var g = new Game(false, true, seed); var r = new Random((int)seed); var goals = new Vector3[9]; for (int i = 0; i < 8; i++) g.Join("Ape" + i); for (int i = 1; i < 9; i++) goals[i] = Game.Sea(2);
        for (int i = 0; g.T < seconds; i++)
        { foreach (var a in g.Apes) MonkeyBusiness(g, a, r, goals); foreach (var a in g.Apes) a.SendPose(); long t = Stopwatch.GetTimestamp(); g.W.Tick(Game.Dt); ms?.Add((Stopwatch.GetTimestamp() - t) * 1000.0 / Stopwatch.Frequency); g.W.DrainEvents(g.Fresh); foreach (var e in g.Fresh) foreach (var a in g.Apes) a.Hear(e); g.Fresh.Clear(); if (i % 10 == 0) Sound(g.State); }
        return g;
    }

    [Fact]
    public void Eight_apes_run_riot_for_ten_minutes_and_nothing_breaks()
    {
        var ms = new List<double>(); var g = Riot(4, 600, ms); ms.Sort(); var s = g.State;
        log.WriteLine($"10 minutes, 8 apes: tick mean {ms.Average():0.000} ms, 99% {ms[ms.Count * 99 / 100]:0.00}, worst {ms[^1]:0.0}; deaths {g.Apes.Sum(a => a.S.Deaths)}, kills {g.Apes.Sum(a => a.S.Kills)}, rafts {s.Rafts.Count}, structures {s.Structures.Count}, animals {s.Monsters.Count}, items {s.Items.Count}");
    }

    [Fact]
    public void The_same_players_doing_the_same_things_make_the_same_world()
    {
        var a = Riot(11, 150); var b = Riot(11, 150); Assert.Equal(a.Saved(), b.Saved()); Assert.Equal(a.State.Monsters.Count, b.State.Monsters.Count);
        foreach (var m in a.State.Monsters.Values) { var o = b.State.Monsters[m.Id]; Assert.Equal(m.Position, o.Position); Assert.Equal(m.Action, o.Action); Assert.Equal(m.Health01, o.Health01); }
    }

    [Fact]
    public void A_full_house_costs_well_under_a_millisecond()
    {
        var g = new Game(false, true, 2); for (int i = 0; i < 8; i++) g.Join("Ape" + i);
        for (int i = 0; i < 4; i++) { var a = g.Apes[i]; a.Teleport(Game.Sea(3) + new Vector3(i * 16 - 24, 0, 0), true); Stock(a, 70, 40); Assert.NotEqual(0, a.Launch(a.Head with { Y = 0, X = a.Head.X + 2 }, 4, 4, no => Assert.Fail(no.ToString()))); var pal = g.Apes[i + 4]; pal.Teleport(g.State.Rafts[a.Raft].ToWorld(new Vector3(3, 0.62f, 3))); pal.Raft = a.Raft; pal.Local = new Vector3(3, 0.62f, 3); }
        for (int i = 0; g.State.Monsters.Count < 22 && i < 60; i++) { g.Apes[0].Do(ClientCommand.DebugSpawn(i % 8 == 7 ? MonsterKind.Hookmaw : MonsterKind.Ripjaw, Game.Sea(9) + new Vector3(i * 3 - 40, -3, 0))); g.Tick(); }
        for (int i = 0; i < 4; i++) { g.Apes[i].Raft = 0; g.Apes[i].Afloat = true; } var ms = new List<double>(4096); int animals = 0; long junk = 0;
        for (int i = 0; i < 1800; i++)
        { foreach (var a in g.Apes) { a.SendPose(); if (a.S.Health < 60) a.Inv.KnownRecipes.Clear(); } long m = GC.GetAllocatedBytesForCurrentThread(), t = Stopwatch.GetTimestamp(); g.W.Tick(Game.Dt); if (i > 300) { ms.Add((Stopwatch.GetTimestamp() - t) * 1000.0 / Stopwatch.Frequency); junk += GC.GetAllocatedBytesForCurrentThread() - m; } g.W.DrainEvents(g.Fresh); g.Fresh.Clear(); animals = Math.Max(animals, g.State.Monsters.Count); }
        ms.Sort(); log.WriteLine($"8 players, {animals} animals, {g.State.Rafts.Count} rafts: mean {ms.Average():0.000} ms, 99% {ms[ms.Count * 99 / 100]:0.00}, worst {ms[^1]:0.00}; {junk / ms.Count} bytes per tick"); Assert.True(ms.Average() < 1, $"{ms.Average():0.00} ms"); Assert.True(junk / ms.Count < 512, $"{junk / ms.Count} bytes per tick");
    }

    [Fact]
    public void Nonsense_is_refused_and_leaves_no_trace()
    {
        var g = new Game(true); var a = g.Join("Ape"); a.Teleport(Game.Sea(1f)); a.Afloat = false; a.Head.Y = Ape.Stand(a.Head); Stock(a, 60, 30); int raft = a.Launch(Game.Sea(2f), 2, 2); a.Hold(ItemId.BuildersHammer); int fire = g.State.Structures.Values.First(s => s.Kind == StructureKind.Campfire).Id, conch = g.State.Items.Keys.First(); var nan = new Vector3(float.NaN, 0, 0); var h = Hand.Right; var q = Quaternion.Identity; const int big = int.MaxValue;
        var bad = new List<ClientCommand>
        {
            ClientCommand.PickUp(-1, h), ClientCommand.PickUp(big, h), ClientCommand.PickUp(conch, h), ClientCommand.PickUp(conch, (Hand)7), ClientCommand.Drop((Hand)9, a.Head, q, default), ClientCommand.Drop(h, nan, q, default), ClientCommand.Drop(h, a.Head, new Quaternion(float.NaN, 0, 0, 1), default),
            ClientCommand.Move(SlotRef.OfPack(200), SlotRef.OfPack(1)), ClientCommand.Move(SlotRef.OfPack(0), SlotRef.OfPack(200)), ClientCommand.Move(SlotRef.OfPack(0), new SlotRef(SlotArea.Hand, 5)), ClientCommand.Move(SlotRef.OfContainer(77, 0), SlotRef.OfPack(3)), ClientCommand.Move(SlotRef.OfPack(0), SlotRef.OfContainer(-1, 0)), ClientCommand.Move(default, SlotRef.OfPack(3)), ClientCommand.Move(SlotRef.OfPack(0), SlotRef.OfWorn(0)),
            ClientCommand.Use(default), ClientCommand.Use(SlotRef.OfPack(99)), ClientCommand.Use(SlotRef.OfPack(0)), ClientCommand.Craft(0), ClientCommand.Craft(999), ClientCommand.Craft(24, 50), ClientCommand.Craft(1, 50), ClientCommand.CancelCraft(-1), ClientCommand.CancelCraft(5), ClientCommand.SmashCraft(),
            ClientCommand.HitNode(-1, h, a.Head, 4), ClientCommand.HitNode(big, h, a.Head, 4), ClientCommand.HitNode(5, h, nan, 4), ClientCommand.HitNode(5, h, a.Head, float.PositiveInfinity), ClientCommand.PullNode(3, h), ClientCommand.HitMonster(-5, h, MonsterPart.Eye, default, 4), ClientCommand.Butcher(12345, h, default),
            ClientCommand.PlaceCell(raft, new CellCoord(100, 100), default, 0), ClientCommand.PlaceCell(raft, new CellCoord(9, 9), default, 0), ClientCommand.PlaceCell(raft, new CellCoord(0, 0), default, 0), ClientCommand.PlaceCell(0, default, nan, 0), ClientCommand.PlaceCell(0, default, new Vector3(0, 0, 48), 0), ClientCommand.PlaceCell(0, default, Game.Sea(20), 0), ClientCommand.PlaceCell(-3, default, default, 0), ClientCommand.UpgradeCell(9999, default), ClientCommand.UpgradeCell(raft, new CellCoord(7, 7)), ClientCommand.UpgradeCell(raft, default),
            ClientCommand.PlaceStructure(StructureKind.Idol, raft, default, q), ClientCommand.PlaceStructure((StructureKind)255, raft, default, q), ClientCommand.PlaceStructure(StructureKind.Mast, 0, a.Head, q), ClientCommand.PlaceStructure(StructureKind.StashChest, 0, Game.Sea(3), q), ClientCommand.PlaceStructure(StructureKind.StashChest, raft, new Vector3(1e9f, 0, 0), q), ClientCommand.PlaceStructure(StructureKind.StashChest, 0, new Vector3(1e30f, 0, 1e30f), q), ClientCommand.Repair(raft, default, 0), ClientCommand.Repair(raft, default, big), ClientCommand.Repair(-1, default, 0),
            ClientCommand.Dismantle(raft, new CellCoord(5, 5), 0), ClientCommand.Dismantle(0, default, 1), ClientCommand.Dismantle(0, default, fire), ClientCommand.Interact(big, 1), ClientCommand.Interact(fire, 1), ClientCommand.Interact(fire, 99), ClientCommand.PaddleStroke(-1, default, Vector3.UnitZ), ClientCommand.PaddleStroke(raft, nan, Vector3.UnitZ), ClientCommand.PaddleStroke(raft, new Vector3(50, 0, 0), Vector3.UnitZ),
            ClientCommand.AimBallista(fire, 0, 0), ClientCommand.FireBallista(-1), ClientCommand.Reel(4, 1), ClientCommand.CutTether(4), ClientCommand.TieTether(4, fire), ClientCommand.Open(1234), ClientCommand.ShakeFree(1), new ClientCommand { Type = CommandType.None, Q = q }, new ClientCommand { Type = (CommandType)99, Q = q }, new ClientCommand { Type = (CommandType)255, Q = q }, ClientCommand.DebugGive((ItemId)5000, 1), ClientCommand.DebugSpawn(MonsterKind.Leviathan, a.Head),
        };
        foreach (var c in bad) { g.Run(0.4); var before = g.Saved(); var no = a.Do(c); Assert.True(no != RejectReason.None, $"{c.Type} {c.A} {c.B} {c.C} was accepted"); Assert.True(before.AsSpan().SequenceEqual(g.Saved()), $"{c.Type} {c.A} {c.B} {c.C} ({no}) changed something"); }
        var honest = new Game(true, false); var p = honest.Join("Ape"); foreach (var c in new[] { ClientCommand.DebugGive(ItemId.Wood, 5), ClientCommand.DebugHour(3), ClientCommand.DebugTeleport(default), ClientCommand.DebugSpawn(MonsterKind.Ripjaw, Game.Sea(5)) }) Assert.NotEqual(RejectReason.None, p.Do(c)); Assert.Equal(0, p.Count(ItemId.Wood));
        honest.W.SubmitPose(p.Id, new PlayerPose { Head = nan }); honest.W.SubmitPose(p.Id, new PlayerPose { Head = new Vector3(300, 0, 0) }); honest.W.SubmitPose(200, default); honest.W.SubmitCommand(77, ClientCommand.GiveUp()); honest.W.SubmitVoiceLevel(p.Id, float.NaN); honest.Tick(); Assert.True(SimMath.FlatDistance(p.S.Pose.Head, WorldGen.SpawnPoint(0)) < 1);
    }

    // ------------------------------------------------------------------ the big ones

    [Fact]
    public void A_Hookmaw_can_be_shaken_off_and_swallows_whoever_does_not_try()
    {
        foreach (bool fights in new[] { true, false })
        {
            int caught = 0, freed = 0, eaten = 0;
            for (uint seed = 1; seed <= 6; seed++)
            {
                var g = new Game(true, true, seed); var a = g.Join("Ape"); var at = Game.Sea(9); a.Teleport(at with { Y = 40 }); g.Run(1); a.Do(ClientCommand.DebugSpawn(MonsterKind.Hookmaw, at + new Vector3(18, -4, 0))); a.Teleport(at, true); bool held = false; g.On += e => { held |= e.Type == EventType.PlayerGrabbed; if (e.Type == EventType.PlayerReleased && a.Alive) freed++; if (e.Type == EventType.PlayerDied && e.C == (int)DeathCause.Hookmaw) eaten++; };
                g.Until(() => a.S.GrabbedBy != 0 || !a.Alive, 40); if (a.S.GrabbedBy == 0) continue; caught++; g.Until(() => { if (fights) a.Do(ClientCommand.ShakeFree(1)); return a.S.GrabbedBy == 0; }, 12);
            }
            log.WriteLine($"Hookmaw, {(fights ? "fighting back" : "limp")}: caught {caught} of 6, freed {freed}, eaten {eaten}"); Assert.True(caught >= 4); if (fights) Assert.True(freed >= caught - 1); else Assert.True(eaten >= caught - 1);
        }
    }

    [Fact]
    public void Harpoons_hold_and_boom_coconuts_boom()
    {
        var g = new Game(true); var a = g.Join("Ape"); a.Teleport(Game.Sea(1f)); a.Afloat = false; a.Head.Y = Ape.Stand(a.Head); Stock(a, 40, 20); int raft = a.Launch(Game.Sea(5f), 3, 3); if (raft == 0) { a.Teleport(Game.Sea(5f), true); raft = a.Launch(Game.Sea(5f), 3, 3); } a.Local = new Vector3(1.5f, 0.62f, 0); g.Run(1);
        a.Do(ClientCommand.DebugSpawn(MonsterKind.Ripjaw, a.Head + new Vector3(0, -1.5f, -4))); var m = a.Nearest(MonsterKind.Ripjaw); EmptyPockets(a); a.Give(ItemId.Harpoon, 1); a.Give(ItemId.BoomCoconut, 4); bool boom = false, stuck = false; float hit = 0; g.On += e => { boom |= e.Type == EventType.Explosion; stuck |= e.Type == EventType.ItemEmbedded && e.B == (int)AnchorKind.Monster; if (e.Type == EventType.MonsterHit && hit == 0) hit = e.F; };
        for (int i = 0; i < 12 && !stuck; i++) { a.Hold(ItemId.Harpoon); var to = m.Position + m.Velocity * 0.15f - a.Head; a.Do(ClientCommand.Drop(Hand.Right, a.Head + SimMath.SafeNormalize(to, Vector3.UnitZ) * 0.5f, SimMath.Look(SimMath.SafeNormalize(to, Vector3.UnitZ)), SimMath.SafeNormalize(to, Vector3.UnitZ) * 20)); g.Until(() => stuck, 1); if (!stuck) { foreach (var t in g.State.Tethers.Keys.ToArray()) a.Do(ClientCommand.CutTether(t)); EmptyPockets(a); a.Give(ItemId.Harpoon); a.Give(ItemId.BoomCoconut, 4); m = a.Nearest(MonsterKind.Ripjaw) ?? m; } }
        Assert.True(stuck, "twelve throws and not one hit"); Assert.InRange(hit, 20, 200); Assert.Single(g.State.Tethers); g.Run(2);
        a.Hold(ItemId.BoomCoconut); Assert.Equal(RejectReason.None, a.Do(ClientCommand.Use(SlotRef.OfHand(Hand.Right)))); var cells = g.State.Rafts[raft].Cells.Values.Sum(c => c.Health01); a.Do(ClientCommand.Drop(Hand.Right, a.Head + new Vector3(0, -0.3f, 0.5f), Quaternion.Identity, default)); double lit = g.T; a.Raft = 0; a.Teleport(WorldGen.SpawnPoint(0)); Assert.True(g.Until(() => boom, 6)); Assert.InRange(g.T - lit, 3, 4.2);
        g.Run(0.5); Assert.True(!g.State.Rafts.TryGetValue(raft, out var r) || r.Cells.Values.Sum(c => c.Health01) < cells - 0.5f, "the raft did not mind"); Assert.True(a.Alive);
    }
}

