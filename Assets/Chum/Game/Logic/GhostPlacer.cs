using System;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;

namespace Chum.Game
{
    /// <summary>The see-through preview of what the hammer would build, and the command that builds it.</summary>
    public struct Ghost
    {
        public bool Show;
        public string Model;
        public Vector3 Position; public Quaternion Rotation; // world
        public RejectReason Verdict;
        public ClientCommand Command;
        public int Raft, Structure; public CellCoord Cell; // what a take-apart or repair blow would land on
        public bool Good => Show && Verdict == RejectReason.None;
    }

    public static class GhostPlacer
    {
        /// <summary>
        /// from, along: the line of sight over the head of the hammer. turn: extra turn in radians the player asked for. Uses
        /// RaftBuilding for every decision, so green here is yes on the server.
        /// </summary>
        public static Ghost Place(WorldState w, Inventory inv, in Blueprint what, Vector3 head, Vector3 from, Vector3 along, float turn)
        {
            var g = new Ghost { Model = what.Model, Rotation = Quaternion.Identity, Verdict = RejectReason.TooFar };
            along = SimMath.SafeNormalize(along, Vector3.UnitZ);
            const float reach = RaftBuilding.BuildReach + 0.8f;
            float yaw = MathF.Atan2(along.X, along.Z) + turn;

            // What the line meets first: a deck (or the open water right next to one), the ground, or the sea.
            RaftState raft = null; float hit = reach; var at = from + along * hit; bool ground = false;
            foreach (var kv in w.Rafts)
            {
                var r = kv.Value; var o = r.ToLocal(from); var d = Vector3.Transform(along, Quaternion.Conjugate(r.Rotation));
                if (d.Y > -0.02f || o.Y < 0) continue;
                float t = -o.Y / d.Y; if (t >= hit) continue;
                var p = o + d * t; if (!RaftBuilding.OverDeck(r, p, what.Cell == CellKind.LogFloat ? 1.3f : 0.55f)) continue;
                raft = r; hit = t; at = r.ToWorld(p);
            }
            for (float t = 0.2f; t < hit; t += 0.12f)
            {
                var p = from + along * t; float h = WorldGen.Height(p.X, p.Z);
                if (p.Y > h && (p.Y > 0 || h >= 0)) continue;
                ground = p.Y <= h; at = new Vector3(p.X, ground ? h : 0, p.Z); hit = t; raft = null; break;
            }

            if (what.Dismantle) { Target(w, raft, at, ref g); return Within(g, head); }
            if (what.Cell == CellKind.LogFloat)
            {
                g.Show = raft != null || hit < reach;
                if (raft != null && RaftBuilding.SnapCell(raft, at, out var cell))
                {
                    g.Raft = raft.Id; g.Cell = cell; g.Position = raft.ToWorld(cell.LocalCentre); g.Rotation = raft.Rotation;
                    g.Verdict = RaftBuilding.CanPlaceCell(w, raft.Id, cell); g.Command = ClientCommand.PlaceCell(raft.Id, cell, g.Position, yaw);
                }
                else
                {
                    at.Y = MathF.Max(0, at.Y); g.Position = at + new Vector3(0, 0.16f, 0); g.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
                    g.Verdict = RaftBuilding.CanStartRaft(w, at, yaw); g.Command = ClientCommand.PlaceCell(0, default, at, yaw);
                }
            }
            else if (what.IsUpgrade)
            {
                if (raft == null) return g;
                var cell = RaftBuilding.CellAt(raft.ToLocal(at)); if (!raft.Cells.TryGetValue(cell, out var now)) return g;
                g.Show = true; g.Raft = raft.Id; g.Cell = cell; g.Position = raft.ToWorld(cell.LocalCentre + new Vector3(0, 0.02f, 0)); g.Rotation = raft.Rotation;
                var next = CellTable.NextUpgrade(now.Kind); g.Verdict = next != null && next.Kind == what.Cell ? RejectReason.None : RejectReason.BadPlacement;
                g.Command = ClientCommand.UpgradeCell(raft.Id, cell);
            }
            else
            {
                if (raft == null && !ground) return g;
                // Front towards the builder; edge pieces are turned outwards by the rules anyway.
                var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw + MathF.PI); g.Show = true; g.Raft = raft != null ? raft.Id : 0;
                var pos = raft != null ? raft.ToLocal(at) : at; var rot = raft != null ? Quaternion.Conjugate(raft.Rotation) * facing : facing;
                g.Verdict = RaftBuilding.CanPlaceStructure(w, what.Structure, g.Raft, pos, rot, out var snapped, out var turned);
                g.Position = raft != null ? raft.ToWorld(snapped) : snapped; g.Rotation = raft != null ? raft.Rotation * turned : turned;
                g.Command = ClientCommand.PlaceStructure(what.Structure, g.Raft, snapped, turned);
            }
            g = Within(g, head);
            if (g.Verdict == RejectReason.None && !BuildWheel.Affordable(w, inv, head, what)) g.Verdict = RejectReason.MissingIngredients;
            return g;
        }

        static Ghost Within(Ghost g, Vector3 head) { if (g.Show && Vector3.Distance(g.Position, head) > RaftBuilding.BuildReach) g.Verdict = RejectReason.TooFar; return g; }

        /// <summary>The structure or bare cell a hammer blow at this spot means.</summary>
        public static bool Target(WorldState w, RaftState raft, Vector3 at, ref Ghost g)
        {
            StructureState found = null; float best = 0.62f * 0.62f;
            foreach (var kv in w.Structures)
            {
                var s = kv.Value; if (s.Kind == StructureKind.Idol || s.RaftId != (raft != null ? raft.Id : 0)) continue;
                var p = at - w.WorldPosition(s); float over = MathF.Max(0, MathF.Abs(p.Y - 0.5f) - 0.9f), d = p.X * p.X + p.Z * p.Z + over * over;
                if (d < best) { best = d; found = s; }
            }
            if (found != null)
            {
                g.Structure = found.Id; g.Raft = found.RaftId; g.Cell = found.RaftId != 0 ? RaftBuilding.CellOf(found) : default; g.Model = StructureTable.Get(found.Kind).Model;
                g.Position = w.WorldPosition(found); g.Rotation = w.WorldRotation(found);
            }
            else
            {
                if (raft == null) return false;
                var cell = RaftBuilding.CellAt(raft.ToLocal(at)); if (!raft.Cells.TryGetValue(cell, out var c)) return false;
                g.Structure = 0; g.Raft = raft.Id; g.Cell = cell; g.Model = CellTable.Get(c.Kind).Model; g.Position = raft.ToWorld(cell.LocalCentre + new Vector3(0, 0.02f, 0)); g.Rotation = raft.Rotation;
            }
            g.Show = true; g.Verdict = RejectReason.None; g.Command = ClientCommand.Dismantle(g.Raft, g.Cell, g.Structure);
            return true;
        }
    }
}
