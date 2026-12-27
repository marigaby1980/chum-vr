using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace Chum.Core
{
    // The world as a file. Everything in id order, so that the same world always gives the same bytes.
    // Live animals are not kept: they belong to whoever is in the water, and nobody is when a world is loaded.
    public sealed partial class ServerWorld
    {
        const uint SaveMagic = 0x4D554843; // "CHUM"
        const int SaveVersion = 1, MaxSaveBytes = 64 << 20;

        /// <summary>Writes the whole world, including players who left. Changes nothing.</summary>
        public void Save(Stream into)
        {
            byte[] body;
            using (var m = new MemoryStream(1 << 16)) { using (var w = new BinaryWriter(m, System.Text.Encoding.UTF8, true)) WriteWorld(w); body = m.ToArray(); }
            using (var w = new BinaryWriter(into, System.Text.Encoding.UTF8, true)) { w.Write(SaveMagic); w.Write(SaveVersion); w.Write(body.Length); w.Write(Checksum(body)); w.Write(body); }
        }

        /// <summary>Reads a saved world. Throws InvalidDataException when the file is damaged or from another version.</summary>
        public static ServerWorld Load(Stream from, WorldConfig config)
        {
            try
            {
                using (var r = new BinaryReader(from, System.Text.Encoding.UTF8, true))
                {
                    if (r.ReadUInt32() != SaveMagic) throw new InvalidDataException("This is not a CHUM world.");
                    int version = r.ReadInt32(); if (version != SaveVersion) throw new InvalidDataException($"This world was saved by another version of the game ({version}).");
                    int length = r.ReadInt32(); if (length <= 0 || length > MaxSaveBytes) throw new InvalidDataException("The saved world is damaged.");
                    ulong sum = r.ReadUInt64(); var body = r.ReadBytes(length);
                    if (body.Length != length || Checksum(body) != sum) throw new InvalidDataException("The saved world is damaged.");
                    using (var m = new MemoryStream(body)) using (var b = new BinaryReader(m)) { var world = new ServerWorld(config, false); world.ReadWorld(b); return world; }
                }
            }
            catch (InvalidDataException) { throw; }
            catch (Exception e) { throw new InvalidDataException("The saved world is damaged.", e); }
        }

        static ulong Checksum(byte[] data)
        { ulong h = 14695981039346656037UL; for (int i = 0; i < data.Length; i++) h = unchecked((h ^ data[i]) * 1099511628211UL); return h; }

        // ------------------------------------------------------------------ small things

        static void Put(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        static void Put(BinaryWriter w, Quaternion q) { w.Write(q.X); w.Write(q.Y); w.Write(q.Z); w.Write(q.W); }
        static void Put(BinaryWriter w, ItemStack s) { w.Write((ushort)s.Id); w.Write(s.Count); w.Write(s.Durability); }
        static void Put(BinaryWriter w, ItemStack[] a) { w.Write((ushort)a.Length); foreach (var s in a) Put(w, s); }
        static float Real(BinaryReader r) { float f = r.ReadSingle(); return SimMath.IsFinite(f) ? f : throw new InvalidDataException("The saved world is damaged."); }
        static Vector3 Vec(BinaryReader r) => new Vector3(Real(r), Real(r), Real(r));
        // Normalising twice shifts the last digit, and a world that is loaded and saved again should not differ from itself.
        static Quaternion Quat(BinaryReader r) { var q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); return MathF.Abs(q.LengthSquared() - 1) < 1e-3f ? q : SimMath.SafeRotation(q); }
        static Vector3 Way(BinaryReader r) { var v = Vec(r); return MathF.Abs(v.LengthSquared() - 1) < 1e-3f ? v : SimMath.SafeNormalize(v, Vector3.UnitZ); }
        static ItemStack Stack(BinaryReader r) { var s = new ItemStack((ItemId)r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16()); return s.IsEmpty || ItemTable.Get(s.Id) == null ? ItemStack.Empty : s; }
        static ItemStack[] Stacks(BinaryReader r) { var a = new ItemStack[r.ReadUInt16()]; for (int i = 0; i < a.Length; i++) a[i] = Stack(r); return a; }
        static void Fill(ItemStack[] slots, ItemStack[] from) { for (int i = 0; i < slots.Length && i < from.Length; i++) slots[i] = from[i]; }
        static List<int> Sorted(IEnumerable<int> ids) { var l = new List<int>(ids); l.Sort(); return l; }

        static void Put(BinaryWriter w, List<WoundMark> wounds) { w.Write((byte)Math.Min(255, wounds.Count)); foreach (var m in wounds) { Put(w, m.Position); w.Write(m.Radius); w.Write(m.Bornf); w.Write((byte)m.Part); } }
        static void Wounds(BinaryReader r, List<WoundMark> into) { for (int i = r.ReadByte(); i > 0; i--) into.Add(new WoundMark { Position = Vec(r), Radius = Real(r), Bornf = Real(r), Part = (MonsterPart)r.ReadByte() }); }

        // ------------------------------------------------------------------ writing

        void WriteWorld(BinaryWriter w)
        {
            w.Write(State.Time); w.Write(rng.State); w.Write(nextId); w.Write(arrivals); w.Write(State.Hour); w.Write(State.Storm01); w.Write(State.WindHeading); w.Write(State.WindSpeed); w.Write(State.BeaconLit);
            w.Write(nextWeather); w.Write(stormEnds); w.Write(stormPeak); w.Write(windWant); w.Write(windHeadingWant); w.Write(nextWind); w.Write(nextFlotsam); w.Write(atSea);
            var here = FindMonster(leviathan); w.Write(here != null && !here.Dead ? here.S.Health01 : leviathanHealth01);

            w.Write(State.Nodes.Length); foreach (var n in State.Nodes) { w.Write(n.Health01); w.Write(n.RegrowAt); }
            w.Write(State.Containers.Count);
            foreach (int id in Sorted(State.Containers.Keys)) { var c = State.Containers[id]; w.Write(id); w.Write((byte)c.Kind); w.Write(c.Label ?? ""); Put(w, c.Slots); }

            w.Write(rafts.Count);
            foreach (var r in rafts)
            {
                w.Write(r.S.Id); Put(w, r.S.Position); Put(w, r.S.Rotation); w.Write(r.Yaw); w.Write(r.YawRate); w.Write(r.SlopeX); w.Write(r.SlopeZ); Put(w, r.Vel); Put(w, r.AnchorAt); w.Write(r.S.AnchorDown); w.Write(r.PeaceUntil); w.Write(r.S.Cells.Count);
                foreach (int k in Sorted(CellKeys(r.S))) { var cell = r.S.Cells[GameEvent.UnpackCell(k)]; w.Write(k); w.Write((byte)cell.Kind); w.Write(cell.Health01); }
            }
            w.Write(State.Structures.Count);
            foreach (int id in Sorted(State.Structures.Keys))
            { var s = State.Structures[id]; w.Write(id); w.Write((byte)s.Kind); w.Write(s.RaftId); Put(w, s.Position); Put(w, s.Rotation); w.Write(s.Health01); w.Write(s.ContainerId); w.Write(s.Active); w.Write(s.ValueA); w.Write(s.ValueB); }

            int dead = 0; foreach (var m in monsters) if (m.Dead && !m.Gone) dead++;
            w.Write(dead);
            foreach (var m in monsters)
            {
                if (!m.Dead || m.Gone) continue;
                w.Write(m.S.Id); w.Write((byte)m.S.Kind); Put(w, m.S.Position); Put(w, m.Dir); w.Write(m.S.Scale); w.Write(m.Roll); w.Write(m.S.LostParts); w.Write(m.S.ButcherStage); w.Write(m.ButcherWork); w.Write(m.Meals);
                w.Write(m.S.Action == MonsterAction.Dying ? Now + SimTuning.CarcassLifetime : m.Until); Put(w, m.S.Wounds);
            }

            int kept = 0; foreach (var l in loose) if (!l.Gone) kept++;
            w.Write(kept);
            foreach (var l in loose)
            {
                if (l.Gone) continue;
                // Stuck in something that is not coming along: it is let go where it is.
                var s = l.S; bool freed = s.Frame == AnchorKind.Monster && !(FindMonster(s.FrameId)?.Dead ?? false);
                w.Write(s.Id); Put(w, s.Stack); w.Write((byte)(freed ? ItemMotion.Flying : s.Motion)); w.Write((byte)(freed ? AnchorKind.World : s.Frame)); w.Write(freed ? 0 : s.FrameId); Put(w, freed ? PlaceOf(l) : s.Position); Put(w, freed ? State.WorldRotation(s) : s.Rotation); Put(w, s.Velocity);
                w.Write(s.ContainerId); w.Write((byte)s.ContainerKind); w.Write(s.ThrownBy); w.Write(s.OwnerId); w.Write(s.SpawnedAt); w.Write(l.DiesAt); w.Write(l.BaitUntil); w.Write(l.FuseAt); w.Write(l.Buoyant); w.Write(l.Bolt); w.Write(l.Wet);
            }

            int tied = 0; foreach (var l in lines) if (l.S.TiedToStructure != 0 && !l.Head.Gone) tied++; // ropes in hands go with the hands
            w.Write(tied);
            foreach (var l in lines) if (l.S.TiedToStructure != 0 && !l.Head.Gone) { w.Write(l.S.Id); w.Write(l.S.Player); w.Write((byte)l.S.Hand); w.Write(l.S.ItemEntity); w.Write(l.S.TiedToStructure); w.Write(l.S.RestLength); }

            var people = new SortedDictionary<string, Memory>(StringComparer.Ordinal);
            foreach (var kv in remembered) people[kv.Key] = kv.Value;
            foreach (var p in active) people[p.S.Name] = Remember(p);
            w.Write(people.Count);
            foreach (var kv in people)
            {
                var m = kv.Value; w.Write(kv.Key); w.Write(m.Health); w.Write(m.Hunger); w.Write(m.Thirst); w.Write(m.Bleeding); w.Write(m.HuntMeter); w.Write((byte)m.Lost); w.Write(m.Kills); w.Write(m.Deaths); w.Write(m.Fur); Put(w, m.Head); w.Write(m.Raft); w.Write(m.WasAlive); w.Write(m.AliveFor);
                Put(w, m.Inv.Worn); Put(w, m.Inv.Hands); Put(w, m.Inv.Belt); Put(w, m.Inv.Pack);
                var known = new List<ushort>(m.Inv.KnownRecipes); known.Sort(); w.Write((ushort)known.Count); foreach (ushort k in known) w.Write(k);
                w.Write((byte)m.Inv.Queue.Count); foreach (var j in m.Inv.Queue) { w.Write(j.RecipeId); w.Write(j.Remaining); w.Write(j.Progress01); w.Write(j.StationId); }
            }
        }

        static IEnumerable<int> CellKeys(RaftState r) { foreach (var c in r.Cells.Keys) yield return GameEvent.PackCell(c); }

        // ------------------------------------------------------------------ reading

        void ReadWorld(BinaryReader r)
        {
            State.Time = r.ReadDouble(); rng.State = r.ReadUInt64(); nextId = r.ReadInt32(); arrivals = r.ReadInt32(); State.Hour = Real(r); State.Storm01 = Real(r); State.WindHeading = Real(r); State.WindSpeed = Real(r); State.BeaconLit = r.ReadBoolean();
            nextWeather = r.ReadDouble(); stormEnds = r.ReadDouble(); stormPeak = Real(r); windWant = Real(r); windHeadingWant = Real(r); nextWind = r.ReadDouble(); nextFlotsam = r.ReadDouble(); atSea = r.ReadDouble(); leviathanHealth01 = Real(r);

            int nodes = r.ReadInt32(); if (nodes < 0 || nodes > 100000) throw new InvalidDataException("The saved world is damaged.");
            for (int i = 0; i < nodes; i++) { var n = new NodeState { Health01 = Real(r), RegrowAt = r.ReadDouble() }; if (nodes == State.Nodes.Length) State.Nodes[i] = n; } // another island: everything has grown back
            for (int i = r.ReadInt32(); i > 0; i--) { var c = new ContainerState { Id = r.ReadInt32(), Kind = (ContainerKind)r.ReadByte(), Label = r.ReadString(), Slots = Stacks(r) }; State.Containers.Add(c.Id, c); }

            for (int i = r.ReadInt32(); i > 0; i--)
            {
                var s = new RaftState { Id = r.ReadInt32(), Position = Vec(r), Rotation = Quat(r) };
                var raft = new Raft(s) { Yaw = Real(r), YawRate = Real(r), SlopeX = Real(r), SlopeZ = Real(r), Vel = Vec(r), AnchorAt = Vec(r), QuietUntil = State.Time };
                s.AnchorDown = r.ReadBoolean(); raft.PeaceUntil = r.ReadDouble();
                for (int k = r.ReadInt32(); k > 0; k--) { var cell = GameEvent.UnpackCell(r.ReadInt32()); var kind = (CellKind)r.ReadByte(); float health = Real(r); if (CellTable.Get(kind) != null) s.Cells.Add(cell, new RaftCell { Kind = kind, Health01 = health }); }
                State.Rafts.Add(s.Id, s); rafts.Add(raft);
            }
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                var s = new StructureState { Id = r.ReadInt32(), Kind = (StructureKind)r.ReadByte(), RaftId = r.ReadInt32(), Position = Vec(r), Rotation = Quat(r), Health01 = Real(r), ContainerId = r.ReadInt32(), Active = r.ReadBoolean(), ValueA = Real(r), ValueB = Real(r) };
                if (StructureTable.Get(s.Kind) != null) State.Structures.Add(s.Id, s);
            }
            foreach (var raft in rafts) { var before = raft.S.Position; Measure(raft); raft.S.Position = before; }

            for (int i = r.ReadInt32(); i > 0; i--)
            {
                int id = r.ReadInt32(); var def = MonsterTable.Get((MonsterKind)r.ReadByte()) ?? throw new InvalidDataException("The saved world is damaged.");
                var at = Vec(r); var dir = Way(r); var m = new Monster(def, id, at, dir, Real(r)) { Born = Now }; m.Roll = Real(r);
                m.S.LostParts = r.ReadUInt16(); m.S.ButcherStage = r.ReadByte(); m.ButcherWork = Real(r); m.Meals = r.ReadInt32(); m.Until = r.ReadDouble(); Wounds(r, m.S.Wounds);
                m.Health = 0; m.S.Health01 = 0; m.Speed = 0; m.S.Action = MonsterAction.Carcass; m.S.ActionStart = Now; m.S.Rotation = SimMath.Look(dir, m.Roll); m.DepthHere = WorldGen.Depth(at.X, at.Z);
                monsters.Add(m); State.Monsters.Add(id, m.S);
            }
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                var l = new Loose(); var s = l.S; s.Id = r.ReadInt32(); s.Stack = Stack(r); s.Motion = (ItemMotion)r.ReadByte(); s.Frame = (AnchorKind)r.ReadByte(); s.FrameId = r.ReadInt32(); s.Position = Vec(r); s.Rotation = Quat(r); s.Velocity = Vec(r);
                s.ContainerId = r.ReadInt32(); s.ContainerKind = (ContainerKind)r.ReadByte(); s.ThrownBy = r.ReadByte(); s.OwnerId = r.ReadByte(); s.SpawnedAt = r.ReadDouble(); l.DiesAt = r.ReadDouble(); l.BaitUntil = r.ReadDouble(); l.FuseAt = r.ReadDouble(); l.Buoyant = r.ReadBoolean(); l.Bolt = r.ReadBoolean(); l.Wet = r.ReadBoolean();
                loose.Add(l); State.Items.Add(s.Id, s);
            }
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                int id = r.ReadInt32(); byte player = r.ReadByte(); var hand = (Hand)r.ReadByte(); int item = r.ReadInt32(), structure = r.ReadInt32(); float rest = Real(r); var head = FindLoose(item);
                if (head == null || !State.Structures.ContainsKey(structure)) continue;
                var l = new Line { Head = head }; l.S.Id = id; l.S.Player = player; l.S.Hand = hand; l.S.ItemEntity = item; l.S.TiedToStructure = structure; l.S.RestLength = rest; lines.Add(l); State.Tethers.Add(id, l.S);
            }
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                string name = r.ReadString();
                var m = new Memory { Health = Real(r), Hunger = Real(r), Thirst = Real(r), Bleeding = Real(r), HuntMeter = Real(r), Lost = (LimbFlags)r.ReadByte(), Kills = r.ReadUInt16(), Deaths = r.ReadUInt16(), Fur = r.ReadUInt32(), Head = Vec(r), Raft = r.ReadInt32(), WasAlive = r.ReadBoolean(), AliveFor = Real(r) };
                var inv = m.Inv = new Inventory(); Fill(inv.Worn, Stacks(r)); Fill(inv.Hands, Stacks(r)); Fill(inv.Belt, Stacks(r)); InventoryOps.FitPack(inv, null); Fill(inv.Pack, Stacks(r));
                for (int k = r.ReadUInt16(); k > 0; k--) inv.KnownRecipes.Add(r.ReadUInt16());
                for (int k = r.ReadByte(); k > 0; k--) { var j = new CraftJob { RecipeId = r.ReadUInt16(), Remaining = r.ReadByte(), Progress01 = Real(r), StationId = r.ReadInt32() }; if (RecipeTable.Get(j.RecipeId) != null) inv.Queue.Add(j); }
                InventoryOps.Touch(inv); remembered[name] = m;
            }
        }
    }
}
