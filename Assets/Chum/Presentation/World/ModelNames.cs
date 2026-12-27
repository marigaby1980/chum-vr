using System.Collections.Generic;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>Every model file the game can ask for, so that all of them can be made ready before play begins. A test keeps the list in step with the files.</summary>
    public static class ModelNames
    {
        static readonly string[] others = { "ape", CreatureParts.Stumps, "chum_bag", "flotsam_crate", "flotsam_barrel", "board_pack", "build_wheel", "wrist_watch" };

        /// <summary>Things for the hand may have a plainer version for the boards; not all of them do.</summary>
        public static string Icon(string model) => model + "_icon";
        public static string Damaged(string model) => model + "_damaged";

        /// <summary>Each name once. A name that ends like <see cref="Icon"/> or <see cref="Damaged"/> may have no file, and so may the remains of a monster.</summary>
        public static List<string> All()
        {
            var names = new List<string>(); var known = new HashSet<string>(); void Add(string n) { if (!string.IsNullOrEmpty(n) && known.Add(n)) names.Add(n); }
            foreach (var n in others) Add(n);
            foreach (var p in WorldGen.Props) Add(p.Model);
            foreach (var n in NodeTable.All) { foreach (var m in n.Models) Add(m); Add(NodeTable.DepletedModel(n.Kind)); }
            foreach (var i in ItemTable.All) if (!string.IsNullOrEmpty(i.Model)) { Add(i.Model); Add(Icon(i.Model)); }
            foreach (var c in CellTable.All) if (!string.IsNullOrEmpty(c.Model)) { Add(c.Model); Add(Damaged(c.Model)); }
            foreach (var s in StructureTable.All) Add(s.Model); Add(StructureTable.Get(StructureKind.Idol).Model); // nobody can build that one
            foreach (var m in MonsterTable.All) if (!string.IsNullOrEmpty(m.Model)) { Add(m.Model); Add(CreatureParts.Carcass(m.Model)); Add(CreatureParts.Ribs(m.Model)); }
            foreach (var n in GoreMeshes.Names) Add(n);
            return names;
        }
    }
}
