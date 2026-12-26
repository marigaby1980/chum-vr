namespace Chum.Core
{
    /// <summary>What becomes of things that end up in the sea, and what the sea brings back.</summary>
    public static class LooseTable
    {
        /// <summary>Does it stay up in salt water?</summary>
        public static bool Floats(ItemId id)
        {
            switch (id)
            {
                case ItemId.Wood: case ItemId.PalmFiber: case ItemId.Coconut: case ItemId.SeaGrapes: case ItemId.RawMeat: case ItemId.Blubber: case ItemId.GlowGland:
                case ItemId.LeviathanHeart: case ItemId.Rope: case ItemId.Cloth: case ItemId.Plank: case ItemId.Paddle: case ItemId.Torch: case ItemId.WoodenSpear:
                case ItemId.BoneSpear: case ItemId.BoomCoconut: case ItemId.ChumBucket: case ItemId.CookedMeat: case ItemId.Bandage: case ItemId.HideSatchel:
                case ItemId.LeviathanPack: case ItemId.FloatVest: return true;
                default: return false;
            }
        }

        /// <summary>One thing flotsam may hold. Weight is how often it turns up compared to the others.</summary>
        public readonly struct Find
        {
            public readonly ItemId Id; public readonly int Min, Max, Weight;
            public Find(ItemId id, int min, int max, int weight) { Id = id; Min = min; Max = max; Weight = weight; }
        }

        public const int FindsMin = 2, FindsMax = 4; // different things in one crate or barrel

        public static readonly Find[] Crate =
        {
            new Find(ItemId.Plank, 3, 6, 10), new Find(ItemId.Rope, 2, 4, 10), new Find(ItemId.Cloth, 2, 3, 8), new Find(ItemId.Wood, 3, 6, 8), new Find(ItemId.Coconut, 1, 3, 6),
            new Find(ItemId.ScrapMetal, 2, 3, 6), new Find(ItemId.Bandage, 1, 2, 5), new Find(ItemId.Torch, 1, 1, 3), new Find(ItemId.Paddle, 1, 1, 2), new Find(ItemId.MetalIngot, 1, 2, 2),
        };

        public static readonly Find[] Barrel =
        {
            new Find(ItemId.ScrapMetal, 2, 5, 10), new Find(ItemId.SeaGrapes, 3, 6, 8), new Find(ItemId.CookedMeat, 1, 3, 6), new Find(ItemId.Blubber, 1, 3, 5), new Find(ItemId.Obsidian, 1, 3, 5),
            new Find(ItemId.Coconut, 2, 4, 5), new Find(ItemId.MetalIngot, 1, 3, 3), new Find(ItemId.BlastGel, 1, 2, 2), new Find(ItemId.ChumBucket, 1, 1, 2),
        };
    }
}
