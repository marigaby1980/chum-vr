using System;
using Chum.Core;

namespace Chum.Presentation
{
    public enum FloatLevel : byte { Buoyant, Steady, Heavy, Anchor }

    /// <summary>What a load does to you in the water, in words and as a gauge.</summary>
    public static class FloatGauge
    {
        public const float SteadyFrom = 8, HeavyFrom = 16, AnchorFrom = 26, GaugeEnd = 34;

        public static FloatLevel Of(float kg) => kg < SteadyFrom ? FloatLevel.Buoyant : kg < HeavyFrom ? FloatLevel.Steady : kg < AnchorFrom ? FloatLevel.Heavy : FloatLevel.Anchor;
        public static string Name(FloatLevel l) => l == FloatLevel.Buoyant ? "Buoyant" : l == FloatLevel.Steady ? "Steady" : l == FloatLevel.Heavy ? "Heavy" : "Anchor";
        public static uint Color(FloatLevel l) => l == FloatLevel.Buoyant ? UiTheme.Teal : l == FloatLevel.Steady ? UiTheme.Water : l == FloatLevel.Heavy ? UiTheme.Gold : UiTheme.Coral;

        static string Meaning(FloatLevel l)
        {
            switch (l)
            {
                case FloatLevel.Buoyant: return "You bob like a cork.";
                case FloatLevel.Steady: return "You float. Leaping out takes a good slap.";
                case FloatLevel.Heavy: return "Low in the water. Your leap is short.";
                default: return "You sink. Drop something first.";
            }
        }

        public static float BreachSpeed(float kg, float bonus) => Math.Max(Tuning.BreachSpeedMin, Tuning.BreachSpeed - Tuning.BreachSpeedPerKg * Math.Max(0, kg)) + bonus;

        /// <summary>preview is the load after dropping in what you are holding; pass the same value when there is nothing to preview.</summary>
        public static void Draw(UiPainter p, float left, float top, float w, float kg, float preview, float breachBonus)
        {
            bool previewing = Math.Abs(preview - kg) > 0.05f;
            var level = Of(preview); uint color = Color(level);
            float y = top - 0.0075f;
            p.Icon("icon_weight", left + 0.009f, y, 0.0185f, color);
            p.Text(Name(level), left + 0.0235f, y, 0.0135f, color, UiFont.Title);
            float right = left + w;
            if (previewing)
            {
                string to = UiPainter.Kilos(preview); float tw = p.Width(to, UiTheme.Strong, UiFont.Bold);
                p.Text(to, right, y, UiTheme.Strong, UiTheme.Bone, UiFont.Bold, UiAlign.Right);
                p.Text("\u00BB", right - tw - 0.0105f, y, UiTheme.Strong, UiTheme.Muted, UiFont.Bold, UiAlign.Centre);
                p.Text(kg.ToString(kg >= 9.95f ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture), right - tw - 0.0195f, y, UiTheme.Strong, UiTheme.Muted, UiFont.Bold, UiAlign.Right);
            }
            else p.Text(UiPainter.Kilos(kg), right, y, UiTheme.Strong, UiTheme.Bone, UiFont.Bold, UiAlign.Right);

            y -= 0.0235f;
            const float h = 0.0125f, gap = 0.0022f;
            float from = 0; float[] ends = zones;
            for (int i = 0; i < ends.Length; i++)
            {
                float x0 = left + w * from / GaugeEnd + (i > 0 ? gap / 2 : 0), x1 = left + w * ends[i] / GaugeEnd - (i < ends.Length - 1 ? gap / 2 : 0), zw = x1 - x0, cx = (x0 + x1) / 2;
                uint c = Color((FloatLevel)i);
                p.Panel(cx, y, zw, h, UiTheme.Mix(UiTheme.SlateDeep, c, 0.16f), 0.003f);
                Fill(p, x0, zw, y, h, from, ends[i], Math.Min(kg, preview), c);
                if (previewing) Fill(p, x0, zw, y, h * 0.55f, from, ends[i], Math.Max(kg, preview), preview > kg ? UiTheme.Alpha(c, 0.55f) : UiTheme.Alpha(UiTheme.Muted, 0.5f), Math.Min(kg, preview));
                from = ends[i];
            }
            float mx = left + w * Math.Min(preview, GaugeEnd) / GaugeEnd;
            p.Panel(mx, y, 0.0036f, h + 0.0085f, UiTheme.Bone, 0.0018f, 0, 0, 0, 0, 0.0008f);

            y -= h / 2 + 0.0115f;
            p.Paragraph(Meaning(level), left, y, w, UiTheme.Small, UiTheme.Muted, 2);
            y -= UiText.BlockHeight(UiTheme.Small, 2) + 0.0135f;
            float share = BreachSpeed(preview, breachBonus) / Tuning.BreachSpeed;
            p.Text("Leap out", left, y, UiTheme.Small, UiTheme.Muted, UiFont.Bold);
            float bx = left + 0.069f, bw = w - 0.069f - 0.044f;
            p.Bar(bx + bw / 2, y, bw, 0.0062f, Math.Min(1, share), color, UiTheme.SlateDeep);
            p.Text(((int)(share * 100 + 0.5f)) + "%", right, y, UiTheme.Small, UiTheme.Bone, UiFont.Bold, UiAlign.Right);
        }

        static readonly float[] zones = { SteadyFrom, HeavyFrom, AnchorFrom, GaugeEnd };

        static void Fill(UiPainter p, float x0, float zoneW, float y, float h, float from, float to, float value, uint color, float start = 0)
        {
            float a = Math.Clamp((start - from) / (to - from), 0, 1), b = Math.Clamp((value - from) / (to - from), 0, 1);
            if (b - a < 0.004f) return;
            p.Panel(x0 + zoneW * (a + b) / 2, y, zoneW * (b - a), h, color, 0.003f, 0, 0, 0, 0, 0.0004f);
        }
    }
}
