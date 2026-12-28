using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Chum.Audio
{
    /// <summary>
    /// Every sound effect by manifest name ("bite_crunch", "hand_slap_wood"). Picks one of the takes at random, never the same
    /// one twice running, and plays it from a pooled 3D source. Call from the main thread. All files are levelled against each
    /// other, so volume 1 is right unless this particular hit was softer than usual.
    /// </summary>
    public static class SoundBank
    {
        // How far each sound carries, in metres. Doubles as the list of what to load ahead, so that the first splash does not stutter.
        const string Reaches =
            "splash_small 22,splash_big 70,breach_out 90,hand_slap_sand 12,hand_slap_wood 16,hand_slap_rock 14,hand_slap_leaf 12,hand_slap_water 20,swim_stroke 14," +
            "chop_wood 55,mine_rock 55,pull_fiber 18,tree_fall 90,pickup 8,stash 8,unstash 8,craft_tick 12,craft_done 16,craft_fail 12,smash_craft 30,hammer_place 45," +
            "wood_break 80,metal_hit 50,throw_whoosh 14,spear_hit 40,harpoon_hit 55,rope_creak 18,rope_snap 45,ballista_fire 90,bite_crunch 60,flesh_tear 45,flesh_strain 45,bone_snap 45," +
            "gib_splat 45,blood_spray 25,gurgle_death 45,eat 12,drink 12,bandage 12,knife_cut 18,ripjaw_snap 45,ripjaw_hiss 45,ripjaw_death 70,hookmaw_groan 140," +
            "hookmaw_roar 200,hookmaw_death 200,leviathan_call 600,leviathan_roar 500,leviathan_death 600,explosion 320,explosion_underwater 220,ui_poke 6,ui_hover 4,ui_error 8," +
            "learn_recipe 14,respawn_gasp 20,beacon_lit 600,conch_blow 260,hunt_drum 30";
        const int Voices = 24;
        const float Surface = -.8f, Deep = -3f;     // between these depths a sound changes from "here in the water with us" to "somewhere below"

        sealed class Bank { public readonly List<AudioClip> Takes = new List<AudioClip>(3); public float Reach = 40, Since = -1; public int Last = -1, Burst; public bool Complete; }
        sealed class Voice { public AudioSource Source; public AudioLowPassFilter Muffle; public Transform Follow; public float Volume, Reach, Until, Audible; public bool Inside; }
        sealed class Looped { public AudioSource Source; public AudioLowPassFilter Muffle; public float Reach; }

        static readonly Dictionary<string, Bank> banks = new Dictionary<string, Bank>();
        static readonly List<Voice> voices = new List<Voice>();
        static readonly List<Looped> loops = new List<Looped>();
        static AnimationCurve plain, loopCurve;
        static float loopCurveFor = -1, depth;      // depth: 0 ears in the air .. 1 under water
        static Transform ears;
        static Pool pool;

        /// <summary>0..1, applied to everything except voices.</summary>
        public static float MasterVolume { get; set; } = 1;

        /// <summary>What "Full" means: the whole game sits this far under the voices. The sounds are made close to full scale, which in a headset was far too loud.</summary>
        public const float Mix = 0.35f;
        /// <summary>What every sound that is not a voice is multiplied by.</summary>
        internal static float Gain => MasterVolume * Mix;

        /// <summary>True while the wearer's ears are under water: everything played gets a low-pass and carries further. Set it every frame, before Ambience.Tick.</summary>
        public static bool ListenerUnderwater { get; set; }

        public static void Play(string name, Vector3 at, float volume = 1, float pitch = 1) => Start(name, at, null, volume, pitch, false);

        /// <summary>Inside the head, no distance: buttons, the respawn gasp, your own heartbeat.</summary>
        public static void PlayHere(string name, float volume = 1, float pitch = 1) => Start(name, default, null, volume, pitch, true);

        /// <summary>Plays from a moving object (a hand, a monster) until the clip ends.</summary>
        public static void PlayOn(string name, Transform follow, float volume = 1, float pitch = 1) { if (follow != null) Start(name, follow.position, follow, volume, pitch, false); }

        /// <summary>
        /// A looping 3D sound that lives until the returned source is destroyed. Its volume is yours to change; MasterVolume and
        /// the water are applied elsewhere. Null when there is no such sound.
        /// </summary>
        public static AudioSource Loop(string name, Transform parent, float volume = 1, float maxDistance = 25)
        {
            Wake();
            var clip = LoopClip(name); if (clip == null) return null;
            var g = new GameObject(name); g.transform.SetParent(parent, false);
            var s = g.AddComponent<AudioSource>(); Prepare(s, maxDistance);
            s.clip = clip; s.loop = true; s.volume = volume; s.timeSamples = Random.Range(0, clip.samples);
            var l = new Looped { Source = s, Muffle = g.AddComponent<AudioLowPassFilter>(), Reach = maxDistance }; l.Muffle.enabled = false;
            loops.Add(l); loopCurveFor = -1; s.Play(); return s;
        }

        /// <summary>The clip of a loop, for those who mix their own (Ambience).</summary>
        internal static AudioClip LoopClip(string name)
        {
            var c = Resources.Load<AudioClip>("Chum/Audio/" + name);
            if (c == null) Debug.LogWarning($"There is no looping sound called {name}."); return c;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { banks.Clear(); voices.Clear(); loops.Clear(); pool = null; ears = null; loopCurveFor = -1; depth = 0; MasterVolume = 1; ListenerUnderwater = false; }

        static void Wake()
        {
            if (pool != null) return;
            voices.Clear();
            var g = new GameObject("Sounds"); Object.DontDestroyOnLoad(g); pool = g.AddComponent<Pool>();
            for (int i = 0; i < Voices; i++)
            {
                var o = new GameObject("Voice " + i); o.transform.SetParent(g.transform, false);
                var v = new Voice { Source = o.AddComponent<AudioSource>(), Muffle = o.AddComponent<AudioLowPassFilter>() }; Prepare(v.Source, 40); v.Muffle.enabled = false; voices.Add(v);
            }
            if (banks.Count > 0) return;
            foreach (string pair in Reaches.Split(',')) { int cut = pair.IndexOf(' '); banks[pair.Substring(0, cut)] = new Bank { Reach = int.Parse(pair.Substring(cut + 1), System.Globalization.CultureInfo.InvariantCulture) }; }
        }

        static void Prepare(AudioSource s, float reach)
        {
            plain ??= Falloff(1);
            s.playOnAwake = false; s.spatialBlend = 1; s.dopplerLevel = 0; s.spread = 25; s.rolloffMode = AudioRolloffMode.Custom; s.minDistance = .3f; s.maxDistance = reach;
            s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, plain);
        }

        static float Carried(float x) => x >= 1 ? 0 : (1 - x * x) / (1 + 14 * x);   // like the real thing near by, but silent at the end of its reach
        static AnimationCurve Falloff(float gain)
        {
            var k = new Keyframe[13]; for (int i = 0; i < k.Length; i++) { float x = i / 12f; x *= x; k[i] = new Keyframe(x, Carried(x) * gain); }
            var c = new AnimationCurve(k); for (int i = 0; i < k.Length; i++) c.SmoothTangents(i, 0); return c;
        }

        static AudioClip Pick(Bank b, string name)
        {
            while (!b.Complete) { var c = Resources.Load<AudioClip>($"Chum/Audio/{name}_{b.Takes.Count + 1}"); if (c != null) b.Takes.Add(c); b.Complete = c == null || b.Takes.Count == 3; }
            if (b.Takes.Count == 0) return null;
            int i = b.Takes.Count == 1 ? 0 : Random.Range(0, b.Takes.Count - (b.Last >= 0 ? 1 : 0)); if (b.Last >= 0 && i >= b.Last && b.Takes.Count > 1) i++;
            return b.Takes[b.Last = i];
        }

        static void Start(string name, Vector3 at, Transform follow, float volume, float pitch, bool inside)
        {
            if (string.IsNullOrEmpty(name) || !(volume > 0)) return;
            Wake();
            if (!banks.TryGetValue(name, out var b)) banks[name] = b = new Bank();
            float now = Time.unscaledTime;
            if (now - b.Since > .06f) { b.Since = now; b.Burst = 0; }
            if (++b.Burst > 3) return;              // a raft coming apart is thirty planks at once; three of them already sound like all
            Hear();
            float away = inside || ears == null ? 0 : Vector3.Distance(ears.position, at), reach = b.Reach * Mathf.Lerp(1, 1.6f, depth), audible = volume * (inside ? 2 : Carried(away / reach));
            if (audible < .001f) return;
            Voice use = null;
            foreach (var v in voices) { if (now > v.Until) { use = v; break; } if (v.Audible < audible && (use == null || v.Audible < use.Audible)) use = v; }
            if (use == null) return;
            var clip = Pick(b, name); if (clip == null) { if (b.Since >= 0) Debug.LogWarning($"There is no sound called {name}."); b.Since = float.MaxValue; return; }
            pitch = Mathf.Clamp(pitch * Random.Range(.97f, 1.03f), .3f, 2.5f);
            float late = away > 40 ? away / Mathf.Lerp(340, 1480, depth) : 0;       // you see it before you hear it
            var s = use.Source; s.Stop(); s.clip = clip; s.pitch = pitch; s.loop = false; s.spatialBlend = inside ? 0 : 1; s.priority = inside ? 40 : 128; s.transform.position = at;
            use.Follow = follow; use.Volume = volume; use.Reach = b.Reach; use.Inside = inside; use.Audible = audible; use.Until = now + late + clip.length / pitch + .05f;
            Place(use); if (late > 0) s.PlayDelayed(late); else s.Play();
        }

        static void Place(Voice v)
        {
            if (v.Follow != null) v.Source.transform.position = v.Follow.position;
            v.Source.maxDistance = v.Reach * Mathf.Lerp(1, 1.6f, depth);
            v.Source.volume = Mathf.Clamp01(v.Volume * Gain * (v.Inside ? 1 : Water(v.Source.transform.position.y, v.Muffle)));
            if (v.Inside && v.Muffle.enabled) v.Muffle.enabled = false;
        }

        /// <summary>What the surface does to a sound at this height: from the other side of it only a dull thud gets through. Returns the loss.</summary>
        static float Water(float y, AudioLowPassFilter f)
        {
            float below = Mathf.InverseLerp(Surface, Deep, y), through = Mathf.Abs(depth - (depth > .5f ? Mathf.InverseLerp(.3f, -.3f, y) : below)), muffled = Mathf.Max(depth * .62f, through);
            bool on = muffled > .02f; if (f.enabled != on) f.enabled = on;
            if (on) f.cutoffFrequency = 20000 * Mathf.Pow(.025f, muffled);          // 2 kHz with both under water, 500 Hz through the surface
            return 1 - .55f * through;
        }

        static void Hear()
        {
            if (ears != null && ears.gameObject.activeInHierarchy) return;
            var l = Object.FindFirstObjectByType<AudioListener>(); ears = l != null ? l.transform : null;
        }

        /// <summary>Moves the sources along, and loads what will be needed while nothing is happening yet.</summary>
        sealed class Pool : MonoBehaviour
        {
            void LateUpdate()
            {
                depth = Mathf.MoveTowards(depth, ListenerUnderwater ? 1 : 0, Time.unscaledDeltaTime * 9); float now = Time.unscaledTime;
                foreach (var v in voices) if (now <= v.Until) Place(v);
                bool louder = loopCurveFor != Gain; if (louder) { loopCurve = Falloff(loopCurveFor = Gain); }
                for (int i = loops.Count - 1; i >= 0; i--)
                {
                    var l = loops[i]; if (l.Source == null) { loops.RemoveAt(i); continue; }
                    if (louder) l.Source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, loopCurve);
                    l.Source.maxDistance = l.Reach * Mathf.Lerp(1, 1.4f, depth) * Water(l.Source.transform.position.y, l.Muffle);
                }
            }

            IEnumerator Start()
            {
                foreach (string name in new List<string>(banks.Keys))
                    for (int i = 1; i <= 3; i++)
                    {
                        var b = banks[name]; if (b.Complete || b.Takes.Count >= i) continue;
                        var r = Resources.LoadAsync<AudioClip>($"Chum/Audio/{name}_{i}"); yield return r;
                        if (!b.Complete && b.Takes.Count == i - 1 && r.asset is AudioClip c) { b.Takes.Add(c); b.Complete = i == 3; }
                    }
            }
        }
    }
}
