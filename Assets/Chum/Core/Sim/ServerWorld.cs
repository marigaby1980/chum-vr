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
    }

    /// <summary>
    /// The authoritative game. Runs the same inside a player's headset (hosting), in the console server and in tests.
    /// Not thread-safe: call everything from the one thread that ticks it.
    /// </summary>
    public sealed partial class ServerWorld
    {
        public WorldState State { get; } = new WorldState();
        public WorldConfig Config { get; }
        readonly Dictionary<byte, Inventory> inventories = new Dictionary<byte, Inventory>();
        readonly List<GameEvent> events = new List<GameEvent>();

        public ServerWorld(WorldConfig config) { Config = config; State.Hour = config.StartHour; }

        /// <summary>Adds a player on the beach and returns the id, or 0 when full.</summary>
        public byte AddPlayer(string name, uint furColor)
        {
            for (byte id = 1; id <= Tuning.MaxPlayers; id++)
            {
                if (State.Players.ContainsKey(id)) continue;
                var p = new PlayerState { Id = id, Name = name, FurColor = furColor };
                p.Pose.Head = WorldGen.SpawnPoint(id); p.Pose.HeadRot = p.Pose.HandLRot = p.Pose.HandRRot = Quaternion.Identity;
                State.Players[id] = p; inventories[id] = new Inventory();
                Emit(new GameEvent { Type = EventType.PlayerJoined, A = id, Text = name });
                return id;
            }
            return 0;
        }

        public void RemovePlayer(byte id)
        {
            if (State.Players.Remove(id)) { inventories.Remove(id); Emit(new GameEvent { Type = EventType.PlayerLeft, A = id }); }
        }

        public Inventory InventoryOf(byte player) => inventories.TryGetValue(player, out var i) ? i : null;

        /// <summary>Latest body pose from a client, with FrameRaft already resolved to world space by the caller.</summary>
        public void SubmitPose(byte player, in PlayerPose pose) { if (State.Players.TryGetValue(player, out var p) && p.Life == LifeState.Alive) p.Pose = pose; }
        public void SubmitVoiceLevel(byte player, float loudness) { if (State.Players.TryGetValue(player, out var p)) p.Loudness = loudness; }
        public void SubmitCommand(byte player, in ClientCommand cmd) { }

        /// <summary>Advance the world. dt is normally 1 / Tuning.ServerTickRate.</summary>
        public void Tick(float dt) { State.Time += dt; }

        void Emit(GameEvent e) { e.Time = State.Time; events.Add(e); }

        /// <summary>Moves everything emitted since the last call into the list.</summary>
        public void DrainEvents(List<GameEvent> into) { into.AddRange(events); events.Clear(); }
    }
}
