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
    public struct Chunk { public int Mesh; /* index into GoreMeshes.Names */ public Vector3 Position; public Quaternion Rotation; public float Scale, Blood, Crush; /* 1 = flattened by a bite */ public uint Tint; public LimbFlags Gone; /* limbs a half body had already lost */ public int Limbs; /* 1 + where in GoreSim.Limbs its arms and legs are; 0 = it has none that swing */ }
    public struct GorePiece { public int Mesh; public Matrix4x4 At; public Vector4 Hinge, Bend; }     // one model of a chunk, ready to draw; the last two go to Chum/Gore as they are
    public struct Splat { public Vector3 Position, Normal; public int RaftId; public float Size, Spin, Wetness; public byte Shape; }
    public struct GutRope { public int First, Count; public float Radius; } // slice of GoreSim.GutPoints
    public struct BloodCloud { public Vector3 Position; public float Radius, Density; } // tints the water; read by the ocean and fog shaders

    /// <summary>GLB models used for flying pieces. Order matters: Chunk.Mesh indexes into it.</summary>
    public static class GoreMeshes
    {
        public static readonly string[] Names =
        {
            "gib_meat_a", "gib_meat_b", "gib_meat_c", "gib_meat_d", "gib_bone_a", "gib_bone_b", "gib_rib", "gib_skull_shard",
            "gib_ape_head", "gib_ape_arm", "gib_ape_hand", "gib_ape_leg", "gib_ape_foot", "gib_ape_torso", "gib_ape_pelvis",
            "gib_ape_upper", "gib_ape_lower", "gib_ape_left", "gib_ape_right",                                                                                     // the halves of one ripped in two, see HalfBody
            "gib_ape_fullarm_l", "gib_ape_fullarm_r", "gib_ape_tornarm_l", "gib_ape_tornarm_r", "gib_ape_fullleg_l", "gib_ape_fullleg_r", "gib_ape_tornleg_l", "gib_ape_tornleg_r", // and what hangs from them
            "gib_heart", "gib_eye", "gib_liver", "gib_ripjaw_head", "gib_ripjaw_tail", "gib_ripjaw_fin", "gib_monster_fin", "gib_monster_tooth", "gib_fur_scrap",
        };
        public static int Index(string name) => Array.IndexOf(Names, name);

        /// <summary>The most models one loose piece is drawn with: a half body and its two limbs.</summary>
        public const int MostPieces = 3;
    }
}
