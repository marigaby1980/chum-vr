using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Chum.Audio;
using Chum.Core;
using Chum.Game;
using Chum.Net;
using Chum.Presentation;
using Chum.Rendering;
using UnityEngine;
using Xunit;
using Xunit.Abstractions;
using N = System.Numerics;

/// <summary>The real loop, a real server on its own thread, and a script in place of the player.</summary>
[Collection("Engine")]
public sealed class GameLoopTests : IDisposable
{
    sealed class Devices : IControls
    {
        public bool Headset { get; set; } public Action<ControlFrame> Do = f => { }; public float Felt;
#pragma warning disable 67
        public event Action<N.Vector3, N.Quaternion> HeadMoved;
#pragma warning restore 67
        public void Read(ControlFrame f) { f.Keys = default; f.Typed = ""; f.Erase = f.Enter = false; Do(f); }
        public void Vibrate(int hand, float strength) => Felt = MathF.Max(Felt, strength);
        public void Close() { }
    }
    sealed class Rooms : IDoors
    {
        public bool OnlineReady => false; static WorldConfig Config => new WorldConfig { Seed = 7, AllowDebug = true, StartHour = 11, FreezeTime = true };
        public IClientSession Solo(PlayerProfile me) => Sessions.Solo(me, Config); public IClientSession HostLan(PlayerProfile me) => Sessions.Solo(me, Config);
        public Task<IClientSession> HostOnline(PlayerProfile me) => throw new NotSupportedException(); public static Task<IClientSession> Friends; public Task<IClientSession> JoinOnline(PlayerProfile me, string code) => Friends ?? throw new NotSupportedException();
        public IClientSession JoinLan(PlayerProfile me, string address, int port) => Sessions.Failed("Nobody answers at " + address + "."); public bool Look(bool on, float dt, List<LanGame> into) => true;
    }

    readonly ITestOutputHelper output; readonly Devices pad = new Devices(); GameLoop game; Keys keys; float yaw, pitch; bool aimed; readonly List<string> refused = new List<string>();
    public GameLoopTests(ITestOutputHelper output) { this.output = output; }
    public void Dispose() { if (game != null) UnityEngine.Object.Destroy(game.gameObject); Engine.Frame(0.016f); Engine.Reset(); }

    Play Play => game.Player; PlayerState Me => game.Player.Me; WorldState World => game.Player.World;

    void Begin(bool headset, bool built = true)
    {
        WorldView.Built = built; Engine.Reset(); Debug.Errors.Clear(); SoundBank.Heard.Clear(); FxView.Seen.Clear(); Physics.simulationMode = SimulationMode.Script; Look.Forget(); pad.Headset = headset;
        var ground = new GameObject("Ground") { layer = Layers.Locomotion }; ground.AddComponent<HeightCollider>().Height = WorldGen.Height;
        if (!headset) pad.Do = f => { if (aimed) { keys.Look = new N.Vector2(Degrees(yaw - Desk.Yaw), -(pitch - Desk.Pitch) * 180 / MathF.PI); } f.Keys = keys; keys.Look = default; };
        var atlas = new UiFontAtlas(File.ReadAllBytes(Path.Combine(Here(), "../../../Assets/Chum/Resources/Chum/Textures/Ui/ui_metrics.bytes")));
        string settings = Path.Combine(Path.GetTempPath(), "chum-test-player.txt"); File.Delete(settings);
        game = GameLoop.Create(new GameObject("CHUM").transform, pad, new Rooms(), atlas, new Material((Shader)null), settings);
        Until(() => Play.Live && Play.Alive, 6, "the world to open"); if (!built) { Run(1); Assert.Equal(1, VisorView.Fade); Assert.True(game.Rig.Frozen); Assert.True(Dark.Open); Assert.Contains("CHUM", Words(Dark)); Assert.InRange((Dark.Position - game.Body.Head).Length(), 1.3f, 1.7f); WorldView.Built = true; } Play.Session.EventPlayed += e => { if (e.Type == Chum.Core.EventType.CommandRejected) refused.Add((CommandType)e.A + " " + (RejectReason)e.B); }; Run(1.6f); Assert.Equal(0, VisorView.Fade);
    }
    public static string Here([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.GetDirectoryName(file);
    DesktopBody Desk => (DesktopBody)typeof(GameLoop).GetField("desktop", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(game);
    static float Degrees(float r) { while (r > MathF.PI) r -= 2 * MathF.PI; while (r < -MathF.PI) r += 2 * MathF.PI; return r * 180 / MathF.PI; }

    // The server keeps real time, so the frames have to as well.
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); double next;
    void Frame() { if (next < clock.Elapsed.TotalSeconds - 0.1) next = clock.Elapsed.TotalSeconds; next += 1 / 60.0; double wait = next - clock.Elapsed.TotalSeconds; if (wait > 0) Thread.Sleep((int)(wait * 1000)); Engine.Frame(1 / 60f); Assert.True(Debug.Errors.Count == 0, Debug.Errors.Count == 0 ? "" : Debug.Errors[0].ToString()); }
    void Run(float seconds) { for (int i = 0; i < seconds * 60; i++) Frame(); }
    void Until(Func<bool> done, float seconds, string what) { for (int i = 0; i < seconds * 60; i++) { if (done()) return; Frame(); } Assert.True(done(), "Waited " + seconds + " s for " + what + "."); }
    void Tap(Action<bool> key) { key(true); Run(0.1f); key(false); Run(0.12f); }
    void LookAt(N.Vector3 p) { var d = p - game.Body.Head; aimed = true; yaw = MathF.Atan2(d.X, d.Z); pitch = -MathF.Atan2(d.Y, MathF.Sqrt(d.X * d.X + d.Z * d.Z)); Run(0.12f); }
    static N.Vector3 Middle(Board b, Func<UiElement, bool> which) { Assert.True(b.List.Elements.Any(which), "Not on the board: " + string.Join(" ", b.List.Elements.Where(x => x.Slot.Area != 0).Select(x => x.Slot.Area + ":" + x.Slot.Index)) + " of " + b.List.Elements.Count); var e = b.List.Elements.First(which); return b.ToWorld(new N.Vector3(e.X, e.Y, 0)); }
    void Give(ItemId id, int n) { int had = InventoryOps.Count(Play.Session.Inventory, id); Play.Do(ClientCommand.DebugGive(id, n)); Until(() => InventoryOps.Count(Play.Session.Inventory, id) >= had + n, 3, n + " " + id); Stash(); }
    // A gift lands in an empty hand first.
    void Stash() { for (int h = 0; h < 2; h++) if (Play.Inv.Hands[h].Id != ItemId.None) { var moves = new List<ClientCommand>(); InventoryPredictor.Stow(Play.Inv, (Hand)h, moves); foreach (var m in moves) Play.Do(m); } Until(() => Play.Session.Inventory.Hands.All(x => x.IsEmpty), 3, "empty hands"); }
    SlotRef Find(ItemId id) { for (int i = 0; i < Play.Inv.Pack.Length; i++) if (Play.Inv.Pack[i].Id == id) return SlotRef.OfPack(i); for (int i = 0; i < 4; i++) if (Play.Inv.Belt[i].Id == id) return SlotRef.OfBelt(i); for (int i = 0; i < 2; i++) if (Play.Inv.Hands[i].Id == id) return SlotRef.OfHand((Hand)i); throw new Exception("No " + id); }
    void Arm(ItemId id) { Play.Do(ClientCommand.Move(Find(id), SlotRef.OfHand(Hand.Right))); Until(() => Play.Session.Inventory.Hands[1].Id == id, 3, id + " in the hand"); }
    float Height => game.Body.Head.Y - WorldGen.Height(game.Body.Head.X, game.Body.Head.Z);

    [Fact]
    public void At_a_desk_you_walk_open_the_pack_and_smash_an_axe()
    {
        Begin(false); Assert.InRange(Height, 0.5f, 0.75f);
        var from = game.Body.Head; aimed = true; yaw = MathF.PI; pitch = 0; keys.Move = new N.Vector2(0, 1); Run(1); keys.Move = default; Run(0.3f); float walked = (game.Body.Head - from).Length(); Assert.InRange(walked, 1.8f, 4.5f); Assert.InRange(Height, 0.5f, 0.75f);

        Give(ItemId.Wood, 6); Give(ItemId.Stone, 6); Give(ItemId.PalmFiber, 6); Tap(on => keys.Pack = on); Assert.True(game.Boards.PackOpen); var pack = game.Boards[BoardId.Pack];
        Assert.InRange(N.Vector3.Distance(pack.Position, game.Body.Head), 0.42f, 0.75f);
        var wood = Find(ItemId.Wood); LookAt(Middle(pack, e => e.Slot.Equals(wood))); Tap(on => keys.ClickLeft = on); Assert.Equal(ItemId.Wood, Play.Inv.Hands[1].Id);
        var stone = Find(ItemId.Stone); LookAt(Middle(pack, e => e.Slot.Equals(stone))); Tap(on => keys.ClickRight = on); Assert.Equal(ItemId.Stone, Play.Inv.Hands[0].Id);
        Tap(on => keys.Pack = on); Assert.False(game.Boards.PackOpen); pitch = 0; Run(0.3f);
        var recipe = CraftingRules.EvaluateSmash(Play.Inv, out var why); Assert.True(recipe != null && why == RejectReason.None, "Wood and stone make nothing: " + why + " from " + string.Join(", ", Play.Inv.Hands.Concat(Play.Inv.Pack).Concat(Play.Inv.Belt).Where(x => !x.IsEmpty).Select(x => x.Count + " " + x.Id)));
        Tap(on => keys.Clap = on); output.WriteLine("Refused: " + string.Join(", ", refused) + "; truly holding " + Play.Session.Inventory.Hands[0].Id + " " + Play.Session.Inventory.Hands[1].Id); Until(() => InventoryOps.Count(Play.Session.Inventory, recipe.Output) > 0, 3, "the smashed " + recipe.Output); Assert.Contains("smash_craft", SoundBank.Heard);

        // Throwing: along the view, fast, and only once.
        Run(0.4f); if (Play.Inv.Hands[1].Id != recipe.Output) Arm(recipe.Output); pitch = -0.2f; Run(0.3f); Tap(on => keys.Throw = on);
        WorldItemState flying = null; Until(() => (flying = World.Items.Values.FirstOrDefault(i => i.Stack.Id == recipe.Output && i.ThrownBy == Me.Id)) != null, 2, "the thrown item"); output.WriteLine("Thrown at " + flying.Velocity.Length().ToString("0.0") + " m/s"); Assert.True(Play.Inv.Hands[1].IsEmpty);
        Assert.True(N.Vector3.Distance(World.WorldPosition(flying), game.Body.Head) > 0.5f);
    }

    [Fact]
    public void With_a_headset_you_stand_on_your_hands_reach_for_the_pack_and_poke()
    {
        var poses = new[] { new N.Vector3(-0.28f, -0.5f, 0.22f), new N.Vector3(0.28f, -0.5f, 0.22f) }; var turns = new[] { N.Quaternion.Identity, N.Quaternion.Identity }; var grip = new float[2]; var world = new N.Vector3?[2];
        pad.Do = f => { f.HeadTracked = true; f.Head = new N.Vector3(0, 1.2f, 0); f.HeadRotation = N.Quaternion.Identity; for (int i = 0; i < 2; i++) { f.Hands[i].Tracked = true; f.Hands[i].Grip = grip[i]; f.Hands[i].Position = world[i] is N.Vector3 p ? game.Rig.Root.InverseTransformPoint(p.ToUnity()).ToNumerics() : f.Head + poses[i]; f.Hands[i].Rotation = world[i] != null ? N.Quaternion.Conjugate(game.Rig.Root.rotation.ToNumerics()) * turns[i] : turns[i]; } };
        Begin(true); output.WriteLine("Head " + Height.ToString("0.00") + " m up"); Assert.InRange(Height, 0.3f, 0.8f); Assert.Contains(SoundBank.Heard, s => s.StartsWith("hand_slap")); Assert.True(pad.Felt > 0);
        Assert.True((Me.Pose.Flags & (PoseFlags.TouchLeft | PoseFlags.TouchRight)) != 0);

        N.Vector3 Zone() => BodyZones.Centre(BodyZone.Pack, game.Body.Head, game.Body.HeadRotation);
        for (int i = 0; i < 20; i++) { world[0] = Zone(); turns[0] = game.Body.HeadRotation; Frame(); } grip[0] = 1; for (int i = 0; i < 10; i++) { world[0] = Zone(); Frame(); } Assert.True(game.Boards.PackOpen, "The left shoulder should open the pack."); grip[0] = 0; world[0] = null; turns[0] = N.Quaternion.Identity; Run(0.4f);

        var pack = game.Boards[BoardId.Pack]; Assert.InRange(N.Vector3.Distance(pack.Position, game.Body.Head), 0.42f, 0.8f); int craft = pack.List.Elements.First(e => e.Action != 0 && game.Boards.Pack.Poke(e.Action).Nav == BoardNav.Craft).Action;
        void Finger(float depth) { var e = game.Boards[BoardId.Pack].List.Elements.First(x => x.Action == craft); turns[1] = pack.Rotation; world[1] = pack.ToWorld(new N.Vector3(e.X, e.Y, 0)) + N.Vector3.Transform(new N.Vector3(0.012f, 0.008f, depth - 0.105f), pack.Rotation); }
        for (int i = 0; i < 15; i++) { Finger(-0.05f); Frame(); } Assert.NotEqual(0, pack.Fingers[1].Hover); for (int i = 0; i < 6; i++) { if (game.Boards[BoardId.Pack].Open) Finger(0.018f); Frame(); }
        Assert.True(game.Boards[BoardId.Craft].Open, "Poking the craft key should open the craft board."); Assert.False(game.Boards[BoardId.Pack].Open); Assert.Contains("ui_poke", SoundBank.Heard);
    }

    [Fact]
    public void The_first_steps_wait_for_the_player_and_end_on_a_raft()
    {
        Begin(false); var card = Play.Cards.Step; Assert.True(Play.Cards.Lesson && game.Boards[BoardId.Card].Open); Assert.Equal(Lesson.Walk, card.Lesson); Run(6); Assert.Equal(Lesson.Walk, card.Lesson); Assert.False(card.Done);
        aimed = true; yaw = MathF.PI; pitch = 0; keys.Move = new N.Vector2(0, 1); Until(() => card.Done, 8, "six metres on foot"); keys.Move = default; Assert.Contains("learn_recipe", SoundBank.Heard); Until(() => card.Lesson == Lesson.Gather && !card.Done, 4, "the next step");
        Give(ItemId.Wood, 2); Give(ItemId.PalmFiber, 2); Assert.False(card.Done); Give(ItemId.Stone, 2); Until(() => card.Lesson == Lesson.Pack && !card.Done, 4, "the pack lesson");
        Tap(on => keys.Pack = on); Until(() => card.Lesson == Lesson.Tool, 4, "the tool lesson"); Run(0.3f); var pack = game.Boards[BoardId.Pack]; Assert.True(pack.ToLocal(game.Boards[BoardId.Card].Position).Y > PackBoard.Height / 2, "The card should stand on the pack, not behind it.");
        var ahead = pack.Position - game.Body.Head; Assert.True(game.Boards.Hides(game.Body.Head + ahead * 5, game.Body), "A friend behind the open pack shows an elbow at its edge."); Assert.False(game.Boards.Hides(game.Body.Head + ahead * 0.5f, game.Body)); Assert.False(game.Boards.Hides(game.Body.Head - ahead * 5, game.Body)); Assert.False(game.Boards.Hides(pack.Position + ahead * 4 + N.Vector3.Transform(N.Vector3.UnitX, pack.Rotation) * 4, game.Body));
        LookAt(Middle(pack, e => e.Slot.Equals(Find(ItemId.Wood)))); Tap(on => keys.ClickLeft = on); LookAt(Middle(pack, e => e.Slot.Equals(Find(ItemId.Stone)))); Tap(on => keys.ClickRight = on); Run(0.2f); Assert.Contains("X knocks", card.Two); Tap(on => keys.Pack = on); pitch = 0; Run(0.3f); Tap(on => keys.Clap = on);
        Until(() => card.Lesson == Lesson.Supplies && !card.Done, 5, "the axe"); Assert.Equal(4, card.NeedCount); Stash(); Give(ItemId.Wood, 5); Give(ItemId.Stone, 1); Give(ItemId.PalmFiber, 9); Until(() => card.One.StartsWith("Rope"), 2, "the hint about rope");
        Play.Do(ClientCommand.Craft(1, 3)); Until(() => card.Lesson == Lesson.Hammer && !card.Done, 12, "three ropes"); Play.Do(ClientCommand.Craft(4, 1)); Until(() => card.Lesson == Lesson.Raft && !card.Done, 9, "the hammer"); Assert.Equal(4, InventoryOps.Count(Play.Inv, ItemId.Wood)); Arm(ItemId.BuildersHammer);

        var shore = game.Body.Head; while (WorldGen.Depth(shore.X, shore.Z) < 0.25f) shore.Z -= 0.5f; shore.Y = WorldGen.Height(shore.X, shore.Z) + 0.7f; Play.Do(ClientCommand.DebugTeleport(shore)); game.Rig.MoveHead(shore.ToUnity()); Run(0.6f); bool green = false; // the swell lifts and drops the view, so aim until it fits
        for (int i = 0; i < 30 && World.Rafts.Count == 0; i++) { LookAt(new N.Vector3(shore.X, 0, shore.Z - 2.6f)); if (!card.One.StartsWith("Green")) continue; green = true; Tap(on => keys.TriggerRight = on); Run(0.2f); }
        Assert.True(green, "The ghost only said " + game.Hands.Ghost.Verdict); Until(() => World.Rafts.Count == 1 && card.One.StartsWith("There"), 4, "the raft, refused: " + string.Join(", ", refused) + ", card: " + card.One); game.Rig.MoveHead((World.Rafts.Values.First().Position + new N.Vector3(0, 0.75f, 0)).ToUnity()); Until(() => card.Lesson == Lesson.Invite, 5, "standing on it"); Assert.Equal("Your own network can join then.", card.Two);
        var kept = new PlayerSettings(); PlayerSettings.Read(File.ReadAllText(Path.Combine(Path.GetTempPath(), "chum-test-player.txt")), kept); Assert.Equal(0x7F, kept.Steps & 0xFF); Assert.True(kept.StepsOn);
    }

    [Fact]
    public void The_hint_card_keeps_out_of_the_way()
    {
        var left = new N.Vector3(-0.20f, -0.20f, 0.30f); var watch = N.Quaternion.Identity; var head = N.Quaternion.Identity;
        pad.Do = f => { f.HeadTracked = true; f.Head = new N.Vector3(0, 1.2f, 0); f.HeadRotation = head; for (int i = 0; i < 2; i++) { f.Hands[i].Tracked = true; f.Hands[i].Position = f.Head + (i == 0 ? left : new N.Vector3(0.28f, -0.5f, 0.22f)); f.Hands[i].Rotation = i == 0 ? watch : N.Quaternion.Identity; } };
        Begin(true); var card = game.Boards[BoardId.Card]; Assert.True(card.Open && Play.Cards.Lesson && Play.Cards.Step.Call); Run(0.8f);
        float Off() => MathF.Acos(N.Vector3.Dot(N.Vector3.Normalize(card.Position - game.Body.Head), game.Body.Forward)) * 180 / MathF.PI; float Ground() => card.Position.Y - card.List.Height / 2 - WorldGen.Height(card.Position.X, card.Position.Z);

        // A hand at the edge of the view does not take it there; one that is held up and looked at does.
        output.WriteLine($"hand at the side: {Off():0} degrees from where you look"); Assert.InRange(Off(), 8, 24); left = new N.Vector3(-0.02f, -0.17f, 0.42f); Run(0.8f); Assert.InRange(N.Vector3.Distance(card.Position, game.Body.Palm[0]), 0.05f, 0.27f); left = new N.Vector3(-0.28f, -0.5f, 0.22f); Run(0.8f);

        // Whoever looks at their feet does not push it into the sand.
        head = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitX, 1.25f); Run(0.8f); output.WriteLine($"looking down: {Ground():0.00} m over the sand"); Assert.InRange(Ground(), 0.03f, 0.6f); head = N.Quaternion.Identity; Run(0.5f);

        // Before the camp screen it is gone, and it is back for whoever turns away.
        Assert.True(CampBoard.Find(out var board, out var facing)); var stand = board - N.Vector3.Transform(N.Vector3.UnitZ, facing) * 1.8f; stand.Y = WorldGen.Height(stand.X, stand.Z) + 0.7f; Play.Do(ClientCommand.DebugTeleport(stand)); game.Rig.MoveHead(stand.ToUnity()); Run(0.5f);
        float Toward() => MathF.Atan2(board.X - game.Body.Head.X, board.Z - game.Body.Head.Z) - game.Body.Heading; void Turn(float by) { head = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, by) * head; Run(0.6f); }
        Play.Settings.Steps = 0; Run(0.3f); Turn(Toward()); Assert.True(N.Vector3.Distance(game.Body.Head, board) < 3, "not there"); Assert.True(Play.Cards.Lesson && !card.Open, "The hint hangs before the camp screen."); Turn(MathF.PI); Assert.True(card.Open == Play.Cards.Step.Call, "It should be back.");
    }

    [Fact]
    public void A_raft_is_built_with_the_ghost_and_carries_its_builder()
    {
        Begin(false); Give(ItemId.BuildersHammer, 1); Give(ItemId.Wood, 30); Give(ItemId.Rope, 10); Give(ItemId.PalmFiber, 10); Arm(ItemId.BuildersHammer);
        var shore = game.Body.Head; while (WorldGen.Depth(shore.X, shore.Z) < 0.25f) shore.Z -= 0.5f; shore.Y = WorldGen.Height(shore.X, shore.Z) + 0.7f; Play.Do(ClientCommand.DebugTeleport(shore)); game.Rig.MoveHead(shore.ToUnity()); Run(0.6f);
        LookAt(new N.Vector3(shore.X, 0, shore.Z - 2.6f)); Run(0.4f); var ghost = game.Hands.Ghost; Assert.True(ghost.Show, "No ghost over the water."); Assert.True(ghost.Good, "The ghost says " + ghost.Verdict); Assert.True(game.Boards[BoardId.Wheel].Open);
        Tap(on => keys.TriggerRight = on); Until(() => World.Rafts.Count == 1, 3, "the raft"); var raft = World.Rafts.Values.First(); Assert.InRange(N.Vector3.Distance(raft.Position, ghost.Position), 0, 0.8f);

        game.Rig.MoveHead((raft.Position + new N.Vector3(0, 0.75f, 0)).ToUnity()); Run(1); raft = World.Rafts[raft.Id]; Assert.Equal(raft.Id, game.Body.Raft); var local = raft.ToLocal(game.Body.Head); Assert.InRange(local.Y, 0.5f, 0.75f); Assert.False(game.Swim.Wet);
        var before = raft.Position; Run(3); raft = World.Rafts[raft.Id]; output.WriteLine("Drifted " + N.Vector3.Distance(before, raft.Position).ToString("0.00") + " m"); Assert.InRange(N.Vector3.Distance(raft.ToLocal(game.Body.Head), local), 0, 0.12f); Assert.Equal(raft.Id, Me.Pose.FrameRaft);
    }

    static object Island(object from, int steps)
    {
        if (from is ServerWorld) return from; if (from == null || steps == 0) return null; const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        foreach (var f in from.GetType().GetFields(any)) if (f.FieldType.IsClass && f.FieldType.Namespace != null && f.FieldType.Namespace.StartsWith("Chum")) { var found = Island(f.GetValue(from), steps - 1); if (found != null) return found; }
        return null;
    }
    void Storm()
    {
        var world = (ServerWorld)Island(Play.Session, 4); Assert.NotNull(world); foreach (var (name, value) in new (string, object)[] { ("stormPeak", 1f), ("stormEnds", 1e9), ("nextWeather", 1e9) }) typeof(ServerWorld).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(world, value);
        world.State.Storm01 = 1; Until(() => World.Storm01 > 0.95f, 4, "the storm");
    }

    /// <summary>Nobody slides off a rocking deck just because their hands are busy, in the worst sea there is.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void In_a_storm_the_deck_carries_whoever_stands_on_it(bool headset)
    {
        Begin(headset); if (headset) pad.Do = f => { f.HeadTracked = true; f.Head = new N.Vector3(0, 1.2f, 0); f.HeadRotation = N.Quaternion.Identity; for (int i = 0; i < 2; i++) f.Hands[i] = new HandInput { Tracked = true, Position = f.Head + new N.Vector3(i == 0 ? -0.24f : 0.24f, -0.3f, 0.4f), Rotation = N.Quaternion.Identity }; };
        Play.Do(ClientCommand.DebugGive(ItemId.BuildersHammer, 1)); Play.Do(ClientCommand.DebugGive(ItemId.Wood, 30)); Play.Do(ClientCommand.DebugGive(ItemId.Rope, 20)); Until(() => InventoryOps.Count(Play.Session.Inventory, ItemId.Rope) >= 20, 3, "rope");
        var sea = new N.Vector3(game.Body.Head.X, 0.4f, game.Body.Head.Z); while (WorldGen.Depth(sea.X, sea.Z) < 9) sea.Z -= 2; void Go(N.Vector3 to) { Play.Do(ClientCommand.DebugTeleport(to)); Run(0.25f); game.Rig.Teleport(to.ToUnity(), 0); Run(0.3f); }
        Go(sea); Stash(); Arm(ItemId.BuildersHammer); Go(sea); Play.Do(ClientCommand.PlaceCell(0, default, sea + new N.Vector3(1.3f, -sea.Y, 0), 0)); Until(() => World.Rafts.Count == 1, 3, "the raft: " + string.Join(", ", refused)); int id = World.Rafts.Keys.First();
        void Aboard(CellCoord c) => Go(World.Rafts[id].ToWorld(c.LocalCentre + new N.Vector3(0, 1, 0)));
        foreach (var c in new[] { new CellCoord(1, 0), new CellCoord(0, 1), new CellCoord(1, 1) }) { Aboard(default); Play.Do(ClientCommand.PlaceCell(id, c, default, 0)); Run(0.4f); } Assert.Equal(4, World.Rafts[id].Cells.Count);
        Aboard(default); Assert.Equal(id, game.Body.Raft); Storm(); Aboard(default); Run(1); var stood = World.Rafts[id].ToLocal(game.Body.Head); float most = 0, high = 0, low = 9, tilt = 0;
        for (int i = 0; i < 7 * 60; i++) { Frame(); var r = World.Rafts[id]; var now = r.ToLocal(game.Body.Head); most = MathF.Max(most, new N.Vector2(now.X - stood.X, now.Z - stood.Z).Length()); high = MathF.Max(high, now.Y); low = MathF.Min(low, now.Y); tilt = MathF.Max(tilt, MathF.Acos(N.Vector3.Transform(N.Vector3.UnitY, r.Rotation).Y) * 57.3f); if (i % 60 == 0) output.WriteLine($"{i / 60} s: at {now.X:0.00} {now.Y:0.00} {now.Z:0.00} on the deck, raft {game.Body.Raft}, wet {game.Swim.Wet}, deck {r.Position.Y:0.00} m up, sea {OceanWaves.Height(r.Position.X, r.Position.Z, Play.Session.RenderTime, World.Storm01):0.00}"); }
        output.WriteLine($"slid {most:0.00} m, head {low:0.00} to {high:0.00} m above the deck, deck tilted up to {tilt:0} degrees"); Assert.Equal(id, game.Body.Raft); Assert.InRange(most, 0, 0.35f);
    }

    Board Dark => (Board)typeof(GameLoop).GetField("dark", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(game);
    static string Words(Board b) => string.Join(" ", b.List.Elements.Where(e => !string.IsNullOrEmpty(e.Text)).Select(e => e.Text));

    /// <summary>A headset that shows nothing looks broken. Whenever it is dark for longer than a moment, a sign says why.</summary>
    [Fact]
    public void The_dark_says_what_it_is_waiting_for()
    {
        Begin(true, false); // looks at the sign while the ground is still missing
        Until(() => !Dark.Open && VisorView.Fade < 0.1f, 4, "light");

        var knock = new TaskCompletionSource<IClientSession>(); Rooms.Friends = knock.Task; game.Boards.Asked(new SessionRequest { Ask = SessionAsk.JoinCode, Text = "K7QWPD" });
        Run(1); Assert.Equal(1, VisorView.Fade); Assert.True(Dark.Open); Assert.Contains("Looking for your friends", Words(Dark)); Assert.Null(Play.Session);
        knock.SetException(new InvalidOperationException("Nobody hosts K7QWPD.")); Rooms.Friends = null;
        Until(() => Play.Live && !Dark.Open && VisorView.Fade < 0.1f, 8, "the way home"); Assert.Contains("Nobody hosts K7QWPD.", game.Boards.View.Notice);
    }

    [Fact]
    public void It_stays_dark_until_the_ground_stands_and_an_open_pack_shows_things_where_ItemFit_puts_them()
    {
        Begin(false, false); Give(ItemId.WoodenSpear, 1); Give(ItemId.Wood, 3); Arm(ItemId.WoodenSpear); Run(0.3f); Assert.InRange(game.Views.Holding(1).localScale.x, 0.99f, 1.01f);
        // Models have no meshes here, so every one of them counts as a box of ten centimetres.
        Tap(on => keys.Pack = on); Run(0.6f); Assert.InRange(game.Views.Holding(1).localScale.x, 0.5f, 0.6f);
        var pack = game.Boards[BoardId.Pack]; var face = game.GetComponentsInChildren<BoardSurface>(true).First(f => f.Board == pack).transform; var things = pack.List.Elements.Where(e => e.Kind == UiKind.Model).ToArray(); Assert.NotEmpty(things); var p = new N.Vector3(0.03f, -0.02f, 0.04f); var drawn = new List<N.Vector3>();
        for (int i = 0; i < face.childCount; i++) if (face.GetChild(i).gameObject.activeSelf) drawn.Add(face.InverseTransformPoint(face.GetChild(i).GetChild(0).TransformPoint(p.ToUnity())).ToNumerics());
        foreach (var e in things) { var want = N.Vector3.Transform(p, ItemFit.OnBoard(e, new N.Vector3(-0.05f), new N.Vector3(0.05f))); float off = drawn.Min(d => N.Vector3.Distance(d, want)); Assert.True(off < 0.0005f, e.Item + " belongs at " + want + " but the nearest thing is " + off + " m away, of " + string.Join(" ", drawn)); }
        Tap(on => keys.Pack = on); Run(0.8f); Assert.InRange(game.Views.Holding(1).localScale.x, 0.99f, 1.01f);
    }

    [Fact]
    public void Water_carries_you_a_leap_leaves_it_and_death_brings_you_home()
    {
        Begin(false); var deep = new N.Vector3(game.Body.Head.X, 0.4f, game.Body.Head.Z); while (WorldGen.Depth(deep.X, deep.Z) < 4) deep.Z -= 2; Play.Do(ClientCommand.DebugTeleport(deep)); game.Rig.MoveHead(deep.ToUnity()); Run(2.2f);
        Assert.True(game.Swim.Wet); float under = 0, high = -10; for (int i = 0; i < 90; i++) { Frame(); if (game.Swim.HeadUnder) under++; } Assert.True(under < 45, "An idle swimmer should mostly float, but was under for " + under + " of 90 frames."); Assert.True(Me.Hunt != HuntPhase.Safe, "The server thinks we are dry.");
        keys.Jump = true; Run(0.1f); keys.Jump = false; for (int i = 0; i < 50; i++) { Frame(); high = MathF.Max(high, game.Body.Head.Y - game.Swim.Surface); } output.WriteLine("Leapt " + high.ToString("0.00") + " m"); Assert.InRange(high, 0.6f, 2.5f);

        Play.Do(ClientCommand.GiveUp()); Until(() => Me.Life != LifeState.Alive, 3, "dying"); Until(() => Me.Life == LifeState.Alive, Tuning.DyingSeconds + Tuning.RespawnSeconds + 4, "the next life"); Run(1.8f);
        Assert.Equal(0, VisorView.Fade); Assert.False(game.Rig.Frozen); Assert.InRange(Height, 0.4f, 1.2f); Assert.True(N.Vector3.Distance(Me.Pose.Head, game.Body.Head) < 1.5f, "The server and the player disagree about where the player is."); Assert.True(Play.Cards.Showing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dying_in_the_sea_you_watch_your_body_torn_apart_from_just_under_the_water(bool headset)
    {
        if (headset) pad.Do = f => { f.HeadTracked = true; f.Head = new N.Vector3(0, 1.2f, 0); f.HeadRotation = N.Quaternion.Identity; for (int i = 0; i < 2; i++) { f.Hands[i].Tracked = true; f.Hands[i].Position = f.Head + new N.Vector3(i == 0 ? -0.28f : 0.28f, -0.5f, 0.22f); f.Hands[i].Rotation = N.Quaternion.Identity; } };
        Begin(headset); var deep = new N.Vector3(game.Body.Head.X, 0.4f, game.Body.Head.Z); while (WorldGen.Depth(deep.X, deep.Z) < 5) deep.Z -= 2; Play.Do(ClientCommand.DebugTeleport(deep)); game.Rig.MoveHead(deep.ToUnity()); Run(1.2f);
        var bites = new List<GameEvent>(); Play.Session.EventPlayed += e => { if ((e.Type == Chum.Core.EventType.CorpseBitten || e.Type == Chum.Core.EventType.CorpseHeld) && e.A == Me.Id) bites.Add(e); };
        Play.Do(ClientCommand.GiveUp()); Until(() => Me.Life != LifeState.Alive, 3, "dying"); Run(2.5f);

        var eye = game.Body.Head; var body = Me.Pose.Head - N.Vector3.UnitY * SimTuning.BodyBelowHead; var away = body - eye; float flat = MathF.Sqrt(away.X * away.X + away.Z * away.Z);
        float sea = OceanWaves.Height(eye.X, eye.Z, Play.Session.RenderTime, World.Storm01), off = MathF.Acos(N.Vector3.Dot(N.Vector3.Transform(N.Vector3.UnitZ, game.Body.HeadRotation), N.Vector3.Normalize(away))) * 180 / MathF.PI;
        output.WriteLine($"eye {sea - eye.Y:0.00} m under, {flat:0.0} m from the body, which is {off:0} degrees off the middle of the view, {sea - body.Y:0.00} m down; {bites.Count} bites so far");
        Assert.True(eye.Y < sea - 0.1f, "The view should be under the water.");
        Assert.InRange(flat, 1.2f, 3); Assert.True(off < 30, "The body should be in view.");
        Assert.True(bites.Count > 0, "Nothing bit the body.");

        Until(() => Me.Life == LifeState.Alive, Tuning.DyingSeconds + Tuning.RespawnSeconds + 4, "the next life"); Run(1.8f);
        Assert.Equal(0, VisorView.Fade); Assert.False(game.Rig.Frozen); Assert.InRange(Height, 0.3f, 1.2f); Assert.Equal(LimbFlags.None, Me.LostLimbs);
    }

    [Fact]
    public void A_game_that_does_not_answer_brings_you_home_with_a_reason()
    {
        Begin(false); var old = Play.Session; game.Desk.Ask(new SessionRequest { Ask = SessionAsk.JoinCode, Text = "192.168.1.9" }); Until(() => Play.Live && Play.Session != old, 5, "your own island"); Assert.Contains("192.168.1.9", game.Boards.View.Notice); Run(0.5f); Assert.True(Play.Alive);
    }
}
