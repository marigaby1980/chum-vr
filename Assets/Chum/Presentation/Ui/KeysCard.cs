using System;

namespace Chum.Presentation
{
    /// <summary>
    /// What someone at a keyboard needs: which keys do what, and the way out. It lies over the picture until the mouse is taken; after that only a
    /// crosshair and a reminder are left. Drawn on a sheet as large as the screen, so it looks the same on any monitor.
    /// </summary>
    public sealed class KeysCard
    {
        public const int Play = 1, Window = 2, Quit = 3, Slower = 4, Faster = 5;
        /// <summary>The sheet is this high, or this wide on a narrow screen: Fit says how large that is in the world.</summary>
        public const float Sheet = 0.560f, Width = 0.700f, Height = 0.452f, Narrow = 0.740f;
        public const int Fastest = 9;

        public bool Full = true;        // the game has the whole screen
        public int Speed = 5;           // of the mouse, 1 .. Fastest

        enum Hand : byte { None, Left, Right, Move }
        struct Row { public string Caps, Say; public Hand Mouse; }
        static Row Of(string caps, string say, Hand mouse = Hand.None) => new Row { Caps = caps, Say = say, Mouse = mouse };
        static readonly Row[] body =
        {
            Of("W A S D", "Walk and swim"), Of("", "Look around", Hand.Move), Of("Space", "Jump, or leap out of the sea"), Of("Tab", "Your pack"), Of("C", "Crafting"), Of("1 2 3 4", "Holsters"), Of("V", "Talk, if your mic needs a key"),
        };
        static readonly Row[] hands =
        {
            Of("", "Right hand: grab, let go", Hand.Left), Of("", "Left hand: grab, let go", Hand.Right), Of("F", "Swing what you hold"), Of("R", "Throw it"), Of("E Q", "Use it: right hand, left hand"), Of("X", "Clap two things together"), Of("T", "Turn what you build"),
        };

        /// <summary>How large the sheet has to be to cover a view this high and wide.</summary>
        public static float Fit(float high, float wide) => Math.Min(high / Sheet, wide / Narrow);

        /// <summary>The keys, over a darkened picture. wide: width of the view on this sheet.</summary>
        public void Draw(UiPainter p, UiDrawList list, in UiInput input, float wide, float high)
        {
            p.Begin(list, wide, high, input); p.Panel(0, 0, wide * 1.02f, high * 1.02f, UiTheme.Alpha(UiTheme.Ink, 0.70f), 0);
            const float pad = 0.0200f, L = -Width / 2 + pad, R = Width / 2 - pad, T = Height / 2, B = -Height / 2, gap = 0.0140f, well = (Width - pad * 2 - gap) / 2, tall = 0.2720f, middle = -0.0050f;
            p.Panel(0, -0.0050f, Width + 0.0080f, Height + 0.0060f, UiTheme.Alpha(UiTheme.Ink, 0.55f), 0.0200f); p.Panel(0, 0, Width, Height, UiTheme.SlateTop, 0.0160f, 0.0016f, UiTheme.Teal, UiTheme.Slate);

            p.Text("CHUM", L, T - 0.0390f, 0.0340f, UiTheme.Coral, UiFont.Title, UiAlign.Left, 0, 0.001f, 0.5f, UiTheme.CoralDark);
            p.Text("Mouse and keyboard", R, T - 0.0290f, 0.0135f, UiTheme.Bone, UiFont.Bold, UiAlign.Right); p.Text("Friends in headsets swim in the same sea.", R, T - 0.0510f, 0.0096f, UiTheme.Muted, UiFont.Body, UiAlign.Right);

            Rows(p, "Getting about", body, L, well, middle, tall, 0.1180f); Rows(p, "Your hands", hands, R - well, well, middle, tall, 0.0640f);

            const float y = B + 0.0360f, h = 0.0420f;
            p.Key(Play, L + 0.0800f, y, 0.1600f, h, "Play", UiTheme.Teal, "icon_play", true, false, 0.0180f, UiFont.Title); p.Text("or click anywhere", L + 0.1720f, y, UiTheme.Small, UiTheme.Muted);
            const float mx = -0.0140f, qh = 0.0300f; Mouse(p, mx, y, Hand.Move); p.Quiet(Slower, mx + 0.0400f, y, qh, qh, "-", UiTheme.Edge, 0.0130f); p.Text(UiPainter.Number(Speed), mx + 0.0680f, y, 0.0125f, UiTheme.Bone, UiFont.Bold, UiAlign.Centre); p.Quiet(Faster, mx + 0.0960f, y, qh, qh, "+", UiTheme.Edge, 0.0130f);
            p.Quiet(Window, R - 0.1540f, y, 0.0980f, qh, Full ? "In a window" : "Full screen", UiTheme.Edge, 0.0100f); p.Quiet(Quit, R - 0.0470f, y, 0.0940f, qh, "Quit game", UiTheme.Coral, 0.0100f);
        }

        /// <summary>What is left on screen while the mouse belongs to the game.</summary>
        public static void Aim(UiPainter p, UiDrawList list, in UiInput input, float wide, float high)
        {
            p.Begin(list, wide, high, input); p.Panel(0, 0, 0.0096f, 0.0096f, UiTheme.Alpha(UiTheme.Ink, 0.55f), 0.0048f); p.Panel(0, 0, 0.0056f, 0.0056f, UiTheme.Bone, 0.0028f);
            const string say = "keys and quit"; float x = -wide / 2 + 0.0140f, y = high / 2 - 0.0260f, w = p.Width(say, 0.0092f, UiFont.Bold) + 0.0560f; p.Panel(x + w / 2, y, w, 0.0330f, UiTheme.Alpha(UiTheme.SlateDeep, 0.93f), 0.0090f);
            x += 0.0060f; x += Cap(p, x, y, "Esc") + 0.0070f; p.Text(say, x, y, 0.0092f, UiTheme.Bone, UiFont.Bold);
        }

        static void Rows(UiPainter p, string title, Row[] rows, float left, float w, float y, float h, float caps)
        {
            const float first = 0.0520f, step = 0.0334f; float top = y + h / 2;
            p.Panel(left + w / 2, y, w, h, UiTheme.SlateDeep, 0.0110f, 0.0010f, UiTheme.SlotTop); p.Text(title, left + 0.0140f, top - 0.0190f, 0.0122f, UiTheme.Gold, UiFont.Bold);
            for (int i = 0; i < rows.Length; i++)
            {
                float at = top - first - i * step, x = left + 0.0120f; var r = rows[i];
                if (r.Mouse != Hand.None) Mouse(p, x + (r.Mouse == Hand.Move ? 0.0200f : 0.0111f), at, r.Mouse);
                else foreach (string label in r.Caps.Split(' ')) x += Cap(p, x, at, label) + 0.0032f;
                p.FitText(r.Say, left + 0.0120f + caps, at, 0.0100f, UiTheme.Bone, w - caps - 0.0200f);
            }
        }

        /// <summary>A key cap standing on its lip. Returns how wide it is.</summary>
        static float Cap(UiPainter p, float left, float y, string label)
        {
            const float h = 0.0236f, lip = 0.0034f, size = 0.0098f; float w = Math.Max(0.0222f, p.Width(label, size, UiFont.Bold) + 0.0140f), x = left + w / 2;
            p.Panel(x, y - lip / 2, w, h - lip, UiTheme.Darker(UiTheme.Slot, 0.55f), 0.0050f); p.Panel(x, y + lip / 2, w, h - lip, UiTheme.SlotLit, 0.0050f, 0.0009f, UiTheme.SlotRim, UiTheme.Slot);
            p.Text(label, x, y + lip / 2, size, UiTheme.Bone, UiFont.Bold, UiAlign.Centre); return w;
        }

        /// <summary>A mouse seen from above, the button in question lit.</summary>
        static void Mouse(UiPainter p, float x, float y, Hand which)
        {
            const float w = 0.0180f, h = 0.0262f, bw = 0.0070f, bh = 0.0098f, by = 0.0062f;
            p.Panel(x, y, w, h, UiTheme.Slot, 0.0086f, 0.0010f, UiTheme.SlotRim, UiTheme.SlotTop);
            p.Panel(x - 0.0041f, y + by, bw, bh, which == Hand.Left ? UiTheme.Gold : UiTheme.SlotLit, 0.0034f); p.Panel(x + 0.0041f, y + by, bw, bh, which == Hand.Right ? UiTheme.Gold : UiTheme.SlotLit, 0.0034f);
            p.Panel(x, y + by, 0.0022f, 0.0066f, UiTheme.SlateDeep, 0.0011f);
            if (which != Hand.Move) return;
            // Four ways to push it.
            const float a = 0.0032f, t = 0.0014f; for (int s = -1; s <= 1; s += 2) { float ax = x + s * 0.0168f; p.Line(ax - s * a * 0.6f, y + a, ax, y, t, UiTheme.SlotRim); p.Line(ax - s * a * 0.6f, y - a, ax, y, t, UiTheme.SlotRim); }
        }
    }
}
