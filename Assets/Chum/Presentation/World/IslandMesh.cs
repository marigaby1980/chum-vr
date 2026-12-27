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

        // ------------------------------------------------------------------ from afar

        const int BlockSide = 4;
        /// <summary>Four by four chunks in one piece, all at the coarsest level. An island seen from the sea would otherwise be a hundred and fifty things to draw.</summary>
        public sealed class Block { public Chunk[] Chunks; public Vector3 Centre, Extents; public float MaxHeight; }

        /// <summary>From this distance on a block takes the place of its chunks, which would all be at the coarsest level by then.</summary>
        public static float BlocksFrom(bool desktop) => desktop ? 255 : 170;

        public static Block[] Blocks(Chunk[] chunks)
        {
            var sets = new System.Collections.Generic.Dictionary<(int, int), System.Collections.Generic.List<Chunk>>(); var order = new System.Collections.Generic.List<(int, int)>();
            foreach (var c in chunks) { var key = ((c.X + 64) / BlockSide, (c.Z + 64) / BlockSide); if (!sets.TryGetValue(key, out var l)) { sets[key] = l = new System.Collections.Generic.List<Chunk>(); order.Add(key); } l.Add(c); }
            var all = new Block[order.Count];
            for (int i = 0; i < all.Length; i++)
            {
                var l = sets[order[i]]; Vector3 lo = new Vector3(float.MaxValue), hi = new Vector3(float.MinValue);
                foreach (var c in l) { lo = Vector3.Min(lo, c.Centre - c.Extents); hi = Vector3.Max(hi, c.Centre + c.Extents); }
                all[i] = new Block { Chunks = l.ToArray(), Centre = (lo + hi) / 2, Extents = (hi - lo) / 2, MaxHeight = hi.Y - 1 };
            }
            return all;
        }

        public static float Distance(Block b, Vector3 eye) => Vector3.Max(Vector3.Abs(eye - b.Centre) - b.Extents, Vector3.Zero).Length();

        /// <summary>Sea floor so deep and so far away that neither from above nor from under water anything of it is left.</summary>
        public static bool Lost(float maxHeight, float distance, Vector3 eye) => maxHeight < -14 && distance > 120 + 10 * MathF.Max(0, eye.Y);

        public static MeshData Build(WorldMap map, Block block)
        {
            MeshData all = null;
            foreach (var c in block.Chunks)
            {
                var m = Build(map, c, Lods - 1); all ??= new MeshData(m.VertexCount * block.Chunks.Length, m.IndexCount * block.Chunks.Length, true, true, 1); int first = all.VertexCount, n = m.VertexCount;
                Array.Copy(m.Positions, 0, all.Positions, first, n); Array.Copy(m.Normals, 0, all.Normals, first, n); Array.Copy(m.Colors, 0, all.Colors, first, n); Array.Copy(m.Uv0, 0, all.Uv0, first, n);
                for (int i = 0; i < m.IndexCount; i++) all.Indices[all.IndexCount + i] = m.Indices[i] + first;
                all.VertexCount += n; all.IndexCount += m.IndexCount;
            }
            return all;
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
                    m.Colors[i] = map.Layers(wx, wz, out float dark, out float wet);
                    var land = m.Colors[i]; float sand = Math.Clamp((1 - land.X - land.Y - land.Z - land.W) * (1 - wet) * (y - 0.4f), 0, 1);
                    var mound = step > 1 ? Vector2.Zero : Mounds(wx, wz) * (sand * 2 * step);
                    m.Normals[i] = Vector3.Normalize(new Vector3(h[c - 1] - h[c + 1] - mound.X, 2 * step, h[c - row - 2] - h[c + row + 2] - mound.Y));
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

        /// <summary>
        /// The slope of the low mounds wind and feet leave in dry sand. They are two fingers high, too little to feel, so they only bend the
        /// light: ground, props and hands keep to WorldGen.Height.
        /// </summary>
        static Vector2 Mounds(float x, float z)
        {
            float bend = 1.1f * MathF.Sin(0.61f * x - 0.43f * z), a = MathF.Cos(1.9f * x + 0.8f * z + bend), b = MathF.Cos(-1.1f * x + 2.3f * z + 1.7f - bend), c = MathF.Cos(2.7f * x - 1.6f * z + 4.1f + bend);
            return new Vector2(0.050f * a - 0.028f * b + 0.030f * c, 0.021f * a + 0.058f * b - 0.018f * c);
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
