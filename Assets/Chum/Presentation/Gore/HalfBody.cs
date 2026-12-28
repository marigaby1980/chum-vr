using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// An ape that was ripped in two: which models each half is made of, and where its arms and legs are hinged. All of it is measured in the whole
    /// ape as it was modelled, in metres: up from its feet, forwards from its spine, its right to +X. ABOUT in gore.py has the same numbers.
    /// </summary>
    public static class HalfBody
    {
        /// <summary>An arm or a leg: where it joins the trunk, where it bends, where it ends, and the living ape's bones at the last two.</summary>
        public struct Limb
        {
            public LimbFlags Flag; public bool Arm; public Vector3 Root, Bend, Tip; public string BendBone, TipBone;
            public int Whole, Torn;     // models: all of it, and what there is of it when the ape had lost the part beyond the bend already
            public float Reach;         // how far to both sides of the bend its skin gives, metres
        }

        public struct Half
        {
            public int Mesh; public Vector3 InApe; public Limb First, Second;
            public Vector3 Held; public bool HeldByFirst;   // where teeth have it, and whether that is on its first limb rather than on the trunk
        }

        public static readonly Half Top = New("gib_ape_upper", new Vector3(0, 0.400f, 0), Arm(-1), Arm(1), new Vector3(0.165f, 0.39f, -0.01f)), Bottom = New("gib_ape_lower", new Vector3(0, 0.225f, 0), Leg(-1), Leg(1), new Vector3(-0.088f, 0.075f, 0.015f), true),
            Left = New("gib_ape_left", new Vector3(-0.070f, 0.400f, 0), Arm(-1), Leg(-1), new Vector3(-0.18f, 0.37f, -0.01f)), Right = New("gib_ape_right", new Vector3(0.070f, 0.400f, 0), Arm(1), Leg(1), new Vector3(0.18f, 0.37f, -0.01f));

        static Half New(string mesh, Vector3 inApe, Limb first, Limb second, Vector3 held, bool byFirst = false) => new Half { Mesh = GoreMeshes.Index(mesh), InApe = inApe, First = first, Second = second, Held = held, HeldByFirst = byFirst };
        static Limb Arm(float side)
        {
            string s = side < 0 ? "_l" : "_r"; return new Limb { Flag = side < 0 ? LimbFlags.ArmLeft : LimbFlags.ArmRight, Arm = true, Root = new Vector3(0.140f * side, 0.400f, -0.012f), Bend = new Vector3(0.5124f * side, 0.2559f, -0.0360f), Tip = new Vector3(0.8752f * side, 0.1495f, 0.0020f), BendBone = "forearm" + s, TipBone = "hand" + s,
                Whole = GoreMeshes.Index("gib_ape_fullarm" + s), Torn = GoreMeshes.Index("gib_ape_tornarm" + s), Reach = 0.070f };
        }
        static Limb Leg(float side)
        {
            string s = side < 0 ? "_l" : "_r"; return new Limb { Flag = side < 0 ? LimbFlags.LegLeft : LimbFlags.LegRight, Root = new Vector3(0.062f * side, 0.195f, -0.002f), Bend = new Vector3(0.094f * side, 0.114f, 0.028f), Tip = new Vector3(0.074f * side, 0.036f, -0.004f), BendBone = "shin" + s, TipBone = "foot" + s,
                Whole = GoreMeshes.Index("gib_ape_fullleg" + s), Torn = GoreMeshes.Index("gib_ape_tornleg" + s), Reach = 0.045f };
        }

        public static bool Is(int mesh) => mesh == Top.Mesh || mesh == Bottom.Mesh || mesh == Left.Mesh || mesh == Right.Mesh;
        /// <summary>The half that is drawn with this model. Only for a mesh that <see cref="Is"/> one.</summary>
        public static ref readonly Half Of(int mesh) { if (mesh == Top.Mesh) return ref Top; if (mesh == Bottom.Mesh) return ref Bottom; if (mesh == Left.Mesh) return ref Left; return ref Right; }
    }

    /// <summary>How the two limbs of a half body are turned, seen from its trunk: measured from the way the ape was modelled, above and below the elbow or knee.</summary>
    public struct LimbPose
    {
        public Quaternion Upper0, Lower0, Upper1, Lower1;
        public static LimbPose Straight => new LimbPose { Upper0 = Quaternion.Identity, Lower0 = Quaternion.Identity, Upper1 = Quaternion.Identity, Lower1 = Quaternion.Identity };
    }
}
