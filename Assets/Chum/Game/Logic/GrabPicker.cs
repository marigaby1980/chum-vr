using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Game
{
    public enum GrabKind : byte { None, Item, Container, Node, Coconut, Structure, Edge, Ladder, Pole, Friend, OtherHand, Holster, Pack }

    /// <summary>What a closing hand would take. Id is an item, node, structure, raft or player id, or a belt slot.</summary>
    public struct GrabTarget
    {
        public GrabKind Kind;
        public int Id;
        public Vector3 Point;       // world
        public float Score;         // metres, roughly; lower wins
        public bool Is(in GrabTarget o) => Kind == o.Kind && Id == o.Id;
    }

    /// <summary>What the picker needs to know about the player.</summary>
    public struct Reach
    {
        public Vector3 Head, Palm; public Quaternion HeadRotation, Rotation;
        public byte Player;
        public Inventory Inventory; public HashSet<int> Taken;
        public bool OtherHolds; public Vector3 OtherNearest; // the nearest point of whatever the other hand holds
    }

    /// <summary>The part of a structure that a hand works, and what it says when you reach for it.</summary>
    public struct Lever
    {
        public StructureKind Kind; public Vector3 At; public float Radius; public string Verb, Name;

        static readonly Lever[] all =
        {
            new Lever { Kind = StructureKind.Mast, At = new Vector3(0, 1.0f, -0.18f), Radius = 0.30f, Verb = "Pull", Name = "Sail rope" },
            new Lever { Kind = StructureKind.Rudder, At = new Vector3(0, 0.55f, -0.40f), Radius = 0.32f, Verb = "Hold", Name = "Tiller" },
            new Lever { Kind = StructureKind.Anchor, At = new Vector3(0, 0.35f, 0), Radius = 0.36f, Verb = "Drop or raise", Name = "Anchor" },
            new Lever { Kind = StructureKind.Ballista, At = new Vector3(0, 0.85f, -0.60f), Radius = 0.36f, Verb = "Aim", Name = "Ballista" },
            new Lever { Kind = StructureKind.StashChest, At = new Vector3(0, 0.42f, 0), Radius = 0.42f, Verb = "Open", Name = "Stash Chest" },
            new Lever { Kind = StructureKind.RainCatcher, At = new Vector3(0, 0.62f, 0), Radius = 0.42f, Verb = "Drink", Name = "Rain Catcher" },
            new Lever { Kind = StructureKind.Campfire, At = new Vector3(0, 0.20f, 0), Radius = 0.46f, Verb = "Light", Name = "Campfire" },
            new Lever { Kind = StructureKind.Forge, At = new Vector3(0, 0.62f, 0.25f), Radius = 0.46f, Verb = "Light", Name = "Forge" },
            new Lever { Kind = StructureKind.LanternPost, At = new Vector3(0, 1.15f, 0), Radius = 0.40f, Verb = "Light", Name = "Lantern" },
        };

        public static bool Of(StructureKind kind, out Lever lever) { foreach (var l in all) if (l.Kind == kind) { lever = l; return true; } lever = default; return false; }
        public Vector3 World(WorldState w, StructureState s) => w.WorldPosition(s) + Vector3.Transform(At, w.WorldRotation(s));
    }

    /// <summary>Chooses what a hand is reaching for. Everything is arithmetic on the world state, so what is highlighted is exactly what will be taken.</summary>
    public static class GrabPicker
    {
        public const float Direct = 0.21f;          // from the palm to the thing itself
        const float FarReach = 1.15f, FarCone = 0.90f; // a hand stretched towards something on the ground or in the water also counts

        static Dictionary<int, List<int>> nodeGrid; static float widest;
        static int Key(int x, int z) => (x + 512) * 1024 + z + 512;
        static int Square(float v) => (int)MathF.Floor(v / 8);

        static void BuildGrid()
        {
            nodeGrid = new Dictionary<int, List<int>>(); var nodes = WorldGen.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                int k = Key(Square(nodes[i].Position.X), Square(nodes[i].Position.Z));
                if (!nodeGrid.TryGetValue(k, out var l)) nodeGrid[k] = l = new List<int>();
                l.Add(i); widest = MathF.Max(widest, NodeTable.Get(nodes[i].Kind).Radius * nodes[i].Scale);
            }
        }

        /// <summary>Indices of nodes whose trunk or heap might be within reach of a point.</summary>
        public static void NodesNear(Vector3 p, float reach, List<int> into)
        {
            if (nodeGrid == null) BuildGrid();
            into.Clear(); float r = reach + widest;
            for (int x = Square(p.X - r); x <= Square(p.X + r); x++)
                for (int z = Square(p.Z - r); z <= Square(p.Z + r); z++)
                    if (nodeGrid.TryGetValue(Key(x, z), out var l)) into.AddRange(l);
        }

        static readonly List<int> near = new List<int>();

        public static GrabTarget Pick(in Reach me, WorldState w)
        {
            var best = new GrabTarget { Score = float.MaxValue };
            // Things on your own body win, whatever happens to be lying behind you.
            var zone = BodyZones.At(me.Palm, me.Head, me.HeadRotation); int slot = BodyZones.BeltSlot(zone);
            if (slot >= 0 && !me.Inventory.Belt[slot].IsEmpty) return new GrabTarget { Kind = GrabKind.Holster, Id = slot, Point = me.Palm };
            // Either shoulder opens the pack, unless something hangs there.
            if (zone == BodyZone.Pack || zone == BodyZone.Sling) return new GrabTarget { Kind = GrabKind.Pack, Point = me.Palm };
            if (me.OtherHolds) { float d = Vector3.Distance(me.Palm, me.OtherNearest); if (d < 0.17f) Offer(ref best, GrabKind.OtherHand, 0, me.OtherNearest, d - 0.05f); }
            Items(me, w, ref best); Structures(me, w, ref best); Nodes(me, w, ref best); Holds(me, w, ref best);
            return best.Kind == GrabKind.None ? default : best;
        }

        static void Offer(ref GrabTarget best, GrabKind kind, int id, Vector3 at, float score) { if (score < best.Score) best = new GrabTarget { Kind = kind, Id = id, Point = at, Score = score }; }

        static void Items(in Reach me, WorldState w, ref GrabTarget best)
        {
            var along = Vector3.Normalize(Vector3.Transform(new Vector3(0, -0.6f, 0.8f), me.Rotation)); // between fingers and palm
            foreach (var kv in w.Items)
            {
                var it = kv.Value;
                if (me.Taken != null && me.Taken.Contains(it.Id)) continue;
                var p = w.WorldPosition(it);
                if (Vector3.DistanceSquared(p, me.Palm) > 9) continue;
                bool box = it.ContainerId != 0; if (!box && it.Stack.IsEmpty) continue;
                var def = box ? null : ItemTable.Get(it.Stack.Id);
                // Long things can be taken anywhere along the shaft.
                var up = Vector3.Transform(Vector3.UnitY, w.WorldRotation(it)); float length = def != null ? def.Reach : 0;
                float t = length > 0.3f ? Math.Clamp(Vector3.Dot(me.Palm - p, up), -length * 0.35f, length) : 0; var at = p + up * t;
                if (Vector3.Distance(at, me.Head) > Tuning.InteractReach) continue;
                float d = Vector3.Distance(at, me.Palm), size = box ? 0.26f : 0; var kind = box ? GrabKind.Container : GrabKind.Item;
                if (d < Direct + size) { Offer(ref best, kind, it.Id, at, MathF.Max(0, d - size)); continue; }
                if (d > FarReach) continue;
                float cone = Vector3.Dot(at - me.Palm, along) / d;
                if (cone > FarCone) Offer(ref best, kind, it.Id, at, 0.25f + d * 0.4f + (1 - cone) * 2);
            }
        }

        static void Structures(in Reach me, WorldState w, ref GrabTarget best)
        {
            foreach (var kv in w.Structures)
            {
                var s = kv.Value; if (!Lever.Of(s.Kind, out var lever)) continue;
                var at = lever.World(w, s); float d = Vector3.Distance(at, me.Palm);
                if (d < lever.Radius && !(s.Kind == StructureKind.Ballista && s.UsedBy != 0 && s.UsedBy != me.Player)) Offer(ref best, GrabKind.Structure, s.Id, at, 0.05f + d * 0.5f);
            }
        }

        static void Nodes(in Reach me, WorldState w, ref GrabTarget best)
        {
            NodesNear(me.Palm, 1.8f, near); var nodes = WorldGen.Nodes;
            for (int k = 0; k < near.Count; k++)
            {
                int i = near[k]; var n = nodes[i]; var def = NodeTable.Get(n.Kind);
                if (i >= w.Nodes.Length || w.Nodes[i].Health01 <= 0) continue;
                if (n.Kind == NodeKind.PalmTree)
                {
                    if (w.Nodes[i].RegrowAt > w.Time) continue; // still standing, but its coconuts are gone
                    // Coconuts hang under the crown. Trunks lean, so anywhere up there within an arm's length will do.
                    float dy = me.Palm.Y - (n.Position.Y + (def.Height - 0.5f) * n.Scale);
                    if (dy > -1.3f && dy < 1.0f && Flat(me.Palm - n.Position) < 1.7f) Offer(ref best, GrabKind.Coconut, i, me.Palm, 0.16f);
                    continue;
                }
                if (!NodeTable.IsHandPulled(n.Kind)) continue;
                float side = MathF.Max(0, Flat(me.Palm - n.Position) - def.Radius * n.Scale), y = me.Palm.Y - n.Position.Y, over = MathF.Max(0, MathF.Max(y - def.Height * n.Scale, -0.35f - y)), d = MathF.Sqrt(side * side + over * over);
                if (d < 0.16f) Offer(ref best, GrabKind.Node, i, me.Palm, 0.10f + d);
            }
        }

        static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);

        static void Holds(in Reach me, WorldState w, ref GrabTarget best)
        {
            foreach (var kv in w.Rafts)
            {
                var r = kv.Value; if (Vector3.DistanceSquared(r.Position, me.Palm) > 1600) continue;
                var local = r.ToLocal(me.Palm); if (local.Y < -1.6f || local.Y > 4.5f) continue;
                float d = EdgeDistance(r, local);
                if (d < 0.19f) Offer(ref best, GrabKind.Edge, r.Id, me.Palm, 0.12f + d);
            }
            foreach (var kv in w.Structures)
            {
                var s = kv.Value; bool ladder = s.Kind == StructureKind.Ladder; if (!ladder && s.Kind != StructureKind.Mast) continue;
                var p = Vector3.Transform(me.Palm - w.WorldPosition(s), Quaternion.Conjugate(w.WorldRotation(s)));
                if (ladder && MathF.Abs(p.X) < 0.42f && p.Y > -1.4f && p.Y < 0.45f && MathF.Abs(p.Z) < 0.28f) Offer(ref best, GrabKind.Ladder, s.Id, me.Palm, 0.10f);
                if (!ladder && p.Y > 0.3f && p.Y < 4.3f && Flat(p) < 0.26f) Offer(ref best, GrabKind.Pole, s.Id, me.Palm, 0.18f + Flat(p));
            }
            foreach (var kv in w.Players)
            {
                var o = kv.Value; if (o.Id == me.Player || o.Life != LifeState.Alive) continue;
                float l = Vector3.Distance(o.Pose.HandL, me.Palm), r = Vector3.Distance(o.Pose.HandR, me.Palm);
                if (MathF.Min(l, r) < 0.2f) Offer(ref best, GrabKind.Friend, o.Id * 2 + (r < l ? 1 : 0), l < r ? o.Pose.HandL : o.Pose.HandR, 0.08f + MathF.Min(l, r));
            }
        }

        /// <summary>How far a raft-local point is from the nearest open rim of the deck; large when there is none about.</summary>
        public static float EdgeDistance(RaftState r, Vector3 local)
        {
            float best = 100; var c = RaftBuilding.CellAt(local); const float half = Tuning.CellSize / 2;
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    var cell = new CellCoord(c.X + x, c.Z + z); if (!r.Cells.ContainsKey(cell)) continue;
                    for (int s = 0; s < 4; s++)
                    {
                        if (r.Cells.ContainsKey(RaftBuilding.Side(cell, s))) continue;
                        var outward = RaftBuilding.SideDirection(s); var along = new Vector3(outward.Z, 0, -outward.X); var mid = cell.LocalCentre + outward * half;
                        float t = Math.Clamp(Vector3.Dot(local - mid, along), -half, half), y = Math.Clamp(local.Y, -Tuning.DeckThickness, 0);
                        best = MathF.Min(best, Vector3.Distance(local, new Vector3(mid.X, y, mid.Z) + along * t));
                    }
                }
            return best;
        }
    }
}
