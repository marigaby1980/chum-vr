using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>
    /// Everything about the world that must not be lost: what exists, and every property that changes in steps. The writer
    /// compares each thing with a copy of what it said last and sends only the difference; a newcomer gets the difference from
    /// nothing. Continuous motion travels separately, see MotionCodec.
    /// </summary>
    static class StateCodec
    {
        static readonly PlayerState NoPlayer = new PlayerState { Name = "", FurColor = 0, Health = 0, Hunger = 0, Thirst = 0 };
        static readonly MonsterState NoMonster = new MonsterState();
        static readonly RaftState NoRaft = new RaftState();
        static readonly StructureState NoStructure = new StructureState();
        static readonly WorldItemState NoItem = new WorldItemState();
        static readonly TetherState NoTether = new TetherState();

        // Each Write starts a record, and takes it back if it turns out that nothing changed.
        // last == null means the other side has never heard of this thing.

        static int Begin(NetWriter w, Kind kind, int id, bool isNew)
        {
            int start = w.Position;
            w.Bits((uint)kind, 3); w.VarInt(id); w.Bool(isNew);
            return start;
        }

        static bool End(NetWriter w, int start, bool any)
        {
            if (!any) w.Rewind(start);
            return any;
        }

        static bool Put(NetWriter w, bool changed, ref bool any) { w.Bool(changed); any |= changed; return changed; }

        // ---- players

        public static bool Write(NetWriter w, PlayerState last, PlayerState now)
        {
            bool isNew = last == null, any = isNew; int start = Begin(w, Kind.Player, now.Id, isNew);
            last ??= NoPlayer;
            if (isNew) { var pose = now.Pose; pose.FrameRaft = 0; MotionCodec.Write(w, pose); } // where they wash ashore
            if (Put(w, last.Name != now.Name, ref any)) w.Text(now.Name, 24);
            if (Put(w, last.FurColor != now.FurColor, ref any)) w.UInt(now.FurColor);
            if (Put(w, last.Life != now.Life || last.LifeChangedAt != now.LifeChangedAt, ref any)) { w.Bits((uint)now.Life, 2); w.Double(now.LifeChangedAt); }
            if (Put(w, last.LostLimbs != now.LostLimbs, ref any)) w.Byte((byte)now.LostLimbs);
            if (Put(w, last.Hunt != now.Hunt, ref any)) w.Bits((uint)now.Hunt, 3);
            if (Put(w, !SameInHand(last.HeldL, now.HeldL), ref any)) ActionCodec.Stack(w, now.HeldL, true);
            if (Put(w, !SameInHand(last.HeldR, now.HeldR), ref any)) ActionCodec.Stack(w, now.HeldR, true);
            if (Put(w, last.WornBack != now.WornBack || last.WornBody != now.WornBody, ref any)) { w.VarUInt((uint)now.WornBack); w.VarUInt((uint)now.WornBody); }
            if (Put(w, last.Kills != now.Kills || last.Deaths != now.Deaths, ref any)) { w.VarUInt(now.Kills); w.VarUInt(now.Deaths); }
            if (Put(w, last.GrabbedBy != now.GrabbedBy, ref any)) w.VarInt(now.GrabbedBy);
            WriteWounds(w, last.Wounds, now.Wounds, ref any);
            return End(w, start, any);
        }

        public static void Read(ref NetReader r, PlayerState p, bool isNew)
        {
            if (isNew) MotionCodec.Read(ref r, out p.Pose);
            if (r.Bool()) p.Name = r.Text(24);
            if (r.Bool()) p.FurColor = r.UInt();
            if (r.Bool()) { p.Life = (LifeState)Math.Min(r.Bits(2), 2); p.LifeChangedAt = r.Double(); }
            if (r.Bool()) p.LostLimbs = (LimbFlags)r.Byte();
            if (r.Bool()) p.Hunt = (HuntPhase)r.Bits(3);
            if (r.Bool()) p.HeldL = ActionCodec.Stack(ref r);
            if (r.Bool()) p.HeldR = ActionCodec.Stack(ref r);
            if (r.Bool()) { p.WornBack = (ItemId)r.VarUInt(); p.WornBody = (ItemId)r.VarUInt(); }
            if (r.Bool()) { p.Kills = (ushort)r.VarUInt(); p.Deaths = (ushort)r.VarUInt(); }
            if (r.Bool()) p.GrabbedBy = r.VarInt();
            ReadWounds(ref r, p.Wounds);
        }

        public static void Copy(PlayerState now, PlayerState last)
        {
            last.Id = now.Id; last.Name = now.Name; last.FurColor = now.FurColor; last.Life = now.Life; last.LifeChangedAt = now.LifeChangedAt; last.LostLimbs = now.LostLimbs;
            last.Hunt = now.Hunt; last.HeldL = now.HeldL; last.HeldR = now.HeldR; last.WornBack = now.WornBack; last.WornBody = now.WornBody;
            last.Kills = now.Kills; last.Deaths = now.Deaths; last.GrabbedBy = now.GrabbedBy;
            CopyWounds(now.Wounds, last.Wounds); CopyMotion(now, last);
        }

        // Where things are goes out through MotionCodec, but the copy kept for newcomers should not be out of date.
        public static void CopyMotion(PlayerState now, PlayerState last) { last.Pose = now.Pose; }
        public static void CopyMotion(MonsterState now, MonsterState last)
        { last.Position = now.Position; last.Rotation = now.Rotation; last.Velocity = now.Velocity; last.Action = now.Action; last.ActionStart = now.ActionStart; last.Rage01 = now.Rage01; }
        public static void CopyMotion(RaftState now, RaftState last)
        { last.Position = now.Position; last.Rotation = now.Rotation; last.Velocity = now.Velocity; last.AngularVelocity = now.AngularVelocity; }
        public static void CopyMotion(WorldItemState now, WorldItemState last)
        { last.Position = now.Position; last.Rotation = now.Rotation; last.Velocity = now.Velocity; }

        static bool SameInHand(ItemStack a, ItemStack b) =>
            a.IsEmpty ? b.IsEmpty : a.Id == b.Id && a.Count == b.Count && ActionCodec.Coarse(a.Durability) == ActionCodec.Coarse(b.Durability);

        // ---- monsters

        public static bool Write(NetWriter w, MonsterState last, MonsterState now)
        {
            bool isNew = last == null, any = isNew; int start = Begin(w, Kind.Monster, now.Id, isNew);
            last ??= NoMonster;
            if (isNew) { w.VarUInt((uint)now.Kind); w.Bits(Quant.Pack(now.Scale, 0, 128, 10), 10); MotionCodec.Write(w, now); }
            if (Put(w, Quant.Unit(last.Health01, 8) != Quant.Unit(now.Health01, 8), ref any)) w.Bits(Quant.Unit(now.Health01, 8), 8);
            if (Put(w, last.LostParts != now.LostParts, ref any)) w.UShort(now.LostParts);
            if (Put(w, last.ButcherStage != now.ButcherStage, ref any)) w.Bits(now.ButcherStage, 3);
            if (Put(w, last.TargetPlayer != now.TargetPlayer || last.TargetRaft != now.TargetRaft, ref any)) { w.VarUInt(now.TargetPlayer); w.VarInt(now.TargetRaft); }
            WriteWounds(w, last.Wounds, now.Wounds, ref any);
            return End(w, start, any);
        }

        public static void Read(ref NetReader r, MonsterState m, bool isNew, double time)
        {
            if (isNew)
            {
                m.Kind = (MonsterKind)Math.Min(r.VarUInt(), 255); m.Scale = Math.Max(0.05f, Quant.Unpack(r.Bits(10), 0, 128));
                MotionCodec.Read(ref r, time, out var s);
                m.Position = s.Position; m.Rotation = s.Rotation; m.Velocity = s.Velocity; m.Action = s.Action; m.ActionStart = s.ActionStart; m.Rage01 = s.Rage;
            }
            if (r.Bool()) m.Health01 = Quant.Unit(r.Bits(8), 8);
            if (r.Bool()) m.LostParts = r.UShort();
            if (r.Bool()) m.ButcherStage = (byte)r.Bits(3);
            if (r.Bool()) { m.TargetPlayer = (byte)r.VarUInt(); m.TargetRaft = r.VarInt(); }
            ReadWounds(ref r, m.Wounds);
        }

        public static void Copy(MonsterState now, MonsterState last)
        {
            last.Id = now.Id; last.Kind = now.Kind; last.Scale = now.Scale; last.Health01 = now.Health01; last.LostParts = now.LostParts; last.ButcherStage = now.ButcherStage;
            last.TargetPlayer = now.TargetPlayer; last.TargetRaft = now.TargetRaft;
            CopyWounds(now.Wounds, last.Wounds); CopyMotion(now, last);
        }

        // ---- wounds: a short list where new ones are added at the end and old ones fall off the front

        static void WriteWounds(NetWriter w, List<WoundMark> last, List<WoundMark> now, ref bool any)
        {
            if (!Put(w, !SameFrom(last, 0, now) || last.Count != now.Count, ref any)) return;
            int drop = 0; while (drop < last.Count && !SameFrom(last, drop, now)) drop++;
            int kept = last.Count - drop;
            w.VarUInt((uint)drop); w.VarUInt((uint)(now.Count - kept));
            for (int i = kept; i < now.Count; i++)
            {
                var m = now[i];
                Quant.Loose(w, m.Position, 256); w.Bits(Quant.Pack(m.Radius, 0, 128, 8), 8); w.Float(m.Bornf); w.Bits((uint)m.Part, 4);
            }
        }

        /// <summary>Is now what you get by dropping the first few of last and adding to the end?</summary>
        static bool SameFrom(List<WoundMark> last, int drop, List<WoundMark> now)
        {
            int kept = last.Count - drop;
            if (kept > now.Count) return false;
            for (int i = 0; i < kept; i++)
            {
                var a = last[drop + i]; var b = now[i];
                if (a.Bornf != b.Bornf || a.Part != b.Part || a.Position != b.Position || a.Radius != b.Radius) return false;
            }
            return true;
        }

        static void ReadWounds(ref NetReader r, List<WoundMark> wounds)
        {
            if (!r.Bool()) return;
            int drop = r.Count(64), add = r.Count(64);
            if (drop > wounds.Count) { r.Fail(); return; }
            wounds.RemoveRange(0, drop);
            for (int i = 0; i < add && !r.Failed; i++)
                wounds.Add(new WoundMark { Position = Quant.Loose(ref r, 256), Radius = Quant.Unpack(r.Bits(8), 0, 128), Bornf = r.Float(), Part = (MonsterPart)r.Bits(4) });
            if (wounds.Count > 64) r.Fail();
        }

        static void CopyWounds(List<WoundMark> now, List<WoundMark> last) { last.Clear(); for (int i = 0; i < now.Count; i++) last.Add(now[i]); }

        // ---- rafts

        public static bool Write(NetWriter w, RaftState last, RaftState now)
        {
            bool isNew = last == null, any = isNew; int start = Begin(w, Kind.Raft, now.Id, isNew);
            last ??= NoRaft;
            if (isNew) MotionCodec.Write(w, now);
            if (Put(w, Quant.Unit(last.SailSet, 6) != Quant.Unit(now.SailSet, 6), ref any)) w.Bits(Quant.Unit(now.SailSet, 6), 6);
            if (Put(w, Steer(last.Rudder) != Steer(now.Rudder), ref any)) w.Bits(Steer(now.Rudder), 7);
            if (Put(w, last.AnchorDown != now.AnchorDown, ref any)) w.Bool(now.AnchorDown);
            if (Put(w, last.Version != now.Version, ref any)) w.VarInt(now.Version);
            foreach (var cell in now.Cells)
            {
                last.Cells.TryGetValue(cell.Key, out var before);
                uint health = Quant.Unit(cell.Value.Health01, 6);
                if (before.Kind == cell.Value.Kind && Quant.Unit(before.Health01, 6) == health) continue;
                w.Bool(true); any = true;
                w.Byte((byte)cell.Key.X); w.Byte((byte)cell.Key.Z); w.Bits((uint)cell.Value.Kind, 3); w.Bits(health, 6);
            }
            w.Bool(false);
            return End(w, start, any);
        }

        static uint Steer(float v) => Quant.Pack(v, -1, 63, 7);

        public static void Read(ref NetReader r, RaftState raft, bool isNew)
        {
            if (isNew) { MotionCodec.Read(ref r, out RaftSample s); raft.Position = s.Position; raft.Rotation = s.Rotation; raft.Velocity = s.Velocity; raft.AngularVelocity = s.Spin; }
            if (r.Bool()) raft.SailSet = Quant.Unit(r.Bits(6), 6);
            if (r.Bool()) raft.Rudder = Quant.Signed(ref r, 7);
            if (r.Bool()) raft.AnchorDown = r.Bool();
            if (r.Bool()) raft.Version = r.VarInt();
            while (r.Bool())
            {
                var at = new CellCoord((sbyte)r.Byte(), (sbyte)r.Byte());
                var cell = new RaftCell { Kind = (CellKind)r.Bits(3), Health01 = Quant.Unit(r.Bits(6), 6) };
                if (cell.Kind == CellKind.None || raft.Cells.Count >= 256) { r.Fail(); return; }
                raft.Cells[at] = cell;
            }
        }

        public static void Copy(RaftState now, RaftState last)
        {
            last.Id = now.Id; last.SailSet = now.SailSet; last.Rudder = now.Rudder; last.AnchorDown = now.AnchorDown; last.Version = now.Version;
            CopyMotion(now, last);
            foreach (var cell in now.Cells) last.Cells[cell.Key] = cell.Value; // the ones that are gone are dropped by the removal pass
        }

        // ---- structures

        public static bool Write(NetWriter w, StructureState last, StructureState now)
        {
            bool isNew = last == null, any = isNew; int start = Begin(w, Kind.Structure, now.Id, isNew);
            last ??= NoStructure;
            if (Put(w, last.Kind != now.Kind, ref any)) w.VarUInt((uint)now.Kind);
            if (Put(w, last.RaftId != now.RaftId || last.Position != now.Position || last.Rotation != now.Rotation, ref any))
            { w.VarInt(now.RaftId); Quant.Fine(w, now.Position); Quant.Rotation(w, now.Rotation, 14); }
            if (Put(w, Quant.Unit(last.Health01, 7) != Quant.Unit(now.Health01, 7), ref any)) w.Bits(Quant.Unit(now.Health01, 7), 7);
            if (Put(w, last.ContainerId != now.ContainerId, ref any)) w.VarInt(now.ContainerId);
            if (Put(w, last.Active != now.Active || last.UsedBy != now.UsedBy, ref any)) { w.Bool(now.Active); w.VarUInt(now.UsedBy); }
            float step = ValueStep(now.Kind);
            int a = Quant.Whole(now.ValueA * step), b = Quant.Whole(now.ValueB * 256);
            if (Put(w, a != Quant.Whole(last.ValueA * step) || b != Quant.Whole(last.ValueB * 256), ref any)) { w.VarInt(a); w.VarInt(b); }
            return End(w, start, any);
        }

        /// <summary>Fires count seconds and tick all the time, so whole seconds will do. Everything else is a lever, a level or an angle.</summary>
        static float ValueStep(StructureKind kind) => kind == StructureKind.Campfire || kind == StructureKind.Forge || kind == StructureKind.LanternPost ? 1 : 256;

        public static void Read(ref NetReader r, StructureState s)
        {
            if (r.Bool()) s.Kind = (StructureKind)Math.Min(r.VarUInt(), 255);
            if (r.Bool()) { s.RaftId = r.VarInt(); s.Position = Quant.Fine(ref r); s.Rotation = Quant.Rotation(ref r, 14); }
            if (r.Bool()) s.Health01 = Quant.Unit(r.Bits(7), 7);
            if (r.Bool()) s.ContainerId = r.VarInt();
            if (r.Bool()) { s.Active = r.Bool(); s.UsedBy = (byte)r.VarUInt(); }
            if (r.Bool()) { s.ValueA = r.VarInt() / ValueStep(s.Kind); s.ValueB = r.VarInt() / 256f; }
        }

        public static void Copy(StructureState now, StructureState last)
        {
            last.Id = now.Id; last.Kind = now.Kind; last.RaftId = now.RaftId; last.Position = now.Position; last.Rotation = now.Rotation; last.Health01 = now.Health01;
            last.ContainerId = now.ContainerId; last.Active = now.Active; last.UsedBy = now.UsedBy; last.ValueA = now.ValueA; last.ValueB = now.ValueB;
        }

        // ---- loose items

        public static bool Write(NetWriter w, WorldItemState last, WorldItemState now)
        {
            bool isNew = last == null, any = isNew; int start = Begin(w, Kind.Item, now.Id, isNew);
            last ??= NoItem;
            // A new frame of reference changes what the position means, so the two always travel together.
            if (Put(w, isNew || last.Motion != now.Motion || last.Frame != now.Frame || last.FrameId != now.FrameId, ref any)) { w.Bits((uint)now.Motion, 3); MotionCodec.Write(w, now); }
            if (Put(w, !last.Stack.Equals(now.Stack), ref any)) ActionCodec.Stack(w, now.Stack);
            if (Put(w, last.ContainerId != now.ContainerId || last.ContainerKind != now.ContainerKind, ref any)) { w.VarInt(now.ContainerId); w.Bits((uint)now.ContainerKind, 3); }
            if (Put(w, last.ThrownBy != now.ThrownBy || last.OwnerId != now.OwnerId, ref any)) { w.VarUInt(now.ThrownBy); w.VarUInt(now.OwnerId); }
            if (Put(w, last.SpawnedAt != now.SpawnedAt, ref any)) w.Double(now.SpawnedAt);
            return End(w, start, any);
        }

        /// <summary>True when the item changed its frame or way of moving, so motion from before no longer applies.</summary>
        public static bool Read(ref NetReader r, WorldItemState i)
        {
            bool moved = r.Bool();
            if (moved)
            {
                i.Motion = (ItemMotion)Math.Min(r.Bits(3), (uint)ItemMotion.Embedded);
                MotionCodec.Read(ref r, out ItemSample s);
                i.Frame = s.Frame; i.FrameId = s.FrameId; i.Position = s.Position; i.Rotation = s.Rotation; i.Velocity = s.Velocity;
            }
            if (r.Bool()) i.Stack = ActionCodec.Stack(ref r);
            if (r.Bool()) { i.ContainerId = r.VarInt(); i.ContainerKind = (ContainerKind)r.Bits(3); }
            if (r.Bool()) { i.ThrownBy = (byte)r.VarUInt(); i.OwnerId = (byte)r.VarUInt(); }
            if (r.Bool()) i.SpawnedAt = r.Double();
            return moved;
        }

        public static void Copy(WorldItemState now, WorldItemState last)
        {
            last.Id = now.Id; last.Stack = now.Stack; last.Motion = now.Motion; last.Frame = now.Frame; last.FrameId = now.FrameId; CopyMotion(now, last);
            last.ContainerId = now.ContainerId; last.ContainerKind = now.ContainerKind; last.ThrownBy = now.ThrownBy; last.OwnerId = now.OwnerId; last.SpawnedAt = now.SpawnedAt;
        }

        // ---- ropes

        public static bool Write(NetWriter w, TetherState last, TetherState now)
        {
            bool any = last == null; int start = Begin(w, Kind.Tether, now.Id, any);
            last ??= NoTether;
            if (Put(w, last.Player != now.Player || last.Hand != now.Hand || last.ItemEntity != now.ItemEntity || last.TiedToStructure != now.TiedToStructure, ref any))
            { w.VarUInt(now.Player); w.Bits((uint)now.Hand, 1); w.VarInt(now.ItemEntity); w.VarInt(now.TiedToStructure); }
            uint length = Quant.Pack(now.RestLength, 0, 32, 16), tension = Quant.Unit(now.Tension01, 5);
            if (Put(w, length != Quant.Pack(last.RestLength, 0, 32, 16) || tension != Quant.Unit(last.Tension01, 5), ref any)) { w.VarUInt(length); w.Bits(tension, 5); }
            return End(w, start, any);
        }

        public static void Read(ref NetReader r, TetherState t)
        {
            if (r.Bool()) { t.Player = (byte)r.VarUInt(); t.Hand = (Hand)r.Bits(1); t.ItemEntity = r.VarInt(); t.TiedToStructure = r.VarInt(); }
            if (r.Bool()) { t.RestLength = r.VarUInt() / 32f; t.Tension01 = Quant.Unit(r.Bits(5), 5); }
        }

        public static void Copy(TetherState now, TetherState last)
        {
            last.Id = now.Id; last.Player = now.Player; last.Hand = now.Hand; last.ItemEntity = now.ItemEntity; last.TiedToStructure = now.TiedToStructure;
            last.RestLength = now.RestLength; last.Tension01 = now.Tension01;
        }

        // ---- resource nodes: both sides start from "untouched"

        public static readonly NodeState Untouched = new NodeState { Health01 = 1 };

        public static bool Write(NetWriter w, int index, in NodeState last, in NodeState now)
        {
            if (Quant.Unit(last.Health01, 7) == Quant.Unit(now.Health01, 7) && last.RegrowAt == now.RegrowAt) return false;
            w.Bits((uint)Kind.Node, 3); w.VarInt(index); w.Bool(false);
            w.Bits(Quant.Unit(now.Health01, 7), 7);
            w.Bool(now.RegrowAt != 0); if (now.RegrowAt != 0) w.Double(now.RegrowAt);
            return true;
        }

        public static NodeState ReadNode(ref NetReader r) => new NodeState { Health01 = Quant.Unit(r.Bits(7), 7), RegrowAt = r.Bool() ? r.Double() : 0 };
    }
}
