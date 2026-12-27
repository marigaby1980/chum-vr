using System.Collections.Generic;
using System;
using System.IO;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;
using Xunit;

/// <summary>What keeps the boards readable: contrast for full sun, and nothing to poke where hands rest.</summary>
public sealed class BoardTests
{
    static float Light(uint c, int shift) { float v = ((c >> shift) & 255) / 255f; return v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f); }
    static float Luminance(uint c) => 0.2126f * Light(c, 16) + 0.7152f * Light(c, 8) + 0.0722f * Light(c, 0) + 0.05f;
    static void AtLeast(float least, uint on, params uint[] inks) { foreach (uint ink in inks) { float x = Luminance(ink), y = Luminance(on), contrast = MathF.Max(x, y) / MathF.Min(x, y); Assert.True(contrast >= least, ink.ToString("X8") + " on " + on.ToString("X8") + " is only " + contrast.ToString("0.0") + " to 1."); } }

    [Fact]
    public void Lettering_and_frames_stand_out_in_full_sun()
    {
        foreach (uint board in new[] { UiTheme.Slate, UiTheme.SlateTop, UiTheme.SlateDeep }) { AtLeast(4.5f, board, UiTheme.Bone, UiTheme.Muted, UiTheme.Faint, UiTheme.Teal, UiTheme.Gold, UiTheme.Water); AtLeast(3, board, UiTheme.SlotRim, UiTheme.Edge); }
        foreach (uint well in new[] { UiTheme.Slot, UiTheme.SlotTop }) { AtLeast(4.5f, well, UiTheme.Bone); AtLeast(3, well, UiTheme.SlotRim); }
        AtLeast(4.5f, UiTheme.SlateDeep, UiTheme.Coral);
    }

    [Fact]
    public void Nothing_is_poked_where_hands_rest()
    {
        var p = new UiPainter(new UiFontAtlas(File.ReadAllBytes(Path.Combine(Here(), "../../../Assets/Chum/Resources/Chum/Textures/Ui/ui_metrics.bytes")))); var inv = new Inventory(); var me = new PlayerState(); var list = new UiDrawList();
        new PackBoard().Draw(p, list, default, inv, me, 3); CornersAreFree(list);
        var ledger = new CraftLedger(); ledger.Refresh(new WorldState(), inv, Vector3.Zero, Vector3.UnitZ);
        foreach (var r in RecipeTable.All) { new CraftBoard(ledger) { Category = r.Category, Selected = r.Id }.Draw(p, list, default, inv, me); CornersAreFree(list); }
    }

    [Fact]
    public void Things_stay_in_their_slots_and_within_a_centimetre_of_the_board()
    {
        const float fill = PackBoard.SlotSize * UiPainter.Fill, half = PackBoard.SlotSize / 2;
        foreach (var h in new[] { new Vector3(0.1f, 0.1f, 0.1f), new Vector3(0.3f, 0.02f, 0.2f), new Vector3(0.02f, 0.8f, 0.02f), new Vector3(0.5f, 0.04f, 0.04f), new Vector3(0.03f, 0.05f, 0.4f), new Vector3(0.2f, 0.15f, 0.1f) })
        {
            var m = ItemFit.OnBoard(new UiElement { W = fill, H = fill, Depth = 0.001f }, -h, h);
            for (int i = 0; i < 8; i++) { var v = Vector3.Transform(new Vector3((i & 1) == 0 ? -h.X : h.X, (i & 2) == 0 ? -h.Y : h.Y, (i & 4) == 0 ? -h.Z : h.Z), m); Assert.InRange(v.X, -half, half); Assert.InRange(v.Y, -half, half); Assert.InRange(v.Z, -0.01f, 0.001f); }
        }
    }

    [Fact]
    public void No_card_ends_in_dots()
    {
        // The first hint of the game once read "Grab with the grip. K..." in the first pictures from Unity.
        var atlas = new UiFontAtlas(File.ReadAllBytes(Path.Combine(Here(), "../../../Assets/Chum/Resources/Chum/Textures/Ui/ui_metrics.bytes"))); var p = new UiPainter(atlas); var list = new UiDrawList(); var lines = new List<UiText.Line>();
        var bad = new SortedSet<string>(); var cards = new List<Card>(); cards.AddRange(Card.FirstSteps(true)); cards.AddRange(Card.FirstSteps(false)); cards.Add(Card.Alarm("It has you!", "Shake both hands as hard as you can.")); cards.Add(Card.Note("The beacon burns", "Every ship for a hundred miles can see it. You did it."));
        foreach (var r in RecipeTable.All) { cards.Add(Card.Learned(r)); cards.Add(Card.Made(r)); }
        foreach (RejectReason r in Enum.GetValues(typeof(RejectReason))) if (r != RejectReason.None) cards.Add(Card.Refused(r));
        foreach (DeathCause c in Enum.GetValues(typeof(DeathCause))) cards.Add(Card.Died(c, 3600 * 5));
        foreach (var c in cards)
        {
            var wrist = new WristCard(); wrist.Push(c, 0); Assert.True(wrist.Tick(0)); wrist.Draw(p, list, default);
            foreach (var e in list.Elements)
            {
                Assert.True(e.Y + e.H / 2 <= list.Height / 2 && e.Y - e.H / 2 >= -list.Height / 2, c.Title + ": hangs over the edge"); if (e.Kind != UiKind.Text) continue;
                UiText.Break(atlas, e.Font, e.TextSize, e.Text, e.W + 1e-4f, e.Wrap ? (int)MathF.Round(1 + (e.H / e.TextSize - 1) / UiText.LineStep) : 1, lines); foreach (var l in lines) if (l.Cut) bad.Add("'" + e.Text + "'");
            }
        }
        Assert.True(bad.Count == 0, "These do not fit their card: " + string.Join(", ", bad));
    }

    [Fact]
    public void An_alarm_does_not_wait_for_its_turn()
    {
        var wrist = new WristCard(); foreach (var c in Card.FirstSteps(true)) wrist.Push(c, 0); Assert.True(wrist.Tick(0)); Assert.Equal("You washed ashore", wrist.Current.Title);
        wrist.Push(Card.Alarm("It has you!", "Shake!"), 1); Assert.True(wrist.Tick(1)); Assert.Equal("It has you!", wrist.Current.Title); Assert.False(wrist.Tick(1.1f)); float t = 1; int seen = 0; while (wrist.Showing && t < 200) if (wrist.Tick(t += 0.1f)) seen++; Assert.Equal(4, seen);
    }

    static void CornersAreFree(UiDrawList list)
    {
        int keys = 0;
        foreach (var e in list.Elements)
        {
            if (e.Action == 0 && e.Slot.Area == 0) continue; keys++;
            Assert.False(MathF.Abs(e.X) + e.W / 2 > list.Width / 2 - PackBoard.RestWidth && e.Y - e.H / 2 < PackBoard.RestHeight - list.Height / 2, "Key " + e.Action + " at " + e.X + ", " + e.Y + " lies under a resting hand.");
        }
        Assert.True(keys > 5);
    }

    static string Here([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.GetDirectoryName(file);
}
