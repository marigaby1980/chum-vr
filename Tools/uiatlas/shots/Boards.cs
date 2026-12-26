using System;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;

/// <summary>The boards in states worth looking at: full, empty, hovered, broke.</summary>
static class Boards
{
    public static void All(UiPainter p, Action<string, UiDrawList, uint> save)
    {
        const uint wood = 0xFF6B4F36; // what shows round a board
        var list = new UiDrawList(); var me = new PlayerState { Id = 1, Name = "Mango", Health = 82, Hunger = 61, Thirst = 19 };
        var inv = Backpack(); var world = Camp(); var head = new Vector3(0, 1, 0);
        var ledger = new CraftLedger(); ledger.Refresh(world, inv, head, Vector3.UnitZ);

        var pack = new PackBoard();
        pack.Draw(p, list, default, inv, me, ledger.Ready); save("pack", list, wood);
        pack.Draw(p, list, new UiInput { HoverSlot = SlotRef.OfBelt(0), Hover = 2 }, inv, me, ledger.Ready); save("pack_hover", list, wood);
        var heavy = Backpack(); heavy.Worn[0] = new ItemStack(ItemId.HideSatchel); InventoryOps.FitPack(heavy, null); heavy.Pack[17] = new ItemStack(ItemId.Stone, 14); heavy.Hands[1] = new ItemStack(ItemId.CookedMeat, 6); InventoryOps.Touch(heavy);
        pack.Draw(p, list, new UiInput { HoverSlot = SlotRef.OfPack(20), Carrying = heavy.Hands[1] }, heavy, me, ledger.Ready); save("pack_carrying", list, wood);

        var craft = new CraftBoard(ledger);
        craft.Draw(p, list, new UiInput { Time = 1 }, inv, me); save("craft_tools", list, wood);
        craft.Category = RecipeCategory.Weapons; craft.Selected = 16; craft.Draw(p, list, new UiInput { Time = 1 }, inv, me); save("craft_weapons", list, wood);
        craft.Category = RecipeCategory.Gear; craft.Selected = 30; craft.Draw(p, list, new UiInput { Time = 1 }, inv, me); save("craft_locked", list, wood);
        var busy = Backpack(); busy.Queue.Add(new CraftJob { RecipeId = 1, Remaining = 4, Progress01 = 0.62f }); busy.Queue.Add(new CraftJob { RecipeId = 11, Remaining = 1 }); busy.Queue.Add(new CraftJob { RecipeId = 14, Remaining = 5 });
        craft.Category = RecipeCategory.Survival; craft.Selected = 11; craft.Draw(p, list, new UiInput { Time = 1, Hover = 20 }, busy, me); save("craft_queue", list, wood);
    }

    public static Inventory Backpack()
    {
        var inv = new Inventory();
        inv.Belt[0] = new ItemStack(ItemId.StoneAxe, 1, 420); inv.Belt[1] = new ItemStack(ItemId.BoneKnife, 1, 930); inv.Belt[3] = new ItemStack(ItemId.Harpoon, 1, 180);
        var s = new[] { new ItemStack(ItemId.Wood, 12), new ItemStack(ItemId.PalmFiber, 23), new ItemStack(ItemId.Stone, 3), new ItemStack(ItemId.Rope, 6), new ItemStack(ItemId.Coconut, 2), new ItemStack(ItemId.SeaGrapes, 9), new ItemStack(ItemId.RawMeat, 4), new ItemStack(ItemId.Bone, 5),
            new ItemStack(ItemId.RipjawTooth, 7), new ItemStack(ItemId.Hide, 1), new ItemStack(ItemId.Bandage, 2), new ItemStack(ItemId.Torch, 1, 640) };
        for (int i = 0; i < s.Length; i++) inv.Pack[i] = s[i];
        inv.Pack[14] = new ItemStack(ItemId.ConchShell);
        foreach (var r in RecipeTable.All) if (r.Tier <= 1) inv.KnownRecipes.Add(r.Id);
        InventoryOps.Touch(inv); return inv;
    }

    static WorldState Camp()
    {
        var w = new WorldState { Hour = 16.4f };
        w.Structures[1] = new StructureState { Id = 1, Kind = StructureKind.Campfire, Position = new Vector3(1.2f, 0, 1), Active = true };
        w.Structures[2] = new StructureState { Id = 2, Kind = StructureKind.Workbench, Position = new Vector3(-12, 0, 4) };
        return w;
    }
}
