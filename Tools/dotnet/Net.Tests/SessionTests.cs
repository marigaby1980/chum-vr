using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Net;
using Xunit;

/// <summary>Coming, going, and seeing the same world.</summary>
public class SessionTests
{
    static void Same(TestGame g, ClientSession c)
    {
        var d = SameWorld.Differences(g.State, c.World, c.LocalPlayerId);
        d.AddRange(SameWorld.Differences(g.World.InventoryOf(c.LocalPlayerId), c.Inventory));
        Assert.True(d.Count == 0, $"{d.Count} differences:\n" + string.Join("\n", d.Take(20)));
    }

    /// <summary>Stops everything and waits until the news has got round.</summary>
    static void Settle(TestGame g, Clutter clutter, double seconds = 4) { g.BeforeTick = null; clutter?.Freeze(); g.Run(seconds); }

    [Fact]
    public void Joins_and_sees_itself()
    {
        using var g = new TestGame();
        var c = g.JoinAndWait("Ann", 1);
        Assert.Equal("Ann", c.LocalPlayer.Name);
        Assert.Equal(1, g.Server.PlayerCount);
        g.Run(1);
        Same(g, c);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Everybody_ends_up_with_the_same_world_however_much_changes(bool badNetwork)
    {
        using var g = new TestGame(badNetwork ? LinkQuality.Bad : LinkQuality.Perfect);
        var clutter = new Clutter(g.State); clutter.Fill();
        var a = g.JoinAndWait("Ann"); var b = g.JoinAndWait("Bob");
        g.BeforeTick = dt => { clutter.Move(dt); clutter.Churn(); };
        g.Run(20);
        var late = g.JoinAndWait("Cleo");           // walks in while everything is on the move
        g.Run(5);
        Settle(g, clutter);
        Same(g, a); Same(g, b); Same(g, late);
    }

    [Fact]
    public void A_newcomer_sees_everything_the_moment_the_curtain_goes_up()
    {
        using var g = new TestGame(LinkQuality.Bad);
        var clutter = new Clutter(g.State); clutter.Fill(monsters: 30, items: 200, structures: 60);
        g.BeforeTick = dt => clutter.Move(dt);
        g.JoinAndWait("Ann"); g.Run(3);
        var c = g.Join("Late");
        Assert.True(g.Until(() => c.Status == SessionStatus.InGame));
        Assert.Equal(g.State.Rafts.Count, c.World.Rafts.Count);
        Assert.Equal(g.State.Monsters.Count, c.World.Monsters.Count);
        Assert.Equal(g.State.Structures.Count, c.World.Structures.Count);
        Assert.Equal(2, c.World.Players.Count);
        Assert.NotNull(c.LocalPlayer);
        Assert.All(c.World.Monsters.Values, m => Assert.True(Vector3.Distance(m.Position, g.State.Monsters[m.Id].Position) < 4));
    }

    [Fact]
    public void Commands_arrive_once_each_and_in_order_over_a_bad_connection()
    {
        using var g = new TestGame(LinkQuality.Awful);
        var c = g.JoinAndWait("Ann");
        var refused = new List<uint>();
        // An unknown container gets refused, and the refusal names the command: a way to see what the server made of each.
        c.EventPlayed += e => { if (e.Type == EventType.CommandRejected && e.A == (int)CommandType.OpenContainer) refused.Add((uint)e.C); };
        uint last = 0;
        for (int i = 0; i < 60; i++) { last = c.Send(ClientCommand.Open(1_000_000 + i)); g.Run(0.1); }
        g.Run(3);
        Assert.Equal(60u, last);
        Assert.Equal(last, c.LastProcessedCommand);
        Assert.Equal(Enumerable.Range(1, 60).Select(i => (uint)i), refused);
    }

    [Fact]
    public void Refuses_a_ninth_player_with_a_sentence()
    {
        using var g = new TestGame();
        for (int i = 0; i < Tuning.MaxPlayers; i++) g.JoinAndWait("Ape" + i);
        var c = g.Join("Ninth");
        g.Run(0.5);
        Assert.Equal(SessionStatus.Failed, c.Status);
        Assert.Equal("Room is full", c.StatusText);
        Assert.Equal(Tuning.MaxPlayers, g.Server.PlayerCount);
    }

    [Theory, InlineData(0, "older"), InlineData(2, "newer")]
    public void Explains_a_version_mismatch(int hostIs, string expected)
    {
        // Seen from the server: a client whose version differs from ours.
        using var g = new TestGame();
        var link = g.Memory.Connect(); string why = null;
        link.Disconnected += s => why = s;
        link.Connected += () =>
        {
            var w = new NetWriter();
            w.Byte((byte)Msg.Hello); w.UInt(Protocol.Magic); w.UShort((ushort)(Tuning.ProtocolVersion + 1 - hostIs)); w.Text("Future", 64); w.Bits(12345, 20);
            link.Send(w.Data, Delivery.Reliable);
        };
        for (int i = 0; i < 20; i++) { link.Poll(); g.Run(0.02); }
        Assert.Contains(expected, why);
        Assert.Equal(0, g.Server.PlayerCount);
    }

    [Fact]
    public void Two_players_may_not_share_a_name()
    {
        using var g = new TestGame();
        g.JoinAndWait("Bob"); var second = g.JoinAndWait("bob"); var third = g.JoinAndWait("BOB");
        g.Run(0.5);
        Assert.Equal("bob 2", second.LocalPlayer.Name);
        Assert.Equal("BOB 3", third.LocalPlayer.Name);
    }

    [Fact]
    public void Leaving_and_coming_back_under_the_same_name_restores_everything()
    {
        using var g = new TestGame(LinkQuality.Home);
        var a = g.JoinAndWait("Ann"); g.JoinAndWait("Bob");
        var inv = g.World.InventoryOf(a.LocalPlayerId);
        inv.Pack[3] = new ItemStack(ItemId.Obsidian, 7); inv.Belt[0] = new ItemStack(ItemId.StoneAxe, 1, 640); inv.KnownRecipes.Add(3); inv.Version++;
        g.Run(1);
        Assert.Equal(ItemId.Obsidian, a.Inventory.Pack[3].Id);
        a.Dispose(); g.Clients.Remove(a);
        g.Run(1);
        Assert.Equal(1, g.Server.PlayerCount);
        g.Run(60);
        var back = g.JoinAndWait("Ann"); g.Run(1);
        Assert.Equal(new ItemStack(ItemId.Obsidian, 7), back.Inventory.Pack[3]);
        Assert.Equal(new ItemStack(ItemId.StoneAxe, 1, 640), back.Inventory.Belt[0]);
        Assert.Contains((ushort)3, back.Inventory.KnownRecipes);
    }

    [Fact]
    public void A_crashed_game_can_come_straight_back_into_its_own_body()
    {
        using var g = new TestGame(LinkQuality.Home);
        var a = g.JoinAndWait("Ann", 77); byte id = a.LocalPlayerId;
        g.World.InventoryOf(id).Pack[0] = new ItemStack(ItemId.Rope, 5); g.World.InventoryOf(id).Version++;
        g.Clients.Remove(a);                        // no goodbye: the server still thinks Ann is there
        var back = g.JoinAndWait("Ann", 77); g.Run(1);
        Assert.Equal(id, back.LocalPlayerId);
        Assert.Equal("Ann", back.LocalPlayer.Name);
        Assert.Equal(1, g.Server.PlayerCount);
        Assert.Equal(ItemId.Rope, back.Inventory.Pack[0].Id);
    }

    [Fact]
    public void Others_hear_of_arrivals_and_departures()
    {
        using var g = new TestGame(LinkQuality.Bad);
        var a = g.Join("Ann"); var heard = new List<string>();
        a.EventPlayed += e =>
        {
            if (e.Type == EventType.PlayerJoined) heard.Add("+" + e.Text + (a.World.Players.ContainsKey((byte)e.A) ? "" : " unseen"));
            if (e.Type == EventType.PlayerLeft) heard.Add("-" + (a.World.Players.TryGetValue((byte)e.A, out var p) ? p.Name : "nobody"));
        };
        g.Run(1);
        var b = g.JoinAndWait("Bob"); g.Run(1);
        b.Dispose(); g.Clients.Remove(b); g.Run(1);
        Assert.Equal(new[] { "+Ann", "+Bob", "-Bob" }, heard);  // and both times the player could still be looked up
        Assert.Single(a.World.Players);
    }

    [Fact]
    public void The_host_quitting_is_said_in_words()
    {
        using var g = new TestGame(LinkQuality.Home);
        var a = g.JoinAndWait("Ann");
        g.Server.Dispose();
        for (int i = 0; i < 100; i++) a.Update(0.02f);
        Assert.Equal(SessionStatus.Closed, a.Status);
        Assert.Equal("The host closed the game", a.StatusText);
    }

    [Fact]
    public void Says_so_when_nothing_is_heard_for_a_while_and_recovers()
    {
        using var g = new TestGame();
        var a = g.JoinAndWait("Ann"); g.Run(1);
        Assert.Equal("", a.StatusText);
        for (int i = 0; i < 200; i++) a.Update(0.0111f); // the server is not running at all meanwhile
        Assert.Equal("The sea has gone quiet...", a.StatusText);
        g.Run(1);
        Assert.Equal("", a.StatusText);
        Assert.Equal(SessionStatus.InGame, a.Status);
    }

    [Fact]
    public void Only_the_one_looking_into_a_chest_gets_its_contents()
    {
        using var g = new TestGame(LinkQuality.Home);
        var a = g.JoinAndWait("Ann"); var b = g.JoinAndWait("Bob");
        var spot = g.State.Players[a.LocalPlayerId].Pose.Head;
        g.State.Containers[600_001] = new ContainerState { Id = 600_001, Kind = ContainerKind.StashChest, Label = "Chest", Slots = new ItemStack[24] };
        g.State.Structures[600_002] = new StructureState { Id = 600_002, Kind = StructureKind.StashChest, Position = spot, ContainerId = 600_001 };
        g.State.Containers[600_001].Slots[5] = new ItemStack(ItemId.Plank, 9);
        g.Run(0.5);
        a.Send(ClientCommand.Open(600_001)); g.Run(1);
        Assert.Equal(new ItemStack(ItemId.Plank, 9), a.World.Containers[600_001].Slots[5]);
        Assert.Empty(b.World.Containers);
        g.State.Containers[600_001].Slots[6] = new ItemStack(ItemId.Bone, 2); g.Run(0.5);
        Assert.Equal(new ItemStack(ItemId.Bone, 2), a.World.Containers[600_001].Slots[6]);
        a.Send(ClientCommand.Close(600_001)); g.Run(0.5);
        Assert.Empty(a.World.Containers);
    }

    [Fact]
    public void Survives_a_long_nap()
    {
        using var g = new TestGame();
        var clutter = new Clutter(g.State); clutter.Fill();
        g.BeforeTick = dt => { clutter.Move(dt); clutter.Churn(); };
        var a = g.JoinAndWait("Ann"); g.JoinAndWait("Bob");
        g.Clients.Remove(a); g.Run(240); g.Clients.Add(a);  // four minutes with the headset off while the game goes on
        int late = 0; a.EventPlayed += e => { if (g.State.Time - e.Time > 5) late++; };
        g.Run(2);
        Assert.Equal(SessionStatus.InGame, a.Status);
        Assert.True(Math.Abs(g.State.Time - a.RenderTime) < 0.4, $"{g.State.Time - a.RenderTime:0.00} s behind");
        Settle(g, clutter);
        Same(g, a);
    }
}
