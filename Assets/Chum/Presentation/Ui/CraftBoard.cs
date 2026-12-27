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
                p.Icon(UiTheme.IconOf(c), x - w / 2 + 0.0185f, ty, 0.0205f, here ? UiTheme.Teal : UiTheme.Bone, d);
                p.FitText(NameOf(c), x - w / 2 + 0.0310f, ty, 0.0096f, UiTheme.Bone, w - 0.0325f - (ready > 0 ? 0.0215f : 0), UiFont.Bold, UiAlign.Left, d, 0.0084f);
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

        const float PictureY = 0.0130f, NameY = -0.0210f; // two lines are kept free for every name, so that all pictures stand in line

        // Two looks and no more: bright when everything it takes is there, dark when something is short. Where it is made is the corner's business.
        void Card(UiPainter p, RecipeDef r, float x, float y)
        {
            var status = ledger.Status(r); int action = FirstCard + r.Id;
            bool here = r.Id == Selected, hover = p.Hovering(action), have = status == RecipeStatus.Ready || status == RecipeStatus.NeedsStation;
            uint face = have ? UiTheme.Mix(UiTheme.Slot, UiTheme.TealDark, 0.55f) : UiTheme.SlateDeep, ink = have ? UiTheme.Bone : UiTheme.Muted;
            if (hover) face = UiTheme.Lighter(face, 0.08f);
            uint rim = here ? UiTheme.Gold : have ? UiTheme.Teal : hover ? UiTheme.Muted : UiTheme.Edge;
            float since = p.Input.Time - justMadeAt, flash = r.Id == justMade && since < 1.2f ? 1 - since / 1.2f : 0;
            float cy = p.Pressing(action) ? y - 0.0015f : y;
            p.Panel(x, cy, CardW, CardH, UiTheme.Lighter(face, flash * 0.5f), 0.008f, here ? 0.0026f : 0.0012f, rim, UiTheme.Darker(face, 0.22f), here ? 0.45f : flash > 0 ? flash : 0);
            if (status == RecipeStatus.Locked)
            {
                p.Text("?", x, cy + PictureY, 0.0220f, UiTheme.Muted, UiFont.Title, UiAlign.Centre);
                p.Text("Unknown", x, cy + NameY, UiTheme.Small, UiTheme.Muted, UiFont.Bold, UiAlign.Centre);
            }
            else
            {
                p.Model(r.Output, x - 0.0055f, cy + PictureY, 0.0400f, 0.001f, hover || here ? UiPainter.Sway(p.Input.Time) : 0);
                Name(p, ItemTable.Get(r.Output).Name, x, cy + NameY, CardW - 0.008f, ink);
                if (r.OutputCount > 1) p.Text("x" + UiPainter.Number(r.OutputCount), x - CardW / 2 + 0.0065f, cy + CardH / 2 - 0.0120f, UiTheme.Small, ink, UiFont.Bold, UiAlign.Left, 0, UiPainter.Print);
                // Where, and whether that is in reach: always this corner, always a sign over a tick or a cross.
                float sx = x + CardW / 2 - 0.0142f, sy = cy + CardH / 2 - 0.0218f;
                p.Panel(sx, sy, 0.0208f, 0.0368f, UiTheme.SlateDeep, 0.006f); p.Icon(UiTheme.IconOf(r.Station), sx, sy + 0.0078f, 0.0160f, UiTheme.Bone); p.Mark(ledger.At(r.Station).Ready, sx, sy - 0.0096f, 0.0120f);
            }
            p.Target(action, x, y, CardW, CardH);
        }

        static void Name(UiPainter p, string name, float x, float y, float w, uint color)
        {
            // Long names a little smaller, so that they keep clear of the frame.
            float cap = p.Width(name, UiTheme.Small, UiFont.Bold) > w * 0.88f && p.Width(name, UiTheme.Small, UiFont.Bold) <= w ? UiTheme.Small * 0.9f : UiTheme.Small;
            if (p.Width(name, cap, UiFont.Bold) <= w) p.Text(name, x, y, cap, color, UiFont.Bold, UiAlign.Centre);
            else p.Paragraph(name, x - w / 2, y + UiText.BlockHeight(cap, 2) / 2, w, cap, color, 2, UiFont.Bold, UiAlign.Centre);
        }

        // ---------------------------------------------------------------- queue

        // What is being made comes first, the line of rings under it; the lower left corner stays free for a resting hand.
        void Queue(UiPainter p, Inventory inv)
        {
            const float right = PaneLeft - 0.010f; float h = StripTop - Bottom, w = right - Left, tx = Left + 0.015f, tw = w - 0.030f, y = StripTop - 0.0170f;
            p.Panel(Left + w / 2, StripTop - h / 2, w, h, UiTheme.SlateDeep, 0.010f);
            var s = Current; string help;
            if (inv.Queue.Count > 0)
            {
                var job = inv.Queue[0]; var recipe = RecipeTable.Get(job.RecipeId); float left = recipe == null ? 0 : recipe.Seconds * (1 - job.Progress01);
                p.FitText(recipe == null ? "" : "Making " + ItemTable.Get(recipe.Output).Name, tx, y, 0.0130f, UiTheme.Bone, tw - 0.06f, UiFont.Bold);
                p.Text(UiPainter.Clock(left + 0.99f), tx + tw, y, 0.0130f, UiTheme.Teal, UiFont.Bold, UiAlign.Right);
                help = "Poke a ring to stop it and get everything back.";
            }
            else if (s != null && s.SmashA != ItemId.None && ledger.Status(s) != RecipeStatus.Locked)
            {
                p.Icon("icon_hand", tx + 0.0095f, y, 0.0215f, UiTheme.Gold); p.Text("No time? Smash it.", tx + 0.0265f, y, 0.0130f, UiTheme.Gold, UiFont.Title);
                help = "Clap " + ItemTable.Get(s.SmashA).Name + " and " + (s.SmashB == s.SmashA ? "more " : "") + ItemTable.Get(s.SmashB).Name + " together, hard.";
            }
            else { p.Text("Nothing in the making.", tx, y, 0.0130f, UiTheme.Muted, UiFont.Title); help = "Six things can wait in line here."; }

            const float r = 0.0250f; float first = tx + r, step = (tw - r * 2) / (Tuning.CraftQueueMax - 1); y = StripTop - 0.0555f;
            for (int i = 0; i < Tuning.CraftQueueMax; i++)
            {
                float x = first + i * step;
                if (i >= inv.Queue.Count) { p.Ring(x, y, r, 0.0022f, 0, UiTheme.Teal, UiTheme.Edge); continue; }
                var job = inv.Queue[i]; var recipe = RecipeTable.Get(job.RecipeId); if (recipe == null) continue;
                int action = FirstCancel + i; bool hover = p.Hovering(action);
                p.Panel(x, y, r * 2 - 0.006f, r * 2 - 0.006f, UiTheme.Slot, r); p.Ring(x, y, r, 0.0052f, job.Progress01, hover ? UiTheme.Coral : UiTheme.Teal, UiTheme.Edge);
                p.Model(recipe.Output, x, y, 0.0320f);
                if (hover) p.Icon("icon_close", x, y, 0.022f, UiTheme.Coral, UiPainter.Print, 0.9f, UiTheme.SlateDeep);
                if (job.Remaining > 1) p.Text("x" + UiPainter.Number(job.Remaining), x, y - r - 0.0098f, 0.0100f, UiTheme.Bone, UiFont.Bold, UiAlign.Centre);
                p.Target(action, x, y, r * 2, r * 2);
            }
            p.FitText(help, tx, Bottom + 0.0155f, UiTheme.Small, UiTheme.Muted, tw);
        }

        // ---------------------------------------------------------------- detail

        RecipeDef Current { get { for (int i = 0; i < shown.Count; i++) if (shown[i].Id == Selected) return shown[i]; return null; } }

        void Detail(UiPainter p, Inventory inv)
        {
            const float top = PageTop; float right = -Left, w = right - PaneLeft, h = top - Bottom, cx = PaneLeft + w / 2;
            p.Panel(cx, top - h / 2, w, h, UiTheme.SlateDeep, 0.010f);
            var r = Current;
            if (r == null) return;
            var def = ItemTable.Get(r.Output); var check = ledger.Check(r); var status = ledger.Status(r); uint tier = UiTheme.Tier(r.Tier);
            const float box = 0.080f; float x = PaneLeft + 0.013f, iw = w - 0.026f, y = top - 0.012f, bx = x + box / 2, by = y - box / 2, tx = x + box + 0.011f, tw = iw - box - 0.011f;
            p.Panel(bx, by, box, box, UiTheme.Mix(UiTheme.SlotTop, tier, 0.10f), 0.009f, 0.0014f, UiTheme.Mix(UiTheme.SlotRim, tier, 0.45f), UiTheme.Mix(UiTheme.Slot, tier, 0.12f));

            if (status == RecipeStatus.Locked)
            {
                p.Text("?", bx, by, 0.036f, UiTheme.Bone, UiFont.Title, UiAlign.Centre);
                p.Paragraph("Not yet", tx, y - 0.006f, tw, 0.0145f, UiTheme.Bone, 2, UiFont.Title);
                p.Paragraph(ledger.KnownIn(r.Category) + " of " + ledger.TotalIn(r.Category) + " known", tx, y - 0.034f, tw, UiTheme.Small, UiTheme.Muted, 2, UiFont.Bold);
                float ly = y - box - 0.016f;
                p.Paragraph("Your hands will know what to do the day they first hold this:", x, ly, iw, UiTheme.Body, UiTheme.Muted, 3);
                ly -= 0.083f; var teacher = ItemTable.Get(r.UnlockedBy);
                p.Panel(cx, ly, iw, 0.052f, UiTheme.SlotTop, 0.008f, 0.0010f, UiTheme.SlotRim, UiTheme.Slot); p.Model(r.UnlockedBy, x + 0.030f, ly, 0.040f);
                p.FitText(teacher.Name, x + 0.058f, ly, UiTheme.Strong, UiTheme.Gold, iw - 0.064f, UiFont.Title);
                return;
            }

            p.Model(r.Output, bx, by, box * 0.84f, 0.001f, UiPainter.Sway(p.Input.Time));
            float nh = p.Paragraph(def.Name, tx, y - 0.005f, tw, 0.0138f, UiTheme.Bone, 3, UiFont.Title);
            p.FitText((r.OutputCount > 1 ? "Makes " + UiPainter.Number(r.OutputCount) + ", " : "") + SecondsText(r.Seconds), tx, y - 0.005f - nh - 0.0155f, UiTheme.Small, UiTheme.Muted, tw, UiFont.Bold);

            // Ticks and crosses stand in one column: what it takes, then where it is made. The keys come next, well above a resting hand.
            for (int i = 0; i < check.LineCount; i++) Need(p, check.Lines[i], x, y - box - 0.0235f - i * 0.0280f, iw);
            Where(p, r, x, top - 0.2280f, iw);

            bool ready = status == RecipeStatus.Ready && inv.Queue.Count < Tuning.CraftQueueMax;
            const float kh = 0.0470f; float ky = top - 0.2765f, five = 0.066f, one = iw - five - 0.008f;
            string label = inv.Queue.Count >= Tuning.CraftQueueMax ? "Queue full" : r.Station == Station.Campfire && r.Output != ItemId.BlastGel ? "Cook" : "Craft";
            p.Key(MakeOne, x + one / 2, ky, one, kh, label, UiTheme.Teal, null, ready, false, 0.0155f, UiFont.Title);
            int can = Math.Min(5, check.CanMake);
            p.Key(MakeFive, x + iw - five / 2, ky, five, kh, "x" + UiPainter.Number(Math.Max(2, can)), UiTheme.TealDark, null, ready && can > 1, false, 0.0145f, UiFont.Title);
            p.Paragraph(def.Blurb, x, ky - kh / 2 - 0.0130f, iw, UiTheme.Small, UiTheme.Muted, 2);
        }

        static string SecondsText(float s) => s >= 10 || s == (int)s ? (int)s + " seconds" : s.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " seconds";

        static void Need(UiPainter p, in IngredientLine line, float x, float y, float w)
        {
            uint c = line.Enough ? UiTheme.Teal : UiTheme.Lighter(UiTheme.Coral, 0.25f); var def = ItemTable.Get(line.Id);
            p.Panel(x + w / 2, y, w, 0.0250f, UiTheme.Mix(UiTheme.SlotTop, c, 0.06f), 0.006f);
            p.Model(line.Id, x + 0.0150f, y, 0.0220f);
            string count = UiPainter.Number(Math.Min(line.Have, 999)) + "/" + UiPainter.Number(line.Need); float cw = p.Width(count, 0.0102f, UiFont.Bold);
            p.Icon(line.Enough ? "icon_check" : "icon_close", x + w - 0.0125f, y, 0.0125f, c);
            p.Text(count, x + w - 0.0235f, y, 0.0102f, c, UiFont.Bold, UiAlign.Right);
            p.FitText(def.Name, x + 0.0305f, y, 0.0098f, line.Enough ? UiTheme.Bone : UiTheme.Lighter(UiTheme.Coral, 0.55f), w - 0.0305f - 0.030f - cw);
        }

        // Words, not a key: nothing round them, and the tick or cross in line with those of the ingredients.
        void Where(UiPainter p, RecipeDef r, float x, float y, float w)
        {
            var s = ledger.At(r.Station); string name = UiTheme.NameOf(r.Station);
            string text = r.Station == Station.None ? "Made in your hands" : s.Ready ? "At the " + name : s.InReach ? "Light the " + name : s.Id != 0 ? name + ", " + Where(s) : "Build a " + name;
            p.Icon(UiTheme.IconOf(r.Station), x + 0.0150f, y, 0.0190f, s.Ready ? UiTheme.Bone : UiTheme.Gold); p.FitText(text, x + 0.0305f, y, 0.0098f, s.Ready ? UiTheme.Bone : UiTheme.Gold, w - 0.056f); p.Mark(s.Ready, x + w - 0.0125f, y, 0.0125f);
        }

        static string Where(in StationView s)
        {
            float d = s.Bearing * 180 / MathF.PI, a = Math.Abs(d);
            string side = a < 35 ? "ahead" : a > 145 ? "behind" : d > 0 ? "right" : "left";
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
