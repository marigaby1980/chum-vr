using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>One thing the hammer can put down. Exactly one of Cell and Structure is set, or Dismantle.</summary>
    public struct Blueprint : IEquatable<Blueprint>
    {
        public CellKind Cell;
        public StructureKind Structure;
        public bool Dismantle;
        public string Name => Dismantle ? "Take apart" : Cell != CellKind.None ? CellTable.Get(Cell).Name : StructureTable.Get(Structure).Name;
        public string Blurb => Dismantle ? "Hit it with the hammer. Half of it comes back." : Cell != CellKind.None ? CellTable.Get(Cell).Blurb : StructureTable.Get(Structure).Blurb;
        public string Model => Dismantle ? "" : Cell != CellKind.None ? CellTable.Get(Cell).Model : StructureTable.Get(Structure).Model;
        public Ingredient[] Cost => Dismantle ? Array.Empty<Ingredient>() : Cell != CellKind.None ? CellTable.Get(Cell).Cost : StructureTable.Get(Structure).Cost;
        /// <summary>PlankDeck and IronHull go on top of a cell that is already there.</summary>
        public bool IsUpgrade => Cell == CellKind.PlankDeck || Cell == CellKind.IronHull;
        public bool Equals(Blueprint o) => Cell == o.Cell && Structure == o.Structure && Dismantle == o.Dismantle;
        public override bool Equals(object o) => o is Blueprint b && Equals(b);
        public override int GetHashCode() => (int)Cell << 8 | (int)Structure | (Dismantle ? 1 << 16 : 0);
        public static implicit operator Blueprint(CellKind c) => new Blueprint { Cell = c };
        public static implicit operator Blueprint(StructureKind s) => new Blueprint { Structure = s };
    }

    /// <summary>
    /// The disc on your free palm while the other hand holds a hammer: three tabs, up to eight blueprints in a ring, and underneath what the
    /// chosen one costs and whether it can go where you point.
    /// </summary>
    public sealed class BuildWheel
    {
        public const float Width = 0.262f, Height = 0.406f;
        const int FirstTab = 1, FirstItem = 10, TakeApart = 30;
        const float WheelY = 0.036f, Radius = 0.0865f, Key = 0.0565f;

        static readonly Blueprint[][] tabs =
        {
            new Blueprint[] { CellKind.LogFloat, CellKind.PlankDeck, CellKind.IronHull, StructureKind.Mast, StructureKind.Rudder, StructureKind.Anchor, StructureKind.Ladder, StructureKind.Railing },
            new Blueprint[] { StructureKind.Campfire, StructureKind.Workbench, StructureKind.Forge, StructureKind.StashChest, StructureKind.RainCatcher, StructureKind.LanternPost },
            new Blueprint[] { StructureKind.WallPanel, StructureKind.SpikeRam, StructureKind.Ballista },
        };
        static readonly string[] tabNames = { "Raft", "Camp", "Fight" }, tabIcons = { "icon_raft", "icon_station_campfire", "icon_weapons" };

        public int Tab { get; private set; }
        public Blueprint Selected { get; private set; } = CellKind.LogFloat;

        /// <summary>Every blueprint in the game, for tests.</summary>
        public static IEnumerable<Blueprint> All { get { foreach (var t in tabs) foreach (var b in t) yield return b; } }

        /// <summary>Steps through the ring; for a thumbstick or a mouse wheel.</summary>
        public void Step(int by)
        {
            var ring = tabs[Tab]; int at = Array.IndexOf(ring, Selected);
            Selected = ring[(((at < 0 ? 0 : at + by) % ring.Length) + ring.Length) % ring.Length];
        }

        /// <summary>head decides which chests count. verdict is what the ghost says; pointing = false while there is no ghost at all.</summary>
        public void Draw(UiPainter p, UiDrawList list, in UiInput input, WorldState world, Inventory inv, Vector3 head, bool pointing, RejectReason verdict)
        {
            p.Begin(list, Width, Height, input);
            p.Panel(0, 0, Width, Height, UiTheme.SlateTop, 0.016f, 0.0016f, UiTheme.FrameDark, UiTheme.SlateDeep);
            const float tw = 0.0785f;
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * (tw + 0.0045f), y = Height / 2 - 0.026f;
                p.Key(FirstTab + i, x, y, tw, 0.038f, tabNames[i], i == Tab ? UiTheme.TealDark : UiTheme.Slot, tabIcons[i], true, i == Tab, 0.0100f);
            }
            var ring = tabs[Tab];
            p.Panel(0, WheelY, Radius * 2 + Key + 0.004f, Radius * 2 + Key + 0.004f, UiTheme.SlateDeep, Radius + Key / 2);
            for (int i = 0; i < ring.Length; i++)
            {
                float a = 2 * MathF.PI * i / ring.Length, x = MathF.Sin(a) * Radius, y = WheelY + MathF.Cos(a) * Radius; var b = ring[i]; int action = FirstItem + i;
                bool here = b.Equals(Selected), hover = p.Hovering(action), can = Affordable(world, inv, head, b);
                uint face = here ? UiTheme.TealDark : hover ? UiTheme.SlotLit : UiTheme.Slot;
                p.Panel(x, y, Key, Key, UiTheme.Lighter(face, 0.05f), 0.015f, here ? 0.0024f : 0.0010f, here ? UiTheme.Gold : can ? UiTheme.Teal : UiTheme.SlotRim, UiTheme.Darker(face, 0.2f), here ? 0.4f : hover ? 0.3f : 0);
                p.Model(b.Model, x, y, Key * 0.72f, 0.010f, here ? input.Time * 0.7f : 0.5f);
                p.Target(action, x, y, Key, Key);
            }
            bool apart = Selected.Dismantle;
            p.Key(TakeApart, 0, WheelY, 0.086f, 0.050f, "Take apart", apart ? UiTheme.Coral : UiTheme.CoralDark, null, true, apart, 0.0098f, UiFont.Bold, 0.016f);

            float left = -Width / 2 + 0.014f, w = Width - 0.028f, ty = -0.0935f;
            p.FitText(Selected.Name, left, ty, 0.0150f, UiTheme.Bone, w, UiFont.Title);
            if (Selected.IsUpgrade || apart) p.FitText(apart ? "Hit a piece with the hammer." : "Trigger on a deck you already have.", left, ty - 0.0205f, UiTheme.Small, UiTheme.Muted, w);
            else p.FitText(Selected.Blurb, left, ty - 0.0205f, UiTheme.Small, UiTheme.Muted, w);
            var cost = Selected.Cost; float cw = (w - 0.006f) / 2;
            for (int i = 0; i < cost.Length && i < 4; i++)
            {
                int have = CraftingRules.Available(world, inv, head, cost[i].Id); bool ok = have >= cost[i].Count; uint c = ok ? UiTheme.Teal : UiTheme.Coral;
                float x = left + cw / 2 + i % 2 * (cw + 0.006f), y = ty - 0.0415f - i / 2 * 0.0255f;
                p.Panel(x, y, cw, 0.0230f, UiTheme.Mix(UiTheme.SlotTop, c, 0.12f), 0.006f);
                p.Model(cost[i].Id, x - cw / 2 + 0.0135f, y, 0.0195f, 0.006f);
                string n = UiPainter.Number(Math.Min(have, 999)) + "/" + UiPainter.Number(cost[i].Count); float nw = p.Width(n, UiTheme.Small, UiFont.Bold);
                p.Text(n, x + cw / 2 - 0.006f, y, UiTheme.Small, c, UiFont.Bold, UiAlign.Right);
                p.FitText(ItemTable.Get(cost[i].Id).Name, x - cw / 2 + 0.0265f, y, UiTheme.Small, UiTheme.Bone, cw - 0.0355f - nw, UiFont.Body, UiAlign.Left, 0, 0.0062f);
            }
            bool paid = apart || Affordable(world, inv, head, Selected), go = pointing && paid && verdict == RejectReason.None;
            string say = !pointing ? "Point the hammer where it should go" : !paid ? "You are short of something." : go ? (apart ? "Swing!" : "Trigger puts it down") : Card.Reason(verdict);
            p.FitText(say, 0, -Height / 2 + 0.0120f, 0.0100f, go ? UiTheme.Teal : pointing ? UiTheme.Coral : UiTheme.Faint, w, UiFont.Bold, UiAlign.Centre);
        }

        public static bool Affordable(WorldState world, Inventory inv, Vector3 head, in Blueprint b)
        {
            var cost = b.Cost;
            for (int i = 0; i < cost.Length; i++) if (CraftingRules.Available(world, inv, head, cost[i].Id) < cost[i].Count) return false;
            return true;
        }

        public void Poke(int action)
        {
            if (action == TakeApart) { Selected = Selected.Dismantle ? tabs[Tab][0] : new Blueprint { Dismantle = true }; return; }
            if (action >= FirstItem && action < FirstItem + tabs[Tab].Length) { Selected = tabs[Tab][action - FirstItem]; return; }
            if (action < FirstTab || action >= FirstTab + tabs.Length || action - FirstTab == Tab) return;
            Tab = action - FirstTab; Selected = tabs[Tab][0];
        }
    }
}
