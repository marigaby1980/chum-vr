using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Chum.Core;
using Chum.Net;
using Chum.Relay;
using UnityEngine;

namespace Chum.Game
{
    /// <summary>The real ways into a world. Your own island lives in one file, whoever is visiting.</summary>
    public sealed class Doors : IDoors
    {
        readonly string save = Path.Combine(Application.persistentDataPath, "island.chum"); LanBrowser browser;
        HostOptions Options() => new HostOptions { SavePath = save, Log = line => Debug.Log("[island] " + line) };
        // The same island for everybody, always: WorldGen is fixed, only the dice differ.
        static WorldConfig Config() => new WorldConfig { Seed = (uint)System.DateTime.UtcNow.Ticks };

        public bool OnlineReady => RelaySession.IsAvailable;
        public IClientSession Solo(PlayerProfile me) => Sessions.Solo(me, Config(), Options());
        public IClientSession HostLan(PlayerProfile me) => Sessions.HostLan(me, Config(), Tuning.DefaultPort, Options());
        public Task<IClientSession> HostOnline(PlayerProfile me) => RelaySession.HostAsync(me, Config(), Options());
        public Task<IClientSession> JoinOnline(PlayerProfile me, string code) => RelaySession.JoinAsync(me, code);
        public IClientSession JoinLan(PlayerProfile me, string address, int port) => Sessions.Join(me, address, port);

        public bool Look(bool on, float dt, List<LanGame> into)
        {
            if (!on) { browser?.Dispose(); browser = null; return true; }
            browser ??= new LanBrowser(); browser.Update(dt); into.Clear(); for (int i = 0; i < browser.Games.Count; i++) into.Add(browser.Games[i]);
            return browser.IsLooking;
        }
    }
}
