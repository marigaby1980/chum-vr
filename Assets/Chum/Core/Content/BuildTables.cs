using System.Collections.Generic;

namespace Chum.Core
{
    /// <summary>Raft cells. The cost of PlankDeck and IronHull is the cost of upgrading the cell below them.</summary>
    public static class CellTable
    {
        static readonly CellDef[] all =
        {
            new CellDef { Kind = CellKind.LogFloat, Name = "Log Float", Blurb = "Four logs and a lot of optimism.", Model = "raft_log_float",
                Cost = new[] { new Ingredient(ItemId.Wood, 4), new Ingredient(ItemId.Rope, 2) }, MaxHealth = 100, Buoyancy = 160, Mass = 45 },
            new CellDef { Kind = CellKind.PlankDeck, Name = "Plank Deck", Blurb = "A floor. Fancy apes have floors.", Model = "raft_plank_deck",
                Cost = new[] { new Ingredient(ItemId.Plank, 4), new Ingredient(ItemId.Rope, 1) }, MaxHealth = 180, Buoyancy = 170, Mass = 60 },
            new CellDef { Kind = CellKind.IronHull, Name = "Iron Hull", Blurb = "Teeth hate it. Rust adores it.", Model = "raft_iron_hull",
                Cost = new[] { new Ingredient(ItemId.MetalIngot, 2), new Ingredient(ItemId.Plank, 2) }, MaxHealth = 420, Buoyancy = 190, Mass = 95 },
        };

        public static IReadOnlyList<CellDef> All => all;
        public static CellDef Get(CellKind kind) { int i = (int)kind - 1; return (uint)i < (uint)all.Length ? all[i] : null; }

        /// <summary>What hammering on this cell turns it into next; null when it is already the best.</summary>
        public static CellDef NextUpgrade(CellKind kind) => kind == CellKind.None ? null : Get(kind + 1);
    }

    public static class StructureTable
    {
        static readonly StructureDef[] all = Build();
        static readonly StructureDef[] byKind = Index();

        /// <summary>Everything that can be built, in the order the build wheel should offer it. The Idol is not in here.</summary>
        public static IReadOnlyList<StructureDef> All => all;

        /// <summary>Null for None and unknown kinds. The Idol has a def (it is in the world) but an empty cost.</summary>
        public static StructureDef Get(StructureKind kind) { int i = (int)kind; return i < byKind.Length ? byKind[i] : null; }

        static StructureDef[] Index()
        {
            var t = new StructureDef[(int)StructureKind.Idol + 1];
            foreach (var d in all) t[(int)d.Kind] = d;
            t[(int)StructureKind.Idol] = new StructureDef
            {
                Kind = StructureKind.Idol, Name = "The Idol", Blurb = "It wants the heart. It has been very patient.", Model = "st_idol", Cost = System.Array.Empty<Ingredient>(),
                Snap = StructureSnap.CellCenter, OnLand = true, MaxHealth = 100000, Mass = 900,
            };
            return t;
        }

        static StructureDef[] Build() => new[]
        {
            S(StructureKind.Campfire, "Campfire", "Cooks meat. Dries fur. Starts stories.", "st_campfire", 60, StructureSnap.CellCenter, true, true, 40, In(ItemId.Stone, 5), In(ItemId.Wood, 3)).As(Station.Campfire),
            S(StructureKind.Workbench, "Workbench", "Four legs and a plan. Ahead of you on both counts.", "st_workbench", 120, StructureSnap.CellCenter, true, true, 45, In(ItemId.Wood, 8), In(ItemId.Stone, 4), In(ItemId.Rope, 2)).As(Station.Workbench),
            S(StructureKind.Forge, "Forge", "Eats logs, spits metal, judges nobody.", "st_forge", 200, StructureSnap.CellCenter, true, true, 110, In(ItemId.Stone, 14), In(ItemId.ScrapMetal, 4), In(ItemId.Hide, 2)).As(Station.Forge),
            S(StructureKind.StashChest, "Stash Chest", "No lock. It is a trust exercise.", "st_stash_chest", 120, StructureSnap.CellCenter, true, true, 30, In(ItemId.Wood, 8), In(ItemId.Rope, 2)).Holding(Tuning.StashSlots),
            S(StructureKind.Mast, "Mast", "Pull the rope, become a sailor.", "st_mast", 140, StructureSnap.CellCenter, false, true, 40, In(ItemId.Wood, 6), In(ItemId.Cloth, 4), In(ItemId.Rope, 4)),
            S(StructureKind.Rudder, "Rudder", "Points the raft. Accepts no blame.", "st_rudder", 80, StructureSnap.CellEdge, false, true, 14, In(ItemId.Wood, 4), In(ItemId.Rope, 2)),
            S(StructureKind.Anchor, "Anchor", "A rock with a career.", "st_anchor", 100, StructureSnap.CellEdge, false, true, 28, In(ItemId.Stone, 5), In(ItemId.Rope, 5)),
            S(StructureKind.Railing, "Railing", "For apes who enjoy being dry.", "st_railing", 50, StructureSnap.CellEdge, false, true, 6, In(ItemId.Wood, 2), In(ItemId.Rope, 1)),
            S(StructureKind.WallPanel, "Wall Panel", "What you cannot see can still smell you.", "st_wall_panel", 120, StructureSnap.CellEdge, true, true, 12, In(ItemId.Plank, 4)),
            S(StructureKind.Ladder, "Ladder", "The most important four rungs you will ever build.", "st_ladder", 60, StructureSnap.CellEdge, false, true, 8, In(ItemId.Wood, 3), In(ItemId.Rope, 2)),
            S(StructureKind.Ballista, "Ballista", "For when the fish is bigger than the boat.", "st_ballista", 160, StructureSnap.CellCenter, false, true, 60, In(ItemId.Plank, 6), In(ItemId.MetalIngot, 3), In(ItemId.Rope, 6), In(ItemId.Bone, 4)),
            S(StructureKind.SpikeRam, "Spike Ram", "Bites back.", "st_spike_ram", 120, StructureSnap.CellEdge, false, true, 18, In(ItemId.Bone, 5), In(ItemId.Wood, 3), In(ItemId.Rope, 2)),
            S(StructureKind.LanternPost, "Lantern Post", "Lights your way home. Lights you up, too.", "st_lantern_post", 60, StructureSnap.CellCenter, true, true, 10, In(ItemId.Wood, 2), In(ItemId.Rope, 1), In(ItemId.GlowGland, 1)),
            S(StructureKind.RainCatcher, "Rain Catcher", "Drinks the sky so you can.", "st_rain_catcher", 60, StructureSnap.CellCenter, true, true, 18, In(ItemId.Cloth, 4), In(ItemId.Wood, 4), In(ItemId.Coconut, 2)),
        };

        static Ingredient In(ItemId id, int count) => new Ingredient(id, count);

        static StructureDef S(StructureKind kind, string name, string blurb, string model, float hp, StructureSnap snap, bool land, bool raft, float mass, params Ingredient[] cost) => new StructureDef
        { Kind = kind, Name = name, Blurb = blurb, Model = model, Cost = cost, Snap = snap, OnLand = land, OnRaft = raft, MaxHealth = hp, Mass = mass };

        static StructureDef As(this StructureDef d, Station s) { d.Station = s; return d; }
        static StructureDef Holding(this StructureDef d, int slots) { d.ContainerSlots = slots; return d; }
    }
}
