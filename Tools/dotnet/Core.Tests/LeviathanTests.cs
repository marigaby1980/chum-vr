using System;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Xunit;

public class LeviathanTests
{
    static (Game, Ape, int) Swimmer(uint seed)
    {
        var g = new Game(quiet: true, seed: seed); var a = g.Join("Bobo"); g.Run(1); var at = Game.Sea(34); a.Raft = 0; a.Afloat = true; a.Teleport(at + new Vector3(0, 0.2f, 0)); a.Afloat = true;
        Assert.Equal(RejectReason.None, a.Do(ClientCommand.DebugSpawn(MonsterKind.Leviathan, at))); return (g, a, g.State.Monsters.Values.First(m => m.Kind == MonsterKind.Leviathan).Id);
    }
    static float Away(Game g, Ape a, int beast) => g.State.Monsters.TryGetValue(beast, out var m) ? Vector2.Distance(new(m.Position.X, m.Position.Z), new(a.Head.X, a.Head.Z)) : float.MaxValue;

    [Theory, InlineData(1u), InlineData(2u), InlineData(7u)]
    public void It_comes_close_to_a_swimmer(uint seed) { var (g, a, beast) = Swimmer(seed); Assert.True(g.Until(() => Away(g, a, beast) < 34, 45), $"still {Away(g, a, beast):0} m away"); }

    [Fact] public void A_leap_out_of_the_water_does_not_send_it_home()
    {
        var (g, a, beast) = Swimmer(3); g.Run(4); var sea = a.Head;
        for (int i = 0; i < 4 && a.Alive; i++) { a.Afloat = false; a.Teleport(sea + new Vector3(0, 6, 0)); g.Run(0.7); a.Teleport(sea); a.Afloat = true; g.Run(2); }
        Assert.True(g.State.Monsters.ContainsKey(beast)); Assert.True(!a.Alive || g.Until(() => Away(g, a, beast) < 34 || !a.Alive, 45), $"{Away(g, a, beast):0} m away");
    }

    [Fact] public void Ashore_means_it_gives_up() { var (g, a, beast) = Swimmer(4); g.Run(6); a.Afloat = false; a.Teleport(new Vector3(0, WorldGen.Height(0, -84) + 1, -84)); Assert.True(g.Until(() => !g.State.Monsters.ContainsKey(beast), 90), "it is still there"); }

    /// <summary>The scene the photographs of the real game use (Tests/Play/PictureTest.cs): one ape on four squares of raft over deep water.</summary>
    [Theory, InlineData(1u), InlineData(2u), InlineData(7u)]
    public void It_circles_a_raft_and_then_goes_for_it(uint seed)
    {
        var g = new Game(quiet: true, seed: seed); var a = g.Join("Bobo"); g.Run(1); var sea = Game.Sea(34); a.Teleport(sea + new Vector3(0, 0.3f, 0), true); a.Give(ItemId.BuildersHammer); a.Hold(ItemId.BuildersHammer); int raft = 0;
        foreach (var c in new[] { new CellCoord(0, 0), new CellCoord(1, 0), new CellCoord(0, 1), new CellCoord(1, 1) })
        {
            a.Give(ItemId.Wood, 12); a.Give(ItemId.Rope, 6); Assert.Equal(RejectReason.None, a.Do(raft == 0 ? ClientCommand.PlaceCell(0, default, sea + new Vector3(1.3f, 0, 0), 0) : ClientCommand.PlaceCell(raft, c, default, 0)));
            if (raft == 0) { g.Run(0.5); raft = g.State.Rafts.Keys.First(); a.Teleport(g.State.Rafts[raft].ToWorld(new Vector3(0, 0.62f, 0))); a.Raft = raft; a.Local = new Vector3(0, 0.62f, 0); } g.Run(0.3);
        }
        Assert.Equal(RejectReason.None, a.Do(ClientCommand.DebugSpawn(MonsterKind.Leviathan, a.Head))); int beast = g.State.Monsters.Values.First(m => m.Kind == MonsterKind.Leviathan).Id; double from = g.T, near = 0, goes = 0; float highest = -99;
        g.Until(() =>
        {
            if (!g.State.Monsters.TryGetValue(beast, out var m)) return true; if (near == 0 && Away(g, a, beast) < 34) near = g.T - from; if (near > 0) highest = MathF.Max(highest, m.Position.Y);
            if (goes == 0 && (m.Action == MonsterAction.Coil || m.Action == MonsterAction.RamRaft)) goes = g.T - from; return goes > 0;
        }, 90);
        Assert.InRange(near, 1, 40); Assert.InRange(goes, near, 80); Assert.True(highest > -4, $"its back never came up: {highest:0.0}"); System.Console.WriteLine($"LEVIATHAN seed {seed}: near after {near:0.0} s, goes for the raft after {goes:0.0} s ({g.State.Monsters[beast].Action}), highest {highest:0.0} m, ape {(a.Alive ? "alive" : "dead")}");
    }
}
