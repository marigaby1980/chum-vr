using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace ShotDump
{
    /// <summary>The pictures the project is judged by. Each one is a plausible moment of play, set up as plain world state.</summary>
    static class Shots
    {
        public static readonly Dictionary<string, Action<Stage>> All = new Dictionary<string, Action<Stage>>
        {
            ["beach_day"] = BeachDay, ["raft_dusk"] = RaftDusk, ["hunted"] = Hunted, ["underwater"] = Underwater, ["gore_death"] = GoreDeath,
            ["hunt"] = Hunt, ["butcher"] = Butcher, ["pack_open"] = PackOpen, ["crafting"] = Crafting, ["storm_night"] = StormNight,
        };

        /// <summary>For looking round while building: the camera and the weather come from the command line.</summary>
        public static readonly Dictionary<string, Action<Stage>> Extra = new Dictionary<string, Action<Stage>> { ["free"] = Free, ["turn"] = Turn, ["beside"] = Beside, ["party"] = Party, ["dying"] = Dying, ["icon"] = Icon,
#if UI
            ["camp_board"] = CampBoard, ["first_steps"] = FirstSteps, ["wrist_step"] = WristStep, ["dark"] = Dark, ["desk"] = Desk,
#endif
        };

        /// <summary>The picture behind the app's icon (Tools/art/icon.py): a ripjaw coming out of the sea, seen from the side.</summary>
        static void Icon(Stage s)
        {
            s.World.Hour = s.Get("hour", 17.6f); s.World.WindSpeed = 3; s.World.WindHeading = 0.4f; s.World.Storm01 = 0;
            var from = new Vector3(60, 0, -380);
            // It heads across the picture (turn to the right) and a little towards the camera, climbing.
            var along = Vector3.Normalize(new Vector3(s.Get("turn", 1), s.Get("rise", 0.75f), -s.Get("toward", 0.25f)));
            var m = s.Monster(MonsterKind.Ripjaw, from + new Vector3(0, s.Get("up", -0.35f), 0), Swim(along, s.Get("lean", 0.12f)), s.Get("big", 1.35f), MonsterAction.Breach);
            void Aim()
            {
                // The camera goes by the head, wherever the animation has put it: far ahead of it, so high above the sea, looking a little past it.
                var head = s.PartOf(m, MonsterPart.Head);
                s.Camera(new Vector3(head.X + s.Get("side", 0), s.Get("eye", 0.55f), head.Z - s.Get("far", 2.3f)), head + new Vector3(s.Get("lookx", 0), s.Get("look", 0), 0), s.Get("fov", 42));
            }
            Aim();
            s.Run(1.6f, t => { m.ActionStart = s.Now - s.Get("gape", 0.45f); m.Velocity = Vector3.UnitY * 0.4f; if (s.Get("blood", 0) > 0 && (int)((t + 5) * 60) % 30 == 0) s.Happens(EventType.PlayerBitten, 1, m.Id, 0, 20, s.PartOf(m, MonsterPart.Jaw), new Vector3(0.6f, 1, -0.2f), 4); });
            Aim();
        }

        static void Free(Stage s)
        {
            s.World.Hour = s.Get("hour", 9); s.World.WindSpeed = s.Get("wind", 5); s.World.WindHeading = 0.4f; s.World.Storm01 = s.Get("storm", 0); s.Now = s.Get("time", 100);
            if (s.Get("lamp", 0) > 0)            // a raft with a burning lantern post, tilted by a wave
            {
                var r = s.Raft(new Vector3(60, 0.1f, -380), 0.5f, CellKind.LogFloat, (0, 0), (1, 0), (0, 1), (1, 1)); r.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, s.Get("tilt", 0.16f)) * r.Rotation;
                s.Build(StructureKind.LanternPost, r, new Vector3(0.4f, 0, 0.4f), s.Get("turn", 0.3f), true); s.Run(1); float a = s.Get("yaw", 0); s.Camera(r.Position + new Vector3(MathF.Sin(a) * 3.4f, 1.7f, MathF.Cos(a) * 3.4f), r.Position + Vector3.UnitY * 1.0f, 60); return;
            }
            if (s.Get("dip", -9) > -9)           // the eye this far under the surface, wherever the waves have it: for the moment between water and air
            {
                var at = new Vector3(s.Get("x", 60), 0, s.Get("z", -380)); at.Y = OceanWaves.Height(at.X, at.Z, s.Now, s.World.Storm01) - s.Get("dip", 0); float w = s.Get("yaw", 0); s.Camera(at, at + new Vector3(MathF.Sin(w), s.Get("pitch", 0.05f), MathF.Cos(w)), 80); return;
            }
            float up = s.Get("above", 0);        // above the ground instead of above the sea
            s.Camera(up > 0 ? OnGround(s.Get("x", 0), s.Get("z", -100), up) : new Vector3(s.Get("x", 0), s.Get("y", 1.2f), s.Get("z", -100)), up > 0 ? OnGround(s.Get("ax", 0), s.Get("az", -200), s.Get("ay", 0)) : new Vector3(s.Get("ax", 0), s.Get("ay", 0), s.Get("az", -200)), 64);
        }

        /// <summary>What swims just under the surface, as somebody on a raft sees it: kind 1..3, deep: metres from the surface to its middle, off: metres from the raft, way: its heading.</summary>
        static void Beside(Stage s)
        {
            s.World.Hour = s.Get("hour", 17.3f); s.World.WindSpeed = s.Get("wind", 5); s.World.WindHeading = 0.4f; s.World.Storm01 = s.Get("storm", 0); s.Now = s.Get("time", 100); const float yaw = 0.3f;
            var r = s.Raft(new Vector3(s.Get("x", 60), 0, s.Get("z", -380)), yaw, CellKind.LogFloat, (0, 0), (1, 0), (0, 1), (1, 1)); var pal = Aboard(s, r, 2, "Biscuit", Ginger, new Vector3(1.2f, 0, 1.3f), s.Get("way", 1.2f) + 0.4f, 0.4f);
            var kind = (MonsterKind)s.Get("kind", 3); var def = MonsterTable.Get(kind); float way = s.Get("way", 1.2f), look = yaw + s.Get("look", 0.2f); var h = new Vector3(MathF.Sin(way), 0, MathF.Cos(way)); var f = new Vector3(MathF.Sin(look), 0, MathF.Cos(look));
            var m = s.Monster(kind, Vector3.Zero, Swim(h), 1, (MonsterAction)s.Get("act", (int)MonsterAction.Cruise)); m.ActionStart = s.Now - s.Get("since", 1); var run = Approach(m, new Vector3(r.Position.X, -s.Get("deep", 1.4f), r.Position.Z) + f * s.Get("off", 7) + h * s.Get("on", 0), h, def.CruiseSpeed, s.Get("bend", 0.2f), s.Get("dive", 0));
            Sail(s, r, yaw, Vector3.Zero, 4, run); var eye = r.ToWorld(new Vector3(0.75f, 0, 0.75f)) - f * s.Get("back", 1.6f) + Vector3.UnitY * s.Get("up", 1.5f); s.Camera(eye, r.Position + f * s.Get("off", 7) - Vector3.UnitY * s.Get("down", 0.6f), s.Get("fov", 74));
        }

        /// <summary>One monster by itself, right after a turn: kind 1..3, turn in rad/s for 'over' seconds, 'after' seconds later; yaw, up and away place the eye round its middle.</summary>
        static void Turn(Stage s)
        {
            s.World.Hour = s.Get("hour", 12); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; s.World.Storm01 = 0; var kind = (MonsterKind)s.Get("kind", 1); var def = MonsterTable.Get(kind); float after = s.Get("after", 0.5f), over = s.Get("over", 1), turn = s.Get("turn", 0), way = 0, before = -9;
            var m = s.Monster(kind, new Vector3(60, -s.Get("deep", 4), -380), Quaternion.Identity, 1, (MonsterAction)s.Get("act", (int)MonsterAction.Cruise)); m.ActionStart = s.Now - s.Get("since", 1); m.Health01 = s.Get("health", 1); m.ButcherStage = (byte)s.Get("stage", 0);
            s.Run(over + after + 1, t => { float dt = before < -8 ? 0 : t - before; before = t; if (t > -after - over && t <= -after) way += turn * dt; var h = new Vector3(MathF.Sin(way), 0, MathF.Cos(way)); m.Velocity = h * (def.CruiseSpeed * s.Get("speed", 1)); m.Position += m.Velocity * dt; m.Rotation = Swim(h); });
            var middle = Vector3.Lerp(m.Position, s.PartOf(m, MonsterPart.Tail), s.Get("along", 0.4f)); float a = way + s.Get("yaw", 1.57f), up = s.Get("up", 0.15f), away = s.Get("away", 1.3f) * def.Length; s.Camera(middle + new Vector3(MathF.Sin(a) * MathF.Cos(up), MathF.Sin(up), MathF.Cos(a) * MathF.Cos(up)) * away, middle, s.Get("fov", 50));
        }

        /// <summary>Not a picture to judge but a load to count: a full lobby on one raft in the middle of a feeding frenzy, seen from the deck.</summary>
        static void Party(Stage s)
        {
            s.World.Hour = s.Get("hour", 11); s.World.WindSpeed = 6; s.World.WindHeading = 0.3f; s.World.Storm01 = s.Get("storm", 0.1f); float yaw = 0.3f; var cells = new List<(int, int)>(); for (int x = -2; x <= 2; x++) for (int z = -2; z <= 2; z++) cells.Add((x, z));
            var r = s.Raft(new Vector3(60, 0, -380), yaw, CellKind.PlankDeck, cells.ToArray()); s.Build(StructureKind.Mast, r, Vector3.Zero, 0, false, 0.9f); r.SailSet = 0.9f; s.Build(StructureKind.LanternPost, r, new Vector3(2.4f, 0, 2.4f), 0.3f, true); s.Build(StructureKind.Workbench, r, new Vector3(-2.2f, 0, 1.4f), 1.6f); s.Build(StructureKind.StashChest, r, new Vector3(2.2f, 0, -1.2f), -1.6f);
            uint[] furs = { Ginger, Cocoa, Ash, Honey, Night, Sage, Ginger, Honey }; var held = new[] { ItemId.BoneSpear, ItemId.Harpoon, ItemId.StoneAxe, ItemId.Torch, ItemId.WoodenSpear, ItemId.Paddle, ItemId.BoneKnife };
            for (int i = 0; i < 7; i++) { float a = i * MathF.PI * 2 / 7; var p = new Vector3(MathF.Sin(a) * 1.7f, 0, MathF.Cos(a) * 1.7f + 0.3f); var ape = Aboard(s, r, (byte)(i + 2), "Ape" + i, furs[i], p, a, 0.1f); ape.HeldR = new ItemStack(held[i]); ape.Pose.HandR = p + new Vector3(MathF.Sin(a + 0.6f) * 0.45f, 0.55f, MathF.Cos(a + 0.6f) * 0.45f); }
            Sail(s, r, yaw, Vector3.Zero, 2);
            for (int i = 0; i < 6; i++) { float a = i * MathF.PI / 3 + 0.4f; var at = r.Position + new Vector3(MathF.Sin(a) * 6.5f, -0.35f, MathF.Cos(a) * 6.5f); s.Monster(i == 0 ? MonsterKind.Hookmaw : MonsterKind.Ripjaw, at, Swim(new Vector3(MathF.Cos(a), 0, -MathF.Sin(a))), 1.2f, i % 2 == 0 ? MonsterAction.Rush : MonsterAction.Cruise); }
            s.Run(0.2f); var eye = r.ToWorld(new Vector3(0, 0.95f, -2.7f)); s.Camera(eye, r.ToWorld(new Vector3(0, 0.55f, 1.5f)), s.Get("fov", 90));
        }

        static Vector3 OnGround(float x, float z, float above = 0) => new Vector3(x, WorldGen.Height(x, z) + above, z);

        const uint Ginger = 0xFFB5651D, Cocoa = 0xFF6B4226, Ash = 0xFF8D8D92, Honey = 0xFFD9A441, Night = 0xFF3A3A44, Sage = 0xFF7D8F5A;

        static void Camp(Stage s)
        {
            s.Build(StructureKind.Campfire, null, OnGround(-1.5f, -85.5f), 0.4f, s.Get("fire", 1) > 0, 200);
            s.Build(StructureKind.StashChest, null, OnGround(-8.2f, -79.0f), 2.4f);
            s.Build(StructureKind.Workbench, null, OnGround(0.5f, -88.5f), 2.05f + MathF.PI);
        }

        static void SessionBoardAt(Stage s)
        {
#if UI
            // Where the camp mast carries it, see WorldGen.Placement.
            if (!Mast(s, out var at, out var facing)) return;
            string[] names = { "Mango", "Biscuit", "Kiwi" }; var view = Crew(names, new[] { Ginger, Ash, Honey }); view.Far = Vector3.Distance(at, s.Eye) > 4;
            s.Board(at, facing, Chum.Presentation.SessionBoard.Scale, (painter, list) => new Chum.Presentation.SessionBoard(new Chum.Presentation.PlayerSettings { Name = "Mango" }).Draw(painter, list, default, view));
#endif
        }

#if UI
        static bool Mast(Stage s, out Vector3 at, out Quaternion facing) => Chum.Presentation.CampBoard.Find(out at, out facing);

        static Chum.Presentation.SessionView Crew(string[] names, uint[] furs)
        {
            var view = new Chum.Presentation.SessionView { OnlineReady = true, Headset = true, Solo = false, IsHost = true, Code = "K7QWPD", PingMs = 48, Fps = 71.6f, FpsWanted = 72, Slowest = 64, Jolts = 2, Sharpness = 0.9f, Version = "0.9.12" };
            for (int i = 0; i < names.Length; i++) view.Crew.Add(new Chum.Presentation.SessionView.Row { Id = (byte)(i + 1), Name = names[i], Fur = furs[i % furs.Length], Mine = i == 0, Muted = i == 5, Loudness = i == 1 ? 0.6f : 0 }); return view;
        }

        /// <summary>The camp board with a full crew. dist: how far off, page: which page, crew: how many.</summary>
        /// <summary>The sign that hangs in the dark while the game loads (share 0 .. 1) or looks for friends (share -1).</summary>
        static void Dark(Stage s)
        {
            s.World.Hour = 1; s.World.WindSpeed = 5; var eye = new Vector3(60, 30, -480); s.Camera(eye, eye + new Vector3(0, 0.9f, 1), 90); var way = Vector3.Normalize(new Vector3(0, 0.9f, 1)); var turn = Stage.LookRotation(way, Vector3.UnitY); float share = s.Get("share", 0.6f);
            s.Board(eye + way * 1.5f, turn, 1.9f, (p, list) => new Chum.Presentation.DarkCard { Share = share, Doing = share < 0 ? "Looking for your friends" : "" }.Draw(p, list, 1.3f, s.Get("since", 3))); s.Run(0.5f);
        }

        /// <summary>The PC version, a moment after waking up. keys=1: the keys are up; keys=0: the mouse belongs to the game. wide: shape of the screen.</summary>
        static void Desk(Stage s)
        {
            s.World.Hour = s.Get("hour", 9.6f); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; Camp(s); SessionBoardAt(s); if (!Mast(s, out var board, out _)) return;
            var stand = OnGround(s.Get("x", -4.5f), s.Get("z", -92.0f)); var eye = stand + Vector3.UnitY * Tuning.EyeToFeet; var way = board - eye; way.Y = 0; var turn = Stage.LookRotation(Vector3.Normalize(way) - Vector3.UnitY * s.Get("down", 0.12f), Vector3.UnitY); Vector3 From(float x, float y, float z) => eye + Vector3.Transform(new Vector3(x, y, z), turn);
            var me = s.Ape(1, "Mango", Night, stand, MathF.Atan2(way.X, way.Z)); s.Self = 1; me.Pose.Head = eye; me.Pose.HeadRot = turn; me.Pose.Flags = 0;
            for (int i = 0; i < 2; i++) { float side = i == 0 ? -1 : 1; var at = From(0.24f * side, -0.27f, 0.42f); var q = turn * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -side * s.Get("inward", 0.85f)) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.25f) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -side * MathF.PI / 2); if (i == 0) { me.Pose.HandL = at; me.Pose.HandLRot = q; } else { me.Pose.HandR = at; me.Pose.HandRRot = q; } }
            me.HeldR = new ItemStack((ItemId)s.Get("right", 0)); me.HeldL = new ItemStack((ItemId)s.Get("left", 0)); Watch(s, me); const float ahead = 0.07f; float high = 2 * ahead * MathF.Tan(37 * MathF.PI / 180), wide = high * s.Get("wide", 1.6f), fit = Chum.Presentation.KeysCard.Fit(high, wide); bool keys = s.Get("keys", 1) > 0;
            s.Board(From(0, 0, ahead), turn, fit, (p, list) => { var input = new Chum.Presentation.UiInput { Time = 1, Hover = (int)s.Get("hover", 0), Desktop = true }; if (keys) new Chum.Presentation.KeysCard { Speed = 5 }.Draw(p, list, input, wide / fit, high / fit); else Chum.Presentation.KeysCard.Aim(p, list, input, wide / fit, high / fit); });
            s.Run(1); s.Camera(eye, From(0, 0, 1), 74);
        }

        static void CampBoard(Stage s)
        {
            s.World.Hour = s.Get("hour", 9.6f); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; if (!Mast(s, out var at, out var facing)) return; float dist = s.Get("dist", 2); var along = Vector3.Transform(Vector3.UnitZ, facing); s.Camera(at - along * dist, at, s.Get("fov", 62));
            string[] names = { "Chutney Waffle 1", "Captain Gumbo II", "Wilhelmina Mango", "Pickle McPickles", "Banjo of the Sea", "Sir Turnip Third", "Nugget Mammoth M", "Kiwi" }; var view = Crew(names[..(int)s.Get("crew", 8)], Chum.Presentation.PlayerSettings.Furs); view.Far = dist > 4; view.IsHost = s.Get("guest", 0) < 1;
            var board = new Chum.Presentation.SessionBoard(new Chum.Presentation.PlayerSettings { Name = "Mango" }); board.Go((Chum.Presentation.SessionBoard.Page)(int)s.Get("page", 0)); s.Board(at, facing, Chum.Presentation.SessionBoard.Scale, (p, list) => board.Draw(p, list, default, view)); s.Run(1);
        }

        static Chum.Presentation.StepCard Step(int lesson, int turn, bool headset, bool done = false)
        {
            var c = new Chum.Presentation.StepCard { Show = true, Done = done, DoneAt = 0.55f }; var l = (Chum.Presentation.Lesson)lesson; var t = (Chum.Presentation.LessonTurn)turn; if (lesson == 0) { c.Metres = done ? 6 : 4; c.Goal = 6; }
            void Need(ItemId id, int have, int need) => c.Needs[c.NeedCount++] = new Chum.Presentation.LessonNeed { Id = id, Have = have, Need = need };
            if (lesson == 1 || lesson == 3) { Need(ItemId.Wood, 1, 1); Need(ItemId.Stone, 1, 1); Need(ItemId.PalmFiber, lesson == 3 || done ? 2 : 0, 2); } if (lesson == 4) { Need(ItemId.Wood, 5, 6); Need(ItemId.Stone, 1, 1); Need(ItemId.PalmFiber, 4, 6); Need(ItemId.Rope, 1, 3); } if (lesson == 5) { Need(ItemId.Wood, 2, 2); Need(ItemId.Stone, 1, 1); Need(ItemId.Rope, 1, 1); } if (lesson == 6 && turn != 9) { Need(ItemId.Wood, 4, 4); Need(ItemId.Rope, 2, 2); }
            Chum.Presentation.LessonWords.Say(c, l, t, headset); return c;
        }

        /// <summary>All first steps next to each other, as big as they are on the wrist.</summary>
        static void FirstSteps(Stage s)
        {
            s.World.Hour = s.Get("hour", 9.6f); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; bool headset = s.Get("desk", 0) < 1; var eye = OnGround(-4.5f, -92.0f, 0.9f); var look = Stage.LookRotation(new Vector3(1, 0, -0.18f), Vector3.UnitY); s.Camera(eye, eye + Vector3.Transform(new Vector3(0, -0.02f, 1), look), 62);
            var all = new[] { Step(0, 0, headset), Step(1, 0, headset), Step(2, 0, headset), Step(3, 0, headset), Step(3, 5, headset), Step(4, 1, headset), Step(4, 3, headset), Step(5, 0, headset), Step(6, 7, headset), Step(6, 0, headset), Step(6, 8, headset), Step(6, 9, headset), Step(7, 0, headset), Step(1, 0, headset, true), Step(6, 9, headset, true), Step(8, 0, headset) };
            for (int i = 0; i < all.Length; i++) { var c = all[i]; s.Board(eye + Vector3.Transform(new Vector3((i % 4 - 1.5f) * 0.250f, (1.5f - i / 4) * 0.132f, 0.62f), look), look, 1, (p, list) => c.Draw(p, list, new Chum.Presentation.UiInput { Time = 1 })); }
            s.Run(1);
        }

        /// <summary>A step where it waits: over the watch on a raised wrist, or (call=1) before the eyes.</summary>
        static void WristStep(Stage s)
        {
            s.World.Hour = s.Get("hour", 9.6f); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; Camp(s); float yaw = s.Get("face", 1.75f); var me = s.Ape(1, "Mango", Cocoa, OnGround(-4.5f, -92.0f), yaw); s.Self = 1; me.Health = 82; me.Hunger = 61; me.Thirst = 44; var f = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)); var side = new Vector3(f.Z, 0, -f.X); var head = me.Pose.Head;
            me.Pose.HandL = head + f * 0.40f - side * 0.02f - Vector3.UnitY * 0.27f; me.Pose.HandLRot = Stage.LookRotation(side * 0.95f + f * 0.25f + Vector3.UnitY * 0.12f, head - me.Pose.HandL); me.Pose.HandR = head + f * 0.30f + side * 0.34f - Vector3.UnitY * 0.46f; me.Pose.HandRRot = Stage.LookRotation(f, Vector3.UnitY); me.Pose.HeadRot = Stage.LookRotation(f - Vector3.UnitY * 0.25f, Vector3.UnitY); Watch(s, me);
            var card = Step((int)s.Get("lesson", 4), (int)s.Get("turn", 1), true, s.Get("done", 0) > 0); var watch = me.Pose.HandL + Vector3.Transform(new Vector3(0, 0.034f, -0.105f), me.Pose.HandLRot); var at = s.Get("call", 0) > 0 ? head + Vector3.Transform(new Vector3(0, -0.17f, 0.60f), me.Pose.HeadRot) : watch + new Vector3(0, 0.062f + card.Height / 2, 0);
            s.Board(at, Stage.LookRotation(at - head, Vector3.UnitY), 1, (p, list) => card.Draw(p, list, new Chum.Presentation.UiInput { Time = 1 })); s.Run(1); s.Camera(head, head + f - Vector3.UnitY * 0.25f, 74);
        }
#endif

        static void BeachDay(Stage s)
        {
            s.World.Hour = s.Get("hour", 9.0f); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; s.World.Storm01 = s.Get("storm", 0);
            s.Camera(OnGround(-4.9f, -92.6f, 0.95f), new Vector3(9, 1.5f, -88.6f), 60);
            Camp(s); SessionBoardAt(s);
            var a = s.Ape(2, "Biscuit", Ash, OnGround(-1.2f, -90.2f), 2.3f, 0.05f); a.HeldR = new ItemStack(ItemId.StoneAxe);
            a.Pose.HandR = a.Pose.Head + new Vector3(-0.02f, -0.20f, -0.40f); a.Pose.HandRRot = Stage.Fist(false, new Vector3(0.1f, 1, -0.2f), new Vector3(0.5f, 0, -1));
            var b = s.Ape(3, "Kiwi", Honey, OnGround(0.9f, -93.6f), -1.9f);
            b.Pose.HandR = b.Pose.Head + new Vector3(-0.15f, 0.48f, 0.34f); b.Pose.HandRRot = Stage.Palm(new Vector3(-0.1f, 1, 0.3f), new Vector3(0.9f, 0.1f, 0.3f));
            s.Run(1.5f);
        }

        // ------------------------------------------------------------------ at sea
        static readonly (int, int)[] Deck = { (-1, -1), (0, -1), (1, -1), (-1, 0), (0, 0), (1, 0), (-1, 1), (0, 1), (1, 1), (0, 2) };

        /// <summary>A lived-in raft: mast, rudder, lantern, chest, rails. The bow is +Z.</summary>
        static RaftState Ship(Stage s, Vector3 at, float yaw, bool? lantern, float sail)
        {
            var r = s.Raft(at, yaw, CellKind.PlankDeck, Deck); r.SailSet = sail; r.Cells[new CellCoord(0, 2)] = new RaftCell { Kind = CellKind.LogFloat, Health01 = 1 }; r.Cells[new CellCoord(1, 1)] = new RaftCell { Kind = CellKind.LogFloat, Health01 = 1 };
            s.Build(StructureKind.Mast, r, new Vector3(0, 0, 0.1f), 0, false, sail); s.Build(StructureKind.Rudder, r, new Vector3(0, 0, -2.2f), MathF.PI);
            if (lantern != null) s.Build(StructureKind.LanternPost, r, new Vector3(1.25f, 0, -1.95f), 0.4f, lantern.Value);
            s.Build(StructureKind.StashChest, r, new Vector3(-1.3f, 0, -1.2f), MathF.PI / 2);
            s.Build(StructureKind.Railing, r, new Vector3(-2.2f, 0, 0), -MathF.PI / 2); s.Build(StructureKind.Railing, r, new Vector3(-2.2f, 0, 1.5f), -MathF.PI / 2);
            s.Item(ItemId.Rope, new Vector3(0.9f, 0.02f, -1.2f), Quaternion.Identity, r); s.Item(ItemId.Coconut, new Vector3(-0.7f, 0.06f, -1.8f), Quaternion.Identity, r);
            return r;
        }

        /// <summary>Puts an ape on a raft: feet, hands and gaze are given in the raft's space.</summary>
        static PlayerState Aboard(Stage s, RaftState r, int id, string name, uint fur, Vector3 feet, float yaw, float pitch = 0, float eyes = 0.56f) { var p = s.Ape(id, name, fur, feet, yaw, pitch, eyes); p.Pose.FrameRaft = r.Id; return p; }

        static PlayerPose Carry(PlayerPose p, RaftState r)
        {
            p.Head = r.ToWorld(p.Head); p.HandL = r.ToWorld(p.HandL); p.HandR = r.ToWorld(p.HandR);
            p.HeadRot = r.Rotation * p.HeadRot; p.HandLRot = r.Rotation * p.HandLRot; p.HandRRot = r.Rotation * p.HandRRot; p.Velocity = r.Velocity; return p;
        }

        /// <summary>Sails the raft through the last few seconds with everybody standing on it.</summary>
        static void Sail(Stage s, RaftState r, float yaw, Vector3 velocity, float seconds, Action<float> more = null)
        {
            var end = r.Position; var crew = new Dictionary<byte, PlayerPose>(); foreach (var p in s.World.Players.Values) if (p.Pose.FrameRaft == r.Id) crew[p.Id] = p.Pose;
            s.Run(seconds, t =>
            {
                r.Position = end + velocity * t; r.Velocity = velocity; s.Float(r, yaw);
                foreach (var c in crew) s.World.Players[c.Key].Pose = Carry(c.Value, r);
                more?.Invoke(t);
            });
        }

        static void RaftDusk(Stage s)
        {
            s.World.Hour = s.Get("hour", 18.82f); s.World.WindSpeed = 7; s.World.WindHeading = 0.1f; s.World.Storm01 = 0.10f; s.CloudSeed = new Vector2(5, 2);
            float yaw = s.Get("heading", 0.32f); var r = Ship(s, new Vector3(60, 0, -380), yaw, true, 0.95f); r.Rudder = 0.25f;
            var a = Aboard(s, r, 2, "Biscuit", Ginger, new Vector3(0.28f, 0, -1.62f), 0.05f); a.Pose.HandL = new Vector3(0.05f, 0.42f, -1.80f); a.Pose.HandLRot = Stage.Fist(true, new Vector3(0, 0.3f, 1), new Vector3(-1, 0, 0));
            var b = Aboard(s, r, 3, "Kiwi", Cocoa, new Vector3(0.15f, 0, 3.0f), 0.15f, -0.1f); b.HeldR = new ItemStack(ItemId.BoneSpear); b.Pose.HandR = new Vector3(0.48f, 0.42f, 3.05f); b.Pose.HandRRot = Stage.Fist(false, new Vector3(0.12f, 1, 0.1f), new Vector3(0, 0, 1));
            var c = Aboard(s, r, 4, "Mango", Honey, new Vector3(-1.3f, 0.50f, -1.2f), 1.2f, 0.1f, 0.42f); c.HeldR = new ItemStack(ItemId.CookedMeat); c.Pose.HandR = new Vector3(-0.95f, 0.78f, -1.12f); c.Pose.HandL = new Vector3(-1.2f, 0.55f, -0.85f);
            var ahead = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)); Sail(s, r, yaw, ahead * 2.1f, 3);
            float look = s.Get("look", -1.42f); var v = new Vector3(MathF.Sin(look), 0, MathF.Cos(look)); var side = new Vector3(v.Z, 0, -v.X);
            var eye = r.Position - v * s.Get("back", 7.6f) + side * s.Get("side", 0.6f); eye.Y = OceanWaves.Height(eye.X, eye.Z, s.Now, s.World.Storm01) + 1.0f;
            s.Camera(eye, eye + v * 7 + Vector3.UnitY * 0.95f, 50);
        }

        static Quaternion Swim(Vector3 along, float roll = 0) => Stage.LookRotation(along, Vector3.UnitY) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll);

        /// <summary>Brings a monster to where it should be along a curved run, so that its body bends as it would in play.</summary>
        static Action<float> Approach(MonsterState m, Vector3 end, Vector3 heading, float speed, float bend, float dive = 0, float roll = 0) => t =>
        {
            float a = -bend * t; var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, a); var h = Vector3.Transform(Vector3.Normalize(heading), q); h.Y += dive * t;
            // Walk back along the turn: the integral of the heading.
            var back = Vector3.Zero; int n = 8; for (int i = 0; i < n; i++) { float u = t * (i + 0.5f) / n; var d = Vector3.Transform(Vector3.Normalize(heading), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -bend * u)); d.Y += dive * u; back += d * (t / n); }
            m.Position = end + back * speed; m.Velocity = Vector3.Normalize(h) * speed; m.Rotation = Swim(h, roll);
        };

        static void Hunted(Stage s)
        {
            s.World.Hour = s.Get("hour", 16.6f); s.World.WindSpeed = 6; s.World.WindHeading = 0.9f; s.World.Storm01 = 0.08f; s.CloudSeed = new Vector2(9, 4);
            float yaw = 0.35f; var r = s.Raft(new Vector3(60, 0, -380), yaw, CellKind.LogFloat, (0, 0), (1, 0), (0, 1), (1, 1), (0, -1), (1, -1));
            s.Build(StructureKind.Mast, r, new Vector3(1.4f, 0, 0.4f), 0, false, 0.15f); r.SailSet = 0.15f; s.Build(StructureKind.LanternPost, r, new Vector3(1.9f, 0, -1.9f), 0.3f, true);
            var friend = Aboard(s, r, 2, "Biscuit", Ginger, new Vector3(-0.40f, 0, -0.45f), -1.70f, 0.38f, 0.44f);
            friend.Pose.HandR = new Vector3(-1.34f, 0.30f, -0.26f); friend.Pose.HandRRot = Stage.Palm(new Vector3(-1, -0.12f, -0.15f), new Vector3(0.1f, 0.75f, 0.6f)); friend.Pose.HandL = new Vector3(-0.68f, 0.03f, -0.86f);
            var other = Aboard(s, r, 3, "Kiwi", Honey, new Vector3(0.58f, 0, 1.16f), -1.62f, 0.1f); other.HeldR = new ItemStack(ItemId.WoodenSpear); other.Pose.HeadRot = Stage.LookRotation(new Vector3(-2.1f, -0.42f, 0.0f), Vector3.UnitY); other.Pose.HandR = new Vector3(0.74f, 0.64f, 1.40f); other.Pose.HandRRot = Stage.Fist(false, new Vector3(-2.0f, -0.55f, -0.18f), new Vector3(-0.3f, 1, 0)); other.Pose.HandL = new Vector3(-0.14f, 0.46f, 1.18f); other.Pose.HandLRot = Stage.Palm(new Vector3(-1, 0.18f, 0.25f), new Vector3(0, 1, -0.35f)); other.Pose.Flags = 0;
            var me = new PlayerState { Id = 1, Name = "Mango", FurColor = Cocoa, Hunt = HuntPhase.Closing, HuntMeter = 0.8f }; s.World.Players[1] = me; s.Self = 1;
            var fins = new List<Action<float>>();
            Vector3 L(float x, float y, float z) { var q = r.ToWorld(new Vector3(x, 0, z)); q.Y = OceanWaves.Height(q.X, q.Z, s.Now, s.World.Storm01) + y; return q; }
            r.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
            var eye = L(-2.55f, 0.19f, -0.75f);
            MonsterState Fin(float x, float z, float hx, float hz, float speed, float bend, float deep, float scale) { var h = r.ToWorld(new Vector3(hx, 0, hz)) - r.Position; var m = s.Monster(MonsterKind.Ripjaw, L(x, -deep, z), Swim(h), scale, MonsterAction.Circle); m.TargetPlayer = 1; fins.Add(Approach(m, m.Position, h, speed, bend)); return m; }
            var hunter = s.Monster(MonsterKind.Ripjaw, L(-1.62f, s.Get("up", 0.00f), 1.05f), Quaternion.Identity, 1.25f, MonsterAction.Rush); hunter.TargetPlayer = 1; { var h = Vector3.Normalize(eye - hunter.Position); h.Y = 0.20f; fins.Add(Approach(hunter, hunter.Position, h, 2.4f, 0.55f, -0.16f, s.Get("tilt", -0.12f))); }
             Fin(-2.5f, 3.1f, 0.35f, -1, 3.4f, -0.6f, 0.12f, 1.3f); Fin(-0.3f, 4.8f, -0.8f, -0.8f, 3.0f, 0.4f, 0.12f, 1.35f);
            Sail(s, r, yaw, Vector3.Zero, 2.5f, t =>
            {
                foreach (var f in fins) f(t);
                var face = friend.Pose.Head - eye; me.Pose.Head = eye; me.Pose.HeadRot = Stage.LookRotation(face, Vector3.UnitY); me.Pose.Flags = PoseFlags.Swimming;
                var f1 = Vector3.Normalize(new Vector3(face.X, 0, face.Z)); var side = Vector3.Cross(Vector3.UnitY, f1);
                me.Pose.HandR = eye + (L(-1.93f, 0.17f, -0.60f) - eye); me.Pose.HandRRot = Stage.Palm(f1 + Vector3.UnitY * 0.50f, side * 0.55f + Vector3.UnitY * 0.85f);
                me.Pose.HandL = eye + f1 * 0.38f - side * 0.44f - Vector3.UnitY * 0.16f; me.Pose.HandLRot = Stage.Palm(f1 + Vector3.UnitY * 0.2f, Vector3.UnitY);
            });
            s.Run(0.10f);
            s.Visor.Water(0.5f);
            s.Camera(eye, r.ToWorld(new Vector3(-1.05f, 0.40f, 0.42f)), 70);
        }

        static void Underwater(Stage s)
        {
            s.World.Hour = s.Get("hour", 11.2f); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; s.World.Storm01 = 0.03f;
            var eye = new Vector3(60, s.Get("depth", -3.4f), -380); s.Camera(eye, eye + new Vector3(4, -1.1f, 9), 70);
            var runs = new List<Action<float>>(); var f = Vector3.Normalize(new Vector3(4, 0, 9)); var side = new Vector3(f.Z, 0, -f.X);
            void Jaw(float ahead, float right, float up, Vector3 heading, float scale, float bend, float roll) { var at = eye + f * ahead + side * right + Vector3.UnitY * up; var m = s.Monster(MonsterKind.Ripjaw, at, Swim(heading), scale, MonsterAction.Rush); m.TargetPlayer = 1; runs.Add(Approach(m, at, heading, 4.5f, bend, 0, roll)); }
            Jaw(2.75f, 2.15f, -0.42f, -f * 0.75f - side * 0.62f + Vector3.UnitY * 0.30f, 1.1f, 0.5f, 0.25f);     // clear of the giant, or neither has a size
            Jaw(3.5f, -2.35f, 0.10f, -f * 0.55f + side * 0.80f + Vector3.UnitY * 0.22f, 1.15f, -0.6f, -0.3f);
            Jaw(8.6f, 4.0f, 1.5f, -f * 0.5f - side * 0.8f + Vector3.UnitY * 0.15f, 1.2f, 0.7f, 0.2f);
            Jaw(12.5f, 1.6f, 1.9f, -f * 0.2f + side * 0.9f, 1.1f, 0.3f, 0);
            // The way out: the raft's shadow against the light. And what waits below: a lure first, then the face it lights.
            var way = s.Raft(eye + f * 6 - side * 2.2f + Vector3.UnitY * 3.4f, 0.5f, CellKind.LogFloat, (0, 0), (1, 0), (0, 1), (1, 1)); s.Float(way, 0.5f);
            var deep = -f * 0.80f + side * s.Get("turn", -0.50f) + Vector3.UnitY * s.Get("nod", 0.02f); var hook = s.Monster(MonsterKind.Hookmaw, eye + f * s.Get("far", 5.9f) - side * s.Get("left", 0.80f) - Vector3.UnitY * s.Get("low", 2.9f), Swim(deep), 1, MonsterAction.Stagger); hook.ActionStart = s.Now - 0.35; hook.TargetPlayer = 1; runs.Add(Approach(hook, hook.Position, deep, 1.4f, 0.15f));
            var me = new PlayerState { Id = 1, Name = "Mango", FurColor = Cocoa, Hunt = HuntPhase.Closing }; me.Pose.Head = eye + Vector3.UnitY * 1.4f - f * 2; me.Pose.HeadRot = Swim(f); me.Pose.HandL = me.Pose.Head - side * 0.3f; me.Pose.HandR = me.Pose.Head + side * 0.3f; me.Pose.HandLRot = me.Pose.HandRRot = Swim(f); me.Pose.Flags = PoseFlags.Swimming | PoseFlags.HeadUnderwater; s.World.Players[1] = me;
            s.Run(2.5f, t => { foreach (var r in runs) r(t); int beat = (int)((t + 5) * 60); if (beat % 16 == 0) s.Fx.Play(Chum.Presentation.FxBurst.Bubbles, s.PartOf(hook, MonsterPart.Gills) - f * 0.8f, Vector3.UnitY, 1.6f); if (beat % 9 == 0) foreach (var m in s.World.Monsters.Values) if (m.Kind == MonsterKind.Ripjaw && Vector3.Distance(m.Position, eye) < 6) s.Fx.Play(Chum.Presentation.FxBurst.Bubbles, s.PartOf(m, MonsterPart.MouthInside), Vector3.UnitY, 1); });
        }

        // ------------------------------------------------------------------ boards in hand
#if UI
        static Inventory Backpack()
        {
            var inv = new Inventory(); inv.Belt[0] = new ItemStack(ItemId.StoneAxe, 1, 420); inv.Belt[1] = new ItemStack(ItemId.BoneKnife, 1, 930); inv.Belt[2] = new ItemStack(ItemId.Bandage, 2); inv.Belt[3] = new ItemStack(ItemId.Harpoon, 1, 180); inv.Worn[0] = new ItemStack(ItemId.HideSatchel);
            InventoryOps.FitPack(inv, null);
            var s = new[] { new ItemStack(ItemId.Wood, 12), new ItemStack(ItemId.PalmFiber, 23), new ItemStack(ItemId.Stone, 9), new ItemStack(ItemId.Rope, 6), new ItemStack(ItemId.Coconut, 2), new ItemStack(ItemId.SeaGrapes, 9), new ItemStack(ItemId.RawMeat, 4),
                new ItemStack(ItemId.RipjawTooth, 7), new ItemStack(ItemId.Hide, 3), new ItemStack(ItemId.Lantern, 1), new ItemStack(ItemId.Torch, 1, 640), new ItemStack(ItemId.Bone, 5), new ItemStack(ItemId.GlowGland, 2), new ItemStack(ItemId.MetalIngot, 4), new ItemStack(ItemId.BoomCoconut, 3), new ItemStack(ItemId.CookedMeat, 2), new ItemStack(ItemId.ConchShell, 1), new ItemStack(ItemId.Plank, 8) };
            for (int i = 0; i < s.Length && i < inv.Pack.Length; i++) inv.Pack[i] = s[i];
            foreach (var r in RecipeTable.All) if (r.Tier <= 2) inv.KnownRecipes.Add(r.Id);
            InventoryOps.Touch(inv); return inv;
        }

        /// <summary>The player's own eyes with a board where Game/Logic/Boards.cs hangs it, half a metre ahead and a little low.</summary>
        static PlayerState Reader(Stage s, Vector3 feet, float yaw, out Vector3 at, out Quaternion facing)
        {
            var me = s.Ape(1, "Mango", Cocoa, feet, yaw); s.Self = 1; me.Health = 82; me.Hunger = 61; me.Thirst = 44; var f = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)); var side = new Vector3(f.Z, 0, -f.X);
            at = me.Pose.Head + f * Chum.Presentation.PackBoard.Ahead + Vector3.UnitY * Chum.Presentation.PackBoard.Up; facing = Stage.LookRotation(at - me.Pose.Head, Vector3.UnitY);
            // Held like a tray: the thumbs lie on the frame, the fingers are behind the edge.
            me.Pose.Flags = 0; var hang = at; var turn = facing; Vector3 On(float x, float y, float z) => hang + Vector3.Transform(new Vector3(x, y, z), turn); Vector3 Dir(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), turn); const float edge = Chum.Presentation.PackBoard.Width / 2 - 0.017f;
            me.Pose.HandL = On(-edge, -0.135f, 0.030f); me.Pose.HandLRot = Stage.Palm(Dir(0.80f, 0.35f, 0.48f), Dir(-0.57f, 0.18f, 0.81f)); me.Pose.HandR = On(edge, -0.135f, 0.030f); me.Pose.HandRRot = Stage.Palm(Dir(-0.80f, 0.35f, 0.48f), Dir(0.57f, 0.18f, 0.81f));
            return me;
        }

        static void Watch(Stage s, PlayerState me) => s.Board(me.Pose.HandL + Vector3.Transform(new Vector3(0, 0.034f, -0.105f), me.Pose.HandLRot), me.Pose.HandLRot * Quaternion.CreateFromRotationMatrix(new Matrix4x4(0, 0, 1, 0, -1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 0, 1)), 1,
            (p, list) => new Chum.Presentation.WristWatch().Draw(p, list, default, me, s.World.Hour));

        static void PackOpen(Stage s)
        {
            s.World.Hour = s.Get("hour", 9.6f); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; Camp(s); SessionBoardAt(s);
            var me = Reader(s, OnGround(-4.5f, -92.0f), s.Get("face", 1.75f), out var at, out var facing); var inv = Backpack(); me.Pose.HeadRot = Stage.LookRotation(at - me.Pose.Head + Vector3.UnitY * 0.03f, Vector3.UnitY);
            var x = Vector3.Transform(Vector3.UnitX, facing); var y = Vector3.Transform(Vector3.UnitY, facing); var z = Vector3.Transform(Vector3.UnitZ, facing);
            
            var pal = s.Ape(2, "Biscuit", Ash, OnGround(-1.4f, -91.0f), -1.6f); pal.HeldR = new ItemStack(ItemId.Coconut); pal.Pose.HandR = pal.Pose.Head + new Vector3(-0.30f, -0.12f, 0.16f);
            var ledger = new Chum.Presentation.CraftLedger(); ledger.Refresh(s.World, inv, me.Pose.Head, Vector3.UnitZ);
            s.Board(at, facing, 1, (p, list) => new Chum.Presentation.PackBoard().Draw(p, list, new Chum.Presentation.UiInput { Time = 1, HoverSlot = SlotRef.OfPack(7) }, inv, me, ledger.Ready)); Watch(s, me);
            s.Run(1); s.Camera(me.Pose.Head, at + Vector3.UnitY * 0.03f, 66);
        }

        static void Crafting(Stage s)
        {
            s.World.Hour = s.Get("hour", 17.6f); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; Camp(s); SessionBoardAt(s);
            var bench = OnGround(0.5f, -88.5f); float yaw = s.Get("face", 2.05f); var f = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
            var stand = bench - f * 1.55f; var me = Reader(s, OnGround(stand.X, stand.Z), yaw, out var at, out var facing); var inv = Backpack(); me.Pose.HeadRot = Stage.LookRotation(at - me.Pose.Head + Vector3.UnitY * 0.03f, Vector3.UnitY);
            var x = Vector3.Transform(Vector3.UnitX, facing); var y = Vector3.Transform(Vector3.UnitY, facing); var z = Vector3.Transform(Vector3.UnitZ, facing);
            
            var ledger = new Chum.Presentation.CraftLedger(); ledger.Refresh(s.World, inv, me.Pose.Head, f); inv.Queue.Add(new CraftJob { RecipeId = 14, Remaining = 2, Progress01 = 0.55f });
            var pal = s.Ape(2, "Biscuit", Ginger, OnGround(stand.X + f.X * 2.6f + f.Z * 2.05f, stand.Z + f.Z * 2.6f - f.X * 2.05f), yaw + 3.6f); pal.Pose.HandR = pal.Pose.Head + new Vector3(0.22f, -0.10f, 0.25f); pal.Pose.HandRRot = Stage.Fist(false, new Vector3(0.1f, 1, 0.1f), new Vector3(-0.6f, 0, 0.7f));
            s.Board(at, facing, 1, (p, list) => { var c = new Chum.Presentation.CraftBoard(ledger) { Category = RecipeCategory.Weapons, Selected = 16 }; c.Draw(p, list, new Chum.Presentation.UiInput { Time = 1 }, inv, me); }); Watch(s, me);
            s.Run(1); s.Camera(me.Pose.Head, at + Vector3.UnitY * 0.03f, 66);
        }
#else
        static void PackOpen(Stage s) => BeachDay(s);
        static void Crafting(Stage s) => BeachDay(s);
#endif

        // ------------------------------------------------------------------ blood and thunder
        static void Hunt(Stage s)
        {
            s.World.Hour = s.Get("hour", 16.2f); s.World.WindSpeed = 8; s.World.WindHeading = 0.9f; s.World.Storm01 = 0.22f; s.CloudSeed = new Vector2(2, 9);
            float yaw = 0.5f; var r = Ship(s, new Vector3(60, 0, -380), yaw, null, 0.35f);
            var bow = s.Build(StructureKind.Ballista, r, new Vector3(1.35f, 0, -0.35f), 0, true, 1.20f, 0.42f); bow.UsedBy = 2;
            var aim = new Vector3(0.851f, 0.408f, 0.331f); var across = new Vector3(0.362f, 0, -0.932f); var upward = Vector3.Cross(aim, across); var butt = new Vector3(1.35f, 0.71f, -0.35f) - aim * 0.73f - upward * 0.033f; // the two horns at the back of the stock, as st_ballista has them
            var gunner = Aboard(s, r, 2, "Biscuit", Ginger, new Vector3(s.Get("gx", 0.20f), 0, s.Get("gz", -0.78f)), 1.25f, -0.30f, 0.58f); gunner.Pose.Flags = 0; gunner.Pose.HandL = butt - across * 0.096f; gunner.Pose.HandR = butt + across * 0.096f; gunner.Pose.HandLRot = Stage.Fist(true, aim * 0.89f + across * 0.36f + upward * 0.27f, across * 0.70f - upward * 0.55f + aim * 0.25f); gunner.Pose.HandRRot = Stage.Fist(false, aim * 0.89f - across * 0.36f + upward * 0.27f, -across * 0.70f - upward * 0.55f + aim * 0.25f); gunner.Pose.GripL = gunner.Pose.GripR = 255;
            var thrower = Aboard(s, r, 3, "Kiwi", Honey, new Vector3(1.55f, 0, 1.35f), 1.5f, -0.45f); thrower.HeldR = new ItemStack(ItemId.IronHarpoon); thrower.Pose.HandR = new Vector3(1.44f, 0.76f, 1.06f); thrower.Pose.HandRRot = Stage.Fist(false, new Vector3(0.89f, 0.47f, 0.03f), new Vector3(0, 1, 0)); thrower.Pose.HandL = new Vector3(2.0f, 0.52f, 1.50f); thrower.Pose.HandLRot = Stage.Palm(new Vector3(1, 0.4f, 0.1f), new Vector3(0, 0.6f, 1));
            var back = Aboard(s, r, 4, "Mango", Night, new Vector3(-0.7f, 0, 0.4f), 1.5f, -0.3f); back.HeldR = new ItemStack(ItemId.IronHarpoon); back.Pose.HandR = new Vector3(-0.72f, 0.72f, 0.10f); back.Pose.HandRRot = Stage.Fist(false, new Vector3(1, 0.45f, 0.1f), new Vector3(0, 1, 0));
            var hook = s.Monster(MonsterKind.Hookmaw, Vector3.Zero, Quaternion.Identity, 1, MonsterAction.Breach); hook.ActionStart = s.Now - 0.62; hook.Health01 = 0.45f; hook.Rage01 = 0.9f;
            // The iron went in behind the gills on the side we see, a hand deep; the shaft and the line stand out of a wound that runs.
            var hit = new Vector3(-0.98f, 0.15f, -0.95f);
            var spear = new WorldItemState { Id = s.NewId(), Stack = new ItemStack(ItemId.IronHarpoon), Motion = ItemMotion.Embedded, Frame = AnchorKind.Monster, FrameId = hook.Id, Position = hit }; s.World.Items[spear.Id] = spear;
            var line = new TetherState { Id = s.NewId(), Player = 2, TiedToStructure = bow.Id, ItemEntity = spear.Id, RestLength = 3, Tension01 = 0.9f }; s.World.Tethers[line.Id] = line;
            hook.Wounds.Add(new WoundMark { Position = hit, Radius = 0.34f, Bornf = (float)s.Now - 2 }); hook.Wounds.Add(new WoundMark { Position = new Vector3(-0.85f, 0.45f, -2.2f), Radius = 0.42f, Bornf = (float)s.Now - 6 }); hook.Wounds.Add(new WoundMark { Position = new Vector3(-0.62f, 0.80f, -0.30f), Radius = 0.26f, Bornf = (float)s.Now - 9 });
            r.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw); var top = r.ToWorld(new Vector3(6.4f, 0, 1.6f)) + Vector3.UnitY * s.Get("rise", 3.1f); var rise = Vector3.Normalize(r.ToWorld(new Vector3(-0.42f, 0, 0.35f)) - r.Position + Vector3.UnitY * 1.25f);
            // Along the shot and then inwards, as ServerWorld.Embed turns whatever sticks.
            var pose = Swim(rise * 8.5f, 0.35f); var shot = Vector3.Normalize(top + Vector3.Transform(hit, pose) - r.ToWorld(new Vector3(1.35f, 0.71f, -0.35f))); shot = Vector3.Normalize(shot - 0.9f * Vector3.Transform(Vector3.Normalize(new Vector3(hit.X, hit.Y, 0)), pose));
            var into = Vector3.Transform(shot, Quaternion.Conjugate(pose)); spear.Position = hit - into * 0.15f; spear.Rotation = Quaternion.Normalize(Quaternion.Conjugate(pose) * new Quaternion(Vector3.Cross(Vector3.UnitY, shot), 1 + shot.Y)); var hole = hook.Wounds[0]; hole.Position = spear.Position; hook.Wounds[0] = hole;     // the sim marks the wound where the iron went in
            Sail(s, r, yaw, Vector3.Zero, 2.2f, t => { float g = 4.5f; var v = rise * 8.5f - Vector3.UnitY * g * t; hook.Position = top + rise * 8.5f * t - Vector3.UnitY * (0.5f * g * t * t); hook.Velocity = v; hook.Rotation = Swim(v, 0.35f); if (MathF.Abs(t + 0.55f) < 0.009f || MathF.Abs(t + 0.30f) < 0.009f) s.Fx.Play(Chum.Presentation.FxBurst.BreachColumn, new Vector3(hook.Position.X, OceanWaves.Height(hook.Position.X, hook.Position.Z, s.Now + t, s.World.Storm01), hook.Position.Z) - rise * 1.0f, Vector3.UnitY, 1.1f); });
            s.Happens(EventType.MonsterHit, hook.Id, 2, (int)MonsterPart.Body, 60, hit, Vector3.UnitX, 5); s.Happens(EventType.MonsterHit, hook.Id, 3, (int)MonsterPart.Head, 60, new Vector3(-0.62f, 0.8f, -0.30f), Vector3.UnitX, 6); s.Run(0.16f);
            var eye = r.ToWorld(new Vector3(-3.6f, 1.15f, -4.6f)); s.Camera(eye, r.ToWorld(new Vector3(2.7f, 2.2f, 1.2f)), 62);
        }

        static void Butcher(Stage s)
        {
            s.World.Hour = s.Get("hour", 15.2f); s.World.WindSpeed = 4; s.World.WindHeading = 0.9f; s.World.Storm01 = 0.02f;
            float yaw = 0.2f; var r = Ship(s, new Vector3(60, 0, -380), yaw, false, 0.1f); r.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
            var fish = s.Monster((MonsterKind)s.Get("kind", (int)MonsterKind.Ripjaw), r.ToWorld(new Vector3(2.72f, -0.10f, 1.75f)), r.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.10f) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1.9f), s.Get("scale", 1.5f), MonsterAction.Carcass); fish.ButcherStage = (byte)s.Get("stage", 2); fish.Health01 = 0;
            for (int i = 0; i < 4; i++) fish.Wounds.Add(new WoundMark { Position = new Vector3(0.12f, -0.10f + 0.04f * i, -0.35f - 0.38f * i), Radius = s.Get("wound", 0.06f), Bornf = (float)s.Now - 2 });
            var me = Aboard(s, r, 1, "Mango", Cocoa, new Vector3(1.72f, 0, -0.12f), 1.45f, 0.35f); s.Self = 1; me.HeldR = new ItemStack(ItemId.BoneKnife); me.Pose.Flags = 0;
            me.Pose.GripR = 255; me.Pose.HandR = new Vector3(2.22f, 0.40f, -0.15f); me.Pose.HandRRot = Stage.Fist(false, new Vector3(0.35f, 0.85f, 0.35f), new Vector3(1, 0, 0.1f)); me.Pose.HandL = new Vector3(s.Get("hx", 2.34f), s.Get("hy", 0.235f), s.Get("hz", 0.34f)); me.Pose.HandLRot = Stage.Palm(new Vector3(1, 0.16f, 0.35f), new Vector3(-0.35f, 1, 0));
            var pal = Aboard(s, r, 2, "Biscuit", Ginger, new Vector3(1.45f, 0, 1.55f), 1.9f, 0.4f); pal.HeldR = new ItemStack(ItemId.RawMeat); pal.Pose.HandR = new Vector3(1.78f, 0.36f, 1.28f); pal.Pose.HandRRot = Stage.Palm(new Vector3(0.75f, 0.25f, -0.5f), new Vector3(0.1f, -1, -0.35f)); pal.Pose.GripR = 255;
            var rnd = new Random(4); ItemId[] loot = { ItemId.RawMeat, ItemId.RawMeat, ItemId.Blubber, ItemId.Bone, ItemId.Hide, ItemId.RawMeat, ItemId.RipjawTooth, ItemId.Blubber, ItemId.GlowGland };
            for (int i = 0; i < loot.Length; i++) s.Item(loot[i], new Vector3(0.5f + 1.5f * (float)rnd.NextDouble(), 0.05f, 0.1f + 1.7f * (float)rnd.NextDouble()), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 6 * (float)rnd.NextDouble()), r);
            var end = fish.Position; int cuts = 0; Sail(s, r, yaw, Vector3.Zero, 6, t => { if (t > -5.6f + cuts * 0.62f && cuts < 8) { cuts++; s.Happens(EventType.ButcherCut, fish.Id, 1, 1 + cuts / 4, 0, new Vector3(0.1f, -0.1f, -0.2f - 0.2f * cuts), Vector3.Zero, (uint)(30 + cuts)); s.Happens(EventType.PlayerBitten, 1, fish.Id, 0, 26, r.ToWorld(new Vector3(1.9f, 0.55f, -0.95f + 0.31f * cuts)), Vector3.Transform(new Vector3(-1, 0.35f, 0.3f * MathF.Sin(cuts * 2)), r.Rotation), (uint)(60 + cuts)); } fish.Position = new Vector3(end.X, OceanWaves.Height(end.X, end.Z, s.Now + t, s.World.Storm01) - 0.02f, end.Z); });
            s.Camera(me.Pose.Head, r.ToWorld(new Vector3(2.45f, -0.05f, 0.62f)), 74);
        }

        /// <summary>Your own death in deep water, played by the real server and watched from where the game puts you. after = seconds since it happened.</summary>
        static void Dying(Stage s)
        {
            const float Tick = 1 / 30f, Before = 2.5f; float after = s.Get("after", 2), hour = s.Get("hour", 11.2f); uint seed = (uint)s.Get("seed", 7); bool alone = s.Get("alone", 0) > 0;
            var at = new Vector3(0, 0, -80); while (WorldGen.Depth(at.X, at.Z) < s.Get("sea", 8)) at.Z -= 0.25f;
            ServerWorld server = null; byte me = 0; uint poses = 0, asked = 0; var events = new List<GameEvent>(); bool died = false; GameEvent death = default;

            // The same swim every time: in, and then floating until something ends it.
            void Start()
            {
                server = new ServerWorld(new WorldConfig { Seed = seed, AllowDebug = true, StartHour = hour, FreezeTime = true, Quiet = alone }); me = server.AddPlayer("Mango", Cocoa); poses = 0; asked = 0; died = false;
                Ask(ClientCommand.DebugTeleport(at)); if (s.Get("giant", 0) > 0) Ask(ClientCommand.DebugSpawn(MonsterKind.Hookmaw, at + new Vector3(s.Get("gx", -3), -2.5f, s.Get("gz", -7))));
            }
            void Ask(ClientCommand c) { c.Seq = ++asked; server.SubmitCommand(me, c); }
            void Step(bool gaveUp)
            {
                var p = server.State.Players[me];
                if (p.Life == LifeState.Alive && p.GrabbedBy == 0)
                {
                    var head = at; head.Y = OceanWaves.Height(at.X, at.Z, server.State.Time, server.State.Storm01) + 0.08f; var side = new Vector3(0.22f, 0, 0); var reach = new Vector3(0, -0.3f, 0.4f);
                    server.SubmitPose(me, new PlayerPose { Seq = ++poses, Head = head, HeadRot = Quaternion.Identity, HandL = head + reach - side, HandR = head + reach + side, HandLRot = Quaternion.Identity, HandRRot = Quaternion.Identity, Flags = PoseFlags.Swimming });
                }
                if (gaveUp) Ask(ClientCommand.GiveUp());
                server.Tick(Tick); server.DrainEvents(events);
                foreach (var e in events) if (e.Type == EventType.PlayerDied && e.A == me) { died = true; death = e; }
            }

            // First to find out when it happens, then again, watched.
            Start(); double when = -1; bool give = s.Get("giveup", 0) > 0;
            for (int i = 0; i < 30 * 90 && when < 0; i++) { events.Clear(); Step(give && i == 45); if (died) when = death.Time; }
            if (when < 0) throw new InvalidOperationException("Nothing killed them in ninety seconds.");
            Start(); events.Clear(); s.Now = when + after; int ticks = 0; while (server.State.Time < when - Before - Tick / 2) { events.Clear(); Step(give && ++ticks == 45); }

            Vector3 sunkFrom = default, eye = default, look = default; float surface = 0, floor = 0; bool watching = false; GameEvent pair = default;
            s.World.WindSpeed = server.State.WindSpeed; s.World.WindHeading = server.State.WindHeading; s.World.Storm01 = server.State.Storm01; s.World.Hour = server.State.Hour; s.Self = me;
            s.Run(Before + after, t =>
            {
                double now = when + after + t;
                while (server.State.Time < now - Tick / 2)
                {
                    events.Clear(); Step(give && ++ticks == 45);
                    s.World.Players[me] = server.State.Players[me]; s.World.Monsters.Clear(); foreach (var kv in server.State.Monsters) s.World.Monsters[kv.Key] = kv.Value;
                    if (s.Get("clear", 0) > 0 && (server.State.Players[me].LostLimbs & LimbFlags.Halved) != 0) s.World.Monsters.Clear();   // to see the halves by themselves
                    foreach (var e in events)
                    {
                        if (e.Type != EventType.PlayerBitten && e.Type != EventType.Swallowed && e.Type != EventType.PlayerDied && e.Type != EventType.CorpseBitten && e.Type != EventType.CorpseHeld && e.Type != EventType.CorpseHalved && e.Type != EventType.MonsterHit) continue;
                        s.Happens(e.Type, e.A, e.B, e.C, e.F, e.P, e.V, e.Seed);
                        if (e.A == me && e.Type == EventType.CorpseHalved) pair = e; if (e.A == me && e.Type == EventType.CorpseHalved) Console.WriteLine($"  ripped {e.Time - when:0.00} s after death, {(e.F > 0 ? "down the middle" : "at the waist")}");
                        if (e.A == me && e.Type == EventType.CorpseBitten && e.C != 0) s.Visor.Blood(0.12f); if (e.A == me && e.Type == EventType.CorpseHeld) s.Visor.Blood(0.10f); if (e.A == me && e.Type == EventType.CorpseHalved) s.Visor.Blood(0.35f);
                        if (e.A == me && e.Type == EventType.PlayerBitten) s.Visor.Blood(Math.Clamp(0.3f + e.F / 40, 0, 1));
                        if (e.A == me && e.Type == EventType.PlayerDied) { watching = true; var pose = server.State.Players[me].Pose; sunkFrom = e.P; floor = WorldGen.Height(sunkFrom.X, sunkFrom.Z) + Remains.OffFloor; surface = OceanWaves.Height(sunkFrom.X, sunkFrom.Z, server.State.Time, server.State.Storm01); Console.WriteLine($"  died of {e.Cause} at {when:0.0} s, sea {(e.C & GameEvent.Sea) != 0}, fed {(e.C & GameEvent.Fed) != 0}"); }
                    }
                }
                var player = server.State.Players[me];
                if (!watching) { eye = player.Pose.Head; look = eye + new Vector3(0, -0.4f, 1); s.Camera(eye, look, 90); return; }
                // Exactly what GameLoop.Watch does. From outside you see your own head too.
                s.Self = 0;
                var body = Remains.At(sunkFrom, surface, floor, (float)(now - when));
                eye = body + Vector3.Transform(new Vector3(0, 0, -Remains.Behind), Quaternion.Identity); float sea = OceanWaves.Height(eye.X, eye.Z, now, server.State.Storm01);
                eye.Y = MathF.Max(WorldGen.Height(eye.X, eye.Z) + 0.35f, MathF.Min(body.Y + 0.35f, sea - 0.4f));
                float share = Math.Clamp((float)(now - when) / 0.9f, 0, 1); if (s.Get("friend", 0) <= 0) eye = Vector3.Lerp(player.Life == LifeState.Alive ? eye : sunkFrom + new Vector3(0, SimTuning.BodyBelowHead, 0), eye, share * share * (3 - 2 * share)); look = body; s.Camera(eye, look, 90); s.Watches = (s.Get("friend", 0) <= 0 && s.Get("polite", 1) > 0, eye, body); s.Inside = Vector3.Distance(eye, server.State.Players[me].Pose.Head) < 0.34f ? me : (byte)0;
            });
            if (s.Get("friend", 0) > 0)
            {
                // Somebody swimming near by, who looks at the body and has no blood on their own lens.
                float turn = s.Get("turn", 90) * MathF.PI / 180, far = s.Get("far", 3.2f); var from = look + new Vector3(MathF.Sin(turn) * far, s.Get("up", 0.1f), MathF.Cos(turn) * far); float top = OceanWaves.Height(from.X, from.Z, when + after, server.State.Storm01);
                from.Y = MathF.Max(WorldGen.Height(from.X, from.Z) + 0.35f, MathF.Min(from.Y, top - 0.35f)); float deck = s.Get("deck", 0); if (deck > 0) { from.Y = top + deck; look.Y = surface; } s.NoVisor = true; s.Inside = 0; s.Camera(from, look, s.Get("fov", 80));
            }
            else s.Camera(eye, look, 90);
            if (s.Get("print", 0) > 0 && pair.B + pair.C > 0) foreach (var id in new[] { pair.B, pair.C }) if (server.State.Monsters.TryGetValue(id, out var mm)) Console.WriteLine($"  jaws {id}: {s.PartOf(mm, MonsterPart.MouthInside) - look} from the body, doing {mm.Action}");
            if (s.Get("print", 0) + s.Get("clear", 0) > 0) for (int i = 0; i < s.gore.ChunkCount; i++) { var c = s.gore.Chunks[i]; var n = Chum.Presentation.GoreMeshes.Names[c.Mesh]; if (n.Length > 11 && (n.EndsWith("upper") || n.EndsWith("lower") || n.EndsWith("left") || n.EndsWith("right"))) Console.WriteLine($"  {n} at {c.Position - look} from the body"); }
            var last = server.State.Players[me]; Console.WriteLine($"  {after:0.0} s after: lost {last.LostLimbs}, {server.State.Monsters.Count} monsters");
        }

        static void GoreDeath(Stage s)
        {
            s.World.Hour = s.Get("hour", 14.5f); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; s.World.Storm01 = 0.05f;
            var eye = new Vector3(60, -2.75f, -380); var f = Vector3.Normalize(new Vector3(0.35f, 0, 1)); var side = new Vector3(f.Z, 0, -f.X); var centre = eye + f * s.Get("near", 1.85f) + Vector3.UnitY * 0.95f;
            var victim = new PlayerState { Id = 2, Name = "Biscuit", FurColor = Ginger, Hunt = HuntPhase.Swarm, Life = LifeState.Dying, LifeChangedAt = s.Now - 2.1, Health = 0, LostLimbs = LimbFlags.LegLeft | LimbFlags.ArmRight };
            victim.Pose.Head = centre + Vector3.UnitY * 0.25f; victim.Pose.HeadRot = Swim(-f + side * 0.5f + Vector3.UnitY * 0.3f); victim.Pose.HandL = centre - side * 0.5f + Vector3.UnitY * 0.45f; victim.Pose.HandR = centre + side * 0.4f; victim.Pose.HandLRot = victim.Pose.HandRRot = Swim(Vector3.UnitY + f * 0.2f); victim.Pose.Flags = PoseFlags.Swimming | PoseFlags.HeadUnderwater; s.World.Players[2] = victim;
            victim.Wounds.Add(new WoundMark { Position = new Vector3(0.05f, 0.22f, 0.10f), Radius = 0.10f, Bornf = (float)s.Now - 1.5f }); victim.Wounds.Add(new WoundMark { Position = new Vector3(-0.08f, 0.32f, 0.06f), Radius = 0.07f, Bornf = (float)s.Now - 0.8f });
            var runs = new List<Action<float>>();
            void Jaw(float right, float up, float ahead, Vector3 heading, float scale, MonsterAction act, float speed, float bend, float roll) { var at = centre + f * ahead + side * right + Vector3.UnitY * up; var m = s.Monster(MonsterKind.Ripjaw, at, Swim(heading), scale, act); m.TargetPlayer = 2; m.ActionStart = s.Now - 0.28; runs.Add(Approach(m, at, heading, speed, bend, 0, roll)); }
            // One has the chest between its teeth and wrenches; the other has come up from below and hangs on a leg.
            Jaw(0.47f, 0.12f, 0.24f, -side * 0.80f - f * 0.55f - Vector3.UnitY * 0.10f, 1.05f, MonsterAction.Thrash, 0.45f, 1.1f, 0.75f);
            Jaw(-0.62f, -0.74f, 0.12f, side * 0.62f + f * 0.02f + Vector3.UnitY * 0.82f, 1.10f, MonsterAction.Thrash, 0.75f, -0.9f, -0.35f);
            Jaw(1.9f, 0.30f, 3.4f, -f * 0.5f - side * 0.8f - Vector3.UnitY * 0.05f, 1.2f, MonsterAction.Rush, 4, 0.5f, 0.1f);
            Jaw(-3.0f, 0.35f, 3.6f, side * 0.9f - f * 0.4f, 1.0f, MonsterAction.Circle, 3, 0.7f, 0.2f);
            bool leg = false, arm = false, gone = false; float after = s.Get("after", 1.25f); victim.LostLimbs = LimbFlags.None;
            s.Run(3f, t =>
            {
                foreach (var r in runs) r(t); if (t < -after && (int)((t + 5) * 60) % 20 == 0) s.Fx.Play(Chum.Presentation.FxBurst.Bubbles, victim.Pose.Head + f * -0.12f, Vector3.UnitY, 0.8f);
                if (!leg && t > -after - 0.75f) { leg = true; s.Happens(EventType.PlayerBitten, 2, 1, (int)LimbFlags.LegLeft, 30, centre - Vector3.UnitY * 0.25f, -side + Vector3.UnitY * 0.2f, 11); victim.LostLimbs |= LimbFlags.LegLeft; }
                if (!arm && t > -after - 0.40f) { arm = true; s.Happens(EventType.PlayerBitten, 2, 1, (int)LimbFlags.ArmRight, 30, centre + side * 0.25f + Vector3.UnitY * 0.1f, side + Vector3.UnitY * 0.4f, 12); victim.LostLimbs |= LimbFlags.ArmRight; }
                if (!gone && t > -after) { gone = true; s.Happens(EventType.PlayerDied, 2, 1, (int)DeathCause.Ripjaws, 0, centre, Vector3.UnitY * 0.2f, (uint)s.Get("seed", 21)); victim.Life = LifeState.Dead; }
            });

            s.Camera(eye, centre + Vector3.UnitY * 0.05f, 72);
        }

        /// <summary>Moves the clock to a flash of lightning that comes from about this direction.</summary>
        static void Bolt(Stage s, Vector3 from)
        {
            from = Vector3.Normalize(from); double best = s.Now; float score = -1;
            for (double t = 60; t < 3000; t += 0.05) { float b = Chum.Presentation.WorldLook.Lightning(t, 1, out var d); float v = b < 0.8f ? -1 : Vector3.Dot(d, from); if (v > score) { score = v; best = t; } }
            s.Now = best;
        }

        static void StormNight(Stage s)
        {
            s.World.Hour = s.Get("hour", 0.6f); s.World.WindSpeed = 17; s.World.WindHeading = 0.9f; s.World.Storm01 = 1; s.Now = s.Get("time", 100); s.CloudSeed = new Vector2(4, 4);
            float yaw = 0.9f; var r = s.Raft(new Vector3(60, 0, -380), yaw, CellKind.LogFloat, (0, 0), (1, 0), (0, 1), (1, 1)); s.Build(StructureKind.LanternPost, r, new Vector3(1.6f, 0, 1.6f), 0.3f, true); s.Build(StructureKind.Mast, r, new Vector3(0.7f, 0, 0.7f), 0, false, 0.12f); r.SailSet = 0.12f;
            var hugs = Aboard(s, r, 2, "Biscuit", Ginger, new Vector3(0.52f, 0, 0.34f), 0.45f, -0.35f, 0.60f); hugs.Pose.Flags = 0; hugs.Pose.GripL = hugs.Pose.GripR = 170; hugs.Pose.HandL = new Vector3(0.60f, 0.78f, 0.74f); hugs.Pose.HandLRot = Stage.Palm(new Vector3(0.75f, 0.35f, 0.5f), new Vector3(-0.6f, 0, 0.8f)); hugs.Pose.HandR = new Vector3(0.80f, 0.42f, 0.66f); hugs.Pose.HandRRot = Stage.Palm(new Vector3(-0.6f, 0.2f, 0.75f), new Vector3(0.8f, 0, 0.6f));
            var aims = Aboard(s, r, 3, "Kiwi", Honey, new Vector3(1.62f, 0, 0.10f), 0.25f, -0.45f); aims.Pose.Flags = 0; aims.HeldR = new ItemStack(ItemId.Harpoon); aims.Pose.HandR = new Vector3(1.96f, 0.70f, 0.02f); aims.Pose.HandRRot = Stage.Fist(false, new Vector3(0.0f, 0.62f, 1), new Vector3(0, 1, -0.6f)); aims.Pose.HandL = new Vector3(1.42f, 0.78f, 0.66f); aims.Pose.HandLRot = Stage.Palm(new Vector3(0, 0.55f, 1), new Vector3(-0.3f, 1, -0.5f));
            var shrinks = Aboard(s, r, 4, "Mango", Ash, new Vector3(-0.42f, 0, 0.62f), 0.75f, -0.30f, 0.46f); shrinks.Pose.Flags = PoseFlags.TouchLeft; shrinks.Pose.HandL = new Vector3(-0.72f, 0.035f, 0.50f); shrinks.Pose.HandLRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -0.3f); shrinks.Pose.HandR = new Vector3(-0.06f, 0.74f, 0.80f); shrinks.Pose.HandRRot = Stage.Palm(new Vector3(-0.35f, 1, 0.1f), new Vector3(-0.4f, 0, -1));
            r.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw); var f = Vector3.Transform(Vector3.UnitZ, r.Rotation); var side = Vector3.Transform(Vector3.UnitX, r.Rotation);
            Bolt(s, f * 0.9f + side * 0.6f); var levi = s.Monster(MonsterKind.Leviathan, r.Position + f * 11 + side * 1.5f + Vector3.UnitY * s.Get("rise", 8.5f), Swim(-f * 1.0f - Vector3.UnitY * 0.55f), 1, MonsterAction.Rush); levi.TargetRaft = r.Id; levi.Rage01 = 1; var end = levi.Position;
            Sail(s, r, yaw, Vector3.Zero, 3, t => { float u = Math.Clamp(1 + t / 2.6f, 0, 1); levi.Position = end + new Vector3(0, (u * (2 - u) - 1) * 13, 0) + f * (4 * (1 - u)) + side * (2.6f * MathF.Sin((1 - u) * 5.2f)); levi.Velocity = new Vector3(0, 3, 0) - f; levi.Rotation = Swim(-f * (0.2f + 0.8f * u) + Vector3.UnitY * (1 - 1.55f * u)); });
            for (int i = 0; i < 3; i++) s.Fx.Play(Chum.Presentation.FxBurst.BreachColumn, new Vector3(end.X, 0.3f, end.Z) + f * (2.9f - 0.5f * i) + side * (-1.8f + 1.5f * (i - 1)), Vector3.UnitY, 1.0f - 0.1f * i); s.Run(s.Get("wait", 0.50f));
            var eye = r.Position - f * 6.4f - side * 2.6f; eye.Y = MathF.Max(OceanWaves.Height(eye.X, eye.Z, s.Now, 1) + 1.1f, r.Position.Y + 0.9f); s.Camera(eye, r.Position + f * 4 + side * 0.6f + Vector3.UnitY * 4.3f, 66);
        }
    }
}
