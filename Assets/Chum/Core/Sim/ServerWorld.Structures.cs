using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // Things people build, what is inside them, and what gets made at them.
    public sealed partial class ServerWorld
    {
        StructureState SpawnStructure(StructureKind kind, int raft, Vector3 pos, Quaternion rot)
        {
            var s = new StructureState { Id = NewId(), Kind = kind, RaftId = raft, Position = pos, Rotation = rot };
            var def = StructureTable.Get(kind);
            if (def.ContainerSlots > 0) s.ContainerId = NewContainer(ContainerKind.StashChest, def.ContainerSlots, def.Name).Id;
            if (kind == StructureKind.LanternPost) s.Active = true;
            State.Structures[s.Id] = s;
            return s;
        }

        void HurtStructure(StructureState s, float amount, Vector3 impulse)
        {
            if (s.Kind == StructureKind.Idol || amount <= 0) return; // the Idol has seen worse
            s.Health01 -= amount / StructureTable.Get(s.Kind).MaxHealth;
            if (s.Health01 <= 0) DestroyStructure(s, impulse);
        }

        void DestroyStructure(StructureState s, Vector3 impulse)
        {
            var at = State.WorldPosition(s); var def = StructureTable.Get(s.Kind);
            Emit(new GameEvent { Type = EventType.StructureDestroyed, A = s.Id, B = (int)s.Kind, P = at, V = impulse, Seed = NewSeed() });
            RemoveStructure(s, impulse);
            // A plank or two is all that is left.
            foreach (var c in def.Cost)
                if ((c.Id == ItemId.Wood || c.Id == ItemId.Plank) && c.Count >= 3) { SpawnLoose(new ItemStack(c.Id, c.Count / 3), at + new Vector3(0, 0.5f, 0), SimMath.Yaw(rng.Range(0f, 6f)), impulse * 0.4f + new Vector3(rng.Range(-1f, 1f), 2.5f, rng.Range(-1f, 1f)), 0); break; }
        }

        /// <summary>Takes it out of the world. Whatever was stored in it floats off in a crate.</summary>
        void RemoveStructure(StructureState s, Vector3 impulse)
        {
            State.Structures.Remove(s.Id);
            for (int i = lines.Count - 1; i >= 0; i--) if (lines[i].S.TiedToStructure == s.Id) DropLine(lines[i]);
            if (s.ContainerId != 0 && State.Containers.TryGetValue(s.ContainerId, out var c))
            {
                if (IsBare(c)) State.Containers.Remove(c.Id);
                else
                {
                    var crate = SpawnLoose(ItemStack.Empty, State.WorldPosition(s) + new Vector3(0, 0.4f, 0), Quaternion.Identity, impulse * 0.3f + new Vector3(0, 1.5f, 0), 0);
                    c.Kind = ContainerKind.FlotsamCrate; crate.S.ContainerId = c.Id; crate.S.ContainerKind = c.Kind; crate.DiesAt = Now + Tuning.ChumBagLifetime;
                }
            }
            var r = FindRaft(s.RaftId); if (r != null) Measure(r);
        }

        void TickStructures()
        {
            foreach (var kv in State.Structures)
            {
                var s = kv.Value;
                switch (s.Kind)
                {
                    case StructureKind.Campfire: case StructureKind.Forge:
                        if (!s.Active) break;
                        s.ValueA = MathF.Max(0, s.ValueA - dt); if (s.ValueA <= 0) s.Active = false;
                        break;
                    case StructureKind.RainCatcher:
                        if (s.ValueA < 1) s.ValueA = MathF.Min(1, s.ValueA + dt * (State.Storm01 > 0.35f ? State.Storm01 / SimTuning.CatcherFillStorm : 1 / SimTuning.CatcherFillDew));
                        break;
                    case StructureKind.Ballista:
                        if (s.UsedBy == 0) break;
                        var p = Find(s.UsedBy); if (p == null || !p.Alive || !Near(p, State.WorldPosition(s) + new Vector3(0, 0.8f, 0), 3)) s.UsedBy = 0;
                        break;
                }
            }
        }

        // ------------------------------------------------------------------ containers

        ContainerState NewContainer(ContainerKind kind, int slots, string label)
        {
            var c = new ContainerState { Id = NewId(), Kind = kind, Label = label ?? "", Slots = new ItemStack[slots] };
            State.Containers[c.Id] = c;
            return c;
        }

        static bool IsBare(ContainerState c) { for (int i = 0; i < c.Slots.Length; i++) if (!c.Slots[i].IsEmpty) return false; return true; }

        bool CanReachContainer(Player p, int container)
        {
            if (container == 0 || !p.Alive || !State.Containers.ContainsKey(container)) return false;
            foreach (var kv in State.Structures) if (kv.Value.ContainerId == container) return Near(p, State.WorldPosition(kv.Value), 3);
            foreach (var kv in State.Items) if (kv.Value.ContainerId == container) return Near(p, State.WorldPosition(kv.Value), 3);
            return false;
        }

        /// <summary>A bag or crate that has been emptied is gone.</summary>
        void ThrowAwayIfBare(int container)
        {
            if (!State.Containers.TryGetValue(container, out var c) || c.Kind == ContainerKind.StashChest || !IsBare(c)) return;
            State.Containers.Remove(container);
            for (int i = 0; i < loose.Count; i++) if (loose[i].S.ContainerId == container) { loose[i].S.ContainerId = 0; Vanish(loose[i]); }
            for (int i = 0; i < active.Count; i++) if (active[i].OpenContainer == container) active[i].OpenContainer = 0;
        }

        // ------------------------------------------------------------------ crafting

        readonly CraftCheck check = new CraftCheck();
        readonly List<ItemStack> spill = new List<ItemStack>(8);
        readonly List<ushort> learned = new List<ushort>(8);

        RejectReason StartCraft(Player p, int recipe, int batches)
        {
            var r = (uint)recipe <= ushort.MaxValue ? RecipeTable.Get((ushort)recipe) : null;
            batches = Math.Clamp(batches, 1, 50);
            var why = CraftingRules.Evaluate(State, p.Inv, p.Head, r, batches, check);
            if (why != RejectReason.None) return why;
            var at = check.StationId != 0 ? State.WorldPosition(State.Structures[check.StationId]) : p.Head;
            if (!CraftingRules.Pay(State, p.Inv, at, r.Inputs, batches)) return RejectReason.MissingIngredients;
            p.Inv.Queue.Add(new CraftJob { RecipeId = r.Id, Remaining = (byte)batches, StationId = check.StationId });
            InventoryOps.Touch(p.Inv); MirrorHands(p);
            return RejectReason.None;
        }

        void TickCrafting()
        {
            for (int i = 0; i < active.Count; i++)
            {
                var p = active[i];
                if (!p.Alive || p.Inv.Queue.Count == 0) continue;
                var job = p.Inv.Queue[0]; var r = RecipeTable.Get(job.RecipeId);
                if (r == null) { p.Inv.Queue.RemoveAt(0); continue; }
                if (r.Station != Station.None)
                {
                    // Walk off or let the fire die and the work waits.
                    var s = CraftingRules.FindStation(State, r.Station, p.Head, CraftingRules.StationReach + SimTuning.ReachSlack);
                    if (s == null || !CraftingRules.IsReady(s)) continue;
                    job.StationId = s.Id;
                }
                job.Progress01 += dt / MathF.Max(0.1f, r.Seconds);
                if (job.Progress01 < 1) { p.Inv.Queue[0] = job; continue; }
                job.Progress01 = 0; job.Remaining--;
                if (job.Remaining == 0) p.Inv.Queue.RemoveAt(0); else p.Inv.Queue[0] = job;
                Stow(p, new ItemStack(r.Output, r.OutputCount));
                EmitTo(p, new GameEvent { Type = EventType.CraftFinished, A = r.Id, B = r.OutputCount });
                Learn(p, r.Output);
            }
        }

        RejectReason CancelCraft(Player p, int index)
        {
            if ((uint)index >= (uint)p.Inv.Queue.Count) return RejectReason.AlreadyTaken;
            var job = p.Inv.Queue[index]; p.Inv.Queue.RemoveAt(index);
            foreach (var need in RecipeTable.Get(job.RecipeId).Inputs) Stow(p, new ItemStack(need.Id, need.Count * job.Remaining));
            return RejectReason.None;
        }

        /// <summary>Hands back everything already paid for work that will not happen now.</summary>
        void RefundQueue(Player p, List<ItemStack> into)
        {
            foreach (var job in p.Inv.Queue)
                foreach (var need in RecipeTable.Get(job.RecipeId).Inputs)
                    for (int left = need.Count * job.Remaining, max = InventoryOps.MaxStack(need.Id); left > 0; left -= max) into.Add(new ItemStack(need.Id, Math.Min(left, max)));
            p.Inv.Queue.Clear();
        }

        RejectReason SmashCraft(Player p)
        {
            if (!p.HasArm(Hand.Left) || !p.HasArm(Hand.Right)) return RejectReason.LimbMissing;
            if (Now < p.NextSwing[0]) return RejectReason.Cooldown;
            spill.Clear(); var r = CraftingRules.Smash(p.Inv, spill, out var why);
            if (r == null) return why;
            p.NextSwing[0] = p.NextSwing[1] = Now + SimTuning.SwingInterval;
            SpillAtFeet(p); MirrorHands(p);
            if (p.Inv.KnownRecipes.Add(r.Id)) EmitTo(p, new GameEvent { Type = EventType.RecipeLearned, A = r.Id });
            EmitTo(p, new GameEvent { Type = EventType.CraftFinished, A = r.Id, B = r.OutputCount });
            Learn(p, r.Output);
            return RejectReason.None;
        }

        // ------------------------------------------------------------------ handing things over

        /// <summary>Into the pack, or at their feet if there is no room.</summary>
        void Stow(Player p, ItemStack s)
        {
            if (s.IsEmpty) return;
            int over = InventoryOps.Add(p.Inv, s);
            if (over > 0) { spill.Clear(); spill.Add(new ItemStack(s.Id, over, s.Durability)); SpillAtFeet(p); }
        }

        /// <summary>Stows a find and tells its new owner about it.</summary>
        void Got(Player p, ItemStack s) { Stow(p, s); Tell(p, s.Id, s.Count); }

        void Tell(Player p, ItemId id, int count) { EmitTo(p, new GameEvent { Type = EventType.PickedUp, A = (int)id, B = count }); Learn(p, id); }

        void SpillAtFeet(Player p)
        {
            for (int i = 0; i < spill.Count; i++)
                for (int left = spill[i].Count, max = Math.Max(1, InventoryOps.MaxStack(spill[i].Id)); left > 0; left -= max)
                    SpawnLoose(new ItemStack(spill[i].Id, Math.Min(left, max), spill[i].Durability), p.Head + new Vector3(rng.Range(-.25f, .25f), -0.25f, rng.Range(-.25f, .25f)), Quaternion.Identity, new Vector3(rng.Range(-.6f, .6f), 0.5f, rng.Range(-.6f, .6f)), 0);
            spill.Clear();
        }

        void Learn(Player p, ItemId id)
        {
            learned.Clear(); CraftingRules.LearnFrom(p.Inv, id, learned);
            for (int i = 0; i < learned.Count; i++) EmitTo(p, new GameEvent { Type = EventType.RecipeLearned, A = learned[i] });
        }
    }
}
