using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// Bones of one model as they sit in the bind pose, in root space. Built from the GLB by tools and from the imported
    /// prefab by Unity, so animators never depend on how an importer orients local bone axes.
    /// </summary>
    public sealed class SkeletonDef
    {
        public string[] Names = Array.Empty<string>();
        public int[] Parents = Array.Empty<int>();   // -1 for the root
        public Vector3[] BindPosition = Array.Empty<Vector3>();
        public Quaternion[] BindRotation = Array.Empty<Quaternion>();

        public int Find(string name)
        {
            for (int i = 0; i < Names.Length; i++) if (Names[i] == name) return i;
            return -1;
        }
    }

    /// <summary>
    /// Where one bone should be, in root space. Rotation is the change from the bind pose, so the final bone rotation is
    /// Rotation * BindRotation. Scale 0 collapses the bone: that is how a bitten-off limb disappears.
    /// </summary>
    public struct BonePose
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public float Scale;
    }

    /// <summary>Per-frame material inputs for the Chum/Creature shader.</summary>
    public struct CreatureLook
    {
        public float EyeGlow;       // 0..1
        public float GlandGlow;     // lure, gill sacs
        public float Wetness;       // 0 dry .. 1 dripping
        public float BloodCoat;     // 0..1, how drenched in blood
        public float Flush;         // brief flash when hit
        public float Strip;         // 0..1 butchered down to bone
    }

    /// <summary>Turns replicated state into bones. One instance per creature; keeps its own history for follow-through.</summary>
    public interface ICreatureAnimator
    {
        SkeletonDef Skeleton { get; }
        Vector3 RootPosition { get; }
        Quaternion RootRotation { get; }
        float RootScale { get; }
        BonePose[] Pose { get; }    // parallel to Skeleton.Names
        CreatureLook Look { get; }
    }

    public interface IMonsterAnimator : ICreatureAnimator
    {
        /// <summary>The monster it was last updated for.</summary>
        int MonsterId { get; }
        void Update(MonsterState monster, WorldState world, double now, float dt);
        /// <summary>World position of a hit zone right now, for aiming, audio and gore.</summary>
        Vector3 PartPosition(MonsterPart part);
    }

    public interface IApeAnimator : ICreatureAnimator
    {
        /// <summary>firstPerson hides nothing itself but keeps the neck and shoulders out of the wearer's eyes.</summary>
        void Update(PlayerState player, WorldState world, double now, float dt, bool firstPerson);
    }
}
