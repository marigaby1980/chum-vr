using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>
    /// Boards are drawn as one mesh with one material (Chum/Ui) and one atlas, text included, so a full pack board costs a
    /// single draw call plus the 3D item models. The same vertices feed Unity and the preview renderer.
    /// </summary>
    public struct UiVertex
    {
        public Vector3 Position;    // board space, metres; the board faces the reader along -Z (Unity: board forward points away from the reader)
        public Vector4 Local;       // xy = offset from the element centre in metres, zw = half size
        public Vector4 Shape;       // x corner radius, y border width, z glow 0..1, w shape: 0 panel, 1 glyph, 2 icon, 3 ring, 4 bar
        public Vector4 Atlas;       // xy = atlas uv (glyph, icon), z = value 0..1 (ring, bar), w = UiState bits
        public Vector4 Fill;        // linear RGBA
        public Vector4 Edge;        // linear RGBA of border or halo
    }

    public sealed class UiMeshData
    {
        public UiVertex[] Vertices = Array.Empty<UiVertex>();
        public int VertexCount;
        public int[] Indices = Array.Empty<int>();
        public int IndexCount;
    }
}
