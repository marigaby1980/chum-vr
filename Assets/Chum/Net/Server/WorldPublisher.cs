using System;
using System.Collections.Generic;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>Records packed back to back into pieces small enough to travel in one frame each.</summary>
    sealed class Pieces
    {
        const int Full = 700; // a single record can add a few hundred bytes on top

        public readonly NetWriter Writer = new NetWriter(4096);
        readonly List<int> starts = new List<int>(), ends = new List<int>();
        int open = -1;

        public int Count => starts.Count;
        public void Clear() { Writer.Clear(); starts.Clear(); ends.Clear(); open = -1; }
        public ReadOnlySpan<byte> this[int i] => Writer.Data.Slice(starts[i], ends[i] - starts[i]);

        /// <summary>Call before each record.</summary>
        public NetWriter Next()
        {
            if (open >= 0 && Writer.ByteCount - open > Full) Finish();
            if (open < 0) { Writer.Align(); open = Writer.ByteCount; }
            return Writer;
        }

        public void Finish()
        {
            if (open < 0) return;
            Writer.Bits(0, 3); Writer.Align(); // Kind.None: end of this piece
            if (Writer.ByteCount - open > 1) { starts.Add(open); ends.Add(Writer.ByteCount); }
            open = -1;
        }
    }

    /// <summary>
    /// Watches the world and works out, once per tick for everybody, what the reliable stream has to say. It keeps its own copy
    /// of what was last said, so the simulation never has to report changes, and a newcomer can be told everything from it.
    /// </summary>
    sealed class WorldPublisher
    {
        readonly WorldState last = new WorldState();
        readonly List<int> gone = new List<int>();
        readonly List<CellCoord> goneCells = new List<CellCoord>();

        public readonly Pieces Changes = new Pieces(), Removals = new Pieces();

        public void Compare(WorldState now)
        {
            Changes.Clear(); Removals.Clear();

            // Plain loops rather than one generic one: calling through delegates would allocate on every tick.
            foreach (var p in now.Rafts)
            {
                last.Rafts.TryGetValue(p.Key, out var old);
                if (old != null && old.Cells.Count > 0) RemovedCells(old, p.Value);
                if (StateCodec.Write(Changes.Next(), old, p.Value)) StateCodec.Copy(p.Value, old ?? (last.Rafts[p.Key] = new RaftState()));
                else StateCodec.CopyMotion(p.Value, old);
            }
            foreach (var p in now.Players)
            {
                last.Players.TryGetValue(p.Key, out var old);
                if (StateCodec.Write(Changes.Next(), old, p.Value)) StateCodec.Copy(p.Value, old ?? (last.Players[p.Key] = new PlayerState()));
                else StateCodec.CopyMotion(p.Value, old);
            }
            foreach (var p in now.Monsters)
            {
                last.Monsters.TryGetValue(p.Key, out var old);
                if (StateCodec.Write(Changes.Next(), old, p.Value)) StateCodec.Copy(p.Value, old ?? (last.Monsters[p.Key] = new MonsterState()));
                else StateCodec.CopyMotion(p.Value, old);
            }
            foreach (var p in now.Structures)
            {
                last.Structures.TryGetValue(p.Key, out var old);
                if (StateCodec.Write(Changes.Next(), old, p.Value)) StateCodec.Copy(p.Value, old ?? (last.Structures[p.Key] = new StructureState()));
            }
            foreach (var p in now.Items)
            {
                last.Items.TryGetValue(p.Key, out var old);
                if (StateCodec.Write(Changes.Next(), old, p.Value)) StateCodec.Copy(p.Value, old ?? (last.Items[p.Key] = new WorldItemState()));
                else StateCodec.CopyMotion(p.Value, old);
            }
            foreach (var p in now.Tethers)
            {
                last.Tethers.TryGetValue(p.Key, out var old);
                if (StateCodec.Write(Changes.Next(), old, p.Value)) StateCodec.Copy(p.Value, old ?? (last.Tethers[p.Key] = new TetherState()));
            }
            if (last.Nodes.Length != now.Nodes.Length) { last.Nodes = new NodeState[now.Nodes.Length]; Array.Fill(last.Nodes, StateCodec.Untouched); }
            for (int i = 0; i < now.Nodes.Length; i++)
                if (StateCodec.Write(Changes.Next(), i, last.Nodes[i], now.Nodes[i])) last.Nodes[i] = now.Nodes[i];
            Changes.Finish();

            // Structures and items before the rafts they stood on, cells before their raft.
            foreach (var p in last.Structures) if (!now.Structures.ContainsKey(p.Key)) gone.Add(p.Key);
            Forget(Kind.Structure, last.Structures);
            foreach (var p in last.Items) if (!now.Items.ContainsKey(p.Key)) gone.Add(p.Key);
            Forget(Kind.Item, last.Items);
            foreach (var p in last.Tethers) if (!now.Tethers.ContainsKey(p.Key)) gone.Add(p.Key);
            Forget(Kind.Tether, last.Tethers);
            foreach (var p in last.Monsters) if (!now.Monsters.ContainsKey(p.Key)) gone.Add(p.Key);
            Forget(Kind.Monster, last.Monsters);
            foreach (var p in last.Players) if (!now.Players.ContainsKey(p.Key)) gone.Add(p.Key);
            foreach (int id in gone) { Remove(Kind.Player, id); last.Players.Remove((byte)id); }
            gone.Clear();
            foreach (var p in last.Rafts) if (!now.Rafts.ContainsKey(p.Key)) gone.Add(p.Key);
            Forget(Kind.Raft, last.Rafts);
            Removals.Finish();
        }

        void Remove(Kind kind, int id) { var w = Removals.Next(); w.Bits((uint)kind, 3); w.VarInt(id); }

        void Forget<T>(Kind kind, Dictionary<int, T> from)
        {
            foreach (int id in gone) { Remove(kind, id); from.Remove(id); }
            gone.Clear();
        }

        void RemovedCells(RaftState old, RaftState now)
        {
            foreach (var c in old.Cells) if (!now.Cells.ContainsKey(c.Key)) goneCells.Add(c.Key);
            if (goneCells.Count == 0) return;
            var w = Removals.Next();
            w.Bits((uint)Kind.RaftCells, 3); w.VarInt(now.Id); w.VarUInt((uint)goneCells.Count);
            foreach (var c in goneCells) { w.Byte((byte)c.X); w.Byte((byte)c.Z); old.Cells.Remove(c); }
            goneCells.Clear();
        }

        /// <summary>The whole world as last published, for somebody who has just arrived.</summary>
        public void Everything(Pieces into)
        {
            into.Clear();
            foreach (var p in last.Rafts) StateCodec.Write(into.Next(), null, p.Value);
            foreach (var p in last.Players) StateCodec.Write(into.Next(), null, p.Value);
            foreach (var p in last.Monsters) StateCodec.Write(into.Next(), null, p.Value);
            foreach (var p in last.Structures) StateCodec.Write(into.Next(), null, p.Value);
            foreach (var p in last.Items) StateCodec.Write(into.Next(), null, p.Value);
            foreach (var p in last.Tethers) StateCodec.Write(into.Next(), null, p.Value);
            for (int i = 0; i < last.Nodes.Length; i++) StateCodec.Write(into.Next(), i, StateCodec.Untouched, last.Nodes[i]);
            into.Finish();
        }
    }
}
