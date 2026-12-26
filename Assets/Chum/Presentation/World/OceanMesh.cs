using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// The sea as seen from the eye: rings around the viewer that get wider with distance, so triangles stay about the same
    /// size on screen from your fingertips to the horizon. The shader moves the rings along with the eye, bends them into
    /// waves and drops waves a ring is too coarse to carry (the spacing travels in Uv0.x).
    /// </summary>
    public static class OceanMesh
    {
        public const float Reach = 2400;

        /// <summary>One eighth of the disc, drawn eight times. Vertices sit on y = 0, centred on the origin.</summary>
        public static MeshData Sector(bool desktop)
        {
            int around = desktop ? 26 : 16;                  // quads across an eighth
            float growth = 1 + 2 * MathF.PI / (8 * around) * (desktop ? 0.85f : 1.0f);
            var radii = new System.Collections.Generic.List<float> { 0, 0.12f };
            while (radii[radii.Count - 1] < Reach)
            {
                float r = radii[radii.Count - 1];
                radii.Add(MathF.Min(Reach, MathF.Max(r + 0.12f, r * growth)));
            }
            int rings = radii.Count, row = around + 1;
            var m = new MeshData(rings * row, (rings - 1) * around * 6, false, false, 1);
            for (int i = 0; i < rings; i++)
                for (int k = 0; k <= around; k++)
                {
                    float a = k * (MathF.PI / 4) / around, r = radii[i];
                    int v = m.VertexCount++;
                    m.Positions[v] = new Vector3(MathF.Sin(a) * r, 0, MathF.Cos(a) * r);
                    m.Uv0[v] = new Vector4(MathF.Max(r - (i > 0 ? radii[i - 1] : 0), r * (MathF.PI / 4) / around), r, 0, 0);
                }
            for (int i = 0; i + 1 < rings; i++)
                for (int k = 0; k < around; k++)
                {
                    int a = i * row + k, b = a + row;
                    if (i == 0) { m.Triangle(a, b, b + 1); continue; }
                    if (((i + k) & 1) == 0) { m.Triangle(a, b, b + 1); m.Triangle(a, b + 1, a + 1); } else { m.Triangle(a, b, a + 1); m.Triangle(a + 1, b, b + 1); }
                }
            return m;
        }

        /// <summary>Turn of sector i.</summary>
        public static Matrix4x4 SectorMatrix(int i) => Matrix4x4.CreateRotationY(i * MathF.PI / 4);
    }
}
