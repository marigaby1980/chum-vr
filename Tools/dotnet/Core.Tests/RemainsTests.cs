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
        public GameEvent Death; public double Died = -1; public readonly List<GameEvent> Bites = new(), Rips = new();
        public Watch(Game g, Ape a) => g.On += e => { if (e.A != a.Id) return; if (e.Type == EventType.PlayerDied) { Death = e; Died = e.Time; Bites.Clear(); Rips.Clear(); } if (e.Type == EventType.CorpseBitten) Bites.Add(e); if (e.Type == EventType.CorpseHalved) Rips.Add(e); };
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
            Assert.True(rip.B != 0, $"{how}: nothing had hold of it"); Assert.NotEqual(rip.B, rip.C);
            return $"{how}: {bites.Count} bites, ripped {(rip.F > 0.5f ? "down the middle" : "at the waist")} after {rip.Time - w.Died:0.0} s by {(rip.C != 0 ? "two" : "one")}";
        }
        Assert.Empty(w.Rips);
        Assert.Equal(Everything, a.S.LostLimbs & Everything);
        Assert.True(tears.Count >= 2 && tears[^1].Time - tears[0].Time > 1, $"{how}: it all came off at once");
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
            log.WriteLine(TornApart(g, a, w, $"seed {seed} (gave up mid-jump)", 2.2));   // the ones that have to come out of the gloom need a moment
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
