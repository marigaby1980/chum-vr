using System;
using System.Collections.Generic;

namespace Chum.Core
{
    /// <summary>
    /// Things that grow on or wash up on the island. For hand-pulled nodes Health counts pulls and YieldPerStage is what one
    /// pull gives; for the rest Health is tool damage and YieldPerStage is granted at each quarter lost.
    /// </summary>
    public static class NodeTable
    {
        static readonly Ingredient[] Nothing = Array.Empty<Ingredient>();
        static readonly NodeDef[] all = Build();

        public static IReadOnlyList<NodeDef> All => all;
        /// <summary>Null for None and unknown kinds.</summary>
        public static NodeDef Get(NodeKind kind) { int i = (int)kind - 1; return (uint)i < (uint)all.Length ? all[i] : null; }

        public static bool IsHandPulled(NodeKind kind) { var d = Get(kind); return d != null && d.Needs == ToolClass.None; }

        /// <summary>Coconuts one palm carries between regrowths.</summary>
        public const int CoconutsPerPalm = 2;

        /// <summary>What stands there once the node is used up; null when nothing is left.</summary>
        public static string DepletedModel(NodeKind kind)
        {
            switch (kind)
            {
                case NodeKind.PalmTree: return "palm_stump";
                case NodeKind.FiberBush: return "bush_fiber_bare";
                case NodeKind.GrapeBush: return "bush_grape_bare";
                default: return null;
            }
        }

        static NodeDef[] Build() => new[]
        {
            N(NodeKind.PalmTree, "Palm", ToolClass.Chop, 60, 300, 0.30f, 7.5f, In(ItemId.Wood, 1), new[] { new Ingredient(ItemId.Wood, 3), new Ingredient(ItemId.PalmFiber, 3) }, "palm_a", "palm_b", "palm_c"),
            N(NodeKind.YoungPalm, "Young Palm", ToolClass.Chop, 25, 180, 0.18f, 2.4f, Nothing, new[] { new Ingredient(ItemId.Wood, 2), new Ingredient(ItemId.PalmFiber, 3) }, "palm_young"),
            N(NodeKind.FiberBush, "Fiber Bush", ToolClass.None, 3, 90, 0.70f, 1.0f, In(ItemId.PalmFiber, 2), Nothing, "bush_fiber"),
            N(NodeKind.GrapeBush, "Sea Grape Bush", ToolClass.None, 3, 120, 0.80f, 1.1f, In(ItemId.SeaGrapes, 2), In(ItemId.PalmFiber, 1), "bush_grape"),
            N(NodeKind.Boulder, "Boulder", ToolClass.Mine, 90, 300, 0.95f, 1.3f, In(ItemId.Stone, 2), In(ItemId.Stone, 3), "boulder_a", "boulder_b", "boulder_c"),
            N(NodeKind.StonePile, "Loose Stones", ToolClass.None, 2, 120, 0.55f, 0.4f, In(ItemId.Stone, 2), Nothing, "stone_pile"),
            N(NodeKind.DriftwoodPile, "Driftwood", ToolClass.None, 3, 120, 0.90f, 0.5f, In(ItemId.Wood, 2), Nothing, "driftwood_pile"),
            N(NodeKind.ObsidianVein, "Obsidian Vein", ToolClass.Mine, 120, 420, 0.75f, 1.3f, In(ItemId.Obsidian, 1), In(ItemId.Obsidian, 3), "obsidian_vein"),
            N(NodeKind.ScrapHeap, "Scrap Heap", ToolClass.Mine | ToolClass.Chop, 80, 420, 1.0f, 1.0f, In(ItemId.ScrapMetal, 1), new[] { new Ingredient(ItemId.ScrapMetal, 2), new Ingredient(ItemId.Rope, 1) }, "scrap_heap"),
            N(NodeKind.BonePile, "Bone Pile", ToolClass.None, 4, 240, 0.80f, 0.6f, In(ItemId.Bone, 2), Nothing, "bone_pile"),
        };

        static Ingredient[] In(ItemId id, int count) => new[] { new Ingredient(id, count) };

        static NodeDef N(NodeKind kind, string name, ToolClass needs, float health, float regrow, float radius, float height, Ingredient[] stage, Ingredient[] end, params string[] models) => new NodeDef
        { Kind = kind, Name = name, Needs = needs, Health = health, RegrowSeconds = regrow, Radius = radius, Height = height, YieldPerStage = stage, YieldOnBreak = end, Models = models };
    }
}
