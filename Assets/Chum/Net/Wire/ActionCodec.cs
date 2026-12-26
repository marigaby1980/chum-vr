using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>
    /// Commands, events, stacks and inventories. A command or event only sends the fields that are not at their default, so new
    /// types need no changes here. Every Read returns something harmless when the data is bad and leaves reader.Failed set.
    /// </summary>
    public static class ActionCodec
    {
        // ---- commands

        const float Far = 1e5f; // no honest coordinate, speed or impulse is anywhere near this

        public static void Write(NetWriter w, in ClientCommand c)
        {
            w.UInt(c.Seq);
            w.Byte((byte)c.Type);
            if (Has(w, c.A != 0)) w.VarInt(c.A);
            if (Has(w, c.B != 0)) w.VarInt(c.B);
            if (Has(w, c.C != 0)) w.VarInt(c.C);
            if (Has(w, c.F != 0)) w.Float(c.F);
            if (Has(w, c.P != Vector3.Zero)) Exact(w, c.P);
            if (Has(w, c.V != Vector3.Zero)) Exact(w, c.V);
            if (Has(w, c.Q != Quaternion.Identity)) { w.Float(c.Q.X); w.Float(c.Q.Y); w.Float(c.Q.Z); w.Float(c.Q.W); }
            if (Has(w, c.From.Area != SlotArea.None)) Slot(w, c.From);
            if (Has(w, c.To.Area != SlotArea.None)) Slot(w, c.To);
            if (Has(w, !string.IsNullOrEmpty(c.Text))) w.Text(c.Text, 64);
        }

        public static ClientCommand Command(ref NetReader r)
        {
            var c = new ClientCommand { Q = Quaternion.Identity, Seq = r.UInt(), Type = (CommandType)r.Byte() };
            if (r.Bool()) c.A = r.VarInt();
            if (r.Bool()) c.B = r.VarInt();
            if (r.Bool()) c.C = r.VarInt();
            if (r.Bool()) c.F = r.Float();
            if (r.Bool()) c.P = Exact(ref r);
            if (r.Bool()) c.V = Exact(ref r);
            if (r.Bool()) c.Q = Turn(new Quaternion(r.Float(), r.Float(), r.Float(), r.Float()));
            if (r.Bool()) c.From = Slot(ref r);
            if (r.Bool()) c.To = Slot(ref r);
            if (r.Bool()) c.Text = r.Text(64);
            if (!(MathF.Abs(c.F) < Far)) r.Fail();
            return r.Failed ? default : c;
        }

        static bool Has(NetWriter w, bool present) { w.Bool(present); return present; }
        static void Exact(NetWriter w, Vector3 v) { w.Float(v.X); w.Float(v.Y); w.Float(v.Z); }

        static Vector3 Exact(ref NetReader r)
        {
            var v = new Vector3(r.Float(), r.Float(), r.Float());
            if (!(MathF.Abs(v.X) < Far && MathF.Abs(v.Y) < Far && MathF.Abs(v.Z) < Far)) { r.Fail(); return default; }
            return v;
        }

        static Quaternion Turn(Quaternion q)
        {
            float len = q.LengthSquared();
            return len > 1e-6f && len < 1e6f ? Quaternion.Normalize(q) : Quaternion.Identity;
        }

        static void Slot(NetWriter w, SlotRef s) { w.Bits((uint)s.Area, 3); w.Byte(s.Index); if (s.Area == SlotArea.Container) w.VarInt(s.ContainerId); }

        static SlotRef Slot(ref NetReader r)
        {
            var area = (SlotArea)r.Bits(3);
            if (area > SlotArea.Container) r.Fail();
            byte index = r.Byte();
            return new SlotRef(area, index, area == SlotArea.Container ? r.VarInt() : 0);
        }

        // ---- events

        /// <summary>frameTime is the time already known to both sides; an event from that very tick costs one bit.</summary>
        public static void Write(NetWriter w, in GameEvent e, double frameTime)
        {
            w.Byte((byte)e.Type);
            if (Has(w, Math.Abs(e.Time - frameTime) > 0.0005)) w.VarInt(Quant.Whole((float)((e.Time - frameTime) * 1024)));
            w.Bits((uint)e.Audience, 2);
            if (e.Audience == Audience.Only) w.Byte(e.Only);
            if (Has(w, e.A != 0)) w.VarInt(e.A);
            if (Has(w, e.B != 0)) w.VarInt(e.B);
            if (Has(w, e.C != 0)) w.VarInt(e.C);
            if (Has(w, e.F != 0)) w.Float(e.F);
            if (Has(w, e.P != Vector3.Zero)) Quant.Loose(w, e.P, 256);
            if (Has(w, e.V != Vector3.Zero)) Quant.Loose(w, e.V, 512);
            if (Has(w, e.Seed != 0)) w.UInt(e.Seed);
            if (Has(w, !string.IsNullOrEmpty(e.Text))) w.Text(e.Text, 200);
        }

        public static GameEvent Event(ref NetReader r, double frameTime)
        {
            var e = new GameEvent { Type = (EventType)r.Byte(), Time = frameTime };
            if (r.Bool()) e.Time += r.VarInt() / 1024.0;
            e.Audience = (Audience)r.Bits(2);
            if (e.Audience > Audience.Near) r.Fail();
            if (e.Audience == Audience.Only) e.Only = r.Byte();
            if (r.Bool()) e.A = r.VarInt();
            if (r.Bool()) e.B = r.VarInt();
            if (r.Bool()) e.C = r.VarInt();
            if (r.Bool()) e.F = r.Float();
            if (r.Bool()) e.P = Quant.Loose(ref r, 256);
            if (r.Bool()) e.V = Quant.Loose(ref r, 512);
            if (r.Bool()) e.Seed = r.UInt();
            if (r.Bool()) e.Text = r.Text(200);
            return r.Failed ? default : e;
        }

        // ---- stacks

        /// <summary>coarse rounds durability to 5 % steps: enough for what other people see in your hand.</summary>
        public static void Stack(NetWriter w, ItemStack s, bool coarse = false)
        {
            if (!Has(w, !s.IsEmpty)) return;
            w.VarUInt((uint)s.Id);
            w.VarUInt(s.Count);
            uint durability = coarse ? Coarse(s.Durability) : Math.Min(s.Durability, (uint)1000);
            if (Has(w, durability != 1000)) w.Bits(durability, 10);
        }

        public static uint Coarse(ushort durability) => durability == 0 ? 0 : Math.Min(1000, (durability + 49u) / 50 * 50);

        public static ItemStack Stack(ref NetReader r)
        {
            if (!r.Bool()) return ItemStack.Empty;
            uint id = r.VarUInt(), count = r.VarUInt(), durability = r.Bool() ? r.Bits(10) : 1000;
            if (id == 0 || id > ushort.MaxValue || count == 0 || count > ushort.MaxValue || durability > 1000) r.Fail();
            return r.Failed ? ItemStack.Empty : new ItemStack((ItemId)id, (int)count, (int)durability);
        }

        static void Stacks(NetWriter w, ItemStack[] slots)
        {
            // Packs are mostly empty at the end, so send up to the last thing in them.
            int used = slots.Length; while (used > 0 && slots[used - 1].IsEmpty) used--;
            w.VarUInt((uint)used);
            for (int i = 0; i < used; i++) Stack(w, slots[i]);
        }

        static void Stacks(ref NetReader r, ItemStack[] into)
        {
            int used = r.Count(into.Length);
            for (int i = 0; i < into.Length; i++) into[i] = i < used ? Stack(ref r) : ItemStack.Empty;
        }

        // ---- inventory: whole sections, only the ones that changed

        /// <summary>Writes what differs from last and brings last up to date. False when there was nothing to say.</summary>
        public static bool WriteChanges(NetWriter w, Inventory now, Inventory last)
        {
            bool slots = now.Pack.Length != last.Pack.Length || !Same(now.Hands, last.Hands) || !Same(now.Belt, last.Belt) || !Same(now.Worn, last.Worn)
                || !Same(now.Pack, last.Pack) || MathF.Abs(now.Weight - last.Weight) > 0.005f;
            bool recipes = !Same(now.KnownRecipes, last.KnownRecipes);
            bool queue = !SameQueue(now.Queue, last.Queue);
            if (!slots && !recipes && !queue) return false;

            if (Has(w, slots))
            {
                w.VarUInt((uint)now.Pack.Length);
                Stacks(w, now.Hands); Stacks(w, now.Belt); Stacks(w, now.Worn); Stacks(w, now.Pack);
                w.Float(now.Weight);
                if (last.Pack.Length != now.Pack.Length) last.Pack = new ItemStack[now.Pack.Length];
                Array.Copy(now.Hands, last.Hands, now.Hands.Length); Array.Copy(now.Belt, last.Belt, now.Belt.Length);
                Array.Copy(now.Worn, last.Worn, now.Worn.Length); Array.Copy(now.Pack, last.Pack, now.Pack.Length);
                last.Weight = now.Weight;
            }
            if (Has(w, recipes))
            {
                w.VarUInt((uint)now.KnownRecipes.Count);
                last.KnownRecipes.Clear();
                foreach (ushort id in now.KnownRecipes) { w.VarUInt(id); last.KnownRecipes.Add(id); }
            }
            if (Has(w, queue))
            {
                w.VarUInt((uint)now.Queue.Count);
                last.Queue.Clear();
                foreach (var job in now.Queue)
                {
                    w.VarUInt(job.RecipeId); w.Byte(job.Remaining); w.Bits(Quant.Unit(job.Progress01, 7), 7); w.VarInt(job.StationId);
                    last.Queue.Add(job);
                }
            }
            return true;
        }

        public static void ReadChanges(ref NetReader r, Inventory into)
        {
            if (r.Bool())
            {
                int pack = r.Count(Protocol.MaxSlots);
                if (r.Failed) return;
                if (into.Pack.Length != pack) into.Pack = new ItemStack[pack];
                Stacks(ref r, into.Hands); Stacks(ref r, into.Belt); Stacks(ref r, into.Worn); Stacks(ref r, into.Pack);
                into.Weight = r.Float();
            }
            if (r.Bool())
            {
                int n = r.Count(Protocol.MaxRecipes);
                into.KnownRecipes.Clear();
                for (int i = 0; i < n; i++) into.KnownRecipes.Add((ushort)r.VarUInt());
            }
            if (r.Bool())
            {
                int n = r.Count(32);
                into.Queue.Clear();
                for (int i = 0; i < n; i++)
                    into.Queue.Add(new CraftJob { RecipeId = (ushort)r.VarUInt(), Remaining = r.Byte(), Progress01 = Quant.Unit(r.Bits(7), 7), StationId = r.VarInt() });
            }
            into.Version++;
        }

        public static bool Same(ItemStack[] a, ItemStack[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!a[i].Equals(b[i]) && !(a[i].IsEmpty && b[i].IsEmpty)) return false;
            return true;
        }

        static bool Same(HashSet<ushort> a, HashSet<ushort> b) // SetEquals would allocate an enumerator, and this runs every tick
        {
            if (a.Count != b.Count) return false;
            foreach (ushort id in a) if (!b.Contains(id)) return false;
            return true;
        }

        static bool SameQueue(List<CraftJob> a, List<CraftJob> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i].RecipeId != b[i].RecipeId || a[i].Remaining != b[i].Remaining || a[i].StationId != b[i].StationId
                    || MathF.Abs(a[i].Progress01 - b[i].Progress01) > 0.04f || (a[i].Progress01 < b[i].Progress01)) return false;
            return true;
        }

        // ---- containers

        public static void Write(NetWriter w, ContainerState c)
        {
            w.VarInt(c.Id); w.Bits((uint)c.Kind, 3); w.Text(c.Label, 40); w.VarUInt((uint)c.Slots.Length); Stacks(w, c.Slots);
        }

        public static ContainerState Container(ref NetReader r, Dictionary<int, ContainerState> into)
        {
            int id = r.VarInt();
            var kind = (ContainerKind)r.Bits(3);
            string label = r.Text(40);
            int slots = r.Count(Protocol.MaxSlots);
            if (r.Failed) return null;
            if (!into.TryGetValue(id, out var c)) into[id] = c = new ContainerState { Id = id };
            c.Kind = kind; c.Label = label;
            if (c.Slots.Length != slots) c.Slots = new ItemStack[slots];
            Stacks(ref r, c.Slots);
            return c;
        }
    }
}
