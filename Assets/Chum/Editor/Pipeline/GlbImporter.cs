using System;
using System.Collections.Generic;
using System.IO;
using Chum.Presentation;
using Chum.Rendering;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;
using Num = System.Numerics;

namespace Chum.Editor.Pipeline
{
    /// <summary>
    /// Turns the .glb files made by Tools/art into prefabs. All reading, mirroring and checking happens in GlbReader, which the tools share;
    /// this only hands the result to Unity. Materials stay names (see ModelInfo), so on a fresh checkout it does not matter what is imported first.
    /// </summary>
    [ScriptedImporter(2, "glb")]
    public sealed class GlbImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            string name = Path.GetFileNameWithoutExtension(ctx.assetPath); GlbModel model;
            try { model = GlbReader.Read(File.ReadAllBytes(ctx.assetPath), name); } catch (GlbException e) { ctx.LogImportError("This model cannot be used. " + e.Message); return; }

            var root = new GameObject(name); var info = root.AddComponent<ModelInfo>(); var places = new Transform[model.Nodes.Length]; var meshes = new Dictionary<int, Mesh>(); var parts = new List<ModelInfo.Part>(); var hulls = new List<GlbNode>();
            for (int i = 0; i < model.Nodes.Length; i++)
            {
                var n = model.Nodes[i]; if (n.IsCollider) { if (n.Mesh >= 0) hulls.Add(n); continue; }
                bool skinned = n.Mesh >= 0 && n.Skin >= 0; var go = new GameObject(n.Name); var t = places[i] = go.transform;
                // The skin alone says where a skinned mesh is; its own node has no say, so it sits at the root where its bounds are right.
                if (skinned || n.Parent < 0 || places[n.Parent] == null) t.SetParent(root.transform, false); else t.SetParent(places[n.Parent], false);
                if (!skinned) { t.localPosition = n.Position.ToUnity(); t.localRotation = n.Rotation.ToUnity(); t.localScale = n.Scale.ToUnity(); }
            }
            if (model.Skins.Length > 0) Bones(info, model.Skins[0], places);
            for (int i = 0; i < model.Nodes.Length; i++)
            {
                var n = model.Nodes[i]; if (n.Mesh < 0 || n.IsCollider) continue; var source = model.Meshes[n.Mesh];
                if (!meshes.TryGetValue(n.Mesh, out var mesh)) { meshes[n.Mesh] = mesh = Drawn(source, n, n.Skin >= 0 ? model.Skins[n.Skin] : null); ctx.AddObjectToAsset("mesh " + n.Mesh, mesh); }
                Renderer r;
                if (n.Skin >= 0)
                {
                    var s = places[i].gameObject.AddComponent<SkinnedMeshRenderer>(); s.sharedMesh = mesh; s.bones = info.Bones; s.updateWhenOffscreen = false; s.skinnedMotionVectors = false;
                    // Tentacles and tails leave the box they were modelled in.
                    var b = mesh.bounds; b.Expand(b.size.magnitude * 0.5f); s.localBounds = b; r = s;
                }
                else { places[i].gameObject.AddComponent<MeshFilter>().sharedMesh = mesh; r = places[i].gameObject.AddComponent<MeshRenderer>(); }
                var names = new string[source.Parts.Length]; bool shadow = false; for (int k = 0; k < names.Length; k++) { names[k] = source.Parts[k].Material; shadow |= Materials.Find(names[k]).CastsShadows; }
                r.sharedMaterials = new Material[names.Length]; r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion; r.allowOcclusionWhenDynamic = false;
                parts.Add(new ModelInfo.Part { Renderer = r, Materials = names, Lod = n.Lod });
            }
            info.Parts = parts.ToArray(); model.Bounds(out var min, out var max); info.Bounds = new Bounds(((min + max) / 2).ToUnity(), (max - min).ToUnity());
            if (hulls.Count > 0) { info.Collision = Hull(name, model, hulls); ctx.AddObjectToAsset("collision", info.Collision); }
            if (model.LodCount > 1) Levels(root, info, model.LodCount);
            ctx.AddObjectToAsset("root", root); ctx.SetMainObject(root);
        }

        static void Bones(ModelInfo info, GlbSkin skin, Transform[] places)
        {
            int n = skin.JointNodes.Length; info.Bones = new Transform[n]; info.BoneNames = skin.Skeleton.Names; info.BoneParents = skin.Skeleton.Parents; info.BindPositions = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                // Animators say where every bone is in the root's space, so no bone may hang on another: its parent would move it a second time.
                var t = info.Bones[i] = places[skin.JointNodes[i]]; var at = info.BindPositions[i] = skin.Skeleton.BindPosition[i].ToUnity();
                t.SetParent(info.transform, false); t.localPosition = at; t.localRotation = skin.Skeleton.BindRotation[i].ToUnity(); t.localScale = Vector3.one;
            }
        }

        static Mesh Drawn(GlbMesh g, GlbNode node, GlbSkin skin)
        {
            var m = new Mesh { name = string.IsNullOrEmpty(g.Name) ? node.Name : g.Name, indexFormat = g.VertexCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; int n = g.VertexCount;
            m.SetVertices(Array.ConvertAll(g.Positions, v => v.ToUnity())); m.SetNormals(Array.ConvertAll(g.Normals, v => v.ToUnity())); if (g.Tangents.Length == n) m.SetTangents(Array.ConvertAll(g.Tangents, v => new Vector4(v.X, v.Y, v.Z, v.W)));
            if (g.Uv0.Length == n) m.SetUVs(0, Array.ConvertAll(g.Uv0, v => new Vector2(v.X, v.Y)));

            string shader = Materials.Find(g.Parts.Length > 0 ? g.Parts[0].Material : "").Shader;
            if (shader == "Chum/Creature" || shader == "Chum/Gore" || shader == "Chum/Carcass")
            {
                // Wounds and fur are painted on in bind-pose space, which the shader cannot know once the bones have moved everything.
                m.SetUVs(1, Array.ConvertAll(g.Positions, v => (skin != null ? v : Num.Vector3.Transform(v, node.ToModel)).ToUnity()));
                if (shader == "Chum/Carcass") m.SetColors(Array.ConvertAll(g.Colors, c => new Color32(Byte(c.X), Byte(c.Y), Byte(c.Z), Byte(c.W))));
            }
            else
            {
                m.SetUVs(1, g.Uv1.Length == n ? Array.ConvertAll(g.Uv1, v => new Vector2(v.X, v.Y)) : new Vector2[n]);
                m.SetColors(g.Colors.Length == n ? Array.ConvertAll(g.Colors, c => new Color32(Byte(c.X), Byte(c.Y), Byte(c.Z), Byte(c.W))) : Plain(n));
            }
            if (skin != null && g.Joints.Length == n * 4)
            {
                var w = new BoneWeight[n]; for (int i = 0; i < n; i++) w[i] = new BoneWeight { boneIndex0 = g.Joints[i * 4], boneIndex1 = g.Joints[i * 4 + 1], boneIndex2 = g.Joints[i * 4 + 2], boneIndex3 = g.Joints[i * 4 + 3], weight0 = g.Weights[i].X, weight1 = g.Weights[i].Y, weight2 = g.Weights[i].Z, weight3 = g.Weights[i].W };
                m.boneWeights = w; m.bindposes = Array.ConvertAll(skin.InverseBind, Columns);
            }
            m.subMeshCount = g.Parts.Length; for (int i = 0; i < g.Parts.Length; i++) { var run = new int[g.Parts[i].IndexCount]; Array.Copy(g.Indices, g.Parts[i].FirstIndex, run, 0, run.Length); m.SetTriangles(run, i, false); }
            m.RecalculateBounds(); if (skin == null) MeshUtility.Optimize(m);
            // The game never looks at these again, so the headset need not keep a second copy. The flag is set by hand because UploadMeshData would throw the data away before it is saved.
            var file = new SerializedObject(m); file.FindProperty("m_IsReadable").boolValue = false; file.ApplyModifiedPropertiesWithoutUndo(); return m;
        }

        /// <summary>All hulls of a model in one mesh, in the root's space. Stays readable: colliders are cooked at run time, at any scale.</summary>
        static Mesh Hull(string name, GlbModel model, List<GlbNode> nodes)
        {
            var at = new List<Vector3>(); var index = new List<int>();
            foreach (var n in nodes) { var g = model.Meshes[n.Mesh]; int first = at.Count; foreach (var p in g.Positions) at.Add(Num.Vector3.Transform(p, n.ToModel).ToUnity()); foreach (int i in g.Indices) index.Add(first + i); }
            var m = new Mesh { name = name + "_COL", indexFormat = at.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.SetVertices(at); m.SetTriangles(index, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        // A part without a simpler version of its own stays on at every distance; a simpler version without a namesake stands for the whole model.
        static void Levels(GameObject root, ModelInfo info, int count)
        {
            var levels = new LOD[count]; var on = new List<Renderer>();
            for (int l = 0; l < count; l++)
            {
                on.Clear(); var replaced = new HashSet<string>(); bool all = false;
                foreach (var p in info.Parts) if (p.Lod == l) on.Add(p.Renderer);
                if (l > 0)
                {
                    foreach (var p in info.Parts) if (p.Lod > 0 && p.Lod <= l) { string b = p.Renderer.name.Substring(0, p.Renderer.name.Length - 5); replaced.Add(b); all |= !Array.Exists(info.Parts, q => q.Lod == 0 && q.Renderer.name == b); }
                    if (!all) foreach (var p in info.Parts) if (p.Lod == 0 && !replaced.Contains(p.Renderer.name)) on.Add(p.Renderer);
                }
                levels[l] = new LOD(l == count - 1 ? 0 : l == 0 ? 0.10f : 0.03f, on.ToArray());
            }
            var group = root.AddComponent<LODGroup>(); group.SetLODs(levels); group.localReferencePoint = info.Bounds.center; group.size = Mathf.Max(info.Bounds.size.x, Mathf.Max(info.Bounds.size.y, info.Bounds.size.z));
        }

        static byte Byte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255), 0, 255);
        static Color32[] Plain(int n) { var c = new Color32[n]; for (int i = 0; i < n; i++) c[i] = new Color32(255, 255, 255, 0); return c; }
        // System.Numerics multiplies rows, Unity columns.
        static Matrix4x4 Columns(Num.Matrix4x4 m) => new Matrix4x4(new Vector4(m.M11, m.M12, m.M13, m.M14), new Vector4(m.M21, m.M22, m.M23, m.M24), new Vector4(m.M31, m.M32, m.M33, m.M34), new Vector4(m.M41, m.M42, m.M43, m.M44));
    }
}
