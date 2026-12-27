using System;
using System.Globalization;
using Chum.Core;

namespace Chum.Presentation
{
    public enum FloatLevel : byte { Buoyant, Steady, Heavy, Anchor }

    /// <summary>What a load does to you in the water. One question has to be answered at a glance: can I still leap out?</summary>
    public static class FloatGauge
    {
        public const float SteadyFrom = 8, HeavyFrom = 16, AnchorFrom = 26;
        const float ScaleEnd = 34; // it grows with the load, so that the pointer never runs off the scale
        const string Limit = "/ 26 kg";
        static readonly float[] ends = { SteadyFrom, HeavyFrom, AnchorFrom };

        public static FloatLevel Of(float kg) => kg < SteadyFrom ? FloatLevel.Buoyant : kg < HeavyFrom ? FloatLevel.Steady : kg < AnchorFrom ? FloatLevel.Heavy : FloatLevel.Anchor;
        public static string Name(FloatLevel l) => l == FloatLevel.Buoyant ? "Buoyant" : l == FloatLevel.Steady ? "Steady" : l == FloatLevel.Heavy ? "Heavy" : "Anchor";
        public static uint Color(FloatLevel l) => l == FloatLevel.Buoyant ? UiTheme.Teal : l == FloatLevel.Steady ? UiTheme.Water : l == FloatLevel.Heavy ? UiTheme.Gold : UiTheme.Coral;

        public static float BreachSpeed(float kg, float bonus) => Math.Max(Tuning.BreachSpeedMin, Tuning.BreachSpeed - Tuning.BreachSpeedPerKg * Math.Max(0, kg)) + bonus;

        /// <summary>Metres that a full slap with both hands lifts you.</summary>
        public static float LeapHeight(float kg, float bonus) { float v = BreachSpeed(kg, bonus); return v * v / (2 * 9.81f); }

        /// <summary>What it takes to land on a raft: the leap you still have at the limit.</summary>
        public static float LeapOut => LeapHeight(AnchorFrom, 0);
        public static bool CanLeapOut(float kg, float bonus) => LeapHeight(kg, bonus) >= LeapOut - 1e-3f;

        /// <summary>without: the load if the thing under your hand were gone; the same as kg when there is nothing to compare.</summary>
        public static void Draw(UiPainter p, float left, float top, float w, float kg, float without, float bonus)
        {
            var level = Of(kg); uint color = Color(level); float right = left + w, leap = LeapHeight(kg, bonus), highest = LeapHeight(0, 0); bool can = CanLeapOut(kg, bonus);

            // How much, of how much.
            const float big = 0.0168f, small = 0.0105f; float y = top - 0.0082f;
            int whole = (int)MathF.Round(kg, MidpointRounding.AwayFromZero), limit = (int)AnchorFrom; // everything below reckons with the number that is written there
            string now = kg >= 9.95f ? UiPainter.Number(whole) : kg.ToString("0.0", CultureInfo.InvariantCulture); float lw = p.Width(Limit, small, UiFont.Bold) + 0.005f, nw = p.Width(now, big, UiFont.Bold);
            p.Text(Limit, right, y - (big - small) / 2, small, UiTheme.Muted, UiFont.Bold, UiAlign.Right);
            p.Text(now, right - lw, y, big, kg >= AnchorFrom ? UiTheme.Coral : UiTheme.Bone, UiFont.Bold, UiAlign.Right);
            p.Icon("icon_weight", left + 0.0095f, y, 0.0195f, color);
            p.FitText(Name(level), left + 0.0235f, y, 0.0145f, color, w - lw - nw - 0.0315f, UiFont.Title, UiAlign.Left, 0, 0.0095f);

            // Where that is on the scale. Zones you have not reached stay visible, the pointer stands on top of all of them.
            y = top - 0.0372f; const float h = 0.0120f, gap = 0.0016f; float end = MathF.Max(ScaleEnd, kg * 1.08f), from = 0;
            for (int i = 0; i < 4; i++)
            {
                float to = i < 3 ? ends[i] : end, x0 = left + w * from / end + (i > 0 ? gap / 2 : 0), x1 = left + w * to / end - (i < 3 ? gap / 2 : 0), fill = Math.Clamp((kg - from) / (to - from), 0, 1) * (x1 - x0); uint c = Color((FloatLevel)i);
                p.Panel((x0 + x1) / 2, y, x1 - x0, h, UiTheme.Mix(UiTheme.SlateDeep, c, 0.45f), 0.003f);
                if (fill > 0.001f) p.Panel(x0 + fill / 2, y, fill, h, c, 0.003f);
                from = to;
            }
            // The limit stands where the scale turns red, unless the pointer is just there.
            float edge = left + w * AnchorFrom / end; if (MathF.Abs(left + w * kg / end - edge) > 0.0150f) p.Text(UiPainter.Number(limit), edge, y + h / 2 + 0.0068f, 0.0076f, UiTheme.Bone, UiFont.Bold, UiAlign.Centre);
            float mx = left + w * kg / end, head = y + h / 2 + 0.0052f; const float turn = MathF.PI / 4;
            p.Panel(mx, y, 0.0064f, h + 0.0072f, UiTheme.Ink, 0.0020f); p.Panel(mx, head, 0.0112f, 0.0112f, UiTheme.Ink, 0.0016f, 0, 0, 0, 0, 0, 0, turn);
            p.Panel(mx, head, 0.0082f, 0.0082f, UiTheme.Bone, 0.0010f, 0, 0, 0, 0, 0, 0, turn); p.Panel(mx, y, 0.0032f, h + 0.0044f, UiTheme.Bone, 0.0010f);

            // The answer in words, and what to do about it.
            p.FitText(can ? "You can still leap out." : "Too heavy to leap out.", left, top - 0.0560f, 0.0108f, can ? UiTheme.Bone : UiTheme.Coral, w, UiFont.Bold);
            bool tells = kg - without >= 0.95f || (kg - without > 0.05f && Of(without) != level); // half a kilo more or less is no news
            string more = tells ? "Without this: " + UiPainter.Kilos(without) : kg >= AnchorFrom ? "Drop " + UiPainter.Number(Math.Max(1, whole - limit)) + " kg to float again." : UiPainter.Number(Math.Max(0, limit - whole)) + " kg to spare.";
            p.FitText(more, left, top - 0.0715f, UiTheme.Small, tells ? UiTheme.Bone : UiTheme.Muted, w, UiFont.Bold);

            // The same answer as a picture: does the bar reach the raft?
            y = top - 0.0888f; uint reach = !can ? UiTheme.Coral : leap < LeapOut * 1.35f ? UiTheme.Gold : UiTheme.Teal;
            p.Text("Leap height", left, y, UiTheme.Small, UiTheme.Bone, UiFont.Bold);
            p.Text(leap < 0.995f ? UiPainter.Number((int)(leap * 100 + 0.5f)) + " cm" : leap.ToString("0.0", CultureInfo.InvariantCulture) + " m", right, y, 0.0105f, reach, UiFont.Bold, UiAlign.Right);
            y = top - 0.1025f; float mark = left + w * LeapOut / highest;
            p.Gauge(left + w / 2, y, w, 0.0105f, leap / highest, reach);
            p.Panel(mark, y - 0.0022f, 0.0046f, 0.0150f, UiTheme.Ink, 0.0014f); p.Panel(mark, y - 0.0022f, 0.0022f, 0.0128f, UiTheme.Bone, 0.001f);
            y = top - 0.1175f; p.Icon("icon_raft", mark, y, 0.0150f, UiTheme.Bone); p.Text("onto a raft", mark + 0.0110f, y, UiTheme.Small, UiTheme.Muted, UiFont.Bold);
        }
    }
}
