using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>
    /// One running game: greets players over any mix of transports, feeds their input to the world, and tells each of them
    /// what happened. Knows nothing of threads or real time, so tests can run it as fast or as slowly as they like;
    /// ServerThread is what drives it in the game.
    /// </summary>
    public sealed class GameServer : IDisposable
    {
        const double GreetingSeconds = 6;       // how long a stranger may stay without introducing themselves
        const float NearEventRange = 160;
        const int SnapshotBudget = 1400;        // bytes per client per snapshot, voice not included
        const float AshoreRadius = 12;
        const double AshoreSeconds = 6;

        public readonly ServerWorld World;
        readonly int maxPlayers;
        readonly string gameName;
        readonly Action<string> log;

        readonly List<IServerTransport> transports = new List<IServerTransport>();
        readonly List<Peer> peers = new List<Peer>();
        readonly Peer[] byPlayer = new Peer[256];
        readonly PlayerPose[] poses = new PlayerPose[256];
        readonly WorldPublisher publisher = new WorldPublisher();
        readonly MotionFrame motion = new MotionFrame();
        readonly List<GameEvent> events = new List<GameEvent>();
        readonly Pieces welcomePack = new Pieces(), eventPieces = new Pieces();
        readonly NetWriter message = new NetWriter(1400), frame = new NetWriter(2048), block = new NetWriter(2048);
        double clock, snapshotDue;
        bool frameOpen;

        public GameServer(ServerWorld world, HostOptions options = null)
        {
            World = world;
            maxPlayers = Math.Clamp(options?.MaxPlayers ?? Tuning.MaxPlayers, 1, Tuning.MaxPlayers);
            gameName = options?.GameName;
            log = options?.Log;
        }

        public string GameName => gameName;
        public int MaxPlayers => maxPlayers;
        public int PlayerCount { get; private set; }
        /// <summary>Total payload handed to transports, before their own headers.</summary>
        public long BytesSent { get; private set; }
        public long BytesReceived { get; private set; }

        public void AddTransport(IServerTransport t)
        {
            transports.Add(t);
            t.PeerConnected += id => peers.Add(new Peer(t, id, clock));
            t.PeerDisconnected += (id, why) => { var p = Find(t, id); if (p != null) Gone(p, why); };
            t.Received += (id, data) => { var p = Find(t, id); if (p != null) Receive(p, data); };
            Advertise();
        }

        void Advertise() { foreach (var t in transports) if (t is IAdvertised a) a.Advertise(gameName, PlayerCount, maxPlayers); }

        Peer Find(IServerTransport t, int id)
        {
            for (int i = 0; i < peers.Count; i++) if (peers[i].Id == id && ReferenceEquals(peers[i].Transport, t)) return peers[i];
            return null;
        }

        void Say(string line) => log?.Invoke(line);

        // ------------------------------------------------------------------ coming and going

        /// <summary>Takes in whatever arrived. Call often, so voices are passed on without delay. now is any steadily growing clock in seconds.</summary>
        public void Poll(double now)
        {
            clock = now;
            for (int i = 0; i < transports.Count; i++) transports[i].Poll();
            for (int i = peers.Count - 1; i >= 0; i--)
                if (peers[i].Player == 0 && now - peers[i].Since > GreetingSeconds) Drop(peers[i], "You never said hello");
        }

        void Drop(Peer p, string why)
        {
            p.Transport.Disconnect(p.Id, why);
            Gone(p, why);
        }

        void Gone(Peer p, string why)
        {
            if (!peers.Remove(p) || p.Player == 0) return;
            byPlayer[p.Player] = null; PlayerCount--;
            World.RemovePlayer(p.Player);
            Say($"{p.Name} left ({(string.IsNullOrEmpty(why) ? "disconnected" : why)}), {PlayerCount} still here");
            Advertise();
        }

        void Greet(Peer p, ref NetReader r)
        {
            uint magic = r.UInt(); int version = r.UShort();
            if (r.Failed || magic != Protocol.Magic) { Drop(p, Protocol.Explain(Refusal.BadData)); return; }
            // Anything after the version may be laid out differently in another version, so look no further unless it matches.
            if (version != Tuning.ProtocolVersion) { Drop(p, Protocol.Explain(version < Tuning.ProtocolVersion ? Refusal.HostIsNewer : Refusal.HostIsOlder)); return; }
            string name = Protocol.CleanName(r.Text(64)); uint fur = r.UInt(); ulong token = r.ULong(); int nodes = r.UShort();
            if (r.Failed) { Drop(p, Protocol.Explain(Refusal.BadData)); return; }
            if (nodes != WorldGen.Nodes.Count) { Drop(p, Protocol.Explain(Refusal.DifferentWorld)); return; }

            Peer old = null;
            foreach (var other in peers) if (other.Player != 0 && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)) old = other;
            byte id;
            if (old != null && old.Token == token)
            {
                // The same game is back before its old connection was noticed to be dead: carry on in the same body.
                id = old.Player; old.Player = 0; PlayerCount--;
                Drop(old, "You joined again from here");
            }
            else
            {
                if (old != null) name = FreeName(name);
                id = PlayerCount >= maxPlayers ? (byte)0 : World.AddPlayer(name, fur);
                if (id == 0) { Drop(p, Protocol.Explain(Refusal.RoomFull)); return; }
            }

            p.Player = id; p.Name = name; p.Token = token; p.NeedsWorld = true;
            byPlayer[id] = p; PlayerCount++;
            if (World.State.Players.TryGetValue(id, out var state)) WashAshore(p, state.Pose.Head);
            message.Clear();
            message.Byte((byte)Msg.Welcome); message.Byte(id); message.UShort((ushort)World.State.Nodes.Length); message.Byte((byte)maxPlayers);
            Send(p, message.Data, Delivery.Reliable);
            Say($"{name} washed ashore, {PlayerCount} here");
            Advertise();
        }

        string Rename(Peer p, string wanted)
        {
            wanted = Protocol.CleanName(wanted);
            foreach (var other in peers) if (other != p && other.Player != 0 && string.Equals(other.Name, wanted, StringComparison.OrdinalIgnoreCase)) return FreeName(wanted);
            return wanted;
        }

        /// <summary>"Bob" is taken, so "Bob 2".</summary>
        string FreeName(string name)
        {
            for (int n = 2; ; n++)
            {
                string tail = " " + n, candidate = (name.Length + tail.Length > Protocol.MaxName ? name.Substring(0, Protocol.MaxName - tail.Length) : name) + tail;
                bool taken = false;
                foreach (var p in peers) taken |= p.Player != 0 && string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase);
                if (!taken) return candidate;
            }
        }

        void WashAshore(Peer p, Vector3 where) { p.Ashore = where; p.AshoreUntil = clock + AshoreSeconds; }

        // ------------------------------------------------------------------ input

        void Receive(Peer p, ReadOnlySpan<byte> data)
        {
            BytesReceived += data.Length;
            if (data.Length == 0) return;
            if (data.Length > Protocol.MaxMessageBytes) { Drop(p, Protocol.Explain(Refusal.BadData)); return; }
            if (!p.Messages.Take(1, clock) || !p.Bytes.Take(data.Length, clock)) { Drop(p, Protocol.Explain(Refusal.TooMuchTraffic)); return; }

            var r = new NetReader(data);
            var kind = (Msg)r.Byte();
            if (p.Player == 0) { if (kind == Msg.Hello) Greet(p, ref r); else Damaged(p); return; }
            switch (kind)
            {
                case Msg.Command: if (!ReadCommand(p, ref r, true)) Damaged(p, true); break;
                case Msg.Body: ReadBody(p, ref r); break;
                case Msg.Voice: ReadVoice(p, ref r); break;
                default: Damaged(p); break;
            }
        }

        /// <summary>The reliable stream cannot be damaged by accident; a stray broken datagram can.</summary>
        void Damaged(Peer p, bool certain = false) { if (certain || ++p.BadPackets > 20) Drop(p, Protocol.Explain(Refusal.BadData)); }

        bool ReadCommand(Peer p, ref NetReader r, bool inOrder)
        {
            var c = ActionCodec.Command(ref r);
            if (r.Failed) return false;
            if ((int)(c.Seq - p.LastCommand) <= 0) return true;      // already had it from a copy
            if (c.Seq != p.LastCommand + 1) return !inOrder;         // a copy that got ahead of one still missing
            p.LastCommand = c.Seq;
            if (!p.CommandRate.Take(1, clock) || p.Commands.Count >= 256)
            {
                // Skipped, but still ticked off so the client does not wait for an answer.
                c = new ClientCommand { Seq = c.Seq, Type = CommandType.None };
                if (++p.DroppedCommands > 2000) return false;
            }
            p.Commands.Enqueue(c);
            return true;
        }

        void ReadBody(Peer p, ref NetReader r)
        {
            ushort seq = r.UShort(), stamp = r.UShort(), ack = r.UShort(); uint earlier = r.UInt();
            bool hasPose = r.Bool();
            PlayerPose pose = default;
            if (hasPose) MotionCodec.Read(ref r, out pose);
            if (r.Failed) { Damaged(p); return; }
            p.Feed.Acknowledge(ack, earlier, clock);
            if (p.BodySeq == 0 || Protocol.Newer(seq, p.BodySeq))
            {
                p.BodySeq = seq == 0 ? (ushort)1 : seq; p.ClientStamp = stamp; p.StampAt = clock;
                if (hasPose && (pose.FrameRaft == 0 || World.State.Rafts.ContainsKey(pose.FrameRaft))) { pose.Seq = seq; p.Pose = pose; p.HasPose = true; }
            }
            int copies = (int)r.Bits(3);
            for (int i = 0; i < copies; i++)
            {
                int length = (int)r.Bits(10);
                var copy = new NetReader(r.Bytes(length));
                if (r.Failed || !ReadCommand(p, ref copy, false)) { Damaged(p); return; }
            }
        }

        void ReadVoice(Peer p, ref NetReader r)
        {
            ushort seq = r.UShort(); byte loudness = r.Byte(); var opus = r.Rest();
            if (r.Failed || opus.Length == 0 || opus.Length > Protocol.MaxVoiceBytes) { Damaged(p); return; }
            if (!p.VoiceRate.Take(1, clock) || !World.State.Players.TryGetValue(p.Player, out var speaker) || speaker.Life == LifeState.Dead) return;
            p.VoiceLevel = loudness / 255f; p.VoiceAt = clock;

            float range = (HoldsConchToMouth(speaker) ? Tuning.ConchRange : Tuning.VoiceRange) + 2;
            message.Clear();
            message.Byte((byte)Msg.VoiceFrom); message.Byte(p.Player); message.UShort(seq); message.Byte(loudness); message.Bytes(opus);
            for (int i = 0; i < peers.Count; i++)
            {
                var to = peers[i];
                if (to == p || to.Player == 0 || to.NeedsWorld || !World.State.Players.TryGetValue(to.Player, out var ears)) continue;
                if (Vector3.DistanceSquared(ears.Pose.Head, speaker.Pose.Head) < range * range) Send(to, message.Data, Delivery.Unreliable);
            }
        }

        static bool HoldsConchToMouth(PlayerState p) =>
            (p.Pose.Flags & PoseFlags.ConchAtMouth) != 0 && (p.HeldL.Id == ItemId.ConchShell || p.HeldR.Id == ItemId.ConchShell);

        void Apply(Peer p)
        {
            while (p.Commands.Count > 0)
            {
                var c = p.Commands.Dequeue();
                p.DoneCommand = c.Seq;
                if (c.Type == CommandType.None) continue;
                if (c.Type == CommandType.SetLook) c.Text = p.Name = Rename(p, c.Text);
                try { World.SubmitCommand(p.Player, c); }
                catch (Exception e) { Say($"Command {c.Type} from {p.Name} failed: {e}"); }
            }
            if (p.HasPose)
            {
                var pose = p.Pose;
                if (pose.FrameRaft != 0)
                {
                    // Resolved anew every tick, so somebody standing still on a moving deck moves with it.
                    if (World.State.Rafts.TryGetValue(pose.FrameRaft, out var raft)) pose = MotionCodec.Off(raft, pose);
                    else { p.HasPose = false; pose = p.Submitted; pose.FrameRaft = 0; p.Pose = pose; }
                }
                if (p.AshoreUntil > 0 && (clock > p.AshoreUntil || Vector3.Distance(pose.Head, p.Ashore) < AshoreRadius)) p.AshoreUntil = -1;
                if (p.AshoreUntil < 0) { p.Submitted = pose; World.SubmitPose(p.Player, pose); }
            }
            World.SubmitVoiceLevel(p.Player, clock - p.VoiceAt < 0.15 ? p.VoiceLevel : 0);
        }

        // ------------------------------------------------------------------ the tick

        /// <summary>Advances the world and tells everybody. dt is normally 1 / Tuning.ServerTickRate.</summary>
        public void Tick(float dt)
        {
            for (int i = 0; i < peers.Count; i++) if (peers[i].Player != 0) Apply(peers[i]);
            try { World.Tick(dt); }
            catch (Exception e) { Say("The world stumbled: " + e); }
            events.Clear();
            World.DrainEvents(events);
            for (int i = 0; i < events.Count; i++) Notice(events[i]);

            publisher.Compare(World.State);
            for (int i = 0; i < peers.Count; i++) if (peers[i].Player != 0) SendFrames(peers[i]);

            snapshotDue += Tuning.SnapshotRate / Tuning.ServerTickRate;
            if (snapshotDue < 0.999) return;
            snapshotDue -= Math.Floor(snapshotDue + 0.001);
            foreach (var p in World.State.Players.Values) poses[p.Id] = PoseToShow(p);
            motion.Encode(World.State, poses);
            for (int i = 0; i < peers.Count; i++) if (peers[i].Player != 0) SendSnapshot(peers[i]);
        }

        /// <summary>
        /// What others are shown. While the simulation goes along with the client's own pose that is exactly what the client
        /// sent, raft-relative and all; when it does not (dying, dragged under) it is wherever the simulation says.
        /// </summary>
        PlayerPose PoseToShow(PlayerState state)
        {
            var p = byPlayer[state.Id];
            if (p != null && p.HasPose && p.AshoreUntil < 0 && state.Pose.Head == p.Submitted.Head) return p.Pose;
            var pose = state.Pose; pose.FrameRaft = 0;
            return pose;
        }

        void Notice(in GameEvent e)
        {
            var p = e.A > 0 && e.A < 256 ? byPlayer[e.A] : null;
            if (e.Type == EventType.PlayerRespawned && p != null) WashAshore(p, World.State.Players.TryGetValue(p.Player, out var s) ? s.Pose.Head : e.P);
        }

        // ------------------------------------------------------------------ reliable: frames

        void Begin(Peer p)
        {
            if (frameOpen) return;
            frame.Clear(); frame.Byte((byte)Msg.Frame); frame.UInt(++p.FrameSeq); frame.Double(World.State.Time);
            frameOpen = true;
        }

        void Add(Peer p, Block kind, ReadOnlySpan<byte> data)
        {
            if (frameOpen && frame.ByteCount + data.Length + 3 > Protocol.MaxFrameBytes) Flush(p);
            Begin(p);
            frame.Byte((byte)kind); frame.UShort((ushort)data.Length); frame.Bytes(data);
        }

        void Flush(Peer p)
        {
            if (!frameOpen) return;
            frameOpen = false;
            var data = frame.Data;
            p.Remember(data, World.State.Time);
            Send(p, data, Delivery.Reliable);
        }

        void SendFrames(Peer p)
        {
            var inventory = World.InventoryOf(p.Player);
            block.Clear();
            if (inventory != null && ActionCodec.WriteChanges(block, inventory, p.SentInventory)) Add(p, Block.Inventory, block.Data);
            SendContainer(p);
            if (p.DoneCommand != p.ToldDone) { p.ToldDone = p.DoneCommand; block.Clear(); block.UInt(p.DoneCommand); Add(p, Block.CommandsDone, block.Data); }

            var changes = publisher.Changes;
            if (p.NeedsWorld) publisher.Everything(changes = welcomePack);
            for (int i = 0; i < changes.Count; i++) Add(p, Block.State, changes[i]);
            bool arriving = p.NeedsWorld;
            if (arriving) { p.NeedsWorld = false; Add(p, Block.JoinDone, default); }
            if (events.Count > 0) SendEvents(p);
            if (!arriving) for (int i = 0; i < publisher.Removals.Count; i++) Add(p, Block.Removals, publisher.Removals[i]);
            Flush(p);
        }

        /// <summary>The chest or bag this player has open: its contents when they change, and word when it is closed.</summary>
        void SendContainer(Peer p)
        {
            int open = World.OpenContainerOf(p.Player);
            if (open == 0 && p.OpenContainer == 0) return;
            if (!World.State.Containers.TryGetValue(open, out var now)) open = 0;
            var sent = p.SentContainer;
            if (p.OpenContainer != 0 && p.OpenContainer != open) { block.Clear(); block.Bool(false); block.VarInt(p.OpenContainer); Add(p, Block.Containers, block.Data); }
            if (open != 0 && (p.OpenContainer != open || sent.Label != now.Label || !ActionCodec.Same(sent.Slots, now.Slots)))
            {
                block.Clear(); block.Bool(true); ActionCodec.Write(block, now);
                Add(p, Block.Containers, block.Data);
                sent.Label = now.Label;
                if (sent.Slots.Length != now.Slots.Length) sent.Slots = new ItemStack[now.Slots.Length];
                Array.Copy(now.Slots, sent.Slots, now.Slots.Length);
            }
            p.OpenContainer = open;
        }

        void SendEvents(Peer p)
        {
            var ears = World.State.Players.TryGetValue(p.Player, out var me) ? me.Pose.Head : default;
            eventPieces.Clear();
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Audience == Audience.Only && e.Only != p.Player) continue;
                if (e.Audience == Audience.Near && PlaceOf(e, out var where) && Vector3.DistanceSquared(where, ears) > NearEventRange * NearEventRange) continue;
                var w = eventPieces.Next();
                w.Bits(1, 3); ActionCodec.Write(w, e, World.State.Time);
            }
            eventPieces.Finish();
            for (int i = 0; i < eventPieces.Count; i++) Add(p, Block.Events, eventPieces[i]);
        }

        /// <summary>Where in the world something happened. Hits on monsters are given relative to the monster, a few events only name who.</summary>
        bool PlaceOf(in GameEvent e, out Vector3 where)
        {
            var s = World.State;
            switch (e.Type)
            {
                case EventType.MonsterHit: case EventType.MonsterPartLost: case EventType.ButcherCut: case EventType.MonsterRoar:
                    if (s.Monsters.TryGetValue(e.A, out var m)) { where = m.Position; return true; }
                    break;
                case EventType.NodeHit: case EventType.NodeDepleted: case EventType.NodeRegrown:
                    if ((uint)e.A < (uint)WorldGen.Nodes.Count) { where = WorldGen.Nodes[e.A].Position; return true; }
                    break;
                case EventType.HuntPhaseChanged: case EventType.PlayerGrabbed: case EventType.PlayerReleased: case EventType.PlayerHealed:
                case EventType.LimbRegrown: case EventType.ItemUsed: case EventType.Swallowed:
                    if (e.A > 0 && e.A < 256 && s.Players.TryGetValue((byte)e.A, out var p)) { where = p.Pose.Head; return true; }
                    break;
                case EventType.StructurePlaced:
                    if (s.Structures.TryGetValue(e.A, out var st)) { where = s.WorldPosition(st); return true; }
                    break;
            }
            where = e.P;
            return e.P != Vector3.Zero;
        }

        // ------------------------------------------------------------------ unreliable: snapshots

        void SendSnapshot(Peer p)
        {
            if (!World.State.Players.TryGetValue(p.Player, out var me)) return;
            p.Feed.Choose(motion, p.Player, me.Pose.Head, p.HasPose ? p.Pose.FrameRaft : 0, clock, Math.Clamp(p.Feed.RoundTrip * 1.5 + 0.05, 0.15, 0.8));
            int next = 0, spent = 0;
            bool first = true;
            do
            {
                ushort seq = p.Feed.BeginPacket(clock);
                message.Clear();
                message.Byte((byte)Msg.Snapshot); message.UShort(seq); message.Double(World.State.Time);
                MotionCodec.WriteSky(message, World.State);
                message.Bool(p.StampAt >= 0);
                if (p.StampAt >= 0) { message.UShort(p.ClientStamp); message.Byte((byte)Math.Min(255, (clock - p.StampAt) * 1000)); }
                if (first) WriteEchoes(p); else message.Bits(0, 3);
                int before = next, limit = Math.Min(Transports.MaxUnreliableBytes, Math.Max(400, SnapshotBudget - spent));
                next = p.Feed.Write(message, motion, next, limit * 8, seq, clock);
                Send(p, message.Data, Delivery.Unreliable);
                spent += message.ByteCount; first = false;
                if (next == before) break;
            }
            while (next < p.Feed.PickCount && spent < SnapshotBudget - 200);
        }

        /// <summary>Frames sent since the last snapshot (but not in this very tick, or one lost packet could take both copies).</summary>
        void WriteEchoes(Peer p)
        {
            // Oldest first, and stop at the first that does not fit: the client can only use them in order.
            int from = Math.Max(0, p.EchoNext - Peer.Echoes), count = 0, bytes = 0;
            for (int k = from; k < p.EchoNext; k++)
            {
                int length = p.EchoLength[k % Peer.Echoes];
                if (length == 0) continue;
                if (p.EchoTime[k % Peer.Echoes] >= World.State.Time || bytes + length > 600) break;
                count++; bytes += length;
            }
            message.Bits((uint)count, 3);
            for (int k = from; count > 0; k++)
            {
                int i = k % Peer.Echoes;
                if (p.EchoLength[i] == 0) continue;
                message.Bits((uint)p.EchoLength[i], 10); message.Bytes(new ReadOnlySpan<byte>(p.Echo[i], 0, p.EchoLength[i]));
                p.EchoLength[i] = 0; count--;
            }
        }

        void Send(Peer p, ReadOnlySpan<byte> data, Delivery how)
        {
            BytesSent += data.Length;
            p.Transport.Send(p.Id, data, how);
        }

        // ------------------------------------------------------------------ the end

        /// <summary>Tells everybody the game is over and lets go of the transports. The world is left as it is, for saving.</summary>
        public void Dispose()
        {
            for (int i = peers.Count - 1; i >= 0; i--) Drop(peers[i], Protocol.Explain(Refusal.HostClosed));
            foreach (var t in transports) t.Dispose();
            transports.Clear();
        }
    }
}
