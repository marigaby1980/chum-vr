using System;
using System.Collections.Generic;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>What is inside a chest, a crate or somebody's chum bag, with one key to empty it before the water notices you.</summary>
    public sealed class ChestBoard
    {
        const int All = 1, Tidy = 2, Shut = 3;
        const float Slot = PackBoard.SlotSize, Pitch = PackBoard.Pitch;
        const int Columns = 8;
        public const float Width = Columns * Pitch + 0.030f;

        public static int RowsOf(ContainerState c) => Math.Max(1, (c.Slots.Length + Columns - 1) / Columns);
        public static float HeightOf(ContainerState c) => RowsOf(c) * Pitch + 0.080f;

        public void Draw(UiPainter p, UiDrawList list, in UiInput input, ContainerState c)
        {
            float h = HeightOf(c), top = h / 2 - 0.030f, left = -Width / 2 + 0.015f;
            p.Begin(list, Width, h, input);
            p.Slate(Width, h);
            string name = c.Kind == ContainerKind.ChumBag ? (string.IsNullOrEmpty(c.Label) ? "Chum bag" : "What is left of " + c.Label) : c.Kind == ContainerKind.StashChest ? "Stash Chest" : c.Kind == ContainerKind.FlotsamBarrel ? "Barrel" : "Crate";
            bool chest = c.Kind == ContainerKind.StashChest, any = false;
            foreach (var s in c.Slots) any |= !s.IsEmpty;
            p.Key(Shut, Width / 2 - 0.015f - 0.0205f, top, 0.041f, 0.041f, null, UiTheme.Slot, "icon_close");
            p.Key(All, Width / 2 - 0.063f - 0.054f, top, 0.104f, 0.041f, "Take all", UiTheme.Teal, null, any);
            if (chest) p.Key(Tidy, Width / 2 - 0.173f - 0.054f, top, 0.104f, 0.041f, "Stow same", UiTheme.TealDark);
            p.FitText(name, left, top, 0.0150f, UiTheme.Bone, Width - 0.030f - (chest ? 0.278f : 0.168f), UiFont.Title);
            for (int i = 0; i < c.Slots.Length; i++)
                p.Slot(SlotRef.OfContainer(c.Id, i), c.Slots[i], left + Slot / 2 + i % Columns * Pitch, top - 0.029f - Slot / 2 - i / Columns * Pitch, Slot);
        }

        /// <summary>Fills in the moves a key asks for. close = put the board away.</summary>
        public void Poke(int action, ContainerState c, Inventory inv, List<ClientCommand> moves, out bool close)
        {
            close = action == Shut;
            if (action == All) TakeAll(c, inv, moves);
            else if (action == Tidy) StowSame(c, inv, moves);
        }

        /// <summary>Moves that bring as much as fits into the pack: matching piles first, then empty pockets.</summary>
        public static void TakeAll(ContainerState c, Inventory inv, List<ClientCommand> moves)
        {
            var pack = (ItemStack[])inv.Pack.Clone();
            for (int i = 0; i < c.Slots.Length; i++) Spread(c.Slots[i], SlotRef.OfContainer(c.Id, i), pack, j => SlotRef.OfPack(j), true, moves);
        }

        /// <summary>Moves that put away everything from the pack that the chest already holds some of.</summary>
        public static void StowSame(ContainerState c, Inventory inv, List<ClientCommand> moves)
        {
            var chest = (ItemStack[])c.Slots.Clone();
            for (int i = 0; i < inv.Pack.Length; i++)
                if (!inv.Pack[i].IsEmpty && InventoryOps.CountIn(c.Slots, inv.Pack[i].Id) > 0) Spread(inv.Pack[i], SlotRef.OfPack(i), chest, j => SlotRef.OfContainer(c.Id, j), true, moves);
        }

        static void Spread(ItemStack s, SlotRef from, ItemStack[] into, Func<int, SlotRef> name, bool useEmpty, List<ClientCommand> moves)
        {
            if (s.IsEmpty) return;
            int max = InventoryOps.MaxStack(s.Id), left = s.Count;
            for (int pass = 0; pass < (useEmpty ? 2 : 1); pass++)
                for (int j = 0; j < into.Length && left > 0; j++)
                {
                    bool fits = pass == 0 ? InventoryOps.CanStack(s, into[j]) && into[j].Count < max : into[j].IsEmpty;
                    if (!fits) continue;
                    int n = Math.Min(left, max - into[j].Count);
                    into[j] = new ItemStack(s.Id, into[j].Count + n, s.Durability); left -= n;
                    moves.Add(ClientCommand.Move(from, name(j), n));
                }
        }
    }
}
