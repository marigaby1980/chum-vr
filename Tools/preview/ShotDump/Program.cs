using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;

namespace ShotDump
{
    // ShotDump <project> <shot> <output folder> <aspect> <desktop|quest> [name=value ...]
    static class Program
    {
        static int Main(string[] args)
        {
            if (args.Length < 1 || args[0] == "list") { Console.WriteLine(string.Join(" ", Shots.All.Keys)); return 0; }
            if (args[0] == "depth") { for (int z = 240; z >= -480; z -= 60) { Console.Write($"{z,5}:"); for (int x = -480; x <= 480; x += 80) Console.Write($"{-Chum.Core.WorldGen.Height(x, z),5:0}"); Console.WriteLine(); } return 0; }
            var clock = Stopwatch.StartNew();
            string project = args[0], shot = args[1], folder = args[2]; float aspect = float.Parse(args[3]); bool desktop = args[4] != "quest";
            var tweak = args.Skip(5).Select(a => a.Split('=')).ToDictionary(a => a[0], a => float.Parse(a[1]));
            if (!Shots.All.TryGetValue(shot, out var build) && !Shots.Extra.TryGetValue(shot, out build)) { Console.Error.WriteLine("no such shot: " + shot); return 2; }
            var stage = new Stage(project, desktop, aspect, tweak);
            build(stage);
            stage.Finish();
            stage.Out.Save(folder);
            var o = stage.Out;
            Console.WriteLine($"{shot}: {o.Batches} draws, {o.Triangles / 1000}k triangles, {clock.ElapsedMilliseconds} ms" + (o.Missing.Count > 0 ? "; missing: " + string.Join(", ", o.Missing) : ""));
            var d = stage.Look.LightDirection; Console.WriteLine($"  light bearing {MathF.Atan2(d.X, d.Z) * 57.3f:0} up {MathF.Asin(d.Y) * 57.3f:0}, water {-Chum.Core.WorldGen.Height(stage.Eye.X, stage.Eye.Z):0.0} m deep at the eye, waves {Chum.Core.OceanWaves.Height(stage.Eye.X, stage.Eye.Z, stage.Now, stage.World.Storm01):0.00}");
            return 0;
        }
    }
}
