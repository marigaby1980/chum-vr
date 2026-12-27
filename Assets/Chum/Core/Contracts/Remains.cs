using System;
using System.Numerics;

namespace Chum.Core
{
    /// <summary>
    /// Where a body that the sea has taken goes: down to just under the surface if it died above it, then slowly deeper while it is torn at.
    /// The server moves the body this way, and the one who died watches it from the same numbers.
    /// </summary>
    public static class Remains
    {
        public const float Fall = 3f, Sink = 0.2f;              // m/s
        public const float Under = 0.35f, OffFloor = 0.45f;     // how far below the surface it is first, and how close to the floor it gets

        /// <summary>start: the middle of the body when it died. surface and floor: heights of the water and of the lowest it may lie, there.</summary>
        public static Vector3 At(Vector3 start, float surface, float floor, float seconds)
        {
            float top = surface - Under, y = start.Y, t = MathF.Max(0, seconds);
            if (y > top) { float fall = (y - top) / Fall; if (t < fall) return new Vector3(start.X, y - Fall * t, start.Z); y = top; t -= fall; }
            return new Vector3(start.X, MathF.Max(MathF.Min(y, floor), y - Sink * t), start.Z);
        }
    }
}
