using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Chum.Core;

/// <summary>A world and its apes. Everything goes through the door a headset uses: poses and commands in, state and events out.</summary>
sealed class Game
{
    public const float Dt = 1 / Tuning.ServerTickRate;
    public readonly ServerWorld W; public readonly List<Ape> Apes = new(); public readonly List<GameEvent> Fresh = new();
    public event Action<GameEvent> On; public Action Every;
    public double T => W.State.Time; public WorldState State => W.State;
    public Game(ServerWorld w) { W = w; }
    public Game(bool quiet, bool debug = true, uint seed = 1) : this(new ServerWorld(new WorldConfig { Seed = seed, Quiet = quiet, AllowDebug = debug })) { }
    public Ape Join(string name) { var a = new Ape(this, W.AddPlayer(name, 0xFF6B4A2F)); Apes.Add(a); return a; }

    public void Tick()
    {
        foreach (var a in Apes) a.SendPose();
        W.Tick(Dt); W.DrainEvents(Fresh);
        foreach (var e in Fresh) { foreach (var a in Apes) a.Hear(e); On?.Invoke(e); }
        Fresh.Clear(); Every?.Invoke();
    }
    public void Run(double seconds) { for (double end = T + seconds - 1e-4; T < end;) Tick(); }
    public bool Until(Func<bool> done, double seconds) { for (double end = T + seconds; T < end; Tick()) if (done()) return true; return done(); }
    public byte[] Saved() { using var m = new MemoryStream(); W.Save(m); return m.ToArray(); }

    /// <summary>How many of a thing exist anywhere: carried, in chests and bags, lying about.</summary>
    public int Total(ItemId id) =>
        Apes.Sum(a => InventoryOps.Count(a.Inv, id) + InventoryOps.CountIn(a.Inv.Worn, id)) + State.Containers.Values.Sum(c => InventoryOps.CountIn(c.Slots, id)) + State.Items.Values.Where(i => i.Stack.Id == id).Sum(i => i.Stack.Count);

    /// <summary>Straight out from the camp to where the water is this deep.</summary>
    public static Vector3 Sea(float depth) { float z = -80; while (WorldGen.Depth(0, z) < depth) z -= 0.25f; return new Vector3(0, 0, z); }
}

/// <summary>One ape. It knows what a player's own game knows, moves at an ape's pace, and can only ask.</summary>
sealed class Ape
{
    readonly Game g; public readonly byte Id; uint poses, asked; readonly HashSet<int> useless = new();
    public Vector3 Head, Velocity, Lean = new Vector3(0, -0.25f, 0.45f), Local; public int Raft; public bool Afloat; public float Yaw;
    public PlayerState S => g.State.Players[Id]; public Inventory Inv => g.W.InventoryOf(Id); public bool Alive => S.Life == LifeState.Alive;
    public Ape(Game g, byte id) { this.g = g; Id = id; Head = S.Pose.Head; }

    public void Hear(GameEvent e)
    {
        if (e.A != Id) return;
        if (e.Type == EventType.PlayerRespawned) { Raft = 0; Afloat = false; Head = S.Pose.Head; Velocity = default; }
        if (e.Type == EventType.PlayerReleased) { Raft = 0; Afloat = true; Head = S.Pose.Head; }
    }

    public static float Surface(Game g, Vector3 at) => OceanWaves.Height(at.X, at.Z, g.T, g.State.Storm01);
    public static float Stand(Vector3 at) => MathF.Max(WorldGen.Height(at.X, at.Z), -0.45f) + Tuning.EyeToFeet;

    public void SendPose()
    {
        if (!Alive || S.GrabbedBy != 0) { Head = S.Pose.Head; return; }
        if (Raft != 0)
        {
            if (!g.State.Rafts.TryGetValue(Raft, out var r) || !RaftBuilding.OverDeck(r, Local))
            { r = g.State.Rafts.Values.FirstOrDefault(o => RaftBuilding.OverDeck(o, o.ToLocal(Head))); Raft = r?.Id ?? 0; if (r != null) Local = r.ToLocal(Head) with { Y = Tuning.EyeToFeet }; else Afloat = WorldGen.Depth(Head.X, Head.Z) > 0.5f; }
            if (r != null) { Head = r.ToWorld(Local); Velocity = r.Velocity; }
        }
        if (Raft == 0 && Afloat) Head.Y = Surface(g, Head) + 0.08f;
        var side = new Vector3(0.2f, 0, 0);
        g.W.SubmitPose(Id, new PlayerPose { Seq = ++poses, FrameRaft = Raft, Head = Head, HandL = Head + Lean - side, HandR = Head + Lean + side, HeadRot = SimMath.Yaw(Yaw), HandLRot = Quaternion.Identity, HandRRot = Quaternion.Identity, Velocity = Velocity, Flags = Afloat ? PoseFlags.Swimming : PoseFlags.None });
    }

    /// <summary>Asks the server for something and returns its answer.</summary>
    public RejectReason Do(ClientCommand c)
    {
        c.Seq = ++asked; int from = g.Fresh.Count; g.W.SubmitCommand(Id, c); g.W.DrainEvents(g.Fresh);
        for (int i = from; i < g.Fresh.Count; i++) { var e = g.Fresh[i]; if (e.Type == EventType.CommandRejected && e.Only == Id && (uint)e.C == asked) return (RejectReason)e.B; }
        return RejectReason.None;
    }

    public int Count(ItemId id) => InventoryOps.Count(Inv, id);
    public void Give(ItemId id, int count = 1) => Do(ClientCommand.DebugGive(id, count));
    public void Teleport(Vector3 to, bool afloat = false) { Raft = 0; Do(ClientCommand.DebugTeleport(to)); Head = to; Afloat = afloat; Velocity = default; g.Tick(); }

    // ------------------------------------------------------------------ hands and pockets

    public void PutAway(Hand hand)
    {
        var h = Inv.Hands[(int)hand]; if (h.IsEmpty) return;
        for (int i = 0; i < Inv.Pack.Length; i++) if (InventoryOps.CanStack(Inv.Pack[i], h) && Inv.Pack[i].Count + h.Count <= InventoryOps.MaxStack(h.Id)) { Do(ClientCommand.Move(SlotRef.OfHand(hand), SlotRef.OfPack(i))); return; }
        for (int i = 0; i < Inv.Pack.Length; i++) if (Inv.Pack[i].IsEmpty) { Do(ClientCommand.Move(SlotRef.OfHand(hand), SlotRef.OfPack(i))); return; }
        Do(ClientCommand.Drop(hand, Head + new Vector3(0.3f, -0.3f, 0.3f), Quaternion.Identity, default));
    }

    public bool Hold(ItemId id, Hand hand = Hand.Right)
    {
        if (!Inv.Hands[(int)hand].IsEmpty && Inv.Hands[(int)hand].Id == id) return true;
        PutAway(hand);
        for (int i = 0; i < Inv.Pack.Length; i++) if (!Inv.Pack[i].IsEmpty && Inv.Pack[i].Id == id) return Do(ClientCommand.Move(SlotRef.OfPack(i), SlotRef.OfHand(hand))) == RejectReason.None;
        var other = hand == Hand.Left ? Hand.Right : Hand.Left;
        return !Inv.Hands[(int)other].IsEmpty && Inv.Hands[(int)other].Id == id && Do(ClientCommand.Move(SlotRef.OfHand(other), SlotRef.OfHand(hand))) == RejectReason.None;
    }

    /// <summary>Claps two things together.</summary>
    public bool Smash(ItemId left, ItemId right) => Hold(left, Hand.Left) && Hold(right, Hand.Right) && Do(ClientCommand.SmashCraft()) == RejectReason.None;

    public RejectReason Make(ushort recipe, int times = 1)
    { var no = Do(ClientCommand.Craft(recipe, times)); if (no == RejectReason.None && !g.Until(() => Inv.Queue.Count == 0 || !Alive, RecipeTable.Get(recipe).Seconds * times + 3)) no = RejectReason.Cooldown; return no; }

    // ------------------------------------------------------------------ getting about

    public bool WalkTo(Vector3 target, float within = 1.5f, float speed = 5)
    {
        Raft = 0; Afloat = false; var path = Land.Path(Head, target); if (path == null) return false;
        path.Add(target);
        foreach (var way in path)
            while (true)
            {
                if (!Alive) return false;
                if (SimMath.FlatDistance(Head, target) <= within) { Velocity = default; return true; }
                var to = SimMath.Flat(way - Head); float left = to.Length(); if (left < 0.25f) break;
                var dir = to / left; float rise = (WorldGen.Height(Head.X + dir.X * 0.3f, Head.Z + dir.Z * 0.3f) - WorldGen.Height(Head.X, Head.Z)) / 0.3f;
                Head += dir * MathF.Min(left, speed * Game.Dt / MathF.Sqrt(1 + rise * rise)); Head.Y = Stand(Head); Velocity = dir * speed; Yaw = MathF.Atan2(dir.X, dir.Z); g.Tick();
            }
        Velocity = default; return SimMath.FlatDistance(Head, target) <= within + 0.5f;
    }

    /// <summary>Swims in a straight line; false when it did not arrive alive.</summary>
    public bool SwimTo(Func<Vector3> target, float within, float speed = 2.4f)
    {
        Raft = 0; Afloat = true;
        for (int i = 0; i < 30 * 60 && Alive; i++)
        {
            var to = SimMath.Flat(target() - Head); if (to.Length() <= within) { Velocity = default; return true; }
            Velocity = SimMath.SafeNormalize(to, Vector3.UnitZ) * speed; Head += Velocity * Game.Dt; Afloat = WorldGen.Depth(Head.X, Head.Z) > 0.55f; if (!Afloat) Head.Y = Stand(Head); g.Tick();
        }
        return false;
    }

    /// <summary>Gathers until this many are in the pack. Uses the right tool when the thing needs one.</summary>
    public bool Gather(NodeKind kind, ItemId want, int have, ItemId tool = ItemId.None)
    {
        while (Count(want) < have && Alive)
        {
            int node = -1; float near = float.MaxValue;
            for (int i = 0; i < WorldGen.Nodes.Count; i++)
            { var n = WorldGen.Nodes[i]; if (n.Kind != kind || g.State.Nodes[i].Health01 <= 0 || useless.Contains(i)) continue; float d = Vector3.Distance(n.Position, Head); if (d < near) { near = d; node = i; } }
            if (node < 0) return false;
            var place = WorldGen.Nodes[node]; if (!WalkTo(place.Position, 1.3f + NodeTable.Get(kind).Radius * place.Scale)) { useless.Add(node); continue; }
            for (int k = 0, no = 0; no < 3 && Alive && g.State.Nodes[node].Health01 > 0 && Count(want) < have; k++)
            {
                if (tool != ItemId.None && !Hold(tool)) return false; // worn out
                var answer = tool != ItemId.None ? Do(ClientCommand.HitNode(node, Hand.Right, place.Position + new Vector3(0, 0.5f, 0), 4)) : Do(ClientCommand.PullNode(node, (Hand)(k & 1)));
                if (answer != RejectReason.None) no++; g.Run(tool != ItemId.None ? 0.5 : 0.3); if (no == 3) useless.Add(node);
            }
        }
        return Count(want) >= have;
    }

    // ------------------------------------------------------------------ on the water

    /// <summary>Builds a log raft, one square at a time, standing on what is already there. Returns its id, or 0.</summary>
    public int Launch(Vector3 at, int wide, int far, Action<RejectReason> refused = null)
    {
        Hold(ItemId.BuildersHammer); var had = g.State.Rafts.Keys.ToHashSet(); var no = Do(ClientCommand.PlaceCell(0, default, at, 0)); if (no != RejectReason.None) { refused?.Invoke(no); return 0; }
        int raft = g.State.Rafts.Keys.First(k => !had.Contains(k)); Afloat = false; Raft = raft; Local = new Vector3(0, Tuning.EyeToFeet, 0); g.Run(0.4);
        for (int z = 0; z < far; z++) for (int x = 0; x < wide; x++)
        {
            if (x == 0 && z == 0) continue;
            var from = x > 0 ? new CellCoord(x - 1, z) : new CellCoord(0, z - 1); Local = from.LocalCentre + new Vector3(0, Tuning.EyeToFeet, 0); g.Run(0.4);
            no = Do(ClientCommand.PlaceCell(raft, new CellCoord(x, z), default, 0)); if (no != RejectReason.None) { refused?.Invoke(no); return 0; }
        }
        return raft;
    }

    public RejectReason Build(StructureKind kind, Vector3 pos, float yaw = 0) { Hold(ItemId.BuildersHammer); return Do(ClientCommand.PlaceStructure(kind, Raft, pos, SimMath.Yaw(yaw))); }
    public StructureState Find(StructureKind kind) => g.State.Structures.Values.Where(s => s.Kind == kind).OrderBy(s => Vector3.Distance(g.State.WorldPosition(s), Head)).FirstOrDefault();

    /// <summary>Walks about on deck at an ape's pace.</summary>
    public void Shuffle(Vector3 local) { var d = SimMath.Flat(local - Local); Local += SimMath.ClampLength(d, 4 * Game.Dt); }

    public void Stroke(Vector3 way, int k)
    {
        var r = g.State.Rafts[Raft]; var want = SimMath.SafeNormalize(SimMath.Flat(way), Vector3.UnitZ) * 3 - SimMath.Flat(r.Velocity);
        Do(ClientCommand.PaddleStroke(Raft, new Vector3(Local.X + (k % 2 == 0 ? 0.6f : -0.6f), 0, Local.Z), Vector3.Transform(SimMath.SafeNormalize(want, Vector3.UnitZ) * 90, Quaternion.Conjugate(r.Rotation))));
    }

    public bool PaddleTo(Func<Vector3> target, float within, double seconds)
    {
        Hold(ItemId.Paddle); var way = Land.Path(Head, target(), true) ?? new List<Vector3>(); int k = 0, next = 0;
        for (double end = g.T + seconds; g.T < end && Alive && Raft != 0; k++)
        {
            var to = SimMath.Flat(target() - Head); if (to.Length() <= within) return true;
            while (next < way.Count && SimMath.FlatDistance(way[next], Head) < 3) next++;
            Stroke(next < way.Count ? way[next] - Head : to, k); g.Run(0.27);
        }
        return false;
    }

    public MonsterState Nearest(MonsterKind kind, bool dead = false) =>
        g.State.Monsters.Values.Where(m => m.Kind == kind && (m.Action >= MonsterAction.Dying) == dead && m.ButcherStage < 4).OrderBy(m => Vector3.DistanceSquared(m.Position, Head)).FirstOrDefault();

    /// <summary>
    /// Hunting from a raft: jump in and splash until they come, climb out before the window is over, then stab whatever comes
    /// within reach of the deck. Returns the animal that was killed, or null.
    /// </summary>
    public MonsterState Hunt(MonsterKind kind, ItemId spear, double seconds, Action<string> say)
    {
        int kills = S.Kills, dips = 0; double end = g.T + seconds, nextDip = 0, nextStab = 0; MonsterState prey = null; var gills = MonsterTable.Get(kind).Parts.First(p => p.Part == MonsterPart.Gills).Centre;
        while (g.T < end && Alive && S.Kills == kills)
        {
            if (Raft == 0 || !Hold(spear)) return null;
            var r = g.State.Rafts[Raft]; var m = Nearest(kind);
            if ((m == null || Vector3.Distance(m.Position, Head) > 6) && g.T > nextDip && S.Health > 55)
            {
                int raft = Raft; var back = Local; var edge = r.Cells.Keys.Select(c => c.LocalCentre).OrderByDescending(c => c.LengthSquared()).First(); Raft = 0; Afloat = true; Head = r.ToWorld(edge * 1.5f + SimMath.SafeNormalize(edge, Vector3.UnitZ) * 0.8f);
                double t0 = g.T; g.Until(() => !Alive || S.GrabbedBy != 0 || S.HuntMeter > 0.6f, 6); if (dips++ == 0) say($"Jumps in next to the raft and splashes. After {g.T - t0:0.0} seconds there are {g.State.Monsters.Values.Count(o => o.TargetPlayer == Id)} fins around, so out again.");
                g.Until(() => !Alive || S.GrabbedBy == 0, 20); if (!Alive) return null;
                Raft = raft; Local = back; Afloat = false; nextDip = g.T + 16; g.Tick(); continue;
            }
            if (m != null)
            {
                var at = m.Position + Vector3.Transform(gills * m.Scale, m.Rotation); var l = r.ToLocal(at); var cell = r.Cells.Keys.OrderBy(c => Vector3.DistanceSquared(c.LocalCentre, l)).First().LocalCentre;
                Shuffle(new Vector3(Math.Clamp(l.X, cell.X - 0.6f, cell.X + 0.6f), 0, Math.Clamp(l.Z, cell.Z - 0.6f, cell.Z + 0.6f))); Lean = SimMath.ClampLength(at - Head, 1.1f);
                if (g.T > nextStab && Vector3.Distance(Head + Lean, at) < 1.9f) { nextStab = g.T + 0.45; prey = m; Do(ClientCommand.HitMonster(m.Id, Hand.Right, MonsterPart.Gills, gills, 4.5f)); }
            }
            g.Tick();
        }
        Lean = new Vector3(0, -0.25f, 0.45f); return S.Kills > kills ? prey : null;
    }

    /// <summary>Cuts up a carcass from the raft, down to the ribs. False when it got away or something else happened.</summary>
    public bool CutUp(int id, ItemId knife, double seconds)
    {
        double end = g.T + seconds; g.Until(() => !g.State.Monsters.TryGetValue(id, out var m) || m.Action == MonsterAction.Carcass, 15);
        while (g.T < end && Alive && g.State.Monsters.TryGetValue(id, out var m) && m.ButcherStage < 4)
        {
            float r = MonsterTable.Get(m.Kind).BodyRadius, reach = 2.6f + r * 0.5f; var hide = Hide(m); Vector3 World() => m.Position + Vector3.Transform(Hide(m), m.Rotation);
            if (Raft == 0 || (Vector3.Distance(World(), Head) > reach && !PaddleTo(World, reach - 0.8f, 90))) return false;
            Hold(knife); Do(ClientCommand.Butcher(id, Hand.Right, hide)); g.Run(0.4);
        }
        return !g.State.Monsters.TryGetValue(id, out var left) || left.ButcherStage == 4;
    }

    /// <summary>The nearest place on the skin of a floating body, in the body's own space: that is where a player puts the knife, not into its middle.</summary>
    Vector3 Hide(MonsterState m)
    {
        var def = MonsterTable.Get(m.Kind); var l = Vector3.Transform(Head - m.Position, Quaternion.Conjugate(m.Rotation));
        var side = SimMath.SafeNormalize(new Vector3(l.X, l.Y, 0), Vector3.UnitY) * (def.BodyRadius * 0.9f);
        return new Vector3(side.X, side.Y, Math.Clamp(l.Z, def.HeadLength - def.Length * 0.8f, 0));
    }
}

/// <summary>The way over land, or for a raft over water: a two metre grid of everything shallow enough to wade or deep enough to float.</summary>
static class Land
{
    const int N = 201, Half = N / 2; const float Step = 2;
    static readonly Lazy<float[]> heights = new(() => { var h = new float[N * N]; for (int z = 0; z < N; z++) for (int x = 0; x < N; x++) h[z * N + x] = WorldGen.Height((x - Half) * Step, (z - Half) * Step); return h; });

    static bool Open(float h, bool water) => water ? h < -0.7f : h > -0.6f;

    static int Cell(Vector3 at, bool water)
    {
        var h = heights.Value; int cx = (int)MathF.Round(at.X / Step) + Half, cz = (int)MathF.Round(at.Z / Step) + Half, best = -1; float near = float.MaxValue;
        for (int z = Math.Max(0, cz - 8); z <= Math.Min(N - 1, cz + 8); z++) for (int x = Math.Max(0, cx - 8); x <= Math.Min(N - 1, cx + 8); x++)
        { float d = (x - cx) * (x - cx) + (z - cz) * (z - cz); if (Open(h[z * N + x], water) && d < near) { near = d; best = z * N + x; } }
        return best;
    }

    public static List<Vector3> Path(Vector3 from, Vector3 to, bool water = false)
    {
        int a = Cell(from, water), b = Cell(to, water); if (a < 0 || b < 0) return null;
        var h = heights.Value; var cost = new float[N * N]; Array.Fill(cost, float.MaxValue); var came = new int[N * N]; var open = new PriorityQueue<int, float>(); cost[b] = 0; came[b] = b; open.Enqueue(b, 0);
        while (open.TryDequeue(out int i, out float c))
        {
            if (i == a) break; if (c > cost[i]) continue; int x = i % N, z = i / N;
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
            { int nx = x + dx, nz = z + dz, j = nz * N + nx; if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= N || nz >= N || !Open(h[j], water)) continue; float n = c + Step * MathF.Sqrt(dx * dx + dz * dz) + (water ? 6 * MathF.Max(0, h[j] + 1.5f) : 1.5f * MathF.Abs(h[j] - h[i])); if (n < cost[j]) { cost[j] = n; came[j] = i; open.Enqueue(j, n); } }
        }
        if (cost[a] == float.MaxValue) return null;
        var path = new List<Vector3>(); for (int i = a; i != b; i = came[i]) path.Add(new Vector3((came[i] % N - Half) * Step, 0, (came[i] / N - Half) * Step)); return path;
    }
}
