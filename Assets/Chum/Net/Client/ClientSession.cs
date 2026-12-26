using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>A player's end of a game over any transport. When hosting it also owns the server thread and takes it down with it.</summary>
    sealed class ClientSession : IClientSession
    {
        const double BodyInterval = 1 / 30.0, IdleInterval = 1 / 15.0;
        const double AnswerWithin = 10;     // seconds the host gets to say something at all

        /// <summary>Tells the server that a second connection under the same name is this same running game, not a namesake.</summary>
        static readonly ulong ThisGame = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0);

        readonly IClientTransport transport;
        readonly PlayerProfile profile;
        readonly ServerThread host;
        readonly ulong token;
        readonly ClientWorld world = new ClientWorld();
        readonly NetWriter message = new NetWriter(1400);
        double now, bodyAt = -1, connectedAt = -1, snapshotAt = -1;
        uint commandSeq;
        ushort bodySeq, voiceSeq, newestSnapshot;
        uint earlierSnapshots;
        PlayerPose pose;
        bool hasPose, disposed;
        int badPackets;
        double ping;

        // Commands sent since the last body packet ride along in the next one, in case the first copy gets lost.
        const int Echoes = 4, EchoBytes = 120;
        readonly byte[][] echo = new byte[Echoes][];
        readonly int[] echoLength = new int[Echoes];
        int echoNext, echoSent;

        public ClientSession(PlayerProfile profile, IClientTransport transport, ServerThread host = null, ulong token = 0)
        {
            this.profile = profile; this.transport = transport; this.host = host; this.token = token == 0 ? ThisGame : token;
            Status = SessionStatus.Connecting;
            StatusText = host != null ? "Waking the island..." : "Looking for the island...";
            transport.Connected += OnConnected;
            transport.Disconnected += why => End(world.Joined ? SessionStatus.Closed : SessionStatus.Failed, why);
            transport.Received += Receive;
            world.EventPlayed += e => EventPlayed?.Invoke(e);
            world.InventoryChanged += () => InventoryChanged?.Invoke();
            world.Arrived += () => { Status = SessionStatus.InGame; StatusText = ""; lastHeard = now; };
        }

        /// <summary>A session that never got anywhere, so the board can show why.</summary>
        public ClientSession(string failure) { Status = SessionStatus.Failed; StatusText = failure; disposed = true; }

        public SessionStatus Status { get; private set; }
        public string StatusText { get; private set; }
        public bool IsHost => host != null;
        public string JoinCode => host?.JoinCode ?? "";
        public byte LocalPlayerId => world.LocalId;
        public int PingMs => (int)Math.Round(ping * 1000);
        public WorldState World => world.State;
        public PlayerState LocalPlayer => world.LocalPlayer;
        public Inventory Inventory => world.Inventory;
        public double RenderTime => world.Clock.RenderTime;
        public uint LastProcessedCommand => world.CommandsDone;

        /// <summary>For tests, tools and a debug panel.</summary>
        public ServerClock Clock => world.Clock;
        public long BytesReceived { get; private set; }

        public event Action<GameEvent> EventPlayed;
        public event Action InventoryChanged;
        public event VoiceFrameHandler VoiceReceived;

        // ------------------------------------------------------------------ connecting

        void OnConnected()
        {
            connectedAt = now;
            StatusText = "Paddling over...";
            message.Clear();
            message.Byte((byte)Msg.Hello); message.UInt(Protocol.Magic); message.UShort(Tuning.ProtocolVersion);
            message.Text(profile.Name, 64); message.UInt(profile.FurColor); message.ULong(token); message.UShort((ushort)WorldGen.Nodes.Count);
            transport.Send(message.Data, Delivery.Reliable);
        }

        void End(SessionStatus status, string text)
        {
            if (Status == SessionStatus.Failed || Status == SessionStatus.Closed) return;
            Status = status;
            StatusText = string.IsNullOrWhiteSpace(text) ? "Lost contact with the island" : Protocol.CleanSentence(text);
        }

        // ------------------------------------------------------------------ receiving

        void Receive(ReadOnlySpan<byte> data)
        {
            if (Status == SessionStatus.Failed || Status == SessionStatus.Closed || data.Length == 0) return;
            BytesReceived += data.Length;
            var r = new NetReader(data);
            switch ((Msg)r.Byte())
            {
                case Msg.Welcome: Welcome(ref r); break;
                case Msg.Frame: if (world.LocalId != 0) world.ReceiveFrame(data.Slice(1), false); break;
                case Msg.Snapshot: if (world.LocalId != 0 && !Snapshot(ref r)) badPackets++; break;
                case Msg.VoiceFrom: if (!Voice(ref r)) badPackets++; break;
                default: badPackets++; break;
            }
            if (world.Broken || badPackets > 100) { End(SessionStatus.Failed, "The host sent something this game could not read"); transport.Dispose(); }
        }

        void Welcome(ref NetReader r)
        {
            byte id = r.Byte(); int nodes = r.UShort(); r.Byte();
            if (r.Failed || id == 0 || world.LocalId != 0 || nodes > Protocol.MaxNodes) { badPackets = 1000; return; }
            world.LocalId = id; world.SetNodes(nodes);
            Status = SessionStatus.Loading; StatusText = "Washing ashore...";
        }

        bool Snapshot(ref NetReader r)
        {
            ushort seq = r.UShort(); double time = r.Double();
            MotionCodec.ReadSky(ref r, out var sky);
            if (r.Bool())
            {
                ushort stamp = r.UShort(); double held = r.Byte() / 1000.0;
                double trip = (ushort)(Stamp() - stamp) / 1000.0 - held;
                if (!r.Failed && trip > -0.05 && trip < 5) ping = ping == 0 ? Math.Max(0, trip) : ping + (Math.Max(0, trip) - ping) * 0.1;
            }
            if (r.Failed || time < 0 || seq == 0) return false;

            if (newestSnapshot == 0) newestSnapshot = seq;
            else if (Protocol.Newer(seq, newestSnapshot))
            {
                int step = (ushort)(seq - newestSnapshot);
                earlierSnapshots = step >= 32 ? 0 : earlierSnapshots << step;
                if (step <= 32) earlierSnapshots |= 1u << (step - 1);
                newestSnapshot = seq;
                if (step > 1) world.Clock.Lost(Math.Min(step - 1, 5)); else world.Clock.NotLost();
            }
            else
            {
                int back = (ushort)(newestSnapshot - seq);
                if (back >= 1 && back <= 32) earlierSnapshots |= 1u << (back - 1);
            }

            // A snapshot can span several packets with one timestamp; the clock only wants the first.
            if (time > snapshotAt) { snapshotAt = time; world.Clock.Arrived(time); }
            else if (time < world.Clock.RenderTime - 1) return true; // hopelessly late
            world.ReceiveSky(time, sky);

            int copies = (int)r.Bits(3);
            for (int i = 0; i < copies; i++)
            {
                int length = (int)r.Bits(10);
                var copy = r.Bytes(length);
                if (r.Failed || copy.Length == 0 || copy[0] != (byte)Msg.Frame) return false;
                world.ReceiveFrame(copy.Slice(1), true);
            }
            return world.ReceiveMotion(ref r, time);
        }

        bool Voice(ref NetReader r)
        {
            byte speaker = r.Byte(); ushort seq = r.UShort(); byte loudness = r.Byte(); var opus = r.Rest();
            if (r.Failed || opus.Length == 0 || opus.Length > Protocol.MaxVoiceBytes) return false;
            if (world.Joined && speaker != world.LocalId) VoiceReceived?.Invoke(speaker, seq, opus, loudness / 255f);
            return true;
        }

        // ------------------------------------------------------------------ sending

        public uint Send(ClientCommand command)
        {
            if (Status != SessionStatus.InGame) return 0;
            command.Seq = ++commandSeq;
            message.Clear(); message.Byte((byte)Msg.Command);
            ActionCodec.Write(message, command);
            transport.Send(message.Data, Delivery.Reliable);
            var copy = message.Data.Slice(1);
            int slot = echoNext++ % Echoes;
            echoLength[slot] = 0;
            if (copy.Length <= EchoBytes) { copy.CopyTo(echo[slot] ??= new byte[EchoBytes]); echoLength[slot] = copy.Length; }
            return command.Seq;
        }

        public void SetLocalPose(in PlayerPose worldPose)
        {
            var me = world.LocalPlayer;
            if (me == null || !Quant.Finite(worldPose.Head) || !Quant.Finite(worldPose.HandL) || !Quant.Finite(worldPose.HandR)) return;
            me.Pose = worldPose;
            pose = worldPose; hasPose = true;
            // Relative to the raft as it is drawn right now, because that is the deck the wearer sees under their hands.
            if (worldPose.FrameRaft != 0)
            {
                pose.FrameRaft = 0;
                if (world.State.Rafts.TryGetValue(worldPose.FrameRaft, out var raft))
                {
                    var onDeck = MotionCodec.Onto(raft, worldPose);
                    if (Quant.FitsDeck(onDeck.Head)) pose = onDeck;
                }
            }
            if (now - bodyAt >= BodyInterval - 0.002) SendBody();
        }

        ushort Stamp() => (ushort)((long)(now * 1000) & 0xFFFF);

        void SendBody()
        {
            bodyAt = now - bodyAt > 2 * BodyInterval ? now : bodyAt + BodyInterval;
            if (++bodySeq == 0) bodySeq = 1;
            message.Clear(); message.Byte((byte)Msg.Body); message.UShort(bodySeq); message.UShort(Stamp());
            message.UShort(newestSnapshot); message.UInt(earlierSnapshots);
            message.Bool(hasPose);
            if (hasPose) MotionCodec.Write(message, pose);
            int from = Math.Max(echoSent, echoNext - Echoes), count = 0;
            for (int i = from; i < echoNext && echoLength[i % Echoes] > 0; i++) count++;
            message.Bits((uint)count, 3);
            for (int i = from; i < from + count; i++)
            {
                int slot = i % Echoes;
                message.Bits((uint)echoLength[slot], 10); message.Bytes(new ReadOnlySpan<byte>(echo[slot], 0, echoLength[slot]));
            }
            echoSent = echoNext;
            transport.Send(message.Data, Delivery.Unreliable);
        }

        /// <summary>An empty frame means "20 ms of silence": nothing is sent, but the count goes on so listeners can tell a pause from a loss.</summary>
        public void SendVoice(ReadOnlySpan<byte> opus, float loudness)
        {
            voiceSeq++;
            if (opus.Length == 0 || opus.Length > Protocol.MaxVoiceBytes || Status != SessionStatus.InGame) return;
            message.Clear(); message.Byte((byte)Msg.Voice); message.UShort(voiceSeq); message.Byte((byte)Quant.Unit(loudness, 8)); message.Bytes(opus);
            transport.Send(message.Data, Delivery.Unreliable);
        }

        // ------------------------------------------------------------------ once per rendered frame

        public void Update(float deltaTime)
        {
            if (disposed) return;
            host?.Watched();
            now += deltaTime > 0 ? deltaTime : 0;
            transport.Poll();
            if (Status == SessionStatus.Failed || Status == SessionStatus.Closed) return;
            if (world.LocalId == 0)
            {
                if (host != null && host.Failure != null) End(SessionStatus.Failed, host.Failure);
                else if (connectedAt >= 0 && now - connectedAt > AnswerWithin) { End(SessionStatus.Failed, "The island is there, but nobody answers"); transport.Dispose(); }
                return;
            }
            world.Advance(deltaTime, now);
            if (world.Broken) { End(SessionStatus.Failed, "The host sent something this game could not read"); transport.Dispose(); return; }
            if (now - bodyAt >= IdleInterval) SendBody();
            if (Status != SessionStatus.InGame) return;
            if (snapshotAt != heardAt) { heardAt = snapshotAt; lastHeard = now; }
            StatusText = now - lastHeard > 1.5 ? "The sea has gone quiet..." : "";
        }
        double heardAt, lastHeard;

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (Status != SessionStatus.Failed) { Status = SessionStatus.Closed; StatusText = host != null ? "You closed the game" : "You left the island"; }
            transport.Dispose();
            host?.Dispose();
        }
    }
}
