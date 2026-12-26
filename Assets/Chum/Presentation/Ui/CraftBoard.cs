using System;
using System.Collections.Generic;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// The other page of the pack. Pick a kind of thing on the left, a recipe in the middle, and the right-hand side says exactly
    /// what it takes, what is short and where to go. All recipes of a kind fit on one page, so there is nothing to scroll.
    /// </summary>
    public sealed class CraftBoard
    {
        const int FirstCategory = 10, FirstCard = 100, MakeOne = 20, MakeFive = 21, FirstCancel = 30;
        const float Left = PackBoard.Left, Bottom = PackBoard.Bottom, PageTop = 0.161f, StripTop = -0.079f;
        const float CardsLeft = -0.226f, CardW = 0.1035f, CardH = 0.0712f, CardGap = 0.0062f, PaneLeft = 0.108f;
        const int Columns = 3;

        static readonly RecipeCategory[] categories = { RecipeCategory.Tools, RecipeCategory.Weapons, RecipeCategory.Survival, RecipeCategory.Materials, RecipeCategory.Gear };

        public RecipeCategory Category = RecipeCategory.Tools;
        public ushort Selected;
        readonly List<RecipeDef> shown = new List<RecipeDef>();
        readonly CraftLedger ledger;
        ushort justMade; float justMadeAt = -10;

        public CraftBoard(CraftLedger ledger) { this.ledger = ledger; }

        /// <summary>Jump to a recipe, for example from the "you learned" card.</summary>
        public void Show(RecipeDef r) { if (r == null) return; Category = r.Category; Selected = r.Id; }

        /// <summary>Makes the card of something that just came out of the queue light up.</summary>
        public void Celebrate(ushort recipe, float time) { justMade = recipe; justMadeAt = time; }

        public void Draw(UiPainter p, UiDrawList list, in UiInput input, Inventory inv, PlayerState me)
        {
            p.Begin(list, PackBoard.Width, PackBoard.Height, input);
            p.Slate(PackBoard.Width, PackBoard.Height);
            PackHeader.Draw(p, true, 0, me);
            Sort();
            Categories(p); Cards(p); Queue(p, inv); Detail(p, inv);
        }

        // Ready first, then what only lacks a station, then what is short, then the unknown; cheap before fancy within each.
        void Sort()
        {
            shown.Clear();
            var all = RecipeTable.All;
            for (int i = 0; i < all.Count; i++)
            {
                var r = all[i];
                if (r.Category != Category) continue;
                int at = shown.Count; long k = SortKey(r);
                while (at > 0 && SortKey(shown[at - 1]) > k) at--;
                shown.Insert(at, r);
            }
            bool present = false;
            for (int i = 0; i < shown.Count; i++) present |= shown[i].Id == Selected;
            if (!present && shown.Count > 0) Selected = shown[0].Id;
        }

        long SortKey(RecipeDef r) => (long)(3 - (int)ledger.Status(r)) << 32 | (long)r.Tier << 24 | r.Id;

        void Categories(UiPainter p)
        {
            const float w = 0.119f, h = 0.0402f, step = 0.04645f;
            for (int i = 0; i < categories.Length; i++)
            {
                var c = categories[i]; float x = Left + w / 2, y = PageTop - h / 2 - i * step; int ready = ledger.ReadyIn(c); bool here = c == Category;
                if (here)
                {
                    p.Panel(x + 0.003f, y, w + 0.006f, h, UiTheme.SlotLit, 0.008f, 0, 0, UiTheme.Slot);
                    p.Panel(Left + 0.0025f, y, 0.0036f, h - 0.014f, UiTheme.Teal, 0.0018f);
                }
                else p.Key(FirstCategory + i, x, y, w, h, null, UiTheme.Slot);
                float ty = here ? y : y + 0.00225f, d = here ? 0 : 0.0015f;
                p.Icon(UiTheme.IconOf(c), x - w / 2 + 0.0215f, ty, 0.0215f, here ? UiTheme.Teal : UiTheme.Bone, d);
                p.FitText(NameOf(c), x - w / 2 + 0.0375f, ty, 0.0096f, UiTheme.Bone, w - 0.0425f - (ready > 0 ? 0.0215f : 0), UiFont.Bold, UiAlign.Left, d);
                if (ready > 0) PackHeader.Badge(p, x + w / 2 - 0.0125f, ty, ready);
            }
        }

        static string NameOf(RecipeCategory c) => c == RecipeCategory.Tools ? "Tools" : c == RecipeCategory.Weapons ? "Weapons" : c == RecipeCategory.Survival ? "Survival" : c == RecipeCategory.Materials ? "Parts" : "Gear";

        void Cards(UiPainter p)
        {
            for (int i = 0; i < Columns * 3; i++)
            {
                float x = CardsLeft + CardW / 2 + i % Columns * (CardW + CardGap), y = PageTop - CardH / 2 - i / Columns * (CardH + CardGap);
                if (i < shown.Count) Card(p, shown[i], x, y);
                else p.Panel(x, y, CardW, CardH, UiTheme.Alpha(UiTheme.SlateDeep, 0.55f), 0.008f);
            }
        }

        void Card(UiPainter p, RecipeDef r, float x, float y)
        {
            var status = ledger.Status(r); int action = FirstCard + r.Id;
            bool here = r.Id == Selected, hover = p.Hovering(action), press = p.Pressing(action), locked = status == RecipeStatus.Locked, ready = status == RecipeStatus.Ready;
            uint face = locked ? UiTheme.SlateDeep : ready ? UiTheme.Mix(UiTheme.Slot, UiTheme.TealDark, 0.5f) : UiTheme.SlotTop;
            if (hover) face = UiTheme.Lighter(face, 0.08f);
            uint rim = here ? UiTheme.Gold : ready ? UiTheme.Teal : hover ? UiTheme.Muted : locked ? 0xFF1B2D37 : UiTheme.SlotRim;
            float since = p.Input.Time - justMadeAt, flash = r.Id == justMade && since < 1.2f ? 1 - since / 1.2f : 0;
            float drop = press ? -0.0015f : 0;
            p.Panel(x, y + drop, CardW, CardH, UiTheme.Lighter(face, flash * 0.5f), 0.008f, here ? 0.0024f : 0.0012f, rim, UiTheme.Darker(face, 0.18f), here ? 0.45f : flash > 0 ? flash : 0);
            var def = ItemTable.Get(r.Output);
            const float modelY = 0.0125f, nameY = -0.0195f;
            if (locked)
            {
                p.Model(r.Output, x, y + modelY + drop, 0.038f, 0.006f, 0, UiState.Disabled);
                p.Text("?", x, y + modelY + drop, 0.0165f, UiTheme.Alpha(UiTheme.Muted, 0.9f), UiFont.Title, UiAlign.Centre, 0, 0.022f, 0.8f, UiTheme.SlateDeep);
                p.Text("Unknown", x, y + nameY + drop, UiTheme.Small, UiTheme.Faint, UiFont.Bold, UiAlign.Centre);
            }
            else
            {
                p.Model(r.Output, x, y + modelY + drop, 0.0405f, 0.010f, hover || here ? p.Input.Time * 0.9f : 0);
                Name(p, def.Name, x, y + nameY + drop, CardW - 0.010f, ready || status == RecipeStatus.NeedsStation ? UiTheme.Bone : UiTheme.Muted);
                if (r.OutputCount > 1) p.Text("x" + UiPainter.Number(r.OutputCount), x - CardW / 2 + 0.0065f, y + CardH / 2 - 0.0115f + drop, UiTheme.Small, UiTheme.Muted, UiFont.Bold, UiAlign.Left);
                float cx = x + CardW / 2 - 0.0125f, cy = y + CardH / 2 - 0.0125f + drop;
                if (r.Station != Station.None) p.Icon(UiTheme.IconOf(r.Station), cx, cy, 0.0175f, ledger.At(r.Station).Ready ? UiTheme.Teal : status == RecipeStatus.NeedsStation ? UiTheme.Gold : UiTheme.Faint);
                else if (ready) p.Icon("icon_check", cx, cy, 0.014f, UiTheme.Teal);
            }
            p.Target(action, x, y, CardW, CardH);
        }

        static void Name(UiPainter p, string name, float x, float y, float w, uint color)
        {
            const float cap = UiTheme.Small;
            if (p.Width(name, cap, UiFont.Bold) <= w) p.Text(name, x, y, cap, color, UiFont.Bold, UiAlign.Centre);
            else p.Paragraph(name, x - w / 2, y + UiText.BlockHeight(cap, 2) / 2, w, cap, color, 2, UiFont.Bold, UiAlign.Centre);
        }

        // ---------------------------------------------------------------- queue

        void Queue(UiPainter p, Inventory inv)
        {
            const float right = PaneLeft - 0.010f; float h = StripTop - Bottom, w = right - Left;
            p.Panel(Left + w / 2, StripTop - h / 2, w, h, UiTheme.SlateDeep, 0.010f);
            const float r = 0.0275f, step = 0.0665f; float y = StripTop - 0.0385f;
            for (int i = 0; i < Tuning.CraftQueueMax; i++)
            {
                float x = Left + 0.0425f + i * step;
                if (i >= inv.Queue.Count) { p.Ring(x, y, r, 0.0024f, 0, UiTheme.Teal, UiTheme.Slot); continue; }
                var job = inv.Queue[i]; var recipe = RecipeTable.Get(job.RecipeId);
                if (recipe == null) continue;
                int action = FirstCancel + i; bool hover = p.Hovering(action);
                p.Panel(x, y, r * 2 - 0.006f, r * 2 - 0.006f, UiTheme.Slot, r);
                p.Ring(x, y, r, 0.0052f, job.Progress01, hover ? UiTheme.Coral : UiTheme.Teal, UiTheme.SlotTop);
                p.Model(recipe.Output, x, y, 0.034f, 0.010f);
                if (hover) p.Icon("icon_close", x, y, 0.022f, UiTheme.Coral, 0.027f, 0.9f, UiTheme.SlateDeep);
                else if (job.Remaining > 1)
                {
                    p.Panel(x + 0.0185f, y - 0.0185f, 0.0195f, 0.0168f, UiTheme.Alpha(UiTheme.SlateDeep, 0.92f), 0.0055f, 0, 0, 0, 0, 0.027f);
                    p.Text("x" + UiPainter.Number(job.Remaining), x + 0.0185f, y - 0.0185f, UiTheme.Small, UiTheme.Bone, UiFont.Bold, UiAlign.Centre, 0, 0.027f);
                }
                p.Target(action, x, y, r * 2, r * 2);
            }
            float ty = Bottom + 0.0385f, tx = Left + 0.015f, tw = w - 0.030f;
            var s = Current;
            if (inv.Queue.Count > 0)
            {
                var job = inv.Queue[0]; var recipe = RecipeTable.Get(job.RecipeId);
                float left = recipe == null ? 0 : recipe.Seconds * (1 - job.Progress01);
                p.FitText(recipe == null ? "" : "Making " + ItemTable.Get(recipe.Output).Name, tx, ty, UiTheme.Strong, UiTheme.Bone, tw - 0.06f, UiFont.Bold);
                p.Text(UiPainter.Clock(left + 0.99f), tx + tw, ty, UiTheme.Strong, UiTheme.Teal, UiFont.Bold, UiAlign.Right);
                p.Text("Poke a ring to stop it and get everything back.", tx, ty - 0.021f, UiTheme.Small, UiTheme.Faint);
            }
            else if (s != null && s.SmashA != ItemId.None && ledger.Status(s) != RecipeStatus.Locked)
            {
                p.Icon("icon_hand", tx + 0.010f, ty - 0.0085f, 0.0225f, UiTheme.Gold);
                p.Text("No time? Smash it.", tx + 0.029f, ty, UiTheme.Strong, UiTheme.Gold, UiFont.Title);
                p.FitText("Clap " + ItemTable.Get(s.SmashA).Name + " and " + (s.SmashB == s.SmashA ? "more " : "") + ItemTable.Get(s.SmashB).Name + " together, hard.", tx + 0.029f, ty - 0.021f, UiTheme.Body, UiTheme.Muted, tw - 0.029f);
            }
            else
            {
                p.Text("Nothing cooking.", tx, ty, UiTheme.Strong, UiTheme.Muted, UiFont.Title);
                p.Text("Six things can wait in line here.", tx, ty - 0.021f, UiTheme.Small, UiTheme.Faint);
            }
        }

        // ---------------------------------------------------------------- detail

        RecipeDef Current { get { for (int i = 0; i < shown.Count; i++) if (shown[i].Id == Selected) return shown[i]; return null; } }

        void Detail(UiPainter p, Inventory inv)
        {
            const float top = PageTop; float right = -Left, w = right - PaneLeft, h = top - Bottom, cx = PaneLeft + w / 2;
            p.Panel(cx, top - h / 2, w, h, UiTheme.SlateDeep, 0.010f);
            var r = Current;
            if (r == null) return;
            var def = ItemTable.Get(r.Output); var check = ledger.Check(r); var status = ledger.Status(r);
            float x = PaneLeft + 0.013f, iw = w - 0.026f, y = top - 0.013f;
            const float box = 0.082f;
            uint tier = UiTheme.Tier(r.Tier);
            p.Panel(x + box / 2, y - box / 2, box, box, UiTheme.Mix(UiTheme.SlotTop, tier, 0.10f), 0.009f, 0.0014f, UiTheme.Mix(UiTheme.SlotRim, tier, 0.45f), UiTheme.Mix(UiTheme.Slot, tier, 0.22f));
            float tx = x + box + 0.011f, tw = iw - box - 0.011f;

            if (status == RecipeStatus.Locked)
            {
                p.Model(r.Output, x + box / 2, y - box / 2, box * 0.78f, 0.014f, p.Input.Time * 0.5f, UiState.Disabled);
                p.Text("?", x + box / 2, y - box / 2, 0.030f, UiTheme.Muted, UiFont.Title, UiAlign.Centre, 0, 0.045f, 0.8f, UiTheme.SlateDeep);
                p.Paragraph("Not yet", tx, y - 0.006f, tw, 0.0145f, UiTheme.Bone, 2, UiFont.Title);
                p.Paragraph(ledger.KnownIn(r.Category) + " of " + ledger.TotalIn(r.Category) + " known", tx, y - 0.034f, tw, UiTheme.Small, UiTheme.Faint, 2, UiFont.Bold);
                float ly = y - box - 0.016f;
                p.Paragraph("Your hands will know what to do the day they first hold this:", x, ly, iw, UiTheme.Body, UiTheme.Muted, 3);
                ly -= 0.071f;
                var teacher = ItemTable.Get(r.UnlockedBy);
                p.Panel(cx, ly - 0.012f, iw, 0.052f, UiTheme.SlotTop, 0.008f, 0.0009f, UiTheme.SlotRim, UiTheme.Slot);
                p.Model(r.UnlockedBy, x + 0.028f, ly - 0.012f, 0.038f);
                p.FitText(teacher.Name, x + 0.056f, ly - 0.012f, UiTheme.Strong, UiTheme.Gold, iw - 0.062f, UiFont.Title);
                return;
            }

            p.Model(r.Output, x + box / 2, y - box / 2, box * 0.86f, 0.018f, p.Input.Time * 0.5f);
            float nh = p.Paragraph(def.Name, tx, y - 0.004f, tw, 0.0138f, UiTheme.Bone, 3, UiFont.Title);
            float ny = y - 0.004f - nh - 0.0155f;
            if (r.OutputCount > 1) p.Text("Makes " + UiPainter.Number(r.OutputCount), tx, ny, UiTheme.Small, UiTheme.Muted, UiFont.Bold);
            else p.Text(SecondsText(r.Seconds), tx, ny, UiTheme.Small, UiTheme.Muted, UiFont.Bold);

            y -= box + 0.0125f;
            p.Paragraph(def.Blurb, x, y, iw, UiTheme.Small, UiTheme.Muted, 2);
            y -= UiText.BlockHeight(UiTheme.Small, 2) + 0.0125f;

            for (int i = 0; i < check.LineCount; i++) { Need(p, check.Lines[i], x, y - 0.0125f, iw); y -= 0.0272f; }
            StationLine(p, r, x, Bottom + 0.0755f, iw);

            bool ready = status == RecipeStatus.Ready && inv.Queue.Count < Tuning.CraftQueueMax;
            const float kh = 0.0465f; float ky = Bottom + 0.010f + kh / 2, five = 0.066f, one = iw - five - 0.008f;
            string label = r.Station == Station.Campfire && r.Output != ItemId.BlastGel ? "Cook" : "Craft";
            if (inv.Queue.Count >= Tuning.CraftQueueMax) label = "Queue full";
            p.Key(MakeOne, x + one / 2, ky, one, kh, label, UiTheme.Teal, null, ready, false, 0.0155f, UiFont.Title);
            int can = Math.Min(5, check.CanMake);
            p.Key(MakeFive, x + iw - five / 2, ky, five, kh, "x" + UiPainter.Number(Math.Max(2, can)), UiTheme.TealDark, null, ready && can > 1, false, 0.0145f, UiFont.Title);
        }

        static string SecondsText(float s) => s >= 10 || s == (int)s ? (int)s + " seconds" : s.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " seconds";

        static void Need(UiPainter p, in IngredientLine line, float x, float y, float w)
        {
            uint c = line.Enough ? UiTheme.Teal : UiTheme.Coral; var def = ItemTable.Get(line.Id);
            p.Panel(x + w / 2, y, w, 0.0248f, UiTheme.Mix(UiTheme.SlotTop, c, 0.10f), 0.006f);
            p.Model(line.Id, x + 0.0145f, y, 0.0215f, 0.006f);
            string count = UiPainter.Number(Math.Min(line.Have, 999)) + "/" + UiPainter.Number(line.Need); float cw = p.Width(count, 0.0102f, UiFont.Bold);
            p.Icon(line.Enough ? "icon_check" : "icon_close", x + w - 0.0125f, y, 0.0125f, c);
            p.Text(count, x + w - 0.0235f, y, 0.0102f, c, UiFont.Bold, UiAlign.Right);
            p.FitText(def.Name, x + 0.0305f, y, 0.0098f, line.Enough ? UiTheme.Bone : UiTheme.Lighter(UiTheme.Coral, 0.55f), w - 0.0305f - 0.030f - cw);
        }

        void StationLine(UiPainter p, RecipeDef r, float x, float y, float w)
        {
            var s = ledger.At(r.Station); string icon = UiTheme.IconOf(r.Station), text; uint c;
            if (r.Station == Station.None) { text = "Made in your hands"; c = UiTheme.Teal; }
            else if (s.Ready) { text = "At the " + UiTheme.NameOf(r.Station); c = UiTheme.Teal; }
            else if (s.InReach) { text = "Light the " + UiTheme.NameOf(r.Station); c = UiTheme.Gold; }
            else if (s.Id != 0) { text = UiTheme.NameOf(r.Station) + ", " + Where(s); c = UiTheme.Gold; }
            else { text = "Build a " + UiTheme.NameOf(r.Station); c = UiTheme.Coral; }
            p.Panel(x + w / 2, y, w, 0.0268f, UiTheme.Mix(UiTheme.SlateDeep, c, 0.16f), 0.0134f, 0.001f, UiTheme.Mix(UiTheme.SlateDeep, c, 0.5f));
            p.Icon(icon, x + 0.0155f, y, 0.0185f, c);
            p.FitText(text, x + 0.0300f, y, 0.0096f, c, w - 0.040f, UiFont.Bold);
        }

        static string Where(in StationView s)
        {
            float d = s.Bearing * 180 / MathF.PI, a = Math.Abs(d);
            string side = a < 35 ? "ahead" : a > 145 ? "behind you" : d > 0 ? "to your right" : "to your left";
            return UiPainter.Number((int)MathF.Ceiling(s.Distance)) + " m " + side;
        }

        public BoardResult Poke(int action, Inventory inv)
        {
            if (action == PackHeader.ToPack) return BoardResult.Go(BoardNav.Pack);
            if (action == PackHeader.Shut) return BoardResult.Go(BoardNav.Close);
            if (action >= FirstCategory && action < FirstCategory + categories.Length) { Category = categories[action - FirstCategory]; Selected = 0; return default; }
            if (action >= FirstCancel && action < FirstCancel + Tuning.CraftQueueMax) return action - FirstCancel < inv.Queue.Count ? BoardResult.Do(ClientCommand.CancelCraft(action - FirstCancel)) : default;
            if (action > FirstCard) { Selected = (ushort)(action - FirstCard); return default; }
            if (action != MakeOne && action != MakeFive) return default;

            var r = RecipeTable.Get(Selected);
            if (r == null) return default;
            var status = ledger.Status(r);
            if (status == RecipeStatus.Missing) return BoardResult.No("You are short of something.");
            if (status == RecipeStatus.NeedsStation) return BoardResult.No("That needs a " + UiTheme.NameOf(r.Station) + ".");
            if (status == RecipeStatus.Locked) return BoardResult.No("You do not know how yet.");
            if (inv.Queue.Count >= Tuning.CraftQueueMax) return BoardResult.No("Six things are waiting already.");
            return BoardResult.Do(ClientCommand.Craft(r.Id, action == MakeOne ? 1 : Math.Min(5, ledger.Check(r).CanMake)));
        }
    }
}
