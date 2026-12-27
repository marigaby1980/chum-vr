using System;
using Chum.Net;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace Chum.Voice
{
    public enum MicState { Starting, Ready, NoPermission, NoDevice }

    /// <summary>
    /// The wearer's microphone, from permission prompt to encoded frames handed to the session. The listening and encoding is
    /// VoiceInput's work (engine-free, tested); this keeps a microphone running through everything that can happen to one.
    /// </summary>
    public sealed class MicCapture : MonoBehaviour
    {
        const float TryAgainAfter = 2;
        const int KeepSeconds = 2;

        AudioClip clip;
        VoiceInputAside input; bool complained;
        string device, recording;
        float[] chunk, mono;
        int readAt;
        float tryAt, silentSince;
#if UNITY_ANDROID && !UNITY_EDITOR
        bool asked;
#endif

        public static MicCapture Create(Transform parent) { var g = new GameObject("Microphone"); g.transform.SetParent(parent, false); return g.AddComponent<MicCapture>(); }

        /// <summary>Where the voice goes. Set it whenever the session changes; null just meters the level.</summary>
        public IClientSession Session { get; set; }
        public bool Muted { get; set; }
        /// <summary>False = open microphone behind a noise gate. True = only while TalkHeld.</summary>
        public bool PushToTalk { get; set; }
        public bool TalkHeld { get; set; }
        /// <summary>Microphone boost, 1 = as recorded.</summary>
        public float Gain { get; set; } = 1;

        public MicState State { get; private set; }
        /// <summary>0..1 how loud the wearer is right now, for the board's meter and their own jaw. 0.25 is normal talking.</summary>
        public float Loudness => input?.Loudness ?? 0;
        /// <summary>True while frames are actually being sent.</summary>
        public bool Talking => input != null && clip != null && input.Talking && Session != null;
        /// <summary>Null = the system default. Changing it switches over at once.</summary>
        public string Device { get => device; set { if (device != value) { device = value; Restart(0); } } }

        void OnEnable() => AudioSettings.OnAudioConfigurationChanged += OnAudioChanged;
        void OnDisable() { AudioSettings.OnAudioConfigurationChanged -= OnAudioChanged; Restart(0); }

        /// <summary>A headset was plugged in or the output device changed: Unity has thrown every recording away.</summary>
        void OnAudioChanged(bool deviceWasChanged) => Restart(0.2f);

        void Restart(float after)
        {
            if (clip != null) { Microphone.End(recording); Destroy(clip); }
            clip = null; tryAt = Time.unscaledTime + after;
            if (State == MicState.Ready) State = MicState.Starting;
        }

        void Update()
        {
            if (clip == null) { if (Time.unscaledTime >= tryAt) Open(); return; }

            int at = Microphone.GetPosition(recording), length = clip.samples;
            if (!Microphone.IsRecording(recording) || at < 0) { Restart(TryAgainAfter / 2); return; }
            int waiting = (at - readAt + length) % length;
            if (waiting > 0) { silentSince = Time.unscaledTime; State = MicState.Ready; }
            else if (Time.unscaledTime - silentSince > 3) { Restart(0); return; } // claims to record but delivers nothing: seen after a headset wakes up

            input.Muted = Muted || Session == null; input.PushToTalk = PushToTalk; input.TalkHeld = TalkHeld; input.Gain = Gain;
            input.Overheard = VoiceHub.LevelInEars;
            for (int channels = clip.channels; waiting >= mono.Length; waiting -= mono.Length)
            {
                clip.GetData(chunk, readAt);
                readAt = (readAt + mono.Length) % length;
                if (channels == 1) { input.Push(chunk); continue; }
                for (int i = 0; i < mono.Length; i++) mono[i] = chunk[i * channels];
                input.Push(mono);
            }
            input.Step(); if (input.Trouble != null && !complained) { complained = true; Debug.LogException(input.Trouble); }
        }

        void LateUpdate() { if (clip != null) input.Step(); }

        void Open()
        {
            tryAt = Time.unscaledTime + TryAgainAfter;
            if (!Allowed()) return;
            if (Microphone.devices.Length == 0) { State = MicState.NoDevice; return; }
            recording = !string.IsNullOrEmpty(device) && Array.IndexOf(Microphone.devices, device) >= 0 ? device : null;
            Microphone.GetDeviceCaps(recording, out int least, out int most);
            int rate = most <= 0 ? 48000 : Mathf.Clamp(48000, least, most);
            clip = Microphone.Start(recording, true, KeepSeconds, rate);
            if (clip == null) { State = MicState.NoDevice; return; }
            if (State != MicState.Ready) State = MicState.Starting;
            readAt = 0; silentSince = Time.unscaledTime;
            mono = new float[clip.frequency / 100]; chunk = new float[mono.Length * clip.channels];
            input = new VoiceInputAside(clip.frequency, (opus, loudness) => Session?.SendVoice(opus, loudness), Application.isMobilePlatform ? 3 : 6);
        }

        bool Allowed()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Permission.HasUserAuthorizedPermission(Permission.Microphone)) return true;
            if (!asked)
            {
                asked = true;
                var answer = new PermissionCallbacks();
                answer.PermissionGranted += _ => tryAt = 0;
                answer.PermissionDenied += _ => State = MicState.NoPermission;
                Permission.RequestUserPermission(Permission.Microphone, answer);
            }
            else if (State != MicState.Starting) State = MicState.NoPermission;
            return false; // looked at again every two seconds, in case it is granted in the headset's settings
#else
            return true;
#endif
        }

        void OnApplicationPause(bool paused) { if (!paused) Restart(0.3f); }
    }
}
