using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// A mesh of quads that the vertex shader spreads out: particles, drops, splats, rain. Layout as in ChumFx.hlsl:
    /// POSITION centre, COLOR, TEXCOORD0 corner + size + spin, TEXCOORD1 velocity or normal + kind or age.
    /// </summary>
    public sealed class Quads
    {
        public readonly MeshData Mesh;
        public readonly int Max;
        public int Count => Mesh.VertexCount / 4;

        public Quads(int max)
        {
            Max = max; Mesh = new MeshData(max * 4, max * 6, false, true, 2);
            for (int i = 0; i < max; i++) { Mesh.Quad(4 * i, 4 * i + 1, 4 * i + 2, 4 * i + 3); }
            Mesh.IndexCount = 0;
        }

        public void Clear() { Mesh.VertexCount = 0; Mesh.IndexCount = 0; }

        public void Add(Vector3 centre, Vector4 color, float size, float spin, Vector3 along, float kind)
        {
            int v = Mesh.VertexCount; if (v + 4 > Mesh.Positions.Length) return;
            for (int k = 0; k < 4; k++)
            {
                Mesh.Positions[v + k] = centre; Mesh.Colors[v + k] = color;
                Mesh.Uv0[v + k] = new Vector4(k == 1 || k == 2 ? 1 : -1, k > 1 ? 1 : -1, size, spin);
                Mesh.Uv1[v + k] = new Vector4(along, kind);
            }
            Mesh.VertexCount = v + 4; Mesh.IndexCount += 6;
        }

        /// <summary>One link of a strip that the shader widens towards the eye: from p0 to p1, each end with its own direction, half width, place along the strip and colour.</summary>
        public void Strip(Vector3 p0, Vector3 t0, float w0, float y0, Vector4 c0, Vector3 p1, Vector3 t1, float w1, float y1, Vector4 c1, float seed, float kind)
        {
            int v = Mesh.VertexCount; if (v + 4 > Mesh.Positions.Length) return;
            for (int k = 0; k < 4; k++)
            {
                bool far = k > 1; Mesh.Positions[v + k] = far ? p1 : p0; Mesh.Colors[v + k] = far ? c1 : c0;
                Mesh.Uv0[v + k] = new Vector4(k == 1 || k == 2 ? 1 : -1, far ? y1 : y0, far ? w1 : w0, seed); Mesh.Uv1[v + k] = new Vector4(far ? t1 : t0, kind);
            }
            Mesh.VertexCount = v + 4; Mesh.IndexCount += 6;
        }

        /// <summary>A corner of a patch that is drawn exactly where it is: place, normal, texture coordinates, colour.</summary>
        public void Corner(int k, Vector3 p, Vector3 normal, float x, float y, float seed, Vector4 color, float kind)
        {
            int v = Mesh.VertexCount; if (v + 4 > Mesh.Positions.Length) return;
            Mesh.Positions[v + k] = p; Mesh.Colors[v + k] = color; Mesh.Uv0[v + k] = new Vector4(x, y, 1, seed); Mesh.Uv1[v + k] = new Vector4(normal, kind);
            if (k == 3) { Mesh.VertexCount = v + 4; Mesh.IndexCount += 6; }
        }

        /// <summary>Meshes that never change: the shader wraps them round the eye. Positions are seeds in 0..1.</summary>
        public static MeshData Motes(int count) => Scatter(count, 11, (r, q) => q.Add(new Vector3(r(), r(), r()), new Vector4(1, 1, 1, 0.3f + 0.7f * r()), 0.0035f + 0.009f * MathF.Pow(r(), 4), 0, Vector3.Zero, 0));
        public static MeshData Shafts(int count) => Scatter(count, 23, (r, q) => q.Add(new Vector3(r(), r(), r()), Vector4.One, 0.25f + 1.1f * r() * r(), 0, Vector3.Zero, 0));
        public static MeshData Rain(int count) => Scatter(count, 5, (r, q) => q.Add(new Vector3(r(), r(), r()), new Vector4(1, 1, 1, r()), 1, 0, Vector3.Zero, 0));

        static MeshData Scatter(int count, int seed, Action<Func<float>, Quads> one)
        {
            var random = new Random(seed); var q = new Quads(count);
            Func<float> next = () => (float)random.NextDouble();
            for (int i = 0; i < count; i++) one(next, q);
            return q.Mesh;
        }

        public static int MoteCount(bool desktop) => desktop ? 1400 : 500;
        public static int ShaftCount(bool desktop) => desktop ? 90 : 36;
        public static int RainCount(bool desktop) => desktop ? 11000 : 3000;
    }
}
