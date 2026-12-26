using System;
using System.Collections.Generic;
using System.Globalization;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>What the player's hands are doing at a board. Filled in by whoever tracks the hands, read by the boards while they draw.</summary>
    public struct UiInput
    {
        public int Hover;           // action under a fingertip, 0 = none
        public int Press;           // action being pushed in
        public SlotRef HoverSlot;   // slot a hand is over
        public ItemStack Carrying;  // what that hand holds
        public float Time;          // seconds, for slow movement such as a turning model
    }

    /// <summary>
    /// The shared drawing vocabulary of all boards: recessed slots, chunky keys, chips, gauges. X and Y are centres unless a method
    /// says otherwise; everything is in metres.
    /// </summary>
    public sealed class UiPainter
    {
        public readonly UiFontAtlas Atlas;
        public UiDrawList List;
        public UiInput Input;
        readonly List<UiText.Line> lines = new List<UiText.Line>();

        public UiPainter(UiFontAtlas atlas) { Atlas = atlas; }

        public void Begin(UiDrawList list, float width, float height, in UiInput input) { List = list; Input = input; list.Begin(width, height); }

        /// <summary>The dripping title face is for big words. Below this cap height its drips turn into dirt, so the bold face takes over.</summary>
        public const float TitleFrom = 0.0175f;
        static UiFont Legible(UiFont font, float cap) => font == UiFont.Title && cap < TitleFrom ? UiFont.Bold : font;

        // ---------------------------------------------------------------- primitives

        public void Panel(float x, float y, float w, float h, uint color, float radius = 0.006f, float border = 0, uint rim = 0, uint bottom = 0, float glow = 0, float depth = 0, UiState state = 0)
            => List.Add(new UiElement { Kind = UiKind.Panel, X = x, Y = y, W = w, H = h, Color = color, ColorBottom = bottom, Radius = radius, Border = border, BorderColor = rim, Glow = glow, Depth = depth, State = state });

        /// <summary>One line. x is the edge or the middle that align refers to, y the middle of the capitals. maxWidth cuts with an ellipsis.</summary>
        public void Text(string text, float x, float y, float cap, uint color, UiFont font = UiFont.Body, UiAlign align = UiAlign.Left, float maxWidth = 0, float depth = 0, float halo = 0, uint haloColor = 0, UiState state = 0)
        {
            if (string.IsNullOrEmpty(text)) return;
            font = Legible(font, cap);
            float cx = maxWidth <= 0 || align == UiAlign.Centre ? x : align == UiAlign.Left ? x + maxWidth / 2 : x - maxWidth / 2;
            List.Add(new UiElement { Kind = UiKind.Text, Text = text, X = cx, Y = y, W = maxWidth, H = cap, TextSize = cap, Color = color, Font = font, Align = align, Depth = depth, Glow = halo, BorderColor = haloColor, State = state });
        }

        /// <summary>One line that shrinks to fit before it gives up and ends in an ellipsis.</summary>
        public void FitText(string text, float x, float y, float cap, uint color, float maxWidth, UiFont font = UiFont.Body, UiAlign align = UiAlign.Left, float depth = 0, float minCap = UiTheme.Small, UiState state = 0)
        {
            if (string.IsNullOrEmpty(text)) return;
            font = Legible(font, cap);
            Text(text, x, y, UiText.FitCap(Atlas, font, cap, Math.Min(cap, minCap), text, maxWidth), color, font, align, maxWidth, depth, 0, 0, state);
        }

        /// <summary>Wrapped text hanging from yTop. Returns the height it took.</summary>
        public float Paragraph(string text, float left, float yTop, float width, float cap, uint color, int maxLines, UiFont font = UiFont.Body, UiAlign align = UiAlign.Left, float depth = 0)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            font = Legible(font, cap);
            UiText.Break(Atlas, font, cap, text, width, maxLines, lines);
            float h = UiText.BlockHeight(cap, lines.Count);
            List.Add(new UiElement { Kind = UiKind.Text, Text = text, X = left + width / 2, Y = yTop - h / 2, W = width, H = h, TextSize = cap, Color = color, Font = font, Align = align, Wrap = true, Depth = depth });
            return h;
        }

        public float Width(string text, float cap, UiFont font = UiFont.Body) => UiText.Width(Atlas, Legible(font, cap), cap, text);

        public void Icon(string icon, float x, float y, float size, uint color, float depth = 0, float halo = 0, uint haloColor = 0, UiState state = 0)
            => List.Add(new UiElement { Kind = UiKind.Icon, Icon = icon, X = x, Y = y, W = size, H = size, Color = color, Depth = depth, Glow = halo, BorderColor = haloColor, State = state });

        public void Bar(float x, float y, float w, float h, float value, uint color, uint rest, float depth = 0, UiState state = 0)
            => List.Add(new UiElement { Kind = UiKind.Bar, X = x, Y = y, W = w, H = h, Value = value, Color = color, BorderColor = rest, Radius = h / 2, Depth = depth, State = state });

        public void Ring(float x, float y, float radius, float thickness, float value, uint color, uint rest, float depth = 0, UiState state = 0)
            => List.Add(new UiElement { Kind = UiKind.Ring, X = x, Y = y, W = radius * 2, H = radius * 2, Border = thickness, Value = value, Color = color, BorderColor = rest, Depth = depth, State = state });

        /// <summary>A 3D item resting half inside the board. Dark ones are drawn as a silhouette (UiState.Disabled).</summary>
        public void Model(ItemId item, float x, float y, float size, float depth = 0.012f, float spin = 0, UiState state = 0)
            => List.Add(new UiElement { Kind = UiKind.Model, Item = item, X = x, Y = y, W = size, H = size, Depth = depth, Spin = spin, State = state });

        public void Model(string model, float x, float y, float size, float depth = 0.012f, float spin = 0, UiState state = 0)
            => List.Add(new UiElement { Kind = UiKind.Model, ModelName = model, X = x, Y = y, W = size, H = size, Depth = depth, Spin = spin, State = state });

        /// <summary>An invisible target, for things that are drawn in several pieces.</summary>
        public void Target(int action, float x, float y, float w, float h, bool enabled = true)
            => List.Add(new UiElement { Kind = UiKind.Panel, X = x, Y = y, W = w, H = h, Action = action, State = enabled ? 0 : UiState.Disabled });

        // ---------------------------------------------------------------- composed pieces

        public bool Hovering(int action) => action != 0 && Input.Hover == action;
        public bool Pressing(int action) => action != 0 && Input.Press == action;
        public bool Hovering(in SlotRef slot) => slot.Area != SlotArea.None && Input.HoverSlot.Equals(slot);

        /// <summary>The slate a board is written on.</summary>
        public void Slate(float w, float h) => Panel(0, 0, w, h, UiTheme.SlateTop, 0.012f, 0, 0, UiTheme.Slate);

        /// <summary>
        /// A chunky key that really goes down. It stands on a darker lip, lifts its colour under a fingertip and sinks onto the lip when pushed.
        /// </summary>
        public void Key(int action, float x, float y, float w, float h, string label, uint color, string icon = null, bool enabled = true, bool selected = false, float cap = UiTheme.Strong, UiFont font = UiFont.Bold, float radius = 0.008f)
        {
            font = Legible(font, cap);
            bool hover = enabled && Hovering(action), press = enabled && Pressing(action);
            uint face = enabled ? color : UiTheme.SlotTop;
            if (press) face = UiTheme.Darker(face, 0.12f); else if (hover) face = UiTheme.Lighter(face, 0.18f);
            const float lip = 0.0045f;
            float faceH = h - lip, fy = y + lip / 2 - (press ? lip * 0.8f : 0);
            Panel(x, y - lip / 2, w, faceH, enabled ? UiTheme.Darker(color, 0.52f) : UiTheme.SlateDeep, radius);
            float glow = hover ? 0.55f : selected ? 0.4f : 0;
            Panel(x, fy, w, faceH, UiTheme.Lighter(face, enabled ? 0.12f : 0), radius, selected ? 0.0022f : 0, selected ? UiTheme.Bone : color, enabled ? UiTheme.Darker(face, 0.08f) : face, glow, press ? 0 : 0.001f);
            uint ink = enabled ? UiTheme.On(face) : UiTheme.Faint;
            float iconSize = icon == null ? 0 : Math.Min(faceH * 0.62f, cap * 2.3f), gap = icon != null && !string.IsNullOrEmpty(label) ? cap * 0.75f : 0;
            float room = w - iconSize - gap - 0.014f;
            float size = string.IsNullOrEmpty(label) ? cap : UiText.FitCap(Atlas, font, cap, Math.Min(cap, UiTheme.Small), label, room);
            float textW = string.IsNullOrEmpty(label) ? 0 : Math.Min(room, Width(label, size, font)), left = x - (iconSize + gap + textW) / 2, d = press ? 0 : 0.0015f;
            if (icon != null) Icon(icon, left + iconSize / 2, fy, iconSize, ink, d);
            if (textW > 0) Text(label, left + iconSize + gap, fy, size, ink, font, UiAlign.Left, room + 0.002f, d);
            Target(action, x, y, w, h, enabled);
        }

        /// <summary>A small rounded label. x is its left edge; returns its width.</summary>
        public float Chip(float left, float y, string text, uint color, uint ink, string icon = null, float cap = UiTheme.Small, UiFont font = UiFont.Bold)
        {
            float h = cap * 2.1f, pad = cap * 0.8f, iconSize = icon == null ? 0 : cap * 1.55f, gap = icon == null || string.IsNullOrEmpty(text) ? 0 : cap * 0.45f;
            float w = pad * 2 + iconSize + gap + Width(text, cap, font);
            Panel(left + w / 2, y, w, h, color, h / 2);
            if (icon != null) Icon(icon, left + pad + iconSize / 2, y, iconSize, ink);
            Text(text, left + pad + iconSize + gap, y, cap, ink, font);
            return w;
        }

        /// <summary>A pocket: recessed, with whatever is in it, its count and its wear.</summary>
        public void Slot(in SlotRef slot, in ItemStack stack, float x, float y, float size, string emptyLabel = null, string emptyIcon = null, bool open = true)
        {
            bool hover = open && Hovering(slot), wanted = hover && !Input.Carrying.IsEmpty;
            uint rim = wanted ? UiTheme.Gold : hover ? UiTheme.Teal : UiTheme.SlotRim;
            Panel(x, y, size, size, hover ? UiTheme.Slot : UiTheme.SlotTop, 0.0075f, hover ? 0.0018f : 0.0009f, rim, hover ? UiTheme.SlotLit : UiTheme.Slot, hover ? 0.5f : 0);
            if (stack.IsEmpty)
            {
                if (emptyIcon != null) Icon(emptyIcon, x, y + (emptyLabel == null ? 0 : size * 0.12f), size * 0.36f, UiTheme.Alpha(UiTheme.Faint, 0.75f));
                if (emptyLabel != null) FitText(emptyLabel, x, emptyIcon == null ? y : y - size * 0.27f, UiTheme.Small, UiTheme.Faint, size - 0.006f, UiFont.Bold, UiAlign.Centre, 0, 0.0075f);
            }
            else StackIn(stack, x, y, size, hover);
            if (open) List.Add(new UiElement { Kind = UiKind.Panel, X = x, Y = y, W = size + 0.006f, H = size + 0.006f, Slot = slot });
        }

        public void StackIn(in ItemStack stack, float x, float y, float size, bool lifted = false)
        {
            Model(stack.Id, x, y + size * 0.03f, size * (lifted ? 0.84f : 0.76f), lifted ? 0.022f : 0.012f, 0);
            var def = ItemTable.Get(stack.Id);
            const float front = 0.027f; // in front of the model, or the model would cover it
            if (def != null && def.MaxDurability > 0)
            {
                float left = stack.Durability / 1000f;
                if (left < 0.995f) Bar(x, y - size / 2 + 0.0065f, size * 0.72f, 0.0042f, left, UiTheme.Wear(left), UiTheme.Alpha(UiTheme.SlateDeep, 0.9f), front);
            }
            if (stack.Count > 1)
            {
                string n = Number(stack.Count);
                float cap = UiTheme.Small, w = Math.Max(0.017f, Width(n, cap, UiFont.Bold) + 0.0085f);
                float bx = x + size / 2 - w / 2 - 0.0012f, by = y - size / 2 + 0.0098f;
                Panel(bx, by, w, 0.0168f, UiTheme.Alpha(UiTheme.SlateDeep, 0.92f), 0.0055f, 0, 0, 0, 0, front);
                Text(n, bx, by, cap, UiTheme.Bone, UiFont.Bold, UiAlign.Centre, 0, front);
            }
        }

        /// <summary>A row of stitches, the way closed pockets and seams are drawn.</summary>
        public void Stitches(float x0, float x1, float y, uint color, float length = 0.006f, float gap = 0.0055f, float thickness = 0.0016f)
        {
            int n = Math.Max(1, (int)((x1 - x0 + gap) / (length + gap)));
            float step = (x1 - x0 + gap) / n;
            for (int i = 0; i < n; i++) Panel(x0 + step * i + (step - gap) / 2, y, step - gap, thickness, color, thickness / 2);
        }

        // ---------------------------------------------------------------- words and numbers

        static readonly string[] small = MakeSmall();
        static string[] MakeSmall() { var s = new string[100]; for (int i = 0; i < s.Length; i++) s[i] = i.ToString(CultureInfo.InvariantCulture); return s; }

        /// <summary>Without allocating for the numbers that change all the time.</summary>
        public static string Number(int n) => n >= 0 && n < small.Length ? small[n] : n.ToString(CultureInfo.InvariantCulture);

        public static string Kilos(float kg) => kg.ToString(kg >= 9.95f ? "0" : "0.0", CultureInfo.InvariantCulture) + " kg";

        public static string Clock(double seconds) { int s = (int)Math.Max(0, seconds); return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}"; }
    }

    /// <summary>Finds what a fingertip or a hand is over. Later elements lie on top.</summary>
    public static class UiHit
    {
        public static bool Action(UiDrawList list, float x, float y, float margin, out int action, out bool enabled)
        {
            float best = float.MaxValue; action = 0; enabled = false;
            var all = list.Elements;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var e = all[i];
                if (e.Action == 0) continue;
                float dx = Math.Max(0, Math.Abs(x - e.X) - e.W / 2), dy = Math.Max(0, Math.Abs(y - e.Y) - e.H / 2), d = dx * dx + dy * dy;
                if (d < best && d <= margin * margin) { best = d; action = e.Action; enabled = (e.State & UiState.Disabled) == 0; if (d == 0) return true; }
            }
            return action != 0;
        }

        public static bool Slot(UiDrawList list, float x, float y, float margin, out SlotRef slot)
        {
            float best = margin * margin; slot = default; bool found = false;
            var all = list.Elements;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                if (e.Slot.Area == SlotArea.None) continue;
                float dx = Math.Max(0, Math.Abs(x - e.X) - e.W / 2), dy = Math.Max(0, Math.Abs(y - e.Y) - e.H / 2), d = dx * dx + dy * dy;
                // Between two pockets the nearer middle wins.
                float tie = ((x - e.X) * (x - e.X) + (y - e.Y) * (y - e.Y)) * 1e-3f;
                if (d + tie < best) { best = d + tie; slot = e.Slot; found = true; }
            }
            return found;
        }
    }
}
