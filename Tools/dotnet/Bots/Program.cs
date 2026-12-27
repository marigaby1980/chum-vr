using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Chum.Core;
using Chum.Net;

const string help = @"Eight clients over real UDP with loss, delay and jitter, playing at random; then: do they all hold the same world as the server?

  dotnet run --project Tools/dotnet/Bots -c Release -- [--seconds 60] [--bots 8] [--loss 5] [--delay 40] [--jitter 40] [--server ChumServer.dll] [--refusals]

Loss in percent each way, delay and jitter in milliseconds each way. With --server they play against that program instead of a
server in here; it is then told to stop, and the world it saved is what they are held against (live animals are not saved).";
string Option(string name, string otherwise) { int i = Array.IndexOf(args, "--" + name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : otherwise; }
double Number(string name, double otherwise) => double.Parse(Option(name, otherwise.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
if (args.Contains("--help")) { Console.WriteLine(help); return 0; }
double seconds = Number("seconds", 60); int count = (int)Number("bots", 8); string outside = Option("server", null), save = Path.Combine(Path.GetTempPath(), $"bots-{Environment.ProcessId}.chum");

object gate = new object(); var truth = new Truth(150); var ticks = new Stat(); var garbage = new Stat(); bool stop = false; int port; GameServer server = null; Process program = null; Thread thread = null; var troubles = new List<string>();
if (outside == null)
{
    var udp = new LiteNetServer(28950); port = udp.Port; server = new GameServer(new ServerWorld(new WorldConfig { AllowDebug = true, StartHour = 18 }), new HostOptions { Log = s => { if (s.Contains("rror") || s.Contains("xception") || s.Contains("stumbled")) lock (troubles) troubles.Add(s); } }); server.AddTransport(udp);
    thread = new Thread(() =>
    {
        var w = Stopwatch.StartNew(); double due = 0;
        while (!stop)
        {
            lock (gate)
            {
                double now = w.Elapsed.TotalSeconds; server.Poll(now);
                if (now >= due) { long before = GC.GetAllocatedBytesForCurrentThread(); server.Tick(1f / Tuning.ServerTickRate); if (server.PlayerCount == count) { ticks.Add((w.Elapsed.TotalSeconds - now) * 1000); garbage.Add(GC.GetAllocatedBytesForCurrentThread() - before); } truth.Record(server.World.State); due = Math.Max(due + 1.0 / Tuning.ServerTickRate, now - .2); }
            }
            Thread.Sleep(1);
        }
    }) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; thread.Start();
}
else
{
    port = 28960; program = Process.Start(new ProcessStartInfo("dotnet", $"\"{outside}\" --port {port} --save \"{save}\" --cheats --status 10") { RedirectStandardOutput = true, RedirectStandardError = true });
    program.OutputDataReceived += (_, e) => { if (e.Data != null) Console.WriteLine("  server: " + e.Data); }; program.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (troubles) troubles.Add(e.Data); }; program.BeginOutputReadLine(); program.BeginErrorReadLine(); Thread.Sleep(1500);
}

var line = new BadLine(port, Number("loss", 5) / 100, Number("delay", 40) / 1000, Number("jitter", 40) / 1000); var bots = new List<Bot>(); var frames = new Stat();
var watch = Stopwatch.StartNew(); double last = 0;
void Run(double length, Func<bool> done = null)
{
    double end = watch.Elapsed.TotalSeconds + length;
    while (watch.Elapsed.TotalSeconds < end && done?.Invoke() != true)
    {
        double now = watch.Elapsed.TotalSeconds; float dt = (float)(now - last); last = now;
        foreach (var b in bots) b.Update(dt);
        double spent = watch.Elapsed.TotalSeconds - now; frames.Add(spent * 1000 / Math.Max(1, bots.Count)); Thread.Sleep(Math.Max(1, (int)(13.8 - spent * 1000)));
    }
}
for (int i = 0; i < count; i++) { bots.Add(new Bot(i, line.Port)); Run(.3); }      // they come one after another, the last into a running game
Run(15, () => bots.All(b => b.Session.Status == SessionStatus.InGame));
Console.WriteLine($"{bots.Count(b => b.Session.Status == SessionStatus.InGame)} of {count} in the game after {watch.Elapsed.TotalSeconds:0.0} s");
long down = line.Down, up = line.Up, packets = line.DownPackets; double from = watch.Elapsed.TotalSeconds; Run(seconds); double took = watch.Elapsed.TotalSeconds - from;
Console.WriteLine($"{count} bots, {took:0} s, {Number("loss", 5)} % loss, {Number("delay", 40)} + 0..{Number("jitter", 40) * 2} ms each way; ping seen {bots.Average(b => b.Session.PingMs):0} ms");
Console.WriteLine($"per player: {(line.Down - down) / took / count / 1024:0.0} kB/s down in {(line.DownPackets - packets) / took / count:0} datagrams/s, {(line.Up - up) / took / count / 1024:0.0} kB/s up (two of them talk all the time)");
if (ticks.Count > 0) lock (gate) Console.WriteLine($"tick: {ticks.Mean:0.00} ms mean, {ticks.At(.99):0.00} ms 99 %, {ticks.Max:0.0} ms worst of {1000 / Tuning.ServerTickRate}; {garbage.Mean / 1024:0.0} kB garbage each. Client frame: {frames.Mean:0.00} ms mean, {frames.At(.99):0.00} ms 99 %");
Console.WriteLine($"{bots.Sum(b => b.Sent)} commands, {bots.Sum(b => b.Refused)} refused; {bots.Sum(b => b.Deaths)} deaths, {bots.Sum(b => b.Events)} events, {bots.Sum(b => b.VoiceHeard)} voice frames heard");
if (args.Contains("--refusals")) Console.WriteLine("refused: " + string.Join(", ", bots.SelectMany(b => b.Refusals).GroupBy(x => x.Key).OrderByDescending(g => g.Sum(x => x.Value)).Take(24).Select(g => g.Key + " " + g.Sum(x => x.Value))));

foreach (var b in bots) b.Still = true;
Run(outside == null ? 1 : 3); int same = 0; var left = bots.ToList(); var report = new List<string>(); double since = watch.Elapsed.TotalSeconds;
WorldState saved = null; Dictionary<string, Inventory> bags = null;
if (outside == null)
{
    // The world goes on meanwhile, so each is held against the server until a moment without news on the way comes along.
    Run(12, () =>
    {
        lock (gate) left.RemoveAll(b =>
        {
            var d = Compare(server.World.State, b, truth); if (d.Count > 0) return false; same++; return true;
        });
        return left.Count == 0;
    });
    lock (gate) foreach (var b in left) { var d = Compare(server.World.State, b, truth); report.Add($"Bot{bots.IndexOf(b)}: {d.Count} differences: " + string.Join("; ", d.Take(6))); }
    var w = server.World.State; Console.WriteLine($"world: {w.Rafts.Count} rafts of {w.Rafts.Values.Sum(x => x.Cells.Count)} cells, {w.Items.Count} items, {w.Structures.Count} structures, {w.Monsters.Count} monsters, {w.Nodes.Count(n => n.Health01 < 1)} nodes worked");
}
else
{
    Process.Start("kill", $"-TERM {program.Id}").WaitForExit(); Run(1.5); if (!program.WaitForExit(9000)) { troubles.Add("The server did not stop."); program.Kill(); } else if (program.ExitCode != 0) troubles.Add($"The server ended with code {program.ExitCode}.");
    using (var f = File.OpenRead(save)) { var w = ServerWorld.Load(f, new WorldConfig { AllowDebug = true }); saved = w.State; bags = bots.ToDictionary(b => "Bot" + bots.IndexOf(b), b => w.InventoryOf(w.AddPlayer("Bot" + bots.IndexOf(b), 0))); }
    Console.WriteLine($"saved world: {new FileInfo(save).Length / 1024} kB, {saved.Rafts.Count} rafts, {saved.Items.Count} items, {saved.Structures.Count} structures"); saved.Players.Clear(); saved.Monsters.Clear();
    foreach (var b in bots) { b.Session.World.Players.Clear(); b.Session.World.Monsters.Clear(); foreach (var x in saved.Rafts.Values) if (b.Session.World.Rafts.TryGetValue(x.Id, out var y)) y.Version = x.Version;    // counts changes since the start, so a loaded world begins again
        var d = SameWorld.Differences(saved, b.Session.World, 0, 1.5f); d.AddRange(SameWorld.Differences(bags["Bot" + bots.IndexOf(b)], b.Session.Inventory)); if (d.Count == 0) same++; else report.Add($"Bot{bots.IndexOf(b)}: {d.Count} differences: " + string.Join("; ", d.Take(6))); }
    File.Delete(save); File.Delete(save + ".old");
}
List<string> Compare(WorldState state, Bot b, Truth past) { var d = SameWorld.Differences(state, b.Session.World, b.Session.LocalPlayerId, .75f, past, b.Session.RenderTime); d.AddRange(SameWorld.Differences(server.World.InventoryOf(b.Session.LocalPlayerId), b.Session.Inventory)); return d; }
Console.WriteLine($"{same} of {count} hold the same world as the server" + (outside == null ? $", the last after {watch.Elapsed.TotalSeconds - since:0.0} s" : "")); foreach (string s in report) Console.WriteLine("  " + (s.Length > 700 ? s.Substring(0, 700) : s));
foreach (var b in bots) if (b.Trouble != null) troubles.Add(b.Trouble); foreach (string t in troubles.Distinct().Take(6)) Console.WriteLine("  trouble: " + (t.Length > 500 ? t.Substring(0, 500) : t));
stop = true; thread?.Join(); foreach (var b in bots) b.Dispose(); server?.Dispose(); line.Dispose();
return same == count && troubles.Count == 0 ? 0 : 1;
