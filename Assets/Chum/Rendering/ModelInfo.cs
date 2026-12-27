using System;
using UnityEngine;

namespace Chum.Rendering
{
    /// <summary>
    /// What the importer writes on the root of every model prefab. Materials are named, not linked: ModelLibrary puts the shared
    /// ones on when a model is first asked for, so models can be imported before any material exists.
    /// </summary>
    public sealed class ModelInfo : MonoBehaviour
    {
        [Serializable]
        public struct Part
        {
            public Renderer Renderer;
            /// <summary>GlbPart.Material of every submesh, in order.</summary>
            public string[] Materials;
            public int Lod;
        }

        public Part[] Parts = Array.Empty<Part>();
        /// <summary>Everything drawn at LOD0, in the root's space.</summary>
        public Bounds Bounds;
        /// <summary>The _COL node's mesh in the root's space, readable; null when the model has none.</summary>
        public Mesh Collision;

        [Header("Skinned models only")]
        public Transform[] Bones = Array.Empty<Transform>();
        public string[] BoneNames = Array.Empty<string>();
        public int[] BoneParents = Array.Empty<int>();
        public Vector3[] BindPositions = Array.Empty<Vector3>();

        [NonSerialized] public bool Dressed;
    }
}
