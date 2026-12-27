using System;
using System.Collections.Generic;
using System.Globalization;
using Chum.Core;

namespace Chum.Presentation
{
    public enum BoardNav : byte { Stay, Pack, Craft, Close }

    /// <summary>What a poke on a board asks for.</summary>
    public struct BoardResult
    {
        public BoardNav Nav;
        public bool HasCommand;
        public ClientCommand Command;
        public bool Refused;        // the key was pushed but cannot do anything now; Reason says why
        public string Reason;
        public static BoardResult Do(ClientCommand c) => new BoardResult { HasCommand = true, Command = c };
        public static BoardResult Go(BoardNav n) => new BoardResult { Nav = n };
        public static BoardResult No(string why) => new BoardResult { Refused = true, Reason = why };
    }

    /// <summary>The strip along the top that the pack and the craft board share, so switching between them feels like turning a page.</summary>
    static class PackHeader
    {
        public const int ToPack = 1, ToCraft = 2, Shut = 3;
        public const float KeyH = 0.041f;

        public static void Draw(UiPainter p, bool onCraft, int ready, PlayerState me)
        {
            float y = PackBoard.Top - KeyH / 2, x = PackBoard.Left;
            Tab(p, ToPack, x + 0.055f, y, "Pack", "icon_pack", !onCraft, 0);
            Tab(p, ToCraft, x + 0.171f, y, "Craft", "icon_craft", onCraft, ready);
            float right = -x;
            p.Key(Shut, right - KeyH / 2, y, KeyH, KeyH, null, UiTheme.Slot, "icon_close");
            if (me == null) return;
            const float step = 0.1330f; float last = right - KeyH - 0.014f;
            Need(p, last, y, "icon_thirst", me.Thirst, UiTheme.Water); Need(p, last - step, y, "icon_hunger", me.Hunger, UiTheme.Gold); Need(p, last - step * 2, y, "icon_health", me.Health, UiTheme.Coral);
        }

        static void Tab(UiPainter p, int action, float x, float y, string label, string icon, bool here, int badge)
        {
            const float w = 0.11f;
            if (here)
            {
                p.Panel(x, y - 0.002f, w, KeyH - 0.004f, UiTheme.SlotLit, 0.008f, 0, 0, UiTheme.Slot);
                p.Panel(x, y - KeyH / 2 + 0.0035f, w - 0.02f, 0.0032f, UiTheme.Teal, 0.0016f);
                p.Icon(icon, x - w / 2 + 0.021f, y, 0.021f, UiTheme.Teal);
                p.Text(label, x - w / 2 + 0.038f, y, 0.0125f, UiTheme.Bone, UiFont.Title);
            }
            else
            {
                p.Key(action, x, y, w, KeyH, label, UiTheme.Slot, icon, true, false, 0.0125f, UiFont.Title);
                if (badge > 0) Badge(p, x + w / 2 - 0.004f, y + KeyH / 2 - 0.004f, badge);
            }
        }

        public static void Badge(UiPainter p, float x, float y, int n)
        {
            string s = UiPainter.Number(n); float w = Math.Max(0.0185f, p.Width(s, UiTheme.Small, UiFont.Bold) + 0.0095f);
            p.Panel(x, y, w, 0.0185f, UiTheme.Teal, 0.009f, 0.0016f, UiTheme.Slate, 0, 0, 0.002f);
            p.Text(s, x, y, UiTheme.Small, UiTheme.Ink, UiFont.Bold, UiAlign.Centre, 0, 0.002f);
        }

        static void Need(UiPainter p, float right, float y, string icon, float value, uint color)
        {
            const float w = 0.0900f; bool low = value < 25; uint c = low ? UiTheme.Coral : color; var state = low ? UiState.Pulse : 0;
            p.Icon(icon, right - w - 0.0145f, y, 0.0190f, c, 0, 0, 0, state); p.Gauge(right - w / 2, y, w, 0.0125f, value / 100, c, state);
        }
    }

    /// <summary>
    /// The open pack, in two columns. Left is you: your body with everything worn and hung on the outside, and under it what all of that does to
    /// you in the water. Right are the pockets, and under them what the thing under your hand is, what it is good for and how to get rid of it.
    /// Hands rest at the two lower corners, so there is nothing to poke there.
    /// </summary>
    public sealed class PackBoard
    {
        public const float Width = 0.74f, Height = 0.46f, Left = -0.355f, Top = 0.215f, Bottom = -0.215f;
        public const float SlotSize = 0.052f, Pitch = 0.058f;
        public const int Columns = 8, Rows = 4;
        /// <summary>Where it hangs from the eyes: high enough that hands at rest are below it.</summary>
        public const float Ahead = 0.50f, Up = -0.07f;
        /// <summary>The two lower corners belong to resting hands: no key and no pocket reaches into them.</summary>
        public const float RestWidth = 0.060f, RestHeight = 0.090f;
        const float GridTop = 0.161f, GridBottom = GridTop - Rows * Pitch + (Pitch - SlotSize), GridLeft = -Left - Columns * Pitch + (Pitch - SlotSize), StripTop = -0.079f, Side = 0.238f;

        public void Draw(UiPainter p, UiDrawList list, in UiInput input, Inventory inv, PlayerState me, int craftableNow)
        {
            p.Begin(list, Width, Height, input);
            p.Slate(Width, Height);
            PackHeader.Draw(p, false, craftableNow, me);
            Body(p, inv);
            Grid(p, inv);
            Load(p, inv);
            Thing(p, inv);
        }

        public BoardResult Poke(int action)
        {
            switch (action)
            {
                case PackHeader.ToCraft: return BoardResult.Go(BoardNav.Craft);
                case PackHeader.Shut: return BoardResult.Go(BoardNav.Close);
                default: return default;
            }
        }

        // You from your left side, stooped the way apes stand, so that chest and back can both be pointed at; a line from every holster to where it hangs.
        static void Body(UiPainter p, Inventory inv)
        {
            const float cx = Left + Side / 2, cy = (GridTop + GridBottom) / 2, size = 0.228f;
            p.Panel(cx, cy, Side, GridTop - GridBottom, UiTheme.SlateDeep, 0.010f);
            p.Icon("icon_ape", cx, cy + 0.001f, size, 0xFF7FA3B6);
            Holster(p, SlotRef.OfWorn(0), inv.Worn[0], 0, false, "Back", "icon_pack", 0.02f, 0.56f); Holster(p, SlotRef.OfBelt(3), inv.Belt[3], 0, true, "Sling", "icon_weapons", 0.24f, 0.36f);
            Holster(p, SlotRef.OfBelt(2), inv.Belt[2], 1, false, "Chest", "icon_tools", -0.29f, 0.16f); Holster(p, SlotRef.OfWorn(1), inv.Worn[1], 1, true, "Body", "icon_gear", 0.25f, 0.00f);
            Holster(p, SlotRef.OfBelt(0), inv.Belt[0], 2, false, "Left hip", "icon_tools", 0.02f, -0.33f); Holster(p, SlotRef.OfBelt(1), inv.Belt[1], 2, true, "Right hip", "icon_tools", 0.31f, -0.33f);

            // ax, ay: the place on the figure, in halves of its height.
            void Holster(UiPainter q, in SlotRef slot, in ItemStack stack, int row, bool right, string name, string icon, float ax, float ay)
            {
                float side = right ? 1 : -1, x = cx + side * (Side / 2 - 0.0070f - SlotSize / 2), y = GridTop - 0.0070f - SlotSize / 2 - row * 0.0745f, tx = cx + ax * size / 2, ty = cy + ay * size / 2;
                uint c = q.Hovering(slot) ? UiTheme.Teal : UiTheme.Bone;
                q.Line(x - side * SlotSize / 2, y, tx, ty, 0.0034f, UiTheme.SlateDeep); q.Panel(tx, ty, 0.0100f, 0.0100f, UiTheme.SlateDeep, 0.0050f);
                q.Line(x - side * SlotSize / 2, y, tx, ty, 0.0013f, c); q.Panel(tx, ty, 0.0066f, 0.0066f, c, 0.0033f);
                q.Slot(slot, stack, x, y, SlotSize, icon);
                q.FitText(name, x, y - SlotSize / 2 - 0.0088f, UiTheme.Small, UiTheme.Bone, SlotSize + 0.012f, UiFont.Bold, UiAlign.Centre, 0, 0.0082f);
            }
        }

        static void Grid(UiPainter p, Inventory inv)
        {
            int open = Math.Min(inv.Pack.Length, Columns * Rows);
            for (int i = 0; i < open; i++)
                p.Slot(SlotRef.OfPack(i), inv.Pack[i], GridLeft + SlotSize / 2 + i % Columns * Pitch, GridTop - SlotSize / 2 - i / Columns * Pitch, SlotSize);
            for (int row = (open + Columns - 1) / Columns; row < Rows; row++) Flap(p, row, open);
        }

        // Pockets you do not have yet: a stitched-down flap that says what opens it.
        static void Flap(UiPainter p, int row, int open)
        {
            float w = Columns * Pitch - (Pitch - SlotSize), x = GridLeft + w / 2, y = GridTop - SlotSize / 2 - row * Pitch;
            uint thread = UiTheme.Alpha(UiTheme.FrameLight, 0.75f);
            p.Panel(x, y, w, SlotSize, UiTheme.SlateDeep, 0.0075f, 0.0009f, 0xFF34505F);
            p.Stitches(x - w / 2 + 0.010f, x + w / 2 - 0.010f, y + SlotSize / 2 - 0.0062f, thread);
            p.Stitches(x - w / 2 + 0.010f, x + w / 2 - 0.010f, y - SlotSize / 2 + 0.0062f, thread);
            bool satchelRow = row == 2;
            string text = satchelRow ? "8 more pockets with a Hide Satchel" : open >= 24 ? "8 more with a Leviathan Pack" : "16 more with a Leviathan Pack";
            float tw = p.Width(text, UiTheme.Small, UiFont.Bold) + 0.022f;
            p.Icon("icon_lock", x - tw / 2 + 0.007f, y, 0.0155f, UiTheme.Muted);
            p.Text(text, x - tw / 2 + 0.022f, y, UiTheme.Small, UiTheme.Muted, UiFont.Bold);
        }

        static ItemStack Shown(UiPainter p, Inventory inv) => p.Input.Carrying.IsEmpty ? Peek(inv, p.Input.HoverSlot) : p.Input.Carrying;

        static void Load(UiPainter p, Inventory inv)
        {
            p.Panel(Left + Side / 2, (StripTop + Bottom) / 2, Side, StripTop - Bottom, UiTheme.SlateDeep, 0.010f);
            var shown = Shown(p, inv); float now = inv.Weight, without = shown.IsEmpty ? now : Math.Max(0, now - InventoryOps.WeightOf(shown)); var vest = ItemTable.Get(inv.Worn[1].Id);
            FloatGauge.Draw(p, Left + 0.014f, StripTop - 0.0070f, Side - 0.028f, now, without, vest?.BreachBonus ?? 0);
        }

        internal static ItemStack Peek(Inventory inv, in SlotRef slot)
        {
            switch (slot.Area)
            {
                case SlotArea.Pack: return slot.Index < inv.Pack.Length ? inv.Pack[slot.Index] : ItemStack.Empty;
                case SlotArea.Belt: return slot.Index < inv.Belt.Length ? inv.Belt[slot.Index] : ItemStack.Empty;
                case SlotArea.Worn: return slot.Index < inv.Worn.Length ? inv.Worn[slot.Index] : ItemStack.Empty;
                case SlotArea.Hand: return slot.Index < 2 ? inv.Hands[slot.Index] : ItemStack.Empty;
                default: return ItemStack.Empty;
            }
        }

        // ---------------------------------------------------------------- the thing under your hand

        static void Thing(UiPainter p, Inventory inv)
        {
            const float w = -Left - GridLeft, x = GridLeft + 0.014f, iw = w - 0.028f, top = StripTop - 0.0070f, last = Bottom + 0.0165f;
            p.Panel(GridLeft + w / 2, (StripTop + Bottom) / 2, w, StripTop - Bottom, UiTheme.SlateDeep, 0.010f);
            var stack = Shown(p, inv); var d = ItemTable.Get(stack.Id); bool desk = p.Input.Desktop;
            if (stack.IsEmpty || d == null)
            {
                p.Text("Your pockets", x, top - 0.0085f, 0.0145f, UiTheme.Bone, UiFont.Title);
                Tip(p, x, top - 0.0370f, iw, "icon_hand", desk ? "Click a thing to take it, look away and click again to drop it." : "Grip a thing and pull it out. Let go away from here to drop it.");
                Tip(p, x, top - 0.0640f, iw, "icon_plus", desk ? "Hold the trigger key and only half of the stack comes along." : "Trigger splits the stack in your hand.");
                Tip(p, x, top - 0.0910f, iw, "icon_pack", "Let go against your chest to stow anything."); return;
            }
            string kg = UiPainter.Kilos(d.Weight * stack.Count), name = stack.Count > 1 ? d.Name + "  x" + UiPainter.Number(stack.Count) : d.Name;
            float y = top - 0.0085f, room = iw - p.Width(kg, UiTheme.Strong, UiFont.Bold) - 0.040f, cap = UiText.FitCap(p.Atlas, UiFont.Bold, 0.0165f, 0.012f, name, room), after = x + MathF.Min(room, p.Width(name, cap, UiFont.Bold)) + 0.020f;
            p.Text(name, x, y, cap, UiTheme.Bone, UiFont.Title, UiAlign.Left, room); p.Icon("icon_weight", after + 0.0060f, y, 0.0155f, UiTheme.Muted); p.Text(kg, after + 0.0175f, y, UiTheme.Strong, UiTheme.Muted, UiFont.Bold);
            y -= 0.0225f; p.FitText(d.Blurb, x, y, UiTheme.Body, UiTheme.Muted, iw, UiFont.Body, UiAlign.Left, 0, 0.0085f);
            y -= 0.0250f; bool facts = Facts(p, d, stack, x, y, iw); y -= facts ? 0.0265f : 0.0110f;
            string good = Purpose(d);
            if (good != null) { p.Text("Good for", x, y, UiTheme.Small, UiTheme.Teal, UiFont.Bold); float gx = x + p.Width("Good for", UiTheme.Small, UiFont.Bold) + 0.010f; p.FitText(good, gx, y, UiTheme.Body, UiTheme.Bone, x + iw - gx); }
            else Uses(p, d, x, y, iw, facts ? 0.0230f : 0.0330f, inv);
            string drop = !p.Input.Carrying.IsEmpty ? (desk ? "Click to stow it here. Look away and click to drop it." : "Let go here to stow it, anywhere else to drop it.") : desk ? "To drop it: click it, look away, click again." : "To drop it: grip it, pull it out, let go.";
            Tip(p, x, last, iw, "icon_hand", drop);
        }

        static void Tip(UiPainter p, float x, float y, float w, string icon, string text) { p.Icon(icon, x + 0.0075f, y, 0.0165f, UiTheme.Teal); p.FitText(text, x + 0.0220f, y, UiTheme.Body, UiTheme.Bone, w - 0.0220f); }

        // The numbers that matter for this kind of thing.
        static bool Facts(UiPainter p, ItemDef d, in ItemStack stack, float x, float y, float w)
        {
            float cx = x;
            void Fact(string text, uint color, string icon = null)
            {
                float need = p.Width(text, UiTheme.Small, UiFont.Bold) + 0.0145f + (icon == null ? 0 : 0.018f);
                if (cx + need > x + w + 0.002f) return;
                cx += p.Chip(cx, y, text, UiTheme.Mix(UiTheme.SlateDeep, color, 0.22f), UiTheme.Lighter(color, 0.35f), icon) + 0.006f;
            }
            if (d.MaxDurability > 0)
            {
                int left = Math.Max(1, (int)MathF.Round(d.MaxDurability * stack.Durability / 1000f));
                Fact(d.Id == ItemId.Torch ? UiPainter.Clock(left) + " of light" : UiPainter.Number(left) + " hits left", UiTheme.Wear(stack.Durability / 1000f), "icon_repair");
            }
            if (d.Food > 0) Fact("+" + UiPainter.Number((int)d.Food), UiTheme.Gold, "icon_hunger");
            if (d.Water > 0) Fact("+" + UiPainter.Number((int)d.Water), UiTheme.Water, "icon_thirst");
            if (d.Heal != 0) Fact((d.Heal > 0 ? "+" : "\u2212") + UiPainter.Number((int)Math.Abs(d.Heal)), d.Heal > 0 ? UiTheme.Teal : UiTheme.Coral, "icon_health");
            if (d.Use == UseKind.Regrow) Fact("Regrows limbs", UiTheme.Teal, "icon_hand");
            if (d.ExtraPackSlots > 0) Fact("+" + UiPainter.Number(d.ExtraPackSlots) + " pockets", UiTheme.Teal, "icon_pack");
            if (d.BiteArmor > 0) Fact("Bites hurt " + (int)(d.BiteArmor * 100 + 0.5f) + "% less", UiTheme.Teal, "icon_gear");
            if (d.BreachBonus > 0) Fact("Higher leap", UiTheme.Teal, "icon_plus");
            if (d.Category == ItemCategory.Weapon || (d.Tool & (ToolClass.Stab | ToolClass.Slash)) != 0)
            {
                if (d.MeleeDamage >= 8) Fact("Hit " + UiPainter.Number((int)d.MeleeDamage), UiTheme.Coral, "icon_weapons");
                if ((d.Tool & ToolClass.Throwable) != 0 && d.ThrowDamage >= 8) Fact("Throw " + UiPainter.Number((int)d.ThrowDamage), UiTheme.Coral);
            }
            if (d.FuelSeconds > 0) Fact("Burns " + ((int)d.FuelSeconds).ToString(CultureInfo.InvariantCulture) + " s", UiTheme.Gold, "icon_station_campfire");
            return cx > x;
        }

        /// <summary>What a tool or a piece of gear is for. Null for materials and food: those are explained by what is made of them.</summary>
        public static string Purpose(ItemDef d)
        {
            var t = d.Tool; bool Is(ToolClass c) => (t & c) != 0;
            if (Is(ToolClass.Build)) return "building. Look at your other palm for the plans.";
            if (Is(ToolClass.Explosive)) return "blowing things up. Light it, then let go of it.";
            if (Is(ToolClass.Bait)) return "luring them away: throw it into the sea.";
            if (Is(ToolClass.Paddle)) return "moving a raft: pull it through the water.";
            if (Is(ToolClass.Butcher)) return "cutting meat, bone and hide out of a carcass.";
            if (Is(ToolClass.Chop)) return "felling trees and splitting driftwood.";
            if (Is(ToolClass.Mine)) return "breaking stone, obsidian and scrap.";
            if (Is(ToolClass.Tethered)) return "throwing. The rope brings back what it hits.";
            if (Is(ToolClass.Throwable)) return "stabbing, or throwing point first.";
            if (Is(ToolClass.Light)) return "seeing at night. They see you too.";
            if (d.Use == UseKind.Wear) return d.WornSlot == 0 ? "wearing: drop it on Back." : "wearing: drop it on Body.";
            if (d.Use == UseKind.VoiceBoost) return "shouting across the island: hold it to your mouth.";
            return null;
        }

        static readonly HashSet<ItemId> building = Building();
        static HashSet<ItemId> Building() { var s = new HashSet<ItemId>(); foreach (var b in BuildWheel.All) foreach (var i in b.Cost) s.Add(i.Id); return s; }
        static bool Takes(RecipeDef r, ItemId id) { for (int i = 0; i < r.Inputs.Length; i++) if (r.Inputs[i].Id == id) return true; return false; }

        // Pictures and names of what it goes into, as many as fit. What you have not learned yet is only counted.
        static void Uses(UiPainter p, ItemDef d, float x, float y, float w, float size, Inventory inv)
        {
            const float cap = UiTheme.Small; var all = RecipeTable.All; int left = 0; bool builds = building.Contains(d.Id), any = false; for (int i = 0; i < all.Count; i++) if (Takes(all[i], d.Id)) left++;
            string lead = left > 0 || builds ? "Used in" : d.Use == UseKind.None ? "Keep it. Somebody will want to see it." : "Hold it to your mouth and pull the trigger."; float cx = x + p.Width(lead, cap, UiFont.Bold) + 0.012f, end = x + w;
            p.Text(lead, x, y, cap, UiTheme.Teal, UiFont.Bold);
            if (builds) { p.Icon("icon_build", cx + 0.0085f, y, 0.0170f, UiTheme.Bone); p.Text("Building", cx + 0.0205f, y, cap, UiTheme.Bone, UiFont.Bold); cx += 0.0325f + p.Width("Building", cap, UiFont.Bold); any = true; }
            for (int i = 0; i < all.Count; i++)
            {
                var r = all[i]; if (!Takes(r, d.Id) || !inv.KnownRecipes.Contains(r.Id)) continue;
                string name = ItemTable.Get(r.Output).Name; float need = size + 0.004f + p.Width(name, cap, UiFont.Bold); if (cx + need > end - (left > 1 ? 0.060f : 0)) break;
                p.Panel(cx + size / 2, y, size, size, UiTheme.SlotTop, 0.0045f, 0, 0, UiTheme.Slot); p.Model(r.Output, cx + size / 2, y, size * 0.92f); p.Text(name, cx + size + 0.004f, y, cap, UiTheme.Bone, UiFont.Bold); cx += need + 0.013f; left--; any = true;
            }
            if (left > 0) p.Text(any ? "+" + UiPainter.Number(left) + " more" : left == 1 ? "something you have yet to learn" : UiPainter.Number(left) + " things you have yet to learn", cx, y, cap, UiTheme.Muted, UiFont.Bold);
        }
    }
}
