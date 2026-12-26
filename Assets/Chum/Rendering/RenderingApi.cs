using System;
using System.Collections.Generic;
using Chum.Core;
using Chum.Presentation;
using UnityEngine;

namespace Chum.Rendering
{
    // The surface Chum.Game codes against. GFX replaces these bodies; the signatures are agreed with VR.

    public enum QualityTier { Quest, Desktop }

    public static class ChumGraphics
    {
        /// <summary>Call once before anything is spawned: builds texture arrays, picks shader keywords and gore budgets for the tier.</summary>
        public static void Initialize(QualityTier tier) { Tier = tier; }
        public static QualityTier Tier { get; private set; }
    }

    /// <summary>Models by manifest name. Prefabs come from Resources/Chum/Models and already carry the right shared material.</summary>
    public static class ModelLibrary
    {
        public static GameObject Prefab(string name) => Resources.Load<GameObject>("Chum/Models/" + name);
        /// <summary>Instantiate visuals only (no colliders). Child nodes keep their manifest names.</summary>
        public static GameObject Spawn(string name, Transform parent) => UnityEngine.Object.Instantiate(Prefab(name), parent, false);
        /// <summary>Collision hull: the _COL node's mesh if the model has one, else null.</summary>
        public static Mesh CollisionMesh(string name) => null;
    }

    /// <summary>Island ground, scenery, ocean, sky, fog, weather and their light, all driven from WorldState every frame. Also creates the ground and scenery colliders.</summary>
    public sealed class WorldView : MonoBehaviour
    {
        public static WorldView Create(Transform parent) { var g = new GameObject("World"); g.transform.SetParent(parent, false); return g.AddComponent<WorldView>(); }
        /// <summary>Call every frame before rendering. now is IClientSession.RenderTime.</summary>
        public void Render(WorldState world, double now, Camera eye) { }
        /// <summary>Tint the water with what the gore simulation spilled.</summary>
        public void SetBlood(BloodCloud[] clouds, int count) { }
    }

    /// <summary>Drives one skinned creature from an animator, including wounds, missing limbs, fur colour and glow.</summary>
    public sealed class CreatureView : MonoBehaviour
    {
        public static CreatureView Create(string model, Transform parent) { var g = new GameObject(model); g.transform.SetParent(parent, false); return g.AddComponent<CreatureView>(); }
        public SkeletonDef Skeleton { get; private set; } = new SkeletonDef();
        public Transform Bone(string name) => transform;
        public void Apply(ICreatureAnimator animator, List<WoundMark> wounds, double now) { }
        public void SetApe(uint furColor, LimbFlags lost, bool hideHeadFromOwner) { }
    }

    /// <summary>Draws a GoreSim: droplets, chunks, splats, guts.</summary>
    public sealed class GoreView : MonoBehaviour
    {
        public static GoreView Create(Transform parent) { var g = new GameObject("Gore"); g.transform.SetParent(parent, false); return g.AddComponent<GoreView>(); }
    }

    public enum FxKind { SplashSmall, SplashBig, BreachColumn, Bubbles, WoodChips, StoneChips, Leaves, Sparks, SandPuff, Smoke, Explosion, ExplosionUnderwater, Rain, FireFlame, CraftPuff, HitFlash }

    /// <summary>Everything that flies about and is not gore.</summary>
    public sealed class FxView : MonoBehaviour
    {
        public static FxView Create(Transform parent) { var g = new GameObject("Fx"); g.transform.SetParent(parent, false); return g.AddComponent<FxView>(); }
        public void Play(FxKind kind, Vector3 position, Vector3 direction, float size = 1) { }
        /// <summary>A looping effect (flame, smoke) that lives until the returned object is destroyed.</summary>
        public GameObject Attach(FxKind kind, Transform parent, Vector3 localPosition, float size = 1) => new GameObject(kind.ToString());
    }

    /// <summary>What happens on the lens: blood, water drops, comfort vignette, damage pulse, fades. Parented to the eye camera.</summary>
    public sealed class VisorView : MonoBehaviour
    {
        public static VisorView Create(Camera eye) { var g = new GameObject("Visor"); g.transform.SetParent(eye.transform, false); return g.AddComponent<VisorView>(); }
        public void Blood(float amount) { }
        public void Water(float amount) { }
        public void SetDanger(float zeroToOne, float beat) { }
        public void SetComfortVignette(float zeroToOne) { }
        public void SetFade(float zeroToOne, Color color) { }
    }

    /// <summary>Ropes: harpoon lines, anchor rope, sail lines.</summary>
    public sealed class RopeView : MonoBehaviour
    {
        public static RopeView Create(Transform parent) { var g = new GameObject("Rope"); g.transform.SetParent(parent, false); return g.AddComponent<RopeView>(); }
        public void Set(Vector3 from, Vector3 to, float restLength, float tension) { }
    }
}
