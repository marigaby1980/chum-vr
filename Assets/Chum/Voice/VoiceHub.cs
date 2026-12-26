using Chum.Net;
using UnityEngine;

namespace Chum.Voice
{
    /// <summary>Everybody else's voices: one positioned speaker per remote player, made and removed as they come and go.</summary>
    public sealed class VoiceHub : MonoBehaviour
    {
        public static VoiceHub Create(Transform parent) { var g = new GameObject("Voices"); g.transform.SetParent(parent, false); return g.AddComponent<VoiceHub>(); }

        /// <summary>0..2 volume of all voices.</summary>
        public float Volume { get; set; } = 1;

        /// <summary>Call every frame after session.Update. ears is the main camera's transform. Safe with a different session each time.</summary>
        public void Tick(IClientSession session, Transform ears, bool earsUnderwater) { }

        /// <summary>0..1 how loud this player sounds at this moment (what is coming out of the speaker, so it matches the jaw).</summary>
        public float Loudness(byte player) => 0;
        public bool IsMuted(byte player) => false;
        public void SetMuted(byte player, bool muted) { }
    }
}
