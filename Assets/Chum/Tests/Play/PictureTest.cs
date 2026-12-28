using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Chum.Core;
using Chum.Game;
using Chum.Net;
using Chum.Presentation;
using Chum.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Num = System.Numerics;

namespace Chum.Tests
{
    /// <summary>
    /// Plays the real game with a pretended headset and photographs it, for an owner without a PC: Tools/cloud/pictures.py takes the pictures
    /// out of the log of a cloud build. Runs only where somebody asks for Play Mode tests, and needs a graphics device.
    /// </summary>
    public sealed class PictureTest
    {
        /// <summary>A headset at 1.2 m above the playroom's floor and two controllers, in tracking space.</summary>
        sealed class Puppet : IControls
        {
            public float Pitch, Yaw; public readonly Num.Vector3[] Palm = new Num.Vector3[2]; public readonly float[] Grip = new float[2];
            public Puppet() => Rest();
            public void Rest() { Palm[0] = new Num.Vector3(-0.24f, -0.30f, 0.40f); Palm[1] = new Num.Vector3(0.24f, -0.30f, 0.40f); Pitch = Yaw = 0; Grip[0] = Grip[1] = 0; }
            public bool Headset { get; set; } = true;
#pragma warning disable 67
            public event Action<Num.Vector3, Num.Quaternion> HeadMoved;
#pragma warning restore 67
            public void Read(ControlFrame f)
            {
                if (!Headset) { f.HeadTracked = false; f.Keys = default; f.Typed = ""; return; }
                var way = Num.Quaternion.CreateFromYawPitchRoll(Yaw, 0, 0); f.HeadTracked = true; f.Head = new Num.Vector3(0, 1.2f, 0); f.HeadRotation = Num.Quaternion.CreateFromYawPitchRoll(Yaw, Pitch, 0); f.Keys = default; f.Typed = "";
                for (int i = 0; i < 2; i++) f.Hands[i] = new HandInput { Tracked = true, Position = f.Head + Num.Vector3.Transform(Palm[i], way), Rotation = way, Grip = Grip[i] };
            }
            public void Vibrate(int hand, float strength) { }
            public void Close() { }
        }

        /// <summary>A solo island where the tester's commands work.</summary>
        sealed class TestDoor : IDoors
        {
            public bool OnlineReady => false;
            public IClientSession Solo(PlayerProfile me) => Sessions.Solo(me, new WorldConfig { Seed = 7, AllowDebug = true }, new HostOptions { Log = line => Debug.Log("[island] " + line) });
            public IClientSession HostLan(PlayerProfile me) => Solo(me);
            public Task<IClientSession> HostOnline(PlayerProfile me) => Task.FromResult(Solo(me));
            public Task<IClientSession> JoinOnline(PlayerProfile me, string code) => Task.FromResult(Solo(me));
            public IClientSession JoinLan(PlayerProfile me, string address, int port) => Solo(me);
            public bool Look(bool on, float dt, List<LanGame> into) => false;
        }

        const float Longest = 560; // seconds for everything; the build machine is slow and its minutes are counted
        Puppet hands; Photographer camera; float end; readonly List<string> missed = new List<string>();
        static GameLoop Game => Boot.Game; static Play Me => Boot.Game.Player; static WorldState World => Boot.Game.Player.World;
        bool Late => Time.realtimeSinceStartup > end;

        [SetUp] public void SetUp() { Boot.Folder = System.IO.Path.Combine(Application.temporaryCachePath, "chum-pictures"); System.IO.Directory.CreateDirectory(Boot.Folder); }
        [TearDown] public void TearDown() { Boot.Devices = null; Boot.Entrance = null; Boot.Tier = null; Boot.Folder = null; Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.ScriptOnly); }

        [UnityTest, Timeout(1200000)]
        public IEnumerator The_game_as_a_player_sees_it()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("No graphics device here, so no pictures.");
            LogAssert.ignoreFailingMessages = true; Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None); Application.targetFrameRate = 60; end = Time.realtimeSinceStartup + Longest;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = false; // otherwise the first picture of everything is cyan
#endif
            hands = new Puppet(); Boot.Devices = () => hands; Boot.Entrance = () => new TestDoor(); Boot.Tier = QualityTier.Quest; yield return SceneManager.LoadSceneAsync("Main");
            while (Boot.Trouble == null && (Boot.Game == null || !Boot.Game.Player.Alive) && !Late) yield return null;
            Assert.IsNull(Boot.Trouble); Assert.IsNotNull(Boot.Game, "The game did not start."); Assert.IsTrue(Me.Alive, "The game never put the player into the world.");
            camera = new GameObject("Photographer").AddComponent<Photographer>(); camera.Eye = Game.Rig.Eye;
            for (int i = 0; i < 20; i++) yield return null; camera.Want = "00_dark"; while (camera.Want != null) yield return null; // the sign that hangs in the dark while the island is made ready; pictures come slowly here, so count them and not the seconds
            yield return Ready();

            Weather(0); yield return Wait(4); yield return Photo("01_wake");
            yield return Beach(); yield return Boards(); yield return Raft(); yield return Death(); yield return Sea(); yield return Night(); yield return Leviathan(); yield return Desk(); yield return Eyes();

            Debug.Log("##CHUMFACT late: " + (Warmup.Done ? Warmup.Late.Count == 0 ? "every model was ready before play" : "first asked for during play: " + string.Join(", ", Warmup.Late) : "the warm-up never ended"));
            Debug.Log("##CHUMFACT all: " + camera.Taken + " pictures" + (missed.Count > 0 ? ", missed: " + string.Join("; ", missed) : ""));
            Assert.Greater(camera.Taken, 6, "Too few pictures: " + string.Join("; ", missed));
            // The build service skips the long part, making the game file, when a test fails. Handy when only the pictures are wanted.
            if (Environment.GetEnvironmentVariable("CHUM_ONLY_PICTURES") == "1") Assert.Fail("The pictures are done. This run was only for them, so it stops here.");
        }

        // ------------------------------------------------------------------ the scenes

        IEnumerator Beach()
        {
            Me.Settings.StepsOn = false; Me.Cards.Clear(); Hour(9); var at = Ground(6, -84, 0.9f); yield return Put(at, 1.9f); yield return Photo("02_beach");
            hands.Pitch = 0.75f; yield return Wait(0.5f); yield return Photo("03_hands"); hands.Rest(); yield return Wait(0.3f);
            var head = Game.Body.Head; var ahead = Num.Vector3.Transform(Num.Vector3.UnitZ, Num.Quaternion.CreateFromYawPitchRoll(Game.Body.Heading, 0, 0));
            hands.Palm[0] = new Num.Vector3(-0.30f, -0.45f, 0.26f); hands.Palm[1] = new Num.Vector3(0.30f, -0.45f, 0.26f); yield return Wait(0.5f); // knuckles in the sand, as an ape sits
            yield return Photo("04_ape", head + ahead * 1.7f + new Num.Vector3(0.5f, 0.15f, 0), head + new Num.Vector3(0, -0.2f, 0), 50);
            // The first steps are for whoever stands at the screen, not for a picture of the ape from in front, where their card would be mirrored.
            hands.Rest(); Me.Settings.StepsOn = true; yield return Screen(6.5f, "02_camp_screen_from_afar"); yield return Screen(1.7f, "02_camp_screen"); Me.Settings.StepsOn = false;
            yield return Photo("05_island", new Num.Vector3(38, 4, -150), new Num.Vector3(0, 9, 0), 60);
        }

        /// <summary>The screen at camp, head on, from this far away.</summary>
        IEnumerator Screen(float far, string name)
        {
            if (!CampBoard.Find(out var at, out var facing)) { missed.Add(name + ": there is no screen"); yield break; }
            var along = Num.Vector3.Transform(Num.Vector3.UnitZ, facing); along = Num.Vector3.Normalize(new Num.Vector3(along.X, 0, along.Z)); var stand = at - along * far;
            yield return Put(Ground(stand.X, stand.Z, 0.95f), MathF.Atan2(along.X, along.Z)); hands.Pitch = -MathF.Atan2(at.Y - Game.Body.Head.Y, far); yield return Wait(0.6f); yield return Photo(name, null, null, far < 3 ? 80 : 60); hands.Rest();
        }

        /// <summary>What a player without a headset has on the screen: the keys, and the crosshair once the mouse is taken.</summary>
        IEnumerator Desk()
        {
            if (!Me.Alive) yield return Alive(); Weather(0); Hour(9.6f); hands.Rest(); yield return Put(Ground(-4.5f, -92, Tuning.EyeToFeet), 0.42f); yield return Hold(ItemId.StoneAxe); Game.Boards.CloseAll();
            // From here on without the headset: the arms, the words and the way of walking are those of a player with a mouse. The first steps begin again.
            hands.Headset = false; Game.Rig.Walker.enabled = false; Me.Settings.Steps = 0; Me.Settings.StepsOn = true; if (typeof(GameLoop).GetField("desktop", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(Game) is DesktopBody body) { body.Yaw = 0.42f; body.Pitch = -0.05f; }
            var metrics = Resources.Load<TextAsset>("Chum/Textures/Ui/ui_metrics"); var paper = Resources.Load<Material>("Chum/Materials/Ui"); if (metrics == null || paper == null) { missed.Add("the desk: no lettering"); yield break; }
            var keyboard = new DesktopControls(); var help = DesktopHelp.Create(Game.transform, Game.Rig.Eye, new UiFontAtlas(metrics.bytes), paper, keyboard, new PlayerSettings(), null);
            yield return Wait(1.2f); yield return Photo("20_pc_keys", null, null, 74); keyboard.Take(); yield return Wait(0.3f); yield return Photo("21_pc_playing", null, null, 74); keyboard.Close(); UnityEngine.Object.Destroy(help.gameObject);
            Me.Settings.StepsOn = false; hands.Headset = true; Game.Rig.Walker.enabled = true;
        }

        IEnumerator Boards()
        {
            foreach (var (id, count) in new[] { (ItemId.Wood, 12), (ItemId.Stone, 7), (ItemId.Rope, 5), (ItemId.Coconut, 3), (ItemId.RawMeat, 4), (ItemId.RipjawTooth, 6), (ItemId.StoneAxe, 1), (ItemId.BoneKnife, 1), (ItemId.WoodenSpear, 2), (ItemId.IronHarpoon, 1), (ItemId.Bandage, 2), (ItemId.Blubber, 2), (ItemId.GlowGland, 1) }) Me.Do(ClientCommand.DebugGive(id, count));
            yield return Put(Ground(-1, -82, 0.9f), 0.6f); hands.Pitch = 0.2f; yield return Wait(0.3f);
            Game.Boards.Show(BoardId.Pack, Game.Body); yield return Wait(1.2f); yield return Photo("06_pack");
            Game.Boards.Show(BoardId.Craft, Game.Body); yield return Wait(1.2f); yield return Photo("07_craft"); Game.Boards.CloseAll(); hands.Rest();
        }

        int raft;
        IEnumerator Raft()
        {
            var sea = Deep(14, 9); Hour(18.45f); yield return Hold(ItemId.BuildersHammer); yield return Put(sea, 0);
            yield return Stock(ItemId.Wood, 12); yield return Stock(ItemId.Rope, 6); Me.Do(ClientCommand.PlaceCell(0, default, sea + new Num.Vector3(1.3f, -sea.Y, 0), 0)); yield return Wait(0.8f);
            foreach (var kv in World.Rafts) if (SimMath.FlatDistance(kv.Value.Position, sea) < 8) raft = kv.Key;
            if (raft == 0) { missed.Add("raft: the first float was refused"); yield break; }
            for (int z = 0; z < 3; z++) for (int x = 0; x < 3; x++)
            {
                if (x == 0 && z == 0) continue;
                yield return Aboard(x > 0 ? new CellCoord(x - 1, z) : new CellCoord(0, z - 1)); yield return Stock(ItemId.Wood, 12); yield return Stock(ItemId.Rope, 6); Me.Do(ClientCommand.PlaceCell(raft, new CellCoord(x, z), default, 0)); yield return Wait(0.3f);
            }
            yield return Aboard(new CellCoord(1, 1));
            foreach (var (kind, x, z) in new[] { (StructureKind.Mast, 1, 2), (StructureKind.LanternPost, 2, 0), (StructureKind.StashChest, 0, 2) })
            { foreach (var n in StructureTable.Get(kind).Cost) yield return Stock(n.Id, n.Count); yield return Hold(ItemId.BuildersHammer); Me.Do(ClientCommand.PlaceStructure(kind, raft, new CellCoord(x, z).LocalCentre, Num.Quaternion.Identity)); yield return Wait(0.4f); }
            foreach (var s in World.Structures.Values.ToArray()) if (s.RaftId == raft && s.Kind == StructureKind.Mast) Me.Do(ClientCommand.Interact(s.Id, SailAction, 1));
            yield return Wait(2); yield return Photo("08_on_the_raft");
            var r = World.Rafts[raft]; var middle = r.ToWorld(new CellCoord(1, 1).LocalCentre); yield return Photo("09_raft_dusk", middle + new Num.Vector3(6.5f, 1.3f, -5.5f), middle + new Num.Vector3(0, 1.3f, 0), 58);
        }

        IEnumerator Sea()
        {
            Hour(11.2f); var at = Deep(-30, 12) + new Num.Vector3(0, -4, 0); yield return Put(at, 0); hands.Pitch = -0.35f; yield return Wait(0.5f); yield return Photo("10_underwater"); hands.Rest();
            foreach (var (kind, name, near) in new[] { (MonsterKind.Ripjaw, "11_ripjaw", 4.5f), (MonsterKind.Hookmaw, "12_hookmaw", 9f) })
            {
                bool deep = kind != MonsterKind.Ripjaw; var place = Deep(deep ? 60 : -30, deep ? 24 : 12); if (!Me.Alive) yield return Alive();
                // Watched from dry land: the animal swims, the player stays out of it.
                yield return Put(Ground(2, -78, 0.9f), 3.1f); Me.Do(ClientCommand.DebugSpawn(kind, place + new Num.Vector3(0, -5, 0))); yield return Wait(1.2f);
                var beast = World.Monsters.Values.Where(m => m.Kind == kind).OrderBy(m => Num.Vector3.Distance(m.Position, place)).FirstOrDefault(); if (beast == null) { missed.Add(name + ": it did not come"); continue; }
                var front = Num.Vector3.Transform(Num.Vector3.Normalize(new Num.Vector3(0.75f, 0.12f, 1)), beast.Rotation) * near; yield return Photo(name, beast.Position + front, beast.Position, 62);
            }
        }

        IEnumerator Death()
        {
            Hour(14.5f); if (!Me.Alive) yield return Alive(); var at = Deep(-60, 7) + new Num.Vector3(0, -1.5f, 0); yield return Put(at, 0.4f);
            for (int i = 0; i < 3; i++) Me.Do(ClientCommand.DebugSpawn(MonsterKind.Ripjaw, at + new Num.Vector3(9 - 8 * i, -1, 10)));
            for (float t = 0; Me.Alive && t < 45 && !Late; t += Time.deltaTime) { if (Me.Me.GrabbedBy != 0) break; at = Game.Body.Head; yield return null; }
            if (Me.Me.GrabbedBy != 0) yield return Photo("14_caught");
            for (float t = 0; Me.Alive && t < 30 && !Late; t += Time.deltaTime) { at = Game.Body.Head; yield return null; }
            if (Me.Alive) { missed.Add("death: nothing ate the player"); yield break; }
            // First as the one who dies, who has only five seconds of it, then as the others see it. By now the view has sunk in beside the body.
            yield return Wait(2.2f); yield return Photo("15_eaten"); var others = at + new Num.Vector3(2.4f, 0, 2.0f); others.Y = Surface(others) - 0.7f; yield return Photo("16_eaten_seen_by_others", others, at, 64);
            // And with the eye right at the waterline, where water and sky are drawn by different rules.
            others.Y = Surface(others); yield return Photo("16_eaten_at_the_waterline", others, at, 64); yield return Alive();
            // Twice more, now that every shader has been used once and nothing stutters: torn at the waist, and down the middle.
            yield return Torn("15_waist", false); yield return Torn("16_middle", true);
        }

        IEnumerator Torn(string name, bool lengthwise)
        {
            if (!Me.Alive) yield return Alive(); var at = Deep(-60, 7) + new Num.Vector3(0, -1.2f, 0); yield return Put(at, 0.4f);
            for (int i = 0; i < 3; i++) Me.Do(ClientCommand.DebugSpawn(MonsterKind.Ripjaw, at + new Num.Vector3(9 - 8 * i, -1, 10)));
            for (float t = 0; Me.Alive && t < 60 && !Late; t += Time.deltaTime) yield return null;
            if (Me.Alive || !Rip(lengthwise)) { missed.Add(name + ": " + (Me.Alive ? "nothing ate the player" : "the body could not be reached")); yield break; }
            yield return Wait(0.35f); yield return Photo(name + "_1_just_died");
            for (float t = 0; (Me.Me.LostLimbs & LimbFlags.Halved) == 0 && t < 3.5f; t += Time.deltaTime) yield return null;
            yield return Wait(0.45f); yield return Photo(name + "_2_pulled"); yield return Wait(0.75f); yield return Photo(name + "_3_torn");
            var middle = Me.Me.Pose.Head - Num.Vector3.UnitY * SimTuning.BodyBelowHead; var eye = Game.Rig.Eye.transform.position.ToNumerics(); var way = Num.Vector3.Normalize(middle - eye); yield return Photo(name + "_4_from_in_front", middle + way * 1.9f + new Num.Vector3(0, 0.25f, 0), middle, 70);
            yield return Wait(0.5f); yield return Photo(name + "_5_apart"); yield return Alive();
        }

        // Which way a body goes is a throw of the dice. For a picture it has to be this one.
        static bool Rip(bool lengthwise)
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; var world = Find(Me.Session, 4) as ServerWorld; var all = typeof(ServerWorld).GetField("players", inside)?.GetValue(world) as Array; var body = all?.GetValue(Me.Me.Id); if (body == null) return false;
            void Set(string field, object value) => body.GetType().GetField(field, inside)?.SetValue(body, value);
            double now = world.State.Time; Set("First", null); Set("Second", null); Set("Lengthwise", lengthwise); Set("HalveAt", now + 0.9); Set("RipBy", now + 1.8); return true;
        }

        IEnumerator Leviathan()
        {
            // A raft of four squares over deep water, as in Tools/dotnet/Core.Tests/LeviathanTests.cs. A swimmer would be gone before it arrives.
            Weather(0); Hour(17.3f); if (!Me.Alive) yield return Alive(); var sea = Deep(60, 34); yield return Hold(ItemId.BuildersHammer); yield return Put(sea, 0); int first = raft; raft = 0;
            yield return Stock(ItemId.Wood, 12); yield return Stock(ItemId.Rope, 6); Me.Do(ClientCommand.PlaceCell(0, default, sea + new Num.Vector3(1.3f, -sea.Y, 0), 0)); yield return Wait(0.8f);
            foreach (var kv in World.Rafts) if (kv.Key != first && SimMath.FlatDistance(kv.Value.Position, sea) < 8) raft = kv.Key;
            if (raft == 0) { missed.Add("13_leviathan: no raft to wait on"); yield break; }
            foreach (var c in new[] { new CellCoord(1, 0), new CellCoord(0, 1), new CellCoord(1, 1) }) { yield return Aboard(default); yield return Stock(ItemId.Wood, 12); yield return Stock(ItemId.Rope, 6); Me.Do(ClientCommand.PlaceCell(raft, c, default, 0)); yield return Wait(0.3f); }
            yield return Aboard(default); Me.Do(ClientCommand.DebugSpawn(MonsterKind.Leviathan, Game.Body.Head)); bool shown = false, struck = false;
            for (float t = 0; t < 60 && Me.Alive && !struck && !Late; t += Time.deltaTime)
            {
                foreach (var m in World.Monsters.Values)
                {
                    if (m.Kind != MonsterKind.Leviathan) continue; var head = Game.Body.Head; var way = m.Position - head; way.Y = 0; float far = way.Length(); way = Num.Vector3.Normalize(way); var side = new Num.Vector3(way.Z, 0, -way.X);
                    if (!shown && far < 34 && m.Position.Y > -2) { shown = true; yield return Photo("13_leviathan", head - way * 3.5f + side * 1.2f + new Num.Vector3(0, 1.3f, 0), m.Position + new Num.Vector3(0, 1, 0), 74); break; }
                    if (shown && (m.Action == MonsterAction.Coil || m.Action == MonsterAction.RamRaft) && far < 14) { struck = true; yield return Photo("14_leviathan_strikes", head + side * 17 + new Num.Vector3(0, 6, 0), (head + m.Position) * 0.5f, 70); break; }
                }
                yield return null;
            }
            if (!shown) missed.Add("13_leviathan: it never showed its back"); else if (!struck) missed.Add("14_leviathan_strikes: it did not strike"); yield return Alive();
        }

        IEnumerator Night()
        {
            if (!Me.Alive) yield return Alive(); Hour(0.6f); yield return Put(Ground(1, -84, 0.9f), -0.75f); yield return Wait(1); yield return Photo("17_camp_at_night");
            if (raft == 0 || !World.Rafts.ContainsKey(raft)) yield break;
            if (!Weather(1)) { missed.Add("storm: the weather could not be reached"); yield break; }
            yield return Aboard(new CellCoord(1, 0)); yield return Wait(3); yield return Photo("18_storm_on_the_raft"); var middle = World.Rafts[raft].ToWorld(new CellCoord(1, 1).LocalCentre); yield return Photo("19_storm", middle + new Num.Vector3(7, 2.2f, -5), middle + new Num.Vector3(0, 1.6f, 0), 62);
        }

        // ------------------------------------------------------------------ helpers

        const int SailAction = 3; // ServerWorld.Interact
        static void Hour(float h) => Me.Do(ClientCommand.DebugHour(h));
        static float Surface(Num.Vector3 at) => OceanWaves.Height(at.X, at.Z, Me.Session.RenderTime, World.Storm01);
        static Num.Vector3 Ground(float x, float z, float up) => new Num.Vector3(x, WorldGen.Height(x, z) + up, z);
        static Num.Vector3 Deep(float x, float depth) { for (float z = -80; z > -600; z -= 2) if (WorldGen.Depth(x, z) >= depth) return new Num.Vector3(x, 0.4f, z); return new Num.Vector3(x, 0.4f, -300); }
        IEnumerator Wait(float seconds) { for (float t = 0; t < seconds && !Late; t += Time.deltaTime) yield return null; }
        IEnumerator Ready() { var world = UnityEngine.Object.FindFirstObjectByType<WorldView>(); while (world != null && !world.Ready && !Late) yield return null; }
        IEnumerator Alive() { for (float t = 0; !Me.Alive && t < 25 && !Late; t += Time.deltaTime) yield return null; yield return Wait(1.5f); Me.Cards.Clear(); }
        IEnumerator Put(Num.Vector3 head, float heading) { Me.Do(ClientCommand.DebugTeleport(head)); yield return Wait(0.25f); Game.Rig.Teleport(head.ToUnity(), heading); yield return Wait(0.5f); yield return Ready(); }
        IEnumerator Aboard(CellCoord cell)
        {
            if (!World.Rafts.TryGetValue(raft, out var r)) yield break; var above = cell.LocalCentre + new Num.Vector3(0, 1, 0); yield return Put(r.ToWorld(above), 0.5f);
            // On this machine a frame can last so long that a storm has carried the deck away or above the head by now. So once more, to where it is.
            for (int i = 0; i < 6 && Game.Body.Raft != raft && World.Rafts.TryGetValue(raft, out r); i++) { Game.Rig.Teleport(r.ToWorld(above).ToUnity(), 0.5f); yield return Wait(0.2f); }
        }

        IEnumerator Stock(ItemId id, int count) { if (InventoryOps.Count(Me.Inv, id) < count) { Me.Do(ClientCommand.DebugGive(id, count)); yield return Wait(0.2f); } }

        IEnumerator Hold(ItemId id)
        {
            var inv = Me.Inv; if (inv.Hands[1].Id == id && !inv.Hands[1].IsEmpty) yield break;
            yield return Stock(id, 1); inv = Me.Inv; if (inv.Hands[1].Id == id && !inv.Hands[1].IsEmpty) yield break;
            for (int i = 0; i < inv.Pack.Length; i++) if (!inv.Pack[i].IsEmpty && inv.Pack[i].Id == id) { Me.Do(ClientCommand.Move(SlotRef.OfPack(i), SlotRef.OfHand(Hand.Right))); break; }
            yield return Wait(0.3f);
        }

        IEnumerator Photo(string name, Num.Vector3? at = null, Num.Vector3? to = null, float view = 80)
        {
            if (Late) { missed.Add(name + ": no time left"); yield break; }
            if (name != "01_wake") Me.Cards.Clear(); // hints are for players, not for pictures
            camera.Free = at.HasValue; camera.View = view; if (at.HasValue) { camera.At = at.Value.ToUnity(); camera.To = to.Value.ToUnity(); }
            var glass = UnityEngine.Object.FindFirstObjectByType<VisorView>(); if (glass != null) glass.enabled = !at.HasValue; // whoever looks from outside has no blood on their lens
            yield return null; yield return null; yield return Ready(); camera.Want = name; while (camera.Want != null) yield return null; camera.Free = false; camera.View = 80; if (glass != null) glass.enabled = true;
        }

        // Last, because a pretended headset that falls over takes the whole test with it.
        IEnumerator Eyes()
        {
            if (Environment.GetEnvironmentVariable("CHUM_BOTH_EYES") != "1") yield break; // slow, and only of interest after a change to what is drawn straight onto the screen
            if (Late) { missed.Add("both eyes: no time left"); yield break; }
            if (!Me.Alive) yield return Alive(); Weather(0); Hour(9); hands.Rest(); yield return Put(Ground(6, -84, 0.9f), 1.9f); yield return Stock(ItemId.StoneAxe, 1); yield return Hold(ItemId.StoneAxe);
            Game.Boards.CloseAll(); Me.Cards.Clear(); hands.Pitch = 0.25f; yield return Wait(1);
            using (var eyes = new BothEyes(Game.Rig.Eye))
            {
                yield return eyes.Photo("20_both_eyes_beach");
                var visor = typeof(GameLoop).GetField("visor", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(Game) as VisorView; if (visor == null) missed.Add("the visor was not found"); else { visor.Blood(1); yield return Wait(0.3f); }
                Game.Boards.Show(BoardId.Pack, Game.Body); yield return Wait(0.8f); yield return eyes.Photo("21_both_eyes_pack_and_blood"); Game.Boards.CloseAll();
                yield return Put(Deep(-30, 12) + new Num.Vector3(0, -3, 0), 0); hands.Pitch = -0.3f; yield return Wait(0.5f); yield return eyes.Photo("22_both_eyes_underwater");
                yield return Put(Deep(-30, 12) + new Num.Vector3(0, 0.5f, 0), 0); hands.Pitch = 0; yield return eyes.Photo("23_both_eyes_waves"); if (eyes.Trouble != null) missed.Add("both eyes: " + eyes.Trouble);
            }
        }

        // There is no command for the weather, so this goes to the island's own copy of it.
        static bool Weather(float storm)
        {
            var world = Find(Me.Session, 4) as ServerWorld; if (world == null) return false;
            foreach (var (name, value) in new (string, object)[] { ("stormPeak", storm), ("stormEnds", storm > 0 ? 1e9 : 0), ("nextWeather", 1e9) }) { var f = typeof(ServerWorld).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic); if (f == null) return false; f.SetValue(world, value); }
            world.State.Storm01 = World.Storm01 = storm; return true;
        }

        static object Find(object from, int steps)
        {
            if (from is ServerWorld) return from; if (from == null || steps == 0) return null;
            foreach (var f in from.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (f.FieldType.IsClass && f.FieldType.Namespace != null && f.FieldType.Namespace.StartsWith("Chum")) { var found = Find(f.GetValue(from), steps - 1); if (found != null) return found; }
            return null;
        }
    }
}
