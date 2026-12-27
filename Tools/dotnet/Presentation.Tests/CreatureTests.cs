using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;
using Xunit;
using Xunit.Abstractions;

/// <summary>The animators, run on the real models with the kind of data the network delivers, and with worse.</summary>
public class CreatureTests
{
    readonly ITestOutputHelper log;
    public CreatureTests(ITestOutputHelper log) { this.log = log; }

    static string Models([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "../../../Assets/Chum/Resources/Chum/Models");
    static SkeletonDef Skeleton(string model) { var f = Path.Combine(Models(), model + ".glb"); return File.Exists(f) ? GlbReader.Read(File.ReadAllBytes(f), model).Skeleton : null; }

    static Vector3 V(Random r, float s) => new Vector3((float)r.NextDouble() - .5f, (float)r.NextDouble() - .5f, (float)r.NextDouble() - .5f) * 2 * s;
    static Quaternion Q(Random r) => Quaternion.Normalize(new Quaternion(V(r, 1), (float)r.NextDouble() + .01f));
    static Vector3 World(ICreatureAnimator a, int bone, Vector3 bindPoint) { var p = a.Pose[bone]; return a.RootPosition + Vector3.Transform((p.Position + Vector3.Transform((bindPoint - a.Skeleton.BindPosition[bone]) * p.Scale, p.Rotation)) * a.RootScale, a.RootRotation); }
    static float Angle(Quaternion a, Quaternion b) => 2 * MathF.Acos(MathF.Min(1, MathF.Abs(Quaternion.Dot(a, b)))) * 180 / MathF.PI;
    static void Sane(ICreatureAnimator a, string when)
    {
        float s = a.RootPosition.X + a.RootPosition.Y + a.RootPosition.Z + a.RootRotation.W + a.RootScale; Assert.True(float.IsFinite(s), "root " + when);
        for (int i = 0; i < a.Pose.Length; i++) { var p = a.Pose[i]; Assert.True(float.IsFinite(p.Position.X + p.Position.Y + p.Position.Z + p.Scale) && MathF.Abs(p.Rotation.Length() - 1) < 1e-3f && p.Position.Length() < 200, a.Skeleton.Names[i] + " " + when + ": " + p.Position + p.Rotation); }
        var l = a.Look; Assert.True(float.IsFinite(l.EyeGlow + l.GlandGlow + l.Wetness + l.BloodCoat + l.Flush + l.Strip), "look " + when);
    }

    /// <summary>The palm of the model, from its bones alone: 9 cm from the wrist along the hand.</summary>
    static (Vector3 at, Quaternion rot) Palm(ICreatureAnimator a, bool left)
    {
        var s = a.Skeleton; string x = left ? "_l" : "_r"; int h = s.Find("hand" + x), k = s.Find("finger2a" + x); Vector3 wrist = s.BindPosition[h], f = Vector3.Normalize(new Vector3(left ? -.97f : .97f, -.24f, .04f)), b = Vector3.Normalize(Vector3.UnitY - f * f.Y);
        Assert.True(Vector3.Distance(s.BindPosition[k], wrist + f * .105f + b * .004f) < 2e-3f, "the model's hand moved: " + (s.BindPosition[k] - wrist)); var m = Matrix4x4.Identity; var r = Vector3.Cross(b, f); m.M11 = r.X; m.M12 = r.Y; m.M13 = r.Z; m.M21 = b.X; m.M22 = b.Y; m.M23 = b.Z; m.M31 = f.X; m.M32 = f.Y; m.M33 = f.Z;
        return (World(a, h, wrist + f * ApeHands.PalmFromWrist), Quaternion.Normalize(a.RootRotation * a.Pose[h].Rotation * Quaternion.CreateFromRotationMatrix(m)));
    }

    static PlayerState Player(Random r, float reach)
    {
        var p = new PlayerState { Id = (byte)r.Next(1, 9) }; ref var q = ref p.Pose; q.Head = new Vector3(0, 60, 0) + V(r, 3); q.HeadRot = Quaternion.CreateFromYawPitchRoll((float)r.NextDouble() * 6, ((float)r.NextDouble() - .5f) * 2.4f, ((float)r.NextDouble() - .5f)); q.HandL = q.Head + V(r, reach); q.HandR = q.Head + V(r, reach); q.HandLRot = Q(r); q.HandRRot = Q(r); q.Velocity = V(r, 3); q.GripL = (byte)r.Next(256); q.TriggerR = (byte)r.Next(256); p.Loudness = (float)r.NextDouble(); return p;
    }

    [Fact]
    public void HandsAndEyesLandExactlyWhereTheyAreTracked()
    {
        var a = CreatureAnimators.Ape(Skeleton("ape")); Assert.IsType<ApeAnimator>(a); var r = new Random(1); var w = new WorldState(); var s = a.Skeleton; int eye = s.Find("head"); var mid = (s.BindPosition[s.Find("eye_l")] + s.BindPosition[s.Find("eye_r")]) / 2; float worst = 0, worstTurn = 0;
        for (int i = 0; i < 3000; i++)
        {
            var p = Player(r, i % 3 == 0 ? 1.4f : .6f); a.Update(p, w, i / 72.0, 1 / 72f, i % 2 == 0); // also far beyond the length of the arm
            foreach (bool left in new[] { true, false }) { var (at, rot) = Palm(a, left); worst = MathF.Max(worst, Vector3.Distance(at, left ? p.Pose.HandL : p.Pose.HandR)); worstTurn = MathF.Max(worstTurn, Angle(rot, left ? p.Pose.HandLRot : p.Pose.HandRRot)); }
            worst = MathF.Max(worst, Vector3.Distance(World(a, eye, mid), p.Pose.Head));
        }
        log.WriteLine($"worst miss {worst * 1000:0.000} mm, {worstTurn:0.000} degrees"); Assert.True(worst < 5e-4f, $"{worst} m"); Assert.True(worstTurn < .2f, $"{worstTurn} degrees");
    }

    [Fact]
    public void ArmsKeepTheirLengthUntilTheyMustStretch()
    {
        var a = CreatureAnimators.Ape(Skeleton("ape")); var w = new WorldState(); var s = a.Skeleton; int u = s.Find("upperarm_l"), f = s.Find("forearm_l"), h = s.Find("hand_l"); float L1 = Vector3.Distance(s.BindPosition[u], s.BindPosition[f]), L2 = Vector3.Distance(s.BindPosition[f], s.BindPosition[h]);
        Assert.InRange(L1 + L2 + ApeHands.PalmFromWrist, ApeAnimator.Reach - .005f, ApeAnimator.Reach + .005f); var p = new PlayerState { Id = 1 };
        for (int i = 0; i <= 40; i++)
        {
            float x = .2f + i * .03f; p.Pose = new PlayerPose { Head = new Vector3(0, 60, 0), HeadRot = Quaternion.Identity, HandLRot = Quaternion.Identity, HandRRot = Quaternion.Identity, HandL = new Vector3(-.14f - x * .7f, 59.8f, x * .7f), HandR = new Vector3(.3f, 59.6f, .3f) }; for (int k = 0; k < 30; k++) a.Update(p, w, i + k / 72.0, 1 / 72f, false);
            // the forearm turns about the outer side of the elbow, so its bone starts up to 6 cm from where the upper arm ends
            Vector3 elbow = World(a, u, s.BindPosition[f]), start = World(a, f, s.BindPosition[f]), wrist = World(a, h, s.BindPosition[h]); float gap = Vector3.Distance(elbow, start); Assert.True(gap < .0605f || x > .72f, $"the elbow comes apart at {x}: {gap}"); Assert.True(MathF.Abs(Vector3.Distance(start, wrist) - L2) < .001f || x > .72f, $"stretched at {x}"); Assert.True(Vector3.Distance(World(a, u, s.BindPosition[u]), wrist) < L1 + L2 + .001f || x > .72f, $"too long at {x}");
        }
    }

    [Fact]
    public void ALostArmPointsAtTheHandAndTheRestIsGone()
    {
        var a = CreatureAnimators.Ape(Skeleton("ape")); var w = new WorldState(); var r = new Random(4); var s = a.Skeleton;
        for (int i = 0; i < 200; i++)
        {
            var p = Player(r, .8f); p.LostLimbs = LimbFlags.ArmLeft | LimbFlags.LegRight; a.Update(p, w, i / 72.0, 1 / 72f, false); foreach (var b in new[] { "forearm_l", "hand_l", "finger3b_l", "thumb2_l", "shin_r", "foot_r" }) Assert.Equal(0, a.Pose[s.Find(b)].Scale); foreach (var b in new[] { "upperarm_l", "hand_r", "thigh_r", "foot_l", "head" }) Assert.Equal(1, a.Pose[s.Find(b)].Scale);
            Vector3 u = World(a, s.Find("upperarm_l"), s.BindPosition[s.Find("upperarm_l")]), e = World(a, s.Find("upperarm_l"), s.BindPosition[s.Find("forearm_l")]); var d = p.Pose.HandL - u; if (d.Length() > .1f) Assert.True(Vector3.Dot(Vector3.Normalize(d), Vector3.Normalize(e - u)) > .999f);
        }
        var q = Player(r, .5f); q.Life = LifeState.Dead; a.Update(q, w, 9, 1 / 72f, false); Assert.Equal(0, a.RootScale);
    }

    [Fact]
    public void NothingBreaksTheApe()
    {
        var a = CreatureAnimators.Ape(Skeleton("ape")); var r = new Random(7); var w = new WorldState(); w.Monsters[5] = new MonsterState { Id = 5, Kind = MonsterKind.Hookmaw, Rotation = Quaternion.Identity }; w.Rafts[1] = new RaftState { Id = 1, Position = new Vector3(0, 59.5f, 0) }; w.Rafts[1].Cells[new CellCoord(0, 0)] = new RaftCell { Kind = CellKind.LogFloat, Health01 = 1 };
        for (int i = 0; i < 20000; i++)
        {
            var p = Player(r, 1.2f); p.LostLimbs = (LimbFlags)r.Next(64); p.Life = (LifeState)r.Next(3); p.LifeChangedAt = i / 72.0 - r.NextDouble() * 6; p.GrabbedBy = r.Next(4) == 0 ? 5 : 0; p.Hunt = (HuntPhase)r.Next(6); p.Health = r.Next(100); p.Pose.Flags = (PoseFlags)r.Next(256); w.Monsters[5].Position = p.Pose.Head + V(r, 5);
            switch (r.Next(12)) { case 0: p.Pose.HandLRot = default; break; case 1: p.Pose.HeadRot = default; break; case 2: p.Pose.HandR = p.Pose.Head; break; case 3: p.Pose.HandL = new Vector3(float.NaN); break; case 4: p.Pose.Velocity = V(r, 1e9f); break; case 5: p.Pose.Head += V(r, 50); break; case 6: p.Pose.Velocity = new Vector3(float.NaN); break; case 7: p.Pose.HeadRot = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2 * (r.Next(3) - 1)); break; }
            a.Update(p, w, i / 72.0, r.Next(20) == 0 ? (float)r.NextDouble() * 3 : 1 / 72f, r.Next(2) == 0); Sane(a, "at " + i);
        }
    }

    public static IEnumerable<object[]> Monsters => MonsterTable.All.Where(d => Skeleton(d.Model) != null).Select(d => new object[] { d.Kind });

    [Theory, MemberData(nameof(Monsters))]
    public void NothingBreaksAMonster(MonsterKind kind)
    {
        var a = CreatureAnimators.Monster(kind, Skeleton(MonsterTable.Get(kind).Model)); Assert.IsType<MonsterAnimator>(a); var r = new Random(9); var w = new WorldState(); w.Players[1] = Player(r, .5f); var m = new MonsterState { Id = 2, Kind = kind, TargetPlayer = 1, Rotation = Quaternion.Identity };
        for (int i = 0; i < 20000; i++)
        {
            if (r.Next(40) == 0) { m.Action = (MonsterAction)r.Next(15); m.ActionStart = i / 72.0; m.LostParts = (ushort)r.Next(1024); m.ButcherStage = (byte)r.Next(5); m.Health01 = (float)r.NextDouble(); m.Rotation = Q(r); m.Scale = .7f + (float)r.NextDouble() * .7f; m.Velocity = V(r, 12); }
            m.Position += m.Velocity / 72; if (r.Next(900) == 0) m.Position = V(r, 300); if (r.Next(500) == 0) m.Velocity = new Vector3(float.NaN); else if (float.IsNaN(m.Velocity.X)) m.Velocity = V(r, 3); if (float.IsNaN(m.Position.X)) m.Position = V(r, 10);
            a.Update(m, w, i / 72.0, r.Next(30) == 0 ? (float)r.NextDouble() * 2 : 1 / 72f); Sane(a, "at " + i + " " + m.Action); for (int p = 0; p < 10; p++) { var q = a.PartPosition((MonsterPart)p); Assert.True(float.IsFinite(q.X + q.Y + q.Z)); }
        }
    }

    [Theory, MemberData(nameof(Monsters))]
    public void TheBodyFollowsThePathAndTheJawsMeetWhenTheDamageLands(MonsterKind kind)
    {
        var def = MonsterTable.Get(kind); var a = (MonsterAnimator)CreatureAnimators.Monster(kind, Skeleton(def.Model)); var w = new WorldState(); var m = new MonsterState { Id = 1, Kind = kind, Rotation = Quaternion.Identity }; float R = def.Length * .6f, v = def.CruiseSpeed; var path = new List<Vector3>(); double now = 0;
        void Step(MonsterAction act, double start) { now += 1 / 72.0; float s = (float)now * v / R; m.Position = new Vector3(R * MathF.Cos(s), -10, R * MathF.Sin(s)); m.Velocity = new Vector3(-MathF.Sin(s), 0, MathF.Cos(s)) * v; m.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(m.Velocity.X, m.Velocity.Z)); m.Action = act; m.ActionStart = start; path.Add(m.Position); a.Update(m, w, now, 1 / 72f); }
        while (now < def.Length / v * 1.6) Step(MonsterAction.Cruise, 0); var sk = a.Skeleton; float worst = 0; for (int i = 0; i < sk.Names.Length; i++) if (sk.Names[i].StartsWith("spine")) { var p = World(a, i, sk.BindPosition[i]); worst = MathF.Max(worst, path.Min(q => Vector3.Distance(p, q))); }
        log.WriteLine($"{kind}: trunk strays {worst:0.00} m from the path swum"); Assert.True(worst < def.Length * .085f + def.BodyRadius * .3f, $"{worst}");
        string jaw = kind == MonsterKind.Leviathan ? "jaw_bottom" : "jaw"; int j = sk.Find(jaw), h = sk.Find("head"); float Open() => Angle(a.Pose[j].Rotation, a.Pose[h].Rotation); double t0 = now; float widest = 0, atHit = 99; for (int i = 0; i < 90 && now - t0 < def.BiteSeconds; i++) { Step(MonsterAction.Bite, t0); widest = MathF.Max(widest, Open()); if (now - t0 >= def.BiteHitTime && atHit > 98) atHit = Open(); }
        log.WriteLine($"{kind}: gapes {widest:0} degrees, {atHit:0.0} left when the damage lands"); Assert.True(widest > 40); Assert.True(atHit < 4);
    }

    [Fact]
    public void NoGarbageIsMadeOnceRunning()
    {
        var r = new Random(3); var w = new WorldState(); w.Players[1] = Player(r, .5f); w.Monsters[1] = new MonsterState { Id = 1, Kind = MonsterKind.Ripjaw, Rotation = Quaternion.Identity, TargetPlayer = 1, Health01 = .2f }; w.Rafts[1] = new RaftState { Id = 1 }; w.Rafts[1].Cells[new CellCoord(0, 0)] = new RaftCell { Kind = CellKind.LogFloat };
        var ape = CreatureAnimators.Ape(Skeleton("ape")); var all = MonsterTable.All.Where(d => Skeleton(d.Model) != null).Select(d => CreatureAnimators.Monster(d.Kind, Skeleton(d.Model))).ToArray(); var m = w.Monsters[1]; void Run(int n) { for (int i = 0; i < n; i++) { ape.Update(w.Players[1], w, i / 72.0, 1 / 72f, false); foreach (var a in all) a.Update(m, w, i / 72.0, 1 / 72f); } }
        Run(300); long before = GC.GetAllocatedBytesForCurrentThread(); Run(1000); long made = GC.GetAllocatedBytesForCurrentThread() - before; Assert.True(made < 200, made + " bytes");
    }

    [Fact]
    public void AMissingModelGivesASentenceNotACrash()
    {
        Assert.False(CreatureAnimators.TryCreate("leviathan", null, out _, out var why)); Assert.Contains("leviathan.glb", why); Assert.False(CreatureAnimators.TryCreate("teapot", null, out _, out why)); Assert.Contains("teapot", why); Assert.False(CreatureAnimators.TryCreate("ripjaw", new SkeletonDef { Names = new[] { "root" }, Parents = new[] { -1 }, BindPosition = new Vector3[1], BindRotation = new[] { Quaternion.Identity } }, out _, out why)); Assert.Contains("jaw", why);
        var a = CreatureAnimators.Monster(MonsterKind.Leviathan, null); a.Update(new MonsterState { Kind = MonsterKind.Leviathan, Position = Vector3.One, Rotation = Quaternion.Identity }, new WorldState(), 0, .01f); Assert.Equal(Vector3.One, a.RootPosition);
    }

    [Fact]
    public void AHeldThingLeavesTheFistOnTheThumbSide()
    {
        foreach (bool left in new[] { true, false }) { var rot = Quaternion.CreateFromYawPitchRoll(.4f, .8f, -.3f); var hand = new Vector3(1, 2, 3); ApeHands.ItemPose(left, hand, rot, out var at, out var item); Assert.True(Vector3.Distance(Vector3.Transform(Vector3.UnitY, item), Vector3.Transform(left ? Vector3.UnitX : -Vector3.UnitX, rot)) < 1e-5f); Assert.True(Vector3.Distance(Vector3.Transform(Vector3.UnitZ, item), Vector3.Transform(Vector3.UnitZ, rot)) < 1e-5f); Assert.True(Vector3.Distance(at, hand - Vector3.Transform(Vector3.UnitY, rot) * .035f) < 1e-5f); }
    }
}
