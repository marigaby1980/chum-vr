using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;

/// <summary>Holds a client's mirror against the server's world and lists every difference that quantisation does not explain.</summary>
static class SameWorld
{
    /// <param name="moving">Allowed error in metres for things under way; the client draws the past, so the caller decides.</param>
    /// <param name="past">With it, things under way are held against where they were at the moment the client is drawing (at).</param>
    public static List<string> Differences(WorldState server, WorldState client, byte me, float moving = 0.03f, Truth past = null, double at = 0)
    {
        Vector3 Was(Func<Truth.Moment, Dictionary<int, (Vector3 P, Quaternion Q)>> what, int id, Vector3 now) => past != null && past.At(at, what, id, out var p, out _) ? p : now;
        var d = new List<string>();
        Keys("raft", server.Rafts, client.Rafts, d); Keys("player", server.Players, client.Players, d); Keys("monster", server.Monsters, client.Monsters, d);
        Keys("structure", server.Structures, client.Structures, d); Keys("item", server.Items, client.Items, d); Keys("tether", server.Tethers, client.Tethers, d);

        foreach (var a in server.Rafts.Values)
        {
            if (!client.Rafts.TryGetValue(a.Id, out var b)) continue;
            string n = $"raft {a.Id}";
            Near(n + " position", Was(m => m.Rafts, a.Id, a.Position), b.Position, moving, d);
            if (a.Cells.Count != b.Cells.Count) d.Add($"{n} has {a.Cells.Count} cells, mirror {b.Cells.Count}");
            foreach (var c in a.Cells) if (!b.Cells.TryGetValue(c.Key, out var x) || x.Kind != c.Value.Kind || Math.Abs(x.Health01 - c.Value.Health01) > 0.01f) d.Add($"{n} cell {c.Key} differs");
            Close(n + " sail", a.SailSet, b.SailSet, 0.01f, d); Close(n + " rudder", a.Rudder, b.Rudder, 0.01f, d);
            if (a.AnchorDown != b.AnchorDown || a.Version != b.Version) d.Add(n + " anchor or version");
        }
        foreach (var a in server.Players.Values)
        {
            if (!client.Players.TryGetValue(a.Id, out var b)) continue;
            string n = $"player {a.Id}";
            if (a.Name != b.Name || a.FurColor != b.FurColor || a.Life != b.Life || a.LifeChangedAt != b.LifeChangedAt || a.LostLimbs != b.LostLimbs || a.Hunt != b.Hunt
                || a.WornBack != b.WornBack || a.WornBody != b.WornBody || a.Kills != b.Kills || a.Deaths != b.Deaths || a.GrabbedBy != b.GrabbedBy) d.Add($"{n} ({a.Name}/{b.Name}) details differ");
            if (a.HeldL.Id != b.HeldL.Id || a.HeldR.Id != b.HeldR.Id || a.HeldL.Count != b.HeldL.Count || a.HeldR.Count != b.HeldR.Count) d.Add($"{n} holds {a.HeldL} {a.HeldR}, mirror {b.HeldL} {b.HeldR}");
            if (a.Id != me) Near(n + " head", Was(m => m.Heads, a.Id, a.Pose.Head), b.Pose.Head, moving, d);
            Close(n + " health", a.Health, b.Health, 0.2f + a.Bleeding * 2, d); Close(n + " hunger", a.Hunger, b.Hunger, 0.6f, d); Close(n + " thirst", a.Thirst, b.Thirst, 0.6f, d);
            Wounds(n, a.Wounds, b.Wounds, d);
        }
        foreach (var a in server.Monsters.Values)
        {
            if (!client.Monsters.TryGetValue(a.Id, out var b)) continue;
            string n = $"monster {a.Id} {a.Kind}";
            if (a.Kind != b.Kind || a.LostParts != b.LostParts || a.ButcherStage != b.ButcherStage || a.TargetPlayer != b.TargetPlayer || a.TargetRaft != b.TargetRaft) d.Add(n + " details differ");
            Close(n + " scale", a.Scale, b.Scale, 0.01f, d); Close(n + " health", a.Health01, b.Health01, 0.005f, d);
            Near(n + " position", Was(m => m.Monsters, a.Id, a.Position), b.Position, moving, d);
            Wounds(n, a.Wounds, b.Wounds, d);
        }
        foreach (var a in server.Structures.Values)
        {
            if (!client.Structures.TryGetValue(a.Id, out var b)) continue;
            string n = $"structure {a.Id} {a.Kind}";
            if (a.Kind != b.Kind || a.RaftId != b.RaftId || a.ContainerId != b.ContainerId || a.Active != b.Active || a.UsedBy != b.UsedBy) d.Add(n + " details differ");
            Near(n, a.Position, b.Position, 0.004f, d); Close(n + " health", a.Health01, b.Health01, 0.01f, d);
            Close(n + " value", a.ValueA, b.ValueA, 1f, d); Close(n + " value b", a.ValueB, b.ValueB, 0.01f, d);
        }
        foreach (var a in server.Items.Values)
        {
            if (!client.Items.TryGetValue(a.Id, out var b)) continue;
            string n = $"item {a.Id} {a.Stack}";
            if (!a.Stack.Equals(b.Stack) || a.Motion != b.Motion || a.Frame != b.Frame || a.FrameId != b.FrameId || a.ContainerId != b.ContainerId || (a.ContainerId != 0 && a.ContainerKind != b.ContainerKind)
                || a.ThrownBy != b.ThrownBy || a.OwnerId != b.OwnerId || a.SpawnedAt != b.SpawnedAt) d.Add(n + $" details differ: {a.Motion}/{b.Motion} {a.Frame}{a.FrameId}/{b.Frame}{b.FrameId}");
            if (a.Frame == AnchorKind.World || a.Frame == AnchorKind.None) Near(n, Was(m => m.Items, a.Id, a.Position), b.Position, moving, d); else Near(n, a.Position, b.Position, moving, d);
        }
        foreach (var a in server.Tethers.Values)
        {
            if (!client.Tethers.TryGetValue(a.Id, out var b)) continue;
            if (a.Player != b.Player || a.Hand != b.Hand || a.ItemEntity != b.ItemEntity || a.TiedToStructure != b.TiedToStructure) d.Add($"tether {a.Id} differs");
            Close($"tether {a.Id} length", a.RestLength, b.RestLength, 0.05f, d);
        }
        if (server.Nodes.Length != client.Nodes.Length) d.Add("number of nodes");
        else for (int i = 0; i < server.Nodes.Length; i++) if (Math.Abs(server.Nodes[i].Health01 - client.Nodes[i].Health01) > 0.01f || server.Nodes[i].RegrowAt != client.Nodes[i].RegrowAt) d.Add($"node {i}");
        Close("storm", server.Storm01, client.Storm01, 0.01f, d);
        if (server.BeaconLit != client.BeaconLit) d.Add("beacon");
        return d;
    }

    public static List<string> Differences(Inventory a, Inventory b)
    {
        var d = new List<string>();
        Slots("hand", a.Hands, b.Hands, d); Slots("belt", a.Belt, b.Belt, d); Slots("pack", a.Pack, b.Pack, d); Slots("worn", a.Worn, b.Worn, d);
        if (!a.KnownRecipes.SetEquals(b.KnownRecipes)) d.Add("recipes");
        if (a.Queue.Count != b.Queue.Count) d.Add($"queue {a.Queue.Count}/{b.Queue.Count}");
        else for (int i = 0; i < a.Queue.Count; i++) if (a.Queue[i].RecipeId != b.Queue[i].RecipeId || a.Queue[i].Remaining != b.Queue[i].Remaining || a.Queue[i].StationId != b.Queue[i].StationId || Math.Abs(a.Queue[i].Progress01 - b.Queue[i].Progress01) > 0.05f) d.Add($"queue {i}");
        Close("weight", a.Weight, b.Weight, 0.05f, d);
        return d;
    }

    static void Slots(string n, ItemStack[] a, ItemStack[] b, List<string> d)
    {
        if (a.Length != b.Length) { d.Add($"{n}: {a.Length} slots, mirror {b.Length}"); return; }
        for (int i = 0; i < a.Length; i++) if (!(a[i].IsEmpty && b[i].IsEmpty) && !a[i].Equals(b[i])) d.Add($"{n} {i}: {a[i]}/{b[i]}");
    }

    static void Wounds(string n, List<WoundMark> a, List<WoundMark> b, List<string> d)
    {
        if (a.Count != b.Count) { d.Add($"{n} has {a.Count} wounds, mirror {b.Count}"); return; }
        for (int i = 0; i < a.Count; i++) if (a[i].Part != b[i].Part || a[i].Bornf != b[i].Bornf || Vector3.Distance(a[i].Position, b[i].Position) > 0.01f) d.Add($"{n} wound {i}");
    }

    static void Keys<K, S>(string what, Dictionary<K, S> a, Dictionary<K, S> b, List<string> d)
    {
        foreach (var k in a.Keys) if (!b.ContainsKey(k)) d.Add($"{what} {k} is missing");
        foreach (var k in b.Keys) if (!a.ContainsKey(k)) d.Add($"{what} {k} should be gone");
    }
    static void Near(string n, Vector3 a, Vector3 b, float max, List<string> d) { float e = Vector3.Distance(a, b); if (!(e <= max)) d.Add($"{n} is off by {e:0.000} m ({a} / {b})"); }
    static void Close(string n, float a, float b, float max, List<string> d) { if (!(Math.Abs(a - b) <= max)) d.Add($"{n}: {a} / {b}"); }
}
