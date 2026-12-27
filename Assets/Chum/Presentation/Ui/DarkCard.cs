using System;

namespace Chum.Presentation
{
    /// <summary>
    /// What floats in the dark while an island is made ready, or while a friend's is being looked for. In a headset plain darkness looks like a crash.
    /// It has no slate behind it: name, bar and words shine by themselves.
    /// </summary>
    public sealed class DarkCard
    {
        public const float Width = 0.46f, Height = 0.21f;

        /// <summary>What is going on, in a few words. Empty: something to smile about, a new one every few seconds.</summary>
        public string Doing = "";
        /// <summary>How far it is, 0 .. 1. Below 0 nobody can tell.</summary>
        public float Share = -1;

        static readonly string[] pastime = { "Filling the ocean", "Sharpening teeth", "Teaching palms to sway", "Salting the water", "Counting your fingers", "Hiding the big one", "Feeding the fish", "Stirring the chum" };
        float shown;

        public void Draw(UiPainter p, UiDrawList list, float time, float since)
        {
            p.Begin(list, Width, Height, new UiInput { Time = time });
            p.Text("CHUM", 0, 0.0480f, 0.0600f, UiTheme.Coral, UiFont.Title, UiAlign.Centre, 0, 0.001f, 0.5f, UiTheme.CoralDark);
            const float w = 0.270f, y = -0.0260f;
            if (Share >= 0) { shown = Math.Max(shown, Math.Clamp(Share, 0, 1)); p.Gauge(0, y, w, 0.0125f, Math.Max(0.04f, shown), UiTheme.Teal); }
            else
            {
                shown = 0;
                // Nobody knows how long: five drops that bob one after the other.
                for (int i = 0; i < 5; i++) { float up = MathF.Max(0, MathF.Sin(time * 4 - i * 0.7f)), size = 0.0075f + 0.0045f * up; p.Panel((i - 2) * 0.0230f, y + 0.0045f * up, size, size, UiTheme.Mix(UiTheme.TealDark, UiTheme.Teal, up), size / 2); }
            }
            string say = !string.IsNullOrEmpty(Doing) ? Doing : pastime[(int)(MathF.Max(0, since) / 2.6f) % pastime.Length];
            p.FitText(say, 0, -0.0640f, 0.0165f, UiTheme.Bone, Width - 0.02f, UiFont.Bold, UiAlign.Centre);
        }
    }
}
