using System;
using System.Numerics;

namespace Chum.Game
{
    /// <summary>What the player's devices say this frame, in tracking space.</summary>
    public sealed class ControlFrame
    {
        public bool HeadTracked; public Vector3 Head; public Quaternion HeadRotation = Quaternion.Identity;
        public readonly HandInput[] Hands = new HandInput[2];
        public Keys Keys;                       // only without a headset
        public string Typed = ""; public bool Erase, Enter;
    }

    /// <summary>A headset with two controllers, a keyboard and a mouse, or a script that pretends to be either.</summary>
    public interface IControls
    {
        bool Headset { get; }
        void Read(ControlFrame into);
        void Vibrate(int hand, float strength);
        /// <summary>Raised just before drawing, when the newest head pose is known.</summary>
        event Action<Vector3, Quaternion> HeadMoved;
        void Close();
    }
}
