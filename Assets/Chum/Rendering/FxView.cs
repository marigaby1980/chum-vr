using System.Collections.Generic;
using Chum.Core;
using Chum.Presentation;
using UnityEngine;

namespace Chum.Rendering
{
    /// <summary>In the order of Chum.Presentation.FxBurst.</summary>
    public enum FxKind { SplashSmall, SplashBig, BreachColumn, Bubbles, WoodChips, StoneChips, Leaves, Sparks, SandPuff, Smoke, Explosion, ExplosionUnderwater, Rain, FireFlame, CraftPuff, HitFlash }

    /// <summary>Everything that flies about and is not gore. WorldView moves and draws it, because it needs the weather and the lights.</summary>
    public sealed class FxView : MonoBehaviour
    {
        internal static FxView Current { get; private set; }
        internal FxSim Sim { get; private set; }
        Quads quads; MeshFeed feed;

        public static FxView Create(Transform parent) { var g = new GameObject("Fx"); g.transform.SetParent(parent, false); return g.AddComponent<FxView>(); }

        void Awake()
        {
            Current = this; Sim = new FxSim(ChumGraphics.Desktop);
            quads = new Quads(ChumGraphics.Desktop ? 3400 : 1250); feed = new MeshFeed("Fx");
        }

        void OnDestroy() { feed?.Destroy(); if (Current == this) Current = null; }

        public void Play(FxKind kind, Vector3 position, Vector3 direction, float size = 1) => Sim.Play((FxBurst)(int)kind, position.ToNumerics(), direction.ToNumerics(), size);

        /// <summary>What stands on deck or ground this frame and darkens it. Add to it after everything has been placed.</summary>
        public ContactShade Shade => Sim.Shade;

        /// <summary>A looping effect (flame, smoke) that lives until the returned object is destroyed.</summary>
        public GameObject Attach(FxKind kind, Transform parent, Vector3 localPosition, float size = 1)
        {
            var g = new GameObject(kind.ToString()); g.transform.SetParent(parent, false); g.transform.localPosition = localPosition;
            g.AddComponent<FxAnchor>().Begin(Sim, (FxBurst)(int)kind, size); return g;
        }

        internal void Step(WorldState w, double now, float dt) { Sim.Shed(w, now, dt, place ??= OnBody); Sim.Torches(CampTorches.Lit(w.Hour) > 0.1f); Sim.Step(dt, now, w.Storm01, w.WindHeading, w.WindSpeed); }

        System.Func<MonsterState, System.Numerics.Vector3, System.Numerics.Vector3> place;

        /// <summary>A point of a monster's bind pose where the body drawn for it has it now.</summary>
        static System.Numerics.Vector3 OnBody(MonsterState m, System.Numerics.Vector3 bind)
        {
            foreach (var v in CreatureView.All) if (v.Animator is IMonsterAnimator a && (a.RootPosition - m.Position).LengthSquared() < 0.01f) return Skinning.Carry(a, bind);
            return m.Position + System.Numerics.Vector3.Transform(bind * m.Scale, m.Rotation);
        }

        internal void Draw(WorldState w, WorldLook look, Vector3 eye)
        {
            Sim.Build(quads, eye.ToNumerics());
            FxSim.Glows(quads, look.Lights, Mathf.Min(1, System.Numerics.Vector3.Dot(look.Daylight, new System.Numerics.Vector3(0.21f, 0.72f, 0.07f))), w.Storm01);
            var everywhere = new Bounds(eye, Vector3.one * 600); if (Warmup.Air) feed.Prime(new Quads(quads.Max).Mesh, "Fx", everywhere); feed.Upload(quads.Mesh, everywhere); feed.Draw("Fx");
        }
    }

    /// <summary>Carries a flame along with whatever burns.</summary>
    sealed class FxAnchor : MonoBehaviour
    {
        FxSim sim; FxBurst kind; float size; int id;

        public void Begin(FxSim sim, FxBurst kind, float size) { this.sim = sim; this.kind = kind; this.size = size; OnEnable(); }
        void OnEnable() { if (sim != null && id == 0) id = sim.Attach(kind, transform.position.ToNumerics(), size); }
        void OnDisable() { if (id != 0) sim.Remove(id); id = 0; }
        void LateUpdate() { if (id != 0) sim.Place(id, transform.position.ToNumerics()); }
    }

    /// <summary>What happens on the lens: blood, water drops, comfort vignette, damage pulse, fades. Parented to the eye camera.</summary>
    public sealed class VisorView : MonoBehaviour
    {
        readonly VisorSim sim = new VisorSim(); MeshFeed feed; Camera eye;

        public static VisorView Create(Camera eye) { var g = new GameObject("Visor"); g.transform.SetParent(eye.transform, false); var v = g.AddComponent<VisorView>(); v.eye = eye; return v; }

        void Awake() => feed = new MeshFeed("Visor");
        void OnDestroy() => feed?.Destroy();

        public void Blood(float amount) => sim.Blood(amount);
        public void Water(float amount) => sim.Water(amount);
        /// <summary>Whether the eyes are under water: blood is a haze there and sticks to nothing.</summary>
        public void Under(bool yes) => sim.Under(yes);
        public void SetDanger(float zeroToOne, float beat) => sim.Danger(zeroToOne, beat);
        public void SetComfortVignette(float zeroToOne) => sim.Tunnel(zeroToOne);
        public void SetFade(float zeroToOne, Color color) { var c = color.linear; sim.Fade(zeroToOne, new System.Numerics.Vector3(c.r, c.g, c.b)); }

        void LateUpdate()
        {
            if (!sim.Step(Time.deltaTime)) return;
            feed.Upload(sim.Mesh, new Bounds(transform.position, Vector3.one * 200)); feed.Draw("Visor", false, eye);
        }
    }

    /// <summary>Ropes: harpoon lines, anchor rope, sail lines. Call Set every frame the rope is there.</summary>
    public sealed class RopeView : MonoBehaviour
    {
        readonly MeshData rope = Tubes.NewRope(); MeshFeed feed;

        public static RopeView Create(Transform parent) { var g = new GameObject("Rope"); g.transform.SetParent(parent, false); return g.AddComponent<RopeView>(); }

        void Awake() => feed = new MeshFeed("Rope");
        void OnDestroy() => feed?.Destroy();

        public void Set(Vector3 from, Vector3 to, float restLength, float tension)
        {
            Tubes.Rope(rope, from.ToNumerics(), to.ToNumerics(), restLength, tension, Time.timeAsDouble);
            var box = new Bounds(from, Vector3.zero); box.Encapsulate(to); box.Expand(1 + Mathf.Max(0, restLength - Vector3.Distance(from, to)));
            feed.Upload(rope, box); feed.Draw("Rope", true);
        }
    }
}
