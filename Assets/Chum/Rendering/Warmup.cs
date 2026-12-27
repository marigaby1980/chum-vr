using System.Collections.Generic;
using Chum.Presentation;
using UnityEngine;

namespace Chum.Rendering
{
    /// <summary>
    /// The first time a headset draws something it has to get ready for it, and that takes longer than a frame: the first splash, the first bite and the first death
    /// would each be a jolt. So while it is still dark every model is loaded and one of everything is drawn, too small to be seen. Once per start of the app.
    /// </summary>
    public static class Warmup
    {
        const int OnTheWay = 8; const float Budget = 0.010f, Tiny = 0.002f;

        /// <summary>Everything is ready. The view may brighten.</summary>
        public static bool Done { get; private set; }
        /// <summary>How much of it is done, 0 .. 1.</summary>
        public static float Share => Done ? 1 : waiting == null ? 0 : models / (float)Mathf.Max(1, models + loading.Count + waiting.Count);
        /// <summary>For a few frames near the end: whatever is made of drops, foam and ropes draws itself once, with nothing in it.</summary>
        internal static bool Air => air > 0;
        /// <summary>Models that were first asked for later than that. Should stay empty.</summary>
        public static readonly List<string> Late = new List<string>();

        static Queue<string> waiting; static readonly List<(string Name, ResourceRequest File)> loading = new List<(string, ResourceRequest)>(); static readonly List<GameObject> drawn = new List<GameObject>();
        static readonly Matrix4x4[] one = new Matrix4x4[1]; static MeshFeed rope, hanging; static int air, models; static float began;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Begin() { Done = false; waiting = null; loading.Clear(); drawn.Clear(); Late.Clear(); air = models = 0; }

        /// <summary>Call every frame before anything else is drawn.</summary>
        internal static void Step(Transform root, Vector3 eye, Vector3 ahead)
        {
            if (Done) return;
            if (waiting == null) { waiting = new Queue<string>(ModelNames.All()); began = Time.realtimeSinceStartup; }
            foreach (var g in drawn) if (g != null) Object.Destroy(g); drawn.Clear();                         // seen for one frame, by both eyes and by the sun
            while (loading.Count < OnTheWay && waiting.Count > 0) { string n = waiting.Dequeue(); loading.Add((n, Resources.LoadAsync<GameObject>("Chum/Models/" + n))); }

            var at = eye + ahead * 1.2f; var everywhere = new Bounds(eye, Vector3.one * 100); float from = Time.realtimeSinceStartup;
            for (int i = 0; i < loading.Count && Time.realtimeSinceStartup - from < Budget; i++)
            {
                if (!loading[i].File.isDone) continue;
                var (name, file) = loading[i]; loading.RemoveAt(i--); if (!(file.asset is GameObject model)) continue;
                ModelLibrary.Keep(name, model); Show(name, root, at, everywhere, null); models++;
                if (name == "raft_plank_deck") { Show(name, root, at, everywhere, ChumMaterials.Ghost(true)); Show(name, root, at, everywhere, ChumMaterials.Ghost(false)); }
            }
            if (loading.Count > 0 || waiting.Count > 0) return;

            if (air == 0) air = 4;
            else if (--air == 0) { Done = true; rope?.Destroy(); hanging?.Destroy(); rope = hanging = null; System.GC.Collect(); Debug.Log($"Warm-up: {models} models in {Time.realtimeSinceStartup - began:0.0} s."); return; }
            (rope ??= new MeshFeed("Rope")).Prime(Tubes.NewRope(), "Rope", everywhere, true); (hanging ??= new MeshFeed("Hanging guts")).Prime(Tubes.NewGuts(8), "Guts", everywhere, true);
        }

        /// <summary>Both ways of drawing it: as a thing of its own and, unless it has bones, as one of many.</summary>
        static void Show(string name, Transform root, Vector3 at, in Bounds everywhere, Material instead)
        {
            var g = ModelLibrary.Spawn(name, root); if (g == null) return;
            g.transform.SetPositionAndRotation(at, Quaternion.identity); g.transform.localScale = Vector3.one * Tiny; drawn.Add(g); if (g.TryGetComponent(out LODGroup levels)) levels.ForceLOD(0);
            if (instead != null) { foreach (var r in g.GetComponentsInChildren<Renderer>(true)) { var all = r.sharedMaterials; for (int i = 0; i < all.Length; i++) all[i] = instead; r.sharedMaterials = all; } return; }
            one[0] = Matrix4x4.TRS(at, Quaternion.identity, Vector3.one * Tiny); foreach (var level in Stamp.Of(name)) level.Draw(one, 1, everywhere);
        }
    }
}
