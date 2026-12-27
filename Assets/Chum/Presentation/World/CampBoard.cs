using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>Where the camp's screen (the session board) hangs: inside the lashed wooden frame on the wreck's mast.</summary>
    public static class CampBoard
    {
        /// <summary>The middle of the frame in the mast's model, as the game reads it: the node "board" of camp_mast.</summary>
        public static readonly Vector3 Frame = new Vector3(-0.03f, 0.86f, 0.245f);
        /// <summary>How far in front of that the screen sits: clear of the planks and their nails, well inside the frame.</summary>
        public const float Proud = 0.028f;

        /// <summary>at: the middle of the screen. facing: whoever reads it looks along its +Z.</summary>
        public static void Place(in PropPlacement mast, out Vector3 at, out Quaternion facing)
        {
            at = mast.Position + Vector3.Transform((Frame + new Vector3(0, 0, Proud)) * mast.Scale, mast.Rotation);
            facing = mast.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        }

        /// <summary>The camp's mast, wherever the island put it.</summary>
        public static bool Find(out Vector3 at, out Quaternion facing)
        {
            foreach (var p in WorldGen.Props) if (p.Model == "camp_mast") { Place(p, out at, out facing); return true; }
            at = default; facing = Quaternion.Identity; return false;
        }
    }
}
