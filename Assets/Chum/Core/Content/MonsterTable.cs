using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    /// <summary>
    /// One hit sphere in root space at scale 1: head joint at the origin, snout towards +Z, body lying straight along -Z.
    /// The live body trails along the path swum, so bend Centre.Z along that path before testing (the server does, in
    /// MonsterBody). Hit points in events and wounds are always given back in this straight, bind-pose space.
    /// </summary>
    public readonly struct PartSphere
    {
        public readonly MonsterPart Part;
        public readonly Vector3 Centre;
        public readonly float Radius;
        public PartSphere(MonsterPart part, float x, float y, float z, float radius) { Part = part; Centre = new Vector3(x, y, z); Radius = radius; }
    }

    public sealed class MonsterDef
    {
        public MonsterKind Kind;
        public string Name;             // "Ripjaw"
        public string Model;            // GLB name; carcasses use the same model with ButcherStage
        public float Length;            // metres, snout tip to tail tip
        public float HeadLength;        // snout tip to the head joint (the root)
        public float BodyRadius;        // half thickness of the trunk; keeps animals out of each other, the ground and rafts
        public float Health;
        public float CruiseSpeed, RushSpeed; // m/s
        public float Acceleration;      // m/s^2
        public float TurnRate;          // radians per second at cruising speed; rushing animals turn wider
        public float BiteDamage;
        public float BiteHitTime;       // seconds from ActionStart of Bite until the jaws meet and the damage lands
        public float BiteSeconds;       // how long the whole Bite action lasts
        public float BiteReach;         // metres from the head joint to what the closing jaws can catch
        public float HoldDamage;        // per second while something is held (Hookmaw)
        public float SwallowSeconds;    // held this long and it goes down whole
        public float RaftBite;          // damage to a cell
        public float CoilDamage;        // per second to every cell the coils touch
        public float MinDepth;          // needs at least this much water
        public float SplashRange;       // how far away it notices something dropping in
        public float SmellRange;        // how far away it notices blood
        public float FleeBelow;         // health share under which it runs
        public float DyingSeconds;      // Dying action before it turns into a carcass
        public float InsideBlast;       // damage of a boom coconut that goes off in its mouth
        public Ingredient[] Loot;       // whole carcass, shared out over the four butcher stages
        public PartSphere[] Parts;
        public float[] PartMultiplier;  // indexed by MonsterPart
        public float MaxPartDamage;     // damage to one fin, tail or lure before it comes off

        public float Multiplier(MonsterPart p) => (int)p < PartMultiplier.Length ? PartMultiplier[(int)p] : 1f;
        public float TailLength => Length - HeadLength;
    }

    public static class MonsterTable
    {
        //                                      Body Head  Jaw  Eye  Gills FinL  FinR  Tail  Lure  MouthInside
        static readonly float[] ripjawWeak = { 1f, 1.1f, 1f, 2.5f, 2f, 0.7f, 0.7f, 0.8f, 1f, 1.5f };
        static readonly float[] hookmawWeak = { 1f, 1f, 1f, 2.5f, 1.4f, 0.7f, 0.7f, 0.8f, 2.5f, 3f };
        static readonly float[] leviathanWeak = { 0.7f, 0.8f, 1f, 2.5f, 1f, 1f, 1f, 0.7f, 1f, 3f }; // gills go to 2.5 while they are lit

        // After the arrays above: static initialisers run in textual order and the defs hold on to them.
        static readonly MonsterDef[] all = { Ripjaw(), Hookmaw(), Leviathan() };

        public static IReadOnlyList<MonsterDef> All => all;
        /// <summary>Null for None and unknown kinds.</summary>
        public static MonsterDef Get(MonsterKind kind) { int i = (int)kind - 1; return (uint)i < (uint)all.Length ? all[i] : null; }

        /// <summary>Leviathan gill sacs only hurt this much while they glow: during Rush, Bite, Coil and RamRaft.</summary>
        public const float LitGillMultiplier = 2.5f;

        static MonsterDef Ripjaw() => new MonsterDef
        {
            Kind = MonsterKind.Ripjaw, Name = "Ripjaw", Model = "ripjaw",
            Length = 2.8f, HeadLength = 0.5f, BodyRadius = 0.28f, Health = 70,
            CruiseSpeed = 3.5f, RushSpeed = 11f, Acceleration = 16f, TurnRate = 3.2f,
            BiteDamage = 18, BiteHitTime = 0.2f, BiteSeconds = 0.6f, BiteReach = 1.0f,
            RaftBite = 6, MinDepth = 0.9f, SplashRange = 45, SmellRange = 90, FleeBelow = 0.25f, DyingSeconds = 1.4f,
            InsideBlast = 1000, MaxPartDamage = 22,
            Loot = new[] { new Ingredient(ItemId.RawMeat, 3), new Ingredient(ItemId.Bone, 2), new Ingredient(ItemId.RipjawTooth, 3), new Ingredient(ItemId.Hide, 1) },
            PartMultiplier = ripjawWeak,
            Parts = new[]
            {
                new PartSphere(MonsterPart.MouthInside, 0, -0.04f, 0.36f, 0.13f),
                new PartSphere(MonsterPart.Eye, -0.13f, 0.10f, 0.24f, 0.075f), new PartSphere(MonsterPart.Eye, 0.13f, 0.10f, 0.24f, 0.075f),
                new PartSphere(MonsterPart.Gills, -0.15f, -0.02f, -0.16f, 0.12f), new PartSphere(MonsterPart.Gills, 0.15f, -0.02f, -0.16f, 0.12f),
                new PartSphere(MonsterPart.Jaw, 0, -0.13f, 0.30f, 0.18f), new PartSphere(MonsterPart.Head, 0, 0.03f, 0.12f, 0.27f),
                new PartSphere(MonsterPart.FinLeft, -0.30f, -0.12f, -0.42f, 0.15f), new PartSphere(MonsterPart.FinRight, 0.30f, -0.12f, -0.42f, 0.15f),
                new PartSphere(MonsterPart.Body, 0, 0, -0.45f, 0.31f), new PartSphere(MonsterPart.Body, 0, 0, -0.9f, 0.30f),
                new PartSphere(MonsterPart.Body, 0, 0, -1.35f, 0.25f), new PartSphere(MonsterPart.Body, 0, 0, -1.75f, 0.19f),
                new PartSphere(MonsterPart.Tail, 0, 0, -2.1f, 0.24f),
            },
        };

        static MonsterDef Hookmaw() => new MonsterDef
        {
            Kind = MonsterKind.Hookmaw, Name = "Hookmaw", Model = "hookmaw",
            Length = 9f, HeadLength = 1.9f, BodyRadius = 1.05f, Health = 520,
            CruiseSpeed = 2.5f, RushSpeed = 9.5f, Acceleration = 9f, TurnRate = 1.5f,
            BiteDamage = 45, BiteHitTime = 0.35f, BiteSeconds = 1.0f, BiteReach = 2.6f, HoldDamage = 12, SwallowSeconds = 4f,
            RaftBite = 45, MinDepth = 3f, SplashRange = 45, SmellRange = 90, FleeBelow = 0f, DyingSeconds = 3f,
            InsideBlast = 600, MaxPartDamage = 110,
            Loot = new[] { new Ingredient(ItemId.RawMeat, 8), new Ingredient(ItemId.Bone, 5), new Ingredient(ItemId.Hide, 4), new Ingredient(ItemId.Blubber, 4), new Ingredient(ItemId.GlowGland, 1) },
            PartMultiplier = hookmawWeak,
            Parts = new[]
            {
                new PartSphere(MonsterPart.Lure, 0, 1.68f, 2.20f, 0.32f), new PartSphere(MonsterPart.MouthInside, 0, -0.15f, 1.35f, 0.6f),
                new PartSphere(MonsterPart.Eye, -0.8f, 0.55f, 0.95f, 0.24f), new PartSphere(MonsterPart.Eye, 0.8f, 0.55f, 0.95f, 0.24f),
                new PartSphere(MonsterPart.Gills, -0.95f, -0.1f, -0.7f, 0.42f), new PartSphere(MonsterPart.Gills, 0.95f, -0.1f, -0.7f, 0.42f),
                new PartSphere(MonsterPart.Jaw, 0, -0.65f, 1.05f, 0.8f), new PartSphere(MonsterPart.Head, 0, 0.15f, 0.55f, 1.15f),
                new PartSphere(MonsterPart.FinLeft, -1.5f, -0.5f, -1.4f, 0.62f), new PartSphere(MonsterPart.FinRight, 1.5f, -0.5f, -1.4f, 0.62f),
                new PartSphere(MonsterPart.Body, 0, 0, -1.2f, 1.2f), new PartSphere(MonsterPart.Body, 0, 0, -2.6f, 1.1f),
                new PartSphere(MonsterPart.Body, 0, 0, -3.9f, 0.85f), new PartSphere(MonsterPart.Body, 0, 0, -5.1f, 0.6f),
                new PartSphere(MonsterPart.Tail, 0, 0, -6.4f, 0.7f),
            },
        };

        static MonsterDef Leviathan() => new MonsterDef
        {
            Kind = MonsterKind.Leviathan, Name = "Leviathan", Model = "leviathan",
            Length = 42f, HeadLength = 3.6f, BodyRadius = 1.5f, Health = 3600,
            CruiseSpeed = 4f, RushSpeed = 13f, Acceleration = 7f, TurnRate = 0.9f,
            BiteDamage = 1000, BiteHitTime = 0.6f, BiteSeconds = 1.8f, BiteReach = 4.8f, HoldDamage = 0, SwallowSeconds = 0,
            RaftBite = 120, CoilDamage = 25, MinDepth = 10f, SplashRange = 120, SmellRange = 200, FleeBelow = 0f, DyingSeconds = 8f,
            InsideBlast = 900, MaxPartDamage = 100000,
            Loot = new[] { new Ingredient(ItemId.RawMeat, 15), new Ingredient(ItemId.Bone, 10), new Ingredient(ItemId.Blubber, 10), new Ingredient(ItemId.LeviathanScale, 6), new Ingredient(ItemId.LeviathanFang, 2), new Ingredient(ItemId.LeviathanHeart, 1) },
            PartMultiplier = leviathanWeak,
            Parts = LeviathanParts(),
        };

        static PartSphere[] LeviathanParts()
        {
            var p = new List<PartSphere>
            {
                new PartSphere(MonsterPart.MouthInside, 0, 0, 2.4f, 0.95f),
                new PartSphere(MonsterPart.Eye, -1.15f, 0.75f, 1.5f, 0.34f), new PartSphere(MonsterPart.Eye, 1.15f, 0.75f, 1.5f, 0.34f),
                new PartSphere(MonsterPart.Jaw, 0, -0.7f, 2.2f, 1.2f), new PartSphere(MonsterPart.Head, 0, 0.2f, 1.0f, 1.6f),
            };
            for (int i = 0; i < 4; i++)
            {
                float z = -1.8f - 1.9f * i;
                p.Add(new PartSphere(MonsterPart.Gills, -1.25f, -0.1f, z, 0.55f)); p.Add(new PartSphere(MonsterPart.Gills, 1.25f, -0.1f, z, 0.55f));
            }
            for (int i = 0; i < 13; i++)
            {
                float z = -1.5f - 2.6f * i;
                p.Add(new PartSphere(MonsterPart.Body, 0, 0, z, 1.55f - 0.075f * i));
            }
            p.Add(new PartSphere(MonsterPart.Tail, 0, 0, -36.2f, 1.0f));
            return p.ToArray();
        }
    }
}
