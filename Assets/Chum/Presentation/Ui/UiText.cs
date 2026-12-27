using System;
using System.Collections.Generic;

namespace Chum.Presentation
{
    /// <summary>Measuring and breaking text. Sizes are cap heights in metres, because that is what you can hold a ruler to.</summary>
    public static class UiText
    {
        /// <summary>Baseline to baseline, in cap heights.</summary>
        public const float LineStep = 1.75f;
        const char Ellipsis = '\u2026';

        public struct Line { public int Start, Count; public float Width; public bool Cut; /* ends in an ellipsis */ }

        public static float Width(UiFontAtlas atlas, UiFont font, float cap, string text) => string.IsNullOrEmpty(text) ? 0 : Width(atlas, font, cap, text, 0, text.Length);

        public static float Width(UiFontAtlas atlas, UiFont font, float cap, string text, int start, int count)
        {
            var face = atlas.Of(font);
            float em = cap / face.CapHeight, w = 0;
            for (int i = start; i < start + count; i++)
            {
                var g = atlas.Find(font, text[i], out float s);
                w += g.Advance * s;
                if (i > start) w += face.Kerning(text[i - 1], text[i]);
            }
            return w * em;
        }

        /// <summary>
        /// Breaks text into lines no wider than maxWidth (0 = no limit). Lines break at spaces and after hyphens, at '\n', and
        /// inside a word only when the word alone is too wide. What does not fit in maxLines ends in an ellipsis.
        /// </summary>
        public static void Break(UiFontAtlas atlas, UiFont font, float cap, string text, float maxWidth, int maxLines, List<Line> lines)
        {
            lines.Clear();
            if (string.IsNullOrEmpty(text)) return;
            int start = 0;
            while (start < text.Length)
            {
                if (lines.Count == maxLines - 1) { lines.Add(LastLine(atlas, font, cap, text, start, maxWidth)); return; }
                int end = start, breakAt = -1; float w = 0, widthAtBreak = 0;
                var face = atlas.Of(font); float em = cap / face.CapHeight;
                bool hardBreak = false;
                while (end < text.Length)
                {
                    char c = text[end];
                    if (c == '\n') { hardBreak = true; break; }
                    if (c == ' ') { breakAt = end; widthAtBreak = w; }
                    var g = atlas.Find(font, c, out float s);
                    float step = (g.Advance * s + (end > start ? face.Kerning(text[end - 1], c) : 0)) * em;
                    if (maxWidth > 0 && w + step > maxWidth && c != ' ' && end > start) break;
                    w += step; end++;
                    if (c == '-' && end < text.Length) { breakAt = end; widthAtBreak = w; }
                }
                if (hardBreak || end >= text.Length) { lines.Add(new Line { Start = start, Count = end - start, Width = w }); start = end + (hardBreak ? 1 : 0); continue; }
                if (breakAt > start) { end = breakAt; w = widthAtBreak; }
                lines.Add(new Line { Start = start, Count = end - start, Width = w });
                start = end;
                while (start < text.Length && text[start] == ' ') start++;
            }
        }

        static Line LastLine(UiFontAtlas atlas, UiFont font, float cap, string text, int start, float maxWidth)
        {
            int stop = text.IndexOf('\n', start), all = (stop < 0 ? text.Length : stop) - start;
            float full = Width(atlas, font, cap, text, start, all);
            if (stop < 0 && (maxWidth <= 0 || full <= maxWidth)) return new Line { Start = start, Count = all, Width = full };
            float dots = Width(atlas, font, cap, "\u2026");
            int n = all;
            while (n > 0 && Width(atlas, font, cap, text, start, n) + dots > maxWidth && maxWidth > 0) n--;
            while (n > 0 && (text[start + n - 1] == ' ' || text[start + n - 1] == ',' || text[start + n - 1] == '.')) n--;
            return new Line { Start = start, Count = n, Width = Width(atlas, font, cap, text, start, n) + dots, Cut = true };
        }

        /// <summary>Height of a block of lines, from the top of the capitals to the last baseline.</summary>
        public static float BlockHeight(float cap, int lines) => lines <= 0 ? 0 : cap * (1 + (lines - 1) * LineStep);

        /// <summary>The largest cap height up to cap at which the text fits the width, but never below minCap (then it gets an ellipsis).</summary>
        public static float FitCap(UiFontAtlas atlas, UiFont font, float cap, float minCap, string text, float maxWidth)
        {
            float w = Width(atlas, font, cap, text);
            return w <= maxWidth || w <= 0 ? cap : Math.Max(minCap, cap * maxWidth / w * 0.998f); // exactly as wide as the room is a hair too wide for whoever cuts it
        }

        internal static char DotsChar => Ellipsis;
    }
}
