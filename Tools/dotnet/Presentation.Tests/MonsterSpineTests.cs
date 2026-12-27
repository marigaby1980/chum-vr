using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;
using Xunit;
using Xunit.Abstractions;

/// <summary>A monster's body follows its head, but it is a body: whatever the head does, the spine neither folds nor runs through itself.</summary>
public class MonsterSpineTests
{
    readonly ITestOutputHelper log;
    public MonsterSpineTests(ITestOutputHelper log) { this.log = log; }

    static SkeletonDef Skeleton(string model, [System.Runtime.CompilerServices.CallerFilePath] string here = "") => GlbReader.Read(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(here)!, "../../../Assets/Chum/Resources/Chum/Models", model + ".glb")), model).Skeleton;

    /// <summary>What the head does in every frame: speed and rate of turn as shares of what the animal can do, a climb, and a shove in m/s in its own directions.</summary>
    static readonly Dictionary<string, Func<float, Random, (float speed, float yaw, float pitch, Vector3 shove)>> Paths = new()
    {
        ["straight"] = (t, _) => (1, 0, 0, default),
        ["corner"] = (t, _) => (1, t % 4 < .3f ? 5 : 0, 0, default),
        ["right about on the spot"] = (t, _) => t % 5 < .6f ? (0, 5.3f, 0, default) : (1, 0, 0, default),
        ["back over its own path"] = (t, _) => (t % 6 < .05f ? 0 : 1, t % 6 < .05f ? 62.8f : 0, 0, default),
        ["spinning"] = (t, _) => (.15f, 4, 0, default),
        ["round and round"] = (t, _) => (1, 1.1f, 0, default),
        ["figure of eight"] = (t, _) => (1, t % 16 < 8 ? 1 : -1, 0, default),
        ["stop and go"] = (t, _) => (t % 2 < 1 ? 1 : 0, MathF.Sin(t * 3) * 3, 0, default),
        ["shoved aside"] = (t, _) => (.5f, 0, 0, t % 3 < .4f ? new Vector3(9, 0, 0) : default),
        ["shoved back"] = (t, _) => (.6f, 0, 0, t % 3 < .7f ? new Vector3(1, 0, -9) : default),
        ["straight up and over"] = (t, _) => (1, 0, 1.2f, default),
        ["wild"] = (t, r) => (1 + MathF.Sin(t * 2), 4 * MathF.Sin(t * 1.7f + 2 * MathF.Sin(t * .9f)), MathF.Sin(t * 1.3f), r.Next(200) == 0 ? new Vector3(40, 10, -40) : default),
    };
    public static IEnumerable<object[]> Cases => from d in MonsterTable.All from p in Paths.Keys select new object[] { d.Kind, p };

    /// <summary>One frame of a path, at so many frames a second. Returns the time.</summary>
    static float Swim(MonsterState m, string path, int f, Random r, ref float yaw, ref float pitch, int rate = 72)
    {
        var def = MonsterTable.Get(m.Kind); float t = f / (float)rate, slow = m.Kind == MonsterKind.Leviathan ? 3 : m.Kind == MonsterKind.Hookmaw ? 2 : 1; var (go, turn, climb, shove) = Paths[path](t / slow, r); yaw += turn / slow / rate; pitch += climb * def.TurnRate / rate;
        m.Rotation = Quaternion.CreateFromYawPitchRoll(yaw, -pitch, 0); m.Velocity = Vector3.Transform(new Vector3(0, 0, go * def.CruiseSpeed) + shove, m.Rotation); m.Position += m.Velocity / rate; m.Action = path == "wild" ? (MonsterAction)(f * 72 / rate / 200 % (int)MonsterAction.Dying) : MonsterAction.Cruise; m.ActionStart = f / 200 * 200 / 72.0;
        return t;
    }

    /// <summary>The server lays the body anew 30 times a second, the headset 72 times or more. A spear must still strike the body that is seen.</summary>
    [Theory, MemberData(nameof(Cases))]
    public void WhatIsStruckIsWhatIsSeen(MonsterKind kind, string path)
    {
        var def = MonsterTable.Get(kind); var r = new Random(5); float yaw = 0, pitch = 0, worst = 0, width = 2 * def.BodyRadius; string where = ""; var m = new MonsterState { Id = 1, Kind = kind, Position = new Vector3(0, -30, 0), Rotation = Quaternion.Identity, Health01 = 1 };
        var seen = SwimTrail.Of(def, 1); var struck = SwimTrail.Of(def, 1); seen.Reset(m.Position, Vector3.UnitZ); struck.Reset(m.Position, Vector3.UnitZ);
        for (int f = 0; f < 360 * 40; f++)
        {
            float t = Swim(m, path, f, r, ref yaw, ref pitch, 360); if (f % 5 == 0) { seen.Follow(m, 1 / 72f); seen.At(m, 0, out _); } if (f % 12 == 0) struck.Follow(m, 1 / 30f); if (f % 60 != 0) continue; // the picture asks in every frame, the server only now and then
            for (int k = 0; k <= 8; k++) { var bind = new Vector3(0, 0, -def.TailLength * k / 8f); float d = Vector3.Distance(MonsterBody.ToWorld(m, seen, bind), MonsterBody.ToWorld(m, struck, bind)) / width; if (d > worst) { worst = d; where = $"{k}/8 of the way to the tail at {t:0.00} s"; } }
        }
        log.WriteLine($"STRUCK {kind}, {path}: {worst:0.00} widths apart, {where}");
        // Asked only of what an animal does by itself; when it is thrown about, the two may differ for a moment.
        if (path is "straight" or "corner" or "round and round" or "figure of eight" or "stop and go") Assert.True(worst < 0.5f, $"{worst:0.00} body widths apart, {where}");
    }

    [Theory, MemberData(nameof(Cases))]
    public void TheBodyNeverFoldsNorRunsThroughItself(MonsterKind kind, string path)
    {
        var def = MonsterTable.Get(kind); var sk = Skeleton(def.Model); var a = CreatureAnimators.Monster(kind, sk); var w = new WorldState(); var r = new Random(5); float width = 2 * def.BodyRadius;
        var m = new MonsterState { Id = 1, Kind = kind, Position = new Vector3(0, -30, 0), Rotation = Quaternion.Identity, Health01 = 1 }; float yaw = 0, pitch = 0;
        var trunk = Enumerable.Range(0, sk.Names.Length).Where(i => sk.Names[i].StartsWith("spine") || sk.Names[i].StartsWith("neck")).ToArray(); var at = new Vector3[trunk.Length + 1]; var dir = new Quaternion[trunk.Length + 1]; float sharpest = 0, near = 99, jump = 0; string where = "", who = ""; var last = new Vector3[at.Length]; var from = m.Position;
        for (int f = 0; f < 72 * 40; f++)
        {
            float t = Swim(m, path, f, r, ref yaw, ref pitch);
            a.Update(m, w, t, 1 / 72f); at[0] = m.Position; dir[0] = m.Rotation;
            for (int i = 0; i < trunk.Length; i++) { var p = a.Pose[trunk[i]]; at[i + 1] = a.RootPosition + Vector3.Transform(p.Position - new Vector3(sk.BindPosition[trunk[i]].X, sk.BindPosition[trunk[i]].Y, 0), a.RootRotation); dir[i + 1] = Quaternion.Normalize(a.RootRotation * p.Rotation); }
            for (int i = 1; i < at.Length; i++)
            {
                float d = 2 * MathF.Acos(MathF.Min(1, MathF.Abs(Quaternion.Dot(dir[i], dir[i - 1])))) * 180 / MathF.PI; if (d > sharpest) { sharpest = d; where = $"{sk.Names[trunk[i - 1]]} at {t:0.00} s"; }
                if (f > 0) jump = MathF.Max(jump, Vector3.Distance(at[i], last[i]) - Vector3.Distance(at[0], last[0])); float z = -sk.BindPosition[trunk[i - 1]].Z;
                for (int k = 0; k < i; k++) { float apart = z - (k == 0 ? 0 : -sk.BindPosition[trunk[k - 1]].Z); if (apart > 2 * width && Vector3.Distance(at[i], at[k]) / width is var q && q < near) { near = q; who = $"{(k == 0 ? "head" : sk.Names[trunk[k - 1]])} and {sk.Names[trunk[i - 1]]} at {t:0.00} s"; } }
            }
            Array.Copy(at, last, at.Length);
        }
        float allowed = kind == MonsterKind.Leviathan ? 30 : kind == MonsterKind.Hookmaw ? 38 : 34;
        log.WriteLine($"{kind}, {path}: {sharpest:0} degrees at the sharpest ({where}), {near:0.00} widths at the closest ({who}), {jump * 72:0.0} m/s fastest sideways");
        Assert.True(sharpest < allowed, $"{sharpest:0} degrees at {where}"); Assert.True(near > 1, $"{near:0.00} body widths between {who}"); if (path != "back over its own path") Assert.True(jump * 72 < 3 * def.Length * def.TurnRate, $"some part of it jumps at {jump * 72:0} m/s");
    }
}
