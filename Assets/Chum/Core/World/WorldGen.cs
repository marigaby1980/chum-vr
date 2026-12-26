using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    /// <summary>
    /// The one world everybody plays in. Pure functions of position plus fixed placement lists, so server, clients and
    /// tools all agree without sending terrain over the network.
    /// </summary>
    public static class WorldGen
    {
        /// <summary>Ground height in metres, sea floor included. Sea level is 0.</summary>
        public static float Height(float x, float z)
        {
            // Placeholder profile until the real island lands: a dome with a wide beach and a shelf.
            float r = MathF.Sqrt(x * x + z * z);
            if (r < 95) { float t = 1 - r / 95f; return 0.2f + 26f * t * t * (3 - 2 * t); }
            return MathF.Max(-60f, -(r - 95) * (r < 130 ? 0.09f : 0.55f) + (r < 130 ? 0.2f : 15.9f));
        }

        public static Vector3 Normal(float x, float z)
        {
            const float e = 0.25f;
            return Vector3.Normalize(new Vector3(Height(x - e, z) - Height(x + e, z), 2 * e, Height(x, z - e) - Height(x, z + e)));
        }

        public static SurfaceKind Surface(float x, float z)
        {
            float h = Height(x, z);
            return h < -12 ? SurfaceKind.DeepSilt : h < 0.4f ? SurfaceKind.WetSand : h < 2.2f ? SurfaceKind.Sand : SurfaceKind.Grass;
        }

        public static IReadOnlyList<NodePlacement> Nodes { get; } = Array.Empty<NodePlacement>();
        public static IReadOnlyList<PropPlacement> Props { get; } = Array.Empty<PropPlacement>();
        public static IReadOnlyList<Landmark> Landmarks { get; } = Array.Empty<Landmark>();

        /// <summary>Where a player washes ashore. i spreads simultaneous arrivals along the beach.</summary>
        public static Vector3 SpawnPoint(int i) { float x = -6 + 3f * (i % 5), z = -88; return new Vector3(x, Height(x, z) + 0.7f, z); }
    }
}
