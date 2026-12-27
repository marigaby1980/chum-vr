using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Chum.Presentation;
using Xunit;

public class GlbReaderTests
{
    // ------------------------------------------------------------ a tiny writer, so the tests do not trust the art tools
    sealed class Writer
    {
        readonly MemoryStream bin = new MemoryStream();
        readonly List<string> views = new List<string>(), accessors = new List<string>();
        public string Nodes = "", Meshes = "", Skins = "", Extra = "", Materials = "{\"name\":\"Prop\"}";

        static string N(float f) => f.ToString("R", CultureInfo.InvariantCulture);
        public int Floats(string type, int width, params float[] v)
        {
            var bytes = new byte[v.Length * 4]; Buffer.BlockCopy(v, 0, bytes, 0, bytes.Length);
            return Add(bytes, 5126, type, v.Length / width, false);
        }
        public int UShorts(string type, int width, params ushort[] v)
        {
            var bytes = new byte[v.Length * 2]; Buffer.BlockCopy(v, 0, bytes, 0, bytes.Length);
            return Add(bytes, 5123, type, v.Length / width, false);
        }
        public int Bytes(string type, int width, bool normalized, params byte[] v) => Add(v, 5121, type, v.Length / width, normalized);
        int Add(byte[] data, int component, string type, int count, bool normalized)
        {
            while (bin.Length % 4 != 0) bin.WriteByte(0);
            views.Add($"{{\"buffer\":0,\"byteOffset\":{bin.Length},\"byteLength\":{data.Length}}}"); bin.Write(data, 0, data.Length);
            accessors.Add($"{{\"bufferView\":{views.Count - 1},\"componentType\":{component},\"count\":{count},\"type\":\"{type}\"{(normalized ? ",\"normalized\":true" : "")}}}");
            return accessors.Count - 1;
        }
        public byte[] Glb()
        {
            while (bin.Length % 4 != 0) bin.WriteByte(0);
            string json = $"{{\"asset\":{{\"version\":\"2.0\"}},\"buffers\":[{{\"byteLength\":{bin.Length}}}],\"bufferViews\":[{string.Join(",", views)}],\"accessors\":[{string.Join(",", accessors)}],"
                        + $"\"materials\":[{Materials}],\"nodes\":[{Nodes}],\"meshes\":[{Meshes}]" + (Skins != "" ? $",\"skins\":[{Skins}]" : "") + Extra + "}";
            var j = Encoding.UTF8.GetBytes(json); int pad = (4 - j.Length % 4) % 4;
            var o = new MemoryStream(); var w = new BinaryWriter(o);
            w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(12 + 8 + j.Length + pad + 8 + bin.Length));
            w.Write((uint)(j.Length + pad)); w.Write(0x4E4F534Au); w.Write(j); for (int i = 0; i < pad; i++) w.Write((byte)' ');
            w.Write((uint)bin.Length); w.Write(0x004E4942u); w.Write(bin.ToArray());
            return o.ToArray();
        }
    }

    // A triangle in glTF space facing +Z: counter-clockwise seen from the front, as glTF wants.
    static Writer Triangle(out int pos, out int nor, out int uv, out int idx)
    {
        var w = new Writer();
        pos = w.Floats("VEC3", 3, 1, 0, 0, 3, 0, 0, 1, 2, 0);
        nor = w.Floats("VEC3", 3, 0, 0, 1, 0, 0, 1, 0, 0, 1);
        uv = w.Floats("VEC2", 2, 0, 1, 1, 1, 0, 0); // v runs down in glTF, so this picture stands upright
        idx = w.UShorts("SCALAR", 1, 0, 1, 2);
        return w;
    }

    static Vector3 FaceNormal(GlbMesh m, int tri)
    {
        // Unity treats clockwise triangles as front faces, which in a left-handed space makes cross(ab, ac) point at the viewer.
        Vector3 a = m.Positions[m.Indices[tri * 3]], b = m.Positions[m.Indices[tri * 3 + 1]], c = m.Positions[m.Indices[tri * 3 + 2]];
        return Vector3.Normalize(Vector3.Cross(b - a, c - a));
    }

    [Fact]
    public void MirrorsXAndFlipsWindingAndV()
    {
        var w = Triangle(out int p, out int n, out int uv, out int idx);
        w.Nodes = "{\"name\":\"thing\",\"mesh\":0}"; w.Meshes = $"{{\"name\":\"m\",\"primitives\":[{{\"attributes\":{{\"POSITION\":{p},\"NORMAL\":{n},\"TEXCOORD_0\":{uv}}},\"indices\":{idx},\"material\":0}}]}}";
        var m = GlbReader.Read(w.Glb(), "tri");
        var mesh = m.Meshes[0];
        Assert.Equal(new Vector3(-1, 0, 0), mesh.Positions[0]); Assert.Equal(new Vector3(-3, 0, 0), mesh.Positions[1]);
        Assert.Equal(Vector3.UnitZ, mesh.Normals[0]);
        Assert.True(Vector3.Dot(FaceNormal(mesh, 0), mesh.Normals[0]) > 0.999f, "front faces must agree with the normals");
        Assert.Equal(new Vector2(0, 0), mesh.Uv0[0]); Assert.Equal(new Vector2(0, 1), mesh.Uv0[2]);
        Assert.Equal("Prop", mesh.Parts[0].Material); Assert.Equal(3, mesh.Parts[0].IndexCount);
        Assert.Equal(1, m.Triangles());
        m.Bounds(out var min, out var max); Assert.Equal(new Vector3(-3, 0, 0), min); Assert.Equal(new Vector3(-1, 2, 0), max);
    }

    [Fact]
    public void ComputedAndStoredTangentsAgree()
    {
        // Same triangle once without tangents and once with the ones glTF defines (bitangent = up in the picture).
        GlbMesh Load(bool stored)
        {
            var w = Triangle(out int p, out int n, out int uv, out int idx);
            string t = stored ? $",\"TANGENT\":{w.Floats("VEC4", 4, 1, 0, 0, 1, 1, 0, 0, 1, 1, 0, 0, 1)}" : "";
            w.Nodes = "{\"name\":\"thing\",\"mesh\":0}"; w.Meshes = $"{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{p},\"NORMAL\":{n},\"TEXCOORD_0\":{uv}{t}}},\"indices\":{idx},\"material\":0}}]}}";
            return GlbReader.Read(w.Glb()).Meshes[0];
        }
        var a = Load(false); var b = Load(true);
        for (int i = 0; i < 3; i++) Assert.True(Vector4.Distance(a.Tangents[i], b.Tangents[i]) < 1e-5f, $"{a.Tangents[i]} vs {b.Tangents[i]}");
        var bit = Vector3.Cross(a.Normals[0], new Vector3(a.Tangents[0].X, a.Tangents[0].Y, a.Tangents[0].Z)) * a.Tangents[0].W;
        Assert.True(Vector3.Distance(bit, Vector3.UnitY) < 1e-5f, "the bitangent must follow v upwards");
    }

    [Fact]
    public void NodesComeOutParentsFirstWithMirroredTransforms()
    {
        var w = Triangle(out int p, out int n, out _, out int idx);
        // The child is listed before its parent, and the parent turns 90 degrees about Y in glTF space.
        float s = MathF.Sqrt(0.5f); string S = s.ToString("R", CultureInfo.InvariantCulture);
        w.Nodes = "{\"name\":\"lid\",\"mesh\":0,\"translation\":[0,0,2]},{\"name\":\"box\",\"children\":[0],\"translation\":[5,1,0],\"rotation\":[0," + S + ",0," + S + "]}";
        w.Meshes = $"{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{p},\"NORMAL\":{n}}},\"indices\":{idx},\"material\":0}}]}}";
        var m = GlbReader.Read(w.Glb());
        Assert.Equal("box", m.Nodes[0].Name); Assert.Equal("lid", m.Nodes[1].Name); Assert.Equal(0, m.Nodes[1].Parent);
        // glTF: +90 degrees about Y takes +Z to +X, so the lid sits at (7, 1, 0); mirrored that is (-7, 1, 0).
        Assert.True(Vector3.Distance(Vector3.Transform(Vector3.Zero, m.Nodes[1].ToModel), new Vector3(-7, 1, 0)) < 1e-5f);
        // The same thing through the mirrored quaternion on its own.
        Assert.True(Vector3.Distance(m.Nodes[0].Position + Vector3.Transform(m.Nodes[1].Position, m.Nodes[0].Rotation), new Vector3(-7, 1, 0)) < 1e-5f);
    }

    [Fact]
    public void SkinsGiveASkeletonThatReproducesTheBindPose()
    {
        var w = new Writer();
        int p = w.Floats("VEC3", 3, 0, 0, 0, 1, 1, 0, 0, 2, 0), n = w.Floats("VEC3", 3, 0, 0, 1, 0, 0, 1, 0, 0, 1);
        int idx = w.UShorts("SCALAR", 1, 0, 1, 2);
        // skin.joints lists the tip first: indices must follow when the reader puts parents first.
        int j = w.Bytes("VEC4", 4, false, 1, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0), wt = w.Floats("VEC4", 4, 1, 0, 0, 0, 0.5f, 0.5f, 0, 0, 2, 0, 0, 0);
        int ibm = w.Floats("MAT4", 16, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -1, -1, 0, 1, /* tip at (1,1,0) */ 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 /* root at 0 */);
        w.Nodes = "{\"name\":\"tip\",\"translation\":[1,1,0]},{\"name\":\"root\",\"children\":[0]},{\"name\":\"body\",\"mesh\":0,\"skin\":0}";
        w.Skins = $"{{\"joints\":[0,1],\"inverseBindMatrices\":{ibm}}}";
        w.Meshes = $"{{\"primitives\":[{{\"attributes\":{{\"POSITION\":{p},\"NORMAL\":{n},\"JOINTS_0\":{j},\"WEIGHTS_0\":{wt}}},\"indices\":{idx},\"material\":0}}]}}";
        var m = GlbReader.Read(w.Glb()); var sk = m.Skeleton; var mesh = m.Meshes[0];
        Assert.Equal(new[] { "root", "tip" }, sk.Names); Assert.Equal(new[] { -1, 0 }, sk.Parents);
        Assert.Equal(new Vector3(-1, 1, 0), sk.BindPosition[1]);
        Assert.Equal(0, mesh.Joints[0]); // was joint 1 (root), now bone 0
        Assert.Equal(1, mesh.Joints[8]); // was joint 0 (tip), now bone 1
        Assert.Equal(1f, mesh.Weights[2].X); // normalised

        var palette = new Matrix4x4[2]; var pose = Skinning.BindPose(sk);
        Skinning.Palette(sk, pose, palette);
        foreach (var v in mesh.Positions) foreach (var bone in palette) Assert.True(Vector3.Distance(Vector3.Transform(v, bone), v) < 1e-5f);

        // Turning a bone turns its vertices about that bone, and a bone of scale 0 swallows them.
        pose[1].Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2); Skinning.Palette(sk, pose, palette);
        Assert.True(Vector3.Distance(Vector3.Transform(new Vector3(0, 1, 0), palette[1]), new Vector3(-1, 2, 0)) < 1e-5f);
        pose[1].Scale = 0; Skinning.Palette(sk, pose, palette);
        Assert.True(Vector3.Distance(Vector3.Transform(new Vector3(8, 9, 7), palette[1]), sk.BindPosition[1]) < 1e-5f);
    }

    [Fact]
    public void LodAndColliderNamesAreRecognised()
    {
        GlbNode N(string s) => new GlbNode { Name = s };
        Assert.Equal(0, N("palm_a").Lod); Assert.Equal(1, N("palm_a_LOD1").Lod); Assert.Equal(2, N("x_LOD2").Lod); Assert.Equal(0, N("_LO").Lod);
        Assert.True(N("palm_a_COL").IsCollider); Assert.False(N("palm_a").IsCollider);
    }

    [Theory]
    [InlineData("magic", "not a .glb")]
    [InlineData("cut", "truncated")]
    [InlineData("index", "refer to vertex")]
    [InlineData("nan", "contains NaN")]
    [InlineData("draco", "required extension")]
    [InlineData("nonormal", "no normals")]
    [InlineData("overrun", "past the end")]
    [InlineData("json", "JSON at character")]
    public void BrokenFilesSayWhatIsWrong(string how, string message)
    {
        var w = Triangle(out int p, out int n, out _, out int idx);
        if (how == "index") idx = w.UShorts("SCALAR", 1, 0, 1, 9);
        if (how == "nan") p = w.Floats("VEC3", 3, 0, 0, float.NaN, 0, 0, 0, 0, 0, 0);
        if (how == "draco") w.Extra = ",\"extensionsRequired\":[\"KHR_draco_mesh_compression\"]";
        w.Nodes = "{\"name\":\"thing\",\"mesh\":0}";
        w.Meshes = $"{{\"name\":\"m\",\"primitives\":[{{\"attributes\":{{\"POSITION\":{p}{(how == "nonormal" ? "" : $",\"NORMAL\":{n}")}}},\"indices\":{idx},\"material\":0}}]}}";
        if (how == "json") w.Extra = ",oops";
        var f = w.Glb();
        if (how == "magic") f[0] = 0;
        if (how == "cut") f = f.Take(f.Length - 8).ToArray();
        if (how == "overrun")
        {
            string s = Encoding.Latin1.GetString(f).Replace("\"count\":3,\"type\":\"VEC3\"", "\"count\":9,\"type\":\"VEC3\""); f = Encoding.Latin1.GetBytes(s);
        }
        var e = Assert.Throws<GlbException>(() => GlbReader.Read(f, "bad_model"));
        Assert.Contains(message, e.Message); Assert.Contains("bad_model", e.Message);
    }

    [Fact]
    public void JsonHandlesEscapesNumbersAndNesting()
    {
        var o = (Dictionary<string, object>)Json.Parse(" {\"a\\n\\u0041\" : [1, -2.5e-1, true, null, {\"x\":[]}], \"b\":\"\\\"\"} ");
        var a = (List<object>)o["a\nA"];
        Assert.Equal(1.0, a[0]); Assert.Equal(-0.25, a[1]); Assert.Equal(true, a[2]); Assert.Null(a[3]); Assert.Equal("\"", o["b"]);
        foreach (var bad in new[] { "{", "[1,]", "{\"a\" 1}", "1 2", "\"abc", "nul" }) Assert.Throws<FormatException>(() => Json.Parse(bad));
    }

    // ------------------------------------------------------------ whatever models exist right now must load
    public static string ModelsFolder
    {
        get
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "Assets/Chum"))) return Path.Combine(d.FullName, "Assets/Chum/Resources/Chum/Models");
            // The build output lives in /tmp, so fall back to the source path baked in by the compiler.
            return Path.GetFullPath(Path.Combine(SourceDir(), "../../../Assets/Chum/Resources/Chum/Models"));
        }
    }
    static string SourceDir([System.Runtime.CompilerServices.CallerFilePath] string f = "") => Path.GetDirectoryName(f);

    /// <summary>Everything is loaded and drawn once before play begins, so that nothing jolts later. A model that is not on the list would.</summary>
    [Fact]
    public void Every_model_file_is_made_ready_before_play()
    {
        if (!Directory.Exists(ModelsFolder)) return;
        var files = Directory.GetFiles(ModelsFolder, "*.glb").Select(f => Path.GetFileNameWithoutExtension(f)).ToHashSet(); var list = ModelNames.All();
        Assert.Equal(list.Count, list.Distinct().Count());
        Assert.Empty(files.Except(list));                                                                                                      // a file nobody knows of
        Assert.Empty(list.Where(n => !files.Contains(n) && !n.EndsWith("_icon") && !n.EndsWith("_damaged") && !n.StartsWith("carcass_")));      // a name without a file
    }

    /// <summary>A material that no model brings along itself has to be made in Unity beforehand, or whatever wears it is not to be seen in the game.</summary>
    [Fact]
    public void EveryMaterialAModelAsksForIsMadeForUnity()
    {
        if (!Directory.Exists(ModelsFolder)) return;
        var sets = Directory.GetFiles(Path.Combine(ModelsFolder, "../Textures/Creatures"), "*_A.png").Select(f => Path.GetFileNameWithoutExtension(f)[..^2]);
        var made = Materials.Everything(sets).Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); var bad = new SortedSet<string>();
        foreach (var f in Directory.GetFiles(ModelsFolder, "*.glb"))
            foreach (var mesh in GlbReader.Read(File.ReadAllBytes(f), Path.GetFileNameWithoutExtension(f)).Meshes)
                foreach (var part in mesh.Parts) if (!made.Contains(Materials.Find(part.Material).Name)) bad.Add(Path.GetFileNameWithoutExtension(f) + ": " + part.Material);
        Assert.True(bad.Count == 0, "No material is made for\n" + string.Join("\n", bad));
    }

    [Fact]
    public void EveryModelInTheProjectLoads()
    {
        if (!Directory.Exists(ModelsFolder)) return;
        var bad = new List<string>();
        foreach (var f in Directory.GetFiles(ModelsFolder, "*.glb"))
        {
            try
            {
                var m = GlbReader.Read(File.ReadAllBytes(f), Path.GetFileNameWithoutExtension(f));
                foreach (var node in m.Nodes)
                {
                    if (node.Mesh < 0 || node.IsCollider) continue;
                    var mesh = m.Meshes[node.Mesh];
                    foreach (var part in mesh.Parts)
                    {
                        // Two-sided leaves may point either way; solid props may not.
                        if (part.Material == "Leaf") continue;
                        int wrong = 0, tris = part.IndexCount / 3;
                        for (int t = 0; t < tris; t++)
                        {
                            int i = part.FirstIndex + t * 3, a = mesh.Indices[i], b = mesh.Indices[i + 1], c = mesh.Indices[i + 2];
                            var fn = Vector3.Cross(mesh.Positions[b] - mesh.Positions[a], mesh.Positions[c] - mesh.Positions[a]);
                            if (fn.Length() > 1e-8f && Vector3.Dot(fn, mesh.Normals[a] + mesh.Normals[b] + mesh.Normals[c]) < 0) wrong++;
                        }
                        if (wrong > tris * 0.2f) bad.Add($"{m.Name}/{node.Name}, {part.Material}: {wrong} of {tris} triangles face away from their normals");
                    }
                }
            }
            catch (GlbException e) { bad.Add(e.Message); }
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
