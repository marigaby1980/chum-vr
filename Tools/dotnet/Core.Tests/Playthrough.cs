using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chum.Core;
using Xunit;
using Xunit.Abstractions;

/// <summary>
/// Plays the game from the first piece of driftwood to the lit beacon and writes down what happened, in Docs/playthrough.txt.
/// The apes are scripts, the rules are the real ones.
/// </summary>
public class Playthrough
{
    readonly ITestOutputHelper output; readonly List<string> log = new(); Game g; double began;
    public Playthrough(ITestOutputHelper output) { this.output = output; }

    void Say(string s) { var t = TimeSpan.FromSeconds(g.T - began); log.Add($"{(int)t.TotalMinutes:00}:{t.Seconds:00}  {s}"); }
    void Must(bool fine, string what) { if (fine) return; Say("STOPPED HERE: " + what); Assert.Fail(what); }
    static string Folder([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "../../../Docs"));
    string Clock => $"{(int)g.State.Hour:00}:{(int)(g.State.Hour % 1 * 60):00}";
    static string Compass(Vector3 v) => new[] { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" }[(int)MathF.Round((MathF.Atan2(v.X, v.Z) / MathF.PI * 4 + 8)) % 8];
    static string Name(ItemId id) => ItemTable.Get(id).Name.ToLowerInvariant();
    static string Pocket(Ape a) => string.Join(", ", a.Inv.Hands.Concat(a.Inv.Belt).Concat(a.Inv.Pack).Where(s => !s.IsEmpty).GroupBy(s => s.Id).OrderBy(x => x.Key).Select(x => $"{x.Sum(s => s.Count)} {Name(x.Key)}"));

    [Fact]
    public void The_game_can_be_played_from_start_to_finish()
    {
        log.Add("CHUM, played by a script"); log.Add("");
        log.Add("Apes steered by a script play the real rules of the game here, without a headset and without pictures."); log.Add("They move at an ape's pace and can only ask for what a player can ask for. Times are minutes:seconds of play."); log.Add("This file is written again every time the tests in Tools/dotnet/Core.Tests run."); log.Add("");
        try { Alone(); log.Add(""); Together(); }
        finally { try { File.WriteAllLines(Path.Combine(Folder(), "playthrough.txt"), log); } catch (IOException) { } foreach (var l in log) output.WriteLine(l); }
    }

    // ------------------------------------------------------------------ part one: one ape, nothing given

    void Alone()
    {
        log.Add("PART 1: ONE APE, EMPTY HANDS"); log.Add("Nothing is given to it, and the tester's commands are switched off."); log.Add("");
        g = new Game(new ServerWorld(new WorldConfig { Seed = 7 })); began = g.T; var a = g.Join("Bobo"); g.Tick(); int stabs = 0; bool telling = false; double wetAt = 0;
        g.On += e =>
        {
            if (e.Type == EventType.MonsterHit && e.B == a.Id) stabs++;
            if (!telling || e.A != a.Id) return;
            if (e.Type == EventType.HuntPhaseChanged)
            {
                if (e.B == (int)HuntPhase.Splash) wetAt = e.Time; int fins = g.State.Monsters.Values.Count(m => m.TargetPlayer == a.Id);
                if (e.B == (int)HuntPhase.Noticed) Say($"{e.Time - wetAt:0.0} s in the water: noticed. Shapes come up from the dark."); else if (e.B == (int)HuntPhase.Closing) Say($"{e.Time - wetAt:0.0} s: {fins} fins are circling."); else if (e.B == (int)HuntPhase.Swarm) Say($"{e.Time - wetAt:0.0} s: the safe time is over.");
            }
            if (e.Type == EventType.PlayerBitten) Say($"{e.Time - wetAt:0.0} s: bitten for {e.F:0}{(e.C != 0 ? ", and that was " + Limb((LimbFlags)e.C) : "")}. Health {MathF.Max(0, a.S.Health):0}.");
            if (e.Type == EventType.PlayerDied) Say($"Eaten by {(DeathCause)e.C switch { DeathCause.Ripjaws => "Ripjaws", DeathCause.Hookmaw => "a Hookmaw", _ => ((DeathCause)e.C).ToString() }} after a life of {e.F / 60:0.0} minutes. Everything it carried is floating in a bag.");
        };

        Say($"Bobo wakes up on the beach at {Clock} with empty hands.");
        Must(a.Gather(NodeKind.DriftwoodPile, ItemId.Wood, 8) && a.Gather(NodeKind.StonePile, ItemId.Stone, 10) && a.Gather(NodeKind.FiberBush, ItemId.PalmFiber, 14), "could not gather by hand"); Say($"Has pulled together {Pocket(a)} by hand.");
        Must(a.Smash(ItemId.Wood, ItemId.Stone), "could not make an axe"); Say("Bangs a stone against a piece of wood: a stone axe.");
        Must(a.Make(1, 2) == RejectReason.None && a.Make(4) == RejectReason.None, "could not make a hammer"); Say("Twists fiber into rope and makes a builder's hammer.");
        Must(a.Gather(NodeKind.PalmTree, ItemId.Wood, 48, ItemId.StoneAxe), "could not chop enough wood"); Say($"Has felled {Enumerable.Range(0, WorldGen.Nodes.Count).Count(i => WorldGen.Nodes[i].Kind == NodeKind.PalmTree && g.State.Nodes[i].Health01 <= 0)} palms and has {a.Count(ItemId.Wood)} wood.");
        Must(Coconuts(a), "could not get at the coconuts");
        Must(a.Gather(NodeKind.FiberBush, ItemId.PalmFiber, 80), "ran out of fiber"); Must(a.Make(1, 20) == RejectReason.None && a.Make(7, 4) == RejectReason.None, "could not make rope and cloth"); Say($"Rope and sailcloth are done. In the pack: {Pocket(a)}.");
        Must(a.Gather(NodeKind.BonePile, ItemId.Bone, 4) && a.Make(15) == RejectReason.None && a.Make(6, 2) == RejectReason.None && a.Make(9) == RejectReason.None, "could not make knife, spears and paddle"); Say("Found old bones. Makes a bone knife, two wooden spears and a paddle.");
        Must(a.WalkTo(WorldGen.CampFire, 2) && Light(a, 2), "could not light the fire"); Say($"Lights the old campfire on the beach. It is {Clock}.");

        Must(a.WalkTo(Game.Sea(0.45f), 0.6f), "could not get to the water"); int raft = a.Launch(a.Head + new Vector3(-0.75f, 0, -4.4f), 2, 2, no => Say($"The raft was refused: {no}")); Must(raft != 0, "no raft"); Say("Builds a raft of four log squares in the shallows.");
        Must(a.Build(StructureKind.Mast, new Vector3(0, 0, 0)) == RejectReason.None && a.Build(StructureKind.Rudder, new Vector3(1.5f, 0, 2.2f)) == RejectReason.None, "no mast or rudder"); Say("Puts up a mast with a sail and hangs a rudder on the back.");
        var out0 = Game.Sea(1) + new Vector3(0, 0, -45); double t1 = g.T; Must(a.PaddleTo(() => out0, 5, 240), "could not paddle out"); var r = g.State.Rafts[raft]; Say($"Paddles through a gap in the reef and out to {WorldGen.Depth(r.Position.X, r.Position.Z):0} m of water, {SimMath.FlatDistance(r.Position, WorldGen.CampFire):0} m from the fire, in {g.T - t1:0} s.");
        var mast = a.Find(StructureKind.Mast); g.Run(15); var from = r.Position; g.Run(20); float drift = SimMath.FlatDistance(from, r.Position); from = r.Position; a.Do(ClientCommand.Interact(mast.Id, 3, 1)); g.Run(20); float sailed = SimMath.FlatDistance(from, r.Position);
        Say($"Puts the paddle down. With the sail furled the raft drifts {drift:0} m in 20 s, with the sail up it makes {sailed:0} m towards the {Compass(r.Position - from)} (wind {g.State.WindSpeed:0.0} m/s towards the {Compass(new Vector3(MathF.Sin(g.State.WindHeading), 0, MathF.Cos(g.State.WindHeading)))})."); a.Do(ClientCommand.Interact(mast.Id, 3, 0)); Must(sailed > drift + 3, "the sail does nothing");
        if (WorldGen.Depth(a.Head.X, a.Head.Z) < 3) a.PaddleTo(() => out0, 6, 120);

        MonsterState prey = null; bool eaten = false;
        for (int i = 0; i < 3 && prey == null && !eaten; i++) { prey = a.Hunt(MonsterKind.Ripjaw, ItemId.WoodenSpear, 150, Say); eaten = !a.Alive; }
        Must(!eaten, "eaten while hunting"); Must(prey != null, "no Ripjaw came within reach of the spear"); Say($"Kills a Ripjaw with {stabs} stabs of a wooden spear, standing on the raft. Health {a.S.Health:0}.");
        Must(a.CutUp(prey.Id, ItemId.BoneKnife, 200), "could not cut up the Ripjaw"); Say($"Paddles over and cuts it up. In the pack now: {Pocket(a)}."); Must(a.Count(ItemId.RawMeat) > 0, "no meat");

        Must(a.PaddleTo(() => Game.Sea(0.9f), 3, 300) && a.WalkTo(WorldGen.CampFire, 2), "did not get home"); Say("Paddles home and beaches the raft."); int meat = Math.Min(3, a.Count(ItemId.RawMeat)); Must(Light(a, 2) && a.Make(11, meat) == RejectReason.None, "could not cook"); float hungry = a.S.Hunger;
        Must(a.Hold(ItemId.CookedMeat) && a.Do(ClientCommand.Use(SlotRef.OfHand(Hand.Right))) == RejectReason.None, "could not eat"); a.Hold(ItemId.Coconut); a.Do(ClientCommand.Use(SlotRef.OfHand(Hand.Right))); Say($"Cooks {meat} pieces of meat and eats one: food {hungry:0} to {a.S.Hunger:0}. Drinks a coconut: water {a.S.Thirst:0}.");
        if (a.Count(ItemId.Wood) < 12) Must(a.Gather(NodeKind.PalmTree, ItemId.Wood, 12, ItemId.StoneAxe), "no wood for a workbench"); if (a.Count(ItemId.Stone) < 4) Must(a.Gather(NodeKind.StonePile, ItemId.Stone, 4), "no stone for a workbench"); Must(a.WalkTo(WorldGen.CampFire + new Vector3(1.2f, 0, 1.2f), 0.4f), "lost the way");
        a.Raft = 0; Must(a.Build(StructureKind.Workbench, a.Head + new Vector3(1.6f, 0, 0)) == RejectReason.None && a.Make(14, 2) == RejectReason.None, "no workbench"); Say($"Builds a workbench next to the fire and saws the first {a.Count(ItemId.Plank)} planks. It is {Clock}.");

        Say("Now what the game warns about: Bobo wades in, swims out and stays there."); telling = true; int deaths = a.S.Deaths; var owned = a.Inv.Hands.Concat(a.Inv.Belt).Concat(a.Inv.Pack).Where(x => !x.IsEmpty).Select(x => x.Id).ToHashSet(); Must(a.WalkTo(Game.Sea(0.45f), 0.6f), "could not get to the water"); a.SwimTo(() => Game.Sea(3), 0.5f); g.Until(() => a.S.Deaths > deaths, 60); Must(a.S.Deaths > deaths, "nobody came to eat it"); double died = g.T;
        Must(g.Until(() => a.Alive, 20), "never woke up again"); telling = false; Say($"Wakes up on the beach {g.T - died:0.0} s later with {(Pocket(a).Length == 0 ? "empty hands" : Pocket(a))}, all limbs back, health {a.S.Health:0}.");
        Must(Fetch(a, out string how), "could not get the bag back: " + how); Say(how); var gone = owned.Where(x => a.Count(x) == 0).Select(Name).ToList(); Say($"Has back what was in the bag: {Pocket(a)}.{(gone.Count > 0 ? $" Lost for good: {string.Join(", ", gone)}, which was in a hand that got bitten off." : "")}");
        Say($"End of part 1. {a.S.Kills} Ripjaw killed, eaten {a.S.Deaths} time, {g.State.Rafts.Count} raft on the beach.");
    }

    static string Limb(LimbFlags l) => l switch { LimbFlags.LegLeft => "the left leg", LimbFlags.LegRight => "the right leg", LimbFlags.ArmLeft => "the left arm", LimbFlags.ArmRight => "the right arm", _ => "a limb" };

    bool Light(Ape a, int logs)
    { var f = a.Find(StructureKind.Campfire); if (!f.Active || f.ValueA < 60) for (int i = 0; i < logs; i++) if (!a.Hold(ItemId.Wood) || a.Do(ClientCommand.Interact(f.Id, 2)) != RejectReason.None) return false; return f.Active || a.Do(ClientCommand.Interact(f.Id, 1)) == RejectReason.None; }

    bool Coconuts(Ape a)
    {
        int best = -1; for (int i = 0; i < WorldGen.Nodes.Count; i++) if (WorldGen.Nodes[i].Kind == NodeKind.PalmTree && g.State.Nodes[i].Health01 >= 1 && (best < 0 || Vector3.Distance(WorldGen.Nodes[i].Position, a.Head) < Vector3.Distance(WorldGen.Nodes[best].Position, a.Head))) best = i;
        var n = WorldGen.Nodes[best]; if (!a.WalkTo(n.Position, 0.7f)) return false; float ground = a.Head.Y, top = n.Position.Y + NodeTable.Get(n.Kind).Height * n.Scale - 1;
        a.PutAway(Hand.Left); a.PutAway(Hand.Right); while (a.Head.Y < top) { a.Head.Y += 2.5f * Game.Dt; g.Tick(); } bool got = a.Do(ClientCommand.PullNode(best, Hand.Right)) == RejectReason.None; while (a.Head.Y > ground) { a.Head.Y -= 5 * Game.Dt; g.Tick(); }
        Say($"Climbs a palm, {top - ground:0} m up, and comes back with {a.Count(ItemId.Coconut)} coconuts."); return got;
    }

    /// <summary>In, grab, out again before the window closes. That is the whole trick of this game.</summary>
    bool Fetch(Ape a, out string how)
    {
        how = "the bag is gone"; g.Run(12); var bag = g.State.Items.Values.FirstOrDefault(i => i.OwnerId == a.Id && i.ContainerKind == ContainerKind.ChumBag && i.ContainerId != 0); if (bag == null) return false;
        Vector3 At() => g.State.WorldPosition(bag); if (!a.WalkTo(At(), 2)) a.WalkTo(At(), 14); // as near as one can get with dry feet
        double t0 = -1; float most = 0; g.On += e => { if (t0 < 0 && e.Type == EventType.HuntPhaseChanged && e.A == a.Id && e.B == (int)HuntPhase.Splash) t0 = e.Time; }; g.Every = () => most = MathF.Max(most, a.S.HuntMeter); var shore = a.Head; float far = SimMath.FlatDistance(shore, At()); how = "eaten on the way";
        if (!a.SwimTo(At, 1.5f)) return false; var no = a.Do(ClientCommand.Open(bag.ContainerId)); if (no != RejectReason.None) { how = $"{no}, it is at {At()}, {bag.Motion}, and the ape at {a.Head}"; return false; }
        for (int i = 0; g.State.Containers.TryGetValue(bag.ContainerId, out var c) && i < c.Slots.Length; i++) if (!c.Slots[i].IsEmpty) for (int k = 0; k < a.Inv.Pack.Length; k++) if (a.Inv.Pack[k].IsEmpty) { a.Do(ClientCommand.Move(SlotRef.OfContainer(bag.ContainerId, i), SlotRef.OfPack(k))); if (i % 3 == 2) g.Tick(); break; }
        a.SwimTo(() => shore, 0.6f); g.Every = null; how = $"Swims {far:0} m out to the bag, empties it and is back on the beach{(t0 > 0 ? $" {g.T - t0:0.0} s after the splash" : "")}, having used {most * 100:0}% of the safe time. Not a scratch: health {a.S.Health:0}."; return a.Alive;
    }

    // ------------------------------------------------------------------ part two: the end of the game

    void Together()
    {
        log.Add("PART 2: THREE APES AND THE LEVIATHAN"); log.Add("To keep this short the tester's commands hand out the building materials, call the Leviathan and skip the voyage home."); log.Add("Building, loading, aiming, shooting, cutting up, climbing and lighting the beacon go by the same rules as for players."); log.Add("");
        g = new Game(new ServerWorld(new WorldConfig { Seed = 3, AllowDebug = true, StartHour = 8 })); began = g.T; var crew = new[] { g.Join("Bobo"), g.Join("Kiki"), g.Join("Momo") }; var a = crew[0]; g.Run(1); int lost = 0, hits = 0, lines = 0; float dealt = 0; int beast = 0; bool dead = false, lit = false; var was = MonsterAction.Cruise; int half = 0;
        g.On += e =>
        {
            if (e.Type == EventType.CellDestroyed) lost++; if (e.Type == EventType.MonsterHit && e.A == beast) { hits++; dealt += e.F; } if (e.Type == EventType.MonsterDied && e.A == beast) dead = true; if (e.Type == EventType.BeaconLit) lit = true;
            if (e.Type == EventType.PlayerDied) Say($"{g.State.Players[(byte)e.A].Name} is gone ({((DeathCause)e.C == DeathCause.Leviathan ? "the Leviathan" : ((DeathCause)e.C).ToString())})."); if (e.Type == EventType.RaftSplit) Say("The raft breaks in two.");
        };
        g.Every = () =>
        {
            if (beast == 0 || dead || !g.State.Monsters.TryGetValue(beast, out var m)) return;
            if (m.Action != was) { was = m.Action; if (lines < 9) { if (was == MonsterAction.RamRaft) { lines++; Say("It comes for the raft, jaws open."); } if (was == MonsterAction.Coil) { lines++; Say("It winds itself around the raft and squeezes."); } if (was == MonsterAction.Breach) { lines++; Say("It leaves the water."); } } }
            int part = (int)((1 - m.Health01) * 4); if (part > half) { half = part; Say($"The Leviathan has {m.Health01 * 100:0}% of its health left after {hits} hits. The raft has lost {lost} squares."); }
        };

        var sea = Game.Sea(28); a.Teleport(sea, true); a.Give(ItemId.BuildersHammer); a.Give(ItemId.Wood, 60); a.Give(ItemId.Rope, 30); int raft = a.Launch(sea with { X = 1.5f }, 5, 3, no => Say($"The raft was refused: {no}")); Must(raft != 0, "no raft"); Say($"A raft of fifteen squares, {WorldGen.Depth(sea.X, sea.Z):0} m of water under it.");
        var guns = new StructureState[3];
        for (int i = 0; i < 3; i++)
        {
            var c = crew[i]; var spot = new Vector3(i * 3, 0, 1.5f); if (i > 0) c.Teleport(g.State.Rafts[raft].ToWorld(new Vector3(i * 3, 0.62f, 1.5f))); c.Raft = raft; c.Local = new Vector3(i * 3, 0.62f, 0.6f); c.Give(ItemId.BuildersHammer); foreach (var n in StructureTable.Get(StructureKind.Ballista).Cost) c.Give(n.Id, n.Count);
            Must(c.Build(StructureKind.Ballista, spot, MathF.PI) == RejectReason.None, "no ballista"); guns[i] = c.Find(StructureKind.Ballista); c.Give(ItemId.BallistaBolt, 36); c.Give(ItemId.BoneKnife); c.Give(ItemId.Paddle); c.Do(ClientCommand.Interact(guns[i].Id, 6));
        }
        Say("Bobo, Kiki and Momo each build a ballista and take their places."); Must(a.Do(ClientCommand.DebugSpawn(MonsterKind.Leviathan, sea + new Vector3(0, -8, -70))) == RejectReason.None, "the Leviathan did not come"); beast = g.State.Monsters.Values.First(m => m.Kind == MonsterKind.Leviathan).Id; Say("Something 42 m long comes up out of the deep.");
        var ready = new double[3]; int shots = 0; double fight = g.T;
        while (!dead && g.T < fight + 420 && g.State.Monsters.TryGetValue(beast, out var m))
        {
            for (int i = 0; i < 3; i++)
            {
                var c = crew[i]; var s = guns[i]; if (!c.Alive || !g.State.Structures.ContainsKey(s.Id) || c.Raft == 0 || c.Raft != s.RaftId) continue;
                c.Shuffle(s.Position + new Vector3(0, 0, -0.9f)); if (s.UsedBy != c.Id) c.Do(ClientCommand.Interact(s.Id, 6)); if (g.T < ready[i]) continue;
                if (!s.Active) { if (c.Hold(ItemId.BallistaBolt) && c.Do(ClientCommand.Interact(s.Id, 5)) == RejectReason.None) ready[i] = g.T + 2; continue; } // two seconds to wind it up
                var from = g.State.WorldPosition(s) + new Vector3(0, 0.95f, 0); var at = m.Position; if (at.Y < -3 || Vector3.Distance(at, from) > 60) continue;
                for (int k = 0; k < 3; k++) { float t = Vector3.Distance(at, from) / 46; at = m.Position + m.Velocity * t + new Vector3(0, 1.47f * t * t, 0); }
                var l = SimMath.SafeNormalize(Vector3.Transform(at - from, Quaternion.Conjugate(g.State.WorldRotation(s))), Vector3.UnitZ); c.Do(ClientCommand.AimBallista(s.Id, MathF.Atan2(l.X, l.Z), MathF.Asin(l.Y))); if (c.Do(ClientCommand.FireBallista(s.Id)) == RejectReason.None) shots++;
            }
            g.Tick();
        }
        Must(dead, $"the Leviathan was not beaten in seven minutes: {shots} shots, {hits} hits, {dealt:0} damage"); Say($"The Leviathan is dead: {shots} bolts shot, {hits} hits, {g.T - fight:0} s of fighting, {lost} squares of raft lost.");
        g.Until(() => g.State.Monsters.TryGetValue(beast, out var m) && m.Action == MonsterAction.Carcass, 20);
        for (int k = 0; k < 900 && crew.Any(c => c.Alive && c.Raft != 0) && g.State.Monsters.TryGetValue(beast, out var m); k++) { var near = crew.Where(c => c.Alive && c.Raft != 0).OrderBy(c => Vector3.Distance(c.Head, m.Position)).First(); if (Vector3.Distance(near.Head, m.Position) < 4) break; foreach (var c in crew) if (c.Alive && c.Raft != 0) { c.Hold(ItemId.Paddle); c.Stroke(m.Position - c.Head, k); } g.Run(0.27); }
        a = crew.Where(c => c.Alive).OrderBy(c => g.State.Monsters.TryGetValue(beast, out var m) ? Vector3.Distance(c.Head, m.Position) : 0).First(); Must(a.CutUp(beast, ItemId.BoneKnife, 200) && a.Count(ItemId.LeviathanHeart) > 0, "did not get the heart"); Say($"{a.S.Name} cuts it open: {a.Count(ItemId.LeviathanScale)} scales, {a.Count(ItemId.LeviathanFang)} fangs and the heart, still beating.");
        a.Teleport(WorldGen.CampFire + new Vector3(3, 0.62f, 3)); Say("Back on the beach (this is where the voyage home was skipped)."); double climb = g.T; Must(a.WalkTo(WorldGen.IdolPosition, 2.4f), "could not climb to the peak"); Say($"Climbs to the idol on the peak, {WorldGen.IdolPosition.Y:0} m up, in {g.T - climb:0} s.");
        Must(a.Hold(ItemId.LeviathanHeart) && a.Do(ClientCommand.Interact(a.Find(StructureKind.Idol).Id, 8)) == RejectReason.None, "the idol did not take the heart"); g.Run(1); Must(lit && g.State.BeaconLit, "the beacon is dark"); Say("Puts the heart into the idol. The beacon burns. The game is won.");
    }
}
