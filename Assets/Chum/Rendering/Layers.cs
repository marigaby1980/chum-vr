using UnityEngine;

namespace Chum.Rendering
{
    /// <summary>Physics and render layers. ProjectSettings/TagManager.asset names the same numbers.</summary>
    public static class Layers
    {
        public const int Locomotion = 6;   // everything hands push against: ground, rafts, structures, big props
        public const int Grabbable = 7;    // loose items, bushes, levers
        public const int PlayerBody = 8;
        public const int Creature = 9;     // monster hit zones
        public const int Gore = 10;
        public const int Board = 11;       // pokeable boards
        public const int OwnHead = 12;     // drawn for everybody except its wearer

        public static readonly int LocomotionMask = 1 << Locomotion;
        public static readonly int GrabbableMask = 1 << Grabbable;
        public static readonly int CreatureMask = 1 << Creature;
        public static readonly int BoardMask = 1 << Board;
    }

    public static class NumericsBridge
    {
        public static Vector3 ToUnity(this System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);
        public static Quaternion ToUnity(this System.Numerics.Quaternion q) => new Quaternion(q.X, q.Y, q.Z, q.W);
        public static System.Numerics.Vector3 ToNumerics(this Vector3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);
        public static System.Numerics.Quaternion ToNumerics(this Quaternion q) => new System.Numerics.Quaternion(q.x, q.y, q.z, q.w);
    }
}
