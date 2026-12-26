using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace ShotDump
{
    /// <summary>The pictures the project is judged by. Each one is a plausible moment of play, set up as plain world state.</summary>
    static class Shots
    {
        public static readonly Dictionary<string, Action<Stage>> All = new Dictionary<string, Action<Stage>> { ["beach_day"] = BeachDay };

        /// <summary>For looking round while building: the camera and the weather come from the command line.</summary>
        public static readonly Dictionary<string, Action<Stage>> Extra = new Dictionary<string, Action<Stage>> { ["free"] = Free };

        static void Free(Stage s)
        {
            s.World.Hour = s.Get("hour", 9); s.World.WindSpeed = s.Get("wind", 5); s.World.WindHeading = 0.4f; s.World.Storm01 = s.Get("storm", 0); s.Now = s.Get("time", 100);
            s.Camera(new Vector3(s.Get("x", 0), s.Get("y", 1.2f), s.Get("z", -100)), new Vector3(s.Get("ax", 0), s.Get("ay", 0), s.Get("az", -200)), 64);
        }

        static Vector3 OnGround(float x, float z, float above = 0) => new Vector3(x, WorldGen.Height(x, z) + above, z);

        const uint Ginger = 0xFFB5651D, Cocoa = 0xFF6B4226, Ash = 0xFF8D8D92, Honey = 0xFFD9A441, Night = 0xFF3A3A44, Sage = 0xFF7D8F5A;

        static void Camp(Stage s)
        {
            s.Build(StructureKind.Campfire, null, OnGround(-1.5f, -85.5f), 0.4f, true, 200);
            s.Build(StructureKind.StashChest, null, OnGround(-8.2f, -79.0f), 2.4f);
            s.Build(StructureKind.Workbench, null, OnGround(6.8f, -80.2f), -2.3f);
        }

        static void SessionBoardAt(Stage s)
        {
#if UI
            // Where the camp mast carries it, see WorldGen.Placement.
            foreach (var p in WorldGen.Props)
            {
                if (p.Model != "camp_mast") continue;
                var m = s.Model("camp_mast"); var local = new Vector3(0, 1.55f, -0.12f); if (m != null) { int n = m.Find("board"); if (n >= 0) local = m.Nodes[n].ToModel.Translation; }
                var facing = p.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
                var view = new Chum.Presentation.SessionView { OnlineReady = true, Headset = true, Solo = false, IsHost = true, Code = "K7QWPD" };
                string[] names = { "Mango", "Biscuit", "Kiwi" }; for (int i = 0; i < 3; i++) view.Crew.Add(new Chum.Presentation.SessionView.Row { Id = (byte)(i + 1), Name = names[i], Fur = new[] { Ginger, Ash, Honey }[i], Loudness = i == 1 ? 0.6f : 0 });
                s.Board(p.Position + Vector3.Transform(local * p.Scale, p.Rotation) - Vector3.Transform(Vector3.UnitZ, facing) * 0.05f, facing, Chum.Presentation.SessionBoard.Scale, (painter, list) =>
                    new Chum.Presentation.SessionBoard(new Chum.Presentation.PlayerSettings { Name = "Mango" }).Draw(painter, list, default, view));
            }
#endif
        }

        static void BeachDay(Stage s)
        {
            s.World.Hour = s.Get("hour", 9.0f); s.World.WindSpeed = 5; s.World.WindHeading = 0.4f; s.World.Storm01 = s.Get("storm", 0);
            s.Camera(OnGround(-6.5f, -94.5f, 0.95f), new Vector3(9, 1.2f, -93), 62);
            Camp(s); SessionBoardAt(s);
            var a = s.Ape(2, "Biscuit", Ash, OnGround(-3.2f, -92.6f), 2.6f); var b = s.Ape(3, "Kiwi", Honey, OnGround(-1.0f, -96.0f), -1.9f);
            b.Pose.HandR = b.Pose.Head + new Vector3(-0.25f, 0.45f, -0.35f); b.Pose.HandRRot = Stage.Palm(Vector3.UnitY, new Vector3(0.7f, 0, 0.6f));
            s.Run(1.5f);
        }
    }
}
