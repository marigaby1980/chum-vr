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
