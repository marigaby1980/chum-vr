using System;
using System.Numerics;
using Chum.Core;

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
        /// <summary>From the middle of the hand to its skin on the palm side.</summary>
        public const float PalmDepth = 0.021f;

        static readonly Quaternion upToThumbLeft = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2), upToThumbRight = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2), halfTurn = new Quaternion(0, 1, 0, 0);

        /// <summary>
        /// The part of a thing the fingers close around: a bar with rounded edges that runs across the palm towards the thumb.
        /// </summary>
        public readonly struct Hold
        {
            /// <summary>Lies in the palm with its long side (+X) towards the thumb instead of standing up out of the fist.</summary>
            public readonly bool Flat;
            /// <summary>Half its size away from the palm, half its size along the fingers, and how round its edges are.</summary>
            public readonly float Height, Length, Edge;
            /// <summary>From the middle of the hand to the middle of the thing.</summary>
            public readonly float Drop;
            public Hold(float height, float length, bool flat, float drop) { Height = height; Length = length; Flat = flat; Drop = drop; Edge = MathF.Min(height, length) * (flat ? 0.7f : 1f); }
        }

        static Hold Handle(float r) => new Hold(r, r, false, GripOffset);
        static Hold Upright(float r) => new Hold(r, r, false, r + PalmDepth);
        static Hold Flat(float height, float length) => new Hold(height, length, true, height + PalmDepth);

        /// <summary>How each thing sits in the hand. Sizes are those of the models, near the grip.</summary>
        public static Hold HoldOf(ItemId id)
        {
            switch (id)
            {
                case ItemId.Wood: return Flat(0.050f, 0.060f);
                case ItemId.PalmFiber: return Flat(0.022f, 0.024f);
                case ItemId.Bone: return Flat(0.019f, 0.019f);
                case ItemId.Hide: return Flat(0.062f, 0.060f);
                case ItemId.RawMeat: return Flat(0.040f, 0.062f);
                case ItemId.Blubber: return Flat(0.048f, 0.082f);
                case ItemId.ScrapMetal: return Flat(0.029f, 0.072f);
                case ItemId.LeviathanScale: return Flat(0.040f, 0.100f);
                case ItemId.Rope: return Flat(0.048f, 0.084f);
                case ItemId.Cloth: return Flat(0.038f, 0.080f);
                case ItemId.Plank: return Flat(0.019f, 0.071f);
                case ItemId.MetalIngot: return Flat(0.021f, 0.043f);
                case ItemId.Stone: return Upright(0.070f);
                case ItemId.Obsidian: return Upright(0.074f);
                case ItemId.Coconut: case ItemId.BlastGel: case ItemId.SeaGrapes: case ItemId.RegrowthStew: return Upright(0.064f);
                case ItemId.BoomCoconut: case ItemId.ConchShell: return Upright(0.072f);
                case ItemId.GlowGland: case ItemId.CookedMeat: return Upright(0.047f);
                case ItemId.Bandage: return Upright(0.036f);
                case ItemId.ChumBucket: return Upright(0.099f);
                case ItemId.LeviathanHeart: case ItemId.HideSatchel: case ItemId.BoneArmor: case ItemId.FloatVest: case ItemId.LeviathanPack: return Upright(0.135f);
                case ItemId.LeviathanFang: return Handle(0.030f);
                case ItemId.Lantern: return Handle(0.012f);
                case ItemId.RipjawTooth: case ItemId.BallistaBolt: return Handle(0.017f);
                case ItemId.BoneKnife: return Handle(0.016f);
                case ItemId.GrappleHook: return Handle(0.018f);
                case ItemId.WoodenSpear: case ItemId.BoneSpear: case ItemId.Paddle: return Handle(0.019f);
                default: return Handle(0.021f);
            }
        }

        /// <summary>
        /// Where to draw a handle that is held: its +Y (up the handle) leaves on the thumb side, its +Z (cutting edge) points where
        /// the fingers point, and its origin sits in the closed fist.
        /// </summary>
        public static void ItemPose(bool left, Vector3 hand, Quaternion rot, out Vector3 pos, out Quaternion itemRot)
        {
            pos = hand - Vector3.Transform(Vector3.UnitY, rot) * GripOffset;
            itemRot = Quaternion.Normalize(rot * (left ? upToThumbLeft : upToThumbRight));
        }

        /// <summary>
        /// Where to draw anything that is held. Handles are as above; lumps, planks and coconuts lie against the palm with their
        /// surface instead of their middle, so the hand is around them and not inside them. ApeAnimator closes the fingers to match.
        /// </summary>
        public static void ItemPose(bool left, Vector3 hand, Quaternion rot, ItemId item, out Vector3 pos, out Quaternion itemRot)
        {
            var h = HoldOf(item); ItemPose(left, hand, rot, out pos, out itemRot);
            pos = hand - Vector3.Transform(Vector3.UnitY, rot) * h.Drop; if (h.Flat) itemRot = Quaternion.Normalize(left ? rot : rot * halfTurn);
        }

        /// <summary>Where the wrist joint is for a tracked hand.</summary>
        public static Vector3 Wrist(Vector3 hand, Quaternion rot) => hand - Vector3.Transform(Vector3.UnitZ, rot) * PalmFromWrist;
    }
}
