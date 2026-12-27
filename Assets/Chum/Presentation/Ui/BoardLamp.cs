using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// Things on a board are lit by the same sky as everything else, so with the sun behind the board they were black. This is the little lamp over
    /// the reader's shoulder: it makes up for the sun that does not reach the front of the board, and lifts the few things that are dark by nature.
    /// </summary>
    public static class BoardLamp
    {
        /// <summary>How much brighter than out in the world. facing: the reader looks along its +Z.</summary>
        public static float Strength(Quaternion facing, float hour)
        {
            var sun = WorldLook.SunAt(hour); float up = Math.Clamp(sun.Y * 5, 0, 1), lit = Math.Max(0, Vector3.Dot(Vector3.Transform(-Vector3.UnitZ, facing), sun)) * up;
            return 1 + 1.25f * (1 - lit) + 1.5f * (1 - Math.Clamp(sun.Y * 4 + 0.4f, 0, 1));
        }

        /// <summary>Multiplies the thing's own colours.</summary>
        public static Vector4 Tint(ItemId id, float strength)
        {
            Vector3 c;
            switch (id)
            {
                case ItemId.SeaGrapes: c = new Vector3(6.0f, 3.0f, 7.5f); break;
                case ItemId.Stone: case ItemId.CookedMeat: c = new Vector3(1.35f); break;
                case ItemId.MetalIngot: case ItemId.Obsidian: c = new Vector3(1.6f); break;
                case ItemId.Wood: c = new Vector3(1.2f); break;
                default: c = Vector3.One; break;
            }
            return new Vector4(c * strength, 1);
        }

        /// <summary>How awake a glow gland is: caught in a lantern it burns amber here as it does out there.</summary>
        public static float Awake(ItemId id) => id == ItemId.Lantern ? 0.60f : 0;
    }
}
