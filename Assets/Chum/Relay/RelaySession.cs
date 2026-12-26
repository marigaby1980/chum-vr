using System;
using System.Threading.Tasks;
using Chum.Core;
using Chum.Net;

namespace Chum.Relay
{
    /// <summary>Something went wrong with the online service. Message is a full sentence meant for the session board.</summary>
    public sealed class RelayException : Exception
    {
        public RelayException(string message, Exception inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// Playing over the internet with a six-letter room code, through Unity Relay. Call from the main thread and await; on
    /// failure a RelayException carries a sentence to show the player. LAN and solo never touch any of this.
    /// </summary>
    public static class RelaySession
    {
        /// <summary>False until the project is linked to a Unity Cloud project (Edit, Project Settings, Services).</summary>
        public static bool IsAvailable => !string.IsNullOrEmpty(UnityEngine.Application.cloudProjectId);

        /// <summary>Hosts over Relay and, unless alsoLan is false, the local network too. JoinCode on the result is the room code.</summary>
        public static Task<IClientSession> HostAsync(PlayerProfile profile, WorldConfig config, HostOptions options = null, bool alsoLan = true)
            => throw new RelayException("Online rooms are still being built.");

        public static Task<IClientSession> JoinAsync(PlayerProfile profile, string code)
            => throw new RelayException("Online rooms are still being built.");
    }
}
