using System.IO;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;
using Xunit;
using Xunit.Abstractions;

/// <summary>The camp's screen belongs in the wooden frame on the mast, where an ape can read it and poke it.</summary>
public class CampBoardTests
{
    readonly ITestOutputHelper log;
    public CampBoardTests(ITestOutputHelper log) { this.log = log; }

    static string File_(string relative, [System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here), "../../..", relative);

    [Fact]
    public void The_screen_sits_in_the_frame_of_the_model_within_reach()
    {
        var mast = GlbReader.Read(File.ReadAllBytes(File_("Assets/Chum/Resources/Chum/Models/camp_mast.glb")), "camp_mast");
        int node = mast.Find("board"); Assert.True(node >= 0);
        var middle = mast.Nodes[node].ToModel.Translation;
        Assert.InRange(Vector3.Distance(middle, CampBoard.Frame), 0, 0.001f);

        // The lashed frame reaches past the screen on all four sides and stands in front of it.
        float halfWide = SessionBoard.Width * SessionBoard.Scale / 2, halfHigh = SessionBoard.Height * SessionBoard.Scale / 2;
        var lo = new Vector3(float.MaxValue); var hi = new Vector3(float.MinValue);
        foreach (var p in mast.Meshes[mast.Nodes[node].Mesh].Positions) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
        Assert.True(-lo.X >= halfWide && hi.X >= halfWide && -lo.Y >= halfHigh && hi.Y >= halfHigh, $"the frame is {lo} to {hi}");
        Assert.InRange(CampBoard.Proud, 0.005f, hi.Z - 0.02f);

        // On the island: clear of the sand, and low enough that an ape standing on its hands reaches the top row.
        Assert.True(CampBoard.Find(out var at, out var facing));
        float lowest = float.MaxValue, highest = 0;
        for (int i = 0; i < 4; i++)
        {
            var corner = at + Vector3.Transform(new Vector3((i & 1) * 2 - 1, (i >> 1) * 2 - 1, 0) * new Vector3(halfWide, halfHigh, 0), facing);
            float up = corner.Y - WorldGen.Height(corner.X, corner.Z);
            if (i < 2) lowest = System.MathF.Min(lowest, up); else highest = System.MathF.Max(highest, up);
        }
        log.WriteLine($"bottom edge at least {lowest:0.00} m over the sand, top edge at most {highest:0.00} m");
        Assert.InRange(lowest, 0.15f, 0.6f); Assert.InRange(highest, 1.1f, 1.6f);
    }
}
