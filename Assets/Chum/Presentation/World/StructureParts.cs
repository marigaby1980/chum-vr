using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>What the moving parts of a structure model do. Returned matrices go in front of the node's own transform.</summary>
    public static class StructureParts
    {
        public static Matrix4x4? Move(string node, StructureState s, RaftState raft)
        {
            int cut = node.IndexOf("_LOD", StringComparison.Ordinal); if (cut > 0) node = node.Substring(0, cut);
            switch (node)
            {
                case "yaw": return s.Kind == StructureKind.Ballista ? Matrix4x4.CreateRotationY(s.ValueA) : (Matrix4x4?)null;
                case "pitch": return s.Kind == StructureKind.Ballista ? Matrix4x4.CreateRotationX(-s.ValueB) : (Matrix4x4?)null;
                case "rudder": return Matrix4x4.CreateRotationY((raft != null ? raft.Rudder : s.ValueA) * -0.6f);
                case "sail":
                    // Reefed, not switched off: the cloth gathers under its yard and fills as it is let down.
                    float set = Math.Clamp(raft != null ? raft.SailSet : s.ValueA, 0, 1);
                    return Matrix4x4.CreateScale(1, 0.10f + 0.90f * set, 0.45f + 0.55f * set);
                case "lid": return s.Active ? Matrix4x4.CreateRotationX(-1.25f) : (Matrix4x4?)null;
                default: return null;
            }
        }
    }
}
