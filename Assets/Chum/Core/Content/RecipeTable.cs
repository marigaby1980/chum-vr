using System.Collections.Generic;

namespace Chum.Core
{
    /// <summary>Every recipe. Ids go into save files and the known-recipes set, so append, never renumber.</summary>
    public static class RecipeTable
    {
        static readonly RecipeDef[] all = Build();
        static readonly RecipeDef[] byId = Index(all);

        public static IReadOnlyList<RecipeDef> All => all;

        /// <summary>The recipe, or null when there is no such id.</summary>
        public static RecipeDef Get(ushort id) => id < byId.Length ? byId[id] : null;

        /// <summary>What clapping these two items together makes, in either order; null when nothing.</summary>
        public static RecipeDef FindSmash(ItemId a, ItemId b)
        {
            if (a == ItemId.None || b == ItemId.None) return null;
            foreach (var r in all)
                if (r.SmashA != ItemId.None && ((r.SmashA == a && r.SmashB == b) || (r.SmashA == b && r.SmashB == a))) return r;
            return null;
        }

        static RecipeDef[] Index(RecipeDef[] defs)
        {
            int max = 0;
            foreach (var d in defs) if (d.Id > max) max = d.Id;
            var t = new RecipeDef[max + 1];
            foreach (var d in defs) t[d.Id] = d;
            return t;
        }

        static RecipeDef[] Build() => new[]
        {
            R(1, ItemId.Rope, 1, Station.None, 1.5f, RecipeCategory.Materials, 0, ItemId.PalmFiber, In(ItemId.PalmFiber, 3)).Smash(ItemId.PalmFiber, ItemId.PalmFiber),
            R(2, ItemId.StoneAxe, 1, Station.None, 2, RecipeCategory.Tools, 0, ItemId.Stone, In(ItemId.Wood, 1), In(ItemId.Stone, 1), In(ItemId.PalmFiber, 2)).Smash(ItemId.Wood, ItemId.Stone),
            R(3, ItemId.StonePick, 1, Station.None, 2.5f, RecipeCategory.Tools, 0, ItemId.Stone, In(ItemId.Wood, 1), In(ItemId.Stone, 2), In(ItemId.Rope, 1)).Smash(ItemId.Stone, ItemId.Rope),
            R(4, ItemId.BuildersHammer, 1, Station.None, 2.5f, RecipeCategory.Tools, 0, ItemId.Rope, In(ItemId.Wood, 2), In(ItemId.Stone, 1), In(ItemId.Rope, 1)).Smash(ItemId.Wood, ItemId.Wood),
            R(5, ItemId.Torch, 1, Station.None, 1.5f, RecipeCategory.Survival, 0, ItemId.Wood, In(ItemId.Wood, 1), In(ItemId.PalmFiber, 2)).Smash(ItemId.Wood, ItemId.PalmFiber),
            R(6, ItemId.WoodenSpear, 1, Station.None, 2, RecipeCategory.Weapons, 0, ItemId.Rope, In(ItemId.Wood, 2), In(ItemId.Rope, 1)).Smash(ItemId.Wood, ItemId.Rope),
            R(7, ItemId.Cloth, 1, Station.None, 2.5f, RecipeCategory.Materials, 0, ItemId.PalmFiber, In(ItemId.PalmFiber, 5)),
            R(8, ItemId.Bandage, 2, Station.None, 2, RecipeCategory.Survival, 0, ItemId.SeaGrapes, In(ItemId.Cloth, 1), In(ItemId.SeaGrapes, 2)).Smash(ItemId.Cloth, ItemId.SeaGrapes),
            R(9, ItemId.Paddle, 1, Station.None, 2.5f, RecipeCategory.Tools, 0, ItemId.Rope, In(ItemId.Wood, 3), In(ItemId.Rope, 1)),
            R(10, ItemId.ChumBucket, 1, Station.None, 2, RecipeCategory.Weapons, 1, ItemId.RawMeat, In(ItemId.Wood, 2), In(ItemId.RawMeat, 3)).Smash(ItemId.Wood, ItemId.RawMeat),
            R(11, ItemId.CookedMeat, 1, Station.Campfire, 6, RecipeCategory.Survival, 0, ItemId.RawMeat, In(ItemId.RawMeat, 1)),
            R(12, ItemId.RegrowthStew, 1, Station.Campfire, 12, RecipeCategory.Survival, 2, ItemId.GlowGland, In(ItemId.GlowGland, 1), In(ItemId.CookedMeat, 2), In(ItemId.Coconut, 1)),
            R(13, ItemId.BlastGel, 2, Station.Campfire, 8, RecipeCategory.Materials, 2, ItemId.Blubber, In(ItemId.Blubber, 2), In(ItemId.Obsidian, 1)),
            R(14, ItemId.Plank, 2, Station.Workbench, 1.5f, RecipeCategory.Materials, 1, ItemId.Wood, In(ItemId.Wood, 1)),
            R(15, ItemId.BoneKnife, 1, Station.None, 2.5f, RecipeCategory.Tools, 1, ItemId.Bone, In(ItemId.Bone, 2), In(ItemId.Rope, 1)).Smash(ItemId.Bone, ItemId.Rope),
            R(16, ItemId.BoneSpear, 1, Station.Workbench, 4, RecipeCategory.Weapons, 1, ItemId.RipjawTooth, In(ItemId.Wood, 2), In(ItemId.Bone, 2), In(ItemId.RipjawTooth, 3), In(ItemId.Rope, 1)),
            R(17, ItemId.Harpoon, 1, Station.Workbench, 5, RecipeCategory.Weapons, 1, ItemId.RipjawTooth, In(ItemId.Wood, 2), In(ItemId.Bone, 1), In(ItemId.RipjawTooth, 4), In(ItemId.Rope, 4)),
            R(18, ItemId.GrappleHook, 1, Station.Workbench, 5, RecipeCategory.Tools, 1, ItemId.Bone, In(ItemId.Bone, 3), In(ItemId.Rope, 5)),
            R(19, ItemId.HideSatchel, 1, Station.Workbench, 6, RecipeCategory.Gear, 1, ItemId.Hide, In(ItemId.Hide, 4), In(ItemId.Rope, 3)),
            R(20, ItemId.BoneArmor, 1, Station.Workbench, 8, RecipeCategory.Gear, 2, ItemId.Bone, In(ItemId.Bone, 8), In(ItemId.Hide, 3), In(ItemId.Rope, 3)),
            R(21, ItemId.FloatVest, 1, Station.Workbench, 6, RecipeCategory.Gear, 2, ItemId.Blubber, In(ItemId.Blubber, 4), In(ItemId.Hide, 2), In(ItemId.Rope, 2)),
            R(22, ItemId.BoomCoconut, 2, Station.Workbench, 4, RecipeCategory.Weapons, 2, ItemId.BlastGel, In(ItemId.Coconut, 2), In(ItemId.BlastGel, 1), In(ItemId.Rope, 1)).Smash(ItemId.Coconut, ItemId.BlastGel),
            R(23, ItemId.Lantern, 1, Station.Workbench, 4, RecipeCategory.Survival, 2, ItemId.GlowGland, In(ItemId.GlowGland, 1), In(ItemId.ScrapMetal, 1), In(ItemId.Rope, 1)),
            R(24, ItemId.MetalIngot, 1, Station.Forge, 5, RecipeCategory.Materials, 2, ItemId.ScrapMetal, In(ItemId.ScrapMetal, 2)),
            R(25, ItemId.IronAxe, 1, Station.Forge, 6, RecipeCategory.Tools, 2, ItemId.MetalIngot, In(ItemId.MetalIngot, 2), In(ItemId.Wood, 2), In(ItemId.Rope, 1)),
            R(26, ItemId.IronPick, 1, Station.Forge, 6, RecipeCategory.Tools, 2, ItemId.MetalIngot, In(ItemId.MetalIngot, 2), In(ItemId.Wood, 2), In(ItemId.Rope, 1)),
            R(27, ItemId.IronHarpoon, 1, Station.Forge, 8, RecipeCategory.Weapons, 2, ItemId.MetalIngot, In(ItemId.MetalIngot, 2), In(ItemId.Wood, 2), In(ItemId.Obsidian, 2), In(ItemId.Rope, 5)),
            R(28, ItemId.BallistaBolt, 4, Station.Forge, 5, RecipeCategory.Weapons, 2, ItemId.MetalIngot, In(ItemId.MetalIngot, 1), In(ItemId.Wood, 2)),
            R(29, ItemId.FangBlade, 1, Station.Forge, 10, RecipeCategory.Weapons, 3, ItemId.LeviathanFang, In(ItemId.LeviathanFang, 1), In(ItemId.MetalIngot, 2), In(ItemId.Hide, 2)),
            R(30, ItemId.LeviathanPack, 1, Station.Workbench, 10, RecipeCategory.Gear, 3, ItemId.LeviathanScale, In(ItemId.LeviathanScale, 4), In(ItemId.HideSatchel, 1), In(ItemId.Rope, 4)),
        };

        static Ingredient In(ItemId id, int count) => new Ingredient(id, count);

        static RecipeDef R(ushort id, ItemId output, int count, Station station, float seconds, RecipeCategory cat, int tier, ItemId learnedFrom, params Ingredient[] inputs) => new RecipeDef
        { Id = id, Output = output, OutputCount = count, Station = station, Seconds = seconds, Category = cat, Tier = tier, UnlockedBy = learnedFrom, Inputs = inputs };

        static RecipeDef Smash(this RecipeDef r, ItemId a, ItemId b) { r.SmashA = a; r.SmashB = b; return r; }
    }
}
