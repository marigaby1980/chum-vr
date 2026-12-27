using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using Chum.Core;
using Chum.Net;
using Xunit;

/// <summary>What the host wakes up to after a crash, a flat battery or a headset taken off.</summary>
public class SaveTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("chum-save").FullName; readonly List<string> log = new List<string>();
    string File_ => Path.Combine(folder, "island.chum"); static WorldConfig Config => new WorldConfig { Quiet = true, AllowDebug = true };
    public void Dispose() => Directory.Delete(folder, true);
    void Say(string s) { lock (log) log.Add(s); }

    ServerWorld Changed(int chests)
    {
        var w = new ServerWorld(Config); for (int i = 0; i < chests; i++) w.State.Structures[900 + i] = new StructureState { Id = 900 + i, Kind = StructureKind.Campfire, Position = new Vector3(i, 2, -80) };
        return w;
    }
    int Fires() => WorldFile.Open(File_, Config, Say).State.Structures.Keys.Count(k => k >= 900);

    [Fact]
    public void Comes_back_as_it_was_and_survives_damage()
    {
        Assert.Equal(0, Fires());                                   // nothing saved yet: a new island
        WorldFile.Save(Changed(3), File_, Say, wait: true); Assert.Equal(3, Fires());
        WorldFile.Save(Changed(5), File_, Say, wait: true); Assert.Equal(5, Fires());

        var bytes = File.ReadAllBytes(File_); bytes[bytes.Length / 2] ^= 0x55; File.WriteAllBytes(File_, bytes);
        Assert.Equal(3, Fires());                                   // the one before
        Assert.Contains(Directory.GetFiles(folder), f => f.Contains("damaged"));

        foreach (var f in Directory.GetFiles(folder)) File.WriteAllText(f, "not a world");
        Assert.Equal(0, Fires());                                   // both gone: a new island rather than no game
        Assert.Contains(Directory.GetFiles(folder), f => f.Contains("damaged"));
    }

    [Fact]
    public void Saves_when_the_headset_comes_off_and_when_the_game_ends()
    {
        var profile = new PlayerProfile { Name = "Ann", FurColor = 0xFF8A5A35 };
        using (var s = Sessions.Solo(profile, Config, new HostOptions { SavePath = File_, AutosaveSeconds = 9999, Log = Say }))
        {
            for (int i = 0; i < 400 && s.Status != SessionStatus.InGame; i++) { s.Update(.01f); Thread.Sleep(5); }
            Assert.Equal(SessionStatus.InGame, s.Status);
            s.Send(ClientCommand.DebugGive(ItemId.Obsidian, 7)); for (int i = 0; i < 40; i++) { s.Update(.01f); Thread.Sleep(5); }
            Assert.False(File.Exists(File_));
            for (int i = 0; i < 60 && !File.Exists(File_); i++) Thread.Sleep(50);   // no frame is drawn any more
            Assert.True(File.Exists(File_)); Assert.Equal(7, Obsidian());
        }
        Assert.Equal(7, Obsidian());
    }
    int Obsidian() { var w = WorldFile.Open(File_, Config, Say); var b = w.InventoryOf(w.AddPlayer("Ann", 0)); return b.Hands.Concat(b.Belt).Concat(b.Pack).Where(x => x.Id == ItemId.Obsidian).Sum(x => x.Count); }
}
