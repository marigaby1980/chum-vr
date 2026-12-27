using System;
using Chum.Presentation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Chum.Rendering
{
    /// <summary>Keeps a Unity mesh in step with a MeshData that is filled anew every frame. Allocates only when the mesh has to grow.</summary>
    sealed class MeshFeed
    {
        const MeshUpdateFlags Trust = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        public readonly Mesh Mesh;
        /// <summary>Something to draw since the last Upload.</summary>
        public bool Any { get; private set; }

        VertexAttributeDescriptor[] layout; bool streams; int stride, vertexRoom, indexRoom; float[] packed = Array.Empty<float>();

        public MeshFeed(string name, bool changes = true) { Mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave }; if (changes) Mesh.MarkDynamic(); }

        public MeshFeed(string name, MeshData once, in Bounds bounds) : this(name, false) => Upload(once, bounds);

        void Layout(MeshData d)
        {
            int n = 1 + On(d.Normals) + On(d.Tangents) + On(d.Colors) + On(d.Uv0) + On(d.Uv1) + On(d.Uv2);
            streams = n <= 4;                            // Unity has four vertex streams: up to there every array is copied as it is
            layout = new VertexAttributeDescriptor[n]; int i = 0; stride = 0;
            void Take(VertexAttribute a, int width) { layout[i] = new VertexAttributeDescriptor(a, VertexAttributeFormat.Float32, width, streams ? i : 0); i++; stride += width; }
            Take(VertexAttribute.Position, 3); if (d.Normals.Length > 0) Take(VertexAttribute.Normal, 3); if (d.Tangents.Length > 0) Take(VertexAttribute.Tangent, 4); if (d.Colors.Length > 0) Take(VertexAttribute.Color, 4);
            if (d.Uv0.Length > 0) Take(VertexAttribute.TexCoord0, 4); if (d.Uv1.Length > 0) Take(VertexAttribute.TexCoord1, 4); if (d.Uv2.Length > 0) Take(VertexAttribute.TexCoord2, 4);
        }

        static int On(Array a) => a.Length > 0 ? 1 : 0;

        public void Upload(MeshData d, in Bounds bounds)
        {
            Any = d.VertexCount > 0 && d.IndexCount > 0; if (!Any) return;
            if (layout == null) Layout(d);
            if (d.VertexCount > vertexRoom) { vertexRoom = Mathf.Max(d.VertexCount, vertexRoom * 2); Mesh.SetVertexBufferParams(vertexRoom, layout); }
            if (d.IndexCount > indexRoom) { indexRoom = Mathf.Max(d.IndexCount, indexRoom * 2); Mesh.SetIndexBufferParams(indexRoom, IndexFormat.UInt32); }
            int n = d.VertexCount;
            if (streams)
            {
                int s = 0; Mesh.SetVertexBufferData(d.Positions, 0, 0, n, s++, Trust);
                if (d.Normals.Length > 0) Mesh.SetVertexBufferData(d.Normals, 0, 0, n, s++, Trust); if (d.Tangents.Length > 0) Mesh.SetVertexBufferData(d.Tangents, 0, 0, n, s++, Trust);
                if (d.Colors.Length > 0) Mesh.SetVertexBufferData(d.Colors, 0, 0, n, s++, Trust); if (d.Uv0.Length > 0) Mesh.SetVertexBufferData(d.Uv0, 0, 0, n, s++, Trust);
                if (d.Uv1.Length > 0) Mesh.SetVertexBufferData(d.Uv1, 0, 0, n, s++, Trust); if (d.Uv2.Length > 0) Mesh.SetVertexBufferData(d.Uv2, 0, 0, n, s, Trust);
            }
            else
            {
                if (packed.Length < vertexRoom * stride) packed = new float[vertexRoom * stride];
                int o = 0; Pack(d.Positions, n, ref o); Pack(d.Normals, n, ref o); Pack(d.Tangents, n, ref o); Pack(d.Colors, n, ref o); Pack(d.Uv0, n, ref o); Pack(d.Uv1, n, ref o); Pack(d.Uv2, n, ref o);
                Mesh.SetVertexBufferData(packed, 0, 0, n * stride, 0, Trust);
            }
            Mesh.SetIndexBufferData(d.Indices, 0, 0, d.IndexCount, Trust);
            Mesh.subMeshCount = 1; Mesh.SetSubMesh(0, new SubMeshDescriptor(0, d.IndexCount) { vertexCount = n, bounds = bounds }, Trust); Mesh.bounds = bounds;
        }

        void Pack(System.Numerics.Vector3[] a, int n, ref int at)
        {
            if (a.Length == 0) return;
            for (int i = 0, o = at; i < n; i++, o += stride) { packed[o] = a[i].X; packed[o + 1] = a[i].Y; packed[o + 2] = a[i].Z; }
            at += 3;
        }

        void Pack(System.Numerics.Vector4[] a, int n, ref int at)
        {
            if (a.Length == 0) return;
            for (int i = 0, o = at; i < n; i++, o += stride) { packed[o] = a[i].X; packed[o + 1] = a[i].Y; packed[o + 2] = a[i].Z; packed[o + 3] = a[i].W; }
            at += 4;
        }

        bool primed;
        /// <summary>For the warm-up: takes as much room as this will ever need, and draws it with nothing in it. like: fresh, and only used for its size.</summary>
        public void Prime(MeshData like, string material, in Bounds bounds, bool shadows = false, Camera only = null)
        {
            if (!primed) { primed = true; like.VertexCount = like.Positions.Length; like.IndexCount = like.Indices.Length; Upload(like, bounds); like.Clear(); }
            Draw(material, shadows, only);
        }

        /// <summary>Draws it this frame, in world space.</summary>
        public void Draw(string material, bool shadows = false, Camera only = null)
        {
            if (!Any) return;
            var how = new RenderParams(ChumMaterials.Get(material)) { worldBounds = Mesh.bounds, shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, camera = only };
            Graphics.RenderMesh(how, Mesh, 0, Matrix4x4.identity);
        }

        public void Destroy() { if (Mesh != null) UnityEngine.Object.Destroy(Mesh); }
    }
}
