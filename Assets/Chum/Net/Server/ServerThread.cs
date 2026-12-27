using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>
    /// Runs one game at a steady 30 ticks a second on its own thread, loads and saves it, and lets it rest while nobody is
    /// there to see it. Dispose says goodbye to everyone, saves, and returns once that is done.
    /// </summary>
    public sealed class ServerThread : IDisposable
    {
        const double Step = 1.0 / Tuning.ServerTickRate;
        const int CatchUp = 5;                  // ticks made up for after a hiccup; more would only make it worse
        const double AwayAfter = 0.6;           // seconds without a frame drawn before a solo game holds its breath

        readonly WorldConfig config;
        readonly HostOptions options;
        readonly IServerTransport[] transports;
        readonly bool hasOwnPlayer;
        readonly Thread thread;
        readonly ManualResetEventSlim stop = new ManualResetEventSlim();
        readonly Stopwatch watch = Stopwatch.StartNew();
        GameServer server;
        long lastFrame;
        bool saveWanted;

        /// <summary>Why the game could not start, as a sentence for the player; null while all is well.</summary>
        public string Failure { get; private set; }
        /// <summary>What friends type in: a relay code if there is one, otherwise an address on the local network.</summary>
        public string JoinCode
        {
            get
            {
                foreach (var t in transports) if (!string.IsNullOrEmpty(t.PublicAddress)) return t.PublicAddress;
                return "";
            }
        }
        public int PlayerCount => server?.PlayerCount ?? 0;
        public bool Resting { get; private set; }
        /// <summary>Share of its time slice an average tick uses, lately.</summary>
        public double Load { get; private set; }
        public long BytesSent => server?.BytesSent ?? 0;
        public double WorldTime => server?.World.State.Time ?? 0;

        /// <param name="ownPlayer">Transport over which the person hosting plays along; the game rests when they alone are here and look away. Null for a dedicated server.</param>
        public ServerThread(WorldConfig config, HostOptions options, IServerTransport ownPlayer, params IServerTransport[] transports)
        {
            this.config = config ?? new WorldConfig(); this.options = options ?? new HostOptions();
            hasOwnPlayer = ownPlayer != null;
            this.transports = new IServerTransport[transports.Length + (hasOwnPlayer ? 1 : 0)];
            transports.CopyTo(this.transports, 0);
            if (hasOwnPlayer) this.transports[transports.Length] = ownPlayer;
            thread = new Thread(Run) { Name = "Chum server", IsBackground = true };
            thread.Start();
        }

        /// <summary>The person hosting is looking: called every frame they draw.</summary>
        public void Watched() => Interlocked.Exchange(ref lastFrame, watch.ElapsedTicks);

        double Now => watch.ElapsedTicks / (double)Stopwatch.Frequency;
        void Say(string line) { try { options.Log?.Invoke(line); } catch { /* a broken log must not stop the game */ } }

        void Run()
        {
            try
            {
                server = new GameServer(WorldFile.Open(options.SavePath, config, Say), options);
                foreach (var t in transports) server.AddTransport(t);
            }
            catch (Exception e)
            {
                Say("Could not start: " + e);
                Failure = "The island could not be loaded: " + e.Message;
                foreach (var t in transports) t.Dispose();
                return;
            }

            Watched();
            double due = Now, nextSave = Now + options.AutosaveSeconds;
            int players = 0; bool wasAway = false;
            while (!stop.IsSet)
            {
                double now = Now;
                try
                {
                    server.Poll(now);
                    if (server.PlayerCount < players) saveWanted = true; // what somebody carried away should survive a crash
                    players = server.PlayerCount;

                    bool away = hasOwnPlayer && now - Interlocked.Read(ref lastFrame) / (double)Stopwatch.Frequency > AwayAfter;
                    if (away && !wasAway) saveWanted = true; // the headset came off, and the system may close the game without a word
                    wasAway = away;
                    Resting = away && players <= 1 || !hasOwnPlayer && players == 0;
                    if (Resting) due = now;
                    if (now - due > Step * CatchUp) due = now - Step * CatchUp;
                    while (now >= due)
                    {
                        double began = Now;
                        server.Tick((float)Step);
                        due += Step;
                        Load += ((Now - began) / Step - Load) * 0.02;
                    }

                    if (options.SavePath != null && (saveWanted || now >= nextSave && !Resting))
                    {
                        saveWanted = false; nextSave = now + Math.Max(10, options.AutosaveSeconds);
                        WorldFile.Save(server.World, options.SavePath, Say, wait: false);
                    }
                }
                catch (Exception e) { Say("The server stumbled: " + e); due = Now + Step; }
                stop.Wait(Resting ? 15 : Math.Clamp((int)((due - Now) * 1000), 1, 4));
            }

            try { server.Dispose(); } catch (Exception e) { Say("While closing: " + e.Message); }
            if (options.SavePath != null) WorldFile.Save(server.World, options.SavePath, Say, wait: true);
        }

        public void Dispose()
        {
            if (stop.IsSet) return;
            stop.Set();
            if (Thread.CurrentThread != thread) thread.Join(8000);
        }
    }
}
