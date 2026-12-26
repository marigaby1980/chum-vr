using System;

namespace Chum.Core
{
    /// <summary>A pile of one item. Durability is per item, 0..1000, and only meaningful when the def has MaxDurability.</summary>
    public struct ItemStack : IEquatable<ItemStack>
    {
        public ItemId Id;
        public ushort Count;
        public ushort Durability;

        public ItemStack(ItemId id, int count = 1, int durability = 1000)
        { Id = id; Count = (ushort)count; Durability = (ushort)durability; }

        public bool IsEmpty => Id == ItemId.None || Count == 0;
        public static readonly ItemStack Empty = default;
        public bool Equals(ItemStack o) => Id == o.Id && Count == o.Count && Durability == o.Durability;
        public override bool Equals(object o) => o is ItemStack s && Equals(s);
        public override int GetHashCode() => ((int)Id << 16) ^ (Count << 4) ^ Durability;
        public override string ToString() => IsEmpty ? "-" : $"{Id}x{Count}";
    }

    /// <summary>Address of one slot. ContainerId is only used when Area is Container.</summary>
    public struct SlotRef : IEquatable<SlotRef>
    {
        public SlotArea Area;
        public byte Index;
        public int ContainerId;

        public SlotRef(SlotArea area, int index, int containerId = 0) { Area = area; Index = (byte)index; ContainerId = containerId; }
        public static SlotRef OfHand(Hand h) => new SlotRef(SlotArea.Hand, (int)h);
        public static SlotRef OfPack(int i) => new SlotRef(SlotArea.Pack, i);
        public static SlotRef OfBelt(int i) => new SlotRef(SlotArea.Belt, i);
        public static SlotRef OfWorn(int i) => new SlotRef(SlotArea.Worn, i);
        public static SlotRef OfContainer(int id, int i) => new SlotRef(SlotArea.Container, i, id);
        public bool Equals(SlotRef o) => Area == o.Area && Index == o.Index && ContainerId == o.ContainerId;
        public override bool Equals(object o) => o is SlotRef s && Equals(s);
        public override int GetHashCode() => ((int)Area << 24) ^ (Index << 16) ^ ContainerId;
        public override string ToString() => $"{Area}[{Index}]" + (ContainerId != 0 ? $"@{ContainerId}" : "");
    }

    /// <summary>Static description of an item. The table lives in Content/ItemTable.cs.</summary>
    public sealed class ItemDef
    {
        public ItemId Id;
        public string Name;
        public string Blurb;           // one short line for the pack board
        public ItemCategory Category;
        public int MaxStack = 1;
        public float Weight;           // kg; only matters in water, where it eats your breach jump
        public int MaxDurability;      // hits; 0 = does not wear
        public ToolClass Tool;
        public float HarvestPower = 1; // multiplier on node and carcass damage
        public float MeleeDamage;
        public float ThrowDamage;
        public float Reach = 0.35f;    // metres from grip to the business end
        public UseKind Use;
        public float Food, Water, Heal;
        public float FuelSeconds;      // burn time in a fire; 0 = not fuel
        public string Model;           // GLB name without extension, e.g. "item_stone_axe"
        public int WornSlot = -1;      // 0 = back, 1 = body
        public int ExtraPackSlots;
        public float BiteArmor;        // 0..1 bite damage ignored
        public float BreachBonus;      // m/s added to the breach jump
    }

    public struct Ingredient
    {
        public ItemId Id;
        public int Count;
        public Ingredient(ItemId id, int count) { Id = id; Count = count; }
    }

    public sealed class RecipeDef
    {
        public ushort Id;              // stable; index into the known-recipes bitset
        public ItemId Output;
        public int OutputCount = 1;
        public Ingredient[] Inputs;
        public Station Station;
        public float Seconds;
        public RecipeCategory Category;
        public int Tier;               // 0..3, for sorting and card colour
        public ItemId UnlockedBy;      // first pickup of this item teaches the recipe; None = known from the start
        public ItemId SmashA, SmashB;  // clap these two together to craft it (other inputs come from the pack)
    }

    public sealed class CellDef
    {
        public CellKind Kind;
        public string Name, Blurb, Model;
        public Ingredient[] Cost;      // for LogFloat the full cost; for the others the cost of upgrading a cell
        public float MaxHealth;
        public float Buoyancy;         // kg carried
        public float Mass;
    }

    public sealed class StructureDef
    {
        public StructureKind Kind;
        public string Name, Blurb, Model;
        public Ingredient[] Cost;
        public StructureSnap Snap;
        public bool OnLand, OnRaft;
        public float MaxHealth;
        public Station Station;        // which crafting station it provides
        public int ContainerSlots;
        public float Mass;
    }

    public sealed class NodeDef
    {
        public NodeKind Kind;
        public string Name;
        public string[] Models;        // variants
        public ToolClass Needs;        // None = bare hands
        public float Health;           // damage to deplete
        public Ingredient[] YieldPerStage; // granted at each quarter of health lost, plus on depletion
        public Ingredient[] YieldOnBreak;
        public float RegrowSeconds;
        public float Radius, Height;   // cylinder for hit tests and blocking
    }
}
