using System;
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
            Need(p, right - 0.0765f, y, "icon_thirst", me.Thirst, UiTheme.Water);
            Need(p, right - 0.1505f, y, "icon_hunger", me.Hunger, UiTheme.Gold);
            Need(p, right - 0.2245f, y, "icon_health", me.Health, UiTheme.Coral);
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

        static void Need(UiPainter p, float centre, float y, string icon, float value, uint color)
        {
            bool low = value < 25; uint c = low ? UiTheme.Coral : color;
            p.Icon(icon, centre - 0.0215f, y, 0.0175f, c, 0, 0, 0, low ? UiState.Pulse : 0);
            p.Bar(centre + 0.0125f, y, 0.044f, 0.0085f, value / 100, c, UiTheme.SlateDeep, 0, low ? UiState.Pulse : 0);
        }
    }

    /// <summary>
    /// The open pack. Left, your body with everything you wear and carry on the outside; right, the pockets; below, what the thing
    /// under your hand is and what all of it does to you in the water. Fits the opening of the board_pack model.
    /// </summary>
    public sealed class PackBoard
    {
        public const float Width = 0.74f, Height = 0.46f, Left = -0.355f, Top = 0.215f, Bottom = -0.215f;
        public const float SlotSize = 0.052f, Pitch = 0.058f;
        public const int Columns = 8, Rows = 4;
        const float GridTop = 0.161f, GridLeft = -Left - Columns * Pitch + (Pitch - SlotSize), StripTop = -0.079f;

        public void Draw(UiPainter p, UiDrawList list, in UiInput input, Inventory inv, PlayerState me, int craftableNow)
        {
            p.Begin(list, Width, Height, input);
            p.Slate(Width, Height);
            PackHeader.Draw(p, false, craftableNow, me);
            Body(p, inv);
            Grid(p, inv);
            Strip(p, inv, me);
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

        // The body is seen from behind, so your left hip is on the left.
        static void Body(UiPainter p, Inventory inv)
        {
            const float w = 0.232f, h = Rows * Pitch - (Pitch - SlotSize); float cx = Left + w / 2, cy = GridTop - h / 2;
            p.Panel(cx, cy, w, h, UiTheme.SlateDeep, 0.010f, 0, 0, UiTheme.Alpha(UiTheme.SlateDeep, 0.65f));
            uint fur = UiTheme.Mix(UiTheme.Slot, UiTheme.SlotLit, 0.35f);
            p.Panel(cx - 0.0245f, 0.150f, 0.016f, 0.016f, fur, 0.008f); p.Panel(cx + 0.0245f, 0.150f, 0.016f, 0.016f, fur, 0.008f);   // ears
            p.Panel(cx, 0.140f, 0.044f, 0.038f, fur, 0.019f);                                                                        // head
            p.Panel(cx - 0.0575f, 0.054f, 0.031f, 0.128f, fur, 0.0155f); p.Panel(cx + 0.0575f, 0.054f, 0.031f, 0.128f, fur, 0.0155f); // arms
            p.Panel(cx, 0.050f, 0.102f, 0.144f, fur, 0.036f);                                                                        // barrel chest
            p.Panel(cx - 0.027f, -0.035f, 0.036f, 0.050f, fur, 0.015f); p.Panel(cx + 0.027f, -0.035f, 0.036f, 0.050f, fur, 0.015f);   // legs

            p.Slot(SlotRef.OfWorn(0), inv.Worn[0], cx - 0.083f, 0.1235f, SlotSize, "Back", "icon_gear");
            p.Slot(SlotRef.OfBelt(3), inv.Belt[3], cx + 0.083f, 0.1235f, SlotSize, "Sling", "icon_weapons");
            p.Slot(SlotRef.OfBelt(2), inv.Belt[2], cx, 0.0775f, SlotSize, "Chest", "icon_tools");
            p.Slot(SlotRef.OfWorn(1), inv.Worn[1], cx, 0.0195f, SlotSize, "Body", "icon_gear");
            p.Slot(SlotRef.OfBelt(0), inv.Belt[0], cx - 0.083f, -0.0265f, SlotSize, "Hip", "icon_tools");
            p.Slot(SlotRef.OfBelt(1), inv.Belt[1], cx + 0.083f, -0.0265f, SlotSize, "Hip", "icon_tools");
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
            uint thread = UiTheme.Alpha(UiTheme.FrameLight, 0.55f);
            p.Panel(x, y, w, SlotSize, 0xFF14232B, 0.0075f, 0.0009f, 0xFF22363F, 0xFF101D24);
            p.Stitches(x - w / 2 + 0.010f, x + w / 2 - 0.010f, y + SlotSize / 2 - 0.0062f, thread);
            p.Stitches(x - w / 2 + 0.010f, x + w / 2 - 0.010f, y - SlotSize / 2 + 0.0062f, thread);
            bool satchelRow = row == 2;
            string text = satchelRow ? "8 more pockets with a Hide Satchel" : open >= 24 ? "8 more with a Leviathan Pack" : "16 more with a Leviathan Pack";
            float tw = p.Width(text, UiTheme.Small, UiFont.Bold) + 0.022f;
            p.Icon("icon_lock", x - tw / 2 + 0.007f, y, 0.0155f, UiTheme.Faint);
            p.Text(text, x - tw / 2 + 0.022f, y, UiTheme.Small, UiTheme.Muted, UiFont.Bold);
        }

        void Strip(UiPainter p, Inventory inv, PlayerState me)
        {
            float h = StripTop - Bottom, split = 0.098f, cy = (StripTop + Bottom) / 2;
            p.Panel((Left + split) / 2, cy, split - Left, h, UiTheme.SlateDeep, 0.010f);
            p.Panel((split + 0.010f - Left) / 2, cy, -Left - split - 0.010f, h, UiTheme.SlateDeep, 0.010f);

            var shown = Peek(inv, p.Input.HoverSlot);
            if (!p.Input.Carrying.IsEmpty) shown = p.Input.Carrying;
            if (shown.IsEmpty) Tips(p, Left + 0.014f, StripTop - 0.016f, split - Left - 0.028f); else Describe(p, shown, Left + 0.014f, StripTop - 0.0145f, split - Left - 0.028f);

            // What is in your hand already pulls you down, so the interesting question is what keeping it costs: the gauge runs from
            // life without it to life with it. Over a pocket it is the other way round: what you would gain by throwing that out.
            float now = inv.Weight, after = now;
            if (!p.Input.Carrying.IsEmpty) now = Math.Max(0, now - InventoryOps.WeightOf(p.Input.Carrying));
            else after = Math.Max(0, now - InventoryOps.WeightOf(Peek(inv, p.Input.HoverSlot)));
            var vest = ItemTable.Get(inv.Worn[1].Id);
            FloatGauge.Draw(p, split + 0.022f, StripTop - 0.013f, -Left - split - 0.034f, now, after, vest?.BreachBonus ?? 0);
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

        static void Tips(UiPainter p, float x, float top, float w)
        {
            p.Text("Your pockets", x, top - 0.004f, 0.0135f, UiTheme.Bone, UiFont.Title);
            float y = top - 0.036f;
            Tip(p, x, y, w, "Grip a thing to pull it out."); Tip(p, x, y - 0.0265f, w, "Trigger splits the stack in your hand."); Tip(p, x, y - 0.053f, w, "Let go against your chest to stow anything.");
        }

        static void Tip(UiPainter p, float x, float y, float w, string text)
        {
            p.Panel(x + 0.0035f, y, 0.007f, 0.007f, UiTheme.Teal, 0.0035f);
            p.FitText(text, x + 0.0165f, y, UiTheme.Body, UiTheme.Muted, w - 0.017f);
        }

        /// <summary>Name, joke, and the numbers that matter for this kind of thing.</summary>
        internal static void Describe(UiPainter p, in ItemStack stack, float x, float top, float w)
        {
            var d = ItemTable.Get(stack.Id);
            if (d == null) return;
            float y = top - 0.0075f;
            string kg = UiPainter.Kilos(d.Weight * stack.Count); float kgW = p.Width(kg, UiTheme.Strong, UiFont.Bold);
            p.Text(kg, x + w, y, UiTheme.Strong, UiTheme.Muted, UiFont.Bold, UiAlign.Right);
            p.Icon("icon_weight", x + w - kgW - 0.0125f, y, 0.0155f, UiTheme.Muted);
            float nameRoom = w - kgW - 0.032f;
            string name = stack.Count > 1 ? d.Name + "  x" + UiPainter.Number(stack.Count) : d.Name;
            p.FitText(name, x, y, UiTheme.Heading, UiTheme.Bone, nameRoom, UiFont.Title, UiAlign.Left, 0, 0.012f);
            y -= 0.0165f;
            p.Paragraph(d.Blurb, x, y, w, UiTheme.Body, UiTheme.Muted, 2);
            y -= UiText.BlockHeight(UiTheme.Body, 2) + 0.0205f;

            float cx = x;
            void Fact(string text, uint color, string icon = null)
            {
                float need = p.Width(text, UiTheme.Small, UiFont.Bold) + 0.0145f + (icon == null ? 0 : 0.018f);
                if (cx + need > x + w + 0.002f) return;
                cx += p.Chip(cx, y, text, UiTheme.Mix(UiTheme.SlateDeep, color, 0.22f), UiTheme.Lighter(color, 0.25f), icon) + 0.006f;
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
            if ((d.Tool & ToolClass.Bait) != 0) Fact("Bait", UiTheme.Coral, "icon_danger");
            if (d.FuelSeconds > 0) Fact("Burns " + ((int)d.FuelSeconds).ToString(CultureInfo.InvariantCulture) + " s", UiTheme.Gold, "icon_station_campfire");
        }
    }
}
