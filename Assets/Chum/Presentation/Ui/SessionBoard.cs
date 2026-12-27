using System;
using System.Collections.Generic;
using Chum.Core;

namespace Chum.Presentation
{
    public enum SessionAsk : byte { None, HostOnline, HostLan, JoinCode, JoinLan, Leave, Settings, WashAshore }

    /// <summary>What a poke on the session board asks the game to do.</summary>
    public struct SessionRequest { public SessionAsk Ask; public string Text; public int Index; }

    /// <summary>What the session board shows. The game fills one in and keeps it current.</summary>
    public sealed class SessionView
    {
        public struct Row { public byte Id; public string Name; public uint Fur; public float Loudness; public bool Muted; }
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

        const int Back = 1, Host = 2, Join = 3, Lan = 4, Leave = 5, GoName = 6, GoFur = 7, GoComfort = 8, GoGore = 9, GoMic = 10, GoHow = 11, Ashore = 12, HostHere = 13;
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
            p.Begin(list, Width, Height, input);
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

        void Home(UiPainter p, SessionView v)
        {
            p.Text("CHUM", L + 0.004f, T - 0.030f, 0.044f, UiTheme.Coral, UiFont.Title, UiAlign.Left, 0, 0.001f, 0.5f, UiTheme.CoralDark);
            p.Text("Friends. Meat. Same word.", L + 0.006f, T - 0.074f, UiTheme.Strong, UiTheme.Muted, UiFont.Bold);
            const float w = 0.262f, h = 0.068f; float x = L + w / 2, y = T - 0.133f;
            if (v.Solo)
            {
                p.Key(Host, x, y, w, h, v.Busy ? "Hold on..." : "HOST", UiTheme.Gold, "icon_host", !v.Busy, false, 0.021f, UiFont.Title, 0.011f);
                p.Key(Join, x, y - 0.079f, w, h, "JOIN", UiTheme.Teal, "icon_join", !v.Busy, false, 0.021f, UiFont.Title, 0.011f);
                p.Key(Lan, x, y - 0.158f, w, h, "LAN GAMES", UiTheme.TealDark, "icon_lan", !v.Busy, false, 0.019f, UiFont.Title, 0.011f);
            }
            else
            {
                p.Panel(x, y - 0.0395f, w, h + 0.079f, UiTheme.SlateDeep, 0.011f, 0.0016f, UiTheme.Gold, 0, 0.25f);
                p.Text(v.IsHost ? "Read this out to your friends" : "You are a guest here", x, y + 0.018f, UiTheme.Strong, UiTheme.Muted, UiFont.Bold, UiAlign.Centre);
                // A headset that is put down falls asleep after a while, and the world it hosts with it.
                bool sleepy = v.IsHost && v.Headset; string code = v.IsHost ? (string.IsNullOrEmpty(v.Code) ? "..." : v.Code) : v.PingMs + " ms away";
                p.FitText(code, x, y - 0.036f, code.Length <= 7 ? 0.036f : 0.024f, UiTheme.Gold, w - 0.024f, UiFont.Bold, UiAlign.Centre, 0, 0.010f);
                p.Text(v.IsHost ? (v.OnlineReady ? "They poke JOIN and type it" : "Same network only") : "The host keeps the world", x, y - (sleepy ? 0.078f : 0.090f), UiTheme.Body, UiTheme.Faint, UiFont.Bold, UiAlign.Centre);
                if (sleepy) p.FitText("Headset off? They drop out", x, y - 0.0975f, UiTheme.Body, UiTheme.Gold, w - 0.020f, UiFont.Bold, UiAlign.Centre, 0, 0.0085f);
                p.Key(Leave, x, y - 0.158f, w, h, v.IsHost ? "CLOSE GAME" : "LEAVE", UiTheme.Coral, "icon_close", true, false, 0.0185f, UiFont.Title, 0.011f);
            }

            float cl = L + w + 0.016f, cw = R - cl, top = T - 0.004f, ch = 0.327f, cx = cl + cw / 2;
            p.Panel(cx, top - ch / 2, cw, ch, UiTheme.SlateDeep, 0.011f);
            p.Text("Crew", cl + 0.018f, top - 0.026f, 0.018f, UiTheme.Bone, UiFont.Title);
            p.Text(v.Crew.Count + " of " + Tuning.MaxPlayers, cl + cw - 0.018f, top - 0.026f, UiTheme.Strong, UiTheme.Muted, UiFont.Bold, UiAlign.Right);
            float half = (cw - 0.036f - 0.010f) / 2;
            for (int i = 0; i < Tuning.MaxPlayers; i++)
            {
                float rx = cl + 0.018f + half / 2 + i % 2 * (half + 0.010f), ry = top - 0.071f - i / 2 * 0.0475f;
                bool here = i < v.Crew.Count;
                p.Panel(rx, ry, half, 0.040f, here ? UiTheme.Slot : UiTheme.Alpha(UiTheme.Slot, 0.35f), 0.008f);
                if (!here) { p.Text("empty hammock", rx, ry, UiTheme.Small, UiTheme.Faint, UiFont.Body, UiAlign.Centre); continue; }
                var c = v.Crew[i];
                p.Panel(rx - half / 2 + 0.021f, ry, 0.024f, 0.024f, c.Fur, 0.012f, 0.0018f, UiTheme.Teal, 0, c.Loudness > 0.05f ? Math.Min(1, 0.3f + c.Loudness) : 0);
                p.FitText(c.Name, rx - half / 2 + 0.040f, ry, 0.0135f, UiTheme.Bone, half - 0.050f - (c.Muted ? 0.022f : 0), UiFont.Bold);
                if (c.Muted) p.Icon("icon_mic_muted", rx + half / 2 - 0.018f, ry, 0.017f, UiTheme.Coral);
            }
            if (v.Notice.Length > 0) p.Paragraph(v.Notice, cl + 0.018f, top - 0.262f, cw - 0.036f - 0.115f, UiTheme.Body, v.Busy ? UiTheme.Teal : UiTheme.Gold, 3, UiFont.Bold);
            else p.Paragraph(v.Solo ? (v.OnlineReady ? "Nobody can get in until you poke HOST." : "Room codes need Unity Cloud. HOST works on your own network.") : "Your friends wash ashore on this beach.", cl + 0.018f, top - 0.262f, cw - 0.036f - 0.115f, UiTheme.Body, UiTheme.Faint, 3);
            p.Key(Ashore, cl + cw - 0.018f - 0.052f, top - 0.291f, 0.104f, 0.046f, "Stuck?", UiTheme.CoralDark, "icon_skull", true, false, 0.0115f);

            const int n = 6; const float gap = 0.0085f; float kw = (R - L - gap * (n - 1)) / n, ky = B + 0.043f;
            Small(p, GoName, 0, kw, ky, "Name", "icon_hand"); Small(p, GoFur, 1, kw, ky, "Fur", "icon_gear"); Small(p, GoComfort, 2, kw, ky, "Comfort", "icon_settings");
            Small(p, GoGore, 3, kw, ky, "Gore", "icon_health"); Small(p, GoMic, 4, kw, ky, "Mic", s.Mic == MicMode.Off ? "icon_mic_muted" : "icon_mic"); Small(p, GoHow, 5, kw, ky, "How to", "icon_conch");
        }

        static void Small(UiPainter p, int action, int i, float w, float y, string label, string icon) => p.Key(action, L + w / 2 + i * (w + 0.0085f), y, w, 0.074f, label, UiTheme.Slot, icon, true, false, 0.0130f, UiFont.Bold, 0.010f);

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

        static void HowTo(UiPainter p, SessionView v)
        {
            var lines = v.Headset ? vrHelp : deskHelp;
            p.Key(Back, L + 0.034f, T - 0.030f, 0.068f, 0.060f, null, UiTheme.Slot, "icon_back", true, false, 0.016f);
            p.Text("How to not get eaten", L + 0.086f, T - 0.030f, 0.024f, UiTheme.Bone, UiFont.Title);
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
                case Leave: return new SessionRequest { Ask = SessionAsk.Leave };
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
