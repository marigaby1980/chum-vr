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

    /// <summary>A photograph of the real game had planks of flesh right across both eyes at the moment of death.</summary>
    [Theory, InlineData(0.6f), InlineData(-0.8f)]
    public void Nothing_hangs_right_before_the_eyes_of_whoever_dies(float height)
    {
        var at = new Vector3(0, 0, -260); var w = Scene(at); if (height < 0) w.Rafts.Clear(); var g = new GoreSim(GoreSettings.Overkill, new GoreWorld(w)); var chest = at + new Vector3(0, height, 0); var eye = g.Eye = chest + new Vector3(0, 0.42f, 0.06f);
        Mess(g, w, chest, 5, 0); int strands = 0, pieces = 0;
        for (int i = 0; i < 72 * 8; i++)
        {
            g.Update(w, i / 72.0, 1 / 72f); Check(g); strands = Math.Max(strands, g.SinewCount); pieces = Math.Max(pieces, g.ChunkCount);
            for (int k = 0; k < g.ChunkCount; k++) Assert.True(Vector3.Distance(g.Chunks[k].Position, eye) > 0.6f, $"a piece {Vector3.Distance(g.Chunks[k].Position, eye):0.00} m away after {i / 72f:0.0} s");
            for (int k = 0; k < g.GutCount; k++) for (int n = 0; n < g.Guts[k].Count; n++) Assert.True(Vector3.Distance(g.GutPoints[g.Guts[k].First + n], eye) > 0.6f, "guts before the eyes");
            for (int k = 0; k < g.SinewCount; k++) { var l = g.Sinews[k]; for (float t = 0; t <= 1; t += 0.1f) Assert.True(Vector3.Distance(Vector3.Lerp(l.A, l.B, t), eye) - l.Radius > 0.4f, "a strand before the eyes"); }
        }
        Assert.True(pieces > 20 && strands > 0, $"{pieces} pieces, {strands} strands: the scene has to be a real one");
    }

    /// <summary>Two have an ape between them, haul, and it gives. Its arms and legs start where the living body had them, stay in their joints, bend only the way
    /// they do in life, never go through the trunk, and trail behind; the ones it had lost before are drawn torn.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void Arms_and_legs_of_a_torn_body_hang_loose_in_their_joints(bool lengthwise)
    {
        var at = new Vector3(0, -3, -260); var w = Scene(at); w.Rafts.Clear(); w.Players[1].LostLimbs = LimbFlags.LegRight; var g = new GoreSim(GoreSettings.Quest, new GoreWorld(w)); var said = new System.Collections.Generic.List<string>();
        g.PlaceOnApe = (who, bone) => { Assert.Equal(1, who); said.Add(bone); return bone.StartsWith("hand") ? at + new Vector3(bone.EndsWith("_l") ? -0.3f : 0.3f, 0.5f, 0.3f) : (Vector3?)null; };
        var e = new GameEvent { Type = EventType.CorpseHeld, A = 1, B = 10, C = 11, F = lengthwise ? 1 : 0, P = at, V = Vector3.UnitX, Seed = 5, Time = 0 }; g.Handle(e, w); var pieces = new GorePiece[GoreMeshes.MostPieces]; float bent = 0, trailed = 0;
        Assert.Equal(new[] { "foot_l", "foot_r", "forearm_l", "forearm_r", "hand_l", "hand_r", "shin_l", "shin_r" }, System.Linq.Enumerable.OrderBy(said, x => x, StringComparer.Ordinal));
        for (int i = 0; i < 72 * 14; i++)
        {
            float t = i / 72f; for (int k = 0; k < 2; k++) { var m = w.Monsters[10 + k]; m.Action = MonsterAction.Feed; m.Position = at + new Vector3((k == 0 ? 2.0f : -2.0f) + 0.15f * MathF.Sin(t * 14), 0.1f * MathF.Sin(t * 9 + k), 0); m.Rotation = SimMath.Look(new Vector3(k == 0 ? -1 : 1, 0.2f * MathF.Sin(t * 7), 0)); }
            if (i == 144) { e.Type = EventType.CorpseHalved; g.Handle(e, w); }
            g.Update(w, t, 1 / 72f); Check(g); int halves = 0;
            for (int k = 0; k < g.ChunkCount; k++)
            {
                ref var c = ref g.Chunks[k]; if (!HalfBody.Is(c.Mesh)) { Assert.Equal(0, c.Limbs); Assert.Equal(1, GoreDraw.Pieces(c, g.Limbs.Poses, pieces)); continue; }
                halves++; Assert.True(c.Limbs > 0); Assert.Equal(3, GoreDraw.Pieces(c, g.Limbs.Poses, pieces)); ref readonly var h = ref HalfBody.Of(c.Mesh);
                for (int n = 1; n < 3; n++)
                {
                    ref readonly var l = ref n == 1 ? ref h.First : ref h.Second; bool gone = l.Flag == LimbFlags.LegRight; Assert.Equal(gone ? l.Torn : l.Whole, pieces[n].Mesh);
                    var root = Vector3.Transform(Vector3.Zero, pieces[n].At); var socket = c.Position + Vector3.Transform((l.Root - h.InApe) * c.Scale, c.Rotation); Assert.True(Vector3.Distance(root, socket) < 1e-3f, "out of its socket");
                    Assert.Equal(gone, pieces[n].Hinge.W == 0); if (gone) continue;
                    var q = new Quaternion(pieces[n].Bend.X, pieces[n].Bend.Y, pieces[n].Bend.Z, pieces[n].Bend.W); Assert.InRange(q.Length(), 0.99f, 1.01f); float angle = 2 * MathF.Acos(Math.Clamp(q.W, -1, 1)) * 180 / MathF.PI; Assert.InRange(angle, 0, 128); bent = MathF.Max(bent, angle);
                    // Which way it is bent: an arm to the front, a leg to the back.
                    var along = Vector3.Normalize(l.Tip - l.Bend); var turned = Vector3.Transform(along, q); if (angle > 75) Assert.True((turned.Z - along.Z) * (l.Arm ? 1 : -1) > 0, "bent the wrong way");
                    trailed = MathF.Max(trailed, Vector3.Distance(Vector3.TransformNormal(l.Bend - l.Root, pieces[n].At), Vector3.Transform(l.Bend - l.Root, c.Rotation)));
                }
            }
            Assert.Equal(2, halves);
        }
        log.WriteLine($"bent up to {bent:0} degrees, elbows and knees up to {trailed:0.00} m from where they were modelled"); Assert.True(bent > 25 && trailed > 0.15f, $"stiff: {bent} degrees, {trailed} m");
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
        long garbage = GC.GetAllocatedBytesForCurrentThread() - before; log.WriteLine($"gore: mean {total / n:0.000} ms, worst {worst:0.00} ms, {garbage} bytes"); Assert.True(garbage < 2000, $"{garbage} bytes");
    }
}
