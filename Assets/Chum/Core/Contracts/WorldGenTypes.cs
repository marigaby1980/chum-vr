using System.Numerics;

namespace Chum.Core
{
    /// <summary>A resource node's fixed place in the world. Its changing state is WorldState.Nodes[same index].</summary>
    public struct NodePlacement
    {
        public NodeKind Kind;
        public byte Variant;        // index into NodeDef.Models
        public Vector3 Position;
        public float Yaw, Scale;    // radians, uniform
        public Vector3 GroundNormal;
    }

    public enum PropCollider : byte { None, Mesh, Box, Capsule }

    /// <summary>Scenery that never changes: cliffs, ferns, the wreck, skeletons.</summary>
    public struct PropPlacement
    {
        public string Model;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;
        public PropCollider Collider;
        public float DrawDistance;
    }

    /// <summary>Named places: camp, wreck, bone reef, obsidian stacks, peak.</summary>
    public struct Landmark
    {
        public string Name;
        public Vector3 Position;
        public float Radius;
    }
}
