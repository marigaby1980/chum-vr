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
}
