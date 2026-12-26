using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// Everything that stands on the island and can be drawn in batches: placed props and resource nodes. Decides what is worth
    /// drawing from where the eye is, and how detailed. Unity and the preview renderer draw the same list.
    /// </summary>
    public sealed class Scenery
    {
        public struct Item
        {
            public string Model;
            public string Spent;        // drawn instead once the node is used up; null = nothing
            public Matrix4x4 Matrix;
            public Vector3 Position;
            public float Scale, DrawDistance;
            public int Node;            // index into WorldGen.Nodes, or -1
            public PropCollider Collider;
        }

        public readonly Item[] Items;

        public Scenery()
        {
            var list = new List<Item>(WorldGen.Props.Count + WorldGen.Nodes.Count);
            foreach (var p in WorldGen.Props)
                list.Add(new Item { Model = p.Model, Matrix = Matrix4x4.CreateScale(p.Scale) * Matrix4x4.CreateFromQuaternion(p.Rotation) * Matrix4x4.CreateTranslation(p.Position), Position = p.Position, Scale = p.Scale.X, DrawDistance = p.DrawDistance, Node = -1, Collider = p.Collider });
            for (int i = 0; i < WorldGen.Nodes.Count; i++)
            {
                var n = WorldGen.Nodes[i]; var def = NodeTable.Get(n.Kind);
                list.Add(new Item { Model = def.Models[n.Variant % def.Models.Length], Spent = NodeTable.DepletedModel(n.Kind), Matrix = NodeMatrix(n), Position = n.Position, Scale = n.Scale, DrawDistance = Far(n.Kind), Node = i, Collider = Solid(n.Kind) ? PropCollider.Mesh : PropCollider.None });
            }
            Items = list.ToArray();
        }

        /// <summary>Palms grow upright, heaps lie on the slope.</summary>
        public static Matrix4x4 NodeMatrix(in NodePlacement n)
        {
            float lean = n.Kind == NodeKind.PalmTree || n.Kind == NodeKind.YoungPalm ? 0.12f : n.Kind == NodeKind.FiberBush || n.Kind == NodeKind.GrapeBush ? 0.4f : 0.8f;
            var up = Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, n.GroundNormal, lean));
            var tilt = Quaternion.Normalize(new Quaternion(Vector3.Cross(Vector3.UnitY, up), 1 + up.Y));
            return Matrix4x4.CreateScale(n.Scale) * Matrix4x4.CreateFromQuaternion(tilt * Quaternion.CreateFromAxisAngle(Vector3.UnitY, n.Yaw)) * Matrix4x4.CreateTranslation(n.Position);
        }

        static bool Solid(NodeKind k) => k != NodeKind.FiberBush && k != NodeKind.GrapeBush;
        static float Far(NodeKind k) => k == NodeKind.PalmTree ? 900 : k == NodeKind.YoungPalm ? 220 : k == NodeKind.Boulder || k == NodeKind.ObsidianVein || k == NodeKind.ScrapHeap ? 160 : 80;

        /// <summary>
        /// Level of detail for something this far away, or -1 to leave it out. radius: size of the model times its scale.
        /// </summary>
        public static int LodFor(float distance, float radius, float drawDistance, int lods, bool desktop)
        {
            float d = distance - radius;
            if (d > drawDistance * (desktop ? 1.6f : 1f)) return -1;
            if (lods < 2) return 0;
            float near = (8 + radius * 5.5f) * (desktop ? 1.7f : 0.85f);
            return d < near ? 0 : lods < 3 || d < near * 3 ? 1 : 2;
        }

        /// <summary>The model to draw for an item right now, or null.</summary>
        public static string ModelNow(in Item item, NodeState[] nodes) =>
            item.Node >= 0 && item.Node < nodes.Length && nodes[item.Node].Health01 <= 0 ? item.Spent : item.Model;
    }
}
