using System;
using System.Collections.Generic;
using Chum.Core;

namespace Chum.Presentation
{
    public enum SessionAsk : byte { None, HostOnline, HostLan, JoinCode, JoinLan, Leave, Settings, WashAshore, Mute }

    /// <summary>What a poke on the session board asks the game to do.</summary>
    public struct SessionRequest { public SessionAsk Ask; public string Text; public int Index; }

    /// <summary>What the session board shows. The game fills one in and keeps it current.</summary>
    public sealed class SessionView
    {
        public struct Row { public byte Id; public string Name; public uint Fur; public float Loudness; public bool Muted, Mine; }
        public struct Game { public string Name; public int Players, Most; }
        public bool Solo = true;            // nobody else can get in
        public bool IsHost, Busy;           // busy = connecting or waiting for a room code
        public string Code = "";            // what friends type
        public string Notice = "";          // the last thing that went wrong, or the connection's state
        public int PingMs;
        public bool OnlineReady;            // room codes work (the project is linked to Unity Cloud)
        public bool Headset;                // false = keyboard and mouse
        public bool Looking = true;         // the device lets us search the local network
        public float MicLevel; public string MicTrouble = "";
        public bool Far;                    // the reader is too far away for small print
        public float Fps, FpsWanted, Slowest, Sharpness = 1; public int Jolts; public string Version = ""; // for whoever tests the game; wanted 0 = nobody asked for a rate
        public readonly List<Row> Crew = new List<Row>();
        public readonly List<Game> Nearby = new List<Game>();
    }

    /// <summary>
    /// The board nailed to the wreck's mast: hosting, joining and every setting, in keys fat enough for a fist. Drawn at the scale of the
    /// hand-held boards and enlarged Scale times, so it shares their vocabulary and still fills the 1.7 x 1.05 m plate.
    /// </summary>
    public sealed class SessionBoard
    {
        public const float Width = 0.80f, Height = 0.494f, Scale = 2.125f;
        public enum Page : byte { Home, Join, Lan, Name, Fur, Comfort, Gore, Mic, HowTo }

        const int Back = 1, Host = 2, Join = 3, Lan = 4, Leave = 5, GoName = 6, GoFur = 7, GoComfort = 8, GoGore = 9, GoMic = 10, GoHow = 11, Ashore = 12, HostHere = 13, Lessons = 14, Hush = 70;
        const int KeyDelete = 20, KeyOk = 21, KeySpace = 22, Pick = 40, LetterBase = 1000;
        const float L = -0.382f, R = 0.382f, T = 0.229f, B = -0.229f;
        static readonly string[] letters = { "1234567890", "QWERTYUIOP", "ASDFGHJKL.", "ZXCVBNM:-'" };

        public Page Current { get; private set; } = Page.Home;
        /// <summary>What has been typed on the name or code page.</summary>
        public string Typed { get; private set; } = "";
        /// <summary>True while a real keyboard should type into the board.</summary>
        public bool WantsText => Current == Page.Name || Current == Page.Join;
        readonly PlayerSettings s;

        public SessionBoard(PlayerSettings settings) { s = settings; }

        public void Go(Page page) { Current = page; Typed = page == Page.Name ? s.Name : ""; }

        // ------------------------------------------------------------------ drawing

        public void Draw(UiPainter p, UiDrawList list, in UiInput input, SessionView v)
        {
            clock = input.Time; p.Begin(list, Width, Height, input);
            p.Panel(0, 0, Width, Height, UiTheme.SlateTop, 0.012f, 0, 0, UiTheme.Slate);
            switch (Current)
            {
                case Page.Home: Home(p, v); break;
                case Page.Join: Title(p, "Join a friend"); Entry(p, v.OnlineReady ? "Room code, or the address of a game on your network" : "The address your friend's board shows", 0.0225f); Keyboard(p, "Join", Typed.Length >= 4 && !v.Busy); Footer(p, v); break;
                case Page.Name: Title(p, "What do they call you?"); Entry(p, "Up to " + PlayerSettings.NameMax + " letters. Your crew sees it over your head.", 0.0225f); Keyboard(p, "Keep it", Typed.Trim().Length > 0); break;
                case Page.Lan: Nearby(p, v); break;
                case Page.Fur: Furs(p); break;
                case Page.Comfort: Comfort(p); break;
                case Page.Gore: Gore(p); break;
                case Page.Mic: Mic(p, v); break;
                default: HowTo(p, v); break;
            }
        }

        // Read from two metres away by somebody who wants to know two things: what do I tell my friends, and who is here.
        void Home(UiPainter p, SessionView v)
        {
            const float tabH = 0.0560f, gap = 0.0095f, lw = 0.352f, head = T - 0.0210f, top = T - 0.0540f, bottom = B + tabH * 2 + gap * 2 + 0.004f, mid = (top + bottom) / 2, h = top - bottom, lx = L + lw / 2, cl = L + lw + 0.012f, cw = R - cl; bool sure = Sure;
            p.Text("CHUM", L + 0.004f, head, 0.0330f, UiTheme.Coral, UiFont.Title, UiAlign.Left, 0, 0.001f, 0.5f, UiTheme.CoralDark);
            float from = L + 0.020f + p.Width("CHUM", 0.0330f, UiFont.Title), to = R - (v.Solo ? 0.110f : 0.276f) - 0.014f;
            string say = sure ? (v.IsHost ? "Everybody else drops out. Sure?" : "Back to your own island. Sure?") : v.Notice.Length > 0 ? v.Notice : "Friends. Meat. Same word.";
            // From further off than four metres small print only glitters, so it waits until somebody comes closer.
            if (!v.Far) p.FitText(say, from, head, 0.0145f, sure || (v.Notice.Length > 0 && !v.Busy) ? UiTheme.Gold : UiTheme.Muted, to - from, UiFont.Bold, UiAlign.Left, 0, 0.0100f);
            if (!v.Far && !v.Solo) p.Quiet(Leave, R - 0.0790f, head, 0.158f, 0.0400f, sure ? "Poke again" : v.IsHost ? "Stop hosting" : "Leave crew", UiTheme.Coral, 0.0135f);
            if (!v.Far) p.Quiet(Ashore, v.Solo ? R - 0.0540f : R - 0.2210f, head, 0.108f, 0.0400f, "Stuck?", UiTheme.Edge, 0.0135f);

            if (v.Solo)
            {
                float kh = (h - gap * 2) / 3;
                p.Key(Host, lx, top - kh / 2, lw, kh, v.Busy ? "Hold on..." : "HOST", UiTheme.Gold, "icon_host", !v.Busy, false, 0.0270f, UiFont.Title, 0.011f);
                p.Key(Join, lx, mid, lw, kh, "JOIN", UiTheme.Teal, "icon_join", !v.Busy, false, 0.0270f, UiFont.Title, 0.011f);
                p.Key(Lan, lx, bottom + kh / 2, lw, kh, "LAN GAMES", UiTheme.TealDark, "icon_lan", !v.Busy, false, 0.0240f, UiFont.Title, 0.011f);
                p.Panel(cl + cw / 2, mid, cw, h, UiTheme.SlateDeep, 0.011f);
                p.FitText("Nobody here but you", cl + 0.020f, top - 0.0320f, 0.0240f, UiTheme.Bone, cw - 0.040f, UiFont.Title);
                if (!v.Far) p.Paragraph(v.OnlineReady ? "Poke HOST and a room code appears on this board. Read it out to your friends: they poke JOIN on theirs and type it in." : "Poke HOST and friends on your own network can come to your island: they poke LAN GAMES on theirs. Room codes are not switched on in this version.", cl + 0.020f, top - 0.0680f, cw - 0.040f, 0.0170f, UiTheme.Muted, 6);
            }
            else
            {
                p.Panel(lx, mid, lw, h, UiTheme.SlateDeep, 0.011f, 0.0020f, UiTheme.Gold, 0, 0.25f);
                // A headset that is put down falls asleep after a while, and the world it hosts with it.
                bool sleepy = v.IsHost && v.Headset; string code = v.IsHost ? (string.IsNullOrEmpty(v.Code) ? "..." : v.Code) : v.PingMs + " ms";
                p.FitText(v.IsHost ? "Room code" : "You are a guest", lx, top - 0.0340f, 0.0230f, UiTheme.Bone, lw - 0.030f, UiFont.Bold, UiAlign.Centre);
                p.FitText(code, lx, mid + 0.0180f, 0.0600f, UiTheme.Gold, lw - 0.034f, UiFont.Bold, UiAlign.Centre, 0, 0.0140f);
                if (!v.Far) p.Paragraph(v.IsHost ? (v.OnlineReady ? "Friends poke JOIN and type it in." : "For friends on your own network.") : "The host keeps the world.", lx - lw / 2 + 0.040f, mid - 0.0310f, lw - 0.080f, 0.0185f, UiTheme.Bone, 2, UiFont.Body, UiAlign.Centre);
                if (sleepy && !v.Far) p.FitText("Headset off? They drop out.", lx, bottom + 0.0210f, 0.0150f, UiTheme.Gold, lw - 0.030f, UiFont.Body, UiAlign.Centre, 0, 0.0120f);

                p.Panel(cl + cw / 2, mid, cw, h, UiTheme.SlateDeep, 0.011f);
                p.Text("Crew", cl + 0.020f, top - 0.0290f, 0.0230f, UiTheme.Bone, UiFont.Title); if (!v.Far) p.Text(v.Crew.Count + " of " + Tuning.MaxPlayers, cl + cw - 0.020f, top - 0.0290f, 0.0180f, UiTheme.Muted, UiFont.Bold, UiAlign.Right);
                // Up to four names in letters for the far side of the camp; a full crew stands closer together, one name under the other.
                int n = Math.Min(v.Crew.Count, Tuning.MaxPlayers); bool few = n <= 4; float inner = cw - 0.040f, x = cl + 0.020f, first = top - (few ? 0.0760f : 0.0480f), pitch = few ? 0.0490f : Math.Min(0.0360f, (first - bottom - 0.0070f) / n), dot = few ? 0.0300f : pitch * 0.70f, size = few ? 0.0320f : pitch * 0.62f, sign = few ? 0.0270f : pitch * 0.80f;
                if (n > 1 && !v.Far) { float after = cl + 0.034f + p.Width("Crew", 0.0230f, UiFont.Title); p.FitText("Poke a name to mute it.", after, top - 0.0300f, 0.0115f, UiTheme.Muted, cl + cw - 0.034f - p.Width("8 of 8", 0.0180f, UiFont.Bold) - after); }
                for (int i = 0; i < n; i++)
                {
                    var c = v.Crew[i]; float y = first - (few ? i : i + 0.5f) * pitch, text = x + dot + 0.013f; bool talks = !c.Muted && c.Loudness > 0.05f; int action = c.Mine ? 0 : Hush + i;
                    if (p.Hovering(action)) p.Panel(x + inner / 2, y, inner + 0.016f, pitch - 0.0020f, UiTheme.SlotTop, 0.0070f);
                    p.Panel(x + dot / 2, y, dot, dot, c.Fur, dot / 2, 0.0022f, talks ? UiTheme.Teal : UiTheme.SlotRim, 0, talks ? Math.Min(1, 0.3f + c.Loudness) : 0);
                    p.FitText(c.Name, text, y, size, c.Muted ? UiTheme.Muted : UiTheme.Bone, x + inner - text - sign - 0.008f, UiFont.Bold, UiAlign.Left, 0, 0.0130f);
                    if (c.Muted || talks) if (!v.Far) p.Icon(c.Muted ? "icon_mic_muted" : "icon_mic", x + inner - sign / 2, y, sign, c.Muted ? UiTheme.Coral : UiTheme.Teal);
                    if (action != 0) p.Target(action, x + inner / 2, y, inner + 0.016f, pitch - 0.0020f);
                }
            }

            float kw = (R - L - gap * 2) / 3;
            void Tab(int action, int i, string label, string icon) => p.Key(action, L + kw / 2 + i % 3 * (kw + gap), B + tabH / 2 + (1 - i / 3) * (tabH + gap), kw, tabH, label, UiTheme.Slot, icon, true, false, 0.0280f, UiFont.Bold, 0.010f);
            if (!v.Far) p.FitText(Vitals(v), 0, B - 0.0094f, 0.0086f, UiTheme.Muted, R - L, UiFont.Body, UiAlign.Centre, 0, 0.0064f);
            Tab(GoName, 0, "Name", "icon_hand"); Tab(GoFur, 1, "Fur", "icon_gear"); Tab(GoComfort, 2, "Comfort", "icon_settings"); Tab(GoGore, 3, "Gore", "icon_health"); Tab(GoMic, 4, "Mic", s.Mic == MicMode.Off ? "icon_mic_muted" : "icon_mic"); Tab(GoHow, 5, "How to", "icon_conch");
        }

        /// <summary>One quiet line for whoever tests the game and is asked how it ran.</summary>
        public static string Vitals(SessionView v)
        {
            string t = v.Fps > 0 ? (int)(v.Fps + 0.5f) + (v.FpsWanted > 0 ? " of " + (int)(v.FpsWanted + 0.5f) : "") + " fps" + (v.Slowest > 0 ? ", slowest " + (int)(v.Slowest + 0.5f) + ", " + v.Jolts + (v.Jolts == 1 ? " jolt" : " jolts") : "") + "  \u00b7  picture " + (int)(v.Sharpness * 100 + 0.5f) + " %" : "picture " + (int)(v.Sharpness * 100 + 0.5f) + " %";
            if (!v.Solo) t += "  \u00b7  " + v.PingMs + " ms"; return v.Version.Length > 0 ? t + "  \u00b7  version " + v.Version : t;
        }

        // Leaving throws other people out, or you off their raft, so the key wants to be poked twice.
        float clock, asked = -10;
        bool Sure => clock - asked < 4;

        void Title(UiPainter p, string text)
        {
            p.Key(Back, L + 0.034f, T - 0.030f, 0.068f, 0.060f, null, UiTheme.Slot, "icon_back", true, false, 0.016f);
            p.Text(text, L + 0.086f, T - 0.030f, 0.024f, UiTheme.Bone, UiFont.Title);
        }

        static void Footer(UiPainter p, SessionView v) { if (v.Notice.Length > 0) p.FitText(v.Notice, 0, B + 0.006f, UiTheme.Strong, UiTheme.Gold, R - L, UiFont.Bold, UiAlign.Centre); }

        void Entry(UiPainter p, string hint, float cap)
        {
            float y = T - 0.098f; bool blink = p.Input.Time % 1 < 0.55f;
            p.Panel(0, y, R - L, 0.056f, UiTheme.SlateDeep, 0.010f, 0.0016f, UiTheme.Teal);
            float w = p.Width(Typed, cap, UiFont.Bold);
            p.Text(Typed, 0, y, cap, UiTheme.Bone, UiFont.Bold, UiAlign.Centre);
            if (blink) p.Panel(w / 2 + 0.007f, y, 0.0030f, cap * 1.25f, UiTheme.Teal, 0.001f);
            p.FitText(hint, 0, y - 0.043f, UiTheme.Strong, UiTheme.Muted, R - L, UiFont.Body, UiAlign.Centre);
        }

        static void Keyboard(UiPainter p, string ok, bool ready)
        {
            const float w = 0.0580f, h = 0.0500f, px = 0.0640f, py = 0.0555f; float left = L + w / 2, top = T - 0.198f;
            for (int row = 0; row < letters.Length; row++)
                for (int i = 0; i < letters[row].Length; i++)
                    p.Key(LetterBase + letters[row][i], left + i * px, top - row * py, w, h, Glyph(letters[row][i]), UiTheme.Slot, null, true, false, 0.0165f, UiFont.Bold);
            float kx = left + 10 * px - w / 2, kw = R - kx;
            p.Key(KeyDelete, kx + kw / 2, top, kw, h, null, UiTheme.CoralDark, "icon_back", true, false, 0.0160f);
            p.Key(KeySpace, kx + kw / 2, top - py, kw, h, "Space", UiTheme.Slot, null, true, false, 0.0125f);
            p.Key(KeyOk, kx + kw / 2, top - 2.5f * py, kw, h + py, ok, UiTheme.Teal, null, ready, false, 0.0170f, UiFont.Title);
        }

        static readonly string[] glyphs = new string[128];
        static string Glyph(char c) => glyphs[c] ??= c.ToString();

        void Nearby(UiPainter p, SessionView v)
        {
            Title(p, "Games on this network");
            for (int i = 0; i < 5; i++)
            {
                float y = T - 0.100f - i * 0.062f;
                if (i < v.Nearby.Count)
                {
                    var g = v.Nearby[i]; bool full = g.Players >= g.Most;
                    p.Key(Pick + i, 0, y, R - L, 0.055f, null, UiTheme.Slot, null, !full && !v.Busy, false);
                    p.Icon("icon_raft", L + 0.034f, y, 0.029f, UiTheme.Teal, 0.002f);
                    p.FitText(g.Name, L + 0.062f, y, 0.0165f, UiTheme.Bone, 0.50f, UiFont.Bold, UiAlign.Left, 0.002f);
                    p.Text(full ? "Full" : g.Players + " of " + g.Most, R - 0.020f, y, 0.0145f, full ? UiTheme.Coral : UiTheme.Muted, UiFont.Bold, UiAlign.Right, 0, 0.002f);
                }
                else p.Panel(0, y, R - L, 0.052f, UiTheme.Alpha(UiTheme.SlateDeep, 0.6f), 0.009f);
            }
            if (v.Nearby.Count == 0) p.Text(v.Looking ? "Listening for other apes" + "...".Substring(0, 1 + (int)(p.Input.Time * 1.5f) % 3) : "This device will not let us search the network.", 0, T - 0.100f, 0.0145f, UiTheme.Muted, UiFont.Bold, UiAlign.Centre, 0, 0.002f);
            p.Key(HostHere, 0, B + 0.032f, 0.36f, 0.058f, "Host on this network", UiTheme.TealDark, "icon_lan", v.Solo && !v.Busy, false, 0.0150f);
            if (v.Notice.Length > 0) p.FitText(v.Notice, 0, B + 0.074f, UiTheme.Strong, UiTheme.Gold, R - L, UiFont.Bold, UiAlign.Centre);
        }

        void Furs(UiPainter p)
        {
            Title(p, "Fur");
            const float size = 0.112f, pitch = 0.1305f;
            for (int i = 0; i < PlayerSettings.Furs.Length; i++)
            {
                float x = (i % 6 - 2.5f) * pitch, y = 0.052f - i / 6 * 0.137f; bool mine = (s.Fur | 0xFF000000) == PlayerSettings.Furs[i];
                p.Key(Pick + i, x, y, size, size, null, PlayerSettings.Furs[i], mine ? "icon_check" : null, true, mine, 0.022f, UiFont.Bold, 0.030f);
            }
            p.Text("Blood shows on all of them.", 0, B + 0.030f, UiTheme.Strong, UiTheme.Faint, UiFont.Body, UiAlign.Centre);
        }

        void Comfort(UiPainter p)
        {
            Title(p, "Comfort");
            Line(p, 0, "Turning", "Snap is the gentlest.", s.Turn == TurnMode.Snap ? 0 : 1, "Snap", "Smooth", null);
            if (s.Turn == TurnMode.Snap) Line(p, 1, "Each snap", "Degrees per flick of the stick.", s.SnapDegrees <= 30 ? 0 : s.SnapDegrees <= 45 ? 1 : 2, "30", "45", "90");
            else Line(p, 1, "Turn speed", "Slower is easier on the stomach.", s.SmoothSpeed <= 80 ? 0 : s.SmoothSpeed <= 130 ? 1 : 2, "Slow", "Normal", "Fast");
            Line(p, 2, "Blinkers", "Dark edges when the sea moves you.", s.Vignette, "Off", "Light", "Strong");
            Line(p, 3, "Grip", "Toggle: squeeze once to hold on.", s.GripToggle ? 1 : 0, "Hold", "Toggle", null);
            Line(p, 4, "Sounds", "Everything except voices.", s.Sound < 0.2f ? 0 : s.Sound < 0.75f ? 1 : 2, "Quiet", "Half", "Full");
        }

        // One setting: what it is on the left, up to three keys on the right.
        static void Line(UiPainter p, int row, string name, string help, int chosen, string a, string b, string c)
        {
            float y = T - 0.107f - row * 0.0725f, x = 0.075f; const float w = 0.096f, gap = 0.0085f;
            p.Panel(0, y, R - L, 0.0645f, UiTheme.Alpha(UiTheme.SlateDeep, 0.7f), 0.010f);
            p.Text(name, L + 0.020f, y + 0.011f, 0.0165f, UiTheme.Bone, UiFont.Title);
            p.FitText(help, L + 0.020f, y - 0.0145f, UiTheme.Strong, UiTheme.Muted, 0.37f);
            for (int i = 0; i < 3; i++)
            {
                string t = i == 0 ? a : i == 1 ? b : c;
                if (t != null) p.Key(Pick + row * 4 + i, x + w / 2 + i * (w + gap) - 0.004f, y, w, 0.052f, t, i == chosen ? UiTheme.Teal : UiTheme.Slot, null, true, i == chosen, 0.0140f);
            }
        }

        void Gore(UiPainter p)
        {
            Title(p, "Gore");
            string[] names = { "Overkill", "Reduced", "Off" }, says = { "Limbs, guts, the lot. As intended.", "Less of everything, no organs.", "Bubbles and a polite fade to black." };
            for (int i = 0; i < 3; i++)
            {
                float y = T - 0.128f - i * 0.107f; bool here = (int)s.Gore == i;
                p.Key(Pick + i, 0, y, R - L, 0.094f, null, here ? UiTheme.CoralDark : UiTheme.Slot, null, true, here);
                p.Icon(i == 0 ? "icon_skull" : i == 1 ? "icon_health" : "icon_check", L + 0.052f, y, 0.043f, here ? UiTheme.Bone : UiTheme.Muted, 0.002f);
                p.Text(names[i], L + 0.098f, y + 0.015f, 0.0215f, UiTheme.Bone, UiFont.Title, UiAlign.Left, 0, 0.002f);
                p.Text(says[i], L + 0.098f, y - 0.0195f, 0.0130f, here ? UiTheme.Bone : UiTheme.Muted, UiFont.Body, UiAlign.Left, 0, 0.002f);
            }
        }

        void Mic(UiPainter p, SessionView v)
        {
            Title(p, "Microphone");
            Line(p, 0, "Talking", v.Headset ? "Hold: press the left stick to talk." : "Hold: keep V pressed to talk.", (int)s.Mic, "Open", "Hold", "Off");
            Line(p, 1, "Other apes", "How loud their voices are.", s.Voices < 0.7f ? 0 : s.Voices < 1.3f ? 1 : 2, "Quiet", "Normal", "Loud");
            float y = T - 0.107f - 2 * 0.0725f - 0.006f;
            p.Panel(0, y, R - L, 0.076f, UiTheme.SlateDeep, 0.010f);
            bool trouble = v.MicTrouble.Length > 0, off = s.Mic == MicMode.Off;
            p.Icon(trouble || off ? "icon_mic_muted" : "icon_mic", L + 0.040f, y, 0.036f, trouble || off ? UiTheme.Coral : UiTheme.Teal);
            if (trouble) p.FitText(v.MicTrouble, L + 0.076f, y, UiTheme.Strong, UiTheme.Gold, R - L - 0.096f, UiFont.Bold);
            else p.Bar((L + 0.076f + R - 0.020f) / 2, y, R - L - 0.096f, 0.024f, off ? 0 : v.MicLevel, v.MicLevel > Tuning.VoiceNoiseThreshold ? UiTheme.Gold : UiTheme.Teal, UiTheme.Slot);
            p.Paragraph("Voices carry 28 metres. A conch at your mouth carries ten times that. When the bar turns gold near the water, you are not only talking to friends.", L + 0.020f, y - 0.066f, R - L - 0.040f, 0.0130f, UiTheme.Muted, 4);
        }

        static readonly string[,] vrHelp =
        {
            { "icon_hand", "Your hands are your legs. Slap the ground, push it away behind you." }, { "icon_raft", "Grip a raft edge or a ladder to haul yourself out of the water." },
            { "icon_pack", "Reach over your left shoulder and grip: that is your pack." }, { "icon_craft", "Hold two things and clap them together. Something might happen." },
            { "icon_build", "Hold the hammer, look at your other palm, pick a blueprint, trigger." }, { "icon_danger", "In the sea you have about six seconds. Slap down with both hands to leap." },
        };
        static readonly string[,] deskHelp =
        {
            { "icon_hand", "WASD and mouse. Space jumps, and leaps out of the water." }, { "icon_plus", "Left click: right hand grabs or lets go. Right click: the same, left." },
            { "icon_weapons", "F swings what you hold, R throws it, E is the trigger, Q the other one." }, { "icon_pack", "Tab opens the pack, C the craft board, 1 to 4 your holsters." },
            { "icon_craft", "X claps your hands together. T turns the ghost when building." }, { "icon_danger", "In the sea you have about six seconds. Get out." },
        };

        void HowTo(UiPainter p, SessionView v)
        {
            var lines = v.Headset ? vrHelp : deskHelp;
            p.Key(Back, L + 0.034f, T - 0.030f, 0.068f, 0.060f, null, UiTheme.Slot, "icon_back", true, false, 0.016f);
            p.Text("How to not get eaten", L + 0.086f, T - 0.030f, 0.024f, UiTheme.Bone, UiFont.Title);
            p.Key(Lessons, R - 0.114f, T - 0.030f, 0.228f, 0.056f, s.StepsOn ? "First steps: on" : "First steps again", s.StepsOn ? UiTheme.Teal : UiTheme.Slot, s.StepsOn ? "icon_check" : "icon_play", true, s.StepsOn, 0.0150f);
            for (int i = 0; i < 6; i++)
            {
                float y = T - 0.100f - i * 0.0615f;
                p.Panel(0, y, R - L, 0.0545f, UiTheme.Alpha(UiTheme.SlateDeep, 0.7f), 0.009f);
                p.Icon(lines[i, 0], L + 0.034f, y, 0.031f, i == 5 ? UiTheme.Coral : UiTheme.Teal);
                p.FitText(lines[i, 1], L + 0.066f, y, 0.0142f, UiTheme.Bone, R - L - 0.080f);
            }
        }

        // ------------------------------------------------------------------ poking

        public SessionRequest Poke(int action, SessionView v)
        {
            if (action >= LetterBase) { Type((char)(action - LetterBase)); return default; }
            switch (action)
            {
                case Back: Go(Page.Home); return default;
                case Host: return new SessionRequest { Ask = v.OnlineReady ? SessionAsk.HostOnline : SessionAsk.HostLan };
                case HostHere: Go(Page.Home); return new SessionRequest { Ask = SessionAsk.HostLan };
                case Join: Go(Page.Join); return default;
                case Lan: Go(Page.Lan); return default;
                case Leave: if (!Sure) { asked = clock; return default; } asked = -10; return new SessionRequest { Ask = SessionAsk.Leave };
                case Ashore: return new SessionRequest { Ask = SessionAsk.WashAshore };
                case GoName: Go(Page.Name); return default;
                case GoFur: Go(Page.Fur); return default;
                case GoComfort: Go(Page.Comfort); return default;
                case GoGore: Go(Page.Gore); return default;
                case GoMic: Go(Page.Mic); return default;
                case GoHow: Go(Page.HowTo); return default;
                case KeyDelete: Erase(); return default;
                case KeySpace: Type(' '); return default;
                case KeyOk: return Enter();
            }
            if (action == Lessons) { s.StepsOn = !s.StepsOn; if (s.StepsOn) s.Steps = 0; return Changed(); }
            if (action >= Hush && action < Hush + Tuning.MaxPlayers) return Current == Page.Home && action - Hush < v.Crew.Count ? new SessionRequest { Ask = SessionAsk.Mute, Index = v.Crew[action - Hush].Id } : default;
            if (action < Pick) return default;
            int i = action - Pick, row = i / 4, k = i % 4;
            switch (Current)
            {
                case Page.Lan: return i < v.Nearby.Count ? new SessionRequest { Ask = SessionAsk.JoinLan, Index = i } : default;
                case Page.Fur: if (i < PlayerSettings.Furs.Length) s.Fur = PlayerSettings.Furs[i]; break;
                case Page.Gore: s.Gore = (GoreLevel)Math.Min(i, 2); break;
                case Page.Comfort:
                    if (row == 0) s.Turn = k == 0 ? TurnMode.Snap : TurnMode.Smooth;
                    else if (row == 1 && s.Turn == TurnMode.Snap) s.SnapDegrees = k == 0 ? 30 : k == 1 ? 45 : 90;
                    else if (row == 1) s.SmoothSpeed = k == 0 ? 75 : k == 1 ? 120 : 200;
                    else if (row == 2) s.Vignette = k;
                    else if (row == 3) s.GripToggle = k == 1;
                    else s.Sound = k == 0 ? 0.15f : k == 1 ? 0.5f : 1;
                    break;
                case Page.Mic: if (row == 0) s.Mic = (MicMode)k; else s.Voices = k == 0 ? 0.5f : k == 1 ? 1 : 1.6f; break;
                default: return default;
            }
            return Changed();
        }

        SessionRequest Changed() { s.Version++; return new SessionRequest { Ask = SessionAsk.Settings }; }

        /// <summary>A letter from the board's own keys or from a real keyboard. Codes are upper case; names start with a capital and go on in small letters.</summary>
        public void Type(char c)
        {
            if (!WantsText || c < ' ' || c == '=' || c > '~' || Typed.Length >= (Current == Page.Name ? PlayerSettings.NameMax : 40)) return;
            if (Current == Page.Join) { if (c != ' ') Typed += char.ToUpperInvariant(c); return; }
            if (c == ' ' && (Typed.Length == 0 || Typed[Typed.Length - 1] == ' ')) return;
            bool capital = Typed.Length == 0 || Typed[Typed.Length - 1] == ' ' || Typed[Typed.Length - 1] == '-';
            Typed += capital ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c);
        }

        public void Erase() { if (Typed.Length > 0) Typed = Typed.Substring(0, Typed.Length - 1); }

        public SessionRequest Enter()
        {
            string t = Typed.Trim();
            if (Current == Page.Name)
            {
                if (t.Length == 0) return default;
                s.Name = t; Go(Page.Home); return Changed();
            }
            if (Current != Page.Join || t.Length < 4) return default;
            return new SessionRequest { Ask = SessionAsk.JoinCode, Text = t };
        }
    }
}
