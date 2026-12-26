using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using Chum.Core;
using LiteNetLib;

namespace Chum.Net
{
    /// <summary>Lets a transport answer "who is playing here?" without anybody having to join first.</summary>
    interface IAdvertised { void Advertise(string gameName, int players, int maxPlayers); }

    /// <summary>Serves a game over UDP, on the local network or on any address players can reach directly.</summary>
    public sealed class LiteNetServer : IServerTransport, ILiteNetEventListener, IAdvertised
    {
        // Packets of up to 1200 bytes get through practically everywhere, tunnels included.
        internal const int Mtu = 1200, MaxFragments = 64, TimeoutMs = 10_000;
        internal const string Key = "CHUM";
        const int MaxPeers = 32;                // more than can play, so that the others can be told why not

        readonly LiteNetManager net;
        readonly Dictionary<int, LiteNetPeer> peers = new Dictionary<int, LiteNetPeer>();
        readonly NetWriter answer = new NetWriter(128);
        int nextId;
        bool unsent;
        string gameName = "";
        int players, maxPlayers = Tuning.MaxPlayers;
        Allowance answers = new Allowance(50, 50);

        public event Action<int> PeerConnected;
        public event Action<int, string> PeerDisconnected;
        public event PeerDataHandler Received;
        public string PublicAddress { get; }
        public int Port => net.LocalPort;

        /// <summary>Opens the first free port of a few. Throws InvalidOperationException, worded for the player, when none is.</summary>
        public LiteNetServer(int port = Tuning.DefaultPort, bool tryOthers = true)
        {
            net = Manager(this);
            net.BroadcastReceiveEnabled = net.UnconnectedMessagesEnabled = true;
            int tries = port == 0 || !tryOthers ? 1 : LanAddress.PortsToTry;
            bool open = false;
            for (int i = 0; i < tries && !open; i++) open = port + i < 65536 && net.Start(port + i);
            if (!open) throw new InvalidOperationException(tries > 1 ? $"Ports {port} to {port + tries - 1} are all in use. Is the game already running?" : $"Port {port} is already in use");
            string own = LanAddress.Own();
            PublicAddress = own == null ? "" : net.LocalPort == Tuning.DefaultPort ? own : own + ":" + net.LocalPort;
        }

        internal static LiteNetManager Manager(ILiteNetEventListener listener) => new LiteNetManager(listener)
        {
            MtuOverride = Mtu, MaxFragmentsCount = MaxFragments, DisconnectTimeout = TimeoutMs, AutoRecycle = true, UpdateTime = 10,
        };

        public void Advertise(string name, int playing, int most) { gameName = name ?? ""; players = playing; maxPlayers = most; }

        public void Poll()
        {
            // LiteNetLib sends from its own thread every 10 ms; a nudge after each round of sending saves half of that.
            if (unsent) { unsent = false; net.TriggerUpdate(); }
            net.PollEvents();
        }

        public void Send(int peer, ReadOnlySpan<byte> data, Delivery delivery)
        {
            if (!peers.TryGetValue(peer, out var p)) return;
            if (delivery == Delivery.Reliable) p.Send(data, DeliveryMethod.ReliableOrdered);
            else if (data.Length <= Mtu - 8) p.Send(data, DeliveryMethod.Unreliable);
            unsent = true;
        }

        public void Disconnect(int peer, string reason)
        {
            if (!peers.Remove(peer, out var p)) return;
            p.Disconnect(Reason(reason));
        }

        internal static byte[] Reason(string text)
        {
            var w = new NetWriter(256);
            w.Text(text, 120);
            return w.Data.ToArray();
        }

        public void Dispose()
        {
            byte[] bye = Reason(Protocol.Explain(Refusal.HostClosed));
            foreach (var p in peers.Values) p.Disconnect(bye);
            peers.Clear();
            net.Stop();
        }

        // ------------------------------------------------------------------ LiteNetLib calls these from PollEvents

        void ILiteNetEventListener.OnConnectionRequest(LiteConnectionRequest request)
        {
            if (net.ConnectedPeersCount >= MaxPeers) request.Reject(Reason(Protocol.Explain(Refusal.RoomFull)));
            else request.AcceptIfKey(Key);
        }

        void ILiteNetEventListener.OnPeerConnected(LiteNetPeer peer)
        {
            int id = ++nextId;
            peer.Tag = id; peers[id] = peer;
            PeerConnected?.Invoke(id);
        }

        void ILiteNetEventListener.OnPeerDisconnected(LiteNetPeer peer, DisconnectInfo info)
        {
            if (peer.Tag is int id && peers.Remove(id)) PeerDisconnected?.Invoke(id, info.Reason == DisconnectReason.Timeout ? "lost contact" : "left");
        }

        void ILiteNetEventListener.OnNetworkReceive(LiteNetPeer peer, NetPacketReader reader, DeliveryMethod how)
        {
            if (peer.Tag is int id && peers.ContainsKey(id)) Received?.Invoke(id, reader.GetRemainingBytesSpan());
        }

        void ILiteNetEventListener.OnNetworkReceiveUnconnected(IPEndPoint from, NetPacketReader reader, UnconnectedMessageType type)
        {
            if (!Discovery.IsQuestion(reader.GetRemainingBytesSpan()) || !answers.Take(1, Environment.TickCount / 1000.0)) return;
            Discovery.Answer(answer, gameName, players, maxPlayers);
            net.SendUnconnectedMessage(answer.Data, from);
        }

        void ILiteNetEventListener.OnNetworkError(IPEndPoint from, SocketError error) { /* a peer that stays unreachable times out */ }
        void ILiteNetEventListener.OnNetworkLatencyUpdate(LiteNetPeer peer, int latency) { }
    }
}
