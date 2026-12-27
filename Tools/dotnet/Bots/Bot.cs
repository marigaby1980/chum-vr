using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chum.Core;
using Chum.Net;

/// <summary>One restless ape: chops for a while, builds rafts for a while, then swims about doing anything at all, sensible or not.</summary>
sealed class Bot : IDisposable
{
    public readonly ClientSession Session; readonly Random r; readonly int number; readonly bool talks;
    public int Refused, Deaths, VoiceHeard, Events; public uint Sent; public bool Still; public string Trouble;
    public readonly Dictionary<string, int> Refusals = new Dictionary<string, int>();
    Vector3 head, goal; double clock, act, voice, mood; int plan; bool placed; readonly byte[] opus = new byte[60];

    public Bot(int number, int port)
    {
        this.number = number; r = new Random(100 + number); talks = number < 2;
        Session = new ClientSession(new PlayerProfile { Name = "Bot" + number, FurColor = 0xFF000000u | (uint)r.Next(1 << 24) }, new LiteNetClient("127.0.0.1", port), null, 1000ul + (ulong)number);
        Session.EventPlayed += e =>
        {
            Events++;
            if (e.Type == EventType.CommandRejected) { Refused++; string why = (CommandType)e.A + " " + (RejectReason)e.B; Refusals[why] = Refusals.GetValueOrDefault(why) + 1; }
            if (e.Type == EventType.PlayerDied && e.A == Session.LocalPlayerId) Deaths++;
            if (e.Type == EventType.PlayerRespawned && e.A == Session.LocalPlayerId) { head = e.P; goal = head; }
        };
        Session.VoiceReceived += (a, b, c, d) => VoiceHeard++;
    }

    public void Update(float dt)
    {
        clock += dt; Session.Update(dt); if (Session.Status == SessionStatus.Failed) Trouble ??= Session.StatusText;
        var me = Session.LocalPlayer; if (Session.Status != SessionStatus.InGame || me == null) return;
        if (!placed) { placed = true; head = goal = me.Pose.Head; }
        if (me.Life == LifeState.Alive)
        {
            if (clock > mood) { mood = clock + 8 + 10 * r.NextDouble(); plan = r.Next(4); goal = plan == 0 ? goal : Spot(plan == 1 ? .4f : -9, plan == 1 ? 2.5f : 14); }
            if (!Still && plan >= 2 && new Vector2(head.X - goal.X, head.Z - goal.Z).Length() < 1) goal = Spot(-9, 14);
            var way = new Vector3(goal.X - head.X, 0, goal.Z - head.Z); float far = way.Length(); var v = Still || far < .01f ? Vector3.Zero : way / far * MathF.Min(4, far * 4);
            head += v * dt; float t = (float)clock * (Still ? 0 : 7); head.Y = MathF.Max(WorldGen.Height(head.X, head.Z) + .9f, .05f);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(v.X, v.Z));
            Session.SetLocalPose(new PlayerPose { Head = head, HeadRot = turn, HandLRot = turn, HandRRot = turn, Velocity = v, HandL = head + Vector3.Transform(new Vector3(-.3f, -.5f + .3f * MathF.Sin(t), .3f + .3f * MathF.Cos(t)), turn), HandR = head + Vector3.Transform(new Vector3(.3f, -.5f - .3f * MathF.Sin(t), .3f - .3f * MathF.Cos(t)), turn) });
        }
        if (Still) return;
        if (talks && (voice += dt) >= .02) { voice -= .02; r.NextBytes(opus); Session.SendVoice(opus, .3f); }
        if ((act += dt) > .5 && me.Life == LifeState.Alive) { act = r.NextDouble() * .25; if ((plan == 0 ? Chop(me) : plan == 1 ? Build(me) : Something(me)) is ClientCommand c) Sent = Session.Send(c); }
    }

    /// <summary>Somewhere near the camp with this much water over the ground (less than nothing is dry land).</summary>
    Vector3 Spot(float shallowest, float deepest)
    {
        var s = WorldGen.SpawnPoint(number);
        for (int i = 0; i < 200; i++) { float a = (float)r.NextDouble() * 6.283f, d = 15 + 65 * (float)r.NextDouble(), x = s.X + MathF.Cos(a) * d, z = s.Z + MathF.Sin(a) * d, deep = WorldGen.Depth(x, z); if (deep > shallowest && deep < deepest) return new Vector3(x, 0, z); }
        return s;
    }

    /// <summary>What it takes to have this in the right hand; null once it is there.</summary>
    ClientCommand? Take(ItemId item)
    {
        var b = Session.Inventory; if (b.Hands[1].Id == item) return null;
        for (int i = 0; i < b.Pack.Length; i++) if (b.Pack[i].Id == item) return ClientCommand.Move(SlotRef.OfPack(i), SlotRef.OfHand(Hand.Right));
        for (int i = 0; i < b.Belt.Length; i++) if (b.Belt[i].Id == item) return ClientCommand.Move(SlotRef.OfBelt(i), SlotRef.OfHand(Hand.Right));
        return b.Pack.All(x => !x.IsEmpty) ? ClientCommand.Drop(Hand.Right, head, Quaternion.Identity, Vector3.UnitY) : ClientCommand.DebugGive(item, 1);
    }

    ClientCommand? Chop(PlayerState me)
    {
        int n = Enumerable.Range(0, WorldGen.Nodes.Count).Where(k => WorldGen.Nodes[k].Kind <= NodeKind.YoungPalm && Session.World.Nodes[k].Health01 > 0).OrderBy(k => Vector3.DistanceSquared(WorldGen.Nodes[k].Position, head)).First(); var at = WorldGen.Nodes[n].Position;
        goal = at + new Vector3(.8f, 0, 0); return Take(ItemId.IronAxe) ?? (Vector3.Distance(goal, head) < 2 ? ClientCommand.HitNode(n, Hand.Right, at + new Vector3(.2f, 1, 0), 7) : (ClientCommand?)null);
    }

    ClientCommand? Build(PlayerState me)
    {
        if (Vector3.Distance(head, new Vector3(goal.X, head.Y, goal.Z)) > 3) return null;
        var needs = new[] { ItemId.Wood, ItemId.Rope, ItemId.Plank, ItemId.PalmFiber, ItemId.BuildersHammer }; var pack = Session.Inventory.Pack;
        int junk = Array.FindIndex(pack, x => !x.IsEmpty && Array.IndexOf(needs, x.Id) < 0);
        if (junk >= 0) return Session.Inventory.Hands[0].IsEmpty ? ClientCommand.Move(SlotRef.OfPack(junk), SlotRef.OfHand(Hand.Left)) : ClientCommand.Drop(Hand.Left, head, Quaternion.Identity, new Vector3(2, 3, 0));
        if (Take(ItemId.BuildersHammer) is ClientCommand c) return c;
        for (int i = 0; i < 4; i++) if (pack.Where(x => x.Id == needs[i]).Sum(x => x.Count) < 6 && r.Next(4) > 0) return ClientCommand.DebugGive(needs[i], 16);
        var raft = Session.World.Rafts.Values.Where(x => Vector3.Distance(x.Position, head) < 6).OrderBy(x => Vector3.Distance(x.Position, head)).FirstOrDefault();
        if (raft == null) return ClientCommand.PlaceCell(0, default, new Vector3(head.X + 1.5f, 0, head.Z), 0);
        var k = raft.Cells.Keys.ElementAt(r.Next(raft.Cells.Count)); var beside = r.Next(2) == 0 ? new CellCoord(k.X + (r.Next(2) * 2 - 1), k.Z) : new CellCoord(k.X, k.Z + (r.Next(2) * 2 - 1));
        return r.Next(5) switch { 0 => ClientCommand.UpgradeCell(raft.Id, k), 1 => ClientCommand.PlaceStructure(r.Next(2) == 0 ? StructureKind.LanternPost : StructureKind.StashChest, raft.Id, k.LocalCentre, Quaternion.Identity), _ => ClientCommand.PlaceCell(raft.Id, beside, raft.ToWorld(beside.LocalCentre), 0) };
    }

    ClientCommand? Something(PlayerState me)
    {
        var w = Session.World; var hand = (Hand)r.Next(2); var here = head;
        SlotRef Slot() => r.Next(3) switch { 0 => SlotRef.OfHand((Hand)r.Next(2)), 1 => SlotRef.OfBelt(r.Next(4)), _ => SlotRef.OfPack(r.Next(12)) };
        T Nearest<T>(IEnumerable<T> all, Func<T, Vector3> at, float reach) where T : class => all.Where(x => Vector3.Distance(at(x), here) < reach).OrderBy(x => Vector3.Distance(at(x), here)).FirstOrDefault();
        switch (r.Next(18))
        {
            case 0: case 1: return ClientCommand.DebugGive(ItemTable.All[r.Next(ItemTable.All.Count)].Id, 1 + r.Next(8));
            case 2: return ClientCommand.DebugGive(new[] { ItemId.Wood, ItemId.Rope, ItemId.Plank, ItemId.BuildersHammer, ItemId.BoneSpear, ItemId.IronAxe }[r.Next(6)], 6);
            case 3: case 4: return ClientCommand.Move(Slot(), Slot());
            case 5: case 6: return ClientCommand.Drop(hand, here + new Vector3(0, .1f, .3f), Quaternion.Identity, new Vector3((float)r.NextDouble() * 14 - 7, 5, (float)r.NextDouble() * 14 - 7));
            case 7: case 8: { var i = Nearest(w.Items.Values, w.WorldPosition, 6); return i == null ? null : ClientCommand.PickUp(i.Id, hand); }
            case 9: { int n = Enumerable.Range(0, WorldGen.Nodes.Count).OrderBy(k => Vector3.DistanceSquared(WorldGen.Nodes[k].Position, here)).First(); goal = WorldGen.Nodes[n].Position; return ClientCommand.HitNode(n, hand, WorldGen.Nodes[n].Position, 6); }
            case 10: return ClientCommand.Craft(RecipeTable.All[r.Next(RecipeTable.All.Count)].Id);
            case 11: return ClientCommand.SmashCraft();
            case 12: if (WorldGen.Depth(here.X, here.Z) > 2 && r.Next(2) == 0) return ClientCommand.DebugSpawn(r.Next(4) == 0 ? MonsterKind.Hookmaw : MonsterKind.Ripjaw, here + new Vector3(3, -1.5f, 0)); else { var m = Nearest(w.Monsters.Values, x => x.Position, 5); return m == null ? null : ClientCommand.HitMonster(m.Id, hand, MonsterPart.Head, Vector3.Zero, 9); }
            case 13: case 14: { var raft = Nearest(w.Rafts.Values, x => x.Position, 12); if (raft == null) return ClientCommand.PlaceCell(0, default, new Vector3(here.X, 0, here.Z), 0); var c = raft.Cells.Keys.ElementAt(r.Next(raft.Cells.Count)); return r.Next(3) == 0 ? ClientCommand.PaddleStroke(raft.Id, Vector3.UnitX, new Vector3(0, 0, 60)) : ClientCommand.PlaceCell(raft.Id, new CellCoord(c.X + r.Next(-1, 2), c.Z + r.Next(-1, 2)), here, 0); }
            case 15: return ClientCommand.PlaceStructure(r.Next(2) == 0 ? StructureKind.Campfire : StructureKind.StashChest, 0, new Vector3(here.X + 1, WorldGen.Height(here.X + 1, here.Z), here.Z), Quaternion.Identity);
            case 16: { var s = Nearest(w.Structures.Values, w.WorldPosition, 6); return s == null ? null : s.ContainerId != 0 ? ClientCommand.Open(s.ContainerId) : ClientCommand.Interact(s.Id, 0); }
            default: return ClientCommand.Use(Slot());
        }
    }

    public void Dispose() => Session.Dispose();
}
