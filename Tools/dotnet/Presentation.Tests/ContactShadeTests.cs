using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;
using Xunit;

public class ContactShadeTests
{
    static WorldState Sea(out RaftState raft)
    {
        var w = new WorldState(); raft = new RaftState { Id = 3, Position = new Vector3(200, 1, -300), Rotation = Quaternion.CreateFromYawPitchRoll(0.7f, 0.1f, -0.06f) };
        foreach (var c in new[] { (0, 0), (1, 0), (0, 1) }) raft.Cells[new CellCoord(c.Item1, c.Item2)] = new RaftCell { Kind = CellKind.PlankDeck, Health01 = 1 };
        w.Rafts[3] = raft; return w;
    }

    static float Darkest(ContactShade s, out Quads q) { q = new Quads(400); s.Build(q); float d = 0; for (int i = 0; i < q.Mesh.VertexCount; i++) d = System.MathF.Max(d, q.Mesh.Colors[i].W); return d; }

    [Fact]
    public void The_closer_a_hand_the_darker_the_deck_under_it()
    {
        var w = Sea(out var r); var s = new ContactShade(); float last = 1;
        foreach (float up in new[] { 0f, 0.05f, 0.12f, 0.25f }) { var hand = r.ToWorld(new Vector3(0.2f, up, 0.1f)); s.Under(w, hand, hand, 0.13f, 0.38f, 0.55f); float d = Darkest(s, out _); Assert.True(d > 0 && d < last, $"{up}: {d}"); last = d; }
        var high = r.ToWorld(new Vector3(0.2f, 0.5f, 0.1f)); s.Under(w, high, high, 0.13f, 0.38f, 0.55f); Assert.Equal(0, Darkest(s, out _));
        var near = r.ToWorld(new Vector3(0.2f, 0, 0.1f)); s.Under(w, near, near + Vector3.UnitX * 13, 0.13f, 0.38f, 0.55f); Assert.Equal(0, Darkest(s, out _));
    }

    [Fact]
    public void Nothing_dark_hangs_over_the_water()
    {
        var w = Sea(out var r); var s = new ContactShade(); var eye = r.ToWorld(new Vector3(0, 0.6f, 0));
        for (int i = 0; i < 12; i++) { float a = i * 0.5f; w.Structures[i] = new StructureState { Id = i, Kind = i % 2 == 0 ? StructureKind.WallPanel : StructureKind.StashChest, RaftId = 3, Position = new Vector3(0.7f * System.MathF.Cos(a * 3), 0, 0.7f), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, a) }; s.Structure(w, w.Structures[i], eye); }
        s.Under(w, r.ToWorld(new Vector3(0.72f, 0.02f, 1.0f)), eye, 0.36f, 0.8f, 0.5f); s.Under(w, r.ToWorld(new Vector3(1.9f, 0.02f, 1.2f)), eye, 0.36f, 0.8f, 0.5f);       // the second is in the notch, over water
        Assert.True(Darkest(s, out var q) > 0.4f); Assert.True(q.Count >= 14);
        for (int i = 0; i < q.Count; i++)
        {
            var middle = Vector3.Zero; for (int k = 0; k < 4; k++) middle += r.ToLocal(q.Mesh.Positions[4 * i + k]) / 4; var c = RaftBuilding.CellAt(middle); Assert.True(r.Cells.ContainsKey(c), c.ToString()); Assert.InRange(middle.Y, 0.002f, 0.02f);
            for (int k = 0; k < 4; k++) { var l = r.ToLocal(q.Mesh.Positions[4 * i + k]) - c.LocalCentre; Assert.True(System.MathF.Abs(l.X) < 0.7501f && System.MathF.Abs(l.Z) < 0.7501f); }
        }
    }

    /// <summary>Six seconds to get out: whoever looks up from the water has to see where the raft is.</summary>
    [Fact]
    public void From_below_a_raft_is_one_dark_shape_and_from_above_it_is_not_there()
    {
        var w = Sea(out var r); var s = new ContactShade(); r.Position = new Vector3(200, OceanWaves.Height(200, -300, 0, 0) + 0.2f, -300); var q = new Quads(400);
        s.Hulls(w, r.Position + Vector3.UnitY); s.Build(q); Assert.Equal(0, q.Count); s.Hulls(w, r.Position - Vector3.UnitY * 60); s.Build(q); Assert.Equal(0, q.Count);
        s.Hulls(w, r.Position + new Vector3(4, -3, 2)); s.Build(q); Assert.Equal(3, q.Count);
        // Every point of the raft is as dark as any other, seams included; a hand's breadth beyond its edge there is light again.
        float Dark(float x, float z)
        {
            float d = 0;
            for (int i = 0; i < q.Count; i++)
            {
                Vector3 a = r.ToLocal(q.Mesh.Positions[4 * i]), b = r.ToLocal(q.Mesh.Positions[4 * i + 2]); if (x < a.X || x > b.X || z < a.Z || z > b.Z) continue;
                var c = q.Mesh.Colors[4 * i]; var uv = q.Mesh.Uv0[4 * i]; float dx = System.MathF.Max(System.MathF.Abs(uv.X + x - a.X) - c.X, 0), dz = System.MathF.Max(System.MathF.Abs(uv.Y + z - a.Z) - c.Y, 0), k = System.Math.Clamp(1 - System.MathF.Sqrt(dx * dx + dz * dz) / c.Z, 0, 1);
                d = 1 - (1 - d) * (1 - k * k * (3 - 2 * k) * c.W);
            }
            return d;
        }
        for (float x = -0.7f; x < 2.2f; x += 0.1f) for (float z = -0.7f; z < 2.2f; z += 0.1f) if (r.Cells.ContainsKey(RaftBuilding.CellAt(new Vector3(x, 0, z)))) Assert.InRange(Dark(x, z), 0.80f, 1);
        Assert.InRange(Dark(-0.80f, 0), 0.3f, 0.85f); Assert.Equal(0, Dark(-1.1f, 0)); Assert.Equal(0, Dark(1.1f, 1.1f));
    }

    [Fact]
    public void On_the_beach_it_follows_the_ground()
    {
        var w = new WorldState(); var s = new ContactShade(); float y = WorldGen.Height(0, -88); var p = new PlayerState { Id = 1, Life = LifeState.Alive }; p.Pose.Head = new Vector3(0, y + 0.56f, -88); p.Pose.HandL = new Vector3(-0.3f, WorldGen.Height(-0.3f, -87.8f) + 0.03f, -87.8f); p.Pose.HandR = new Vector3(0.3f, y + 2, -87.8f);
        s.Ape(w, p, p.Pose.Head); Assert.Equal(2, s.Count); Darkest(s, out var q); Assert.Equal(2, q.Count);
        for (int i = 0; i < q.Mesh.VertexCount; i++) { var v = q.Mesh.Positions[i]; Assert.InRange(v.Y - WorldGen.Height(v.X, v.Z), 0.015f, 0.03f); }
    }
}
