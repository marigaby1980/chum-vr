using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Net
{
    // What one unreliable update says about each kind of thing. Every update stands alone, so a lost one is simply
    // replaced by the next.

    struct MonsterSample
    {
        public Vector3 Position, Velocity;
        public Quaternion Rotation;
        public MonsterAction Action;
        public double ActionStart;
        public float Rage;
    }

    struct RaftSample
    {
        public Vector3 Position, Velocity, Spin;
        public Quaternion Rotation;
    }

    struct ItemSample
    {
        public AnchorKind Frame;
        public int FrameId;
        public Vector3 Position, Velocity;
        public Quaternion Rotation;
    }

    struct VitalsSample { public float Health, Hunger, Thirst, Bleeding, HuntMeter, Loudness; }

    struct SkySample
    {
        public float Hour, Storm01, WindHeading, WindSpeed;
        public bool BeaconLit;
    }

    static class MotionCodec
    {
        // ---- bodies: about 35 bytes. Positions are raft-local when FrameRaft is set, hands are relative to the head.

        const float ArmSpan = 2.046f;

        public static void Write(NetWriter w, in PlayerPose p)
        {
            w.Bool(p.FrameRaft != 0);
            if (p.FrameRaft != 0) { w.VarInt(p.FrameRaft); Quant.Deck(w, p.Head); }
            else Quant.Fine(w, p.Head);
            Quant.Vector(w, p.HandL - p.Head, ArmSpan, 11); Quant.Vector(w, p.HandR - p.Head, ArmSpan, 11);
            Quant.Rotation(w, p.HeadRot, 11); Quant.Rotation(w, p.HandLRot, 10); Quant.Rotation(w, p.HandRRot, 10);
            Quant.Velocity(w, p.Velocity, 32, 10);
            w.Bits((uint)p.GripL >> 4, 4); w.Bits((uint)p.GripR >> 4, 4); w.Bits((uint)p.TriggerL >> 4, 4); w.Bits((uint)p.TriggerR >> 4, 4);
            w.Bits((uint)p.Flags, 10);
        }

        public static void Read(ref NetReader r, out PlayerPose p)
        {
            p = default;
            if (r.Bool()) { p.FrameRaft = r.VarInt(); p.Head = Quant.Deck(ref r); }
            else p.Head = Quant.Fine(ref r);
            p.HandL = p.Head + Quant.Vector(ref r, ArmSpan, 11); p.HandR = p.Head + Quant.Vector(ref r, ArmSpan, 11);
            p.HeadRot = Quant.Rotation(ref r, 11); p.HandLRot = Quant.Rotation(ref r, 10); p.HandRRot = Quant.Rotation(ref r, 10);
            p.Velocity = Quant.Velocity(ref r, 32, 10);
            p.GripL = (byte)(r.Bits(4) * 17); p.GripR = (byte)(r.Bits(4) * 17); p.TriggerL = (byte)(r.Bits(4) * 17); p.TriggerR = (byte)(r.Bits(4) * 17);
            p.Flags = (PoseFlags)r.Bits(10);
        }

        /// <summary>The same pose seen from a raft's deck, or back out into the world.</summary>
        public static PlayerPose Onto(RaftState raft, in PlayerPose world)
        {
            var p = world; var back = Quaternion.Conjugate(raft.Rotation);
            p.FrameRaft = raft.Id;
            p.Head = raft.ToLocal(world.Head); p.HandL = raft.ToLocal(world.HandL); p.HandR = raft.ToLocal(world.HandR);
            p.HeadRot = Quaternion.Normalize(back * world.HeadRot); p.HandLRot = Quaternion.Normalize(back * world.HandLRot); p.HandRRot = Quaternion.Normalize(back * world.HandRRot);
            return p;
        }

        public static PlayerPose Off(RaftState raft, in PlayerPose local)
        {
            var p = local;
            p.Head = raft.ToWorld(local.Head); p.HandL = raft.ToWorld(local.HandL); p.HandR = raft.ToWorld(local.HandR);
            p.HeadRot = Quaternion.Normalize(raft.Rotation * local.HeadRot); p.HandLRot = Quaternion.Normalize(raft.Rotation * local.HandLRot); p.HandRRot = Quaternion.Normalize(raft.Rotation * local.HandRRot);
            return p;
        }

        // ---- monsters: about 18 bytes

        public static void Write(NetWriter w, MonsterState m)
        {
            Quant.World(w, m.Position); Quant.Rotation(w, m.Rotation, 10); Quant.Velocity(w, m.Velocity, 32, 10);
            w.Bits((uint)m.Action, 5); Quant.Moment(w, m.ActionStart); w.Bits(Quant.Unit(m.Rage01, 4), 4);
        }

        public static void Read(ref NetReader r, double time, out MonsterSample s)
        {
            s = default;
            s.Position = Quant.World(ref r); s.Rotation = Quant.Rotation(ref r, 10); s.Velocity = Quant.Velocity(ref r, 32, 10);
            s.Action = (MonsterAction)r.Bits(5); s.ActionStart = Quant.Moment(ref r, time); s.Rage = Quant.Unit(r.Bits(4), 4);
        }

        // ---- rafts: about 22 bytes, finer than anything else because people stand on them

        public static void Write(NetWriter w, RaftState m)
        {
            Quant.Fine(w, m.Position); Quant.Rotation(w, m.Rotation, 14); Quant.Velocity(w, m.Velocity, 16, 12); Quant.Velocity(w, m.AngularVelocity, 4, 11);
        }

        public static void Read(ref NetReader r, out RaftSample s)
        {
            s = default;
            s.Position = Quant.Fine(ref r); s.Rotation = Quant.Rotation(ref r, 14); s.Velocity = Quant.Velocity(ref r, 16, 12); s.Spin = Quant.Velocity(ref r, 4, 11);
        }

        // ---- loose items: about 14 bytes

        public static void Write(NetWriter w, WorldItemState i)
        {
            w.Bits((uint)i.Frame, 3);
            if (i.Frame == AnchorKind.None || i.Frame == AnchorKind.World) Quant.Fine(w, i.Position);
            else { w.VarInt(i.FrameId); Quant.Loose(w, i.Position, 256); }
            Quant.Rotation(w, i.Rotation, 9); Quant.Velocity(w, i.Velocity, 64, 11);
        }

        public static void Read(ref NetReader r, out ItemSample s)
        {
            s = default;
            s.Frame = (AnchorKind)r.Bits(3);
            if (s.Frame > AnchorKind.Player) r.Fail();
            if (s.Frame == AnchorKind.None || s.Frame == AnchorKind.World) s.Position = Quant.Fine(ref r);
            else { s.FrameId = r.VarInt(); s.Position = Quant.Loose(ref r, 256); }
            s.Rotation = Quant.Rotation(ref r, 9); s.Velocity = Quant.Velocity(ref r, 64, 11);
        }

        // ---- how somebody is doing: 6 bytes

        public static void WriteVitals(NetWriter w, PlayerState p)
        {
            w.Bits(Quant.Pack(p.Health, 0, 8, 10), 10); w.Bits(Quant.Pack(p.Hunger, 0, 2, 8), 8); w.Bits(Quant.Pack(p.Thirst, 0, 2, 8), 8);
            w.Bits(Quant.Pack(p.Bleeding, 0, 10, 8), 8); w.Bits(Quant.Pack(p.HuntMeter, 0, 512, 12), 12); w.Bits(Quant.Unit(p.Loudness, 4), 4);
        }

        public static void ReadVitals(ref NetReader r, out VitalsSample s)
        {
            s.Health = Quant.Unpack(r.Bits(10), 0, 8); s.Hunger = Quant.Unpack(r.Bits(8), 0, 2); s.Thirst = Quant.Unpack(r.Bits(8), 0, 2);
            s.Bleeding = Quant.Unpack(r.Bits(8), 0, 10); s.HuntMeter = Quant.Unpack(r.Bits(12), 0, 512); s.Loudness = Quant.Unit(r.Bits(4), 4);
        }

        // ---- time of day and weather: 6 bytes in every packet, cheaper than working out when it changed

        public static void WriteSky(NetWriter w, WorldState s)
        {
            w.Bits((uint)(s.Hour / 24f * 65536f) & 65535, 16);
            w.Bits(Quant.Unit(s.Storm01, 12), 12);
            w.Bits((uint)(int)MathF.Round(s.WindHeading / (2 * MathF.PI) * 1024) & 1023, 10);
            w.Bits(Quant.Pack(s.WindSpeed, 0, 8, 9), 9);
            w.Bool(s.BeaconLit);
        }

        public static void ReadSky(ref NetReader r, out SkySample s)
        {
            s.Hour = r.Bits(16) / 65536f * 24; s.Storm01 = Quant.Unit(r.Bits(12), 12); s.WindHeading = r.Bits(10) / 1024f * 2 * MathF.PI;
            s.WindSpeed = Quant.Unpack(r.Bits(9), 0, 8); s.BeaconLit = r.Bool();
        }
    }
}
