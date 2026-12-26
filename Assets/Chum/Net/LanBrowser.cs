using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using Chum.Core;
using LiteNetLib;

namespace Chum.Net
{
    /// <summary>
    /// Finds games on the local network by asking around every second or so. Keep one while the board shows its list, call
    /// Update every frame, and Dispose it when the list closes. Join a found game with Sessions.Join(profile, game.Address, game.Port).
    /// </summary>
    public sealed class LanBrowser : IDisposable, ILiteNetEventListener
    {
        const double AskEvery = 1.2, ForgetAfter = 5;

        readonly LiteNetManager net;
        readonly List<LanGame> games = new List<LanGame>();
        readonly NetWriter question = new NetWriter(32);
        double now, askAt;

        /// <summary>Games heard from lately, longest known first so that the list does not jump about. LastSeen counts in Now.</summary>
        public IReadOnlyList<LanGame> Games => games;
        public double Now => now;
        /// <summary>The list or something in it changed.</summary>
        public event Action Changed;
        /// <summary>False when the device would not let us look at all.</summary>
        public bool IsLooking { get; }

        public LanBrowser()
        {
            net = new LiteNetManager(this) { UnconnectedMessagesEnabled = true, IPv6Enabled = false, AutoRecycle = true };
            IsLooking = net.Start(0);
        }

        public void Update(float deltaTime)
        {
            if (!IsLooking) return;
            now += deltaTime;
            net.PollEvents();
            bool gone = false;
            for (int i = games.Count - 1; i >= 0; i--) if (now - games[i].LastSeen > ForgetAfter) { games.RemoveAt(i); gone = true; }
            if (gone) Changed?.Invoke();
            if (now < askAt) return;
            askAt = now + AskEvery;
            Discovery.Question(question);
            byte[] data = question.Data.ToArray();
            for (int i = 0; i < LanAddress.PortsToTry; i++)
            {
                int port = Tuning.DefaultPort + i;
                net.SendBroadcast(data, port);
                net.SendUnconnectedMessage(data, new IPEndPoint(IPAddress.Loopback, port)); // a game on this very machine, network or not
            }
        }

        public void Dispose() => net.Stop();

        void ILiteNetEventListener.OnNetworkReceiveUnconnected(IPEndPoint from, NetPacketReader reader, UnconnectedMessageType type)
        {
            if (!Discovery.Read(reader.GetRemainingBytesSpan(), out string name, out int players, out int most, out int version)) return;
            if (version != Tuning.ProtocolVersion) name += version > Tuning.ProtocolVersion ? " (newer version)" : " (older version)";
            var game = new LanGame { HostName = name, Address = from.Address.ToString(), Port = from.Port, Players = players, MaxPlayers = most, LastSeen = now };
            bool here = IPAddress.IsLoopback(from.Address);
            for (int i = 0; i < games.Count; i++)
            {
                var g = games[i];
                // A game on this machine answers twice, once per address. Show it once.
                bool same = g.Port == game.Port && (g.Address == game.Address || g.HostName == name && (here || IPAddress.IsLoopback(IPAddress.Parse(g.Address))));
                if (!same) continue;
                game.Address = g.Address;
                bool news = g.HostName != name || g.Players != players || g.MaxPlayers != most;
                games[i] = game;
                if (news) Changed?.Invoke();
                return;
            }
            if (games.Count >= 32) return;
            games.Add(game);
            Changed?.Invoke();
        }

        void ILiteNetEventListener.OnConnectionRequest(LiteConnectionRequest request) => request.RejectForce();
        void ILiteNetEventListener.OnPeerConnected(LiteNetPeer peer) { }
        void ILiteNetEventListener.OnPeerDisconnected(LiteNetPeer peer, DisconnectInfo info) { }
        void ILiteNetEventListener.OnNetworkReceive(LiteNetPeer peer, NetPacketReader reader, DeliveryMethod how) { }
        void ILiteNetEventListener.OnNetworkError(IPEndPoint from, SocketError error) { }
        void ILiteNetEventListener.OnNetworkLatencyUpdate(LiteNetPeer peer, int latency) { }
    }
}
