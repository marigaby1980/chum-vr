using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // Rafts: riding the waves, being pushed about, coming apart.
    public sealed partial class ServerWorld
    {
        sealed class Raft
        {
            public readonly RaftState S;
            public Vector3 Local;           // middle of the hull in raft space
            public Vector3 Centre;          // the same point in the world
            public float Reach = 1;         // radius around Centre that holds every cell
            public float Capacity, HullMass, BuiltMass, Mass = 50, Load01;
            public float StiffX, StiffZ;    // resistance to being tipped by an uneven load
            public float Yaw, YawRate, Heave, HeaveRate, SlopeX, SlopeZ, RateX, RateZ;
            public Vector3 Vel;             // horizontal, of Centre
            public Vector3 AnchorAt;
            public float Grounded;          // share of the hull resting on the bottom
            public double QuietUntil;       // last time somebody was aboard, for clearing abandoned single floats
            public double NextNibble, PeaceUntil; // when frustrated Ripjaws, and a Hookmaw, may have another go at it
            public Raft(RaftState s) { S = s; }
            public Vector3 Forward => new Vector3(MathF.Sin(Yaw), 0, MathF.Cos(Yaw));
        }

        readonly List<Raft> rafts = new List<Raft>(Tuning.MaxRafts);

        Raft FindRaft(int id) { for (int i = 0; i < rafts.Count; i++) if (rafts[i].S.Id == id) return rafts[i]; return null; }

        Raft LaunchRaft(Vector3 at, float yaw)
        {
            var s = new RaftState { Id = NewId(), Position = new Vector3(at.X, sea.Height(at.X, at.Z) + 0.2f, at.Z), Rotation = SimMath.Yaw(yaw) };
            var r = new Raft(s) { Yaw = yaw, Heave = s.Position.Y, QuietUntil = Now };
            s.Cells[new CellCoord(0, 0)] = new RaftCell { Kind = CellKind.LogFloat, Health01 = 1 };
            State.Rafts[s.Id] = s; rafts.Add(r);
            Measure(r);
            return r;
        }

        /// <summary>Works out everything that depends on which cells and structures there are. Call after any change to either.</summary>
        void Measure(Raft r)
        {
            r.S.Version++;
            if (r.S.Cells.Count == 0) return;
            var old = r.S.ToWorld(r.Local); var sum = Vector3.Zero;
            foreach (var kv in r.S.Cells) sum += kv.Key.LocalCentre;
            r.Local = sum / r.S.Cells.Count; r.Centre = r.S.ToWorld(r.Local); r.Heave = r.Centre.Y;
            float reach = 0; r.StiffX = r.StiffZ = 0;
            foreach (var kv in r.S.Cells)
            {
                var d = kv.Key.LocalCentre - r.Local; reach = MathF.Max(reach, d.Length());
                float k = CellTable.Get(kv.Value.Kind).Buoyancy / 0.2f;
                r.StiffX += k * (d.X * d.X + Tuning.CellSize * Tuning.CellSize / 12); r.StiffZ += k * (d.Z * d.Z + Tuning.CellSize * Tuning.CellSize / 12);
            }
            r.Reach = reach + Tuning.CellSize * 0.72f;
            r.Capacity = RaftBuilding.Capacity(r.S); r.HullMass = RaftBuilding.HullMass(r.S); r.BuiltMass = RaftBuilding.StructureMass(State, r.S.Id);
            r.Mass = r.HullMass + r.BuiltMass;
        }

        // ------------------------------------------------------------------ physics

        readonly Swell[] swells = new Swell[Swell.Most]; int swellCount;

        void TickRafts()
        {
            swellCount = 0; for (int i = 0; i < monsters.Count && swellCount < swells.Length; i++) { var at = monsters[i].S.Position; if (monsters[i].S.Kind != MonsterKind.Ripjaw && Swell.Of(monsters[i].S, sea.Height(at.X, at.Z), out swells[swellCount])) swellCount++; }
            for (int i = rafts.Count - 1; i >= 0; i--)
            {
                var r = rafts[i];
                if (r.S.Cells.Count == 0) { SinkRaft(r); continue; }
                Float(r); Drive(r);
            }
            for (int i = 0; i < rafts.Count; i++) for (int j = i + 1; j < rafts.Count; j++) Fend(rafts[i], rafts[j]);
            for (int i = 0; i < rafts.Count; i++) Publish(rafts[i]);
        }

        /// <summary>Fits a plane through the water (or sand) under the cells and lets the hull settle onto it without bouncing.</summary>
        void Float(Raft r)
        {
            float depth = WorldGen.Depth(r.Centre.X, r.Centre.Z), shore = OceanWaves.ShoreFactor(depth);
            bool near = depth < 1.2f + r.Reach; // close enough inshore that some cell might touch bottom
            float sin = MathF.Sin(r.Yaw), cos = MathF.Cos(r.Yaw);

            // Who and what is aboard, and where: a raft leans towards its cargo.
            float load = r.BuiltMass, leanX = 0, leanZ = 0;
            for (int i = 0; i < active.Count; i++)
            {
                var p = active[i];
                if (p.OnRaft != r.S.Id || !p.Alive) continue;
                float m = RaftBuilding.ApeMass + p.Inv.Weight; var local = r.S.ToLocal(p.Head) - r.Local;
                load += m; leanX += m * local.X; leanZ += m * local.Z; r.QuietUntil = Now;
            }
            foreach (var kv in State.Structures)
            {
                var s = kv.Value; if (s.RaftId != r.S.Id) continue;
                float m = StructureTable.Get(s.Kind).Mass; leanX += m * (s.Position.X - r.Local.X); leanZ += m * (s.Position.Z - r.Local.Z);
            }
            r.Load01 = load / MathF.Max(1, r.Capacity); r.Mass = r.HullMass + load;
            float free = RaftBuilding.Freeboard(r.Load01);

            int cells = r.S.Cells.Count, n = 0, aground = 0; float half = cells < 4 ? 0.62f : 0;
            float sy = 0, sxx = 0, szz = 0, sxz = 0, sxy = 0, szy = 0;
            foreach (var kv in r.S.Cells)
            {
                var c = kv.Key.LocalCentre - r.Local;
                for (int k = 0; k < (half > 0 ? 4 : 1); k++)
                {
                    float lx = c.X + ((k & 1) == 0 ? -half : half), lz = c.Z + ((k & 2) == 0 ? -half : half);
                    float x = lx * cos + lz * sin, z = lz * cos - lx * sin; // world offsets from Centre
                    float y = sea.Height(r.Centre.X + x, r.Centre.Z + z, shore) + free; for (int j = 0; j < swellCount; j++) y += swells[j].At(r.Centre.X + x, r.Centre.Z + z);
                    if (near)
                    {
                        float sand = WorldGen.Height(r.Centre.X + x, r.Centre.Z + z) + Tuning.DeckThickness;
                        if (sand > y) { y = sand; aground++; }
                    }
                    n++; sy += y; sxx += x * x; szz += z * z; sxz += x * z; sxy += x * y; szy += z * y;
                }
            }
            r.Grounded = (float)aground / n;
            float mean = sy / n;
            // Offsets sum to zero, so the normal equations reduce to a 2 x 2; the small ridge keeps a one-wide raft sane.
            float ridge = 0.05f * n; sxx += ridge; szz += ridge;
            float det = sxx * szz - sxz * sxz, bx = det > 1e-6f ? (sxy * szz - szy * sxz) / det : 0, bz = det > 1e-6f ? (szy * sxx - sxy * sxz) / det : 0;
            // Lean from the load, turned into world axes.
            float tipX = Math.Clamp(leanX / MathF.Max(1, r.StiffX), -0.22f, 0.22f), tipZ = Math.Clamp(leanZ / MathF.Max(1, r.StiffZ), -0.22f, 0.22f);
            bx -= tipX * cos + tipZ * sin; bz -= tipZ * cos - tipX * sin;
            bx = Math.Clamp(bx, -0.6f, 0.6f); bz = Math.Clamp(bz, -0.6f, 0.6f);

            // Bigger rafts answer more slowly.
            float w = 5.2f / (1 + 0.05f * r.Reach), t = 4.6f / (1 + 0.10f * r.Reach);
            Spring(ref r.Heave, ref r.HeaveRate, mean, w); Spring(ref r.SlopeX, ref r.RateX, bx, t); Spring(ref r.SlopeZ, ref r.RateZ, bz, t);
        }

        /// <summary>Critically damped, solved exactly so it is stable at any step.</summary>
        void Spring(ref float x, ref float v, float target, float w)
        {
            float e = MathF.Exp(-w * dt), d = x - target, k = (v + w * d) * dt;
            v = (v - w * k) * e; x = target + (d + k) * e;
        }

        void Drive(Raft r)
        {
            var forward = r.Forward; var force = Vector3.Zero; float torque = 0;
            float sailSet = 0, rudder = 0; int masts = 0, rudders = 0; bool anchored = false;
            var wind = new Vector3(MathF.Sin(State.WindHeading), 0, MathF.Cos(State.WindHeading)) * State.WindSpeed;
            foreach (var kv in State.Structures)
            {
                var s = kv.Value; if (s.RaftId != r.S.Id) continue;
                if (s.Kind == StructureKind.Rudder) { rudder += s.ValueA; rudders++; }
                else if (s.Kind == StructureKind.Anchor) anchored |= s.Active;
                else if (s.Kind == StructureKind.Mast)
                {
                    masts++; sailSet += s.ValueA;
                    if (s.ValueA <= 0.01f) continue;
                    var heading = SimMath.SafeNormalize(SimMath.Flat(Vector3.Transform(Vector3.Transform(Vector3.UnitZ, s.Rotation), r.S.Rotation)), forward);
                    var apparent = wind - r.Vel; float speed = MathF.Min(13, apparent.Length());
                    if (speed < 0.2f) continue;
                    apparent = Vector3.Normalize(apparent);
                    float push = 28f * speed * MathF.Sqrt(speed) * s.ValueA;
                    force += heading * (push * SailPull(Vector3.Dot(heading, apparent))) + apparent * (push * 0.10f);
                    // Left alone, a sail turns the raft downwind. That is what a rudder is for.
                    torque += (apparent.X * heading.Z - apparent.Z * heading.X) * push * 0.10f * r.Reach;
                }
            }
            r.S.SailSet = masts > 0 ? sailSet / masts : 0; r.S.Rudder = rudders > 0 ? rudder / rudders : 0;
            if (anchored && !r.S.AnchorDown) r.AnchorAt = r.Centre;
            r.S.AnchorDown = anchored;

            var drift = WorldGen.Current(r.Centre.X, r.Centre.Z); var water = new Vector3(drift.X, 0, drift.Y) * MathF.Max(0, 1 - 1.6f * r.Grounded);
            var slip = r.Vel - water; float v = slip.Length(), drag = 0.18f + 0.10f * v;
            // Square logs mind going sideways more than forwards, once there is a sail to need that.
            var along = forward * Vector3.Dot(slip, forward); var across = slip - along;
            var accel = force / r.Mass - (along + across * (masts > 0 ? 2.4f : 1.2f)) * drag;
            accel -= r.Vel * (5f * r.Grounded);
            if (r.Grounded > 0.15f)
            {
                // Beached: the slope eases it back towards the water unless it is properly up on the sand.
                var n = WorldGen.Normal(r.Centre.X, r.Centre.Z); accel += new Vector3(n.X, 0, n.Z) * (3.5f * (1 - r.Grounded));
            }
            if (anchored)
            {
                bool holds = WorldGen.Depth(r.Centre.X, r.Centre.Z) < 45;
                var pull = SimMath.Flat(r.AnchorAt - r.Centre); float d = pull.Length();
                if (holds && d > 1.2f) accel += pull / d * MathF.Min(6, (d - 1.2f) * 1.6f);
                accel -= r.Vel * (holds ? 1.8f : 1.1f);
                if (!holds) r.AnchorAt = r.Centre; // too deep to bite: it only slows the drift
            }
            r.Vel += SimMath.ClampLength(accel, 30) * dt;
            r.Vel = SimMath.ClampLength(r.Vel, 12);
            if (r.Grounded > 0.6f && r.Vel.LengthSquared() < 0.02f) r.Vel = Vector3.Zero;

            float inertia = r.Mass * (0.3f + 0.42f * r.Reach * r.Reach);
            float way = Vector3.Dot(slip, forward);
            r.YawRate += torque / inertia * dt + r.S.Rudder * way * 0.62f / (1 + 0.12f * r.S.Cells.Count) * dt;
            r.YawRate *= MathF.Max(0, 1 - (0.9f + 3 * r.Grounded + (anchored ? 1 : 0)) * dt);
            r.YawRate = Math.Clamp(r.YawRate, -1.6f, 1.6f);
            r.Yaw = SimMath.WrapAngle(r.Yaw + r.YawRate * dt);

            var next = r.Centre + r.Vel * dt;
            // Cliffs and boulders: stop the part of the motion that runs into rock higher than the deck.
            if (WorldGen.Depth(next.X, next.Z) < 2.5f + r.Reach)
            {
                var ahead = SimMath.SafeNormalize(r.Vel, forward);
                float hx = next.X + ahead.X * r.Reach * 0.8f, hz = next.Z + ahead.Z * r.Reach * 0.8f;
                if (WorldGen.Height(hx, hz) > r.Heave + 0.15f)
                {
                    var n = WorldGen.Normal(hx, hz); var push = SimMath.SafeNormalize(new Vector3(n.X, 0, n.Z), -ahead);
                    float into = Vector3.Dot(r.Vel, push);
                    if (into < 0) { r.Vel -= push * (into * 1.25f); next = r.Centre + r.Vel * dt; }
                }
            }
            r.Centre = new Vector3(next.X, r.Heave, next.Z);
        }

        /// <summary>How well a sail pulls, by how far the wind is from dead astern (1) to dead ahead (-1).</summary>
        static float SailPull(float c)
        {
            if (c > 0.5f) return 1f - 0.25f * (c - 0.5f) / 0.5f;    // running: a little slower than reaching
            if (c > -0.2f) return 0.8f + 0.2f * (c + 0.2f) / 0.7f;  // reaching
            if (c > -0.75f) return 0.8f * (c + 0.75f) / 0.55f;      // beating
            return -0.06f;                                          // in irons
        }

        /// <summary>Two rafts leaning on each other.</summary>
        void Fend(Raft a, Raft b)
        {
            float reach = a.Reach + b.Reach + 0.2f;
            if (SimMath.FlatDistanceSquared(a.Centre, b.Centre) > reach * reach) return;
            var push = Vector3.Zero; var at = Vector3.Zero; int hits = 0;
            foreach (var ca in a.S.Cells)
            {
                var wa = SimMath.Flat(a.S.ToWorld(ca.Key.LocalCentre));
                foreach (var cb in b.S.Cells)
                {
                    var d = wa - SimMath.Flat(b.S.ToWorld(cb.Key.LocalCentre)); float l = d.Length();
                    if (l >= 1.55f) continue;
                    push += (l > 1e-3f ? d / l : Vector3.UnitX) * (1.55f - l); at += wa - d * 0.5f; hits++;
                }
            }
            if (hits == 0) return;
            at /= hits; float depth = MathF.Min(0.6f, push.Length()); var n = SimMath.SafeNormalize(push, Vector3.UnitX);
            float ia = 1 / a.Mass, ib = 1 / b.Mass, share = ia / (ia + ib);
            a.Centre += n * (depth * 0.35f * share); b.Centre -= n * (depth * 0.35f * (1 - share));
            float closing = Vector3.Dot(a.Vel - b.Vel, n);
            float j = ((closing < 0 ? -1.2f * closing : 0) + depth * 0.8f) / (ia + ib);
            PushRaft(a, at, n * j); PushRaft(b, at, -n * j);
        }

        /// <summary>An impulse in newton seconds at a world point.</summary>
        static void PushRaft(Raft r, Vector3 at, Vector3 impulse)
        {
            impulse.Y = 0; r.Vel += impulse / r.Mass;
            var arm = SimMath.Flat(at - r.Centre);
            r.YawRate += (arm.Z * impulse.X - arm.X * impulse.Z) / (r.Mass * (0.3f + 0.42f * r.Reach * r.Reach));
        }

        static void Publish(Raft r)
        {
            r.S.Rotation = SimMath.Tilt(Vector3.Normalize(new Vector3(-r.SlopeX, 1, -r.SlopeZ))) * SimMath.Yaw(r.Yaw);
            r.S.Position = r.Centre - Vector3.Transform(r.Local, r.S.Rotation);
            r.S.AngularVelocity = new Vector3(-r.RateZ, r.YawRate, r.RateX);
            r.S.Velocity = new Vector3(r.Vel.X, r.HeaveRate, r.Vel.Z) + Vector3.Cross(r.S.AngularVelocity, r.S.Position - r.Centre);
        }

        // ------------------------------------------------------------------ damage

        /// <summary>Hurts one cell. True when it broke.</summary>
        bool DamageCell(Raft r, CellCoord cell, float amount, int monster, Vector3 point, Vector3 impulse)
        {
            if (!r.S.Cells.TryGetValue(cell, out var c)) return false;
            var def = CellTable.Get(c.Kind);
            c.Health01 = MathF.Max(0, c.Health01 - amount / def.MaxHealth);
            r.S.Cells[cell] = c;
            Emit(new GameEvent { Type = EventType.CellHit, A = r.S.Id, B = GameEvent.PackCell(cell), C = monster, F = c.Health01, P = point });
            if (c.Health01 > 0) { r.S.Version++; return false; }
            BreakCell(r, cell, impulse);
            return true;
        }

        void BreakCell(Raft r, CellCoord cell, Vector3 impulse)
        {
            var kind = r.S.Cells[cell].Kind; var at = r.S.ToWorld(cell.LocalCentre);
            // Whatever stood on it goes with it.
            StructureState doomed;
            while ((doomed = StructureOn(r.S.Id, cell)) != null) DestroyStructure(doomed, impulse);
            r.S.Cells.Remove(cell);
            Emit(new GameEvent { Type = EventType.CellDestroyed, A = r.S.Id, B = GameEvent.PackCell(cell), P = at, V = impulse, Seed = NewSeed() });
            SpawnLoose(new ItemStack(ItemId.Wood, 1), at + new Vector3(rng.Range(-.4f, .4f), 0.1f, rng.Range(-.4f, .4f)), SimMath.Yaw(rng.Range(0f, 6f)), impulse * 0.4f + new Vector3(0, 2, 0), 0);
            if (kind != CellKind.LogFloat) SpawnLoose(new ItemStack(ItemId.Plank, 2), at + new Vector3(rng.Range(-.4f, .4f), 0.1f, rng.Range(-.4f, .4f)), SimMath.Yaw(rng.Range(0f, 6f)), impulse * 0.5f + new Vector3(0, 2, 0), 0);
            RehomeItems(r);
            if (r.S.Cells.Count == 0) { SinkRaft(r); return; }
            SplitIfBroken(r);
            Measure(r);
        }

        StructureState StructureOn(int raft, CellCoord cell)
        {
            foreach (var kv in State.Structures) if (kv.Value.RaftId == raft && RaftBuilding.CellOf(kv.Value).Equals(cell)) return kv.Value;
            return null;
        }

        /// <summary>Pieces no longer joined to the biggest one drift off as rafts of their own, keeping their grid so nothing on them moves.</summary>
        void SplitIfBroken(Raft r)
        {
            var pieces = RaftBuilding.Pieces(r.S);
            for (int i = 1; i < pieces.Count; i++)
            {
                var s = new RaftState { Id = NewId(), Position = r.S.Position, Rotation = r.S.Rotation, Velocity = r.S.Velocity, AngularVelocity = r.S.AngularVelocity };
                var piece = new Raft(s) { Yaw = r.Yaw, YawRate = r.YawRate, SlopeX = r.SlopeX, SlopeZ = r.SlopeZ, Vel = r.Vel, QuietUntil = Now };
                foreach (var c in pieces[i]) { s.Cells[c] = r.S.Cells[c]; r.S.Cells.Remove(c); }
                State.Rafts[s.Id] = s; rafts.Add(piece);
                foreach (var kv in State.Structures)
                    if (kv.Value.RaftId == r.S.Id && s.Cells.ContainsKey(RaftBuilding.CellOf(kv.Value))) kv.Value.RaftId = s.Id;
                for (int k = 0; k < loose.Count; k++)
                {
                    var it = loose[k].S;
                    if (it.Frame == AnchorKind.Raft && it.FrameId == r.S.Id && s.Cells.ContainsKey(RaftBuilding.CellAt(it.Position))) it.FrameId = s.Id;
                }
                for (int k = 0; k < active.Count; k++)
                    if (active[k].OnRaft == r.S.Id && s.Cells.ContainsKey(RaftBuilding.CellAt(s.ToLocal(active[k].Head)))) active[k].OnRaft = s.Id;
                Measure(piece);
                // A little shove so the halves visibly part.
                var away = SimMath.SafeNormalize(SimMath.Flat(piece.Centre - r.Centre), Vector3.UnitX);
                piece.Vel += away * 0.5f; r.Vel -= away * (0.5f * piece.Mass / MathF.Max(piece.Mass, r.Mass));
                Emit(new GameEvent { Type = EventType.RaftSplit, A = r.S.Id, B = s.Id });
            }
        }

        void SinkRaft(Raft r)
        {
            StructureState left = null;
            do
            {
                left = null;
                foreach (var kv in State.Structures) if (kv.Value.RaftId == r.S.Id) { left = kv.Value; break; }
                if (left != null) DestroyStructure(left, Vector3.Zero);
            } while (left != null);
            r.S.Cells.Clear(); RehomeItems(r);
            State.Rafts.Remove(r.S.Id); rafts.Remove(r);
        }
    }
}
