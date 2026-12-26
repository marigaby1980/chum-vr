using System;
using System.Collections.Generic;

namespace Chum.Core
{
    /// <summary>
    /// Every way items move between slots. The server runs these for real; the pack board runs the same code on its own copy
    /// for instant feedback. Nothing here creates or destroys an item: whatever does not fit is handed back to the caller
    /// (a leftover count, or stacks added to 'spill' for dropping at the player's feet).
    /// </summary>
    public static class InventoryOps
    {
        public const int BackSlot = 0, BodySlot = 1;

        public static int MaxStack(ItemId id) { var d = ItemTable.Get(id); return d == null ? 0 : Math.Max(1, d.MaxStack); }

        /// <summary>Two piles merge when they are the same thing in the same condition. A lit fuse or a worn blade keeps to itself.</summary>
        public static bool CanStack(in ItemStack a, in ItemStack b) => !a.IsEmpty && !b.IsEmpty && a.Id == b.Id && a.Durability == b.Durability;

        // ------------------------------------------------------------------ slots

        static ItemStack[] Slots(Inventory inv, SlotRef s, Dictionary<int, ContainerState> containers)
        {
            switch (s.Area)
            {
                case SlotArea.Hand: return inv.Hands;
                case SlotArea.Belt: return inv.Belt;
                case SlotArea.Pack: return inv.Pack;
                case SlotArea.Worn: return inv.Worn;
                case SlotArea.Container: return containers != null && containers.TryGetValue(s.ContainerId, out var c) ? c.Slots : null;
                default: return null;
            }
        }

        public static bool IsValid(Inventory inv, SlotRef slot, Dictionary<int, ContainerState> containers = null)
        { var a = Slots(inv, slot, containers); return a != null && slot.Index < a.Length; }

        /// <summary>What is in a slot; Empty when the slot does not exist.</summary>
        public static ItemStack Get(Inventory inv, SlotRef slot, Dictionary<int, ContainerState> containers = null)
        { var a = Slots(inv, slot, containers); return a != null && slot.Index < a.Length ? a[slot.Index] : ItemStack.Empty; }

        /// <summary>Overwrites a slot and refreshes weight and version. For the server and for predictions; it does not conserve anything by itself.</summary>
        public static void Set(Inventory inv, SlotRef slot, ItemStack stack, Dictionary<int, ContainerState> containers = null)
        { var a = Slots(inv, slot, containers); if (a != null && slot.Index < a.Length) { a[slot.Index] = Clean(stack); Touch(inv); } }

        static ItemStack Clean(ItemStack s) => s.IsEmpty ? ItemStack.Empty : s;

        /// <summary>May this item live in that kind of slot? Worn slots take only their own gear, everything else takes anything.</summary>
        public static bool Accepts(SlotRef slot, ItemId id)
        {
            if (slot.Area != SlotArea.Worn) return true;
            var d = ItemTable.Get(id);
            return d != null && d.WornSlot == slot.Index;
        }

        // ------------------------------------------------------------------ moving

        /// <summary>
        /// Move, merge, split or swap. count 0 = as much as fits. Swapping needs the whole stack. Items that lose their place
        /// because a bag came off go to 'spill'. Returns None when anything moved (or nothing needed to).
        /// </summary>
        public static RejectReason Move(Inventory inv, SlotRef from, SlotRef to, int count, Dictionary<int, ContainerState> containers, List<ItemStack> spill)
        {
            var src = Slots(inv, from, containers); var dst = Slots(inv, to, containers);
            if (src == null || dst == null || from.Index >= src.Length || to.Index >= dst.Length || count < 0) return RejectReason.BadPlacement;
            var a = src[from.Index]; var b = dst[to.Index];
            if (a.IsEmpty) return RejectReason.AlreadyTaken;
            if (from.Equals(to)) return RejectReason.None;
            if (!Accepts(to, a.Id)) return RejectReason.BadPlacement;

            bool all = count == 0 || count >= a.Count;
            int want = all ? a.Count : count, max = to.Area == SlotArea.Worn ? 1 : MaxStack(a.Id);
            if (b.IsEmpty)
            {
                int n = Math.Min(want, max);
                dst[to.Index] = new ItemStack(a.Id, n, a.Durability);
                src[from.Index] = Less(a, n);
            }
            else if (CanStack(a, b) && b.Count < max)
            {
                int n = Math.Min(want, max - b.Count);
                b.Count += (ushort)n; dst[to.Index] = b;
                src[from.Index] = Less(a, n);
            }
            else
            {
                if (!all || a.Equals(b) || !Accepts(from, b.Id)) return RejectReason.NoRoom;
                if (a.Count > max || (from.Area == SlotArea.Worn && b.Count > 1)) return RejectReason.NoRoom;
                dst[to.Index] = a; src[from.Index] = b;
            }
            if (from.Area == SlotArea.Worn || to.Area == SlotArea.Worn) FitPack(inv, spill);
            Touch(inv);
            return RejectReason.None;
        }

        static ItemStack Less(ItemStack s, int n) { if (n >= s.Count) return ItemStack.Empty; s.Count -= (ushort)n; return s; }

        /// <summary>Pack slots this player should have with what is on their back.</summary>
        public static int PackSize(Inventory inv)
        {
            var d = ItemTable.Get(inv.Worn[BackSlot].Id);
            return Math.Min(Tuning.MaxPackSlots, Tuning.BasePackSlots + (d == null || inv.Worn[BackSlot].IsEmpty ? 0 : d.ExtraPackSlots));
        }

        /// <summary>Grows or shrinks the pack to match the bag worn. What sat in lost slots is packed into gaps first; the rest spills.</summary>
        public static void FitPack(Inventory inv, List<ItemStack> spill)
        {
            int size = PackSize(inv);
            var old = inv.Pack;
            if (old.Length == size) return;
            var pack = new ItemStack[size];
            Array.Copy(old, pack, Math.Min(old.Length, size));
            inv.Pack = pack;
            for (int i = size; i < old.Length; i++)
            {
                var s = old[i];
                if (s.IsEmpty) continue;
                int left = AddTo(inv.Pack, s);
                if (left > 0) spill?.Add(new ItemStack(s.Id, left, s.Durability));
            }
        }

        // ------------------------------------------------------------------ adding and removing

        /// <summary>Tops up matching piles, then uses empty slots. Returns how many did not fit.</summary>
        public static int AddTo(ItemStack[] slots, ItemStack stack)
        {
            if (stack.IsEmpty) return 0;
            int left = stack.Count, max = MaxStack(stack.Id);
            for (int i = 0; i < slots.Length && left > 0; i++) left = TopUp(slots, i, stack, left, max);
            for (int i = 0; i < slots.Length && left > 0; i++)
            {
                if (!slots[i].IsEmpty) continue;
                int n = Math.Min(left, max);
                slots[i] = new ItemStack(stack.Id, n, stack.Durability); left -= n;
            }
            return left;
        }

        static int TopUp(ItemStack[] slots, int i, in ItemStack stack, int left, int max)
        {
            if (!CanStack(slots[i], stack) || slots[i].Count >= max) return left;
            int n = Math.Min(left, max - slots[i].Count);
            slots[i].Count += (ushort)n;
            return left - n;
        }

        /// <summary>
        /// Stow something: matching piles on the belt and in the pack first, then empty pack slots. Never fills an empty holster
        /// on its own. Returns how many did not fit.
        /// </summary>
        public static int Add(Inventory inv, ItemStack stack)
        {
            if (stack.IsEmpty) return 0;
            int left = stack.Count, max = MaxStack(stack.Id);
            if (max == 0) return left;
            for (int i = 0; i < inv.Belt.Length && left > 0; i++) left = TopUp(inv.Belt, i, stack, left, max);
            if (left > 0) left = AddTo(inv.Pack, new ItemStack(stack.Id, left, stack.Durability));
            Touch(inv);
            return left;
        }

        /// <summary>Into this hand if it is empty or already holds the same thing. Returns how many did not fit.</summary>
        public static int AddToHand(Inventory inv, Hand hand, ItemStack stack)
        {
            if (stack.IsEmpty) return 0;
            int h = (int)hand, max = MaxStack(stack.Id), left = stack.Count;
            if (max == 0) return left;
            if (inv.Hands[h].IsEmpty) { int n = Math.Min(left, max); inv.Hands[h] = new ItemStack(stack.Id, n, stack.Durability); left -= n; }
            else left = TopUp(inv.Hands, h, stack, left, max);
            Touch(inv);
            return left;
        }

        /// <summary>How many more of this item belt piles and pack could take.</summary>
        public static int RoomFor(Inventory inv, ItemId id)
        {
            var like = new ItemStack(id, 1); int max = MaxStack(id), room = 0;
            foreach (var s in inv.Belt) if (CanStack(s, like)) room += Math.Max(0, max - s.Count);
            foreach (var s in inv.Pack) room += s.IsEmpty ? max : CanStack(s, like) ? Math.Max(0, max - s.Count) : 0;
            return room;
        }

        public static int CountIn(ItemStack[] slots, ItemId id)
        { int n = 0; for (int i = 0; i < slots.Length; i++) if (slots[i].Id == id) n += slots[i].Count; return n; }

        /// <summary>What crafting and building may draw on: pack, belt and hands. Worn gear is never counted.</summary>
        public static int Count(Inventory inv, ItemId id) => id == ItemId.None ? 0 : CountIn(inv.Pack, id) + CountIn(inv.Belt, id) + CountIn(inv.Hands, id);

        /// <summary>Takes up to count from these slots, last slot first so that the front of the pack stays put. Returns how many are still missing.</summary>
        public static int RemoveFrom(ItemStack[] slots, ItemId id, int count)
        {
            for (int i = slots.Length - 1; i >= 0 && count > 0; i--)
            {
                if (slots[i].Id != id || slots[i].IsEmpty) continue;
                int n = Math.Min(count, slots[i].Count);
                slots[i] = Less(slots[i], n); count -= n;
            }
            return count;
        }

        /// <summary>Takes from the pack, then the belt, then the hands. All or nothing: returns false and changes nothing if there is not enough.</summary>
        public static bool Remove(Inventory inv, ItemId id, int count)
        {
            if (count <= 0) return count == 0;
            if (Count(inv, id) < count) return false;
            count = RemoveFrom(inv.Pack, id, count); count = RemoveFrom(inv.Belt, id, count); RemoveFrom(inv.Hands, id, count);
            Touch(inv);
            return true;
        }

        // ------------------------------------------------------------------ weight

        public static float WeightOf(ItemStack s) { if (s.IsEmpty) return 0; var d = ItemTable.Get(s.Id); return d == null ? 0 : d.Weight * s.Count; }

        static float WeightOf(ItemStack[] slots) { float w = 0; for (int i = 0; i < slots.Length; i++) w += WeightOf(slots[i]); return w; }

        public static float Weight(Inventory inv) => WeightOf(inv.Hands) + WeightOf(inv.Belt) + WeightOf(inv.Pack) + WeightOf(inv.Worn);

        /// <summary>The breach jump this load allows, m/s.</summary>
        public static float BreachSpeed(Inventory inv)
        {
            float bonus = 0;
            foreach (var w in inv.Worn) { var d = w.IsEmpty ? null : ItemTable.Get(w.Id); if (d != null) bonus += d.BreachBonus; }
            return Math.Max(Tuning.BreachSpeedMin, Tuning.BreachSpeed - Tuning.BreachSpeedPerKg * inv.Weight) + bonus;
        }

        /// <summary>Call after changing slots by hand.</summary>
        public static void Touch(Inventory inv) { inv.Weight = Weight(inv); inv.Version++; }

        /// <summary>Moves everything carried and worn into 'into', leaving the player with nothing.</summary>
        public static void TakeAll(Inventory inv, List<ItemStack> into)
        {
            Empty(inv.Hands, into); Empty(inv.Belt, into); Empty(inv.Pack, into); Empty(inv.Worn, into);
            FitPack(inv, into);
            Touch(inv);
        }

        static void Empty(ItemStack[] slots, List<ItemStack> into)
        { for (int i = 0; i < slots.Length; i++) { if (!slots[i].IsEmpty) into.Add(slots[i]); slots[i] = ItemStack.Empty; } }
    }

    /// <summary>What a torch, lantern or gland in a hand is doing. A stack has no room for an extra flag, so a lit torch is one with an odd Durability.</summary>
    public static class HeldLight
    {
        public static bool IsLit(in ItemStack s)
        {
            if (s.IsEmpty) return false;
            if (s.Id == ItemId.Torch) return (s.Durability & 1) != 0;
            return s.Id == ItemId.Lantern || s.Id == ItemId.GlowGland;
        }

        public static ItemStack WithTorchLit(ItemStack s, bool lit)
        {
            if (s.Id != ItemId.Torch) return s;
            int d = s.Durability & ~1;
            s.Durability = (ushort)(lit ? Math.Max(1, d - 1) : d);
            return s;
        }
    }

    /// <summary>A boom coconut whose fuse is burning carries the time left in Durability (milliseconds / 10); a safe one reads 1000.</summary>
    public static class Fuse
    {
        public const float Seconds = 3.5f;
        public static bool IsLit(in ItemStack s) => s.Id == ItemId.BoomCoconut && !s.IsEmpty && s.Durability < 1000;
        public static float Left(in ItemStack s) => IsLit(s) ? s.Durability / 100f : float.PositiveInfinity;
        public static ItemStack With(ItemStack s, float secondsLeft) { s.Durability = (ushort)Math.Clamp((int)(secondsLeft * 100), 0, 999); return s; }
    }
}
