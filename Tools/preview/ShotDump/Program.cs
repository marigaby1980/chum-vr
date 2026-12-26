using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace ShotDump
{
    // ShotDump <project> <shot> <output folder> <aspect> <desktop|quest> [name=value ...]
    static class Program
    {
        static int Main(string[] args)
        {
            if (args.Length < 1 || args[0] == "list") { Console.WriteLine(string.Join(" ", Shots.All.Keys)); return 0; }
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
            return 0;
        }
    }
}
