using System;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>First byte of every message.</summary>
    enum Msg : byte
    {
        // Client to server, reliable
        Hello = 1, Command = 2,
        // Client to server, unreliable
        Body = 3, Voice = 4,
        // Server to client, reliable
        Welcome = 10, Frame = 11,
        // Server to client, unreliable
        Snapshot = 12, VoiceFrom = 13,
    }

    /// <summary>Why the server ends a connection. Only the sentence travels, see Protocol.Explain.</summary>
    enum Refusal : byte { RoomFull, HostIsNewer, HostIsOlder, DifferentWorld, HostClosed, BadData, TooMuchTraffic }

    /// <summary>What an unreliable update can describe.</summary>
    enum Moving : byte { End = 0, Raft = 1, Body = 2, Monster = 3, Item = 4, Vitals = 5 }

    /// <summary>What a frame can carry. Blocks are applied in the order they appear.</summary>
    enum Block : byte
    {
        End = 0,
        // Applied the moment they arrive: they answer something the player just did.
        Inventory = 1, Containers = 2, CommandsDone = 3,
        // Applied when RenderTime reaches the frame's time: new and changed things, then events, then what is gone, so an
        // event can always look up both what it created and what it destroyed.
        State = 4, Events = 5, Removals = 6, JoinDone = 7,
    }

    /// <summary>What the reliable stream creates, changes and removes. RaftCells only appears among removals.</summary>
    enum Kind : byte { None = 0, Raft = 1, Player = 2, Monster = 3, Structure = 4, Item = 5, Tether = 6, Node = 7, RaftCells = 7 }

    static class Protocol
    {
        public const uint Magic = 0x4D554843; // "CHUM"
        public const int MaxName = 16;

        /// <summary>Frames are cut to this so nothing the protocol sends ever needs fragmenting.</summary>
        public const int MaxFrameBytes = 1050;
        /// <summary>Nothing honest is bigger; anything that is gets its sender disconnected.</summary>
        public const int MaxMessageBytes = 1400;
        public const int MaxVoiceBytes = 320;
        public const int MaxNodes = 4096, MaxItems = 4096, MaxStructures = 4096, MaxTethers = 256, MaxMonsters = 256;
        public const int MaxSlots = 64, MaxRecipes = 256;

        /// <summary>a is newer than b, allowing for wrap-around.</summary>
        public static bool Newer(ushort a, ushort b) => (short)(ushort)(a - b) > 0;

        /// <summary>Names end up floating over heads and in log lines: no control characters, no markup, no surprises.</summary>
        public static string CleanName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Ape";
            Span<char> clean = stackalloc char[MaxName];
            int n = 0;
            foreach (char c in name.Trim())
            {
                if (n == MaxName) break;
                if (char.IsControl(c) || c == '<' || c == '>' || c == '\uFFFD') continue;
                if (char.IsWhiteSpace(c)) { if (n > 0 && clean[n - 1] != ' ') clean[n++] = ' '; continue; }
                clean[n++] = c;
            }
            while (n > 0 && (clean[n - 1] == ' ' || char.IsHighSurrogate(clean[n - 1]))) n--;
            return n == 0 ? "Ape" : new string(clean.Slice(0, n));
        }

        /// <summary>A sentence from the other side, made fit to show: one line, no markup, not endless.</summary>
        public static string CleanSentence(string text)
        {
            var clean = new System.Text.StringBuilder(Math.Min(text.Length, 120));
            foreach (char c in text) if (clean.Length < 120 && !char.IsControl(c) && c != '<' && c != '>') clean.Append(c);
            return clean.ToString().Trim();
        }

        /// <summary>The sentence the person at the other end gets to read.</summary>
        public static string Explain(Refusal why)
        {
            switch (why)
            {
                case Refusal.RoomFull: return "Room is full";
                case Refusal.HostIsNewer: return "This game runs a newer version. Update yours to join.";
                case Refusal.HostIsOlder: return "This game runs an older version. The host needs to update.";
                case Refusal.DifferentWorld: return "This game runs a modified version of the island";
                case Refusal.HostClosed: return "The host closed the game";
                case Refusal.TooMuchTraffic: return "Disconnected: your game sent far too much at once";
                default: return "Disconnected: your game sent something the host could not read";
            }
        }
    }
}
