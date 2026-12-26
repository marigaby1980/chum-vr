using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>Everything that moves, encoded once per snapshot and then handed out to every client.</summary>
    sealed class MotionFrame
    {
        public struct Entry
        {
            public Moving Kind;
            public int Id, Start, Bits;
            public ulong Hash;
            public Vector3 Where;
            public float Reach;     // how much bigger than a person it is: big things matter from further away
            public byte Mood;       // a change of this is news: the monster's action, an item let go of
            public byte Target;     // player a monster is after
        }

        public readonly List<Entry> Entries = new List<Entry>(256);
        readonly NetWriter bits = new NetWriter(16384);

        public ReadOnlySpan<byte> Packed(in Entry e) => bits.Data.Slice(e.Start, (e.Bits + 7) >> 3);

        /// <summary>local(player) is the pose as that player's client sent it: relative to the raft underfoot, if any.</summary>
        public void Encode(WorldState world, PlayerPose[] local)
        {
            Entries.Clear(); bits.Clear();
            foreach (var r in world.Rafts.Values)
            {
                int start = bits.ByteCount;
                MotionCodec.Write(bits, r);
                Add(Moving.Raft, r.Id, start, r.Position, 0, 0, 0);
            }
            foreach (var p in world.Players.Values)
            {
                int start = bits.ByteCount;
                MotionCodec.Write(bits, local[p.Id]);
                Add(Moving.Body, p.Id, start, p.Pose.Head, 0, 0, 0);
                start = bits.ByteCount;
                MotionCodec.WriteVitals(bits, p);
                Add(Moving.Vitals, p.Id, start, p.Pose.Head, 0, 0, 0);
            }
            foreach (var m in world.Monsters.Values)
            {
                int start = bits.ByteCount;
                MotionCodec.Write(bits, m);
                float size = m.Kind == MonsterKind.Leviathan ? 120 : m.Kind == MonsterKind.Hookmaw ? 30 : 0;
                Add(Moving.Monster, m.Id, start, m.Position, size, (byte)m.Action, m.TargetPlayer);
            }
            foreach (var i in world.Items.Values)
            {
                int start = bits.ByteCount;
                MotionCodec.Write(bits, i);
                Add(Moving.Item, i.Id, start, world.WorldPosition(i), 0, (byte)i.Motion, 0);
            }
        }

        void Add(Moving kind, int id, int start, Vector3 where, float reach, byte mood, byte target)
        {
            int length = bits.Position - start * 8;
            bits.Align();
            ulong hash = 14695981039346656037;
            foreach (byte b in bits.Data.Slice(start)) hash = (hash ^ b) * 1099511628211;
            Entries.Add(new Entry { Kind = kind, Id = id, Start = start, Bits = length, Hash = hash, Where = where, Reach = reach, Mood = mood, Target = target });
        }
    }

    /// <summary>
    /// Decides what one client hears about in each snapshot. Things near the player go out every time, distant ones less often,
    /// things that stopped moving are repeated only until the client confirms it knows, and whatever did not fit this time is
    /// first in line next time.
    /// </summary>
    sealed class MotionFeed
    {
        struct Known
        {
            public ulong Hash;
            public ushort Packet;
            public bool Sent, Confirmed;
            public byte Mood;
            public float Due;
            public double SentAt;
            public int Seen;    // last snapshot in which the thing still existed
        }

        struct Pick { public int Entry; public float Due; }

        readonly Dictionary<long, Known> known = new Dictionary<long, Known>();
        Pick[] picks = new Pick[256];
        int pickCount, snapshot;
        readonly List<long> stale = new List<long>();

        // Which packets arrived, by sequence number.
        const int Window = 256;
        readonly ushort[] sentSeq = new ushort[Window];
        readonly bool[] arrived = new bool[Window];
        readonly double[] sentAt = new double[Window];
        ushort nextSeq = 1;

        /// <summary>Seconds from sending a snapshot to hearing that it arrived.</summary>
        public double RoundTrip { get; private set; } = 0.1;

        public ushort BeginPacket(double now)
        {
            ushort seq = nextSeq++;
            if (nextSeq == 0) nextSeq = 1; // 0 means "none yet" in acknowledgements
            int slot = seq % Window;
            sentSeq[slot] = seq; arrived[slot] = false; sentAt[slot] = now;
            return seq;
        }

        /// <summary>The client has packet seq, and for each bit set also the one that many before it.</summary>
        public void Acknowledge(ushort seq, uint earlier, double now)
        {
            if (seq == 0) return;
            int slot = seq % Window;
            if (sentSeq[slot] == seq && !arrived[slot]) RoundTrip += (Math.Clamp(now - sentAt[slot], 0, 2) - RoundTrip) * 0.1;
            Mark(seq);
            for (int i = 0; i < 32; i++) if ((earlier & (1u << i)) != 0) Mark((ushort)(seq - 1 - i));
        }

        void Mark(ushort seq) { if (sentSeq[seq % Window] == seq) arrived[seq % Window] = true; }

        /// <summary>Snapshots between updates for something that keeps moving.</summary>
        static float Interval(in MotionFrame.Entry e, float distance, byte me, int myRaft)
        {
            float d = distance - e.Reach;
            switch (e.Kind)
            {
                case Moving.Raft: return e.Id == myRaft || d < 60 ? 1 : d < 150 ? 2 : d < 350 ? 4 : 8;
                case Moving.Body: return d < 80 ? 1 : d < 160 ? 2 : d < 320 ? 4 : 6;
                case Moving.Vitals: return e.Id == me ? 1 : 10;
                case Moving.Monster: return e.Target == me || d < 45 ? 1 : d < 90 ? 2 : d < 180 ? 4 : 10;
                default:
                    if (e.Mood == (byte)ItemMotion.Flying) return d < 60 ? 1 : d < 120 ? 2 : 4;
                    return d < 12 ? 2 : d < 40 ? 4 : d < 100 ? 10 : 40; // bobbing about
            }
        }

        /// <summary>Fills the list of what to send now, most overdue first.</summary>
        public void Choose(MotionFrame frame, byte me, Vector3 ears, int myRaft, double now, double resendAfter)
        {
            pickCount = 0; snapshot++;
            for (int i = 0; i < frame.Entries.Count; i++)
            {
                var e = frame.Entries[i];
                if (e.Kind == Moving.Body && e.Id == me) continue;
                long key = (long)e.Kind << 32 | (uint)e.Id;
                known.TryGetValue(key, out var k);
                k.Seen = snapshot;
                if (k.Sent && !k.Confirmed)
                {
                    int slot = k.Packet % Window;
                    if (sentSeq[slot] == k.Packet) k.Confirmed = arrived[slot];
                }
                if (!k.Sent) k.Due = Math.Max(k.Due + 1, 1);
                else if (k.Hash != e.Hash) k.Due += k.Mood != e.Mood ? 4 : 1 / Interval(e, Vector3.Distance(ears, e.Where), me, myRaft);
                else k.Due = k.Confirmed || now - k.SentAt < resendAfter ? 0 : 1;
                known[key] = k;
                if (k.Due < 0.999f) continue;
                bool mine = e.Id == me && e.Kind == Moving.Vitals || e.Id == myRaft && e.Kind == Moving.Raft;
                Insert(new Pick { Entry = i, Due = mine ? k.Due + 100 : k.Due });
            }

            if (snapshot % 64 != 0) return;
            foreach (var p in known) if (p.Value.Seen != snapshot) stale.Add(p.Key);
            foreach (long key in stale) known.Remove(key);
            stale.Clear();
        }

        /// <summary>Keeps the list sorted as it is filled. It is short, and List.Sort allocates a comparer on Unity's runtime.</summary>
        void Insert(Pick pick)
        {
            if (pickCount == picks.Length) Array.Resize(ref picks, pickCount * 2);
            int at = pickCount++;
            for (; at > 0 && picks[at - 1].Due < pick.Due; at--) picks[at] = picks[at - 1];
            picks[at] = pick;
        }

        /// <summary>Writes picks from index next on until the packet is full. Returns the first one that did not fit.</summary>
        public int Write(NetWriter w, MotionFrame frame, int next, int limitBits, ushort packet, double now)
        {
            for (; next < pickCount; next++)
            {
                var e = frame.Entries[picks[next].Entry];
                int start = w.Position;
                w.Bits((uint)e.Kind, 3); w.VarInt(e.Id);
                if (w.Position + e.Bits + 3 > limitBits) { w.Rewind(start); break; }
                w.CopyBits(frame.Packed(e), e.Bits);
                long key = (long)e.Kind << 32 | (uint)e.Id;
                known[key] = new Known { Hash = e.Hash, Packet = packet, Sent = true, Mood = e.Mood, SentAt = now, Seen = snapshot };
            }
            w.Bits((uint)Moving.End, 3);
            return next;
        }

        public int PickCount => pickCount;
    }
}
