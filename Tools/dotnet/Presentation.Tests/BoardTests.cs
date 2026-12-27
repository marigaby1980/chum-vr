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
        var bad = new SortedSet<string>(); var cards = new List<Card>(); cards.Add(Card.Alarm("It has you!", "Shake both hands as hard as you can.")); cards.Add(Card.Note("The beacon burns", "Every ship for a hundred miles can see it. You did it."));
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
        var wrist = new WristCard(); for (int i = 0; i < 5; i++) wrist.Push(Card.Note("News " + i, "Of no great weight.", "icon_conch", 11, 0), 0); Assert.True(wrist.Tick(0)); Assert.Equal("News 0", wrist.Current.Title);
        wrist.Push(Card.Alarm("It has you!", "Shake!"), 1); Assert.True(wrist.Tick(1)); Assert.Equal("It has you!", wrist.Current.Title); Assert.False(wrist.Tick(1.1f)); float t = 1; int seen = 0; while (wrist.Showing && t < 200) if (wrist.Tick(t += 0.1f)) seen++; Assert.Equal(4, seen);
    }

    static UiPainter Painter() => new UiPainter(new UiFontAtlas(File.ReadAllBytes(Path.Combine(Here(), "../../../Assets/Chum/Resources/Chum/Textures/Ui/ui_metrics.bytes"))));

    // Nothing hangs over the edge and no line is cut short. small: the least cap height any of the words may shrink to.
    static void Fits(UiPainter p, UiDrawList list, float small, string what)
    {
        var lines = new List<UiText.Line>();
        foreach (var e in list.Elements)
        {
            Assert.True(MathF.Abs(e.X) + e.W / 2 <= list.Width / 2 + 0.002f && MathF.Abs(e.Y) + e.H / 2 <= list.Height / 2 + 0.002f, what + ": " + e.Kind + " '" + e.Text + "' hangs over the edge"); if (e.Kind != UiKind.Text) continue;
            Assert.True(e.TextSize >= small - 1e-5f, what + ": '" + e.Text + "' is only " + e.TextSize + " tall"); if (e.W <= 0) continue;
            UiText.Break(p.Atlas, e.Font, e.TextSize, e.Text, e.W, e.Wrap ? (int)MathF.Round(1 + (e.H / e.TextSize - 1) / UiText.LineStep) : 1, lines); foreach (var l in lines) Assert.False(l.Cut, what + ": '" + e.Text + "' is cut short");
        }
    }

    [Fact]
    public void Every_first_step_fits_its_card()
    {
        var p = Painter(); var list = new UiDrawList(); var card = new StepCard();
        foreach (Lesson l in Enum.GetValues(typeof(Lesson))) foreach (LessonTurn t in Enum.GetValues(typeof(LessonTurn))) for (int k = 0; k < 4; k++)
        {
            card.Done = k >= 2; card.Metres = l == Lesson.Walk ? 4 : -1; card.Goal = 6; card.NeedCount = l >= Lesson.Gather && l <= Lesson.Raft ? 4 : 0;
            for (int i = 0; i < 4; i++) card.Needs[i] = new LessonNeed { Id = i == 0 ? ItemId.Wood : i == 1 ? ItemId.Stone : i == 2 ? ItemId.PalmFiber : ItemId.Rope, Have = 6 + i, Need = 9 };
            LessonWords.Say(card, l, t, k % 2 == 0); Assert.False(string.IsNullOrEmpty(card.Title) || string.IsNullOrEmpty(card.One), l + " says nothing"); Assert.DoesNotContain("!", card.Title + card.One + card.Two + card.Praise);
            card.Draw(p, list, default); Fits(p, list, 0.0088f, l + " " + t);
        }
    }

    static SessionView Crowd(int n)
    {
        var v = new SessionView { OnlineReady = true, Headset = true, Solo = false, IsHost = true, Code = "K7QWPD", PingMs = 48, Fps = 71.6f, FpsWanted = 72, Sharpness = 0.9f, Version = "0.9.12" };
        for (int i = 0; i < n; i++) v.Crew.Add(new SessionView.Row { Id = (byte)(i + 1), Name = "Chutney Waffle " + (i + 1), Fur = PlayerSettings.Furs[i], Mine = i == 0, Muted = i == 3, Loudness = i == 1 ? 0.7f : 0 }); return v;
    }

    [Fact]
    public void Eight_long_names_fit_the_camp_board_and_can_be_muted()
    {
        var p = Painter(); var list = new UiDrawList(); var board = new SessionBoard(new PlayerSettings()); Assert.Equal(16, Crowd(1).Crew[0].Name.Length);
        for (int n = 1; n <= 8; n++)
        {
            var v = Crowd(n); board.Draw(p, list, default, v); Fits(p, list, 0.0064f, n + " apes"); int names = 0;
            // Three centimetres of capital letters are easy to read from two metres.
            foreach (var e in list.Elements) if (e.Kind == UiKind.Text && e.Text.StartsWith("Chutney")) { names++; Assert.True(e.TextSize * SessionBoard.Scale > 0.030f, "A name is only " + e.TextSize * SessionBoard.Scale + " m tall"); } Assert.Equal(n, names);
            if (n < 4) continue; int hush = 0; foreach (var e in list.Elements) if (e.Action != 0) { var r = board.Poke(e.Action, v); if (r.Ask == SessionAsk.Mute) { hush++; Assert.NotEqual(1, r.Index); } board.Go(SessionBoard.Page.Home); } Assert.Equal(n - 1, hush);
        }
        // From far away only what can be read from there is left.
        var far = Crowd(8); far.Far = true; board.Draw(p, list, default, far); Fits(p, list, 0.0150f, "From afar"); far.Solo = true; board.Draw(p, list, default, far); Fits(p, list, 0.0170f, "Alone, from afar");
        Assert.Equal("72 of 72 fps  \u00b7  picture 90 %  \u00b7  48 ms  \u00b7  version 0.9.12", SessionBoard.Vitals(Crowd(2)));
        var ran = Crowd(8); ran.Slowest = 61.4f; ran.Jolts = 3; Assert.Equal("72 of 72 fps, slowest 61, 3 jolts  \u00b7  picture 90 %  \u00b7  48 ms  \u00b7  version 0.9.12", SessionBoard.Vitals(ran)); board.Draw(p, list, default, ran); Fits(p, list, 0.0080f, "The testers' line");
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
