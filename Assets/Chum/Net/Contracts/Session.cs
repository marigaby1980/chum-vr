using System;
using System.Collections.Generic;
using Chum.Core;

namespace Chum.Net
{
    public enum SessionStatus : byte { Idle, Connecting, Loading, InGame, Failed, Closed }

    public struct PlayerProfile
    {
        public string Name;
        public uint FurColor;
    }

    public delegate void VoiceFrameHandler(byte speaker, ushort sequence, ReadOnlySpan<byte> opus, float loudness);

    /// <summary>
    /// One player's connection to a game, and the only thing the Unity side talks to. Hosting, joining and playing solo all
    /// look identical from here: a host runs the server on a background thread and joins it through an in-memory transport.
    /// Call everything from the main thread.
    /// </summary>
    public interface IClientSession : IDisposable
    {
        SessionStatus Status { get; }
        string StatusText { get; }          // short and human: "Looking for the island...", "Room is full"
        bool IsHost { get; }
        string JoinCode { get; }            // what to read out to friends; empty when solo
        byte LocalPlayerId { get; }
        int PingMs { get; }

        /// <summary>Mirror of the server's world, already interpolated to RenderTime. The local player's own pose is never overwritten.</summary>
        WorldState World { get; }
        PlayerState LocalPlayer { get; }    // null until InGame
        Inventory Inventory { get; }        // the local player's

        /// <summary>The server time the world is currently drawn at (a little in the past, so motion is smooth).</summary>
        double RenderTime { get; }

        /// <summary>Raised from Update, in order, when RenderTime reaches each event, so gore lands when the jaws visibly close.</summary>
        event Action<GameEvent> EventPlayed;
        event Action InventoryChanged;
        event VoiceFrameHandler VoiceReceived;

        /// <summary>Queue a command. Returns its sequence number.</summary>
        uint Send(ClientCommand command);

        /// <summary>Highest command Seq the server has dealt with. Inventory already reflects it, so predictions up to here can be dropped.</summary>
        uint LastProcessedCommand { get; }

        /// <summary>Call every frame with the body in world space. Set FrameRaft when standing on a raft; the session makes it raft-relative and rate-limits.</summary>
        void SetLocalPose(in PlayerPose pose);

        /// <summary>One encoded 20 ms microphone frame. The server forwards it only to players who should hear it.</summary>
        void SendVoice(ReadOnlySpan<byte> opus, float loudness);

        /// <summary>Pump the network, advance RenderTime, interpolate, play events. Once per rendered frame.</summary>
        void Update(float deltaTime);
    }

    public enum Delivery : byte
    {
        /// <summary>Arrives once and in order. Any size.</summary>
        Reliable,
        /// <summary>May be lost or late. At most Transports.MaxUnreliableBytes.</summary>
        Unreliable,
    }

    public static class Transports { public const int MaxUnreliableBytes = 1100; }

    public delegate void PeerDataHandler(int peer, ReadOnlySpan<byte> data);
    public delegate void DataHandler(ReadOnlySpan<byte> data);

    /// <summary>Moves bytes for a server. Implementations: LiteNetLib (LAN and direct IP), in-memory, and Unity Relay (in Chum.Game).</summary>
    public interface IServerTransport : IDisposable
    {
        event Action<int> PeerConnected;
        event Action<int, string> PeerDisconnected;
        event PeerDataHandler Received;
        string PublicAddress { get; }       // join code, "192.168.1.20:27850", or empty
        void Poll();
        void Send(int peer, ReadOnlySpan<byte> data, Delivery delivery);
        void Disconnect(int peer, string reason);
    }

    public interface IClientTransport : IDisposable
    {
        event Action Connected;
        event Action<string> Disconnected;
        event DataHandler Received;
        void Poll();
        void Send(ReadOnlySpan<byte> data, Delivery delivery);
    }

    public struct LanGame
    {
        public string HostName, Address;
        public int Port, Players, MaxPlayers;
        public double LastSeen;
    }
}
