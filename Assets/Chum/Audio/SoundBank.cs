using UnityEngine;

namespace Chum.Audio
{
    /// <summary>
    /// Every sound effect by manifest name ("bite_crunch", "hand_slap_wood"). Picks one of the takes at random, never the same
    /// one twice running, and plays it from a pooled 3D source. Call from the main thread.
    /// </summary>
    public static class SoundBank
    {
        /// <summary>0..1, applied to everything except voices.</summary>
        public static float MasterVolume { get; set; } = 1;

        /// <summary>True while the wearer's ears are under water: everything played gets a low-pass and carries further.</summary>
        public static bool ListenerUnderwater { get; set; }

        public static void Play(string name, Vector3 at, float volume = 1, float pitch = 1) { }

        /// <summary>Inside the head, no distance: buttons, the respawn gasp, your own heartbeat.</summary>
        public static void PlayHere(string name, float volume = 1, float pitch = 1) { }

        /// <summary>Plays from a moving object (a hand, a monster) until the clip ends.</summary>
        public static void PlayOn(string name, Transform follow, float volume = 1, float pitch = 1) { }

        /// <summary>A looping 3D sound that lives until the returned source is destroyed.</summary>
        public static AudioSource Loop(string name, Transform parent, float volume = 1, float maxDistance = 25) => null;
    }
}
