using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using Chum.Core;
using Chum.Presentation;

// PoseStrip <models folder> <scene> <out.txt> <time,time,...>
// State arrives 30 times a second and is interpolated, the animator runs at 72 Hz: the same diet it gets in the game.
static class Program
{
    static Quaternion Yaw(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, a);
    static Quaternion Pitch(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, a);
    static Quaternion Roll(float a) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, a);
    static float S(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

    static void Ape(string scene, float t, PlayerState p, WorldState w)
    {
        const float y0 = 100; // high above the island: only a raft is under the feet
        ref var q = ref p.Pose; q.HeadRot = Quaternion.Identity; q.HandLRot = q.HandRRot = Quaternion.Identity; q.Flags = PoseFlags.None; q.GripL = q.GripR = q.TriggerL = q.TriggerR = 0; p.Life = LifeState.Alive; p.Health = 100; p.Loudness = 0; p.HeldL = p.HeldR = default;
        switch (scene)
        {
            case "stand":
                q.Head = new Vector3(0.05f * MathF.Sin(t), y0 + 0.60f, 0); q.HeadRot = Yaw(0.5f * MathF.Sin(t * 0.9f)) * Pitch(0.1f); q.HandL = new Vector3(-0.30f, y0 + 0.30f, 0.32f); q.HandR = new Vector3(0.28f, y0 + 0.42f + 0.1f * MathF.Sin(t * 2), 0.34f); q.HandLRot = Roll(1.1f); q.HandRRot = Roll(-1.3f) * Pitch(-0.4f); q.GripR = 255; q.TriggerR = 255; p.HeldR = new ItemStack(ItemId.StoneAxe, 1); p.Loudness = 0.7f; q.Velocity = Vector3.Zero; break;
            case "run":
                float z = t * 1.9f, h = 0.10f * MathF.Abs(MathF.Sin(t * 5)); q.Head = new Vector3(0, y0 + 0.66f + h, z); q.HeadRot = Pitch(0.12f); q.Velocity = new Vector3(0, 0.5f * MathF.Cos(t * 10), 1.9f);
                for (int i = 0; i < 2; i++) { float ph = (t * 5 / MathF.PI + i) % 2; bool down = ph < 1; var pos = new Vector3((i == 0 ? -1 : 1) * 0.30f, y0 + (down ? 0.02f : 0.02f + 0.32f * MathF.Sin((ph - 1) * MathF.PI)), z + (down ? 0.42f - 0.62f * ph : -0.20f + 0.62f * (ph - 1))); var r = Pitch(down ? 0 : 0.6f * MathF.Sin((ph - 1) * MathF.PI)); if (i == 0) { q.HandL = pos; q.HandLRot = r; if (down) q.Flags |= PoseFlags.TouchLeft; } else { q.HandR = pos; q.HandRRot = r; if (down) q.Flags |= PoseFlags.TouchRight; } }
                break;
            case "swim":
                q.Head = new Vector3(0, 3000 + 0.1f * MathF.Sin(t * 3), t * 2.4f); q.HeadRot = Pitch(-0.35f); q.Velocity = new Vector3(0, 0.2f, 2.4f); q.Flags = PoseFlags.Swimming; float a = t * 4.2f; for (int i = 0; i < 2; i++) { float s = i == 0 ? -1 : 1; var pos = q.Head + new Vector3(s * (0.18f + 0.30f * MathF.Max(0, MathF.Sin(a))), -0.12f, 0.40f * MathF.Cos(a) + 0.12f); var r = Yaw(-s * 0.5f * MathF.Sin(a)) * Roll(s * 0.6f * MathF.Max(0, MathF.Sin(a))); if (i == 0) { q.HandL = pos; q.HandLRot = r; } else { q.HandR = pos; q.HandRRot = r; } }
                p.Hunt = HuntPhase.Swarm; break;
            case "dying":
                q.Head = new Vector3(0, 3000, 0); q.HandL = q.Head + new Vector3(-0.3f, -0.1f, 0.4f); q.HandR = q.Head + new Vector3(0.3f, -0.1f, 0.4f); q.Flags = PoseFlags.Swimming; p.Life = LifeState.Dying; p.LifeChangedAt = 0; p.Health = 0; p.LostLimbs = t > 1.1f ? LimbFlags.ArmLeft : LimbFlags.None; if (t > 2.4f) p.LostLimbs |= LimbFlags.LegRight; break;
            case "climb":
                q.Head = new Vector3(0, y0 + 0.75f, 0); q.HeadRot = Pitch(-0.7f); q.HandL = q.Head + new Vector3(-0.25f, 0.62f, 0.18f); q.HandR = q.Head + new Vector3(0.22f, 0.10f, 0.30f); q.HandLRot = Pitch(-1.4f); q.HandRRot = Pitch(-1.3f); q.GripL = 160; q.GripR = 160; q.Velocity = new Vector3(0, 0.4f, 0); break;
            // ---- through the wearer's own eyes (rest reach point knife spear loose) and from outside (plant axe)
            case "rest": case "reach": case "point": case "loose": case "spear":
                q.Head = new Vector3(0, y0 + 0.62f, 0); q.HeadRot = Pitch(0.42f); q.HandL = q.Head + new Vector3(-0.19f, -0.23f, 0.36f); q.HandR = q.Head + new Vector3(0.19f, -0.23f, 0.36f); q.HandLRot = Roll(0.45f) * Pitch(-0.35f); q.HandRRot = Roll(-0.45f) * Pitch(-0.35f);
                if (scene == "reach") { q.HeadRot = Pitch(0.15f); q.HandR = q.Head + new Vector3(0.13f, -0.09f, 0.72f); q.HandRRot = Roll(-0.7f) * Pitch(-0.35f); }
                if (scene == "point") { q.HandR = q.Head + new Vector3(0.08f, -0.17f, 0.42f); q.GripR = 200; q.TriggerR = 40; }
                if (scene == "loose") { p.HeldR = new ItemStack(ItemId.RawMeat, 1); p.HeldL = new ItemStack(ItemId.Coconut, 1); q.HandLRot = Roll(1.2f); q.GripL = q.GripR = 255; }
                if (scene == "spear") { p.HeldR = new ItemStack(ItemId.WoodenSpear, 1); q.HandRRot = Roll(-1.35f) * Pitch(-0.2f); q.GripR = q.TriggerR = 255; }
                break;
            case "knife":
                q.Head = new Vector3(0, y0 + 0.52f, 0); q.HeadRot = Pitch(0.80f); q.HandL = new Vector3(-0.17f, y0 + 0.035f, 0.36f); q.HandLRot = Yaw(0.25f); q.Flags = PoseFlags.TouchLeft; q.HandR = q.Head + new Vector3(0.17f, -0.27f, 0.36f); q.HandRRot = Roll(-1.2f) * Pitch(-0.1f); q.GripR = q.TriggerR = 255; p.HeldR = new ItemStack(ItemId.BoneKnife, 1); break;
            case "plant": case "axe":
                q.Head = new Vector3(0, y0 + 0.60f, 0); q.HandL = new Vector3(-0.30f, y0 + 0.035f, 0.24f); q.Flags = PoseFlags.TouchLeft;
                if (scene == "plant") { q.HandR = q.Head + new Vector3(0.24f, 0.42f, 0.16f); q.HandRRot = Pitch(-1.45f); } else { q.HandR = q.Head + new Vector3(0.12f, -0.16f, 0.36f); q.HandRRot = Roll(-1.4f); q.GripR = q.TriggerR = 255; p.HeldR = new ItemStack(ItemId.StoneAxe, 1); }
                break;
            case "first": // the wearer's own view of themselves
                q.Head = new Vector3(0, y0 + 0.62f, 0); q.HeadRot = Pitch(0.75f); q.HandL = q.Head + new Vector3(-0.17f, -0.20f, 0.27f); q.HandR = q.Head + new Vector3(0.17f, -0.17f, 0.28f); q.HandLRot = Roll(0.2f) * Pitch(-0.2f); q.HandRRot = Roll(-1.2f) * Pitch(-0.3f); q.GripR = 255; q.TriggerR = 255; p.HeldR = new ItemStack(ItemId.StoneAxe, 1); break;
        }
    }

    static void Monster(string scene, float t, MonsterState m, WorldState w, MonsterDef d)
    {
        float L = d.Length; Vector3 Path(float s) { switch (scene) { case "cruise": float r = L * 0.75f, a = s / r; return new Vector3(r - r * MathF.Cos(a), -20 + 0.06f * L * MathF.Sin(a * 1.3f), r * MathF.Sin(a)); default: return new Vector3(0.07f * L * MathF.Sin(s / L * 3.2f), -20, s); } }
        float speed = scene == "cruise" ? d.CruiseSpeed : scene == "bite" ? d.RushSpeed * 0.7f : d.CruiseSpeed * 0.5f, s0 = t * speed; m.Position = Path(s0); m.Velocity = (Path(s0 + 0.05f) - Path(s0 - 0.05f)) * (speed / 0.1f); var f = Vector3.Normalize(m.Velocity); m.Rotation = Yaw(MathF.Atan2(f.X, f.Z)) * Pitch(-MathF.Asin(f.Y)); m.TargetPlayer = 1; m.Health01 = scene == "cruise" ? 1 : 0.35f;
        if (scene == "die") m.Rotation = m.Rotation * Roll(MathF.PI * (1 - MathF.Exp(-1.3f * MathF.Max(0, t - 3)))); // as the server does
        var prey = w.Players[1]; prey.Pose.Head = Path(6 * speed) + new Vector3(0.2f, 0.1f, d.BiteReach);
        switch (scene) { case "cruise": m.Action = MonsterAction.Circle; m.ActionStart = 0; break; case "bite": if (t < 5) { m.Action = MonsterAction.Rush; m.ActionStart = 3; } else if (t < 5 + d.BiteSeconds) { m.Action = MonsterAction.Bite; m.ActionStart = 5; } else { m.Action = MonsterAction.Thrash; m.ActionStart = 5 + d.BiteSeconds; } break; case "die": if (t < 3) { m.Action = MonsterAction.Cruise; m.ActionStart = 0; } else if (t < 3 + d.DyingSeconds) { m.Action = MonsterAction.Dying; m.ActionStart = 3; } else { m.Action = MonsterAction.Carcass; m.ActionStart = 3 + d.DyingSeconds; } break; }
    }

    static int Main(string[] arg)
    {
        string model = arg[1].Split(':')[0], scene = arg[1].Split(':')[1]; var glb = GlbReader.Read(File.ReadAllBytes(Path.Combine(arg[0], model + ".glb")), model); if (!CreatureAnimators.TryCreate(model, glb.Skeleton, out var anim, out var problem)) { Console.Error.WriteLine(problem); return 1; }
        var w = new WorldState(); var raft = new RaftState { Id = 1, Position = new Vector3(0, 100, 0) }; for (int z = -2; z <= 20; z++) for (int x = -1; x <= 1; x++) raft.Cells[new CellCoord(x, z)] = new RaftCell { Kind = CellKind.PlankDeck, Health01 = 1 }; w.Rafts[1] = raft; var p = new PlayerState { Id = 1 }; w.Players[1] = p; PlayerState a = new PlayerState { Id = 1 }, b = new PlayerState { Id = 1 };
        var def = Array.Find(new List<MonsterDef>(MonsterTable.All).ToArray(), d => d.Model == model); var m = def == null ? null : new MonsterState { Id = 3, Kind = def.Kind }; MonsterState ma = new MonsterState(), mb = new MonsterState();
        var times = Array.ConvertAll(arg[3].Split(','), s => float.Parse(s, CultureInfo.InvariantCulture)); var o = new StringBuilder(); int next = 0; void Put(params float[] v) { foreach (var x in v) o.Append(x.ToString("R", CultureInfo.InvariantCulture)).Append(' '); }
        o.Append(string.Join(' ', glb.Skeleton.Names)).Append('\n');
        for (int tick = 0; next < times.Length; tick++)
        {
            float t = tick / 72f, n0 = MathF.Floor(t * 30) / 30, u = (t - n0) * 30;
            if (m == null)
            {
                Ape(scene, n0, a, w); Ape(scene, n0 + 1 / 30f, b, w); Ape(scene, n0, p, w); ref var q = ref p.Pose; q.Head = Vector3.Lerp(a.Pose.Head, b.Pose.Head, u); q.HandL = Vector3.Lerp(a.Pose.HandL, b.Pose.HandL, u); q.HandR = Vector3.Lerp(a.Pose.HandR, b.Pose.HandR, u); q.HeadRot = Quaternion.Slerp(a.Pose.HeadRot, b.Pose.HeadRot, u); q.HandLRot = Quaternion.Slerp(a.Pose.HandLRot, b.Pose.HandLRot, u); q.HandRRot = Quaternion.Slerp(a.Pose.HandRRot, b.Pose.HandRRot, u);
                ((IApeAnimator)anim).Update(p, w, t, 1 / 72f, scene is "first" or "rest" or "reach" or "point" or "knife" or "spear" or "loose");
            }
            else { Monster(scene, n0, ma, w, def); Monster(scene, n0 + 1 / 30f, mb, w, def); m.Position = Vector3.Lerp(ma.Position, mb.Position, u); m.Rotation = Quaternion.Slerp(ma.Rotation, mb.Rotation, u); m.Velocity = ma.Velocity; m.Action = ma.Action; m.ActionStart = ma.ActionStart; m.Health01 = ma.Health01; m.TargetPlayer = 1; ((IMonsterAnimator)anim).Update(m, w, t, 1 / 72f); }
            if (t + 1e-4f < times[next]) continue; next++;
            var r = anim.RootPosition; var k = anim.RootRotation; Put(r.X, r.Y, r.Z, k.X, k.Y, k.Z, k.W, anim.RootScale); foreach (var bone in anim.Pose) Put(bone.Position.X, bone.Position.Y, bone.Position.Z, bone.Rotation.X, bone.Rotation.Y, bone.Rotation.Z, bone.Rotation.W, bone.Scale); Put(p.Pose.Head.X, p.Pose.Head.Y, p.Pose.Head.Z, p.Pose.HeadRot.X, p.Pose.HeadRot.Y, p.Pose.HeadRot.Z, p.Pose.HeadRot.W);
            for (int h = 0; h < 2; h++) { var held = h == 0 ? p.HeldL : p.HeldR; ApeHands.ItemPose(h == 0, h == 0 ? p.Pose.HandL : p.Pose.HandR, h == 0 ? p.Pose.HandLRot : p.Pose.HandRRot, held.Id, out var ip, out var iq); Put(ip.X, ip.Y, ip.Z, iq.X, iq.Y, iq.Z, iq.W); o.Append(held.IsEmpty ? "-" : ItemTable.Get(held.Id).Model).Append(' '); }
            o.Append('\n');
        }
        File.WriteAllText(arg[2], o.ToString()); return 0;
    }
}
