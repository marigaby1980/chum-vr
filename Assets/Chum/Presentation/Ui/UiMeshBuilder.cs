using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// Turns a board's draw list into one mesh. What the Chum/Ui shader makes of a vertex (p = Local.xy, h = Local.zw, px = metres per
    /// screen pixel, all distances in metres, d negative inside):
    ///   0 panel  d = rounded box(p, h, Shape.x). Fill inside, Edge within Shape.y of the outline, halo outside it:
    ///            Edge.a * Shape.z * exp(-d / HaloFalloff).
    ///   1 glyph, 2 icon   coverage = saturate((tex - 0.5) / fwidth(tex) + 0.5) in Fill; Shape.z above 0 adds a halo in Edge where the
    ///            texture is below 0.5: Shape.z * smoothstep(0.05, 0.45, tex).
    ///   3 ring   d = abs(length(p) - (h.x - Shape.y / 2)) - Shape.y / 2. Fill clockwise from 12 o'clock up to Atlas.z, Edge for the rest.
    ///   4 bar    d as for a panel. Fill where p.x is left of the Atlas.z share of the width, Edge for the rest.
    /// A panel may be turned: Spin, radians, anticlockwise. Everything is anti-aliased with saturate(0.5 - d / px). Atlas.w holds UiState bits; only Pulse needs the shader (it breathes).
    /// </summary>
    public sealed class UiMeshBuilder
    {
        public const float HaloFalloff = 0.0045f, HaloReach = 0.024f;
        const float Slack = 0.0012f; // room for anti-aliasing outside the outline

        static readonly float[] linear = BuildLinear();
        readonly UiFontAtlas atlas;
        readonly List<UiText.Line> lines = new List<UiText.Line>();

        public UiMeshBuilder(UiFontAtlas atlas) { this.atlas = atlas ?? throw new ArgumentNullException(nameof(atlas)); }

        static float[] BuildLinear()
        {
            var t = new float[256];
            for (int i = 0; i < 256; i++) { float c = i / 255f; t[i] = c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f); }
            return t;
        }

        /// <summary>0xAARRGGBB sRGB to linear RGBA with straight alpha.</summary>
        public static Vector4 Linear(uint c) => new Vector4(linear[(c >> 16) & 255], linear[(c >> 8) & 255], linear[c & 255], (c >> 24) / 255f);

        public void Build(UiDrawList list, UiMeshData mesh)
        {
            mesh.VertexCount = 0; mesh.IndexCount = 0;
            var all = list.Elements;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i];
                switch (e.Kind)
                {
                    case UiKind.Panel: Panel(mesh, e, 0, e.Border, 0); break;
                    case UiKind.Bar: Panel(mesh, e, 4, 0, Math.Clamp(e.Value, 0, 1)); break;
                    case UiKind.Ring: Panel(mesh, e, 3, e.Border, Math.Clamp(e.Value, 0, 1)); break;
                    case UiKind.Icon: Icon(mesh, e); break;
                    case UiKind.Text: Text(mesh, e); break;
                }
            }
        }

        static void Panel(UiMeshData m, in UiElement e, float shape, float border, float value)
        {
            float hw = e.W / 2, hh = e.H / 2, pad = Slack + (e.Glow > 0 ? HaloReach : 0);
            if (hw <= 0 || hh <= 0) return;
            if (e.Color >> 24 == 0 && (e.BorderColor >> 24 == 0 || (border <= 0 && e.Glow <= 0))) return; // only a target
            var top = Linear(e.Color); var bottom = e.ColorBottom == 0 ? top : Linear(e.ColorBottom);
            var edge = Linear(e.BorderColor);
            // The gradient belongs to the panel, so work out what it would be at the corners of the padded quad.
            float stretch = pad / e.H; var above = top + (top - bottom) * stretch; var below = bottom + (bottom - top) * stretch;
            above = Vector4.Clamp(above, Vector4.Zero, Vector4.One); below = Vector4.Clamp(below, Vector4.Zero, Vector4.One);
            Quad(m, e.X, e.Y, -e.Depth, hw + pad, hh + pad, new Vector2(hw, hh), new Vector4(e.Radius, border, e.Glow, shape), new Vector4(0, 0, 0, 0), value, (float)e.State, below, above, edge, e.Spin);
        }

        void Icon(UiMeshData m, in UiElement e)
        {
            if (!atlas.TryIcon(e.Icon, out var r)) return;
            float grow = 1 + 2 * atlas.IconMargin, hw = e.W / 2 * grow, hh = e.H / 2 * grow;
            var fill = Linear(e.Color);
            Quad(m, e.X, e.Y, -e.Depth, hw, hh, new Vector2(hw, hh), new Vector4(0, 0, e.Glow, 2), new Vector4(r.U0, r.V0, r.U1, r.V1), 0, (float)e.State, fill, fill, Linear(e.BorderColor));
        }

        void Text(UiMeshData m, in UiElement e)
        {
            if (string.IsNullOrEmpty(e.Text) || e.TextSize <= 0) return;
            int maxLines = !e.Wrap ? 1 : e.H > 0 ? Math.Max(1, (int)((e.H / e.TextSize - 1) / UiText.LineStep + 1.001f)) : int.MaxValue;
            UiText.Break(atlas, e.Font, e.TextSize, e.Text, e.W, maxLines, lines);
            var face = atlas.Of(e.Font);
            float em = e.TextSize / face.CapHeight, step = e.TextSize * UiText.LineStep;
            float y = e.Y + UiText.BlockHeight(e.TextSize, lines.Count) / 2 - e.TextSize; // first baseline
            var fill = Linear(e.Color); var edge = Linear(e.BorderColor); var shape = new Vector4(0, 0, e.Glow, 1);
            for (int l = 0; l < lines.Count; l++, y -= step)
            {
                var line = lines[l];
                float x = e.Align == UiAlign.Left ? e.X - e.W / 2 : e.Align == UiAlign.Right ? e.X + e.W / 2 - line.Width : e.X - line.Width / 2;
                for (int i = 0; i <= line.Count; i++)
                {
                    char c;
                    if (i < line.Count) c = e.Text[line.Start + i]; else if (line.Cut) c = UiText.DotsChar; else break;
                    if (i > 0 && i < line.Count) x += face.Kerning(e.Text[line.Start + i - 1], c) * em;
                    var g = atlas.Find(e.Font, c, out float s);
                    float k = em * s;
                    if (g.HasShape)
                    {
                        float hw = (g.X1 - g.X0) / 2 * k, hh = (g.Y1 - g.Y0) / 2 * k;
                        Quad(m, x + g.X0 * k + hw, y + g.Y0 * k + hh, -e.Depth, hw, hh, new Vector2(hw, hh), shape, new Vector4(g.U0, g.V0, g.U1, g.V1), 0, (float)e.State, fill, fill, edge);
                    }
                    x += g.Advance * k;
                }
            }
        }

        static void Quad(UiMeshData m, float x, float y, float z, float hw, float hh, Vector2 half, Vector4 shape, Vector4 uv, float value, float state, Vector4 below, Vector4 above, Vector4 edge, float spin = 0)
        {
            int v = m.VertexCount, n = m.IndexCount;
            if (v + 4 > m.Vertices.Length) Array.Resize(ref m.Vertices, Math.Max(256, m.Vertices.Length * 2));
            if (n + 6 > m.Indices.Length) Array.Resize(ref m.Indices, Math.Max(384, m.Indices.Length * 2));
            float cos = spin == 0 ? 1 : MathF.Cos(spin), sin = spin == 0 ? 0 : MathF.Sin(spin);
            bool textured = shape.W == 1 || shape.W == 2;
            for (int i = 0; i < 4; i++)
            {
                float sx = i == 1 || i == 2 ? 1 : -1, sy = i >= 2 ? 1 : -1; // bottom left, bottom right, top right, top left
                ref var o = ref m.Vertices[v + i];
                o.Position = new Vector3(x + sx * hw * cos - sy * hh * sin, y + sx * hw * sin + sy * hh * cos, z);
                o.Local = new Vector4(sx * hw, sy * hh, half.X, half.Y);
                o.Shape = shape;
                o.Atlas = textured ? new Vector4(sx < 0 ? uv.X : uv.Z, sy < 0 ? uv.Y : uv.W, 0, state) : new Vector4(0, 0, value, state);
                o.Fill = sy < 0 ? below : above;
                o.Edge = edge;
            }
            // Clockwise as seen by the reader, who looks along +Z at a left-handed board.
            var idx = m.Indices;
            idx[n] = v; idx[n + 1] = v + 3; idx[n + 2] = v + 2; idx[n + 3] = v; idx[n + 4] = v + 2; idx[n + 5] = v + 1;
            m.VertexCount = v + 4; m.IndexCount = n + 6;
        }
    }
}
