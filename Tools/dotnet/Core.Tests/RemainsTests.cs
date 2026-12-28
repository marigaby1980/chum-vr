using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Xunit;
using Xunit.Abstractions;

/// <summary>What happens to a body. In the sea the fish come back for it and take it apart bite by bite, while its owner watches.</summary>
public class RemainsTests
{
    readonly ITestOutputHelper log;
    public RemainsTests(ITestOutputHelper log) { this.log = log; }

    const LimbFlags Everything = LimbFlags.LegLeft | LimbFlags.LegRight | LimbFlags.ArmLeft | LimbFlags.ArmRight | LimbFlags.Head | LimbFlags.Torn;

    sealed class Watch
    {
        public GameEvent Death; public double Died = -1; public readonly List<GameEvent> Bites = new(), Rips = new(), Holds = new();
        public Watch(Game g, Ape a) => g.On += e => { if (e.A != a.Id) return; if (e.Type == EventType.PlayerDied) { Death = e; Died = e.Time; Bites.Clear(); Rips.Clear(); Holds.Clear(); } if (e.Type == EventType.CorpseBitten) Bites.Add(e); if (e.Type == EventType.CorpseHeld) Holds.Add(e); if (e.Type == EventType.CorpseHalved) Rips.Add(e); };
        public LimbFlags Torn => Bites.Aggregate(LimbFlags.None, (all, e) => all | (LimbFlags)e.C);
    }

    /// <summary>Checks a death in the sea over the five seconds it is watched. Returns a line for the log.</summary>
    string TornApart(Game g, Ape a, Watch w, string how, double soon = 1)
    {
        Assert.True((w.Death.C & GameEvent.Fed) != 0, $"{how}: nothing came for the body");
        float high = a.S.Pose.Head.Y;
        g.Run(Tuning.DyingSeconds - 0.2);
        var bites = w.Bites.Where(e => e.B != 0).ToList();
        Assert.True(bites.Count >= 4, $"{how}: only {bites.Count} bites");
        double first = bites[0].Time - w.Died;
        Assert.True(first < soon, $"{how}: the first bite took {first:0.0} s");
        var tears = w.Bites.Where(e => e.C != 0).ToList();
        Assert.True(a.S.Pose.Head.Y < high - 0.2f, $"{how}: the body did not go down");
        if ((a.S.LostLimbs & LimbFlags.Halved) != 0)
        {
            // Ripped in two instead: once, level, with the halves still whole, and by animals that had hold of it.
            var rip = Assert.Single(w.Rips);
            Assert.Empty(tears); Assert.Equal(LimbFlags.None, a.S.LostLimbs & (LimbFlags.Torn | LimbFlags.Head));   // a limb may have gone while they were alive
            Assert.InRange(rip.Time - w.Died, 1.0, 3.6);
            Assert.Equal(0, rip.V.Y, 3); Assert.Equal(1, rip.V.Length(), 3);
            Assert.True(rip.B != 0 || rip.C != 0, $"{how}: nothing had hold of it"); Assert.NotEqual(rip.B, rip.C);
            // They had it between them first, for as long as everybody is told it takes to give.
            var hold = Assert.Single(w.Holds); Assert.Equal((hold.F, hold.V), (rip.F, rip.V)); Assert.InRange(rip.Time - hold.Time, Remains.Stretch - 0.05, Remains.Stretch + 0.05);
            return $"{how}: {bites.Count} bites, ripped {(rip.F > 0.5f ? "down the middle" : "at the waist")} after {rip.Time - w.Died:0.0} s by {(rip.C != 0 ? "two" : "one")}";
        }
        Assert.Empty(w.Rips);
        Assert.Equal(Everything, a.S.LostLimbs & Everything);
        Assert.True(tears.Count >= 2 && tears[^1].Time - tears[0].Time > 0.9, $"{how}: it all came off at once ({tears.Count} pieces between {tears[0].Time - w.Died:0.0} and {tears[^1].Time - w.Died:0.0} s)");
        return $"{how}: {bites.Count} bites, first after {first:0.00} s, {tears.Count} pieces torn off between {tears[0].Time - w.Died:0.0} and {tears[^1].Time - w.Died:0.0} s ({bites.Select(e => e.B).Distinct().Count()} animals)";
    }

    [Fact]
    public void A_swimmer_who_is_eaten_is_torn_apart_bite_by_bite()
    {
        for (uint seed = 1; seed <= 6; seed++)
        {
            var g = new Game(false, true, seed); var a = g.Join("Ape"); var w = new Watch(g, a); var at = Game.Sea(9);
            a.Teleport(at with { Y = 40 }); g.Run(1); a.Teleport(at, true);
            Assert.True(g.Until(() => !a.Alive, 60), $"seed {seed}: nobody ate them");
            if (w.Death.Cause == DeathCause.Leviathan) continue;
            log.WriteLine(TornApart(g, a, w, $"seed {seed} ({w.Death.Cause})"));
            Assert.True(g.Until(() => a.Alive, 5)); Assert.Equal(LimbFlags.None, a.S.LostLimbs);
        }
    }

    [Fact]
    public void Bodies_are_ripped_at_the_waist_and_down_the_middle_and_sometimes_taken_apart_instead()
    {
        int waist = 0, middle = 0, apart = 0, two = 0;
        for (uint seed = 1; seed <= 20; seed++)
        {
            var g = new Game(false, true, seed); var a = g.Join("Ape"); var w = new Watch(g, a); var at = Game.Sea(9);
            a.Teleport(at with { Y = 40 }); g.Run(1); a.Teleport(at, true);
            Assert.True(g.Until(() => !a.Alive, 60), $"seed {seed}: nobody ate them");
            if (w.Death.Cause == DeathCause.Leviathan) continue;
            g.Run(Tuning.DyingSeconds - 0.2);
            if (w.Rips.Count == 0) { apart++; continue; }
            var rip = w.Rips[0]; if (rip.F > 0.5f) middle++; else waist++; if (rip.B != 0 && rip.C != 0) two++;
        }
        log.WriteLine($"{waist} at the waist, {middle} down the middle, {apart} piece by piece, {two} pulled by two");
        Assert.True(waist >= 3 && middle >= 3 && apart >= 2, $"{waist} waist, {middle} middle, {apart} apart");
        Assert.True(two >= (waist + middle) / 2, $"only {two} of {waist + middle} rips had two animals pulling");
    }

    /// <summary>What the one who died sees: the body between two that pull at it, with their teeth in, facing one another, and nothing in front of it.</summary>
    [Fact]
    public void You_can_see_yourself_being_ripped_in_two()
    {
        int rips = 0, blocked = 0, close = 0, watched = 0; float worstGrip = 0, worstTurn = 1; var apart = new List<float>();
        for (uint seed = 1; seed <= 24; seed++)
        {
            var g = new Game(false, true, seed); var a = g.Join("Ape"); var w = new Watch(g, a); var at = Game.Sea(9);
            a.Teleport(at with { Y = 40 }); g.Run(1); a.Yaw = seed * 0.9f; a.Teleport(at, true); var trails = new Dictionary<int, SwimTrail>();
            Assert.True(g.Until(() => !a.Alive, 60), $"seed {seed}: nobody ate them"); if (w.Death.Cause == DeathCause.Leviathan) continue;
            var ahead = new Vector3(MathF.Sin(a.Yaw), 0, MathF.Cos(a.Yaw)); int hidden = 0, inTheFace = 0, looked = 0;
            g.Every = () =>
            {
                foreach (var m in g.State.Monsters.Values) { if (!trails.TryGetValue(m.Id, out var tr)) { trails[m.Id] = tr = SwimTrail.Of(MonsterTable.Get(m.Kind), m.Scale); tr.Reset(m.Position, Vector3.Transform(Vector3.UnitZ, m.Rotation)); } tr.Follow(m, Game.Dt); }
                float t = (float)(g.T - w.Died); if (t < 1 || t > 4.4f) return;
                var body = a.S.Pose.Head - new Vector3(0, SimTuning.BodyBelowHead, 0); var waist = Remains.Waist(body, ahead); var eye = body - ahead * Remains.Behind; eye.Y = MathF.Min(body.Y + 0.35f, Ape.Surface(g, eye) - 0.4f);
                bool hides = false, near = false;
                foreach (var m in g.State.Monsters.Values)
                {
                    var def = MonsterTable.Get(m.Kind); float r = def.BodyRadius * m.Scale;
                    for (float back = -def.HeadLength * 0.9f; back < def.TailLength * 0.9f; back += 0.15f)
                    {
                        var p = trails[m.Id].At(m, back * m.Scale, out _); float thin = r * (back < 0 ? 0.7f : 1 - 0.75f * back / def.TailLength);
                        near |= Vector3.Distance(p, eye) < 0.45f + thin; hides |= SimMath.SegmentDistanceSquared(waist, eye, waist - ahead * 0.45f, out _) >= 0 && MathF.Sqrt(SimMath.SegmentDistanceSquared(p, eye, waist - ahead * 0.45f, out _)) < thin + 0.05f;
                    }
                }
                looked++; if (hides) hidden++; if (near) inTheFace++;
                if (w.Holds.Count == 1 && w.Rips.Count == 0)
                {
                    var hold = w.Holds[0]; bool lengthwise = hold.F > 0.5f; Assert.Equal(1, Vector3.Dot(Remains.Ahead(hold.V, lengthwise), ahead), 2);
                    foreach (var (id, first) in new[] { (hold.B, true), (hold.C, false) }) if (id != 0 && g.State.Monsters.TryGetValue(id, out var m))
                    {
                        var side = Remains.Side(hold.V, ahead, first, 0); var teeth = m.Position + Vector3.Transform(Remains.Teeth(m.Kind) * m.Scale, m.Rotation);
                        worstGrip = MathF.Max(worstGrip, Vector3.Distance(teeth, waist + Remains.Hold(lengthwise, first, side) + side * Remains.Strain((float)(g.T - hold.Time)))); worstTurn = MathF.Min(worstTurn, Vector3.Dot(Vector3.Transform(Vector3.UnitZ, m.Rotation), -side));
                    }
                }
                if (w.Rips.Count == 1 && w.Rips[0].B != 0 && w.Rips[0].C != 0 && Math.Abs(g.T - w.Rips[0].Time - 1.2) < 0.02 && g.State.Monsters.TryGetValue(w.Rips[0].B, out var one) && g.State.Monsters.TryGetValue(w.Rips[0].C, out var other)) apart.Add(Vector3.Distance(one.Position, other.Position));
            };
            g.Run(Tuning.DyingSeconds - 0.2); if (w.Rips.Count > 0) rips++; watched += looked; blocked += hidden; close += inTheFace;
            log.WriteLine($"seed {seed}: {(w.Rips.Count > 0 ? w.Rips[0].F > 0.5f ? "middle" : "waist" : "piece by piece")}, body hidden {hidden * 100 / Math.Max(1, looked)} % of the time, something right before the eyes {inTheFace * 100 / Math.Max(1, looked)} %");
        }
        log.WriteLine($"{rips} rips; hidden {blocked * 100f / watched:0.0} %, close {close * 100f / watched:0.0} %; teeth at most {worstGrip:0.00} m off, turned away at most {MathF.Acos(worstTurn) * 57.3f:0} degrees; heads {(apart.Count > 0 ? apart.Min() : 0):0.0} to {(apart.Count > 0 ? apart.Max() : 0):0.0} m apart afterwards");
        Assert.True(rips >= 8); Assert.True(blocked < watched * 0.08f); Assert.True(close < watched * 0.04f); Assert.True(worstGrip < 0.45f); Assert.True(worstTurn > 0.8f); Assert.True(apart.Count >= rips / 2 && apart.Min() > 1.6f);
    }

    [Fact]
    public void Dying_in_mid_jump_or_with_no_animal_near_still_brings_them()
    {
        for (uint seed = 1; seed <= 6; seed++)
        {
            var g = new Game(false, true, seed); var a = g.Join("Ape"); var w = new Watch(g, a); var at = Game.Sea(9);
            a.Teleport(at with { Y = 40 }); g.Run(1);
            // Well out of the water, as at the top of a jump, before anything has had time to notice.
            a.Teleport(at with { Y = Ape.Surface(g, at) + 0.9f }); a.Do(ClientCommand.GiveUp()); g.Tick();
            Assert.False(a.Alive);
            log.WriteLine(TornApart(g, a, w, $"seed {seed} (gave up mid-jump)", 2.6));   // the ones that have to come out of the gloom need a moment
        }
    }

    [Fact]
    public void A_Hookmaw_kill_leaves_nothing_whether_it_swallows_or_not()
    {
        int deaths = 0;
        for (uint seed = 1; seed <= 8 && deaths < 3; seed++)
        {
            var g = new Game(true, true, seed); var a = g.Join("Ape"); var w = new Watch(g, a); var at = Game.Sea(9); bool gulped = false;
            g.On += e => gulped |= e.Type == EventType.Swallowed && e.A == a.Id;
            a.Teleport(at with { Y = 40 }); g.Run(1); a.Do(ClientCommand.DebugSpawn(MonsterKind.Hookmaw, at + new Vector3(18, -4, 0))); a.Teleport(at, true);
            if (!g.Until(() => !a.Alive, 60) || w.Death.Cause != DeathCause.Hookmaw) continue;
            deaths++;
            g.Run(Tuning.DyingSeconds - 0.2);
            Assert.True((w.Death.C & GameEvent.Sea) != 0);
            Assert.Contains(w.Bites, e => e.B != 0);
            // Swallowed whole: nothing is left but the scraps it dropped. Otherwise the body comes apart under the bites.
            Assert.Equal(gulped, (a.S.LostLimbs & LimbFlags.Burst) != 0);
            Assert.Equal(!gulped, (w.Death.C & GameEvent.Fed) != 0);
            if (!gulped) Assert.Equal(Everything, a.S.LostLimbs & Everything);
            log.WriteLine($"seed {seed}: {(gulped ? "swallowed" : "killed in its jaws")}, then {w.Bites.Count} bites");
        }
        Assert.True(deaths >= 2, $"the Hookmaw only killed {deaths}");
    }

    [Fact]
    public void Nothing_bites_a_body_on_the_beach()
    {
        var g = new Game(false); var a = g.Join("Ape"); var w = new Watch(g, a); g.Run(1);
        float high = a.S.Pose.Head.Y; a.Do(ClientCommand.GiveUp()); g.Run(4);
        Assert.False(a.Alive); Assert.Empty(w.Bites); Assert.Equal((int)DeathCause.GaveUp, w.Death.C); Assert.Equal(LimbFlags.None, a.S.LostLimbs); Assert.Equal(high, a.S.Pose.Head.Y, 3);
    }
}
