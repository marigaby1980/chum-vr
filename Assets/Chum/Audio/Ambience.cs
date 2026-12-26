using Chum.Core;
using UnityEngine;

namespace Chum.Audio
{
    /// <summary>
    /// The background: sea, jungle, wind, rain, the muffled deep, campfires near you, creaking rafts, and the tension layers and
    /// heartbeat that follow the local player's hunt clock. One per scene.
    /// </summary>
    public sealed class Ambience : MonoBehaviour
    {
        public static Ambience Create(Transform parent) { var g = new GameObject("Ambience"); g.transform.SetParent(parent, false); return g.AddComponent<Ambience>(); }

        /// <summary>0..1: where the heartbeat is right now, 1 on the thump. Drive haptics and the visor with it so they land together.</summary>
        public float HeartBeat { get; private set; }

        /// <summary>Call every frame. ears is the main camera's transform; now is IClientSession.RenderTime.</summary>
        public void Tick(WorldState world, PlayerState local, Transform ears, double now) { }
    }
}
