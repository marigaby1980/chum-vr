using Chum.Net;
using UnityEngine;

namespace Chum.Voice
{
    public enum MicState { Starting, Ready, NoPermission, NoDevice }

    /// <summary>The wearer's microphone, from permission prompt to encoded frames handed to the session.</summary>
    public sealed class MicCapture : MonoBehaviour
    {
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
        /// <summary>0..1 how loud the wearer is right now, for the board's meter and their own jaw.</summary>
        public float Loudness { get; private set; }
        /// <summary>True while frames are actually being sent.</summary>
        public bool Talking { get; private set; }
        /// <summary>Null = the system default. Changing it switches over at once.</summary>
        public string Device { get; set; }
    }
}
