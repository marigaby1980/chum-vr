using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Chum.Presentation
{
    /// <summary>
    /// Reads the .glb files made by Tools/art, and only those: one binary chunk, triangles, no compression, no embedded
    /// textures. Anything else is an error that names the culprit, because a silently skipped attribute shows up much later
    /// as "the raft looks wrong". The Unity importer and the preview renderer both go through here, so they cannot disagree.
    /// </summary>
    public static class GlbReader
    {
        const uint Magic = 0x46546C67, JsonChunk = 0x4E4F534A, BinChunk = 0x004E4942;

        public static GlbModel Read(byte[] file, string name = "")
        {
            try { return new Loader(file, name).Load(); }
            catch (GlbException e) { throw new GlbException($"{name}: {e.Message}", e); }
            catch (FormatException e) { throw new GlbException($"{name}: {e.Message}", e); }
        }

        // glTF is right-handed. Mirroring X takes it to Unity's space and keeps +Y up and +Z forward.
        static Vector3 Mirror(Vector3 v) => new Vector3(-v.X, v.Y, v.Z);
        static Quaternion Mirror(Quaternion q) => new Quaternion(q.X, -q.Y, -q.Z, q.W);
        static Matrix4x4 Mirror(Matrix4x4 m)
        {
            m.M12 = -m.M12; m.M13 = -m.M13; m.M14 = -m.M14; m.M21 = -m.M21; m.M31 = -m.M31; m.M41 = -m.M41;
            return m;
        }

        sealed class Loader
        {
            readonly byte[] file;
            readonly string modelName;
            Dictionary<string, object> root;
            int binStart, binLength;
            List<object> accessors, views;

            public Loader(byte[] file, string name) { this.file = file; modelName = name; }

            // ------------------------------------------------------------ container
            uint U32(int at) => (uint)(file[at] | file[at + 1] << 8 | file[at + 2] << 16 | file[at + 3] << 24);

            public GlbModel Load()
            {
                if (file == null || file.Length < 20 || U32(0) != Magic) throw new GlbException("not a .glb file");
                if (U32(4) != 2) throw new GlbException($"glTF version {U32(4)}, expected 2");
                if (U32(8) != file.Length) throw new GlbException($"header says {U32(8)} bytes but the file has {file.Length}: truncated?");
                string json = null;
                for (int at = 12; at + 8 <= file.Length;)
                {
                    long length = U32(at); uint type = U32(at + 4);
                    if (at + 8 + length > file.Length) throw new GlbException("a chunk runs past the end of the file");
                    if (type == JsonChunk) json = Encoding.UTF8.GetString(file, at + 8, (int)length);
                    else if (type == BinChunk) { binStart = at + 8; binLength = (int)length; }
                    at += 8 + (int)length;
                }
                if (json == null) throw new GlbException("no JSON chunk");
                root = Json.Parse(json.TrimEnd('\0', ' ')) as Dictionary<string, object> ?? throw new GlbException("the JSON chunk is not an object");

                if (List(root, "extensionsRequired").Count > 0) throw new GlbException("uses required extension " + List(root, "extensionsRequired")[0] + ": export without compression or quantisation");
                foreach (var b in List(root, "buffers")) if (Obj(b).ContainsKey("uri")) throw new GlbException("buffer lives in another file; export as a single .glb");
                accessors = List(root, "accessors"); views = List(root, "bufferViews");

                var model = new GlbModel { Name = modelName };
                var materials = List(root, "materials");
                model.Materials = new string[materials.Count];
                for (int i = 0; i < materials.Count; i++) model.Materials[i] = Str(Obj(materials[i]), "name") ?? throw new GlbException($"material {i} has no name");

                int[] order = ReadNodes(model);
                var skins = List(root, "skins");
                model.Skins = new GlbSkin[skins.Count];
                var remaps = new int[skins.Count][];
                for (int i = 0; i < skins.Count; i++) model.Skins[i] = ReadSkin(Obj(skins[i]), model, order, out remaps[i]);

                var meshes = List(root, "meshes");
                foreach (var n in model.Nodes)
                {
                    if (n.Mesh < -1 || n.Mesh >= meshes.Count) throw new GlbException($"node '{n.Name}' refers to mesh {n.Mesh} of {meshes.Count}");
                    if (n.Skin < -1 || n.Skin >= skins.Count) throw new GlbException($"node '{n.Name}' refers to skin {n.Skin} of {skins.Count}");
                }
                model.Meshes = new GlbMesh[meshes.Count];
                for (int i = 0; i < meshes.Count; i++)
                {
                    int skin = -1;
                    foreach (var n in model.Nodes) if (n.Mesh == i && n.Skin >= 0) skin = n.Skin;
                    model.Meshes[i] = ReadMesh(Obj(meshes[i]), model, skin >= 0 ? remaps[skin] : null);
                }
                return model;
            }

            // ------------------------------------------------------------ nodes
            /// <summary>Returns the new index of each glTF node; nodes are re-ordered so that parents come first.</summary>
            int[] ReadNodes(GlbModel model)
            {
                var src = List(root, "nodes");
                var parent = new int[src.Count];
                for (int i = 0; i < parent.Length; i++) parent[i] = -1;
                for (int i = 0; i < src.Count; i++)
                    foreach (var c in List(Obj(src[i]), "children"))
                    {
                        int child = Index(c, src.Count, "child node");
                        if (parent[child] >= 0) throw new GlbException($"node {child} has two parents");
                        parent[child] = i;
                    }

                var order = new int[src.Count]; var nodes = new List<GlbNode>(src.Count);
                for (int i = 0; i < order.Length; i++) order[i] = -1;
                var chain = new List<int>();
                for (int start = 0; start < src.Count; start++)
                {
                    chain.Clear();
                    for (int i = start; i >= 0 && order[i] < 0; i = parent[i])
                    {
                        if (chain.Count > src.Count) throw new GlbException("the node hierarchy contains a loop");
                        chain.Add(i);
                    }
                    for (int k = chain.Count - 1; k >= 0; k--)
                    {
                        int i = chain[k];
                        var n = ReadNode(Obj(src[i]), parent[i] < 0 ? -1 : order[parent[i]]);
                        var local = Matrix4x4.CreateScale(n.Scale) * Matrix4x4.CreateFromQuaternion(n.Rotation) * Matrix4x4.CreateTranslation(n.Position);
                        n.ToModel = n.Parent < 0 ? local : local * nodes[n.Parent].ToModel;
                        order[i] = nodes.Count; nodes.Add(n);
                    }
                }
                model.Nodes = nodes.ToArray();
                return order;
            }

            static GlbNode ReadNode(Dictionary<string, object> o, int parent)
            {
                var n = new GlbNode { Name = Str(o, "name") ?? "", Parent = parent };
                if (o.ContainsKey("matrix"))
                {
                    var m = Mirror(ToMatrix(Floats(o, "matrix", 16), 0));
                    if (!Matrix4x4.Decompose(m, out n.Scale, out n.Rotation, out n.Position)) throw new GlbException($"node '{n.Name}' has a sheared matrix");
                }
                else
                {
                    if (o.ContainsKey("translation")) { var t = Floats(o, "translation", 3); n.Position = Mirror(new Vector3(t[0], t[1], t[2])); }
                    if (o.ContainsKey("rotation")) { var r = Floats(o, "rotation", 4); n.Rotation = Quaternion.Normalize(Mirror(new Quaternion(r[0], r[1], r[2], r[3]))); }
                    if (o.ContainsKey("scale")) { var s = Floats(o, "scale", 3); n.Scale = new Vector3(s[0], s[1], s[2]); }
                }
                n.Mesh = Int(o, "mesh", -1); n.Skin = Int(o, "skin", -1);
                return n;
            }

            // ------------------------------------------------------------ skins
            GlbSkin ReadSkin(Dictionary<string, object> o, GlbModel model, int[] nodeOrder, out int[] remap)
            {
                var src = List(o, "joints"); int n = src.Count;
                if (n == 0) throw new GlbException("skin without joints");
                var node = new int[n]; var boneOfNode = new Dictionary<int, int>();
                for (int i = 0; i < n; i++) { node[i] = nodeOrder[Index(src[i], nodeOrder.Length, "joint")]; boneOfNode[node[i]] = i; }

                var inverse = new Matrix4x4[n];
                if (o.ContainsKey("inverseBindMatrices"))
                {
                    var f = ReadFloats(Int(o, "inverseBindMatrices", -1), "MAT4", 16, "inverse bind matrices", out int count);
                    if (count != n) throw new GlbException($"{count} inverse bind matrices for {n} joints");
                    for (int i = 0; i < n; i++) inverse[i] = Mirror(ToMatrix(f, i * 16));
                }
                else for (int i = 0; i < n; i++) if (!Matrix4x4.Invert(model.Nodes[node[i]].ToModel, out inverse[i])) throw new GlbException("a joint is scaled to nothing");

                // Nodes are sorted parents-first, so sorting bones by node index sorts the skeleton the same way.
                var sorted = new int[n];
                for (int i = 0; i < n; i++) sorted[i] = i;
                Array.Sort(sorted, (a, b) => node[a].CompareTo(node[b]));
                remap = new int[n];
                for (int i = 0; i < n; i++) remap[sorted[i]] = i;

                var skin = new GlbSkin { Name = Str(o, "name") ?? "", JointNodes = new int[n], InverseBind = new Matrix4x4[n] };
                var sk = skin.Skeleton;
                sk.Names = new string[n]; sk.Parents = new int[n]; sk.BindPosition = new Vector3[n]; sk.BindRotation = new Quaternion[n];
                for (int i = 0; i < n; i++)
                {
                    int old = sorted[i]; var g = model.Nodes[node[old]];
                    skin.JointNodes[i] = node[old]; sk.Names[i] = g.Name; sk.Parents[i] = -1;
                    for (int p = g.Parent; p >= 0; p = model.Nodes[p].Parent)
                        if (boneOfNode.TryGetValue(p, out int b)) { sk.Parents[i] = remap[b]; break; }
                    if (!Matrix4x4.Invert(inverse[old], out var bind) || !Matrix4x4.Decompose(bind, out var scale, out var rot, out var pos))
                        throw new GlbException($"bone '{g.Name}' has an unusable bind matrix");
                    if (Vector3.Distance(scale, Vector3.One) > 0.02f) throw new GlbException($"bone '{g.Name}' is scaled {scale} in the bind pose: apply the armature's scale before exporting");
                    // Drop the rounding noise so that bones and matrices agree exactly.
                    sk.BindPosition[i] = pos; sk.BindRotation[i] = Quaternion.Normalize(rot);
                    Matrix4x4.Invert(Matrix4x4.CreateFromQuaternion(sk.BindRotation[i]) * Matrix4x4.CreateTranslation(pos), out skin.InverseBind[i]);
                }
                return skin;
            }

            // ------------------------------------------------------------ meshes
            GlbMesh ReadMesh(Dictionary<string, object> o, GlbModel model, int[] jointRemap)
            {
                var mesh = new GlbMesh { Name = Str(o, "name") ?? "" };
                var prims = List(o, "primitives");
                if (prims.Count == 0) throw new GlbException($"mesh '{mesh.Name}' is empty");
                var parts = new List<GlbPart>(); var indices = new List<int>();
                var firstVertex = new Dictionary<int, int>(); // by POSITION accessor, so parts that share vertices keep sharing them
                int total = 0;
                bool hasUv1 = false, hasColor = false, hasTangent = true, hasUv0 = false, skinned = false;
                foreach (var p in prims)
                {
                    var at = Child(Obj(p), "attributes");
                    hasUv0 |= at.ContainsKey("TEXCOORD_0"); hasUv1 |= at.ContainsKey("TEXCOORD_1"); hasColor |= at.ContainsKey("COLOR_0");
                    hasTangent &= at.ContainsKey("TANGENT"); skinned |= at.ContainsKey("JOINTS_0");
                    if (at.ContainsKey("JOINTS_1")) throw new GlbException($"mesh '{mesh.Name}' has more than four bone influences per vertex");
                    int acc = Int(at, "POSITION", -1);
                    if (acc < 0) throw new GlbException($"mesh '{mesh.Name}' has no positions");
                    if (!firstVertex.ContainsKey(acc)) { firstVertex[acc] = total; total += Int(Accessor(acc), "count", 0); }
                }
                if (skinned && jointRemap == null) throw new GlbException($"mesh '{mesh.Name}' has bone weights but its node has no skin");

                mesh.Positions = new Vector3[total]; mesh.Normals = new Vector3[total];
                if (hasUv0) mesh.Uv0 = new Vector2[total];
                if (hasUv1) mesh.Uv1 = new Vector2[total];
                if (hasColor) { mesh.Colors = new Vector4[total]; for (int i = 0; i < total; i++) mesh.Colors[i] = new Vector4(1, 1, 1, 0); }
                if (hasTangent) mesh.Tangents = new Vector4[total];
                if (skinned) { mesh.Joints = new ushort[total * 4]; mesh.Weights = new Vector4[total]; }

                var filled = new HashSet<int>();
                foreach (var pv in prims)
                {
                    var prim = Obj(pv); var at = Child(prim, "attributes");
                    if (Int(prim, "mode", 4) != 4) throw new GlbException($"mesh '{mesh.Name}' is not made of triangles");
                    if (List(prim, "targets").Count > 0) throw new GlbException($"mesh '{mesh.Name}' has shape keys; bake them");
                    int acc = Int(at, "POSITION", -1), first = firstVertex[acc], count = Int(Accessor(acc), "count", 0);
                    if (filled.Add(acc)) ReadVertices(mesh, at, first, count, jointRemap);

                    int start = indices.Count;
                    if (prim.ContainsKey("indices")) ReadIndices(Int(prim, "indices", -1), count, first, indices, mesh.Name);
                    else for (int i = 0; i < count; i++) indices.Add(first + i);
                    if ((indices.Count - start) % 3 != 0) throw new GlbException($"mesh '{mesh.Name}' has a stray index");
                    for (int i = start; i < indices.Count; i += 3) { int t = indices[i + 1]; indices[i + 1] = indices[i + 2]; indices[i + 2] = t; }
                    int mat = Int(prim, "material", -1);
                    parts.Add(new GlbPart { FirstIndex = start, IndexCount = indices.Count - start, Material = mat >= 0 ? model.Materials[Index((double)mat, model.Materials.Length, "material")] : "" });
                }
                mesh.Indices = indices.ToArray(); mesh.Parts = parts.ToArray();
                if (!hasTangent && hasUv0) mesh.Tangents = MeshMath.Tangents(mesh.Positions, mesh.Normals, mesh.Uv0, mesh.Indices);
                return mesh;
            }

            void ReadVertices(GlbMesh mesh, Dictionary<string, object> at, int first, int count, int[] jointRemap)
            {
                var f = Attribute(at, "POSITION", "VEC3", 3, count, mesh.Name);
                for (int i = 0; i < count; i++)
                {
                    var p = new Vector3(-f[i * 3], f[i * 3 + 1], f[i * 3 + 2]);
                    if (!(MathF.Abs(p.X) + MathF.Abs(p.Y) + MathF.Abs(p.Z) < 1e5f)) throw new GlbException($"mesh '{mesh.Name}' vertex {i} is at {p}");
                    mesh.Positions[first + i] = p;
                }
                if (!at.ContainsKey("NORMAL")) throw new GlbException($"mesh '{mesh.Name}' has no normals");
                f = Attribute(at, "NORMAL", "VEC3", 3, count, mesh.Name);
                for (int i = 0; i < count; i++)
                {
                    var n = new Vector3(-f[i * 3], f[i * 3 + 1], f[i * 3 + 2]); float l = n.Length();
                    mesh.Normals[first + i] = l > 1e-6f ? n / l : Vector3.UnitY;
                }
                if (mesh.Tangents.Length > 0)
                {
                    // Mirroring reverses the cross product that gives the bitangent, so its sign has to flip with it.
                    f = Attribute(at, "TANGENT", "VEC4", 4, count, mesh.Name);
                    for (int i = 0; i < count; i++) mesh.Tangents[first + i] = new Vector4(-f[i * 4], f[i * 4 + 1], f[i * 4 + 2], f[i * 4 + 3] < 0 ? 1 : -1);
                }
                if (at.ContainsKey("TEXCOORD_0"))
                {
                    // glTF counts v down from the top of the picture, Unity counts up from the bottom.
                    f = Attribute(at, "TEXCOORD_0", "VEC2", 2, count, mesh.Name);
                    for (int i = 0; i < count; i++) mesh.Uv0[first + i] = new Vector2(f[i * 2], 1 - f[i * 2 + 1]);
                }
                if (at.ContainsKey("TEXCOORD_1"))
                {
                    f = Attribute(at, "TEXCOORD_1", "VEC2", 2, count, mesh.Name);
                    for (int i = 0; i < count; i++) mesh.Uv1[first + i] = new Vector2(f[i * 2], f[i * 2 + 1]);
                }
                if (at.ContainsKey("COLOR_0"))
                {
                    int acc = Int(at, "COLOR_0", -1); bool rgba = Str(Accessor(acc), "type") == "VEC4"; int w = rgba ? 4 : 3;
                    f = Attribute(at, "COLOR_0", rgba ? "VEC4" : "VEC3", w, count, mesh.Name);
                    for (int i = 0; i < count; i++) mesh.Colors[first + i] = new Vector4(f[i * w], f[i * w + 1], f[i * w + 2], rgba ? f[i * w + 3] : 0);
                }
                if (mesh.Weights.Length > 0)
                {
                    if (!at.ContainsKey("JOINTS_0") || !at.ContainsKey("WEIGHTS_0")) throw new GlbException($"part of mesh '{mesh.Name}' has no bone weights");
                    var j = Attribute(at, "JOINTS_0", "VEC4", 4, count, mesh.Name, false);
                    var w = Attribute(at, "WEIGHTS_0", "VEC4", 4, count, mesh.Name);
                    for (int i = 0; i < count; i++)
                    {
                        var v = new Vector4(w[i * 4], w[i * 4 + 1], w[i * 4 + 2], w[i * 4 + 3]); float sum = v.X + v.Y + v.Z + v.W;
                        if (!(sum > 0.01f)) throw new GlbException($"mesh '{mesh.Name}' vertex {i} is not attached to any bone");
                        mesh.Weights[first + i] = v / sum;
                        for (int k = 0; k < 4; k++)
                        {
                            int b = (int)j[i * 4 + k];
                            if (b < 0 || b >= jointRemap.Length) throw new GlbException($"mesh '{mesh.Name}' vertex {i} refers to bone {b} of {jointRemap.Length}");
                            mesh.Joints[(first + i) * 4 + k] = (ushort)jointRemap[b];
                        }
                    }
                }
            }

            // ------------------------------------------------------------ accessors
            Dictionary<string, object> Accessor(int i) => Obj(accessors[Index((double)i, accessors.Count, "accessor")]);

            float[] Attribute(Dictionary<string, object> at, string key, string type, int width, int count, string mesh, bool allowNormalized = true)
            {
                var f = ReadFloats(Int(at, key, -1), type, width, $"{key} of mesh '{mesh}'", out int n, allowNormalized);
                if (n != count) throw new GlbException($"{key} of mesh '{mesh}' has {n} entries for {count} vertices");
                return f;
            }

            /// <summary>Finds the bytes behind an accessor and checks that they are all there.</summary>
            int Locate(Dictionary<string, object> a, int width, out int stride, out int size, out int component, out int count, string what)
            {
                if (a.ContainsKey("sparse")) throw new GlbException($"{what} uses a sparse accessor");
                component = Int(a, "componentType", 0); count = Int(a, "count", 0);
                size = component == 5120 || component == 5121 ? 1 : component == 5122 || component == 5123 ? 2 : component == 5125 || component == 5126 ? 4 : throw new GlbException($"{what} has component type {component}");
                if (!a.ContainsKey("bufferView")) throw new GlbException($"{what} has no data");
                var v = Obj(views[Index((double)Int(a, "bufferView", -1), views.Count, "buffer view")]);
                stride = Int(v, "byteStride", 0); if (stride == 0) stride = size * width;
                long at = (long)Int(v, "byteOffset", 0) + Int(a, "byteOffset", 0), length = Int(v, "byteLength", 0);
                if (count < 0 || at < 0 || (count > 0 && at + (long)stride * (count - 1) + size * width > binLength) || Int(v, "byteOffset", 0) + length > binLength)
                    throw new GlbException($"{what} runs past the end of the file");
                return binStart + (int)at;
            }

            float[] ReadFloats(int accessor, string type, int width, string what, out int count, bool allowNormalized = true)
            {
                var a = Accessor(accessor);
                if (Str(a, "type") != type) throw new GlbException($"{what} is {Str(a, "type")}, expected {type}");
                int at = Locate(a, width, out int stride, out int size, out int component, out count, what);
                bool norm = allowNormalized && component != 5126;
                if (norm && !(a.TryGetValue("normalized", out var nv) && nv is bool nb && nb)) throw new GlbException($"{what} holds plain integers, expected floats");
                var f = new float[count * width];
                for (int i = 0; i < count; i++)
                    for (int k = 0; k < width; k++)
                    {
                        int p = at + i * stride + k * size; float v;
                        switch (component)
                        {
                            case 5126: v = BitConverter.ToSingle(file, p); break;
                            case 5121: v = norm ? file[p] / 255f : file[p]; break;
                            case 5123: { int u = file[p] | file[p + 1] << 8; v = norm ? u / 65535f : u; break; }
                            case 5120: v = MathF.Max((sbyte)file[p] / 127f, -1); break;
                            case 5122: v = MathF.Max((short)(file[p] | file[p + 1] << 8) / 32767f, -1); break;
                            default: throw new GlbException($"{what} has component type {component}");
                        }
                        if (float.IsNaN(v) || float.IsInfinity(v)) throw new GlbException($"{what} contains {v} at entry {i}");
                        f[i * width + k] = v;
                    }
                return f;
            }

            void ReadIndices(int accessor, int vertices, int first, List<int> into, string mesh)
            {
                var a = Accessor(accessor); string what = $"indices of mesh '{mesh}'";
                int at = Locate(a, 1, out int stride, out int size, out int component, out int count, what);
                for (int i = 0; i < count; i++)
                {
                    int p = at + i * stride;
                    long v = component == 5125 ? U32(p) : component == 5123 ? file[p] | file[p + 1] << 8 : component == 5121 ? file[p] : throw new GlbException($"{what} have component type {component}");
                    if (v >= vertices) throw new GlbException($"{what} refer to vertex {v} of {vertices}");
                    into.Add(first + (int)v);
                }
            }

            // ------------------------------------------------------------ json helpers
            static Dictionary<string, object> Obj(object o) => o as Dictionary<string, object> ?? throw new GlbException("malformed glTF: expected an object");
            static Dictionary<string, object> Child(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? Obj(v) : throw new GlbException($"malformed glTF: no '{key}'");
            static readonly List<object> none = new List<object>();
            static List<object> List(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v as List<object> ?? throw new GlbException($"malformed glTF: '{key}' is not a list") : none;
            static string Str(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v as string : null;
            static int Int(Dictionary<string, object> o, string key, int missing) => o.TryGetValue(key, out var v) ? v is double d ? (int)d : throw new GlbException($"malformed glTF: '{key}' is not a number") : missing;
            static int Index(object o, int count, string what)
            {
                int i = o is double d ? (int)d : -1;
                return i >= 0 && i < count ? i : throw new GlbException($"malformed glTF: {what} {o} of {count}");
            }
            static float[] Floats(Dictionary<string, object> o, string key, int n)
            {
                var l = List(o, key); if (l.Count != n) throw new GlbException($"malformed glTF: '{key}' has {l.Count} numbers");
                var f = new float[n]; for (int i = 0; i < n; i++) f[i] = l[i] is double d ? (float)d : 0; return f;
            }
            // glTF stores columns for column vectors, System.Numerics rows for row vectors: the same sixteen numbers in the same order.
            static Matrix4x4 ToMatrix(float[] f, int i) => new Matrix4x4(f[i], f[i + 1], f[i + 2], f[i + 3], f[i + 4], f[i + 5], f[i + 6], f[i + 7],
                f[i + 8], f[i + 9], f[i + 10], f[i + 11], f[i + 12], f[i + 13], f[i + 14], f[i + 15]);
        }
    }

    public static class MeshMath
    {
        /// <summary>Tangents from uvs, averaged over the triangles round each vertex. Works for any mesh in Unity's space.</summary>
        public static Vector4[] Tangents(Vector3[] positions, Vector3[] normals, Vector2[] uvs, int[] indices)
        {
            int n = positions.Length;
            var s = new Vector3[n]; var t = new Vector3[n];
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                Vector3 e1 = positions[b] - positions[a], e2 = positions[c] - positions[a];
                Vector2 u1 = uvs[b] - uvs[a], u2 = uvs[c] - uvs[a];
                float det = u1.X * u2.Y - u2.X * u1.Y;
                if (MathF.Abs(det) < 1e-12f) continue;
                float r = 1 / det;
                // Weighting by area keeps slivers from spoiling their neighbours.
                float area = Vector3.Cross(e1, e2).Length();
                Vector3 sd = (e1 * u2.Y - e2 * u1.Y) * r, td = (e2 * u1.X - e1 * u2.X) * r;
                float sl = sd.Length(), tl = td.Length();
                if (sl < 1e-9f || tl < 1e-9f) continue;
                sd *= area / sl; td *= area / tl;
                s[a] += sd; s[b] += sd; s[c] += sd; t[a] += td; t[b] += td; t[c] += td;
            }
            var result = new Vector4[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 nn = normals[i], x = s[i] - nn * Vector3.Dot(nn, s[i]);
                float l = x.Length();
                if (l > 1e-9f) x /= l;
                else x = Vector3.Normalize(Vector3.Cross(MathF.Abs(nn.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, nn));
                result[i] = new Vector4(x, Vector3.Dot(Vector3.Cross(nn, x), t[i]) < 0 ? -1 : 1);
            }
            return result;
        }
    }
}
