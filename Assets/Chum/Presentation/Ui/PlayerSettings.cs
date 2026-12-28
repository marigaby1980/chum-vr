using System;
using System.Globalization;
using System.Text;

namespace Chum.Presentation
{
    public enum TurnMode : byte { Snap, Smooth }
    public enum GoreLevel : byte { Overkill, Reduced, Off }
    public enum MicMode : byte { Open, PushToTalk, Off }

    /// <summary>Everything a player can choose on the session board. Plain data: whoever owns it stores Write() somewhere and calls Read() next time.</summary>
    public sealed class PlayerSettings
    {
        public const int NameMax = 14;
        public static readonly uint[] Furs = { 0xFF8A5A35, 0xFF4A3222, 0xFF2B2A2E, 0xFF7D7F86, 0xFFE3DCCB, 0xFFC98A3C, 0xFFB4482E, 0xFF7A2338, 0xFF5B4B8A, 0xFF2F6E8E, 0xFF3F7F4A, 0xFFD6A5B0 };
        static readonly string[] names = { "Mango", "Banjo", "Pickle", "Biscuit", "Chutney", "Waffle", "Gumbo", "Turnip", "Nugget", "Pudding", "Radish", "Kiwi" };

        public string Name = "Ape";
        public uint Fur = Furs[0];
        public TurnMode Turn = TurnMode.Snap;
        public int SnapDegrees = 45, SmoothSpeed = 120;
        public int Vignette = 2;            // 0 off, 1 light, 2 strong
        public bool GripToggle;
        public GoreLevel Gore = GoreLevel.Overkill;
        public MicMode Mic = MicMode.Open;
        public float Sound = 1, Voices = 1;
        public int MouseSpeed = 5;          // 1 to 9, for whoever plays at a desk
        public bool StepsOn = true;         // the first steps are shown
        public int Steps;                   // which of them are learned, one bit each (Game/Logic/FirstSteps.cs)
        /// <summary>Goes up with every change; compare it to know when to store or apply.</summary>
        public int Version;

        public static PlayerSettings Fresh(int seed)
        {
            uint n = (uint)seed * 2654435761u;
            return new PlayerSettings { Name = names[(n >> 8) % (uint)names.Length], Fur = Furs[(n >> 20) % (uint)Furs.Length] };
        }

        public string Write()
        {
            var b = new StringBuilder(); var c = CultureInfo.InvariantCulture;
            void Put(string key, string value) => b.Append(key).Append('=').Append(value).Append('\n');
            Put("name", Name.Replace('\n', ' ')); Put("fur", Fur.ToString("X8", c)); Put("turn", ((int)Turn).ToString(c)); Put("snap", SnapDegrees.ToString(c)); Put("smooth", SmoothSpeed.ToString(c));
            Put("vignette", Vignette.ToString(c)); Put("toggle", GripToggle ? "1" : "0"); Put("gore", ((int)Gore).ToString(c)); Put("mic", ((int)Mic).ToString(c));
            Put("sound", Sound.ToString("0.00", c)); Put("voices", Voices.ToString("0.00", c)); Put("steps", Steps.ToString(c)); Put("lessons", StepsOn ? "1" : "0"); Put("mouse", MouseSpeed.ToString(c));
            return b.ToString();
        }

        /// <summary>Anything missing or odd keeps its default, so an old or damaged file never stops the game.</summary>
        public static PlayerSettings Read(string text, PlayerSettings into)
        {
            if (string.IsNullOrEmpty(text)) return into;
            foreach (string line in text.Split('\n'))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1).Trim();
                bool number = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n);
                switch (k)
                {
                    case "name": if (v.Length > 0) into.Name = v.Length > NameMax ? v.Substring(0, NameMax) : v; break;
                    case "fur": if (uint.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint f)) into.Fur = f | 0xFF000000; break;
                    case "turn": if (number) into.Turn = n == 1 ? TurnMode.Smooth : TurnMode.Snap; break;
                    case "snap": if (number) into.SnapDegrees = Math.Clamp(n, 15, 90); break;
                    case "smooth": if (number) into.SmoothSpeed = Math.Clamp(n, 45, 240); break;
                    case "vignette": if (number) into.Vignette = Math.Clamp(n, 0, 2); break;
                    case "toggle": into.GripToggle = v == "1"; break;
                    case "gore": if (number) into.Gore = (GoreLevel)Math.Clamp(n, 0, 2); break;
                    case "mic": if (number) into.Mic = (MicMode)Math.Clamp(n, 0, 2); break;
                    case "sound": into.Sound = Share(v, into.Sound, 1); break;
                    case "voices": into.Voices = Share(v, into.Voices, 2); break;
                    case "steps": if (number) into.Steps = Math.Max(0, n); break;
                    case "lessons": into.StepsOn = v != "0"; break;
                    case "mouse": if (number) into.MouseSpeed = Math.Clamp(n, 1, 9); break;
                }
            }
            return into;
        }

        static float Share(string v, float otherwise, float max) => float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && f >= 0 ? Math.Min(f, max) : otherwise;
    }
}
