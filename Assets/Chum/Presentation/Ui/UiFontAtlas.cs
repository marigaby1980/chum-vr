using System;
using System.Collections.Generic;
using System.Text;

namespace Chum.Presentation
{
    /// <summary>
    /// Where every glyph and icon sits in ui_atlas.png and how wide it is. Baked by Tools/uiatlas/build_atlas.py into
    /// ui_metrics.bytes; lengths are in ems with y up from the baseline, texture coordinates have v up.
    /// </summary>
    public sealed class UiFontAtlas
    {
        public struct Glyph
        {
            public float Advance;
            public float X0, Y0, X1, Y1;    // quad, distance ramp included; empty for a space
            public float U0, V0, U1, V1;
            public bool HasShape => X1 > X0;
        }

        public struct IconRect { public float U0, V0, U1, V1; }

        public sealed class Face
        {
            public float CapHeight, XHeight, Ascent, LineHeight;
            readonly Glyph[] low = new Glyph[256];
            readonly bool[] hasLow = new bool[256];
            readonly Dictionary<char, Glyph> high = new Dictionary<char, Glyph>();
            readonly Dictionary<int, float> kerning = new Dictionary<int, float>();

            internal void Add(char c, in Glyph g) { if (c < 256) { low[c] = g; hasLow[c] = true; } else high[c] = g; }
            internal void AddKerning(char a, char b, float k) => kerning[(a << 16) | b] = k;
            public bool TryGet(char c, out Glyph g)
            {
                if (c < 256) { g = low[c]; return hasLow[c]; }
                return high.TryGetValue(c, out g);
            }
            public float Kerning(char a, char b) => kerning.TryGetValue((a << 16) | b, out var k) ? k : 0;
        }

        readonly Face[] faces;
        readonly Dictionary<string, IconRect> icons = new Dictionary<string, IconRect>();

        /// <summary>How much further than the icon itself its quad reaches on each side, as a share of the icon's size.</summary>
        public float IconMargin { get; }
        public IReadOnlyCollection<string> IconNames => icons.Keys;

        public UiFontAtlas(byte[] data)
        {
            var r = new Reader(data);
            if (r.Byte() != 'C' || r.Byte() != 'U' || r.Byte() != 'I' || r.Byte() != '1') throw new FormatException("ui_metrics.bytes is not a CHUM interface atlas; run Tools/uiatlas/build_atlas.py");
            r.UShort(); r.UShort(); // atlas size and spread, for tools
            faces = new Face[r.Byte()];
            for (int f = 0; f < faces.Length; f++)
            {
                var face = faces[f] = new Face();
                r.Float(); // em size in atlas pixels, for tools
                face.CapHeight = r.Float(); face.XHeight = r.Float(); face.Ascent = r.Float(); face.LineHeight = r.Float();
                int n = r.UShort();
                for (int i = 0; i < n; i++)
                {
                    char c = (char)r.UShort();
                    var g = new Glyph { Advance = r.Float(), X0 = r.Float(), Y0 = r.Float(), X1 = r.Float(), Y1 = r.Float(), U0 = r.Float(), V0 = r.Float(), U1 = r.Float(), V1 = r.Float() };
                    face.Add(c, g);
                }
                n = r.UShort();
                for (int i = 0; i < n; i++) { char a = (char)r.UShort(), b = (char)r.UShort(); face.AddKerning(a, b, r.Float()); }
            }
            int count = r.UShort();
            IconMargin = r.Float();
            for (int i = 0; i < count; i++)
            {
                string name = r.Text(r.Byte());
                icons[name] = new IconRect { U0 = r.Float(), V0 = r.Float(), U1 = r.Float(), V1 = r.Float() };
            }
        }

        public Face Of(UiFont font) => faces[Math.Min((int)font, faces.Length - 1)];

        public bool TryIcon(string name, out IconRect rect)
        {
            if (name != null && icons.TryGetValue(name, out rect)) return true;
            rect = default; return false;
        }

        /// <summary>A drawable glyph whatever the character: other faces help out, and what nobody has becomes a question mark.</summary>
        public Glyph Find(UiFont font, char c, out float scale)
        {
            var face = Of(font);
            scale = 1;
            if (face.TryGet(c, out var g)) return g;
            for (int i = 0; i < faces.Length; i++)
                if (faces[i].TryGet(c, out g)) { scale = face.CapHeight / faces[i].CapHeight; return g; }
            face.TryGet('?', out g);
            return g;
        }

        struct Reader
        {
            readonly byte[] d; int p;
            public Reader(byte[] data) { d = data ?? throw new ArgumentNullException(nameof(data)); p = 0; }
            public byte Byte() => d[p++];
            public ushort UShort() { p += 2; return (ushort)(d[p - 2] | d[p - 1] << 8); }
            public float Float() { p += 4; return BitConverter.Int32BitsToSingle(d[p - 4] | d[p - 3] << 8 | d[p - 2] << 16 | d[p - 1] << 24); }
            public string Text(int n) { p += n; return Encoding.UTF8.GetString(d, p - n, n); }
        }
    }
}
