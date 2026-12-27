using System.Collections.Generic;
using Chum.Core;
using UnityEngine;

namespace Chum.Audio
{
    /// <summary>
    /// The background: sea, jungle, wind, rain, the muffled deep, and the tension layers and heartbeat that follow the local
    /// player's hunt clock. One per scene. Fires and rafts bring their own loops along with their models.
    /// </summary>
    public sealed class Ambience : MonoBehaviour
    {
        public static Ambience Create(Transform parent) { var g = new GameObject("Ambience"); g.transform.SetParent(parent, false); return g.AddComponent<Ambience>(); }

        /// <summary>0..1: where the heartbeat is right now, 1 on the thump. Drive haptics and the visor with it so they land together.</summary>
        public float HeartBeat { get; private set; }

        /// <summary>One background, fading towards the level it should have.</summary>
        sealed class Bed
        {
            public readonly AudioSource Source; readonly AudioLowPassFilter dull; readonly float speed; float level;
            public Bed(Transform parent, string name, float speed, bool outside)
            {
                var g = new GameObject(name); g.transform.SetParent(parent, false); Source = g.AddComponent<AudioSource>(); this.speed = speed;
                Source.clip = SoundBank.LoopClip(name); Source.loop = true; Source.playOnAwake = false; Source.spatialBlend = 0; Source.volume = 0; Source.priority = 20;
                if (outside) { dull = g.AddComponent<AudioLowPassFilter>(); dull.cutoffFrequency = 420; dull.enabled = false; }
            }
            public float Level => level;
            public void Go(float target, float dt, bool under, float from = -1)
            {
                if (Source.clip == null) return;
                level = Mathf.MoveTowards(level, Mathf.Clamp01(target), dt * speed); Source.volume = level * SoundBank.MasterVolume;
                if (dull != null && dull.enabled != under) dull.enabled = under;
                if (level > .001f && !Source.isPlaying) { Source.time = from >= 0 ? from % Source.clip.length : Random.value * Source.clip.length * .98f; Source.Play(); }
                else if (level <= .001f && Source.isPlaying) Source.Stop();
            }
        }

        Bed calm, storm, day, night, wind, rain, deep, low, high, slow, fast;
        float sea = .5f, jungle; int probe; Bed[] all;

        void Awake()
        {
            calm = new Bed(transform, "amb_ocean_calm", .5f, true); storm = new Bed(transform, "amb_ocean_storm", .4f, true); day = new Bed(transform, "amb_jungle_day", .4f, true); night = new Bed(transform, "amb_jungle_night", .4f, true);
            wind = new Bed(transform, "amb_wind", .4f, true); rain = new Bed(transform, "rain_loop", .5f, true); deep = new Bed(transform, "amb_underwater", 5, false);
            low = new Bed(transform, "tension_low", .45f, false); high = new Bed(transform, "tension_high", .8f, false); slow = new Bed(transform, "heartbeat_slow", 2.5f, false); fast = new Bed(transform, "heartbeat_fast", 3.5f, false);
            all = new[] { calm, storm, day, night, wind, rain, deep, low, high, slow, fast };
        }

        /// <summary>Call every frame, after setting SoundBank.ListenerUnderwater. ears is the main camera's transform; now is IClientSession.RenderTime.</summary>
        public void Tick(WorldState world, PlayerState local, Transform ears, double now)
        {
            if (world == null || ears == null) { Silence(); return; }
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f), s = world.Storm01; var p = ears.position;
            bool under = SoundBank.ListenerUnderwater;
            Probe(p, dt);

            // Above
            float light = Mathf.Clamp01(Mathf.Min(world.Hour - 5.3f, 20f - world.Hour)), air = under ? .12f : 1, open = Mathf.Sqrt(sea);
            calm.Go(open * (1 - .85f * s) * air, dt, under); storm.Go(open * Mathf.SmoothStep(0, 1, (s - .2f) / .65f) * air * (under ? 3 : 1), dt, under);
            day.Go(jungle * light * (1 - .6f * s) * air, dt, under); night.Go(jungle * (1 - light) * (1 - .5f * s) * air, dt, under);
            wind.Go((Mathf.Clamp01((world.WindSpeed - 3) / 16) * .8f + Mathf.Clamp01(p.y / 70) * .6f + s * .3f) * air, dt, under); rain.Go(Mathf.SmoothStep(0, 1, (s - .45f) / .4f) * air * (under ? 2 : 1), dt, under);
            deep.Go(under ? 1 : 0, dt, false);

            // What is coming
            var phase = local != null && local.Life == LifeState.Alive ? local.Hunt : HuntPhase.Safe; float m = local != null ? local.HuntMeter : 0;
            bool noticed = phase == HuntPhase.Noticed, closing = phase == HuntPhase.Closing, swarm = phase == HuntPhase.Swarm;
            low.Go(noticed ? Mathf.Lerp(.25f, .75f, (m - .15f) / .45f) : closing || swarm ? .9f : phase == HuntPhase.Cooling ? m * .5f : 0, dt, false);
            high.Go(closing ? Mathf.Lerp(.2f, .85f, (m - .6f) / .4f) : swarm ? 1 : 0, dt, false);
            slow.Go(noticed ? Mathf.Lerp(.55f, .9f, (m - .15f) / .45f) : phase == HuntPhase.Cooling ? Mathf.Min(.6f, m) : 0, dt, false, fast.Level > 0 ? fast.Source.time : 0);
            fast.Go(closing || swarm ? 1 : 0, dt, false, slow.Level > 0 ? slow.Source.time : 0);
            HeartBeat = Mathf.Max(Pulse(slow, 1, .3f), Pulse(fast, .5f, .17f));
            Notice(world);
        }

        // Two things the server sends no event for, but the world shows: a loaded ballista that no longer is, and stumps that pump.
        readonly HashSet<int> loaded = new HashSet<int>(); readonly Dictionary<byte, AudioSource> stumps = new Dictionary<byte, AudioSource>(); readonly List<byte> dry = new List<byte>();
        void Notice(WorldState world)
        {
            foreach (var s in world.Structures.Values)
                if (s.Kind == StructureKind.Ballista) { if (s.Active) loaded.Add(s.Id); else if (loaded.Remove(s.Id)) SoundBank.Play("ballista_fire", U(world.WorldPosition(s))); }

            dry.Clear(); foreach (var id in stumps.Keys) if (!world.Players.TryGetValue(id, out var p) || !Pumps(p)) dry.Add(id);
            foreach (byte id in dry) { if (stumps[id] != null) Destroy(stumps[id].gameObject); stumps.Remove(id); }
            foreach (var p in world.Players.Values)
            {
                if (!Pumps(p)) continue;
                if (!stumps.TryGetValue(p.Id, out var s) || s == null) { stumps[p.Id] = s = SoundBank.Loop("blood_spurt_loop", transform, 1, 18); if (s == null) continue; }
                s.transform.position = U(p.Pose.Head) + Vector3.down * .55f; s.volume = Mathf.Clamp01(.35f + p.Bleeding * .2f);
            }
        }
        static bool Pumps(PlayerState p) => p.Life == LifeState.Alive && p.Bleeding > .05f && (p.LostLimbs & (LimbFlags.LegLeft | LimbFlags.LegRight | LimbFlags.ArmLeft | LimbFlags.ArmRight)) != 0;

        void OnDisable() => Silence();

        void Silence()
        {
            HeartBeat = 0; if (all != null) foreach (var b in all) b.Go(0, 1000, false);
            loaded.Clear(); foreach (var s in stumps.Values) if (s != null) Destroy(s.gameObject); stumps.Clear();
        }

        /// <summary>Feels its way around, two spots a frame, to learn how much of what lies about the listener is sea and how much is forest.</summary>
        void Probe(Vector3 p, float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                probe++; float a = probe * 2.39996f, r = 4 + 44 * ((probe * .618034f) % 1), x = p.x + Mathf.Cos(a) * r, z = p.z + Mathf.Sin(a) * r, k = Mathf.Min(1, dt * .9f);
                bool wet = WorldGen.Depth(x, z) > 0; sea += ((wet ? 1 : 0) - sea) * k;
                var ground = wet ? SurfaceKind.Sand : WorldGen.Surface(x, z); jungle += ((ground == SurfaceKind.JungleSoil ? 1 : ground == SurfaceKind.Grass ? .7f : 0) - jungle) * k;
            }
        }

        static float Pulse(Bed b, float period, float second)
        {
            if (b.Level < .01f || !b.Source.isPlaying) return 0;
            float t = b.Source.time % period, e = Mathf.Exp(-t / .11f); if (t >= second) e = Mathf.Max(e, .6f * Mathf.Exp(-(t - second) / .09f)); return e * b.Level;
        }

        static Vector3 U(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
