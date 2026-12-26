using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>Turns what GoreSim keeps into meshes for Chum/Blood, Chum/Splat, Chum/Guts and instances of the gib models.</summary>
    public static class GoreDraw
    {
        public static void Droplets(Droplet[] d, int count, Quads into)
        {
            into.Clear();
            for (int i = 0; i < count; i++) into.Add(d[i].Position, new Vector4(1, 1, 1, d[i].Darkness), d[i].Size, 0, d[i].Velocity, d[i].Age01);
        }

        public static void Splats(Splat[] s, int count, IGoreWorld world, Quads into)
        {
            into.Clear(); int raft = 0; var m = Matrix4x4.Identity;
            for (int i = 0; i < count; i++)
            {
                if (s[i].RaftId != raft) { raft = s[i].RaftId; m = raft == 0 ? Matrix4x4.Identity : world.RaftToWorld(raft); }
                into.Add(Vector3.Transform(s[i].Position, m), new Vector4(s[i].Wetness, 0, 0, 1), s[i].Size, s[i].Spin, Vector3.TransformNormal(s[i].Normal, m), s[i].Shape);
            }
        }

        public static void Guts(Vector3[] points, GutRope[] ropes, int count, MeshData into)
        {
            into.Clear();
            for (int i = 0; i < count; i++) if (ropes[i].Count > 1) Tubes.Along(into, new ReadOnlySpan<Vector3>(points, ropes[i].First, ropes[i].Count), ropes[i].Radius, Tubes.GutSides, 0.28f, 0, 1);
        }

        /// <summary>_Chunk in Chum/Gore: fur colour and how bloody.</summary>
        public static Vector4 Look(in Chunk c) => new Vector4(c.Tint == 0 ? new Vector3(0.2f, 0.1f, 0.05f) : Materials.Linear(c.Tint), c.Blood);
        public static Matrix4x4 Place(in Chunk c) => Matrix4x4.CreateScale(c.Scale) * Matrix4x4.CreateFromQuaternion(c.Rotation) * Matrix4x4.CreateTranslation(c.Position);
    }
}
