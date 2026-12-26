using System.Collections.Generic;

namespace Chum.Core
{
    /// <summary>Every item in the game. Numbers come from Docs/DESIGN.md, model names from Docs/ASSETS.md.</summary>
    public static class ItemTable
    {
        static readonly ItemDef[] all = Build();
        static readonly ItemDef[] byId = Index(all);

        public static IReadOnlyList<ItemDef> All => all;

        /// <summary>The definition, or null for None and for ids that do not exist (which a hostile client may send).</summary>
        public static ItemDef Get(ItemId id) { int i = (int)id; return (uint)i < (uint)byId.Length ? byId[i] : null; }

        static ItemDef[] Index(ItemDef[] defs)
        {
            int max = 0;
            foreach (var d in defs) if ((int)d.Id > max) max = (int)d.Id;
            var t = new ItemDef[max + 1];
            foreach (var d in defs) t[(int)d.Id] = d;
            return t;
        }

        const ToolClass Tether = ToolClass.Throwable | ToolClass.Tethered;

        static ItemDef[] Build() => new[]
        {
            // Raw materials
            Raw(ItemId.Wood, "Wood", "Floats, burns, splinters. The whole package.", 20, 1.0f, "item_wood", fuel: 40),
            Raw(ItemId.PalmFiber, "Palm Fiber", "Hair of the palm. Twists into rope if you believe in it.", 40, 0.1f, "item_palm_fiber", fuel: 6),
            Raw(ItemId.Stone, "Stone", "The original multi-tool.", 20, 1.2f, "item_stone"),
            new ItemDef { Id = ItemId.Coconut, Name = "Coconut", Blurb = "Lunch that fights back.", Category = ItemCategory.Food, MaxStack = 8, Weight = 0.8f,
                Use = UseKind.Drink, Food = 8, Water = 30, MeleeDamage = 3, ThrowDamage = 5, Tool = ToolClass.Throwable, Model = "item_coconut" },
            new ItemDef { Id = ItemId.SeaGrapes, Name = "Sea Grapes", Blurb = "Salty little eyeballs. Full of vitamins, probably.", Category = ItemCategory.Food, MaxStack = 20, Weight = 0.1f,
                Use = UseKind.Eat, Food = 6, Water = 8, Model = "item_sea_grapes" },
            Raw(ItemId.Obsidian, "Obsidian", "Volcano glass. Sharper than you are.", 20, 0.6f, "item_obsidian"),
            Raw(ItemId.ScrapMetal, "Scrap Metal", "Used to be a ship. Used to be a good ship.", 20, 1.4f, "item_scrap_metal"),
            new ItemDef { Id = ItemId.RawMeat, Name = "Raw Meat", Blurb = "Smells like dinner. So do you.", Category = ItemCategory.Food, MaxStack = 12, Weight = 0.7f,
                Use = UseKind.Eat, Food = 10, Heal = -6, Tool = ToolClass.Bait | ToolClass.Throwable, MeleeDamage = 1, ThrowDamage = 1, Model = "item_raw_meat" },
            Raw(ItemId.Bone, "Bone", "Someone was using this.", 20, 0.5f, "item_bone"),
            Raw(ItemId.Hide, "Hide", "Tough, greasy, still slightly annoyed.", 12, 0.6f, "item_hide"),
            Raw(ItemId.RipjawTooth, "Ripjaw Tooth", "Better in your pocket than your leg.", 30, 0.1f, "item_ripjaw_tooth"),
            Raw(ItemId.Blubber, "Blubber", "Burns for ages. Wobbles for longer.", 12, 0.8f, "item_blubber", fuel: 120),
            new ItemDef { Id = ItemId.GlowGland, Name = "Glow Gland", Blurb = "Warm, bright, and humming something.", Category = ItemCategory.Material, MaxStack = 5, Weight = 0.4f,
                Tool = ToolClass.Light, MeleeDamage = 1, ThrowDamage = 1, Model = "item_glow_gland" },
            Raw(ItemId.LeviathanScale, "Leviathan Scale", "A dinner plate from something that eats dinner plates.", 10, 1.0f, "item_leviathan_scale"),
            Raw(ItemId.LeviathanFang, "Leviathan Fang", "There were more. There are always more.", 4, 1.5f, "item_leviathan_fang"),
            Raw(ItemId.LeviathanHeart, "Leviathan Heart", "Still beating. Nobody wants to discuss it.", 1, 6.0f, "item_leviathan_heart"),

            // Components
            Part(ItemId.Rope, "Rope", "Holds the raft together. No pressure.", 20, 0.2f, "item_rope"),
            Part(ItemId.Cloth, "Cloth", "Woven palm. Sail, bandage, regrettable trousers.", 10, 0.2f, "item_cloth"),
            Part(ItemId.Plank, "Plank", "Wood that has been told to behave.", 20, 0.6f, "item_plank"),
            Part(ItemId.MetalIngot, "Metal Ingot", "Shipwreck, concentrated.", 10, 1.5f, "item_metal_ingot"),
            Part(ItemId.BlastGel, "Blast Gel", "Do not shake. Do not warm. Do not sneeze.", 10, 0.4f, "item_blast_gel"),

            // Tools
            Gear(ItemId.StoneAxe, "Stone Axe", "Rock on a stick. A worthy sequel to rock.", ItemCategory.Tool, 1.6f, 60, ToolClass.Chop | ToolClass.Slash, 1, 14, 10, .42f, "item_stone_axe"),
            Gear(ItemId.StonePick, "Stone Pick", "A rock for hitting rocks. They take it personally.", ItemCategory.Tool, 1.8f, 60, ToolClass.Mine | ToolClass.Stab, 1, 10, 8, .42f, "item_stone_pick"),
            Gear(ItemId.BuildersHammer, "Builder's Hammer", "Every problem looks like a raft.", ItemCategory.Tool, 1.4f, 0, ToolClass.Build, 1, 8, 6, .36f, "item_builders_hammer"),
            Gear(ItemId.BoneKnife, "Bone Knife", "Turns sea monsters into groceries.", ItemCategory.Tool, 0.5f, 90, ToolClass.Butcher | ToolClass.Stab | ToolClass.Slash, 2, 16, 12, .28f, "item_bone_knife"),
            Gear(ItemId.IronAxe, "Iron Axe", "The palms have started warning each other.", ItemCategory.Tool, 2.2f, 220, ToolClass.Chop | ToolClass.Slash, 2.2f, 26, 16, .48f, "item_iron_axe"),
            Gear(ItemId.IronPick, "Iron Pick", "Mountains are just slow gravel.", ItemCategory.Tool, 2.4f, 220, ToolClass.Mine | ToolClass.Stab, 2.2f, 18, 12, .48f, "item_iron_pick"),
            Gear(ItemId.Paddle, "Paddle", "The engine is you.", ItemCategory.Tool, 1.2f, 0, ToolClass.Paddle, 1, 9, 6, .95f, "item_paddle"),
            Gear(ItemId.Torch, "Torch", "Three minutes of courage.", ItemCategory.Tool, 0.6f, 180, ToolClass.Light, 1, 10, 5, .40f, "item_torch", UseKind.Ignite),
            Gear(ItemId.Lantern, "Lantern", "A gland in a cage. It never blinks.", ItemCategory.Tool, 0.9f, 0, ToolClass.Light, 1, 4, 4, .25f, "item_lantern"),
            Gear(ItemId.GrappleHook, "Grapple Hook", "Throw, stick, reel, regret.", ItemCategory.Tool, 1.4f, 40, Tether, 1, 8, 12, .25f, "item_grapple_hook"),

            // Weapons
            Gear(ItemId.WoodenSpear, "Wooden Spear", "A pointed suggestion.", ItemCategory.Weapon, 1.3f, 30, ToolClass.Stab | ToolClass.Throwable, 1, 20, 30, 1.15f, "item_wooden_spear"),
            Gear(ItemId.BoneSpear, "Bone Spear", "Made from their relatives.", ItemCategory.Weapon, 1.4f, 60, ToolClass.Stab | ToolClass.Throwable, 1, 34, 48, 1.2f, "item_bone_spear"),
            Gear(ItemId.Harpoon, "Harpoon", "Now you are both attached to this.", ItemCategory.Weapon, 2.0f, 35, ToolClass.Stab | Tether, 1, 24, 42, 1.25f, "item_harpoon"),
            Gear(ItemId.IronHarpoon, "Iron Harpoon", "For ending long-distance relationships.", ItemCategory.Weapon, 2.8f, 90, ToolClass.Stab | Tether, 1, 38, 80, 1.3f, "item_iron_harpoon"),
            Gear(ItemId.FangBlade, "Fang Blade", "It used to bite for someone else.", ItemCategory.Weapon, 2.6f, 300, ToolClass.Slash | ToolClass.Stab | ToolClass.Butcher, 3, 90, 60, .85f, "item_fang_blade"),
            new ItemDef { Id = ItemId.BoomCoconut, Name = "Boom Coconut", Blurb = "Light it. Throw it. In that order, quickly.", Category = ItemCategory.Weapon, MaxStack = 4, Weight = 0.9f,
                Tool = ToolClass.Explosive | ToolClass.Throwable, Use = UseKind.Arm, MeleeDamage = 3, ThrowDamage = 170, Model = "item_boom_coconut" },
            new ItemDef { Id = ItemId.ChumBucket, Name = "Chum Bucket", Blurb = "The bucket is for them. The running is for you.", Category = ItemCategory.Weapon, MaxStack = 2, Weight = 2.2f,
                Tool = ToolClass.Bait | ToolClass.Throwable, MeleeDamage = 4, ThrowDamage = 2, Model = "item_chum_bucket" },
            new ItemDef { Id = ItemId.BallistaBolt, Name = "Ballista Bolt", Blurb = "One each. They hate sharing.", Category = ItemCategory.Weapon, MaxStack = 12, Weight = 0.8f,
                MeleeDamage = 12, ThrowDamage = 230, Reach = 0.6f, Model = "item_ballista_bolt" },

            // Consumables
            new ItemDef { Id = ItemId.CookedMeat, Name = "Cooked Meat", Blurb = "Revenge, medium rare.", Category = ItemCategory.Food, MaxStack = 10, Weight = 0.6f,
                Use = UseKind.Eat, Food = 35, Heal = 8, MeleeDamage = 2, ThrowDamage = 2, Model = "item_cooked_meat" },
            new ItemDef { Id = ItemId.Bandage, Name = "Bandage", Blurb = "Keeps the inside bits inside.", Category = ItemCategory.Medical, MaxStack = 8, Weight = 0.1f,
                Use = UseKind.Heal, Heal = 25, Model = "item_bandage" },
            new ItemDef { Id = ItemId.RegrowthStew, Name = "Regrowth Stew", Blurb = "Tastes like elbows. Grows elbows.", Category = ItemCategory.Medical, MaxStack = 3, Weight = 0.7f,
                Use = UseKind.Regrow, Food = 20, Heal = 40, Model = "item_regrowth_stew" },

            // Wearables
            new ItemDef { Id = ItemId.HideSatchel, Name = "Hide Satchel", Blurb = "Eight more pockets of things to lose.", Category = ItemCategory.Wearable, Weight = 1.0f,
                Use = UseKind.Wear, WornSlot = 0, ExtraPackSlots = 8, Model = "item_hide_satchel" },
            new ItemDef { Id = ItemId.LeviathanPack, Name = "Leviathan Pack", Blurb = "Room for everything. Swims like a piano.", Category = ItemCategory.Wearable, Weight = 2.2f,
                Use = UseKind.Wear, WornSlot = 0, ExtraPackSlots = 16, Model = "item_leviathan_pack" },
            new ItemDef { Id = ItemId.BoneArmor, Name = "Bone Armor", Blurb = "Their skeleton over your skeleton.", Category = ItemCategory.Wearable, Weight = 5.0f,
                Use = UseKind.Wear, WornSlot = 1, BiteArmor = 0.35f, Model = "item_bone_armor" },
            new ItemDef { Id = ItemId.FloatVest, Name = "Float Vest", Blurb = "Someone else's blubber, tastefully arranged.", Category = ItemCategory.Wearable, Weight = 0.8f,
                Use = UseKind.Wear, WornSlot = 1, BreachBonus = 1.6f, Model = "item_float_vest" },

            // Curios
            new ItemDef { Id = ItemId.ConchShell, Name = "Conch Shell", Blurb = "Blow it and everyone hears. Everyone.", Category = ItemCategory.Curio, Weight = 0.5f,
                Use = UseKind.VoiceBoost, MeleeDamage = 3, ThrowDamage = 3, Model = "item_conch_shell" },
        };

        static ItemDef Raw(ItemId id, string name, string blurb, int stack, float weight, string model, float fuel = 0) => new ItemDef
        { Id = id, Name = name, Blurb = blurb, Category = ItemCategory.Material, MaxStack = stack, Weight = weight, FuelSeconds = fuel, MeleeDamage = 2 + weight * 2, ThrowDamage = 2 + weight * 3, Model = model };

        static ItemDef Part(ItemId id, string name, string blurb, int stack, float weight, string model) => new ItemDef
        { Id = id, Name = name, Blurb = blurb, Category = ItemCategory.Component, MaxStack = stack, Weight = weight, MeleeDamage = 1 + weight, ThrowDamage = 1 + weight * 2, Model = model };

        static ItemDef Gear(ItemId id, string name, string blurb, ItemCategory cat, float weight, int durability, ToolClass tool, float power, float melee, float thrown, float reach, string model, UseKind use = UseKind.None) => new ItemDef
        { Id = id, Name = name, Blurb = blurb, Category = cat, Weight = weight, MaxDurability = durability, Tool = tool, HarvestPower = power, MeleeDamage = melee, ThrowDamage = thrown, Reach = reach, Use = use, Model = model };
    }
}
