using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>An allowance that refills steadily: honest bursts pass, floods do not.</summary>
    struct Allowance
    {
        readonly double rate, burst;
        double left, at;

        public Allowance(double perSecond, double burst) { rate = perSecond; this.burst = left = burst; at = double.NaN; }

        public bool Take(double cost, double now)
        {
            if (!double.IsNaN(at)) left = Math.Min(burst, left + (now - at) * rate);
            at = now;
            if (left < cost) return false;
            left -= cost;
            return true;
        }
    }

    /// <summary>One connection as the server sees it, from first contact until it goes away.</summary>
    sealed class Peer
    {
        public readonly IServerTransport Transport;
        public readonly int Id;
        public readonly double Since;

        public byte Player;             // 0 until the handshake is done
        public string Name = "";
        public ulong Token;
        public bool NeedsWorld;

        public Peer(IServerTransport transport, int id, double now) { Transport = transport; Id = id; Since = now; }

        // ---- from the client

        public readonly Queue<ClientCommand> Commands = new Queue<ClientCommand>();
        public uint LastCommand;        // newest one received
        public uint DoneCommand;        // newest one the world has dealt with
        public ushort BodySeq;
        public bool HasPose;
        public PlayerPose Pose;         // as sent: relative to Pose.FrameRaft when that is set
        public PlayerPose Submitted;    // the same in world space, as last given to the simulation
        public ushort ClientStamp;
        public double StampAt = -1;
        public float VoiceLevel;
        public double VoiceAt = -10;

        // After washing ashore, poses from the place of death are still on their way. They are ignored until the client has moved.
        public Vector3 Ashore;
        public double AshoreUntil = -1;

        public Allowance Messages = new Allowance(300, 900), Bytes = new Allowance(60_000, 200_000), CommandRate = new Allowance(60, 240), VoiceRate = new Allowance(75, 150);
        public int DroppedCommands, BadPackets;

        // ---- to the client

        public uint FrameSeq;
        public uint ToldDone;           // last DoneCommand the client was told about
        public readonly Inventory SentInventory = new Inventory();
        public int OpenContainer;       // the one the client was last told about
        public readonly ContainerState SentContainer = new ContainerState();
        public readonly MotionFeed Feed = new MotionFeed();

        // Recent frames, so that each can ride along once more in the next snapshot. A lost packet then costs 50 ms, not a resend.
        public const int Echoes = 6, EchoBytes = 420;
        public readonly byte[][] Echo = new byte[Echoes][];
        public readonly int[] EchoLength = new int[Echoes];
        public readonly double[] EchoTime = new double[Echoes];
        public int EchoNext;

        public void Remember(ReadOnlySpan<byte> frame, double time)
        {
            if (frame.Length > EchoBytes) return;
            int i = EchoNext++ % Echoes;
            frame.CopyTo(Echo[i] ??= new byte[EchoBytes]);
            EchoLength[i] = frame.Length; EchoTime[i] = time;
        }
    }
}
