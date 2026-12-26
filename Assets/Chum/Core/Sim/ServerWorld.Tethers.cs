using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // Ropes: from a hand, a cleat or a ballista to whatever the point is stuck in. They pull on both ends.
    public sealed partial class ServerWorld
    {
        sealed class Line
        {
            public readonly TetherState S = new TetherState();
            public Loose Head;
            public float ReelLeft = SimTuning.ReelPerSecond; // metres that may still be wound in, topped up every tick
            public double TautSince;
        }

        readonly List<Line> lines = new List<Line>(16);

        Line FindLine(int id) { for (int i = 0; i < lines.Count; i++) if (lines[i].S.Id == id) return lines[i]; return null; }
        bool HasTether(Loose l) { for (int i = 0; i < lines.Count; i++) if (lines[i].Head == l) return true; return false; }
        Line LineIn(Player p, Hand hand) { for (int i = 0; i < lines.Count; i++) if (lines[i].S.Player == p.Id && lines[i].S.Hand == hand && lines[i].S.TiedToStructure == 0) return lines[i]; return null; }

        void PayOut(byte player, Hand hand, Loose head, int structure)
        {
            var l = new Line { Head = head }; l.S.Id = NewId(); l.S.Player = player; l.S.Hand = hand; l.S.ItemEntity = head.S.Id; l.S.TiedToStructure = structure; l.S.RestLength = 1;
            lines.Add(l); State.Tethers[l.S.Id] = l.S;
        }

        void DropLine(Line l) { lines.Remove(l); State.Tethers.Remove(l.S.Id); }
        void DropTethersOn(Loose head) { for (int i = lines.Count - 1; i >= 0; i--) if (lines[i].Head == head) DropLine(lines[i]); }
        void CutTethersOf(Player p, Hand hand) { for (int i = lines.Count - 1; i >= 0; i--) if (lines[i].S.Player == p.Id && lines[i].S.Hand == hand && lines[i].S.TiedToStructure == 0) DropLine(lines[i]); }

        void TickTethers()
        {
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                var l = lines[i]; var s = l.S;
                l.ReelLeft = MathF.Min(SimTuning.ReelPerSecond * 0.5f, l.ReelLeft + SimTuning.ReelPerSecond * dt);
                if (l.Head.Gone) { DropLine(l); continue; }
                Vector3 hold; Raft mine = null; Player p = null;
                if (s.TiedToStructure != 0)
                {
                    if (!State.Structures.TryGetValue(s.TiedToStructure, out var st)) { DropLine(l); continue; }
                    hold = State.WorldPosition(st) + new Vector3(0, 0.6f, 0); mine = FindRaft(st.RaftId);
                }
                else
                {
                    p = Find(s.Player);
                    if (p == null || !p.Alive) { DropLine(l); continue; }
                    hold = p.HandAt(s.Hand); mine = FindRaft(p.OnRaft);
                }
                var end = PlaceOf(l.Head); var to = end - hold; float d = to.Length(); var dir = d > 1e-3f ? to / d : Vector3.UnitY; var head = l.Head.S;

                if (head.Motion == ItemMotion.Flying)
                {
                    s.RestLength = Math.Clamp(MathF.Max(s.RestLength, d + 0.5f), 1, SimTuning.RopeLength); s.Tension01 = 0;
                    if (d > SimTuning.RopeLength) { float outward = Vector3.Dot(head.Velocity, dir); if (outward > 0) head.Velocity -= dir * (outward * 1.1f); head.Position = hold + dir * SimTuning.RopeLength; }
                    continue;
                }
                float stretch = MathF.Max(0, d - s.RestLength);
                if (head.Motion != ItemMotion.Embedded)
                {
                    // Nothing on the hook: it just comes along, bumping over the bottom.
                    s.Tension01 = 0;
                    if (p != null && d < 1.5f && s.RestLength < 2) { if (ReturnToHand(p, s.Hand, l.Head)) continue; }
                    if (stretch <= 0) continue;
                    var at = end - dir * MathF.Min(stretch, 9 * dt); at.Y = MathF.Max(at.Y, WorldGen.Height(at.X, at.Z) + 0.05f);
                    if (head.Frame != AnchorKind.World) LetFall(l.Head, at, State.WorldRotation(head), Vector3.Zero); else head.Position = at;
                    if (head.Motion == ItemMotion.Resting && WorldGen.Depth(at.X, at.Z) > 0.2f) head.Motion = l.Head.Buoyant ? ItemMotion.Floating : ItemMotion.Sinking;
                    continue;
                }

                s.Tension01 = Math.Clamp(stretch / SimTuning.RopeStretch, 0, 1); float pull = stretch * SimTuning.RopePull;
                if (stretch > 0)
                {
                    if (head.Frame == AnchorKind.Monster)
                    {
                        var m = FindMonster(head.FrameId);
                        if (m != null) m.Shove -= dir * MathF.Min(1.2f, pull / (450 * m.Radius * m.Radius * m.Def.Length * m.S.Scale) * dt);
                    }
                    else if (head.Frame == AnchorKind.Raft) { var other = FindRaft(head.FrameId); if (other != null && other != mine) PushRaft(other, end, dir * (-pull * dt)); }
                    if (mine != null) PushRaft(mine, hold, dir * (pull * dt));
                }
                if (s.Tension01 < 1) { l.TautSince = 0; continue; }
                if (l.TautSince == 0) { l.TautSince = Now; continue; }
                if (Now - l.TautSince < 0.25) continue; // a jerk is forgiven, a steady haul is not
                Emit(new GameEvent { Type = EventType.TetherSnapped, A = s.Id, P = hold + dir * (d * 0.5f) }); DropLine(l);
            }
        }

        bool ReturnToHand(Player p, Hand hand, Loose head)
        {
            if (!p.HasArm(hand) || !p.Inv.Hands[(int)hand].IsEmpty) return false;
            p.Inv.Hands[(int)hand] = head.S.Stack; InventoryOps.Touch(p.Inv); MirrorHands(p); Vanish(head);
            return true;
        }
    }
}
