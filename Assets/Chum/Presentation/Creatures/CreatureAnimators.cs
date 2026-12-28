using System;
using System.Numerics;
using System.Text;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// Makes the animator that belongs to a model. A model that is missing or lacks bones never brings the game down: Problem
    /// says in one sentence what is wrong, and the animator you get back just carries the model around stiffly.
    /// </summary>
    public static class CreatureAnimators
    {
        public static IApeAnimator Ape(SkeletonDef skeleton) => Problem("ape", skeleton) == null ? (IApeAnimator)new ApeAnimator(skeleton) : new StiffAnimator(skeleton);
        public static IMonsterAnimator Monster(MonsterKind kind, SkeletonDef skeleton) => Problem(kind, skeleton) == null ? (IMonsterAnimator)new MonsterAnimator(kind, skeleton) : new StiffAnimator(skeleton);

        /// <summary>By model name: "ape", "ripjaw", "hookmaw" or "leviathan". False, with a sentence to show or log, when it cannot be animated.</summary>
        public static bool TryCreate(string model, SkeletonDef skeleton, out ICreatureAnimator animator, out string problem)
        {
            problem = Problem(model, skeleton); animator = null; if (problem != null) return false;
            if (model == "ape") animator = new ApeAnimator(skeleton); else animator = new MonsterAnimator(KindOf(model), skeleton); return true;
        }

        public static string Problem(MonsterKind kind, SkeletonDef skeleton) { var def = MonsterTable.Get(kind); return def == null ? "There is no monster of kind " + kind + "." : Problem(def.Model, skeleton); }

        /// <summary>Null when the model can be animated, else what is wrong with it.</summary>
        public static string Problem(string model, SkeletonDef skeleton)
        {
            string[] need; if (model == "ape") need = ApeAnimator.Bones; else { var kind = KindOf(model); if (kind == MonsterKind.None) return "There is no animator for a model called '" + model + "'."; need = MonsterAnimator.Bones(kind); }
            if (skeleton == null || skeleton.Names.Length == 0) return "The model '" + model + "' is missing or has no skeleton yet (expected Resources/Chum/Models/" + model + ".glb)."; StringBuilder missing = null;
            foreach (var b in need) if (skeleton.Find(b) < 0) { if (missing == null) missing = new StringBuilder(); else missing.Append(", "); missing.Append(b); }
            for (int i = 0; i < skeleton.Parents.Length; i++) if (skeleton.Parents[i] >= i) return "The skeleton of '" + model + "' lists the bone '" + skeleton.Names[i] + "' before its parent.";
            return missing == null ? null : "The model '" + model + "' lacks these bones: " + missing + ".";
        }

        static MonsterKind KindOf(string model) { foreach (var d in MonsterTable.All) if (d.Model == model) return d.Kind; return MonsterKind.None; }
    }

    /// <summary>Stands in for an animator when the model is not there: the bind pose, moved to where the creature is.</summary>
    sealed class StiffAnimator : IApeAnimator, IMonsterAnimator
    {
        readonly SkeletonDef skeleton; readonly BonePose[] pose; Vector3 at; Quaternion rot = Quaternion.Identity; float scale = 1;
        public StiffAnimator(SkeletonDef s) { skeleton = s ?? new SkeletonDef(); pose = new BonePose[skeleton.Names.Length]; for (int i = 0; i < pose.Length; i++) pose[i] = new BonePose { Position = skeleton.BindPosition[i], Rotation = Quaternion.Identity, Scale = 1 }; }
        public SkeletonDef Skeleton => skeleton;
        public int MonsterId { get; private set; }
        public Vector3 RootPosition => at;
        public Quaternion RootRotation => rot;
        public float RootScale => scale;
        public BonePose[] Pose => pose;
        public CreatureLook Look => new CreatureLook { Wetness = 0.5f, EyeGlow = 1 };
        public Vector3 PartPosition(MonsterPart part) => at;
        public void Update(MonsterState m, WorldState world, double now, float dt) { MonsterId = m.Id; at = m.Position; rot = m.Rotation; scale = m.Scale; }
        public void Update(PlayerState p, WorldState world, double now, float dt, bool firstPerson) { at = p.Pose.Head - Vector3.UnitY * 0.56f; var f = Vector3.Transform(Vector3.UnitZ, p.Pose.HeadRot); rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(f.X, f.Z)); }
    }
}
