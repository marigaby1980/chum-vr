using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>What loose gore can bump into. Implemented over WorldState so it works with no physics engine.</summary>
    public interface IGoreWorld
    {
        /// <summary>First solid thing between two points: ground or raft. raftId is 0 for the ground.</summary>
        bool Sweep(Vector3 from, Vector3 to, float radius, out Vector3 point, out Vector3 normal, out int raftId);
        float WaterHeight(float x, float z);
        /// <summary>Raft-local to world, so splats and chunks ride along on a moving deck.</summary>
        Matrix4x4 RaftToWorld(int raftId);
    }

    public struct GoreSettings
    {
        public float Amount;        // 0 = off (bubbles and a fade), 0.35 = reduced, 1 = the full butcher shop (default)
        public int MaxDroplets, MaxChunks, MaxSplats, MaxGuts, MaxClouds;
        public static GoreSettings Overkill => new GoreSettings { Amount = 1, MaxDroplets = 1400, MaxChunks = 90, MaxSplats = 220, MaxGuts = 8, MaxClouds = 16 };
        public static GoreSettings Quest => new GoreSettings { Amount = 1, MaxDroplets = 700, MaxChunks = 55, MaxSplats = 120, MaxGuts = 5, MaxClouds = 10 };
    }

    // Render data. GoreSim fills these arrays every frame; Unity and the preview renderer both just draw them.

    public struct Droplet { public Vector3 Position, Velocity; public float Size, Age01, Darkness; }
    public struct Chunk { public int Mesh; /* index into GoreMeshes.Names */ public Vector3 Position; public Quaternion Rotation; public float Scale, Blood, Crush; /* 1 = flattened by a bite */ public uint Tint; public LimbFlags Gone; /* limbs a half body had already lost */ }
    public struct Splat { public Vector3 Position, Normal; public int RaftId; public float Size, Spin, Wetness; public byte Shape; }
    public struct GutRope { public int First, Count; public float Radius; } // slice of GoreSim.GutPoints
    public struct BloodCloud { public Vector3 Position; public float Radius, Density; } // tints the water; read by the ocean and fog shaders

    /// <summary>GLB models used for flying pieces. Order matters: Chunk.Mesh indexes into it.</summary>
    public static class GoreMeshes
    {
        public static readonly string[] Names =
        {
            "gib_meat_a", "gib_meat_b", "gib_meat_c", "gib_meat_d", "gib_bone_a", "gib_bone_b", "gib_rib", "gib_skull_shard",
            "gib_ape_head", "gib_ape_arm", "gib_ape_hand", "gib_ape_leg", "gib_ape_foot", "gib_ape_torso", "gib_ape_pelvis", "gib_ape_upper", "gib_ape_upper_arm_l", "gib_ape_upper_arm_r", "gib_ape_upper_end_l", "gib_ape_upper_end_r",
            "gib_ape_lower", "gib_ape_lower_leg_l", "gib_ape_lower_leg_r", "gib_ape_lower_end_l", "gib_ape_lower_end_r",
            "gib_ape_left", "gib_ape_left_arm", "gib_ape_left_arm_end", "gib_ape_left_leg", "gib_ape_left_leg_end",
            "gib_ape_right", "gib_ape_right_arm", "gib_ape_right_arm_end", "gib_ape_right_leg", "gib_ape_right_leg_end",
            "gib_heart", "gib_eye", "gib_liver", "gib_ripjaw_head", "gib_ripjaw_tail", "gib_ripjaw_fin", "gib_monster_fin", "gib_monster_tooth", "gib_fur_scrap",
        };
        public static int Index(string name) => Array.IndexOf(Names, name);

        /// <summary>The most models one loose piece is drawn with: a half body and what is left of its two limbs.</summary>
        public const int MostPieces = 3;
        // Half bodies carry their forearms and shins as models of their own, stored about the same point: per limb, the one drawn when
        // the ape still had it and the torn end drawn when not.
        static readonly (int Half, LimbFlags Limb, int Whole, int Torn)[] limbs =
        {
            Carries("gib_ape_upper", LimbFlags.ArmLeft, "gib_ape_upper_arm_l", "gib_ape_upper_end_l"), Carries("gib_ape_upper", LimbFlags.ArmRight, "gib_ape_upper_arm_r", "gib_ape_upper_end_r"),
            Carries("gib_ape_lower", LimbFlags.LegLeft, "gib_ape_lower_leg_l", "gib_ape_lower_end_l"), Carries("gib_ape_lower", LimbFlags.LegRight, "gib_ape_lower_leg_r", "gib_ape_lower_end_r"),
            Carries("gib_ape_left", LimbFlags.ArmLeft, "gib_ape_left_arm", "gib_ape_left_arm_end"), Carries("gib_ape_left", LimbFlags.LegLeft, "gib_ape_left_leg", "gib_ape_left_leg_end"),
            Carries("gib_ape_right", LimbFlags.ArmRight, "gib_ape_right_arm", "gib_ape_right_arm_end"), Carries("gib_ape_right", LimbFlags.LegRight, "gib_ape_right_leg", "gib_ape_right_leg_end"),
        };
        static (int, LimbFlags, int, int) Carries(string half, LimbFlags limb, string whole, string torn) => (Index(half), limb, Index(whole), Index(torn));

        /// <summary>Which models to draw, all in the same place, for one loose piece. Returns how many were written into <paramref name="into"/>.</summary>
        public static int Pieces(in Chunk c, int[] into)
        {
            int n = 0; into[n++] = c.Mesh;
            foreach (var l in limbs) if (l.Half == c.Mesh && n < into.Length) into[n++] = (c.Gone & l.Limb) == 0 ? l.Whole : l.Torn;
            return n;
        }
    }
}
