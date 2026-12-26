using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    public struct IngredientLine
    {
        public ItemId Id;
        public int Have, Need;
        public bool Enough => Have >= Need;
    }

    /// <summary>Everything a recipe card needs to draw itself. Reuse one instance per card.</summary>
    public sealed class CraftCheck
    {
        public RecipeDef Recipe;
        public RejectReason Reason;         // None = go ahead
        public bool Known;
        public bool StationInReach, StationReady; // ready = in reach and, for fires, lit. Both true when no station is needed
        public int StationId;               // structure that will be used; 0 = in hand
        public int ChestsInReach;
        public bool ChestsHidden;           // a chest is in reach but its contents are not known here (clients only see opened ones)
        public int LineCount;
        public readonly IngredientLine[] Lines = new IngredientLine[8];
        public int CanMake;                 // batches the materials at hand would allow
    }

    /// <summary>The rules of crafting, shared by the server (which obeys them) and the pack board (which explains them).</summary>
    public static class CraftingRules
    {
        public const float StationReach = 3f;

        /// <summary>Is this structure usable as its station right now?</summary>
        public static bool IsReady(StructureState s) => s.Kind == StructureKind.Workbench || s.Active;

        /// <summary>Nearest structure offering this station within reach, preferring one that is lit.</summary>
        public static StructureState FindStation(WorldState w, Station station, Vector3 at, float reach = StationReach)
        {
            StructureState best = null; float bestScore = float.MaxValue;
            if (station == Station.None) return null;
            foreach (var kv in w.Structures)
            {
                var s = kv.Value; var def = StructureTable.Get(s.Kind);
                if (def == null || def.Station != station) continue;
                float d = Vector3.Distance(w.WorldPosition(s), at);
                if (d > reach) continue;
                float score = IsReady(s) ? d : d + 100;
                if (score < bestScore || (score == bestScore && best != null && s.Id < best.Id)) { best = s; bestScore = score; }
            }
            return best;
        }

        /// <summary>Is this a stash chest that crafting or building at 'at' may draw from?</summary>
        public static bool ChestInReach(WorldState w, StructureState s, Vector3 at) => s.Kind == StructureKind.StashChest && Vector3.DistanceSquared(w.WorldPosition(s), at) <= Tuning.StashReach * Tuning.StashReach;

        /// <summary>How many of an item crafting or building at this spot can draw on: pack, belt, hands, then chests.</summary>
        public static int Available(WorldState w, Inventory inv, Vector3 at, ItemId id)
        {
            int n = InventoryOps.Count(inv, id);
            foreach (var kv in w.Structures)
                if (ChestInReach(w, kv.Value, at) && w.Containers.TryGetValue(kv.Value.ContainerId, out var c)) n += InventoryOps.CountIn(c.Slots, id);
            return n;
        }

        /// <summary>
        /// Can this player, standing at 'at' (their head), make this recipe 'batches' times? Fills in per-ingredient numbers
        /// either way. Uses the first problem in the order a player would fix them.
        /// </summary>
        public static RejectReason Evaluate(WorldState w, Inventory inv, Vector3 at, RecipeDef recipe, int batches, CraftCheck into)
        {
            into.Recipe = recipe; into.LineCount = 0; into.CanMake = 0; into.StationId = 0; into.ChestsInReach = 0; into.ChestsHidden = false;
            into.StationInReach = into.StationReady = true; into.Known = false;
            if (recipe == null) return into.Reason = RejectReason.RecipeLocked;
            into.Known = recipe.UnlockedBy == ItemId.None || inv.KnownRecipes.Contains(recipe.Id);

            var centre = at;
            if (recipe.Station != Station.None)
            {
                var s = FindStation(w, recipe.Station, at);
                into.StationInReach = s != null; into.StationReady = s != null && IsReady(s);
                if (s != null) { into.StationId = s.Id; centre = w.WorldPosition(s); }
            }
            foreach (var kv in w.Structures)
                if (ChestInReach(w, kv.Value, centre)) { into.ChestsInReach++; if (!w.Containers.ContainsKey(kv.Value.ContainerId)) into.ChestsHidden = true; }

            int can = int.MaxValue; batches = Math.Max(1, batches);
            foreach (var need in recipe.Inputs)
            {
                int have = Available(w, inv, centre, need.Id);
                if (into.LineCount < into.Lines.Length) into.Lines[into.LineCount++] = new IngredientLine { Id = need.Id, Have = have, Need = need.Count * batches };
                can = Math.Min(can, have / need.Count);
            }
            into.CanMake = can;

            if (!into.Known) return into.Reason = RejectReason.RecipeLocked;
            if (!into.StationReady) return into.Reason = RejectReason.NeedsStation;
            if (can < batches) return into.Reason = RejectReason.MissingIngredients;
            if (inv.Queue.Count >= Tuning.CraftQueueMax) return into.Reason = RejectReason.QueueFull;
            return into.Reason = RejectReason.None;
        }

        /// <summary>
        /// Pays a price from pack, belt, hands, then chests in reach of 'at'. All or nothing. Used for crafting and building.
        /// </summary>
        public static bool Pay(WorldState w, Inventory inv, Vector3 at, Ingredient[] cost, int times)
        {
            foreach (var c in cost) if (Available(w, inv, at, c.Id) < c.Count * times) return false;
            foreach (var c in cost)
            {
                int left = c.Count * times;
                left = InventoryOps.RemoveFrom(inv.Pack, c.Id, left); left = InventoryOps.RemoveFrom(inv.Belt, c.Id, left); left = InventoryOps.RemoveFrom(inv.Hands, c.Id, left);
                if (left <= 0) continue;
                foreach (var kv in w.Structures)
                {
                    if (left <= 0) break;
                    if (ChestInReach(w, kv.Value, at) && w.Containers.TryGetValue(kv.Value.ContainerId, out var chest)) left = InventoryOps.RemoveFrom(chest.Slots, c.Id, left);
                }
            }
            InventoryOps.Touch(inv);
            return true;
        }

        // ------------------------------------------------------------------ smashing things together

        /// <summary>
        /// What clapping the held items together would make, or null. Reason says what is missing: the two held items count, the rest
        /// comes from belt and pack. No station is needed, whatever the recipe card says: that is the point of smashing.
        /// </summary>
        public static RecipeDef EvaluateSmash(Inventory inv, out RejectReason reason)
        {
            var a = inv.Hands[0]; var b = inv.Hands[1];
            reason = RejectReason.MissingIngredients;
            if (a.IsEmpty || b.IsEmpty) return null;
            var r = RecipeTable.FindSmash(a.Id, b.Id);
            if (r == null) return null;
            foreach (var need in r.Inputs) if (InventoryOps.Count(inv, need.Id) < need.Count) return r;
            reason = RejectReason.None;
            return r;
        }

        /// <summary>
        /// Does it: takes the ingredients (hands first, so the two things you clapped are the two things that go) and puts the result
        /// into a hand if one can be freed, else the pack. What fits nowhere goes to 'spill'. Returns the recipe, or null and a reason.
        /// </summary>
        public static RecipeDef Smash(Inventory inv, List<ItemStack> spill, out RejectReason reason)
        {
            var r = EvaluateSmash(inv, out reason);
            if (r == null || reason != RejectReason.None) return null;
            // Each hand gives up one of its item first, then whichever has more to give.
            foreach (var need in r.Inputs)
            {
                int left = need.Count;
                for (int h = 0; h < 2 && left > 0; h++) if (inv.Hands[h].Id == need.Id) { TakeOne(ref inv.Hands[h]); left--; }
                for (int h = 0; h < 2 && left > 0; h++) while (left > 0 && inv.Hands[h].Id == need.Id) { TakeOne(ref inv.Hands[h]); left--; }
                left = InventoryOps.RemoveFrom(inv.Pack, need.Id, left);
                InventoryOps.RemoveFrom(inv.Belt, need.Id, left);
            }
            var made = new ItemStack(r.Output, r.OutputCount);
            if (r.Output == ItemId.Torch) made = HeldLight.WithTorchLit(made, true); // that is where the spark comes from

            int hand = inv.Hands[1].IsEmpty ? 1 : inv.Hands[0].IsEmpty ? 0 : -1;
            if (hand < 0)
            {
                // Both still full: tuck the smaller pile away so the new thing ends up where the player is looking.
                int small = inv.Hands[0].Count <= inv.Hands[1].Count ? 0 : 1;
                for (int k = 0; k < 2 && hand < 0; k++)
                {
                    int h = k == 0 ? small : 1 - small; var s = inv.Hands[h];
                    if (InventoryOps.RoomFor(inv, s.Id) < s.Count || s.Durability != 1000) continue;
                    inv.Hands[h] = ItemStack.Empty; InventoryOps.Add(inv, s); hand = h;
                }
            }
            int over = hand >= 0 ? InventoryOps.AddToHand(inv, (Hand)hand, made) : made.Count;
            if (over > 0) over = InventoryOps.Add(inv, new ItemStack(made.Id, over, made.Durability));
            if (over > 0) spill?.Add(new ItemStack(made.Id, over, made.Durability));
            InventoryOps.Touch(inv);
            return r;
        }

        static void TakeOne(ref ItemStack s) { if (s.Count <= 1) s = ItemStack.Empty; else s.Count--; }

        // ------------------------------------------------------------------ learning and repairs

        /// <summary>Getting hold of something for the first time teaches every recipe it unlocks. New ids are appended to 'learned'.</summary>
        public static void LearnFrom(Inventory inv, ItemId item, List<ushort> learned)
        {
            var all = RecipeTable.All;
            for (int i = 0; i < all.Count; i++)
                if (all[i].UnlockedBy == item && inv.KnownRecipes.Add(all[i].Id)) learned?.Add(all[i].Id);
        }

        public const int RepairStep = 400; // durability points, of 1000, that one unit of material restores

        /// <summary>What mends this tool at a workbench: the priciest thing it is made of that is not rope or wood; None if it cannot be mended.</summary>
        public static ItemId RepairMaterial(ItemId tool)
        {
            switch (tool)
            {
                case ItemId.StoneAxe: case ItemId.StonePick: return ItemId.Stone;
                case ItemId.BoneKnife: case ItemId.BoneSpear: case ItemId.GrappleHook: return ItemId.Bone;
                case ItemId.IronAxe: case ItemId.IronPick: case ItemId.IronHarpoon: return ItemId.MetalIngot;
                case ItemId.WoodenSpear: return ItemId.Wood;
                case ItemId.Harpoon: return ItemId.RipjawTooth;
                case ItemId.FangBlade: return ItemId.MetalIngot;
                default: return ItemId.None;
            }
        }
    }
}
