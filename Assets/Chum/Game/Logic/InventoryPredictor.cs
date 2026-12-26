using System;
using System.Collections.Generic;
using Chum.Core;

namespace Chum.Game
{
    /// <summary>
    /// The inventory as the player's hands believe it to be: the server's copy with every command it has not answered yet played on top,
    /// using the server's own InventoryOps. If the server disagrees, the true state simply shows through a moment later.
    /// </summary>
    public sealed class InventoryPredictor
    {
        struct Pending { public uint Seq; public ClientCommand Command; public ItemStack Taken; public float At; }
        const float GiveUpAfter = 3f;

        readonly List<Pending> pending = new List<Pending>();
        readonly List<ItemStack> spill = new List<ItemStack>();
        int seenVersion = -1, seenRecipes = -1; bool dirty = true;

        /// <summary>What boards, holsters and hands show. Never the session's own object, so nothing here can damage it.</summary>
        public Inventory View { get; } = new Inventory();
        public Dictionary<int, ContainerState> Containers { get; } = new Dictionary<int, ContainerState>();
        /// <summary>World items already in a hand here, though the server has not taken them away yet.</summary>
        public HashSet<int> TakenItems { get; } = new HashSet<int>();
        public int Waiting => pending.Count;

        public void Forget() { pending.Clear(); TakenItems.Clear(); Containers.Clear(); seenVersion = -1; seenRecipes = -1; dirty = true; }

        public void Sent(uint seq, in ClientCommand c, WorldState w, float now)
        {
            if (seq == 0) return;
            var p = new Pending { Seq = seq, Command = c, At = now };
            switch (c.Type)
            {
                case CommandType.PickUp:
                    if (w.Items.TryGetValue(c.A, out var item)) p.Taken = item.Stack;
                    TakenItems.Add(c.A); break;
                case CommandType.MoveStack: case CommandType.Drop: case CommandType.SmashCraft: break;
                default: return;
            }
            pending.Add(p); dirty = true;
        }

        public void Refresh(Inventory truth, uint processed, WorldState w, float now)
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].Seq > processed && now - pending[i].At < GiveUpAfter) continue;
                if (pending[i].Command.Type == CommandType.PickUp) TakenItems.Remove(pending[i].Command.A);
                pending.RemoveAt(i); dirty = true;
            }
            if (truth.Version != seenVersion || ContainersChanged(w)) dirty = true;
            if (truth.KnownRecipes.Count != seenRecipes) { View.KnownRecipes.Clear(); foreach (ushort r in truth.KnownRecipes) View.KnownRecipes.Add(r); seenRecipes = truth.KnownRecipes.Count; }
            // The queue's progress ticks without a new version, and a bar that jumps looks broken.
            View.Queue.Clear(); for (int i = 0; i < truth.Queue.Count; i++) View.Queue.Add(truth.Queue[i]);
            if (!dirty) return;
            dirty = false; seenVersion = truth.Version;

            Array.Copy(truth.Hands, View.Hands, 2); Array.Copy(truth.Belt, View.Belt, View.Belt.Length); Array.Copy(truth.Worn, View.Worn, 2);
            if (View.Pack.Length != truth.Pack.Length) View.Pack = new ItemStack[truth.Pack.Length];
            Array.Copy(truth.Pack, View.Pack, truth.Pack.Length);
            CopyContainers(w);
            for (int i = 0; i < pending.Count; i++) Play(pending[i]);
            spill.Clear(); InventoryOps.Touch(View);
        }

        void Play(in Pending p)
        {
            var c = p.Command;
            switch (c.Type)
            {
                case CommandType.MoveStack: InventoryOps.Move(View, c.From, c.To, c.A, Containers, spill); break;
                case CommandType.SmashCraft: CraftingRules.Smash(View, spill, out _); break;
                case CommandType.PickUp: InventoryOps.AddToHand(View, (Hand)c.B, p.Taken); break;
                case CommandType.Drop:
                    ref var held = ref View.Hands[c.A & 1];
                    if (c.B <= 0 || c.B >= held.Count) held = ItemStack.Empty; else held.Count -= (ushort)c.B;
                    break;
            }
        }

        bool ContainersChanged(WorldState w)
        {
            if (pending.Count > 0 && w.Containers.Count > 0) return true; // the copies differ on purpose; rebuilding is cheap
            if (w.Containers.Count != Containers.Count) return true;
            foreach (var kv in w.Containers)
            {
                if (!Containers.TryGetValue(kv.Key, out var mine) || mine.Slots.Length != kv.Value.Slots.Length) return true;
                for (int i = 0; i < mine.Slots.Length; i++) if (!mine.Slots[i].Equals(kv.Value.Slots[i])) return true;
            }
            return false;
        }

        void CopyContainers(WorldState w)
        {
            if (Containers.Count > 0)
            {
                bool gone = false; foreach (var kv in Containers) gone |= !w.Containers.ContainsKey(kv.Key);
                if (gone) Containers.Clear();
            }
            foreach (var kv in w.Containers)
            {
                if (!Containers.TryGetValue(kv.Key, out var mine)) Containers[kv.Key] = mine = new ContainerState { Id = kv.Key };
                mine.Kind = kv.Value.Kind; mine.Label = kv.Value.Label;
                if (mine.Slots.Length != kv.Value.Slots.Length) mine.Slots = new ItemStack[kv.Value.Slots.Length];
                Array.Copy(kv.Value.Slots, mine.Slots, mine.Slots.Length);
            }
        }

        // ------------------------------------------------------------------ stowing

        /// <summary>
        /// The moves that put what this hand holds into the pack: onto matching piles first, then into the first gap. Returns false when not
        /// even part of it fits.
        /// </summary>
        public static bool Stow(Inventory inv, Hand hand, List<ClientCommand> moves)
        {
            var held = inv.Hands[(int)hand]; if (held.IsEmpty) return false;
            int left = held.Count, max = InventoryOps.MaxStack(held.Id), before = moves.Count; var from = SlotRef.OfHand(hand);
            for (int i = 0; i < inv.Belt.Length && left > 0; i++) if (InventoryOps.CanStack(held, inv.Belt[i])) Pour(SlotRef.OfBelt(i), max - inv.Belt[i].Count);
            for (int i = 0; i < inv.Pack.Length && left > 0; i++) if (InventoryOps.CanStack(held, inv.Pack[i])) Pour(SlotRef.OfPack(i), max - inv.Pack[i].Count);
            for (int i = 0; i < inv.Pack.Length && left > 0; i++) if (inv.Pack[i].IsEmpty) Pour(SlotRef.OfPack(i), max);
            return moves.Count > before;

            void Pour(SlotRef to, int room) { int n = Math.Min(left, room); if (n <= 0) return; moves.Add(ClientCommand.Move(from, to, n)); left -= n; }
        }
    }
}
