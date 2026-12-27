using System;
using System.Diagnostics;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;
using Xunit;
using Xunit.Abstractions;

public class GoreSimTests
{
    readonly ITestOutputHelper log;
    public GoreSimTests(ITestOutputHelper log) { this.log = log; }

    /// <summary>A raft out at sea, an ape on it and three animals round it.</summary>
    static WorldState Scene(Vector3 at)
    {
        var w = new WorldState(); var raft = new RaftState { Id = 5, Position = at + new Vector3(0, 0.2f, 0) };
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) raft.Cells[new CellCoord(x, z)] = new RaftCell { Kind = CellKind.LogFloat, Health01 = 1 };
        w.Rafts[5] = raft; w.Players[1] = new PlayerState { Id = 1, Pose = new PlayerPose { Head = at + new Vector3(0, 0.9f, 0), HeadRot = Quaternion.Identity } };
        for (int i = 0; i < 3; i++) w.Monsters[10 + i] = new MonsterState { Id = 10 + i, Kind = i == 2 ? MonsterKind.Hookmaw : MonsterKind.Ripjaw, Position = at + new Vector3(MathF.Sin(i * 2f) * 4, -1, MathF.Cos(i * 2f) * 4), Rotation = Quaternion.Identity, Action = MonsterAction.Circle };
        return w;
    }

    static void Mess(GoreSim g, WorldState w, Vector3 at, uint seed, double time)
    {
        g.Handle(new GameEvent { Type = EventType.PlayerBitten, A = 1, B = 10, C = (int)LimbFlags.LegLeft, F = 18, P = at, V = Vector3.UnitX, Seed = seed, Time = time }, w);
        g.Handle(new GameEvent { Type = EventType.MonsterHit, A = 11, B = 1, C = 0, F = 34, P = new Vector3(0, 0.2f, -0.5f), V = Vector3.UnitZ, Seed = seed + 1, Time = time }, w);
        g.Handle(new GameEvent { Type = EventType.MonsterPartLost, A = 11, C = (int)MonsterPart.Tail, P = new Vector3(0, 0, -2), V = Vector3.UnitZ, Seed = seed + 2, Time = time }, w);
        g.Handle(new GameEvent { Type = EventType.PlayerDied, A = 1, B = 10, C = (int)DeathCause.Ripjaws, P = at, V = Vector3.UnitY, Seed = seed + 3, Time = time }, w);
        g.Handle(new GameEvent { Type = EventType.MonsterDied, A = 12, B = 1, P = w.Monsters[12].Position, V = Vector3.UnitY, F = 0.5f, Seed = seed + 4, Time = time }, w);
    }

    static void Check(GoreSim g)
    {
        for (int i = 0; i < g.DropletCount; i++) Assert.True(SimMath.IsFinite(g.Droplets[i].Position));
        for (int i = 0; i < g.ChunkCount; i++) { Assert.True(SimMath.IsFinite(g.Chunks[i].Position) && g.Chunks[i].Scale > 0 && g.Chunks[i].Mesh >= 0); Assert.InRange(g.Chunks[i].Rotation.Length(), 0.98f, 1.02f); }
        for (int i = 0; i < g.SplatCount; i++) Assert.True(SimMath.IsFinite(g.Splats[i].Position) && g.Splats[i].Size > 0);
        for (int i = 0; i < g.GutCount; i++) for (int k = 0; k < g.Guts[i].Count; k++) Assert.True(SimMath.IsFinite(g.GutPoints[g.Guts[i].First + k]));
        for (int i = 0; i < g.CloudCount; i++) Assert.True(g.Clouds[i].Radius > 0 && g.Clouds[i].Density >= 0 && g.Clouds[i].Density <= 1);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void A_death_on_a_raft_makes_a_mess_that_rides_along_dries_and_goes(bool quest)
    {
        var at = new Vector3(0, 0, -260); var w = Scene(at); var ground = new GoreWorld(w); var g = new GoreSim(quest ? GoreSettings.Quest : GoreSettings.Overkill, ground);
        Mess(g, w, at + new Vector3(0, 0.6f, 0), 99, 0); Assert.True(g.DropletCount > 200); Assert.True(g.ChunkCount > 25); int most = 0, ropes = 0;
        for (int i = 0; i < 72 * 200; i++)
        {
            double t = i / 72.0; w.Rafts[5].Position = at + new Vector3((float)t * 0.3f, 0.2f + 0.1f * MathF.Sin((float)t), 0); w.Rafts[5].Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.1f * MathF.Sin((float)t * 0.8f)); w.Time = ground.Time = t;
            g.Update(w, t, 1 / 72f); if (i % 37 == 0) Check(g); most = Math.Max(most, g.SplatCount); ropes = Math.Max(ropes, g.GutCount);
            if (i == 72 * 5) for (int k = 0; k < g.SplatCount; k++) if (g.Splats[k].RaftId == 5) Assert.True(MathF.Abs(g.Splats[k].Position.Y) < 0.05f); // in raft space, on the deck
        }
        Assert.True(most > 30, $"only {most} splats"); Assert.True(ropes >= 2); Assert.True(g.DropletCount == 0 && g.CloudCount == 0); Assert.True(g.ChunkCount < 5, $"{g.ChunkCount} pieces never go away");
        w.Rafts.Clear(); g.Update(w, 201, 1 / 72f); for (int k = 0; k < g.SplatCount; k++) Assert.Equal(0, g.Splats[k].RaftId);
    }

    [Fact]
    public void Everybody_sees_the_same_pieces_go_the_same_way()
    {
        var at = new Vector3(0, 0, -260); var w = Scene(at); var a = new GoreSim(GoreSettings.Overkill, new GoreWorld(w)); var b = new GoreSim(GoreSettings.Overkill, new GoreWorld(w)); Mess(a, w, at, 7, 1); Mess(b, w, at, 7, 1);
        Assert.Equal(a.ChunkCount, b.ChunkCount); for (int i = 0; i < a.ChunkCount; i++) { Assert.Equal(a.Chunks[i].Mesh, b.Chunks[i].Mesh); Assert.Equal(a.Chunks[i].Position, b.Chunks[i].Position); }
        Mess(a, w, at, 8, 2); a.Settings = new GoreSettings { Amount = 0, MaxDroplets = 1400, MaxChunks = 90, MaxSplats = 220, MaxGuts = 8, MaxClouds = 16 }; Assert.Equal(0, a.DropletCount + a.ChunkCount + a.CloudCount);
        Mess(a, w, at, 9, 3); Assert.Equal(0, a.DropletCount + a.ChunkCount + a.CloudCount);
    }

    [Fact]
    public void Is_cheap_and_leaves_no_garbage()
    {
        var at = new Vector3(0, 0, -260); var w = Scene(at); var ground = new GoreWorld(w); var g = new GoreSim(GoreSettings.Overkill, ground); long before = 0; double worst = 0, total = 0; int n = 0;
        for (int i = 0; i < 72 * 20; i++)
        {
            double t = i / 72.0; ground.Time = t; if (i % 144 == 0) Mess(g, w, at + new Vector3(0, 0.6f, 0), (uint)(i + 1), t);
            if (i == 300) before = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.GetTimestamp(); g.Update(w, t, 1 / 72f); double ms = (Stopwatch.GetTimestamp() - sw) * 1000.0 / Stopwatch.Frequency; if (i > 300) { worst = Math.Max(worst, ms); total += ms; n++; }
        }
        long garbage = GC.GetAllocatedBytesForCurrentThread() - before; log.WriteLine($"gore: mean {total / n:0.000} ms, worst {worst:0.00} ms, {garbage} bytes"); Assert.True(garbage < 2000, $"{garbage} bytes"); Assert.True(total / n < 2, $"{total / n} ms");
    }
}
