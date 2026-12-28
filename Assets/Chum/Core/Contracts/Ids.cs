using System;

namespace Chum.Core
{
    // Every value here goes over the network and into save data. Append, never renumber.

    public enum ItemId : ushort
    {
        None = 0,

        // Raw materials
        Wood = 1, PalmFiber = 2, Stone = 3, Coconut = 4, SeaGrapes = 5, Obsidian = 6, ScrapMetal = 7,
        RawMeat = 8, Bone = 9, Hide = 10, RipjawTooth = 11, Blubber = 12, GlowGland = 13,
        LeviathanScale = 14, LeviathanFang = 15, LeviathanHeart = 16,

        // Components
        Rope = 30, Cloth = 31, Plank = 32, MetalIngot = 33, BlastGel = 34,

        // Tools
        StoneAxe = 50, StonePick = 51, BuildersHammer = 52, BoneKnife = 53, IronAxe = 54, IronPick = 55,
        Paddle = 56, Torch = 57, Lantern = 58, GrappleHook = 59,

        // Weapons
        WoodenSpear = 70, BoneSpear = 71, Harpoon = 72, IronHarpoon = 73, FangBlade = 74,
        BoomCoconut = 75, ChumBucket = 76, BallistaBolt = 77,

        // Consumables
        CookedMeat = 90, Bandage = 91, RegrowthStew = 92,

        // Wearables
        HideSatchel = 100, LeviathanPack = 101, BoneArmor = 102, FloatVest = 103,

        // Curios
        ConchShell = 110,
    }

    public enum ItemCategory : byte { Material, Component, Tool, Weapon, Food, Medical, Wearable, Curio }

    [Flags]
    public enum ToolClass : ushort
    {
        None = 0, Chop = 1, Mine = 2, Butcher = 4, Build = 8, Paddle = 16, Light = 32,
        Throwable = 64, Tethered = 128, Bait = 256, Explosive = 512, Stab = 1024, Slash = 2048,
    }

    public enum UseKind : byte { None, Eat, Drink, Heal, Regrow, Wear, Ignite, Arm, VoiceBoost }

    public enum Station : byte { None = 0, Campfire = 1, Workbench = 2, Forge = 3 }

    public enum RecipeCategory : byte { Tools, Weapons, Survival, Materials, Gear }

    public enum CellKind : byte { None = 0, LogFloat = 1, PlankDeck = 2, IronHull = 3 }

    public enum StructureKind : byte
    {
        None = 0,
        Campfire = 1, Workbench = 2, Forge = 3, StashChest = 4,
        Mast = 10, Rudder = 11, Anchor = 12, Railing = 13, WallPanel = 14, Ladder = 15,
        Ballista = 20, SpikeRam = 21, LanternPost = 22, RainCatcher = 23,
        Idol = 40, // the beacon altar on the peak; exists from the start, cannot be built
    }

    /// <summary>How a structure snaps to a raft cell. Free = anywhere on land.</summary>
    public enum StructureSnap : byte { CellCenter, CellEdge }

    public enum NodeKind : byte
    {
        None = 0, PalmTree = 1, YoungPalm = 2, FiberBush = 3, GrapeBush = 4, Boulder = 5, StonePile = 6,
        DriftwoodPile = 7, ObsidianVein = 8, ScrapHeap = 9, BonePile = 10,
    }

    public enum SurfaceKind : byte { Sand, WetSand, Grass, JungleSoil, Rock, Obsidian, Reef, DeepSilt, Wood, Metal, Flesh }

    public enum MonsterKind : byte { None = 0, Ripjaw = 1, Hookmaw = 2, Leviathan = 3 }

    public enum MonsterAction : byte
    {
        Cruise = 0,      // patrolling, unaware
        Investigate = 1, // heading to a smell or a sound
        Circle = 2,      // around a victim, waiting for the window to run out
        Rush = 3,        // committed to an attack run
        Bite = 4,        // jaws closing; damage lands MonsterDef.BiteHitTime after ActionStart
        Thrash = 5,      // holding flesh and shaking it
        Feed = 6,        // eating a corpse or bait
        Breach = 7,      // airborne out of the water
        GrabHold = 8,    // a Hookmaw with a living player in its jaws, or one of two that haul at the same body
        RamRaft = 9,     // charging or biting raft cells
        Coil = 10,       // Leviathan only: wrapping a raft
        Stagger = 11,    // recoiling from a heavy hit
        Flee = 12,
        Dying = 13,
        Carcass = 14,    // floating belly-up, can be butchered
    }

    /// <summary>Hit zones. Also the bit index for MonsterState.LostParts.</summary>
    public enum MonsterPart : byte { Body = 0, Head = 1, Jaw = 2, Eye = 3, Gills = 4, FinLeft = 5, FinRight = 6, Tail = 7, Lure = 8, MouthInside = 9 }

    public enum LifeState : byte { Alive = 0, Dying = 1, Dead = 2 }

    /// <summary>What the water is doing to a player right now. Drives audio, haptics and AI.</summary>
    public enum HuntPhase : byte
    {
        Safe = 0,     // dry, or shallows no monster can reach
        Splash = 1,   // just went in; everything nearby heard it
        Noticed = 2,  // shapes rising from the dark
        Closing = 3,  // fins on the surface, circle tightening
        Swarm = 4,    // window over: they bite
        Cooling = 5,  // back out; the scent fades slowly, so hopping back in resumes the clock
    }

    [Flags]
    public enum LimbFlags : byte { None = 0, LegLeft = 1, LegRight = 2, ArmLeft = 4, ArmRight = 8, Head = 16, Torn = 32 /* torso ripped open */, Burst = 64 /* all at once: nothing of the body is left to draw */, Halved = 128 /* ripped in two: the halves are loose pieces now */ }

    public enum DeathCause : byte { Unknown, Ripjaws, Hookmaw, Leviathan, Drowned, Starved, Thirst, BledOut, Explosion, FellOffTheMap, GaveUp }

    public enum SlotArea : byte { None = 0, Hand = 1, Belt = 2, Pack = 3, Worn = 4, Container = 5 }

    public enum ContainerKind : byte { StashChest = 1, ChumBag = 2, FlotsamCrate = 3, FlotsamBarrel = 4 }

    /// <summary>What a tether end or an embedded item is attached to.</summary>
    public enum AnchorKind : byte { None = 0, World = 1, Raft = 2, Monster = 3, Item = 4, Player = 5 }

    public enum ItemMotion : byte { Resting = 0, Flying = 1, Floating = 2, Sinking = 3, Embedded = 4 }

    public enum Hand : byte { Left = 0, Right = 1 }

    public enum RejectReason : byte
    {
        None = 0, TooFar, MissingIngredients, NeedsStation, RecipeLocked, NoRoom, WrongTool, BadPlacement, NotConnected,
        AlreadyTaken, NotAlive, LimbMissing, NeedsCell, QueueFull, TooManyCells, Cooldown,
    }
}
