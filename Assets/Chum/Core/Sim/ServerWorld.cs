using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    public sealed class WorldConfig
    {
        public uint Seed = 1;           // AI and loot randomness; the island itself is fixed
        public bool AllowDebug;
        public float StartHour = 9f;
        public bool FreezeTime;
        public bool Quiet;              // no animals and no flotsam: for tests and for looking around
    }

    /// <summary>
    /// The authoritative game. Runs the same inside a player's headset (hosting), in the console server and in tests.
    /// Not thread-safe: call everything from the one thread that ticks it.
    ///
    /// Each system lives in its own ServerWorld.*.cs file. State holds what clients see; the small private classes (Player,
    /// Monster, Raft, Loose, ...) hold what only the server needs to remember about the same things.
    /// </summary>
    public sealed partial class ServerWorld
    {
        public WorldState State { get; } = new WorldState();
        public WorldConfig Config { get; }

        readonly List<GameEvent> events = new List<GameEvent>(256);
        readonly WaveField sea = new WaveField();
        Rng rng;
        int nextId = 1;
        double Now => State.Time;
        float dt;                       // of the tick being worked on

        public ServerWorld(WorldConfig config) : this(config, true) { }

        ServerWorld(WorldConfig config, bool fresh)
        {
            Config = config ?? new WorldConfig();
            rng = new Rng(Config.Seed);
            State.Hour = SimMath.IsFinite(Config.StartHour) ? Math.Clamp(Config.StartHour, 0, 23.99f) : 9f;
            sea.Set(0, 0);
            InitNodes();
            InitEnvironment();
            if (!fresh) return; // Load brings its own
            SpawnStructure(StructureKind.Idol, 0, WorldGen.IdolPosition, SimMath.Yaw(MathF.PI));
            SpawnStructure(StructureKind.Campfire, 0, WorldGen.CampFire, Quaternion.Identity);
            SpawnGift(ItemId.ConchShell, -76.5f, -31f); // something odd to find on the flats
        }

        // ------------------------------------------------------------------ players coming and going

        /// <summary>Adds a player on the beach and returns the id, or 0 when full. Someone who left earlier under this name gets everything back.</summary>
        public byte AddPlayer(string name, uint furColor)
        {
            byte id = 0;
            for (byte i = 1; i <= Tuning.MaxPlayers; i++) if (players[i] == null) { id = i; break; }
            if (id == 0) return 0;
            name = CleanName(name);
            bool taken = false;
            foreach (var other in active) if (other.S.Name == name) taken = true;

            var p = new Player(id) { JoinedAt = Now, AliveSince = Now };
            p.S.Name = name; p.S.FurColor = furColor;
            players[id] = p; State.Players[id] = p.S;
            active.Add(p); active.Sort((a, b) => a.Id.CompareTo(b.Id));
            if (taken || !remembered.TryGetValue(name, out var m)) PutAshore(p);
            else { remembered.Remove(name); Restore(p, m); }
            MirrorHands(p);
            Emit(new GameEvent { Type = EventType.PlayerJoined, A = id, Text = name });
            return id;
        }

        /// <summary>Takes a player out of the world. Everything they carry is kept for when that name comes back.</summary>
        public void RemovePlayer(byte id)
        {
            var p = Find(id);
            if (p == null) return;
            LetGoOf(p);
            remembered[p.S.Name] = Remember(p);
            players[id] = null; active.Remove(p); State.Players.Remove(id);
            Emit(new GameEvent { Type = EventType.PlayerLeft, A = id });
        }

        /// <summary>Everything this player carries; null for an unknown id.</summary>
        public Inventory InventoryOf(byte player) => Find(player)?.Inv;

        /// <summary>Id of the chest, bag or crate this player has open, 0 if none. Their client should be sent its contents.</summary>
        public int OpenContainerOf(byte player) => Find(player)?.OpenContainer ?? 0;

        static string CleanName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Ape";
            var b = new System.Text.StringBuilder(20);
            foreach (char c in name.Trim()) { if (b.Length >= 20) break; if (!char.IsControl(c) && !char.IsSurrogate(c) && c != '<' && c != '>') b.Append(c); }
            return b.Length == 0 ? "Ape" : b.ToString();
        }

        // ------------------------------------------------------------------ input

        /// <summary>Latest body pose from a client, with FrameRaft already resolved to world space by the caller.</summary>
        public void SubmitPose(byte player, in PlayerPose pose) { var p = Find(player); if (p != null) AcceptPose(p, pose); }

        /// <summary>How loud this player is talking, 0..1.</summary>
        public void SubmitVoiceLevel(byte player, float loudness)
        { var p = Find(player); if (p != null) p.S.Loudness = SimMath.IsFinite(loudness) ? Math.Clamp(loudness, 0, 1) : 0; }

        /// <summary>Carries out one command, or answers it with CommandRejected. Hostile input is refused, never thrown at the caller.</summary>
        public void SubmitCommand(byte player, in ClientCommand cmd) { var p = Find(player); if (p != null) Execute(p, cmd); }

        // ------------------------------------------------------------------ time

        /// <summary>Advance the world. dt is normally 1 / Tuning.ServerTickRate.</summary>
        public void Tick(float step)
        {
            if (!SimMath.IsFinite(step) || step <= 0) return;
            dt = MathF.Min(step, 0.1f);
            State.Time += dt;
            TickEnvironment();
            sea.Set(State.Time, State.Storm01);
            TickRafts();
            TickPlayers();
            TickHunt();
            TickMonsters();
            TickTethers();
            TickItems();
            TickStructures();
            TickCrafting();
            TickNodes();
        }

        // ------------------------------------------------------------------ events

        void Emit(GameEvent e)
        {
            e.Time = State.Time;
            // Nobody listening for minutes on end: keep the newest rather than eat all memory.
            if (events.Count >= 16384) events.RemoveRange(0, 8192);
            events.Add(e);
        }

        void EmitTo(Player p, GameEvent e) { e.Audience = Audience.Only; e.Only = p.Id; Emit(e); }

        uint NewSeed() => rng.Next() | 1;
        int NewId() => nextId++;

        /// <summary>Moves everything emitted since the last call into the list.</summary>
        public void DrainEvents(List<GameEvent> into) { into.AddRange(events); events.Clear(); }
    }
}
