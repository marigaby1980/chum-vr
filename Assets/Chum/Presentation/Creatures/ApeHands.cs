using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// How the ape's hands relate to tracked hand poses and to the things they hold. A tracked hand is the centre of the
    /// palm; identity = fingers +Z, back of the hand +Y, thumb towards +X on the left hand and -X on the right.
    /// </summary>
    public static class ApeHands
    {
        /// <summary>From the middle of the palm to the middle of a held handle.</summary>
        public const float GripOffset = 0.035f;
        /// <summary>Wrist joint to the centre of the palm, along the fingers.</summary>
        public const float PalmFromWrist = 0.09f;

        static readonly Quaternion upToThumbLeft = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2), upToThumbRight = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);

        /// <summary>
        /// Where to draw something held: its +Y (up the handle) leaves on the thumb side, its +Z (cutting edge) points where
        /// the fingers point, and its origin sits in the closed fist.
        /// </summary>
        public static void ItemPose(bool left, Vector3 hand, Quaternion rot, out Vector3 pos, out Quaternion itemRot)
        {
            pos = hand - Vector3.Transform(Vector3.UnitY, rot) * GripOffset;
            itemRot = Quaternion.Normalize(rot * (left ? upToThumbLeft : upToThumbRight));
        }

        /// <summary>Where the wrist joint is for a tracked hand.</summary>
        public static Vector3 Wrist(Vector3 hand, Quaternion rot) => hand - Vector3.Transform(Vector3.UnitZ, rot) * PalmFromWrist;
    }
}
