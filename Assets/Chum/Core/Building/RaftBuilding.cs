using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    /// <summary>
    /// Where rafts and structures may go, shared by the server and the ghost preview on the client so that green always means yes.
    /// None of this looks at materials or reach; the server checks those separately.
    /// </summary>
    public static class RaftBuilding
    {
        public const float BuildReach = 5.5f;       // head to the middle of the thing being built
        public const float MinLaunchDepth = 0.3f;   // a new raft must float
        public const int MaxCoord = 40;
        const float Half = Tuning.CellSize / 2;

        // ------------------------------------------------------------------ grid

        /// <summary>The four sides of a cell, in order: +Z, +X, -Z, -X.</summary>
        public static CellCoord Side(CellCoord c, int side)
        {
            switch (side & 3) { case 0: return new CellCoord(c.X, c.Z + 1); case 1: return new CellCoord(c.X + 1, c.Z); case 2: return new CellCoord(c.X, c.Z - 1); default: return new CellCoord(c.X - 1, c.Z); }
        }
        public static Vector3 SideDirection(int side)
        {
            switch (side & 3) { case 0: return Vector3.UnitZ; case 1: return Vector3.UnitX; case 2: return -Vector3.UnitZ; default: return -Vector3.UnitX; }
        }

        /// <summary>Grid square under a raft-local point, whether or not there is a cell there.</summary>
        public static CellCoord CellAt(Vector3 local) => new CellCoord(
            (int)Math.Clamp(MathF.Floor(local.X / Tuning.CellSize + 0.5f), -127f, 127f), (int)Math.Clamp(MathF.Floor(local.Z / Tuning.CellSize + 0.5f), -127f, 127f));

        /// <summary>Is this raft-local point over solid deck? margin widens (or, negative, narrows) every cell.</summary>
        public static bool OverDeck(RaftState r, Vector3 local, float margin = 0)
        {
            var c = CellAt(local);
            if (r.Cells.ContainsKey(c)) { if (margin >= 0) return true; }
            else if (margin <= 0) return false;
            // With a margin the point may belong to a neighbour's skirt, or sit in the narrowed rim of an outer edge.
            float dx = local.X - c.X * Tuning.CellSize, dz = local.Z - c.Z * Tuning.CellSize;
            if (margin > 0)
            {
                for (int s = 0; s < 4; s++)
                {
                    float past = s == 0 ? Half - dz : s == 1 ? Half - dx : s == 2 ? Half + dz : Half + dx;
                    if (past <= margin && r.Cells.ContainsKey(Side(c, s))) return true;
                }
                return false;
            }
            for (int s = 0; s < 4; s++)
            {
                float past = s == 0 ? Half - dz : s == 1 ? Half - dx : s == 2 ? Half + dz : Half + dx;
                if (past < -margin && !r.Cells.ContainsKey(Side(c, s))) return false;
            }
            return true;
        }

        /// <summary>Metres from a point on deck to the nearest open edge; negative when the point is not over the deck.</summary>
        public static float EdgeDistance(RaftState r, Vector3 local)
        {
            var c = CellAt(local);
            if (!r.Cells.ContainsKey(c)) return -1;
            float dx = local.X - c.X * Tuning.CellSize, dz = local.Z - c.Z * Tuning.CellSize, best = 1000;
            for (int s = 0; s < 4; s++)
            {
                float past = s == 0 ? Half - dz : s == 1 ? Half - dx : s == 2 ? Half + dz : Half + dx;
                if (r.Cells.ContainsKey(Side(c, s))) past += Tuning.CellSize;
                if (past < best) best = past;
            }
            return best;
        }

        // ------------------------------------------------------------------ cells

        /// <summary>May a new raft start with its first cell centred here? The server puts it at the waterline.</summary>
        public static RejectReason CanStartRaft(WorldState w, Vector3 at, float yaw)
        {
            if (w.Rafts.Count >= Tuning.MaxRafts) return RejectReason.TooManyCells;
            if (at.X * at.X + at.Z * at.Z > Tuning.WorldRadius * Tuning.WorldRadius) return RejectReason.BadPlacement;
            float s = MathF.Sin(yaw) * Half, c = MathF.Cos(yaw) * Half;
            if (WorldGen.Depth(at.X, at.Z) < MinLaunchDepth || WorldGen.Depth(at.X + s, at.Z + c) < 0.15f || WorldGen.Depth(at.X - s, at.Z - c) < 0.15f
                || WorldGen.Depth(at.X + c, at.Z - s) < 0.15f || WorldGen.Depth(at.X - c, at.Z + s) < 0.15f) return RejectReason.BadPlacement;
            foreach (var kv in w.Rafts) if (TouchesRaft(kv.Value, at)) return RejectReason.BadPlacement;
            return RejectReason.None;
        }

        /// <summary>May this empty square of the raft get a LogFloat?</summary>
        public static RejectReason CanPlaceCell(WorldState w, int raftId, CellCoord cell)
        {
            if (!w.Rafts.TryGetValue(raftId, out var r)) return RejectReason.BadPlacement;
            if (r.Cells.ContainsKey(cell) || Math.Abs((int)cell.X) > MaxCoord || Math.Abs((int)cell.Z) > MaxCoord) return RejectReason.BadPlacement;
            if (r.Cells.Count >= Tuning.MaxCellsPerRaft) return RejectReason.TooManyCells;
            bool touching = false;
            for (int s = 0; s < 4; s++) if (r.Cells.ContainsKey(Side(cell, s))) touching = true;
            if (!touching) return RejectReason.NotConnected;
            // Ladders, rudders and the like need open water in front of them.
            foreach (var kv in w.Structures)
            {
                var st = kv.Value;
                if (st.RaftId == raftId && NeedsOpenWater(st.Kind) && Facing(st, out var beyond) && beyond.Equals(cell)) return RejectReason.BadPlacement;
            }
            var world = r.ToWorld(cell.LocalCentre);
            if (WorldGen.Height(world.X, world.Z) > world.Y - 0.05f) return RejectReason.BadPlacement;
            foreach (var kv in w.Rafts) if (kv.Key != raftId && TouchesRaft(kv.Value, world)) return RejectReason.BadPlacement;
            return RejectReason.None;
        }

        /// <summary>For the ghost: the empty square next to this raft closest to where the player points; false when nothing fits.</summary>
        public static bool SnapCell(RaftState r, Vector3 world, out CellCoord cell)
        {
            var local = r.ToLocal(world); cell = default; float best = float.MaxValue;
            foreach (var kv in r.Cells)
                for (int s = 0; s < 4; s++)
                {
                    var c = Side(kv.Key, s);
                    if (r.Cells.ContainsKey(c)) continue;
                    float d = Flat(c.LocalCentre - local).LengthSquared();
                    if (d < best) { best = d; cell = c; }
                }
            return best < float.MaxValue;
        }

        static bool TouchesRaft(RaftState r, Vector3 world)
        {
            var local = r.ToLocal(world); local.Y = 0;
            foreach (var kv in r.Cells) if (Vector3.DistanceSquared(kv.Key.LocalCentre, local) < 1.6f * 1.6f) return true;
            return false;
        }

        // ------------------------------------------------------------------ structures

        /// <summary>Edge pieces that must hang over the water. Walls may also divide the deck.</summary>
        public static bool NeedsOpenWater(StructureKind k) => k == StructureKind.Rudder || k == StructureKind.Anchor || k == StructureKind.Ladder || k == StructureKind.SpikeRam || k == StructureKind.Railing;

        /// <summary>The cell a raft structure belongs to.</summary>
        public static CellCoord CellOf(StructureState s)
        {
            var def = StructureTable.Get(s.Kind);
            if (def != null && def.Snap == StructureSnap.CellEdge) return CellAt(s.Position - Vector3.Transform(Vector3.UnitZ, s.Rotation) * Half);
            return CellAt(s.Position);
        }

        /// <summary>The square on the far side of an edge piece.</summary>
        static bool Facing(StructureState s, out CellCoord beyond)
        {
            beyond = CellAt(s.Position + Vector3.Transform(Vector3.UnitZ, s.Rotation) * Half);
            var def = StructureTable.Get(s.Kind);
            return def != null && def.Snap == StructureSnap.CellEdge;
        }

        /// <summary>
        /// Settles a rough position into the place this structure would take. raftId non-zero: pos and rot are raft-local, and the
        /// result sits on a cell centre (turned to the nearest quarter) or halfway along an edge facing out. On land: dropped
        /// onto the ground, upright, keeping its heading. False when there is nothing to snap to.
        /// </summary>
        public static bool SnapStructure(WorldState w, StructureKind kind, int raftId, Vector3 pos, Quaternion rot, out Vector3 snapped, out Quaternion turned)
        {
            snapped = pos; turned = Quaternion.Identity;
            var def = StructureTable.Get(kind);
            if (def == null) return false;
            var forward = Vector3.Transform(Vector3.UnitZ, rot);
            if (raftId == 0)
            {
                snapped = new Vector3(pos.X, WorldGen.Height(pos.X, pos.Z), pos.Z);
                turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(forward.X, forward.Z));
                return true;
            }
            if (!w.Rafts.TryGetValue(raftId, out var r)) return false;
            // Pointing a little past the edge still means the cell you are next to.
            var cell = CellAt(pos);
            if (!r.Cells.ContainsKey(cell))
            {
                float best = 1.4f * 1.4f; bool found = false; var want = pos;
                foreach (var kv in r.Cells) { float d = Flat(kv.Key.LocalCentre - want).LengthSquared(); if (d < best) { best = d; cell = kv.Key; found = true; } }
                if (!found) return false;
            }
            int side;
            if (def.Snap == StructureSnap.CellCenter)
            {
                side = Math.Abs(forward.X) > Math.Abs(forward.Z) ? (forward.X > 0 ? 1 : 3) : (forward.Z >= 0 ? 0 : 2);
                snapped = cell.LocalCentre;
            }
            else
            {
                var off = pos - cell.LocalCentre;
                if (Math.Abs(off.X) + Math.Abs(off.Z) < 0.25f) off = forward;
                side = Math.Abs(off.X) > Math.Abs(off.Z) ? (off.X > 0 ? 1 : 3) : (off.Z >= 0 ? 0 : 2);
                snapped = cell.LocalCentre + SideDirection(side) * Half;
            }
            turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * MathF.PI / 2);
            return true;
        }

        /// <summary>Is this spot free and allowed? Hands back the snapped place either way it can.</summary>
        public static RejectReason CanPlaceStructure(WorldState w, StructureKind kind, int raftId, Vector3 pos, Quaternion rot, out Vector3 snapped, out Quaternion turned)
        {
            snapped = pos; turned = rot;
            var def = StructureTable.Get(kind);
            if (def == null || kind == StructureKind.Idol || def.Cost.Length == 0) return RejectReason.BadPlacement;
            if (raftId == 0 && !def.OnLand) return RejectReason.NeedsCell;
            if (raftId != 0 && !def.OnRaft) return RejectReason.BadPlacement;
            if (!SnapStructure(w, kind, raftId, pos, rot, out snapped, out turned)) return RejectReason.NeedsCell;

            if (raftId != 0)
            {
                var r = w.Rafts[raftId];
                if (def.Snap == StructureSnap.CellEdge)
                {
                    var outward = Vector3.Transform(Vector3.UnitZ, turned);
                    if (NeedsOpenWater(kind) && r.Cells.ContainsKey(CellAt(snapped + outward * Half))) return RejectReason.BadPlacement;
                }
                foreach (var kv in w.Structures)
                    if (kv.Value.RaftId == raftId && Vector3.DistanceSquared(kv.Value.Position, snapped) < 0.3f * 0.3f) return RejectReason.BadPlacement;
                return RejectReason.None;
            }

            if (snapped.Y < 0.2f || WorldGen.Normal(snapped.X, snapped.Z).Y < 0.84f) return RejectReason.BadPlacement;
            float radius = LandRadius(kind);
            foreach (var kv in w.Structures)
            {
                if (kv.Value.RaftId != 0) continue;
                float need = radius + LandRadius(kv.Value.Kind);
                if (Flat(kv.Value.Position - snapped).LengthSquared() < need * need) return RejectReason.BadPlacement;
            }
            var nodes = WorldGen.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                float dx = nodes[i].Position.X - snapped.X, dz = nodes[i].Position.Z - snapped.Z;
                if (dx * dx + dz * dz > 9) continue;
                if (i < w.Nodes.Length && w.Nodes[i].Health01 <= 0) continue;
                float need = radius * 0.8f + NodeTable.Get(nodes[i].Kind).Radius * nodes[i].Scale;
                if (dx * dx + dz * dz < need * need) return RejectReason.BadPlacement;
            }
            return RejectReason.None;
        }

        /// <summary>Elbow room a structure needs on land.</summary>
        static float LandRadius(StructureKind k) => k == StructureKind.WallPanel ? 0.45f : k == StructureKind.LanternPost ? 0.35f : k == StructureKind.Idol ? 1.6f : 0.75f;

        static Vector3 Flat(Vector3 v) => new Vector3(v.X, 0, v.Z);

        // ------------------------------------------------------------------ holding together

        /// <summary>
        /// Splits a set of cells into connected pieces, biggest first (ties go to the piece holding the lowest cell, so everybody
        /// agrees). One entry means the raft is whole.
        /// </summary>
        public static List<List<CellCoord>> Pieces(RaftState r)
        {
            var left = new HashSet<CellCoord>(r.Cells.Keys);
            var order = new List<CellCoord>(left); order.Sort(Compare);
            var pieces = new List<List<CellCoord>>(); var open = new Stack<CellCoord>();
            foreach (var start in order)
            {
                if (!left.Remove(start)) continue;
                var piece = new List<CellCoord>(); open.Push(start);
                while (open.Count > 0)
                {
                    var c = open.Pop(); piece.Add(c);
                    for (int s = 0; s < 4; s++) { var n = Side(c, s); if (left.Remove(n)) open.Push(n); }
                }
                piece.Sort(Compare); pieces.Add(piece);
            }
            pieces.Sort((a, b) => a.Count != b.Count ? b.Count.CompareTo(a.Count) : Compare(a[0], b[0]));
            return pieces;
        }

        static int Compare(CellCoord a, CellCoord b) => a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X);

        // ------------------------------------------------------------------ floating

        public const float ApeMass = 25f;           // kg, without luggage

        /// <summary>What the raft can carry before the deck goes under, kg.</summary>
        public static float Capacity(RaftState r) { float b = 0; foreach (var kv in r.Cells) b += CellTable.Get(kv.Value.Kind).Buoyancy; return b; }

        /// <summary>Weight of the hull itself, kg (already allowed for in Capacity).</summary>
        public static float HullMass(RaftState r) { float m = 0; foreach (var kv in r.Cells) m += CellTable.Get(kv.Value.Kind).Mass; return m; }

        /// <summary>Weight of everything built on it, kg.</summary>
        public static float StructureMass(WorldState w, int raftId)
        { float m = 0; foreach (var kv in w.Structures) if (kv.Value.RaftId == raftId) m += StructureTable.Get(kv.Value.Kind).Mass; return m; }

        /// <summary>How far the deck stands above still water for a load of 0..1 of capacity. Past 1 it goes under.</summary>
        public static float Freeboard(float load01) => load01 <= 1 ? 0.24f - 0.20f * Math.Max(0, load01) : Math.Max(-0.35f, 0.04f - 0.45f * (load01 - 1));
    }
}
