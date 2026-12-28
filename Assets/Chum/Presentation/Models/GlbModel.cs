using System;
using System.Numerics;

namespace Chum.Presentation
{
    /// <summary>A model that does not follow Docs/ASSETS.md. The message says what to fix in the art script.</summary>
    public sealed class GlbException : Exception
    {
        public GlbException(string message) : base(message) { }
        public GlbException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>
    /// One .glb, already turned into Unity's space: left-handed, +Y up, +Z front, clockwise front faces, texture v running up.
    /// </summary>
    public sealed class GlbModel
    {
        public string Name = "";
        public GlbNode[] Nodes = Array.Empty<GlbNode>();   // parents always come before their children
        public GlbMesh[] Meshes = Array.Empty<GlbMesh>();
        public GlbSkin[] Skins = Array.Empty<GlbSkin>();
        public string[] Materials = Array.Empty<string>();

        public int Find(string node)
        {
            for (int i = 0; i < Nodes.Length; i++) if (Nodes[i].Name == node) return i;
            return -1;
        }

        /// <summary>The first skin's skeleton, or null for a rigid model.</summary>
        public SkeletonDef Skeleton => Skins.Length > 0 ? Skins[0].Skeleton : null;

        public int LodCount
        {
            get { int n = 0; foreach (var node in Nodes) if (node.Mesh >= 0 && !node.IsCollider) n = Math.Max(n, node.Lod + 1); return n; }
        }

        /// <summary>Triangles drawn at one level of detail.</summary>
        public int Triangles(int lod = 0)
        {
            int n = 0;
            foreach (var node in Nodes) if (node.Mesh >= 0 && !node.IsCollider && node.Lod == lod) n += Meshes[node.Mesh].Indices.Length / 3;
            return n;
        }

        /// <summary>Box around everything drawn at LOD0, in model space.</summary>
        public void Bounds(out Vector3 min, out Vector3 max)
        {
            min = new Vector3(float.MaxValue); max = new Vector3(float.MinValue);
            foreach (var node in Nodes)
            {
                if (node.Mesh < 0 || node.IsCollider || node.Lod != 0) continue;
                bool skinned = node.Skin >= 0;
                foreach (var p in Meshes[node.Mesh].Positions)
                {
                    var q = skinned ? p : Vector3.Transform(p, node.ToModel);
                    min = Vector3.Min(min, q); max = Vector3.Max(max, q);
                }
            }
            if (min.X > max.X) min = max = Vector3.Zero;
        }
    }

    public sealed class GlbNode
    {
        public string Name = "";
        public int Parent = -1;
        public Vector3 Position;                         // relative to the parent
        public Quaternion Rotation = Quaternion.Identity;
        public Vector3 Scale = Vector3.One;
        public Matrix4x4 ToModel = Matrix4x4.Identity;   // node space to model space, for row vectors: Vector3.Transform(p, ToModel)
        public int Mesh = -1, Skin = -1;

        public bool IsCollider => Name.EndsWith("_COL", StringComparison.Ordinal);

        /// <summary>0 for the main mesh, n for a node called something_LODn.</summary>
        public int Lod
        {
            get
            {
                int i = Name.Length - 5;
                return i >= 0 && string.CompareOrdinal(Name, i, "_LOD", 0, 4) == 0 && Name[i + 4] >= '0' && Name[i + 4] <= '9' ? Name[i + 4] - '0' : 0;
            }
        }
    }

    /// <summary>Vertex arrays of one mesh. All parts share them. Arrays the file did not have are empty.</summary>
    public sealed class GlbMesh
    {
        public string Name = "";
        public Vector3[] Positions = Array.Empty<Vector3>();
        public Vector3[] Normals = Array.Empty<Vector3>();
        public Vector4[] Tangents = Array.Empty<Vector4>();  // w: bitangent = cross(normal, tangent) * w. Computed when the file has uvs but no tangents
        public Vector2[] Uv0 = Array.Empty<Vector2>();
        public Vector2[] Uv1 = Array.Empty<Vector2>();       // data, passed through as stored: x is the texture array layer
        public Vector4[] Colors = Array.Empty<Vector4>();    // linear
        public ushort[] Joints = Array.Empty<ushort>();      // four per vertex, indices into the skin's skeleton
        public Vector4[] Weights = Array.Empty<Vector4>();   // sum to 1
        public int[] Indices = Array.Empty<int>();
        public GlbPart[] Parts = Array.Empty<GlbPart>();
        public int VertexCount => Positions.Length;
    }

    /// <summary>A run of indices drawn with one material.</summary>
    public struct GlbPart
    {
        public int FirstIndex, IndexCount;
        public string Material;
    }

    public sealed class GlbSkin
    {
        public string Name = "";
        public SkeletonDef Skeleton = new SkeletonDef();             // parents before children
        public int[] JointNodes = Array.Empty<int>();                // GlbModel.Nodes index of each bone
        public Matrix4x4[] InverseBind = Array.Empty<Matrix4x4>();   // model space to bone space, row vectors
    }

    public static class Skinning
    {
        /// <summary>
        /// Matrices that take bind-pose vertices to posed ones, for row vectors, in root space. Needs only bind positions,
        /// because a BonePose rotation is already measured from the bind pose.
        /// </summary>
        public static void Palette(SkeletonDef skeleton, BonePose[] pose, Matrix4x4[] into)
        {
            for (int i = 0; i < skeleton.Names.Length; i++)
            {
                ref readonly var p = ref pose[i];
                var m = Matrix4x4.CreateFromQuaternion(p.Rotation);
                float s = p.Scale;
                m.M11 *= s; m.M12 *= s; m.M13 *= s; m.M21 *= s; m.M22 *= s; m.M23 *= s; m.M31 *= s; m.M32 *= s; m.M33 *= s;
                m.Translation = p.Position - Vector3.TransformNormal(skeleton.BindPosition[i], m);
                into[i] = m;
            }
        }

        /// <summary>Where a point of the unposed body (root space, unscaled) is in the world right now, for harpoons, wounds and blood.</summary>
        public static Vector3 Carry(ICreatureAnimator a, Vector3 bind)
        {
            var def = a.Skeleton; int best = -1; float near = float.MaxValue;
            for (int i = 0; i < def.Names.Length; i++)
            {
                // Nothing sits on an eye, and a bone that is folded away (a lost limb) carries nothing any more.
                if (Loose(def.Names[i]) || a.Pose[i].Scale < 0.01f) continue;
                // The middle of the bone, not its joint: long bones would lose their far half to the next one.
                int child = i; for (int k = i + 1; k < def.Names.Length && child == i; k++) if (def.Parents[k] == i && !Loose(def.Names[k])) child = k;
                float d = Vector3.DistanceSquared((def.BindPosition[i] + def.BindPosition[child]) / 2, bind); if (d < near) { near = d; best = i; }
            }
            return CarryBy(a, best, bind);
        }

        static bool Loose(string bone) => bone.StartsWith("eye", StringComparison.Ordinal) || bone.StartsWith("lid", StringComparison.Ordinal) || bone.StartsWith("gill", StringComparison.Ordinal);

        /// <summary>The same for what an animal has between its teeth: that goes with the skull, whatever else is nearer to it.</summary>
        public static Vector3 CarryOnHead(ICreatureAnimator a, Vector3 bind) => CarryBy(a, a.Skeleton.Find("head"), bind);

        /// <summary>Where a joint is in the world right now; null when the body is not drawn or has no such bone.</summary>
        public static Vector3? Joint(ICreatureAnimator a, string bone) { int i = a == null || a.RootScale < 0.1f ? -1 : a.Skeleton.Find(bone); return i < 0 ? (Vector3?)null : a.RootPosition + Vector3.Transform(a.Pose[i].Position * a.RootScale, a.RootRotation); }

        static Vector3 CarryBy(ICreatureAnimator a, int bone, Vector3 bind)
        {
            if (bone < 0) return a.RootPosition + Vector3.Transform(bind * a.RootScale, a.RootRotation);
            ref readonly var p = ref a.Pose[bone];
            return a.RootPosition + Vector3.Transform((p.Position + Vector3.Transform((bind - a.Skeleton.BindPosition[bone]) * p.Scale, p.Rotation)) * a.RootScale, a.RootRotation);
        }

        /// <summary>The bind pose itself: every bone where the modeller left it.</summary>
        public static BonePose[] BindPose(SkeletonDef skeleton)
        {
            var pose = new BonePose[skeleton.Names.Length];
            for (int i = 0; i < pose.Length; i++) pose[i] = new BonePose { Position = skeleton.BindPosition[i], Rotation = Quaternion.Identity, Scale = 1 };
            return pose;
        }
    }
}
