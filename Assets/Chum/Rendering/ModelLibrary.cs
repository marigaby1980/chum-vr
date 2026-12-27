using System.Collections.Generic;
using Chum.Presentation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Chum.Rendering
{
    /// <summary>Models by manifest name. Prefabs come from Resources/Chum/Models; they get the shared materials when they are first asked for.</summary>
    public static class ModelLibrary
    {
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();

        /// <summary>Null when there is no such model; says so once.</summary>
        public static GameObject Prefab(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (prefabs.TryGetValue(name, out var p) && (p != null || ReferenceEquals(p, null))) return p;
            if (Warmup.Done) Warmup.Late.Add(name);
            p = Resources.Load<GameObject>("Chum/Models/" + name);
            if (p == null) { p = null; Debug.LogWarning("Model " + name + " is missing from Resources/Chum/Models."); }
            else if (p.TryGetComponent(out ModelInfo info)) Dress(info);
            return prefabs[name] = p;
        }

        /// <summary>A model that was loaded on the side.</summary>
        internal static void Keep(string name, GameObject p) { if (prefabs.TryGetValue(name, out var have) && have != null) return; if (p.TryGetComponent(out ModelInfo info)) Dress(info); prefabs[name] = p; }

        static void Dress(ModelInfo info)
        {
            if (info.Dressed) return;
            foreach (var part in info.Parts)
            {
                if (part.Renderer == null) continue;
                var all = new Material[part.Materials.Length]; bool casts = true;
                for (int i = 0; i < all.Length; i++)
                {
                    string slot = part.Renderer.name == "sail" && part.Materials[i] == "Leaf" ? "Sail" : part.Materials[i];
                    all[i] = ChumMaterials.Get(slot); casts &= Materials.Find(slot).CastsShadows;
                }
                part.Renderer.sharedMaterials = all;
                part.Renderer.shadowCastingMode = casts ? ShadowCastingMode.On : ShadowCastingMode.Off;
                part.Renderer.lightProbeUsage = LightProbeUsage.Off; part.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                part.Renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
            info.Dressed = true;
        }

        internal static ModelInfo Info(string name) { var p = Prefab(name); return p != null && p.TryGetComponent(out ModelInfo info) ? info : null; }

        /// <summary>Instantiate visuals only (no colliders). Child nodes keep their manifest names. Null when the model is missing.</summary>
        public static GameObject Spawn(string name, Transform parent)
        {
            var p = Prefab(name); if (p == null) return null;
            var g = Object.Instantiate(p, parent, false); g.name = name; return g;
        }

        /// <summary>Collision hull: the _COL node's mesh if the model has one, else null.</summary>
        public static Mesh CollisionMesh(string name) { var info = Info(name); return info != null ? info.Collision : null; }
    }

    /// <summary>One level of detail of a rigid model, ready to be drawn at many places with one call per material.</summary>
    sealed class Stamp
    {
        const int PerCall = 500;                        // what fits into a 64 kB constant buffer
        struct Piece { public Mesh Mesh; public int Submesh; public Material Material; public Matrix4x4 Local; public bool AtRoot; public ShadowCastingMode Shadows; }

        readonly Piece[] pieces; Matrix4x4[] moved = new Matrix4x4[0];

        Stamp(List<Piece> p) { pieces = p.ToArray(); }

        /// <summary>One stamp per level of detail; empty when the model is missing.</summary>
        public static Stamp[] Of(string model)
        {
            var info = ModelLibrary.Info(model); if (info == null) return new Stamp[0];
            int lods = 0; foreach (var part in info.Parts) lods = Mathf.Max(lods, part.Lod + 1);
            var all = new Stamp[lods]; var root = info.transform.worldToLocalMatrix;
            for (int lod = 0; lod < lods; lod++)
            {
                var found = new List<Piece>();
                foreach (var part in info.Parts)
                {
                    if (part.Lod != lod || part.Renderer == null || !part.Renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) continue;
                    var local = root * part.Renderer.transform.localToWorldMatrix; var materials = part.Renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++) found.Add(new Piece { Mesh = filter.sharedMesh, Submesh = i, Material = materials[i], Local = local, AtRoot = local.isIdentity, Shadows = part.Renderer.shadowCastingMode });
                }
                all[lod] = new Stamp(found);
            }
            return all;
        }

        public void Draw(Matrix4x4[] at, int count, in Bounds where, int layer = 0, MaterialPropertyBlock extra = null)
        {
            if (count == 0) return;
            foreach (var p in pieces)
            {
                var m = at;
                if (!p.AtRoot) { if (moved.Length < count) moved = new Matrix4x4[Mathf.Max(count, 64)]; for (int i = 0; i < count; i++) moved[i] = at[i] * p.Local; m = moved; }
                var how = new RenderParams(p.Material) { worldBounds = where, shadowCastingMode = p.Shadows, receiveShadows = true, layer = layer, matProps = extra };
                for (int i = 0; i < count; i += PerCall) Graphics.RenderMeshInstanced(how, p.Mesh, p.Submesh, m, Mathf.Min(PerCall, count - i), i);
            }
        }
    }
}
