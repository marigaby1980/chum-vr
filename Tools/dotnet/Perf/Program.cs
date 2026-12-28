using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;

// What the game's own code costs per frame, without Unity: eight apes on and around a raft, six ripjaws and a hookmaw in the middle of them, on a Quest's
// settings. Times are medians, so that other work on the machine hardly shows. A Quest 2 is roughly six times slower than a desktop here, and has 13.9 ms.
//   dotnet run --project Tools/dotnet/Perf -c Release -- [--seconds 40] [--desktop] [--sky-in-line]
double seconds = args.Contains("--seconds") ? double.Parse(args[Array.IndexOf(args, "--seconds") + 1]) : 40; bool desktop = args.Contains("--desktop");
string models = "Assets/Chum/Resources/Chum/Models"; for (var d = new DirectoryInfo(Environment.CurrentDirectory); d != null; d = d.Parent) if (Directory.Exists(Path.Combine(d.FullName, models))) { models = Path.Combine(d.FullName, models); break; }
var skeletons = new Dictionary<string, SkeletonDef>(); SkeletonDef Bones(string m) => skeletons.TryGetValue(m, out var s) ? s : skeletons[m] = GlbReader.Read(File.ReadAllBytes(Path.Combine(models, m + ".glb")), m).Skeleton;

var g = new Game(true, seed: 3); var sea = Game.Sea(9); for (int i = 0; i < 8; i++) g.Join("Ape" + i); g.Run(1); var first = g.Apes[0]; first.Teleport(sea + new Vector3(0, 0.3f, 0), true); first.Give(ItemId.BuildersHammer); first.Hold(ItemId.BuildersHammer); int raft = 0;
for (int x = 0; x < 5; x++) for (int z = 0; z < 5; z++)
{
    first.Give(ItemId.Wood, 12); first.Give(ItemId.Rope, 6); var c = new CellCoord(x, z); if (raft != 0) { var by = new CellCoord(Math.Max(0, x - 1), x > 0 ? z : Math.Max(0, z - 1)).LocalCentre + new Vector3(0, 0.62f, 0); first.Raft = raft; first.Local = by; first.Teleport(g.State.Rafts[raft].ToWorld(by)); first.Raft = raft; first.Local = by; g.Run(0.1); }
    first.Do(raft == 0 ? ClientCommand.PlaceCell(0, default, sea + new Vector3(1.3f, 0, 0), 0) : ClientCommand.PlaceCell(raft, c, default, 0)); g.Run(0.3); if (raft == 0 && g.State.Rafts.Count > 0) raft = g.State.Rafts.Keys.First();
}
void Aboard(int i) { var a = g.Apes[i]; if (!a.Alive || !g.State.Rafts.TryGetValue(raft, out var r)) return; var at = new CellCoord(i % 5, i / 5 * 2).LocalCentre + new Vector3(0, i < 6 ? 0.62f : 0.2f, i < 6 ? 0 : 8); a.Teleport(r.ToWorld(at), i >= 6); if (i < 6) { a.Raft = raft; a.Local = at; } }
void Hunters() { int have = g.State.Monsters.Values.Count(m => m.Action != MonsterAction.Carcass && Vector3.Distance(m.Position, first.Head) < 40); for (int i = have; i < 7; i++) first.Do(ClientCommand.DebugSpawn(i == 0 ? MonsterKind.Hookmaw : MonsterKind.Ripjaw, first.Head + new Vector3(MathF.Sin(i) * 12, -3, MathF.Cos(i) * 12))); }

var parts = new SortedDictionary<string, List<double>>(); var clock = new Stopwatch(); double frameSum = 0; void Time(string part, Action work) { clock.Restart(); work(); double ms = clock.Elapsed.TotalMilliseconds; if (!parts.TryGetValue(part, out var l)) parts[part] = l = new List<double>(); l.Add(ms); frameSum += ms; }
var fx = new FxSim(desktop); var foam = new SeaFoam(); var look = new WorldLook(desktop) { Aside = !args.Contains("--sky-in-line") }; var quads = new Quads(desktop ? 4000 : 1600); var apes = new Dictionary<byte, IApeAnimator>(); var beasts = new Dictionary<int, IMonsterAnimator>(); var ground = new GoreWorld(g.State); GoreSim gore = null;
IMonsterAnimator Beast(MonsterState m) => beasts.TryGetValue(m.Id, out var a) ? a : beasts[m.Id] = CreatureAnimators.Monster(m.Kind, Bones(MonsterTable.Get(m.Kind).Model)); Vector3 On(MonsterState m, Vector3 q) => Skinning.Carry(Beast(m), q);
gore = new GoreSim(desktop ? GoreSettings.Overkill : GoreSettings.Quest, ground) { PlaceOnBody = On, PlaceOnHead = (m, q) => Skinning.CarryOnHead(Beast(m), q) }; var news = new List<GameEvent>(); g.On += news.Add; int deaths = 0, bites = 0, mostApes = 0, mostBeasts = 0; double tick = 0; long garbage = 0; int frames = (int)(seconds * 72); var totals = new List<double>();
for (int f = 0; f < frames; f++)
{
    if (f % 144 == 0) { for (int i = 0; i < 8; i++) if (f == 0 || Vector3.Distance(g.Apes[i].Head, sea) > 60) Aboard(i); Hunters(); }
    frameSum = 0; double now = f / 72.0; tick += 1 / 72.0; long before = GC.GetAllocatedBytesForCurrentThread();
    if (tick >= Game.Dt) { tick -= Game.Dt; Time("host: rules and monsters (30 a second)", g.Tick); }
    long rules = GC.GetAllocatedBytesForCurrentThread() - before; var eye = first.Head; var w = g.State; double t = w.Time; const float dt = 1 / 72f;
    Time("monsters: bodies", () => { foreach (var m in w.Monsters.Values) if (Vector3.DistanceSquared(m.Position, eye) < 90 * 90) Beast(m).Update(m, w, t, dt); });
    Time("apes: bodies", () => { foreach (var p in w.Players.Values) { if (!apes.TryGetValue(p.Id, out var a)) apes[p.Id] = a = CreatureAnimators.Ape(Bones("ape")); a.Update(p, w, t, dt, p.Id == first.Id); } });
    Time("gore: pieces, drops, guts", () => { ground.State = w; ground.Time = t; gore.Eye = eye; foreach (var e in news) gore.Handle(e, w); gore.Update(w, t, dt); });
    Time("gore: ribbons in the water", () => { quads.Clear(); gore.Ink.Build(quads); });
    Time("spray, smoke, fire", () => { fx.Shed(w, t, dt, On); fx.Step(dt, t, w.Storm01, w.WindHeading, w.WindSpeed); quads.Clear(); fx.Build(quads, eye); });
    Time("foam on the sea", () => foam.Build(w, fx, eye, (m, q) => m.Position + Vector3.Transform(q * m.Scale, m.Rotation))); Time("light, sky, sea", () => look.Update(w, t, eye, gore.Clouds, gore.CloudCount));
    foreach (var e in news) { if (e.Type == EventType.PlayerDied) deaths++; if (e.Type == EventType.PlayerBitten) bites++; } news.Clear(); totals.Add(frameSum); if (f > 720) garbage += GC.GetAllocatedBytesForCurrentThread() - before - rules;
    mostApes = Math.Max(mostApes, w.Players.Values.Count(p => Vector3.Distance(p.Pose.Head, eye) < 40)); mostBeasts = Math.Max(mostBeasts, w.Monsters.Values.Count(m => Vector3.Distance(m.Position, eye) < 40));
}
double At(List<double> l, double q) { var s = l.Skip(l.Count / 8).OrderBy(x => x).ToList(); return s[(int)Math.Min(s.Count - 1, q * s.Count)]; }
Console.WriteLine($"{seconds:0} s, raft of {g.State.Rafts[raft].Cells.Count} squares, up to {mostApes} apes and {mostBeasts} monsters within 40 m, {bites} bites, {deaths} deaths; garbage per frame {garbage / Math.Max(1, frames - 720)} bytes");
foreach (var kv in parts.OrderByDescending(k => At(k.Value, 0.5))) Console.WriteLine($"{kv.Key,-42} median {At(kv.Value, 0.5):0.000} ms   one in ten over {At(kv.Value, 0.9):0.000}   one in a hundred over {At(kv.Value, 0.99):0.000}   worst {At(kv.Value, 1):0.0}");
Console.WriteLine($"{"all of it",-42} median {At(totals, 0.5):0.000} ms   one in ten over {At(totals, 0.9):0.000}   one in a hundred over {At(totals, 0.99):0.000}   worst {At(totals, 1):0.0}");
