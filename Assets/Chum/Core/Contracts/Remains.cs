using System;
using System.Numerics;

namespace Chum.Core
{
    /// <summary>
    /// What the server and the pictures must agree on about a body that the sea has taken: where it goes, and where the two that pull it apart
    /// have hold of it. The body goes down to well under the surface, so that all of it can be seen from below, then slowly deeper while it is
    /// torn at. The server moves it this way, and the one who died watches it from the same numbers.
    /// </summary>
    public static class Remains
    {
        public const float Fall = 3f, Sink = 0.2f;              // m/s
        public const float Under = 0.85f, OffFloor = 0.45f;     // how far below the surface it is first, and how close to the floor it gets
        const float Shallow = 0.35f, Slow = 4f;                 // under the surface when the floor is close; and how soon the fall slows down, 1/s

        /// <summary>How far behind their own body its owner watches from. What feeds on it keeps out of the space between.</summary>
        public const float Behind = 1.6f;

        /// <summary>From the moment two mouths have hold of a body until it gives, in seconds.</summary>
        public const float Stretch = 0.9f;

        /// <summary>start: the middle of the body when it died. surface and floor: heights of the water and of the lowest it may lie, there.</summary>
        public static Vector3 At(Vector3 start, float surface, float floor, float seconds)
        {
            float t = MathF.Max(0, seconds), top = MathF.Max(surface - Under, MathF.Min(surface - Shallow, floor)), rest = MathF.Min(top, start.Y), y = MathF.Max(MathF.Min(rest, floor), rest - Sink * t);
            // Down fast at first, then ever slower: what is left of the way shrinks by the same share every moment.
            float left = start.Y - rest; const float soft = Fall / Slow;
            if (left > soft) { float straight = (left - soft) / Fall; left = t < straight ? left - Fall * t : soft * MathF.Exp(-Slow * (t - straight)); }
            else left *= MathF.Exp(-Slow * t);
            return new Vector3(start.X, y + left, start.Z);
        }

        // ------------------------------------------------------------------ two mouths and one body

        /// <summary>Where an animal has its teeth when it holds on to something big, in its own bind space.</summary>
        public static Vector3 Teeth(MonsterKind kind) => kind == MonsterKind.Ripjaw ? new Vector3(0, -0.10f, 0.47f) : kind == MonsterKind.Hookmaw ? new Vector3(0, -0.30f, 1.55f) : new Vector3(0, 0, 2.4f);

        /// <summary>The way the ape was facing, from what CorpseHeld and CorpseHalved say. way: where the first half goes, which is the upper one, to the right, or the left one, to the left.</summary>
        public static Vector3 Ahead(Vector3 way, bool lengthwise) => lengthwise ? new Vector3(way.Z, 0, -way.X) : new Vector3(-way.Z, 0, way.X);

        /// <summary>The middle of the waist, where it gives or where the two halves hang together longest. body: the middle of the body as the rules have it.</summary>
        public static Vector3 Waist(Vector3 body, Vector3 ahead) => body + new Vector3(0, 0.065f, 0) - ahead * 0.10f;

        /// <summary>
        /// Level, from the waist to the one that has the first or the second half: to its side, and somewhat away from its owner. So the two
        /// look towards whoever watches from behind, and both sides of the tear can be seen. open: 0 while it holds, 1 once it has given.
        /// </summary>
        public static Vector3 Side(Vector3 way, Vector3 ahead, bool first, float open) => Vector3.Normalize(way * (first ? 1 : -1) + ahead * (0.30f + 0.35f * open));

        /// <summary>Where the teeth go in, from the waist: the shoulder and the shin, or both shoulders.</summary>
        public static Vector3 Hold(bool lengthwise, bool first, Vector3 side) => lengthwise ? side * 0.18f + new Vector3(0, 0.105f, 0) : side * 0.20f + new Vector3(0, first ? -0.035f : -0.06f, 0);

        /// <summary>How much further out each of them is, this long after they got hold: three hauls, and it gives a little more each time.</summary>
        public static float Strain(float seconds)
        {
            float s = Math.Clamp(seconds / Stretch, 0, 1);
            return 0.12f * (0.30f * SimMath.Smooth((s - 0.08f) / 0.14f) + 0.30f * SimMath.Smooth((s - 0.40f) / 0.14f) + 0.40f * SimMath.Smooth((s - 0.76f) / 0.24f));
        }

        /// <summary>And this long after it gave.</summary>
        public static float Recoil(float seconds) { float t = MathF.Max(0, seconds); return 0.12f + 0.50f * (1 - MathF.Exp(-5 * t)) + 0.10f * MathF.Min(t, 3); }
    }
}
