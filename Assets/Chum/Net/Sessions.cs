using System;
using System.IO;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>What a host may choose besides the world itself. Every field has a sensible default.</summary>
    public sealed class HostOptions
    {
        /// <summary>File the world is loaded from (if it exists) and saved to. Null = nothing is kept.</summary>
        public string SavePath;
        public float AutosaveSeconds = 120;
        public int MaxPlayers = Tuning.MaxPlayers;
        /// <summary>Shown in the list of nearby games. Null = "&lt;player&gt;'s island".</summary>
        public string GameName;
        /// <summary>Called on the server thread with one plain line at a time.</summary>
        public Action<string> Log;
    }

    /// <summary>The front door: every way to get into a game. All of them return at once; watch Status and StatusText.</summary>
    public static class Sessions
    {
        /// <summary>A private game. The world pauses while Update is not being called (headset off).</summary>
        public static IClientSession Solo(PlayerProfile profile, WorldConfig config, HostOptions options = null) => Host(profile, config, options);

        /// <summary>Hosts over any mix of transports (LAN and Relay at once is fine) and joins as the first player.</summary>
        public static IClientSession Host(PlayerProfile profile, WorldConfig config, params IServerTransport[] transports) => Host(profile, config, null, transports);

        public static IClientSession Host(PlayerProfile profile, WorldConfig config, HostOptions options, params IServerTransport[] transports)
        {
            options ??= new HostOptions();
            options.GameName ??= Protocol.CleanName(profile.Name) + "'s island";
            var own = new MemoryTransport();
            return new ClientSession(profile, own.Connect(), new ServerThread(config, options, own, transports));
        }

        /// <summary>
        /// Hosts on the local network. If the port is taken the next few are tried; JoinCode has the address to read out. also is
        /// a second way in, such as a relay: its code is then the one to read out, and the game goes on without the local network if it must.
        /// </summary>
        public static IClientSession HostLan(PlayerProfile profile, WorldConfig config, int port = Tuning.DefaultPort, HostOptions options = null, IServerTransport also = null)
        {
            LiteNetServer lan;
            try { lan = new LiteNetServer(port); }
            catch (InvalidOperationException e) { return also == null ? new ClientSession(e.Message) : Host(profile, config, options, also); }
            return also == null ? Host(profile, config, options, lan) : Host(profile, config, options, also, lan);
        }

        /// <summary>address may be a name, an IP or "ip:port"; a port inside the address wins.</summary>
        public static IClientSession Join(PlayerProfile profile, string address, int port = Tuning.DefaultPort) => Join(profile, new LiteNetClient(address, port));

        public static IClientSession Join(PlayerProfile profile, IClientTransport transport) => new ClientSession(profile, transport);

        /// <summary>A session that has already failed, so that a problem found before connecting shows up where all the others do.</summary>
        public static IClientSession Failed(string why) => new ClientSession(why);
    }
}
