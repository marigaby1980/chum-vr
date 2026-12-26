using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Net;
using Xunit;
using Xunit.Abstractions;

/// <summary>What a player sees: things in the right place, moving smoothly, and events at the right moment.</summary>
public class PictureTests
{
    readonly ITestOutputHelper print;
    public PictureTests(ITestOutputHelper print) => this.print = print;

    public static IEnumerable<object[]> Links() => new[] { new object[] { "home" }, new object[] { "bad" }, new object[] { "awful" } };
    static LinkQuality Link(string name) => name == "home" ? LinkQuality.Home : name == "bad" ? LinkQuality.Bad : LinkQuality.Awful;

    [Theory, MemberData(nameof(Links))]
    public void Things_are_drawn_where_they_were(string link)
    {
        using var g = new TestGame(Link(link));
        var clutter = new Clutter(g.State); clutter.Fill(rafts: 3, monsters: 30, items: 40, structures: 6);
        g.BeforeTick = clutter.Move;
        var c = g.JoinAndWait("Ann"); g.Run(3);
        var ears = c.LocalPlayer.Pose.Head;
        Stat near = new(), far = new(), rafts = new(), turn = new(), delay = new(), items = new(), farItems = new();
        g.AfterFrame = (who, dt) =>
        {
            double t = c.RenderTime; delay.Add(g.State.Time - t);
            foreach (var m in c.World.Monsters.Values)
            {
                if (m.Id < Clutter.First || !g.Truth.At(t, x => x.Monsters, m.Id, out var p, out var q)) continue;
                (Vector3.Distance(p, ears) < 90 ? near : far).Add(Vector3.Distance(p, m.Position));
            }
            foreach (var r in c.World.Rafts.Values)
            {
                if (r.Id < Clutter.First || !g.Truth.At(t, x => x.Rafts, r.Id, out var p, out var q)) continue;
                rafts.Add(Vector3.Distance(p, r.Position)); turn.Add(Truth.Angle(q, r.Rotation) * 180 / Math.PI);
            }
            foreach (var i in c.World.Items.Values)
                if (i.Id >= Clutter.First && g.Truth.At(t, x => x.Items, i.Id, out var p, out _)) (Vector3.Distance(p, ears) < 40 ? items : farItems).Add(Vector3.Distance(p, c.World.WorldPosition(i)));
        };
        g.Run(40);
        print.WriteLine($"{link}: drawn {delay.Mean * 1000:0} ms in the past, up to {delay.Max * 1000:0} ms");
        print.WriteLine("monsters within 90 m: " + near.Cm);
        print.WriteLine("monsters further off: " + far.Cm);
        print.WriteLine("rafts: " + rafts.Cm + $", turned wrong by up to {turn.Max:0.00} degrees");
        print.WriteLine("floating items within 40 m: " + items.Cm);
        print.WriteLine("floating items further off: " + farItems.Cm);
        Assert.InRange(near.At(0.95), 0, 0.03); Assert.InRange(near.Max, 0, 0.6);
        Assert.InRange(rafts.At(0.95), 0, 0.02); Assert.InRange(rafts.Max, 0, 0.4);
        Assert.InRange(far.At(0.95), 0, 0.5);
        Assert.InRange(delay.Mean, 0.05, link == "awful" ? 0.36 : 0.26);
    }

    [Theory, MemberData(nameof(Links))]
    public void Motion_is_smooth(string link)
    {
        using var g = new TestGame(Link(link));
        var m = new Clutter(g.State).AddMonster(new Vector3(-300, -2, -90));
        var v = new Vector3(6, 0, 1);   // a steady swim past the island, from far off to far off: any unevenness on screen is ours
        g.BeforeTick = dt => { m.Position += v * (float)dt; m.Velocity = v; };
        var c = g.JoinAndWait("Ann"); g.Run(3);
        Vector3 before = c.World.Monsters[m.Id].Position; Stat uneven = new(); int backwards = 0;
        g.AfterFrame = (who, dt) =>
        {
            var p = c.World.Monsters[m.Id].Position; var step = (p - before) / (float)dt; before = p;
            uneven.Add((step - v).Length() / v.Length()); if (Vector3.Dot(step, v) < 0) backwards++;
        };
        g.Run(60);
        print.WriteLine($"{link}: speed on screen is off by {uneven.Mean:0.0 %} on average, {uneven.At(0.99):0.0 %} in the worst hundredth of frames, {uneven.Max:0.0 %} at worst; {backwards} frames backwards");
        Assert.InRange(uneven.At(0.95), 0, 0.12);
        Assert.InRange(uneven.Max, 0, link == "awful" ? 1.5 : 1.0);
        Assert.Equal(0, backwards);
    }

    [Theory, MemberData(nameof(Links))]
    public void Friends_stand_still_on_a_moving_deck(string link)
    {
        using var g = new TestGame(Link(link));
        var clutter = new Clutter(g.State); var raft = clutter.AddRaft(g.World.State.Players.Count > 0 ? default : WorldGen.SpawnPoint(1) + new Vector3(0, 0.3f, 0));
        var a = g.JoinAndWait("Ann"); var b = g.JoinAndWait("Bob");
        var stands = new Vector3(0.6f, 0.62f, -0.4f);
        g.BeforeTick = clutter.Move;
        g.BeforeFrame = (c, dt) =>
        {
            if (c.LocalPlayer == null || !c.World.Rafts.TryGetValue(raft.Id, out var deck)) return;
            // Ann stands stock still on the deck she sees; Bob sits across from her.
            var pose = MotionCodec.Off(deck, TestGame.PoseAt(c == a ? stands : new Vector3(-0.6f, 0.62f, 0.4f)));
            pose.FrameRaft = raft.Id;
            c.SetLocalPose(pose);
        };
        g.Run(3);
        Stat wobble = new(), nod = new(); Stat server = new();
        g.AfterFrame = (c, dt) =>
        {
            if (c != b) return;
            var ann = b.World.Players[a.LocalPlayerId].Pose;
            var deck = b.World.Rafts[raft.Id];
            wobble.Add(Vector3.Distance(deck.ToLocal(ann.Head), stands)); nod.Add(Truth.Angle(Quaternion.Conjugate(deck.Rotation) * ann.HeadRot, Quaternion.Identity) * 180 / Math.PI);
            server.Add(Vector3.Distance(raft.ToLocal(g.State.Players[a.LocalPlayerId].Pose.Head), stands));
        };
        g.Run(30);
        print.WriteLine($"{link}: a friend standing still on a raft doing 3 m/s wobbles by {wobble.Cm}, nods by up to {nod.Max:0.00} degrees; on the server {server.Cm}");
        Assert.InRange(wobble.Max, 0, 0.01);
        Assert.InRange(nod.Max, 0, 0.5);
        Assert.InRange(server.Max, 0, 0.02);
    }

    [Fact]
    public void Stepping_from_beach_to_raft_does_not_jump()
    {
        using var g = new TestGame(LinkQuality.Bad);
        var clutter = new Clutter(g.State); var from = WorldGen.SpawnPoint(1);
        var raft = clutter.AddRaft(from + new Vector3(0, 0, 0)); raft.Rotation = Quaternion.Identity;
        var a = g.JoinAndWait("Ann"); var b = g.JoinAndWait("Bob");
        // Walks across at a steady 1.5 m/s while the frame of reference changes every second or so.
        double t = 0;
        g.BeforeFrame = (c, dt) =>
        {
            if (c != a) return;
            t += dt;
            var pose = TestGame.PoseAt(from + new Vector3(3 * MathF.Sin((float)t * 0.5f), 0.7f, 0)); pose.Velocity = new Vector3(1.5f * MathF.Cos((float)t * 0.5f), 0, 0);
            pose.FrameRaft = (int)(t * 0.9) % 2 == 0 ? 0 : raft.Id;
            a.SetLocalPose(pose);
        };
        g.Run(3);
        var before = b.World.Players[a.LocalPlayerId].Pose.Head; Stat step = new();
        g.AfterFrame = (c, dt) => { if (c != b) return; var p = b.World.Players[a.LocalPlayerId].Pose.Head; step.Add(Vector3.Distance(p, before) / dt); before = p; };
        g.Run(20);
        print.WriteLine($"speed on screen: {step.Mean:0.00} m/s on average, {step.At(0.99):0.00} in the worst hundredth, {step.Max:0.00} at most");
        Assert.InRange(step.Max, 0, 4);
    }

    [Theory, MemberData(nameof(Links))]
    public void Time_flows_evenly(string link)
    {
        using var g = new TestGame(Link(link));
        var c = g.JoinAndWait("Ann"); g.Run(4);
        double before = c.RenderTime; Stat rate = new(), behind = new();
        g.AfterFrame = (who, dt) => { double t = c.RenderTime; rate.Add((t - before) / dt); behind.Add(g.State.Time - t); Assert.True(t > before); before = t; };
        g.Run(60);
        print.WriteLine($"{link}: {behind.Mean * 1000:0} ms behind the server ({c.Clock.Delay * 1000:0} ms of it buffer), rate {rate.At(0.001):0.000} to {rate.Max:0.000}, ping {c.PingMs} ms");
        Assert.InRange(rate.At(0), 0.94, 1); Assert.InRange(rate.Max, 1, 1.06);
        Assert.InRange(c.Clock.Delay, 0.075, 0.2);
    }

    [Fact]
    public void Events_play_when_the_picture_reaches_them_and_find_whom_they_are_about()
    {
        using var g = new TestGame(LinkQuality.Bad);
        var clutter = new Clutter(g.State); clutter.Fill();
        var c = g.JoinAndWait("Ann"); var d = g.JoinAndWait("Bob"); g.Run(2);
        // The simulation's own events are few in an empty sea, so make some: every command that is refused answers with one.
        Stat late = new(); int early = 0, order = 0; double newest = 0;
        c.EventPlayed += e =>
        {
            double by = c.RenderTime - e.Time;
            if (by < -1e-6) early++; if (e.Time < newest) order++; newest = e.Time; late.Add(by);
        };
        for (int i = 0; i < 300; i++) { c.Send(ClientCommand.Open(1_000_000)); g.Run(0.1); }
        print.WriteLine($"{late.Count} events, on average {late.Mean * 1000:0} ms after their moment, 95 % within {late.At(0.95) * 1000:0} ms, worst {late.Max * 1000:0} ms");
        Assert.True(late.Count >= 290);
        Assert.Equal(0, early); Assert.Equal(0, order);
        Assert.InRange(late.At(0.95), 0, 0.034 + 0.012);    // commands are answered just before a tick, whose results show together, and then there is one frame at 90 Hz
        Assert.InRange(late.Max, 0, 0.35);
    }

    [Fact]
    public void Ones_own_body_is_left_alone()
    {
        using var g = new TestGame(LinkQuality.Awful);
        var c = g.JoinAndWait("Ann"); var at = c.LocalPlayer.Pose.Head; double t = 0; PlayerPose mine = default;
        g.BeforeFrame = (_, dt) => { t += dt; mine = TestGame.PoseAt(at + new Vector3(MathF.Sin((float)t), 0, 0)); c.SetLocalPose(mine); };
        g.AfterFrame = (who, dt) => { Assert.Equal(mine.Head, c.LocalPlayer.Pose.Head); Assert.Equal(mine.HandL, c.LocalPlayer.Pose.HandL); };
        g.Run(10);
        Assert.InRange(Vector3.Distance(g.State.Players[c.LocalPlayerId].Pose.Head, mine.Head), 0, 0.3); // and the server follows it
    }

    [Fact]
    public void Poses_from_the_place_of_death_do_not_drag_a_newborn_back()
    {
        using var g = new TestGame(LinkQuality.Awful);
        var a = g.JoinAndWait("Ann"); var b = g.JoinAndWait("Bob");
        var beach = WorldGen.SpawnPoint(1); var sea = beach + new Vector3(-60, 0, -60);
        bool knows = false;
        g.BeforeFrame = (c, _) => { if (c == a) a.SetLocalPose(TestGame.PoseAt(knows ? beach : sea)); };
        g.Run(2);
        a.EventPlayed += e => { if (e.Type == EventType.PlayerRespawned) knows = true; };
        // The simulation puts her on the beach; her game learns of it about 200 ms later and keeps sending the old place until then.
        g.State.Players[a.LocalPlayerId].Pose = TestGame.PoseAt(beach);
        Respawn(g, a.LocalPlayerId, beach);
        float worst = 0;
        g.BeforeTick = _ => worst = MathF.Max(worst, Vector3.Distance(g.State.Players[a.LocalPlayerId].Pose.Head, beach));
        g.Run(3);
        Assert.InRange(worst, 0, 1);
        Assert.InRange(Vector3.Distance(b.World.Players[a.LocalPlayerId].Pose.Head, beach), 0, 0.5);
    }

    /// <summary>Makes the world emit a respawn, which otherwise takes a death.</summary>
    static void Respawn(TestGame g, byte player, Vector3 at)
    {
        var events = (List<GameEvent>)typeof(ServerWorld).GetField("events", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(g.World);
        events.Add(new GameEvent { Type = EventType.PlayerRespawned, A = player, P = at, Time = g.State.Time });
    }
}
