using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// Fires, lanterns, lures, explosions: small lights the shaders loop over themselves, because per-object light lists would
    /// break instancing. Everyone adds what they have each frame; the ones that matter most to the viewer win.
    /// </summary>
    public sealed class SceneLights
    {
        public const int Max = 8;
        const int Offered = 64;

        struct Light { public Vector3 Position, Color; public float Range, Weight; }
        readonly Light[] offered = new Light[Offered];
        int count;

        /// <summary>xyz position, w = 1 / range squared.</summary>
        public readonly Vector4[] Position = new Vector4[Max];
        public readonly Vector4[] Color = new Vector4[Max];
        public int Count { get; private set; }

        /// <summary>Color is linear radiance on a white surface one metre away.</summary>
        public void Add(Vector3 position, Vector3 color, float range)
        {
            if (range <= 0 || color.X + color.Y + color.Z <= 0) return;
            var l = new Light { Position = position, Color = color, Range = range };
            if (count < Offered) { offered[count++] = l; return; }
            offered[Offered - 1] = l;
        }

        /// <summary>Pick the brightest as seen from the eye, out of everything added since the last call.</summary>
        public void Finish(Vector3 eye)
        {
            for (int i = 0; i < count; i++)
            {
                ref var l = ref offered[i];
                float d = MathF.Max(0, Vector3.Distance(l.Position, eye) - l.Range * 0.5f);
                l.Weight = (l.Color.X + l.Color.Y + l.Color.Z) * l.Range / (4 + d * d);
            }
            Count = Math.Min(count, Max);
            for (int i = 0; i < Count; i++)
            {
                int best = i;
                for (int j = i + 1; j < count; j++) if (offered[j].Weight > offered[best].Weight) best = j;
                (offered[i], offered[best]) = (offered[best], offered[i]);
                // The weakest one fades in and out instead of popping when it is overtaken.
                float fade = i == Max - 1 && count > Max ? Math.Clamp(1 - offered[Max].Weight / offered[i].Weight, 0, 1) : 1;
                Position[i] = new Vector4(offered[i].Position, 1 / (offered[i].Range * offered[i].Range));
                Color[i] = new Vector4(offered[i].Color * fade, 1);
            }
            for (int i = Count; i < Max; i++) { Position[i] = new Vector4(0, -1000, 0, 1); Color[i] = Vector4.Zero; }
            count = 0;                                  // the next frame offers its lights afresh
        }

        /// <summary>An unsteady flame: 0.75 to 1.15, different for every seed.</summary>
        public static float Flicker(double time, int seed)
        {
            float t = (float)(time % 1000) + seed * 7.31f;
            return 0.95f + 0.09f * MathF.Sin(t * 7.3f) + 0.06f * MathF.Sin(t * 13.7f + 1.3f) + 0.05f * MathF.Sin(t * 23.1f + MathF.Sin(t * 3.1f) * 2);
        }
    }
}
