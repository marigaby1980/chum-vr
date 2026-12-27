using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using Xunit;

/// <summary>The alpha of a glow map says which lamp a texel belongs to: eyes (1) or glands (0). A tool that took it for opacity once wiped the colour of every lure.</summary>
public class GlowMapTests
{
    /// <summary>Eight bits, four channels, not interlaced: what our own tools write.</summary>
    static byte[] Rgba(string file, out int width, out int height)
    {
        var d = File.ReadAllBytes(file); width = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(16)); height = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(20)); Assert.Equal(8, d[24]); Assert.Equal(6, d[25]); Assert.Equal(0, d[28]);
        var packed = new MemoryStream(); for (int at = 8; at < d.Length;) { int n = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(at)); if (d[at + 4] == 'I' && d[at + 5] == 'D') packed.Write(d, at + 8, n); at += n + 12; }
        packed.Position = 0; using var z = new ZLibStream(packed, CompressionMode.Decompress); int row = width * 4; var o = new byte[row * height];
        for (int y = 0; y < height; y++)
        {
            int kind = z.ReadByte(); z.ReadExactly(o, y * row, row);
            for (int x = 0; x < row; x++)
            {
                int i = y * row + x, a = x >= 4 ? o[i - 4] : 0, b = y > 0 ? o[i - row] : 0, c = x >= 4 && y > 0 ? o[i - row - 4] : 0, p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                o[i] += (byte)(kind switch { 1 => a, 2 => b, 3 => (a + b) / 2, 4 => pa <= pb && pa <= pc ? a : pb <= pc ? b : c, _ => 0 });
            }
        }
        return o;
    }

    [Theory, InlineData("hookmaw"), InlineData("leviathan")]
    public void Glands_shine_by_themselves(string monster)
    {
        var e = Rgba(Path.Combine(GameFiles(), monster + "_E.png"), out int w, out int h); int glands = 0, dark = 0;
        for (int i = 0; i < w * h; i++) if (e[4 * i + 3] < 16) { glands++; if (Math.Max(e[4 * i], Math.Max(e[4 * i + 1], e[4 * i + 2])) < 40) dark++; }
        // The stalk of the lure belongs to the gland and is dark over most of its length.
        Assert.True(glands > 500, monster + " has no glands"); Assert.True(dark < 0.75f * glands, $"{monster}: {dark} of {glands} gland texels are dark");
    }
    static string GameFiles([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "../../../Assets/Chum/Resources/Chum/Textures/Creatures");
}
