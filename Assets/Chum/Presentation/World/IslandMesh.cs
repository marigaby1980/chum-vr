using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// The ground, cut into square chunks with four levels of detail. The finest level is also what hands push against, so what
    /// you see is what you climb. Skirts hang down round every chunk to hide the hairline gaps between levels.
    /// Colors: x grass, y jungle soil, z rock, w reef (the rest is sand). Uv0: x obsidian, y damp, z occlusion, w unused.
    /// </summary>
    public static class IslandMesh
    {
        public const float ChunkSize = 32;
        public const int Lods = 4, FinestQuads = 64;         // 0.5 m, 1 m, 2 m, 4 m
        public const float DeepestVisible = -34;             // nothing can be made out through this much water
        const int Range = 13;                                // chunks to each side of the origin; covers WorldMap.Extent

        public struct Chunk
        {
            public int X, Z;                                 // lower corner = (X, Z) * ChunkSize
            public float MinHeight, MaxHeight;
            public Vector3 Centre => new Vector3((X + 0.5f) * ChunkSize, (MinHeight + MaxHeight) / 2, (Z + 0.5f) * ChunkSize);
            public Vector3 Extents => new Vector3(ChunkSize / 2, (MaxHeight - MinHeight) / 2 + 1, ChunkSize / 2);
        }

        /// <summary>Every chunk with ground shallow enough to see.</summary>
        public static Chunk[] Chunks(WorldMap map)
        {
            var list = new System.Collections.Generic.List<Chunk>();
            for (int z = -Range; z < Range; z++)
                for (int x = -Range; x < Range; x++)
                {
                    var c = new Chunk { X = x, Z = z, MinHeight = float.MaxValue, MaxHeight = float.MinValue };
                    for (float dz = 0; dz <= ChunkSize; dz += 1)
                        for (float dx = 0; dx <= ChunkSize; dx += 1)
                        {
                            float h = map.HeightAt(x * ChunkSize + dx, z * ChunkSize + dz);
                            c.MinHeight = MathF.Min(c.MinHeight, h); c.MaxHeight = MathF.Max(c.MaxHeight, h);
                        }
                    if (c.MaxHeight > DeepestVisible) list.Add(c);
                }
            return list.ToArray();
        }

        /// <summary>Level of detail for a chunk whose nearest point is this far away.</summary>
        public static int LodFor(float distance, bool desktop)
        {
            float s = desktop ? 1.5f : 1f;
            return distance < 26 * s ? 0 : distance < 72 * s ? 1 : distance < 170 * s ? 2 : 3;
        }

        public static float Distance(in Chunk c, Vector3 eye)
        {
            var d = Vector3.Max(Vector3.Abs(eye - c.Centre) - c.Extents, Vector3.Zero);
            return d.Length();
        }

        public static MeshData Build(WorldMap map, in Chunk chunk, int lod)
        {
            int n = FinestQuads >> lod, row = n + 1;
            float step = ChunkSize / n, ox = chunk.X * ChunkSize, oz = chunk.Z * ChunkSize;
            // One extra ring of heights for the normals.
            var h = new float[(row + 2) * (row + 2)];
            for (int z = -1; z <= row; z++)
                for (int x = -1; x <= row; x++) h[(z + 1) * (row + 2) + x + 1] = WorldGen.Height(ox + x * step, oz + z * step);

            var m = new MeshData(row * row + 4 * row, n * n * 6 + 4 * n * 6, true, true, 1);
            for (int z = 0; z < row; z++)
                for (int x = 0; x < row; x++)
                {
                    int c = (z + 1) * (row + 2) + x + 1;
                    float wx = ox + x * step, wz = oz + z * step, y = h[c];
                    int i = m.VertexCount++;
                    m.Positions[i] = new Vector3(wx, y, wz);
                    m.Normals[i] = Vector3.Normalize(new Vector3(h[c - 1] - h[c + 1], 2 * step, h[c - row - 2] - h[c + row + 2]));
                    m.Colors[i] = map.Layers(wx, wz, out float dark, out float wet);
                    m.Uv0[i] = new Vector4(dark, wet, Occlusion(map, wx, y, wz), 0);
                }
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int a = z * row + x, b = a + row;
                    // Split along the diagonal that bends least, so ridges and gullies stay crisp.
                    if (MathF.Abs(m.Positions[a].Y - m.Positions[b + 1].Y) < MathF.Abs(m.Positions[a + 1].Y - m.Positions[b].Y)) { m.Triangle(a, b, b + 1); m.Triangle(a, b + 1, a + 1); }
                    else { m.Triangle(a, b, a + 1); m.Triangle(a + 1, b, b + 1); }
                }
            float drop = 0.35f + 0.5f * step;
            Skirt(m, 0, 1, row, drop, true); Skirt(m, row * (row - 1), 1, row, drop, false);
            Skirt(m, 0, row, row, drop, false); Skirt(m, row - 1, row, row, drop, true);
            return m;
        }

        static void Skirt(MeshData m, int first, int stride, int count, float drop, bool flip)
        {
            int start = m.VertexCount;
            for (int k = 0; k < count; k++)
            {
                int s = first + k * stride, i = m.VertexCount++;
                m.Positions[i] = m.Positions[s] - new Vector3(0, drop, 0);
                m.Normals[i] = m.Normals[s]; m.Colors[i] = m.Colors[s]; m.Uv0[i] = m.Uv0[s];
            }
            for (int k = 0; k + 1 < count; k++)
            {
                int a = first + k * stride, b = a + stride, c = start + k, d = c + 1;
                if (flip) { m.Triangle(a, b, d); m.Triangle(a, d, c); } else { m.Triangle(a, d, b); m.Triangle(a, c, d); }
            }
        }

        /// <summary>How much sky a spot sees past the ground around it.</summary>
        static float Occlusion(WorldMap map, float x, float y, float z)
        {
            float blocked = 0;
            for (int i = 0; i < 8; i++)
            {
                float a = i * (MathF.PI / 4), cx = MathF.Cos(a), cz = MathF.Sin(a), up = 0;
                for (int k = 0; k < 3; k++) { float r = k == 0 ? 1.6f : k == 1 ? 4f : 9f; up = MathF.Max(up, (map.HeightAt(x + cx * r, z + cz * r) - y) / r); }
                blocked += up / MathF.Sqrt(1 + up * up);
            }
            return 1 - 0.85f * blocked / 8;
        }
    }
}
