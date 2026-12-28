namespace Chum.Core
{
    /// <summary>
    /// The numbers that decide how the game feels, in one place. Item, recipe and monster stats live in Content/.
    /// </summary>
    public static class Tuning
    {
        // Session
        public const int ProtocolVersion = 4;      // raise it whenever the island, the rules or the messages change: only equals can meet
        public const int MaxPlayers = 8;
        public const int DefaultPort = 27850;
        public const float ServerTickRate = 30f;
        public const float SnapshotRate = 20f;

        // The rule the whole game hangs on: seconds between touching the sea and the first bite.
        public const float SafeWindowSeconds = 6.5f;
        public const float WindowBleedingFactor = 0.6f;   // blood in the water
        public const float WindowNightFactor = 0.8f;
        public const float WindowDeepFactor = 0.85f;      // past the shelf, over the drop-off
        public const float WindowFloor = 2.75f;           // never shorter than this, however bad it gets
        public const float WindowRecoverSeconds = 14f;    // dry time needed to wind a full meter back to zero
        public const float SafeWadeDepth = 1.1f;          // monsters cannot reach water shallower than this
        public const float SwarmBiteInterval = 0.75f;     // seconds between bites once they start, across the whole pack
        public const float LimbTearChance = 0.45f;        // per swarm bite, legs first, then arms

        // Survival
        public const float DayLengthSeconds = 18 * 60f;   // of which roughly a third is night
        public const float HungerPerMinute = 6.5f;
        public const float ThirstPerMinute = 8f;
        public const float RegenPerSecond = 1.2f;         // only when fed, watered and not bleeding
        public const float StarvePerSecond = 0.6f;
        public const float DyingSeconds = 5f;             // watching yourself get eaten
        public const float RespawnSeconds = 3f;           // black screen, then the beach
        public const float ChumBagLifetime = 12 * 60f;

        // Body. The ape is small: about 0.65 m from feet to crown, arms nearly a metre long.
        public const float HeadRadius = 0.15f;
        public const float EyeToFeet = 0.62f;
        public const float ReachMax = 1.5f;               // same as the original Gorilla Locomotion arm limit
        public const float InteractReach = 2.2f;          // what the server accepts, with slack for latency

        // Swimming (client physics, validated loosely by the server)
        public const float BreachSpeed = 5.6f;            // upward m/s from a full two-handed downstroke at the surface
        public const float BreachSpeedPerKg = 0.085f;     // lost per kg carried: a heavy pack is an anchor
        public const float BreachSpeedMin = 1.6f;
        public const float SinkWeight = 30f;              // above this you go down unless you keep swimming

        // Inventory
        public const int BeltSlots = 4;
        public const int BasePackSlots = 16;
        public const int MaxPackSlots = 32;
        public const int StashSlots = 24;
        public const int CraftQueueMax = 6;
        public const float StashReach = 6f;               // crafting pulls from chests this close to the station

        // Rafts
        public const float CellSize = 1.5f;
        public const float DeckThickness = 0.32f;
        public const int MaxCellsPerRaft = 48;
        public const int MaxRafts = 12;

        // Voice
        public const float VoiceRange = 28f;              // metres to silence
        public const float VoiceFullRange = 2.5f;         // full volume inside this
        public const float ConchRange = 260f;
        public const float VoiceNoiseThreshold = 0.35f;   // louder than this near water and things come to listen

        // World
        public const float WorldRadius = 620f;            // the Leviathan enforces this
        public const float ShelfDepth = 9f;               // beyond this depth counts as "deep"
        public const int MaxWounds = 8;
    }
}
