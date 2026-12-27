using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Chum.Core;

namespace Chum.Tests
{
    /// <summary>Every asset the code asks for by name. Free of Unity on purpose: Tools/dotnet/Game.Tests runs the same list against the files on disk.</summary>
    public static class AssetNames
    {
        static readonly string[] folders = { "Assets/Chum/Audio", "Assets/Chum/Game", "Assets/Chum/Voice", "Assets/Chum/Presentation/Ui" };

        public static List<string> Models()
        {
            var names = new List<string> { "ape", "chum_bag", "flotsam_crate", "flotsam_barrel" };
            names.AddRange(ItemTable.All.Select(i => i.Model)); names.AddRange(CellTable.All.SelectMany(c => new[] { c.Model, c.Model + "_damaged" })); names.AddRange(StructureTable.All.Select(s => s.Model)); names.AddRange(MonsterTable.All.Select(m => m.Model));
            foreach (var n in NodeTable.All) { names.AddRange(n.Models); names.Add(NodeTable.DepletedModel(n.Kind)); }
            names.AddRange(WorldGen.Props.Select(p => p.Model)); return names.Where(n => !string.IsNullOrEmpty(n) && n != "_damaged").Distinct().ToList();
        }

        /// <summary>Names handed to a sound call, whatever they look like.</summary>
        public static List<string> Sounds(string root) => Find(root, "(?:Sound|PlayHere|PlayOn|Play|Loop)\\((?:[^\"();]*\\? )?\"([a-z][a-z0-9_]+)\"");
        /// <summary>Everything written like_this in the game's own code is a sound, a model or an icon.</summary>
        public static List<string> Any(string root) => Find(root, "(?<!\\$)\"([a-z][a-z0-9]*(?:_[a-z0-9]+)+)\"");
        public static List<string> Icons(string root) => Any(root).Where(n => n.StartsWith("icon_", StringComparison.Ordinal)).ToList();

        static List<string> Find(string root, string pattern) => folders.SelectMany(f => Directory.GetFiles(Path.Combine(root, f), "*.cs", SearchOption.AllDirectories)).SelectMany(f => Regex.Matches(File.ReadAllText(f), pattern).Cast<Match>()).Select(m => m.Groups[1].Value).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
    }
}
