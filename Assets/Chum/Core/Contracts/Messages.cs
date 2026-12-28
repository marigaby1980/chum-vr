using System.Numerics;

namespace Chum.Core
{
    // Commands go client -> server (reliable, ordered). Events go server -> clients (reliable, ordered).
    // Both are flat structs with a type tag so there is exactly one serializer for each. The factory methods are the
    // documentation: they say which fields a type uses. Never build one by hand.

    public enum CommandType : byte
    {
        None = 0,
        PickUp = 1, Drop = 2, MoveStack = 3, Use = 4,
        Craft = 10, CancelCraft = 11, SmashCraft = 12,
        HitNode = 20, PullNode = 21, HitMonster = 22, Butcher = 23,
        PlaceCell = 30, UpgradeCell = 31, PlaceStructure = 32, RepairRaft = 33, Dismantle = 34,
        Interact = 40, PaddleStroke = 41, AimBallista = 42, FireBallista = 43,
        ReelTether = 50, CutTether = 51, TieTether = 52,
        OpenContainer = 60, CloseContainer = 61,
        GiveUp = 70, ShakeFree = 71, SetLook = 72,
        DebugGive = 200, DebugSpawnMonster = 201, DebugSetHour = 202, DebugTeleport = 203,
    }

    public struct ClientCommand
    {
        public CommandType Type;
        public uint Seq;            // echoed in CommandRejected / InventoryChanged so the client can reconcile predictions
        public int A, B, C;
        public float F;
        public Vector3 P, V;
        public Quaternion Q;
        public SlotRef From, To;
        public string Text;

        static ClientCommand New(CommandType t) => new ClientCommand { Type = t, Q = Quaternion.Identity };

        /// <summary>Take a loose item into an empty (or matching) hand. The server checks reach.</summary>
        public static ClientCommand PickUp(int itemEntity, Hand hand) { var c = New(CommandType.PickUp); c.A = itemEntity; c.B = (int)hand; return c; }
        /// <summary>Let go of a held item. A fast release is a throw. count 0 = the whole stack.</summary>
        public static ClientCommand Drop(Hand hand, Vector3 pos, Quaternion rot, Vector3 velocity, int count = 0)
        { var c = New(CommandType.Drop); c.A = (int)hand; c.B = count; c.P = pos; c.V = velocity; c.Q = rot; return c; }
        /// <summary>Move, merge, split or swap between any two slots the player can reach. count 0 = as much as fits.</summary>
        public static ClientCommand Move(SlotRef from, SlotRef to, int count = 0) { var c = New(CommandType.MoveStack); c.From = from; c.To = to; c.A = count; return c; }
        /// <summary>Eat, drink, bandage, wear, light or arm the item in a slot.</summary>
        public static ClientCommand Use(SlotRef slot) { var c = New(CommandType.Use); c.From = slot; return c; }

        public static ClientCommand Craft(ushort recipe, int count = 1) { var c = New(CommandType.Craft); c.A = recipe; c.B = count; return c; }
        public static ClientCommand CancelCraft(int queueIndex) { var c = New(CommandType.CancelCraft); c.A = queueIndex; return c; }
        /// <summary>The player clapped both held items together.</summary>
        public static ClientCommand SmashCraft() => New(CommandType.SmashCraft);

        /// <summary>Struck a resource node with the item in this hand (or a bare fist).</summary>
        public static ClientCommand HitNode(int node, Hand hand, Vector3 point, float speed) { var c = New(CommandType.HitNode); c.A = node; c.B = (int)hand; c.P = point; c.F = speed; return c; }
        /// <summary>Yanked something off a node by hand (bush, loose stones, coconuts).</summary>
        public static ClientCommand PullNode(int node, Hand hand) { var c = New(CommandType.PullNode); c.A = node; c.B = (int)hand; return c; }
        /// <summary>Stabbed, slashed or punched a monster. point is in the monster's root space.</summary>
        public static ClientCommand HitMonster(int monster, Hand hand, MonsterPart part, Vector3 point, float speed)
        { var c = New(CommandType.HitMonster); c.A = monster; c.B = (int)hand; c.C = (int)part; c.P = point; c.F = speed; return c; }
        public static ClientCommand Butcher(int monster, Hand hand, Vector3 point) { var c = New(CommandType.Butcher); c.A = monster; c.B = (int)hand; c.P = point; return c; }

        /// <summary>Place a LogFloat. raft 0 starts a new raft at world position P with heading F; otherwise extends raft at cell (b,c).</summary>
        public static ClientCommand PlaceCell(int raft, CellCoord cell, Vector3 worldPos, float yaw)
        { var c = New(CommandType.PlaceCell); c.A = raft; c.B = cell.X; c.C = cell.Z; c.P = worldPos; c.F = yaw; return c; }
        public static ClientCommand UpgradeCell(int raft, CellCoord cell) { var c = New(CommandType.UpgradeCell); c.A = raft; c.B = cell.X; c.C = cell.Z; return c; }
        /// <summary>pos/rot are raft-local when raft is non-zero, else world. The server re-snaps them.</summary>
        public static ClientCommand PlaceStructure(StructureKind kind, int raft, Vector3 pos, Quaternion rot)
        { var c = New(CommandType.PlaceStructure); c.A = (int)kind; c.B = raft; c.P = pos; c.Q = rot; return c; }
        /// <summary>Hammer blow on a damaged cell (structure 0) or structure.</summary>
        public static ClientCommand Repair(int raft, CellCoord cell, int structure) { var c = New(CommandType.RepairRaft); c.A = raft; c.B = ((byte)cell.X << 8) | (byte)cell.Z; c.C = structure; return c; }
        public static ClientCommand Dismantle(int raft, CellCoord cell, int structure) { var c = New(CommandType.Dismantle); c.A = raft; c.B = ((byte)cell.X << 8) | (byte)cell.Z; c.C = structure; return c; }

        /// <summary>Generic lever pull: light/douse a fire (1/0), add held fuel (2), set sail or rudder to value (3), toggle anchor (4),
        /// load ballista from held bolt (5), take or leave the ballista (6), drink from the rain catcher (7), offer the heart at the idol (8).</summary>
        public static ClientCommand Interact(int structure, int action, float value = 0, Hand hand = Hand.Right) { var c = New(CommandType.Interact); c.A = structure; c.B = action; c.C = (int)hand; c.F = value; return c; }
        public static ClientCommand PaddleStroke(int raft, Vector3 localPoint, Vector3 localImpulse) { var c = New(CommandType.PaddleStroke); c.A = raft; c.P = localPoint; c.V = localImpulse; return c; }
        public static ClientCommand AimBallista(int structure, float yaw, float pitch) { var c = New(CommandType.AimBallista); c.A = structure; c.P = new Vector3(yaw, pitch, 0); return c; }
        public static ClientCommand FireBallista(int structure) { var c = New(CommandType.FireBallista); c.A = structure; return c; }

        public static ClientCommand Reel(int tether, float metres) { var c = New(CommandType.ReelTether); c.A = tether; c.F = metres; return c; }
        public static ClientCommand CutTether(int tether) { var c = New(CommandType.CutTether); c.A = tether; return c; }
        public static ClientCommand TieTether(int tether, int structure) { var c = New(CommandType.TieTether); c.A = tether; c.B = structure; return c; }

        public static ClientCommand Open(int container) { var c = New(CommandType.OpenContainer); c.A = container; return c; }
        public static ClientCommand Close(int container) { var c = New(CommandType.CloseContainer); c.A = container; return c; }
        /// <summary>Stuck? Die on purpose and wash ashore.</summary>
        public static ClientCommand GiveUp() => New(CommandType.GiveUp);
        /// <summary>One frantic shake while held in a Hookmaw's jaws.</summary>
        public static ClientCommand ShakeFree(float strength) { var c = New(CommandType.ShakeFree); c.F = strength; return c; }
        public static ClientCommand SetLook(string name, uint furColor) { var c = New(CommandType.SetLook); c.Text = name; c.A = unchecked((int)furColor); return c; }

        // Ignored unless WorldConfig.AllowDebug.
        public static ClientCommand DebugGive(ItemId item, int count) { var c = New(CommandType.DebugGive); c.A = (int)item; c.B = count; return c; }
        public static ClientCommand DebugSpawn(MonsterKind kind, Vector3 at) { var c = New(CommandType.DebugSpawnMonster); c.A = (int)kind; c.P = at; return c; }
        public static ClientCommand DebugHour(float hour) { var c = New(CommandType.DebugSetHour); c.F = hour; return c; }
        public static ClientCommand DebugTeleport(Vector3 to) { var c = New(CommandType.DebugTeleport); c.P = to; return c; }
    }

    public enum EventType : byte
    {
        None = 0,
        PlayerJoined = 1, PlayerLeft = 2,
        Splash = 10,            // P where, F size (1 = an ape), V velocity, A item entity or 0, B player or 0
        HuntPhaseChanged = 11,  // A player, B HuntPhase
        PlayerBitten = 12,      // A player, B monster, C LimbFlags lost by this bite, F damage, P world point, V direction
        PlayerGrabbed = 13,     // A player, B monster
        PlayerReleased = 14,    // A player, B monster
        PlayerDied = 15,        // A player, B monster or 0, C DeathCause (plus GameEvent.Fed), P world point, V impulse, Seed. The big gore moment.
        PlayerRespawned = 16,   // A player, P where
        PlayerHealed = 17,      // A player, F amount
        LimbRegrown = 18,       // A player, C LimbFlags
        CorpseHeld = 19,        // A dead player whom two are about to rip in two: both have their teeth in, and it gives Remains.Stretch later. Everything else as in CorpseHalved
        MonsterHit = 20,        // A monster, B player, C MonsterPart, F damage, P point in monster root space, V world direction, Seed
        MonsterPartLost = 21,   // A monster, C MonsterPart, P point in root space, V world direction, Seed
        MonsterDied = 22,       // A monster, B killer, P world point, V impulse, F overkill 0..1, Seed
        MonsterRoar = 23,       // A monster, F loudness
        MonsterBreach = 24,     // A monster, P where it leaves the water
        MonsterBurst = 25,      // A monster: blown apart from the inside, nothing left but chunks. P, Seed
        ButcherCut = 26,        // A monster, B player, C new stage, P point in root space, Seed
        Swallowed = 27,         // A player, B monster: gone in one bite
        CorpseBitten = 28,      // A dead player, B monster, C the LimbFlags torn off by this bite or 0, P the body, V pull, Seed
        CorpseHalved = 29,      // A dead player, ripped in two: B monster with the upper (or left) half or 0, C monster with the other or 0, F 1 down the middle 0 at the waist, P the body, V the way the first half goes, Seed
        NodeHit = 30,           // A node, B player, F damage, P point
        NodeDepleted = 31,      // A node, V fall direction
        NodeRegrown = 32,       // A node
        CellHit = 40,           // A raft, B packed cell, F health left 0..1, P world point, C monster or 0
        CellDestroyed = 41,     // A raft, B packed cell, P world point, V impulse, Seed
        CellPlaced = 42,        // A raft, B packed cell, C CellKind
        StructurePlaced = 43,   // A structure, B player
        StructureDestroyed = 44,// A structure id, B StructureKind, P world point, V impulse, Seed
        RaftSplit = 45,         // A old raft, B new raft
        Explosion = 50,         // P where, F radius, C 1 when underwater
        ItemEmbedded = 51,      // A item entity, B AnchorKind, C anchor id, P world point, V direction
        TetherSnapped = 52,     // A tether, P where
        PickedUp = 60,          // only to that player: A ItemId, B count
        CraftFinished = 61,     // only to that player: A recipe id, B count
        RecipeLearned = 62,     // only to that player: A recipe id
        CommandRejected = 63,   // only to that player: A CommandType, B RejectReason, C command seq
        ItemUsed = 64,          // A player, B ItemId
        BeaconLit = 70,         // B player
        ServerNotice = 71,      // Text
    }

    /// <summary>Who should hear about an event.</summary>
    public enum Audience : byte { Everyone = 0, Only = 1, Near = 2 }

    public struct GameEvent
    {
        /// <summary>Added to the C of PlayerDied when the sea takes the body: it stays in one piece for now and is torn apart bite by bite.</summary>
        public const int Fed = 0x100;
        /// <summary>Added to the C of PlayerDied when the body is in deep water: it sinks, and whatever is near feeds on it.</summary>
        public const int Sea = 0x200;
        /// <summary>Added to the C of PlayerDied when they are ripped in two there and then, on a deck or a beach.</summary>
        public const int Halved = 0x400;
        /// <summary>With Halved: down the middle, not across the waist.</summary>
        public const int Lengthwise = 0x800;
        /// <summary>Of PlayerDied: what did it.</summary>
        public readonly DeathCause Cause => (DeathCause)(C & 0xFF);

        public EventType Type;
        public Audience Audience;
        public byte Only;           // player id when Audience is Only
        public double Time;         // server time it happened; clients play it when their interpolated clock reaches it
        public int A, B, C;
        public float F;
        public Vector3 P, V;
        public uint Seed;           // same randomness for everyone, so all players see the same limb go the same way
        public string Text;

        public static int PackCell(CellCoord c) => ((byte)c.X << 8) | (byte)c.Z;
        public static CellCoord UnpackCell(int v) => new CellCoord((sbyte)(byte)(v >> 8), (sbyte)(byte)v);
    }
}
