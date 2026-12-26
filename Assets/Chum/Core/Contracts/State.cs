using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // One set of state classes, used on both sides:
    //  * the server simulation owns and mutates an instance (ServerWorld.State)
    //  * each client holds a mirror (ClientWorld.State) that networking fills in and interpolates
    // Views, animators and UI only ever read a WorldState, so they cannot tell host from client.
    //
    // Axes match Unity: +X right, +Y up, +Z forward, metres, left-handed. Sea level is y = 0.
    // Rotations use Unity's convention: Vector3.Transform(v, a * b) applies b first, then a.

    [Flags]
    public enum PoseFlags : ushort
    {
        None = 0, TouchLeft = 1, TouchRight = 2, Swimming = 4, PackOpen = 8, Talking = 16, ConchAtMouth = 32,
        HeadUnderwater = 64, Desktop = 128,
    }

    /// <summary>What a client reports about its own body, about 30 times a second.</summary>
    public struct PlayerPose
    {
        public uint Seq;
        public int FrameRaft;       // when standing on a raft, positions and rotations are in that raft's local space
        public Vector3 Head, HandL, HandR;
        public Quaternion HeadRot, HandLRot, HandRRot;
        public Vector3 Velocity;    // body velocity in world space
        public byte GripL, GripR, TriggerL, TriggerR;
        public PoseFlags Flags;
    }

    /// <summary>A chunk bitten out of a body. Position is in the owner's root space (metres, unscaled model space).</summary>
    public struct WoundMark
    {
        public Vector3 Position;
        public float Radius;
        public float Bornf;         // server time, for fresh-blood shading
        public MonsterPart Part;
    }

    public sealed class PlayerState
    {
        public byte Id;             // 1..Tuning.MaxPlayers; 0 means "nobody"
        public string Name = "";
        public uint FurColor = 0xFF8A5A35; // 0xAARRGGBB
        public PlayerPose Pose;     // always resolved to world space here (FrameRaft kept for reference)
        public LifeState Life;
        public double LifeChangedAt;
        public float Health = 100, Hunger = 100, Thirst = 100; // 100 = full
        public float Bleeding;      // health lost per second
        public LimbFlags LostLimbs;
        public HuntPhase Hunt;
        public float HuntMeter;     // 0..1 = share of the safe window already used; above 1 = swarm time
        public ItemStack HeldL, HeldR;
        public ItemId WornBack, WornBody;
        public ushort Kills, Deaths;
        public float Loudness;      // 0..1, drives the jaw and the speaking icon
        public readonly List<WoundMark> Wounds = new List<WoundMark>();
        public int GrabbedBy;       // monster id while in a Hookmaw's jaws
    }

    public sealed class MonsterState
    {
        public int Id;
        public MonsterKind Kind;
        public Vector3 Position;    // centre of the head joint; the body trails behind along the path swum
        public Quaternion Rotation; // +Z is where the snout points
        public Vector3 Velocity;
        public float Scale = 1;
        public MonsterAction Action;
        public double ActionStart;  // server time
        public byte TargetPlayer;
        public int TargetRaft;
        public float Health01 = 1;
        public float Rage01;
        public ushort LostParts;    // bit per MonsterPart
        public byte ButcherStage;   // 0 fresh .. 4 bare ribs
        public readonly List<WoundMark> Wounds = new List<WoundMark>(); // newest last, at most Tuning.MaxWounds

        public bool HasLost(MonsterPart p) => (LostParts & (1 << (int)p)) != 0;
    }

    /// <summary>Raft cells sit on a grid of Tuning.CellSize squares; cell (0,0) is centred on the raft origin.</summary>
    public struct CellCoord : IEquatable<CellCoord>
    {
        public sbyte X, Z;
        public CellCoord(int x, int z) { X = (sbyte)x; Z = (sbyte)z; }
        public bool Equals(CellCoord o) => X == o.X && Z == o.Z;
        public override bool Equals(object o) => o is CellCoord c && Equals(c);
        public override int GetHashCode() => ((byte)X << 8) | (byte)Z;
        public Vector3 LocalCentre => new Vector3(X * Tuning.CellSize, 0, Z * Tuning.CellSize);
        public override string ToString() => $"({X},{Z})";
    }

    public struct RaftCell
    {
        public CellKind Kind;
        public float Health01;
    }

    public sealed class RaftState
    {
        public int Id;
        public Vector3 Position;    // origin cell, at the walking surface (top of the deck)
        public Quaternion Rotation = Quaternion.Identity;
        public Vector3 Velocity;
        public Vector3 AngularVelocity;
        public readonly Dictionary<CellCoord, RaftCell> Cells = new Dictionary<CellCoord, RaftCell>();
        public float SailSet;       // 0 furled .. 1 full
        public float Rudder;        // -1..1
        public bool AnchorDown;
        public int Version;         // changes whenever cells change; views rebuild when it does

        public Vector3 ToWorld(Vector3 local) => Position + Vector3.Transform(local, Rotation);
        public Vector3 ToLocal(Vector3 world) => Vector3.Transform(world - Position, Quaternion.Conjugate(Rotation));
    }

    public sealed class StructureState
    {
        public int Id;
        public StructureKind Kind;
        public int RaftId;          // 0 = on land and Position/Rotation are world space; otherwise raft-local
        public Vector3 Position;
        public Quaternion Rotation = Quaternion.Identity;
        public float Health01 = 1;
        public int ContainerId;     // chests
        public bool Active;         // fire lit, lantern on, anchor down, ballista loaded
        public float ValueA;        // fuel seconds left | sail 0..1 | rudder -1..1 | ballista yaw (radians) | water stored 0..1
        public float ValueB;        // ballista pitch (radians)
        public byte UsedBy;         // player at the ballista
    }

    public sealed class WorldItemState
    {
        public int Id;
        public ItemStack Stack;     // empty for containers
        public ItemMotion Motion;
        public AnchorKind Frame;    // World, Raft or Monster: which space Position/Rotation are in
        public int FrameId;
        public Vector3 Position;
        public Quaternion Rotation = Quaternion.Identity;
        public Vector3 Velocity;
        public int ContainerId;     // chum bags and flotsam: what is inside
        public ContainerKind ContainerKind;
        public byte ThrownBy;
        public byte OwnerId;        // chum bags: whose death this was
        public double SpawnedAt;
    }

    /// <summary>A rope: harpoon line or grapple. Runs from a hand (or ballista) to whatever the head is stuck in.</summary>
    public sealed class TetherState
    {
        public int Id;
        public byte Player;
        public Hand Hand;
        public int ItemEntity;      // the embedded harpoon or hook
        public int TiedToStructure; // non-zero when made fast to a raft structure instead of a hand
        public float RestLength;
        public float Tension01;     // 1 = about to snap
    }

    public struct NodeState
    {
        public float Health01;      // 0 = depleted
        public double RegrowAt;
    }

    public sealed class ContainerState
    {
        public int Id;
        public ContainerKind Kind;
        public string Label = "";
        public ItemStack[] Slots = Array.Empty<ItemStack>();
    }

    public struct CraftJob
    {
        public ushort RecipeId;
        public byte Remaining;      // how many still to make, counting the one in progress
        public float Progress01;
        public int StationId;       // structure id, 0 = in hand
    }

    /// <summary>Everything one player carries. On a client only the local player's copy is filled in.</summary>
    public sealed class Inventory
    {
        public readonly ItemStack[] Hands = new ItemStack[2];
        public readonly ItemStack[] Belt = new ItemStack[Tuning.BeltSlots];   // 0 left hip, 1 right hip, 2 chest, 3 back sling
        public ItemStack[] Pack = new ItemStack[Tuning.BasePackSlots];
        public readonly ItemStack[] Worn = new ItemStack[2];                 // 0 back, 1 body
        public readonly HashSet<ushort> KnownRecipes = new HashSet<ushort>();
        public readonly List<CraftJob> Queue = new List<CraftJob>();
        public float Weight;        // kg, kept up to date by the server
        public int Version;
    }

    public sealed class WorldState
    {
        public double Time;         // server seconds
        public float Hour = 9f;     // 0..24
        public float Storm01;       // 0 calm .. 1 full storm; scales waves, wind, rain and sky
        public float WindHeading;   // radians, 0 = blowing towards +Z, pi/2 = towards +X
        public float WindSpeed = 5f;// m/s
        public bool BeaconLit;
        public readonly Dictionary<byte, PlayerState> Players = new Dictionary<byte, PlayerState>();
        public readonly Dictionary<int, MonsterState> Monsters = new Dictionary<int, MonsterState>();
        public readonly Dictionary<int, RaftState> Rafts = new Dictionary<int, RaftState>();
        public readonly Dictionary<int, StructureState> Structures = new Dictionary<int, StructureState>();
        public readonly Dictionary<int, WorldItemState> Items = new Dictionary<int, WorldItemState>();
        public readonly Dictionary<int, TetherState> Tethers = new Dictionary<int, TetherState>();
        public readonly Dictionary<int, ContainerState> Containers = new Dictionary<int, ContainerState>(); // client: only ones it has open
        public NodeState[] Nodes = Array.Empty<NodeState>(); // parallel to WorldGen.Nodes

        public bool IsNight => Hour < 5.5f || Hour > 19.5f;

        /// <summary>World position of a structure whether it stands on land or on a raft.</summary>
        public Vector3 WorldPosition(StructureState s) =>
            s.RaftId != 0 && Rafts.TryGetValue(s.RaftId, out var r) ? r.ToWorld(s.Position) : s.Position;

        public Quaternion WorldRotation(StructureState s) =>
            s.RaftId != 0 && Rafts.TryGetValue(s.RaftId, out var r) ? r.Rotation * s.Rotation : s.Rotation;

        public Vector3 WorldPosition(WorldItemState i)
        {
            if (i.Frame == AnchorKind.Raft && Rafts.TryGetValue(i.FrameId, out var r)) return r.ToWorld(i.Position);
            if (i.Frame == AnchorKind.Monster && Monsters.TryGetValue(i.FrameId, out var m))
                return m.Position + Vector3.Transform(i.Position * m.Scale, m.Rotation);
            return i.Position;
        }

        public Quaternion WorldRotation(WorldItemState i)
        {
            if (i.Frame == AnchorKind.Raft && Rafts.TryGetValue(i.FrameId, out var r)) return r.Rotation * i.Rotation;
            if (i.Frame == AnchorKind.Monster && Monsters.TryGetValue(i.FrameId, out var m)) return m.Rotation * i.Rotation;
            return i.Rotation;
        }
    }
}
