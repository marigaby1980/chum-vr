using System;
using System.Numerics;
using Chum.Core;

/// <summary>
/// Fills a world with things of every sort and keeps changing them, without asking the simulation. Ids start high up so that
/// they never meet the simulation's own.
/// </summary>
sealed class Clutter
{
    public const int First = 500_000;
    readonly WorldState s; readonly Random r; int next = First;
    public double Clock;

    public Clutter(WorldState state, int seed = 7) { s = state; r = new Random(seed); }

    float F(float a, float b) => a + (float)r.NextDouble() * (b - a);
    Vector3 V(float reach) => new Vector3(F(-reach, reach), F(-reach, reach), F(-reach, reach));
    Quaternion Q() => Quaternion.Normalize(new Quaternion(F(-1, 1), F(-1, 1), F(-1, 1), F(-1, 1) + 0.01f));
    ItemStack Stack() => new ItemStack((ItemId)r.Next(1, 17), r.Next(1, 30), r.Next(0, 1001));

    public RaftState AddRaft(Vector3 at, int cells = 9)
    {
        var raft = new RaftState { Id = next++, Position = at, Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, F(-3, 3)), SailSet = F(0, 1), Rudder = F(-1, 1), Version = 1 };
        for (int i = 0; i < cells; i++) raft.Cells[new CellCoord(i % 3 - 1, i / 3 - 1)] = new RaftCell { Kind = (CellKind)r.Next(1, 4), Health01 = F(0.1f, 1) };
        s.Rafts[raft.Id] = raft;
        return raft;
    }

    public MonsterState AddMonster(Vector3 at, MonsterKind kind = MonsterKind.Ripjaw)
    {
        var m = new MonsterState { Id = next++, Kind = kind, Position = at, Rotation = Quaternion.Identity, Scale = F(0.8f, 1.4f), Health01 = 1, Action = MonsterAction.Cruise, ActionStart = s.Time };
        s.Monsters[m.Id] = m;
        return m;
    }

    public WorldItemState AddItem(Vector3 at, ItemMotion motion = ItemMotion.Floating)
    {
        var i = new WorldItemState { Id = next++, Stack = Stack(), Motion = motion, Frame = AnchorKind.World, Position = at, Rotation = Q(), SpawnedAt = s.Time };
        s.Items[i.Id] = i;
        return i;
    }

    public StructureState AddStructure(int raft, Vector3 at)
    {
        var x = new StructureState { Id = next++, Kind = (StructureKind)r.Next(1, 5), RaftId = raft, Position = at, Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, F(-3, 3)), Health01 = F(0.2f, 1), ValueA = F(0, 100), ValueB = F(-1, 1), Active = r.Next(2) == 0 };
        s.Structures[x.Id] = x;
        return x;
    }

    public TetherState AddTether(byte player, int item)
    {
        var t = new TetherState { Id = next++, Player = player, Hand = (Hand)r.Next(2), ItemEntity = item, RestLength = F(2, 30), Tension01 = F(0, 1) };
        s.Tethers[t.Id] = t;
        return t;
    }

    public void Fill(int rafts = 4, int monsters = 20, int items = 60, int structures = 20)
    {
        for (int i = 0; i < rafts; i++) AddRaft(new Vector3(F(-150, 150), 0.2f, F(-150, 150)), r.Next(1, 9));
        for (int i = 0; i < monsters; i++) AddMonster(new Vector3(F(-200, 200), F(-12, -1), F(-200, 200)), (MonsterKind)r.Next(1, 4));
        for (int i = 0; i < items; i++) AddItem(new Vector3(F(-150, 150), F(-1, 20), F(-150, 150)), (ItemMotion)r.Next(0, 4));
        foreach (var raft in s.Rafts.Values) if (raft.Id >= First) for (int i = 0; i < structures / rafts; i++) AddStructure(raft.Id, new Vector3(F(-2, 2), 0, F(-2, 2)));
        for (int i = 0; i < 4; i++) AddStructure(0, new Vector3(F(-60, 60), F(1, 12), F(-60, 60)));
    }

    /// <summary>One tick of all sorts of changes, all of the kinds a real game makes.</summary>
    public void Churn(double chance = 0.05)
    {
        foreach (var x in s.Rafts.Values)
        {
            if (x.Id < First || r.NextDouble() > chance) continue;
            switch (r.Next(5))
            {
                case 0: x.Cells[new CellCoord(r.Next(-3, 4), r.Next(-3, 4))] = new RaftCell { Kind = (CellKind)r.Next(1, 4), Health01 = F(0.1f, 1) }; x.Version++; break;
                case 1: foreach (var c in x.Cells.Keys) { if (x.Cells.Count > 1) { x.Cells.Remove(c); x.Version++; } break; } break;
                case 2: x.SailSet = F(0, 1); break;
                case 3: x.Rudder = F(-1, 1); break;
                default: x.AnchorDown = !x.AnchorDown; break;
            }
        }
        foreach (var m in s.Monsters.Values)
        {
            if (m.Id < First || r.NextDouble() > chance) continue;
            switch (r.Next(6))
            {
                case 0: m.Health01 = F(0, 1); break;
                case 1: m.LostParts ^= (ushort)(1 << r.Next(9)); break;
                case 2: m.Wounds.Add(new WoundMark { Position = V(2), Radius = F(0.05f, 0.5f), Bornf = (float)s.Time, Part = (MonsterPart)r.Next(9) }); if (m.Wounds.Count > Tuning.MaxWounds) m.Wounds.RemoveAt(0); break;
                case 3: m.TargetPlayer = (byte)r.Next(4); m.TargetRaft = 0; break;
                case 4: m.ButcherStage = (byte)r.Next(5); break;
                default: m.Action = (MonsterAction)r.Next(15); m.ActionStart = s.Time; break;
            }
        }
        foreach (var x in s.Structures.Values)
        {
            if (x.Id < First || r.NextDouble() > chance) continue;
            switch (r.Next(3)) { case 0: x.Health01 = F(0, 1); break; case 1: x.Active = !x.Active; break; default: x.ValueA = F(0, 200); break; }
        }
        if (r.NextDouble() < chance * 4) AddItem(new Vector3(F(-100, 100), 0, F(-100, 100)));
        if (r.NextDouble() < chance * 4) foreach (var i in s.Items) if (i.Key >= First && r.Next(20) == 0) { s.Items.Remove(i.Key); break; }
        if (r.NextDouble() < chance) foreach (var i in s.Monsters) if (i.Key >= First && r.Next(10) == 0) { s.Monsters.Remove(i.Key); break; }
        if (r.NextDouble() < chance && s.Monsters.Count < 40) AddMonster(new Vector3(F(-200, 200), F(-12, -1), F(-200, 200)));
        if (r.NextDouble() < chance * 2 && s.Nodes.Length > 0) { int n = r.Next(s.Nodes.Length); s.Nodes[n].Health01 = F(0, 1); s.Nodes[n].RegrowAt = r.Next(2) == 0 ? s.Time + 300 : 0; }
        foreach (var i in s.Items.Values)
        {
            if (i.Id < First || r.NextDouble() > chance * 0.2) continue;
            switch (r.Next(4))
            {
                case 0: i.Stack = Stack(); break;
                case 1: i.Motion = (ItemMotion)r.Next(0, 4); break;
                case 2: foreach (var raft in s.Rafts.Values) if (raft.Id >= First) { i.Motion = ItemMotion.Embedded; i.Frame = AnchorKind.Raft; i.FrameId = raft.Id; i.Position = V(1.5f); i.Velocity = default; break; } break;
                default: i.Frame = AnchorKind.World; i.FrameId = 0; i.Position = new Vector3(F(-100, 100), 0, F(-100, 100)); i.Motion = ItemMotion.Floating; break;
            }
        }
    }

    /// <summary>Everything swims, drifts and bobs along smooth paths.</summary>
    public void Move(double dt)
    {
        Clock += dt; float t = (float)Clock;
        foreach (var m in s.Monsters.Values)
        {
            if (m.Id < First) continue;
            float turn = 0.4f + (m.Id % 7) * 0.15f, speed = 3 + m.Id % 5, a = t * turn + m.Id % 97;
            m.Velocity = new Vector3(MathF.Sin(a) * speed, 0.3f * MathF.Cos(t + m.Id % 97), MathF.Cos(a) * speed);
            m.Position += m.Velocity * (float)dt; m.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, a);
        }
        foreach (var x in s.Rafts.Values)
        {
            if (x.Id < First) continue;
            // Three metres a second with a rolling, turning deck.
            float a = t * 0.12f + x.Id % 97;
            var before = x.Position;
            x.Velocity = new Vector3(MathF.Sin(a) * 3, 0.5f * MathF.Cos(t * 1.1f + x.Id % 97), MathF.Cos(a) * 3);
            x.Position += x.Velocity * (float)dt;
            x.Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, a) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.1f * MathF.Sin(t * 1.1f + x.Id % 97)));
            x.AngularVelocity = Vector3.Transform(new Vector3(0.11f * MathF.Cos(t * 1.1f + x.Id % 97), 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, a)) + new Vector3(0, 0.12f, 0);
        }
        foreach (var i in s.Items.Values)
        {
            if (i.Id < First || i.Frame != AnchorKind.World || i.Motion != ItemMotion.Floating) continue;
            i.Position.Y = 0.2f * MathF.Sin(t * 1.3f + i.Id % 97); i.Velocity = new Vector3(0, 0.26f * MathF.Cos(t * 1.3f + i.Id % 97), 0);
        }
    }

    public void Freeze()
    {
        foreach (var m in s.Monsters.Values) m.Velocity = default;
        foreach (var x in s.Rafts.Values) { x.Velocity = default; x.AngularVelocity = default; }
        foreach (var i in s.Items.Values) i.Velocity = default;
    }
}
