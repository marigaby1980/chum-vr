using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// The two torches beside the session board. They burn by themselves from dusk to dawn, so that whoever washes up at night finds
    /// the board. Nobody has to light them and nothing is sent about them: every headset works it out from the hour.
    /// </summary>
    public static class CampTorches
    {
        const float Head = 1.72f;                                   // where the flame sits in camp_torch.glb

        /// <summary>The foot of both flames, in world space.</summary>
        public static readonly Vector3[] Flames = Find();

        static Vector3[] Find()
        {
            var board = Vector3.Zero; var all = new List<Vector3>();
            foreach (var p in WorldGen.Props) if (p.Model == "camp_mast") board = p.Position;
            foreach (var p in WorldGen.Props) if (p.Model == "camp_torch") all.Add(p.Position + new Vector3(0, Head * p.Scale.Y, 0));
            all.Sort((a, b) => Vector3.DistanceSquared(a, board).CompareTo(Vector3.DistanceSquared(b, board)));
            return all.GetRange(0, Math.Min(2, all.Count)).ToArray();
        }

        /// <summary>0 by day, 1 at night; they catch while the sun touches the sea.</summary>
        public static float Lit(float hour)
        {
            float t = Math.Clamp((0.05f - WorldLook.SunAt(hour).Y) / 0.08f, 0, 1);
            return t * t * (3 - 2 * t);
        }
    }
}
