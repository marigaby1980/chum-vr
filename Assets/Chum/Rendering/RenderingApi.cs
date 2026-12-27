using System;
using System.Collections.Generic;
using Chum.Core;
using Chum.Presentation;
using UnityEngine;

namespace Chum.Rendering
{
    // The surface Chum.Game codes against. GFX replaces these bodies; the signatures are agreed with VR.

    /// <summary>Island ground, scenery, ocean, sky, fog, weather and their light, all driven from WorldState every frame. Also creates the ground and scenery colliders.</summary>
    public sealed class WorldView : MonoBehaviour
    {
        internal static WorldState Latest { get; private set; }
        internal static double Now { get; private set; }
        internal static Vector3 Eye { get; private set; }
        public static WorldView Create(Transform parent) { var g = new GameObject("World"); g.transform.SetParent(parent, false); return g.AddComponent<WorldView>(); }
        /// <summary>Call every frame before rendering. now is IClientSession.RenderTime.</summary>
        public void Render(WorldState world, double now, Camera eye) { }
        /// <summary>Tint the water with what the gore simulation spilled.</summary>
        public void SetBlood(BloodCloud[] clouds, int count) { }
    }
}
