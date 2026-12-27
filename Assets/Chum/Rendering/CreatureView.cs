using System;
using System.Collections.Generic;
using Chum.Core;
using Chum.Presentation;
using UnityEngine;

namespace Chum.Rendering
{
    /// <summary>Drives one skinned creature from an animator, including wounds, missing limbs, fur colour and glow.</summary>
    public sealed class CreatureView : MonoBehaviour
    {
        /// <summary>Every body there is, for the lights they carry.</summary>
        internal static readonly List<CreatureView> All = new List<CreatureView>();
        internal ICreatureAnimator Animator { get; private set; }
        internal MonsterKind Kind { get; private set; }

        static readonly int lookId = Shader.PropertyToID("_Look"), look2Id = Shader.PropertyToID("_Look2"), age0Id = Shader.PropertyToID("_WoundAge0"), age1Id = Shader.PropertyToID("_WoundAge1"), furId = Shader.PropertyToID("_Fur");
        static readonly int[] woundIds = { Shader.PropertyToID("_Wound0"), Shader.PropertyToID("_Wound1"), Shader.PropertyToID("_Wound2"), Shader.PropertyToID("_Wound3"), Shader.PropertyToID("_Wound4"), Shader.PropertyToID("_Wound5"), Shader.PropertyToID("_Wound6"), Shader.PropertyToID("_Wound7") };

        public SkeletonDef Skeleton { get; private set; } = new SkeletonDef();

        string model; Transform[] bones = Array.Empty<Transform>(); readonly List<Material> own = new List<Material>(); readonly List<Renderer> body = new List<Renderer>(), heads = new List<Renderer>(), stumps = new List<Renderer>(), carcass = new List<Renderer>();
        readonly System.Numerics.Vector4[] wounds = new System.Numerics.Vector4[8]; readonly float[] ages = new float[8];
        GameObject ribs; bool shown = true, onlyRibs; int cut = -1; uint fur; LimbFlags lost = (LimbFlags)255; int headLayer; MeshData gutTube; MeshFeed guts;

        public static CreatureView Create(string model, Transform parent)
        {
            var g = ModelLibrary.Spawn(model, parent); if (g == null) { g = new GameObject(model); g.transform.SetParent(parent, false); }
            var v = g.AddComponent<CreatureView>(); v.Begin(model); return v;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);
        void OnDestroy() { foreach (var m in own) Destroy(m); guts?.Destroy(); }

        void Begin(string name)
        {
            model = name; if (!TryGetComponent(out ModelInfo info)) return;
            foreach (MonsterKind k in Enum.GetValues(typeof(MonsterKind))) if (MonsterTable.Get(k)?.Model == name) Kind = k;
            bones = info.Bones; int n = bones.Length;
            Skeleton = new SkeletonDef { Names = info.BoneNames, Parents = info.BoneParents, BindPosition = new System.Numerics.Vector3[n], BindRotation = new System.Numerics.Quaternion[n] };
            for (int i = 0; i < n; i++) { Skeleton.BindPosition[i] = info.BindPositions[i].ToNumerics(); Skeleton.BindRotation[i] = System.Numerics.Quaternion.Identity; }
            foreach (var part in info.Parts) { Personal(part.Renderer); body.Add(part.Renderer); if (part.Renderer.name.StartsWith("ape_head", StringComparison.Ordinal)) heads.Add(part.Renderer); }
            if (name == "ape") Stumps();
        }

        /// <summary>Wounds and fur differ from body to body, so each has its own copies of the shared materials; that also keeps the SRP Batcher happy.</summary>
        void Personal(Renderer r)
        {
            var m = r.sharedMaterials;
            for (int i = 0; i < m.Length; i++)
            {
                Material mine = null; foreach (var o in own) if (o.name == m[i].name) mine = o;
                if (mine == null) { mine = new Material(m[i]) { name = m[i].name }; own.Add(mine); }
                m[i] = mine;
            }
            r.sharedMaterials = m;
        }

        void Stumps() => Ride(CreatureParts.Stumps, stumps);

        void Ride(string extra, List<Renderer> into)
        {
            var g = ModelLibrary.Spawn(extra, transform); if (g == null || !g.TryGetComponent(out ModelInfo info)) return;
            foreach (var part in info.Parts)
            {
                if (part.Renderer is SkinnedMeshRenderer s)
                {
                    // Modelled in the same bind pose: they ride on this body's bones.
                    var b = new Transform[info.BoneNames.Length]; for (int i = 0; i < b.Length; i++) { int k = Skeleton.Find(info.BoneNames[i]); b[i] = k >= 0 ? bones[k] : transform; }
                    s.bones = b; s.rootBone = transform;
                }
                Personal(part.Renderer); part.Renderer.enabled = false; into.Add(part.Renderer);
            }
        }

        /// <summary>The live transform of a bone after Apply; the root when there is no such bone.</summary>
        public Transform Bone(string name) { int i = Skeleton.Find(name); return i >= 0 ? bones[i] : transform; }

        public void Apply(ICreatureAnimator animator, List<WoundMark> marks, double now)
        {
            Animator = animator; bool visible = animator.RootScale > 0.0001f; var look = animator.Look; bool bare = CreatureParts.OnlyRibs(look); int stage = CreatureParts.IsCarcass(look) ? CreatureParts.Stage(look) : -1;
            if (visible != shown || bare != onlyRibs || stage != cut) { shown = visible; onlyRibs = bare; cut = stage; Show(); }
            if (!visible) return;
            transform.SetPositionAndRotation(animator.RootPosition.ToUnity(), animator.RootRotation.ToUnity()); transform.localScale = Vector3.one * animator.RootScale;
            var pose = animator.Pose; int n = Mathf.Min(pose.Length, bones.Length);
            for (int i = 0; i < n; i++)
            {
                ref readonly var p = ref pose[i]; var b = bones[i];
                b.SetLocalPositionAndRotation(p.Position.ToUnity(), p.Rotation.ToUnity()); b.localScale = new Vector3(p.Scale, p.Scale, p.Scale);
            }
            Materials.Creature(look, marks, now, out var first, out var second, wounds, ages);
            foreach (var m in own)
            {
                m.SetVector(lookId, first.ToUnity4()); m.SetVector(look2Id, second.ToUnity4());
                m.SetVector(age0Id, new Vector4(ages[0], ages[1], ages[2], ages[3])); m.SetVector(age1Id, new Vector4(ages[4], ages[5], ages[6], ages[7]));
                for (int i = 0; i < 8; i++) m.SetVector(woundIds[i], wounds[i].ToUnity4());
            }
            if (animator is MonsterAnimator a && a.GutCount > 1)
            {
                gutTube ??= Tubes.NewGuts(a.Guts.Length); guts ??= new MeshFeed("Hanging guts"); gutTube.Clear();
                Tubes.Along(gutTube, new ReadOnlySpan<System.Numerics.Vector3>(a.Guts, 0, a.GutCount), a.GutRadius, Tubes.GutSides, 0.28f, 0, 1);
                guts.Upload(gutTube, new Bounds(transform.position, Vector3.one * 30)); guts.Draw("Guts", true);
            }
        }

        void Show()
        {
            if (cut >= 0 && carcass.Count == 0) Ride(CreatureParts.Carcass(model), carcass);
            bool dead = cut >= 0 && carcass.Count > 0; foreach (var r in carcass) r.enabled = shown && dead && CreatureParts.ShowsCut(r.name, cut);
            foreach (var r in body) r.enabled = shown && !onlyRibs && !dead;
            foreach (var r in stumps) r.enabled = shown && CreatureParts.Shows(r.name, lost);
            if (onlyRibs && ribs == null) { ribs = ModelLibrary.Spawn(CreatureParts.Ribs(model), transform); if (ribs == null) { foreach (var r in body) r.enabled = shown; return; } }
            if (ribs != null) ribs.SetActive(shown && onlyRibs);
        }

        public void SetApe(uint furColor, LimbFlags lostLimbs, bool hideHeadFromOwner)
        {
            if (furColor != fur) { fur = furColor; var c = Materials.Linear(furColor); foreach (var m in own) m.SetVector(furId, new Vector4(c.X, c.Y, c.Z, 1)); }
            if (lostLimbs != lost) { lost = lostLimbs; Show(); }
            int layer = hideHeadFromOwner ? Layers.OwnHead : 0;
            if (layer != headLayer) { headLayer = layer; foreach (var r in heads) r.gameObject.layer = layer; }
        }
    }
}
