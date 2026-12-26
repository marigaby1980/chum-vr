using System.Collections.Generic;
using System.Diagnostics;
using Chum.Core;
using Chum.Net;
using UnityEngine;
using N = System.Numerics;

namespace Chum.Voice
{
    /// <summary>
    /// Everybody else's voices, placed where their mouths are. All of them are mixed by VoiceMixer (engine-free, tested) and
    /// leave through one flat AudioSource, so direction, distance and water sound the same on every platform.
    /// </summary>
    public sealed class VoiceHub : MonoBehaviour
    {
        static readonly N.Vector3 MouthFromEyes = new N.Vector3(0, -0.08f, 0.09f);

        VoiceMixer mixer;
        VoiceOutput output;
        AudioSource source;
        IClientSession session;
        readonly HashSet<string> muted = new HashSet<string>();
        readonly bool[] placed = new bool[256];
        float volume = 1;

        public static VoiceHub Create(Transform parent) { var g = new GameObject("Voices"); g.transform.SetParent(parent, false); return g.AddComponent<VoiceHub>(); }

        /// <summary>How loud the voices are in the wearer's ears (RMS), so the microphone can tell them from the wearer.</summary>
        internal static float LevelInEars { get; private set; }
        internal static double Clock => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        /// <summary>0..2 volume of all voices.</summary>
        public float Volume { get => volume; set { volume = Mathf.Clamp(value, 0, 2); if (mixer != null) mixer.Volume = volume; } }

        void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.spatialBlend = 0; source.priority = 0; source.loop = true; source.playOnAwake = false;
            source.bypassReverbZones = true; source.dopplerLevel = 0;
            output = gameObject.AddComponent<VoiceOutput>();
            Open();
        }

        void OnEnable() => AudioSettings.OnAudioConfigurationChanged += OnAudioChanged;
        void OnDisable() { AudioSettings.OnAudioConfigurationChanged -= OnAudioChanged; LevelInEars = 0; }
        void OnDestroy() { Listen(null); output.Mixer = null; if (source.clip != null) Destroy(source.clip); }
        void OnAudioChanged(bool deviceWasChanged) => Open();

        void Open()
        {
            int rate = AudioSettings.outputSampleRate;
            if (mixer == null || mixer.SampleRate != rate)
            {
                mixer = new VoiceMixer(rate) { Volume = volume };
                System.Array.Clear(placed, 0, placed.Length);
                output.Mixer = mixer;
            }
            // Unity runs a filter only behind a source that plays, so it plays silence.
            if (source.clip != null) Destroy(source.clip);
            source.clip = AudioClip.Create("Silence", rate, 1, rate, false);
            source.Play();
        }

        void Listen(IClientSession next)
        {
            if (ReferenceEquals(session, next)) return;
            if (session != null) session.VoiceReceived -= Hear;
            session = next;
            if (session != null) session.VoiceReceived += Hear;
            mixer.Clear();
            System.Array.Clear(placed, 0, placed.Length);
        }

        void Hear(byte speaker, ushort sequence, System.ReadOnlySpan<byte> opus, float loudness) => mixer.Hear(speaker, sequence, opus, Clock);

        /// <summary>Call every frame after session.Update. ears is the main camera's transform. Safe with a different session each time.</summary>
        public void Tick(IClientSession session, Transform ears, bool earsUnderwater)
        {
            Listen(session);
            LevelInEars = mixer.Level;
            if (session == null || ears == null) return;
            Vector3 p = ears.position; Quaternion q = ears.rotation;
            mixer.Listen(new N.Vector3(p.x, p.y, p.z), new N.Quaternion(q.x, q.y, q.z, q.w), earsUnderwater);

            var players = session.World.Players;
            foreach (var player in players.Values)
            {
                if (player.Id == session.LocalPlayerId) continue;
                var tone = VoiceTone.Clear;
                var pose = player.Pose;
                if ((pose.Flags & PoseFlags.HeadUnderwater) != 0) tone |= VoiceTone.Underwater | VoiceTone.MouthUnderwater;
                if (player.Life == LifeState.Dying) tone |= VoiceTone.Dying;
                if ((pose.Flags & PoseFlags.ConchAtMouth) != 0 && (player.HeldL.Id == ItemId.ConchShell || player.HeldR.Id == ItemId.ConchShell)) tone |= VoiceTone.Conch;
                bool silent = player.Life == LifeState.Dead || muted.Contains(player.Name);
                mixer.Place(player.Id, pose.Head + N.Vector3.Transform(MouthFromEyes, pose.HeadRot), tone, silent ? 0 : 1);
                placed[player.Id] = true;
            }
            for (int id = 1; id < placed.Length; id++)
                if (placed[id] && (id == session.LocalPlayerId || !players.ContainsKey((byte)id))) { placed[id] = false; mixer.Remove((byte)id); }
        }

        /// <summary>0..1 how loud this player sounds at this moment (what is coming out of the speaker, so it matches the jaw). 0.25 is normal talking.</summary>
        public float Loudness(byte player) => mixer.Loudness(player);

        string NameOf(byte player) => session != null && session.World.Players.TryGetValue(player, out var p) ? p.Name : null;
        /// <summary>Muting goes by name, so somebody who leaves and comes back stays muted.</summary>
        public bool IsMuted(byte player) => NameOf(player) is string name && muted.Contains(name);
        public void SetMuted(byte player, bool on) { if (NameOf(player) is string name) { if (on) muted.Add(name); else muted.Remove(name); } }
    }

    /// <summary>The end of the line: Unity's audio thread asks for the next few milliseconds.</summary>
    sealed class VoiceOutput : MonoBehaviour
    {
        public volatile VoiceMixer Mixer;
        void OnAudioFilterRead(float[] data, int channels) { var m = Mixer; if (m != null) m.Render(data, channels, VoiceHub.Clock); }
    }
}
