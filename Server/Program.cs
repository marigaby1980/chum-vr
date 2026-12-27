using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Chum.Core;
using Chum.Net;

const string help = @"CHUM server: one island for up to 8 apes, without a headset of its own.

  dotnet run --project Server -c Release -- [options]

  --port N       UDP port, 27850 unless given. Friends outside your network need it opened in your router.
  --save FILE    the world: read at the start, written every two minutes, when somebody leaves, and at the end.
                 island.chum in the current folder unless given; --save none forgets everything.
  --name TEXT    what the game is called in the list of games on your network
  --players N    most players at once, 1 to 8
  --seed N       chance for a new world (the island itself is always the same)
  --status N     seconds between status lines while somebody plays, 60 unless given, 0 for none
  --cheats       allow the debug commands
  --help         this text

Stop it with Ctrl-C or kill; it saves first.";

var config = new WorldConfig(); var options = new HostOptions { SavePath = "island.chum" }; int port = Tuning.DefaultPort, status = 60;
void Say(string line) => Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {line}");
options.Log = Say;
try
{
    for (int i = 0; i < args.Length; i++)
    {
        string Text() => ++i < args.Length ? args[i] : throw new FormatException($"{args[i - 1]} needs a value.");
        int Number(int from, int to) { string name = args[i], t = Text(); return int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= from && n <= to ? n : throw new FormatException($"{name} has to be a number from {from} to {to}, not {t}."); }
        switch (args[i])
        {
            case "--port": port = Number(1, 65535); break;
            case "--save": options.SavePath = Text(); if (options.SavePath == "none") options.SavePath = null; else options.SavePath = Path.GetFullPath(options.SavePath); break;
            case "--name": options.GameName = Text(); break;
            case "--players": options.MaxPlayers = Number(1, Tuning.MaxPlayers); break;
            case "--seed": config.Seed = (uint)Number(0, int.MaxValue); break;
            case "--status": status = Number(0, 86400); break;
            case "--cheats": config.AllowDebug = true; break;
            case "--help": case "-h": case "-?": Console.WriteLine(help); return 0;
            default: throw new FormatException($"There is no option {args[i]}.");
        }
    }
}
catch (FormatException e) { Console.Error.WriteLine(e.Message + " --help lists what there is."); return 2; }

LiteNetServer door;
try { door = new LiteNetServer(port, tryOthers: false); }
catch (Exception e) { Console.Error.WriteLine($"Port {port} cannot be used: {e.Message}"); return 1; }

using var stop = new ManualResetEventSlim();
void Stop(PosixSignalContext c) { c.Cancel = true; stop.Set(); }
using var a = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop); using var b = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop); using var c = PosixSignalRegistration.Create(PosixSignal.SIGHUP, Stop);

using (var server = new ServerThread(config, options, null, door))
{
    Say($"Open on {door.PublicAddress}, UDP port {door.Port}. World: {options.SavePath ?? "not saved"}.");
    long sent = 0; int players = 0; double quiet = 0;
    while (!stop.Wait(1000))
    {
        if (server.Failure != null) { Console.Error.WriteLine(server.Failure); return 1; }
        if (server.PlayerCount != players) { players = server.PlayerCount; Say($"{players} playing"); }
        if (status == 0 || ++quiet < status) continue;
        long now = server.BytesSent; if (players > 0) Say($"{players} playing, {server.Load * 1000 / Tuning.ServerTickRate:0.0} ms per tick ({server.Load:0 %}), {(now - sent) / quiet / 1024 / players:0.0} kB/s to each"); sent = now; quiet = 0;
    }
    Say("Closing.");
}
Say("Goodbye."); return 0;
