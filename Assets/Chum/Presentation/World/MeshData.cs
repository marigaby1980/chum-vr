using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// Vertex arrays for everything we build in code: terrain, sea, ropes, guts, splats, particles. Arrays may be longer than
    /// the counts so they can be refilled every frame without allocating. An empty array means the stream is not used.
    /// </summary>
    public sealed class MeshData
    {
        public Vector3[] Positions = Array.Empty<Vector3>();
        public Vector3[] Normals = Array.Empty<Vector3>();
        public Vector4[] Tangents = Array.Empty<Vector4>();     // only where a normal map needs them
        public Vector4[] Colors = Array.Empty<Vector4>();
        public Vector4[] Uv0 = Array.Empty<Vector4>();
        public Vector4[] Uv1 = Array.Empty<Vector4>();
        public Vector4[] Uv2 = Array.Empty<Vector4>();
        public int[] Indices = Array.Empty<int>();
        public int VertexCount, IndexCount;

        public MeshData() { }

        public MeshData(int vertices, int indices, bool normals = true, bool colors = false, int uvs = 0)
        {
            Positions = new Vector3[vertices]; Indices = new int[indices];
            if (normals) Normals = new Vector3[vertices];
            if (colors) Colors = new Vector4[vertices];
            if (uvs > 0) Uv0 = new Vector4[vertices];
            if (uvs > 1) Uv1 = new Vector4[vertices];
            if (uvs > 2) Uv2 = new Vector4[vertices];
        }

        public void Clear() { VertexCount = 0; IndexCount = 0; }

        public void Triangle(int a, int b, int c) { Indices[IndexCount++] = a; Indices[IndexCount++] = b; Indices[IndexCount++] = c; }
        /// <summary>Corners in clockwise order as seen from the front.</summary>
        public void Quad(int a, int b, int c, int d) { Triangle(a, b, c); Triangle(a, c, d); }
    }
}
