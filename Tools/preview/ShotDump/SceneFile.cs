using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Chum.Presentation;

namespace ShotDump
{
    /// <summary>scene.json and scene.bin, as Tools/preview/chumgl/frame.py reads them.</summary>
    public sealed class SceneFile
    {
        readonly MemoryStream bin = new MemoryStream();
        readonly List<object> meshes = new List<object>();
        readonly List<Dictionary<string, object>> draws = new List<Dictionary<string, object>>();
        readonly Dictionary<string, object> materials = new Dictionary<string, object>(), textures = new Dictionary<string, object>();
        public readonly Dictionary<string, float[]> Globals = new Dictionary<string, float[]>();
        public readonly List<object> Bakes = new List<object>();
        public readonly Dictionary<string, object> Root = new Dictionary<string, object>();
        public readonly SortedSet<string> Missing = new SortedSet<string>(StringComparer.Ordinal);
        public readonly string Resources;
        readonly HashSet<string> shaders = new HashSet<string>();
        public int Triangles, Batches;

        public SceneFile(string project)
        {
            Resources = Path.Combine(project, "Assets/Chum/Resources/Chum");
            foreach (var f in Directory.GetFiles(Path.Combine(project, "Assets/Chum/Rendering/Shaders"), "*.shader")) { var m = Regex.Match(File.ReadAllText(f), "Shader\\s+\"([^\"]+)\""); if (m.Success) shaders.Add(m.Groups[1].Value); }
        }

        long Put<T>(ReadOnlySpan<T> data) where T : struct
        {
            while (bin.Length % 16 != 0) bin.WriteByte(0);
            long at = bin.Length; bin.Write(MemoryMarshal.AsBytes(data)); return at;
        }

        public int Mesh(int vertices, (string name, float[] data, int width)[] streams, int[] indices, int indexCount)
        {
            var s = new Dictionary<string, object>();
            foreach (var (name, data, width) in streams) s[name] = new long[] { Put<float>(data.AsSpan(0, vertices * width)), vertices, width };
            meshes.Add(new Dictionary<string, object> { ["streams"] = s, ["indices"] = new long[] { Put<int>(indices.AsSpan(0, indexCount)), indexCount } });
            return meshes.Count - 1;
        }

        static float[] Floats(Vector3[] v) => MemoryMarshal.Cast<Vector3, float>(v).ToArray();
        static float[] Floats(Vector4[] v) => MemoryMarshal.Cast<Vector4, float>(v).ToArray();
        static float[] Floats(Vector2[] v) => MemoryMarshal.Cast<Vector2, float>(v).ToArray();

        public int Mesh(MeshData m)
        {
            var s = new List<(string, float[], int)> { ("POSITION", Floats(m.Positions), 3) };
            if (m.Normals.Length > 0) s.Add(("NORMAL", Floats(m.Normals), 3));
            if (m.Tangents.Length > 0) s.Add(("TANGENT", Floats(m.Tangents), 4));
            if (m.Colors.Length > 0) s.Add(("COLOR", Floats(m.Colors), 4));
            if (m.Uv0.Length > 0) s.Add(("TEXCOORD0", Floats(m.Uv0), 4));
            if (m.Uv1.Length > 0) s.Add(("TEXCOORD1", Floats(m.Uv1), 4));
            if (m.Uv2.Length > 0) s.Add(("TEXCOORD2", Floats(m.Uv2), 4));
            return Mesh(m.VertexCount, s.ToArray(), m.Indices, m.IndexCount);
        }

        /// <summary>bind: positions before skinning, for the creature shader; null for props, which carry their texture layer there.</summary>
        public int Mesh(GlbMesh m, Vector3[] positions = null, Vector3[] normals = null, Vector4[] tangents = null, bool bind = false)
        {
            var s = new List<(string, float[], int)> { ("POSITION", Floats(positions ?? m.Positions), 3), ("NORMAL", Floats(normals ?? m.Normals), 3) };
            if (m.Tangents.Length > 0) s.Add(("TANGENT", Floats(tangents ?? m.Tangents), 4));
            if (m.Uv0.Length > 0) s.Add(("TEXCOORD0", Floats(m.Uv0), 2));
            if (bind) s.Add(("TEXCOORD1", Floats(m.Positions), 3)); else if (m.Uv1.Length > 0) s.Add(("TEXCOORD1", Floats(m.Uv1), 2));
            if (m.Colors.Length > 0) s.Add(("COLOR", Floats(m.Colors), 4));
            return Mesh(m.VertexCount, s.ToArray(), m.Indices, m.Indices.Length);
        }

        static bool IsSrgb(string file) => file.EndsWith("_A") || file.EndsWith("_E") || file.Contains("/Icons/");
        static bool IsClamped(string file) => file.Contains("/Creatures/") || file.Contains("/Ui/") || file.Contains("/Icons/");

        string Texture(string file)
        {
            string path = "Assets/Chum/Resources/Chum/" + file + ".png";
            if (!File.Exists(Path.Combine(Resources, file + ".png"))) { Missing.Add(Path.GetFileName(file)); return file.EndsWith("_E") ? "black" : file.EndsWith("_N") ? "bump" : file.EndsWith("_M") ? "grey" : "white"; }
            if (!textures.ContainsKey(file)) textures[file] = new Dictionary<string, object> { ["file"] = path, ["srgb"] = IsSrgb(file), ["repeat"] = !IsClamped(file) };
            return file;
        }

        public void Shared(TextureSpec t)
        {
            var paths = t.Files.Select(f => "Assets/Chum/Resources/Chum/" + f + ".png").ToArray();
            textures[t.Property] = t.IsArray ? new Dictionary<string, object> { ["array"] = paths, ["srgb"] = t.Srgb, ["missing"] = t.Missing.Select(b => (int)b).ToArray() }
                : new Dictionary<string, object> { ["file"] = paths[0], ["srgb"] = t.Srgb, ["repeat"] = t.Repeat };
        }

        public void Raw<T>(string property, ReadOnlySpan<T> data, int w, int h, int d, int channels, string dtype, bool repeat, bool mips = false) where T : struct =>
            textures[property] = new Dictionary<string, object> { ["raw"] = new object[] { Put(data), w, h, d, channels, dtype }, ["repeat"] = repeat, ["mips"] = mips };

        /// <summary>False when the material's shader does not exist yet.</summary>
        public bool Material(MaterialSpec spec)
        {
            if (!shaders.Contains(spec.Shader)) { Missing.Add("shader " + spec.Shader); return false; }
            if (materials.ContainsKey(spec.Name)) return true;
            var m = new Dictionary<string, object> { ["shader"] = spec.Shader, ["values"] = spec.Values.ToDictionary(v => v.property, v => Four(v.value)), ["textures"] = spec.Textures.ToDictionary(t => t.property, t => Texture(t.file)) };
            var bound = (Dictionary<string, string>)m["textures"]; if (!bound.ContainsKey("_GlowTex")) bound["_GlowTex"] = "black"; // what the shader falls back to in Unity
            if (spec.Queue >= 0) m["queue"] = spec.Queue;
            materials[spec.Name] = m;
            return true;
        }

        public static float[] Four(Vector4 v) => new[] { v.X, v.Y, v.Z, v.W };
        public static float[] Four(Matrix4x4 m) => new[] { m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44 };

        /// <summary>One draw call. extra may hold values (per material instance), instanceValues, centre, queue, cast, maxCascade.</summary>
        public void Draw(MaterialSpec spec, int mesh, IReadOnlyList<Matrix4x4> matrices, int first, int count, Dictionary<string, object> extra = null, bool instanced = false)
        {
            if (matrices.Count == 0 || count == 0 || !Material(spec)) return;
            var d = new Dictionary<string, object> { ["material"] = spec.Name, ["mesh"] = mesh, ["first"] = first, ["count"] = count, ["cast"] = spec.CastsShadows };
            if (matrices.Count == 1 && !instanced && extra?.ContainsKey("instanceValues") != true) d["matrix"] = Four(matrices[0]);
            else { var a = matrices.ToArray(); d["instances"] = new long[] { Put<Matrix4x4>(a), a.Length }; }
            if (extra != null) foreach (var e in extra) d[e.Key] = e.Value;
            if (extra != null && extra.TryGetValue("instanceValues", out var iv)) d["instanceValues"] = ((Dictionary<string, Vector4[]>)iv).ToDictionary(k => k.Key, k => (object)new long[] { Put<Vector4>(k.Value), k.Value.Length });
            draws.Add(d); Triangles += count / 3 * matrices.Count; Batches++;
        }

        public void Save(string folder)
        {
            Directory.CreateDirectory(folder);
            Root["globals"] = Globals; Root["textures"] = textures; Root["meshes"] = meshes; Root["materials"] = materials; Root["draws"] = draws; Root["bakes"] = Bakes;
            File.WriteAllText(Path.Combine(folder, "scene.json"), JsonSerializer.Serialize(Root));
            using var f = File.Create(Path.Combine(folder, "scene.bin")); bin.WriteTo(f);
        }
    }
}
