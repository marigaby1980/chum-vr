using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // How animals move. Heads turn at a limited rate and the body follows the exact path, so nothing here may ever jump.
    public sealed partial class ServerWorld
    {
        sealed class Monster
        {
            public double Hungry; // Leviathan: since when it has had nobody to go for, 0 while it has
            public readonly MonsterState S;
            public readonly MonsterDef Def;
            public readonly SwimTrail Trail;
            public float Health;
            public readonly float[] PartDamage = new float[10];

            // Motion.
            public Vector3 Dir = Vector3.UnitZ;     // unit; where the snout points
            public float Speed, Roll;
            public Vector3 Shove;                   // drift added by ropes, blasts and currents, m/s
            public Vector3 Avoid;                   // push from neighbours, rebuilt every tick
            public float DepthHere = 100;
            public float FinDepth;                  // how far under the surface the head stays; smaller shows more fin
            public bool Airborne;
            public bool Boarding;                   // allowed to touch a hull (it is attacking one)

            // Mind.
            public int Pack;
            public byte Prey;                       // the swimmer (or raft passenger) this one is working on
            public int Slot;                        // place in the ring around the prey
            public float Bearing;                   // side of the prey it means to arrive on
            public bool Attacking;                  // on a run the director ordered
            public double DueAt;                    // when that bite should land
            public byte Victim; public bool Landed; public LimbFlags Wants;
            public double ReadyAt;                  // may be sent in again from here on
            public double Until;                    // end of the current scripted action
            public double ThinkAt;
            public Vector3 Point;                   // where it is heading on its own business
            public int RaftTarget; public CellCoord CellTarget; public Vector3 Outward;
            public double BoredAt;
            public int Stage; public double StageUntil; public int Count; public bool Ready;
            public float Struggle, HurtWhileHolding;
            public Vector3 Offset;                  // place within the pack
            public double Born, HurtAt = -1000; public byte HurtBy;
            public float ButcherWork;
            public int Meals;                       // bites taken out of this carcass by others
            public bool SendingOff;                 // leaving for good; removed once out of sight
            public bool Gone;                       // to be removed at the end of the tick
            public int Spin = 1;                    // which way round it circles
            public Vector3 Air;                     // velocity while out of the water
            public float Horizon = 1000;            // no point in feeling for obstacles beyond what it is about to bite
            public int FoodItem, FoodBody;          // bait or carcass it is feeding on
            public byte Corpse;                     // the dead ape it is tearing at

            public Monster(MonsterDef def, int id, Vector3 at, Vector3 dir, float scale)
            {
                Def = def; Dir = dir; Health = def.Health * scale; Speed = def.CruiseSpeed;
                S = new MonsterState { Id = id, Kind = def.Kind, Position = at, Rotation = SimMath.Look(dir), Scale = scale };
                Trail = SwimTrail.Of(def, scale);
                Trail.Reset(at, dir);
                FinDepth = Radius * 1.4f;
            }

            public float Radius => Def.BodyRadius * S.Scale;
            public float Need => Def.MinDepth * S.Scale;
            public Vector3 Jaws => S.Position + Dir * (Def.HeadLength * 0.85f * S.Scale);
            public bool Dead => S.Action == MonsterAction.Dying || S.Action == MonsterAction.Carcass;
            public bool MouthOpen => S.Action == MonsterAction.Rush || S.Action == MonsterAction.Bite || S.Action == MonsterAction.RamRaft || S.Action == MonsterAction.Breach || S.Action == MonsterAction.Feed || S.Action == MonsterAction.Coil;
        }

        readonly List<Monster> monsters = new List<Monster>(48); // ascending id

        Monster FindMonster(int id)
        { for (int i = 0; i < monsters.Count; i++) if (monsters[i].S.Id == id) return monsters[i]; return null; }

        void SetAction(Monster m, MonsterAction a, bool restart = false)
        {
            if (m.S.Action == a && !restart) return;
            m.S.Action = a; m.S.ActionStart = Now;
        }

        // ------------------------------------------------------------------ swimming

        /// <summary>Swims one tick towards wantDir. turnScale over 1 is for animals throwing themselves into a turn.</summary>
        void Swim(Monster m, Vector3 wantDir, float wantSpeed, float turnScale = 1)
        {
            var pos = m.S.Position; float r = m.Radius;
            wantDir = SimMath.SafeNormalize(wantDir + m.Avoid, m.Dir);
            if (!m.Airborne) { wantDir = AvoidGround(m, wantDir); if (!m.Boarding) wantDir = AvoidRafts(m, wantDir); }

            float limp = (m.S.HasLost(MonsterPart.Tail) ? 0.6f : 1) * (m.S.HasLost(MonsterPart.FinLeft) || m.S.HasLost(MonsterPart.FinRight) ? 0.85f : 1);
            float rate = m.Def.TurnRate * turnScale * Math.Clamp(1.3f - 0.45f * m.Speed / m.Def.RushSpeed, 0.8f, 1.3f) * (m.S.HasLost(MonsterPart.FinLeft) || m.S.HasLost(MonsterPart.FinRight) ? 0.7f : 1);
            var before = m.Dir;
            const float steepest = 0.82f; // about 55 degrees; steeper than that a long body folds up
            if (MathF.Abs(wantDir.Y) > steepest)
            {
                var level = SimMath.SafeNormalize(SimMath.Flat(wantDir), SimMath.SafeNormalize(SimMath.Flat(m.Dir), Vector3.UnitZ));
                wantDir = level * MathF.Sqrt(1 - steepest * steepest) + new Vector3(0, MathF.Sign(wantDir.Y) * steepest, 0);
            }
            m.Dir = SimMath.RotateTowards(m.Dir, wantDir, rate * dt);
            wantSpeed *= limp;
            m.Speed = SimMath.Approach(m.Speed, wantSpeed, (wantSpeed > m.Speed ? m.Def.Acceleration : m.Def.Acceleration * 1.4f) * dt);

            var next = pos + (m.Dir * m.Speed + m.Shove) * dt;
            m.Shove *= MathF.Max(0, 1 - 2.2f * dt);
            Constrain(m, pos, ref next, r);
            Settle(m, pos, next, before);
        }

        void Settle(Monster m, Vector3 pos, Vector3 next, Vector3 before)
        {
            m.S.Velocity = (next - pos) / dt; m.S.Position = next;
            // Lean into turns.
            float turn = SimMath.WrapAngle(MathF.Atan2(m.Dir.X, m.Dir.Z) - MathF.Atan2(before.X, before.Z)) / dt;
            float lean = Math.Clamp(-turn * 0.16f, -0.7f, 0.7f);
            m.Roll += (lean - m.Roll) * MathF.Min(1, 5 * dt);
            m.S.Rotation = SimMath.Look(m.Dir, m.Roll);
            m.Trail.Follow(m.S, dt);
        }

        /// <summary>Turns away from water too shallow to swim in and noses up before the sea bed does it the hard way.</summary>
        static Vector3 AvoidGround(Monster m, Vector3 want)
        {
            var pos = m.S.Position; var flat = SimMath.Flat(want); float fl = flat.Length();
            if (fl < 0.05f) return want;
            flat /= fl;
            float ahead = MathF.Min(m.Horizon, 0.8f + m.Def.HeadLength * m.S.Scale + m.Speed * 0.5f), need = m.Need + (m.Horizon < 100 ? 0.02f : 0.15f + m.Radius * 0.3f);
            float depth = WorldGen.Depth(pos.X + flat.X * ahead, pos.Z + flat.Z * ahead);
            if (depth < need && m.DepthHere < 60)
            {
                // Feel for the nearest way round, trying the side it is already turning to first.
                float side = m.Dir.Z * flat.X - m.Dir.X * flat.Z >= 0 ? 1 : -1; bool found = false;
                for (int k = 1; k <= 4 && !found; k++)
                    for (int s = 0; s < 2 && !found; s++)
                    {
                        float a = (s == 0 ? side : -side) * k * 0.7f, ca = MathF.Cos(a), sa = MathF.Sin(a);
                        var f = new Vector3(flat.X * ca + flat.Z * sa, 0, flat.Z * ca - flat.X * sa);
                        float d = WorldGen.Depth(pos.X + f.X * ahead, pos.Z + f.Z * ahead);
                        if (d >= need) { flat = f; depth = d; found = true; }
                    }
                if (!found) return want;
                want = flat * fl + new Vector3(0, want.Y, 0);
            }
            float floor = -depth + m.Radius + 0.2f, reach = pos.Y + want.Y / MathF.Max(0.2f, fl) * ahead;
            if (reach < floor) want.Y = MathF.Min(1.2f, (floor - pos.Y) / ahead) * MathF.Max(0.2f, fl);
            return SimMath.SafeNormalize(want, m.Dir);
        }

        /// <summary>Dives under a hull in the way, or goes round it when there is no room below.</summary>
        Vector3 AvoidRafts(Monster m, Vector3 want)
        {
            if (m.S.Position.Y < -6 - m.Radius) return want;
            var pos = m.S.Position;
            for (int i = 0; i < rafts.Count; i++)
            {
                var r = rafts[i];
                float ahead = MathF.Min(m.Horizon, 1.2f + m.Def.HeadLength * m.S.Scale + m.Speed * 0.45f), near = r.Reach + ahead + m.Radius + 1;
                if (SimMath.FlatDistanceSquared(r.Centre, pos) > near * near) continue;
                var flat = SimMath.SafeNormalize(SimMath.Flat(want), m.Dir); float margin = m.Radius + 0.3f;
                bool hit = RaftBuilding.OverDeck(r.S, r.S.ToLocal(pos + flat * ahead), margin) || RaftBuilding.OverDeck(r.S, r.S.ToLocal(pos + flat * (ahead * 0.5f)), margin) || RaftBuilding.OverDeck(r.S, r.S.ToLocal(pos), margin);
                if (!hit) continue;
                float below = r.S.Position.Y - Tuning.DeckThickness - m.Radius - 0.35f;
                if (pos.Y <= below) { if (want.Y > 0) want.Y = 0; continue; }
                if (m.DepthHere > -below + m.Radius + 0.3f) want = flat * 0.75f + new Vector3(0, -Math.Clamp((pos.Y - below) / MathF.Max(1, ahead * 0.6f), 0.2f, 1.1f), 0);
                else
                {
                    var away = SimMath.SafeNormalize(SimMath.Flat(pos - r.Centre), flat); var along = new Vector3(away.Z, 0, -away.X);
                    if (Vector3.Dot(along, m.Dir) < 0) along = -along;
                    want = along + away * 0.5f;
                }
            }
            return SimMath.SafeNormalize(want, m.Dir);
        }

        /// <summary>The hard limits: never into the ground, a hull or the air. Small corrections only; steering does the real work.</summary>
        void Constrain(Monster m, Vector3 pos, ref Vector3 next, float r)
        {
            float depth = WorldGen.Depth(next.X, next.Z), step = SimMath.FlatDistance(pos, next);
            bool wall = !m.Airborne && (depth < m.Need && depth < m.DepthHere || -depth + r > pos.Y + 1.3f * step + 0.12f && depth < m.DepthHere);
            if (wall)
            {
                // Slide along the contour instead of going up it.
                var g = new Vector3(WorldGen.Depth(pos.X + 0.6f, pos.Z) - WorldGen.Depth(pos.X - 0.6f, pos.Z), 0, WorldGen.Depth(pos.X, pos.Z + 0.6f) - WorldGen.Depth(pos.X, pos.Z - 0.6f));
                g = SimMath.SafeNormalize(g, -SimMath.Flat(m.Dir));
                var move = SimMath.Flat(next - pos); float into = Vector3.Dot(move, g);
                if (into < 0) move -= g * into;
                move += g * (0.8f * dt);
                next = new Vector3(pos.X + move.X, next.Y, pos.Z + move.Z);
                m.Dir = SimMath.RotateTowards(m.Dir, SimMath.SafeNormalize(move + g * 0.02f, g), 5f * dt); m.Speed *= MathF.Max(0, 1 - 2 * dt);
                depth = WorldGen.Depth(next.X, next.Z);
            }
            m.DepthHere = depth;
            float floor = -depth + r;
            if (!m.Airborne)
            {
                float top = next.Y > -5 - r ? sea.Height(next.X, next.Z, OceanWaves.ShoreFactor(depth)) - m.FinDepth : 1e6f;
                if (floor > top) floor = top = (floor + top) * 0.5f;
                if (next.Y > top) next.Y = MathF.Max(top, next.Y - (3 + m.Speed) * dt);
            }
            if (next.Y < floor) next.Y = MathF.Min(floor, MathF.Max(next.Y, pos.Y) + (3 + m.Speed * 1.3f) * dt);

            for (int i = 0; i < rafts.Count; i++)
            {
                var raft = rafts[i].S; float near = rafts[i].Reach + r + 1;
                if (SimMath.FlatDistanceSquared(rafts[i].Centre, next) > near * near) continue;
                float margin = r * 0.85f; var local = raft.ToLocal(next); float under = -(Tuning.DeckThickness + r);
                if (local.Y < under || local.Y > 2.5f || !RaftBuilding.OverDeck(raft, local, margin)) continue;
                var was = raft.ToLocal(pos);
                if (was.Y < under + 0.25f || RaftBuilding.OverDeck(raft, was, margin)) { local.Y = MathF.Max(under, local.Y - (2.5f + m.Speed) * dt); if (was.Y < under + 0.25f) local.Y = under; }
                else
                {
                    // Came in from the side: keep whichever part of the move runs along the hull.
                    var x = new Vector3(local.X, local.Y, was.Z); var z = new Vector3(was.X, local.Y, local.Z);
                    local = !RaftBuilding.OverDeck(raft, x, margin) ? x : !RaftBuilding.OverDeck(raft, z, margin) ? z : new Vector3(was.X, local.Y, was.Z);
                    local.Y -= 1.5f * dt; m.Speed *= MathF.Max(0, 1 - 3 * dt);
                }
                next = raft.ToWorld(local);
            }
        }

        /// <summary>Personal space, worked out for everybody before anyone moves.</summary>
        void KeepApart()
        {
            for (int i = 0; i < monsters.Count; i++) monsters[i].Avoid = Vector3.Zero;
            for (int i = 0; i < monsters.Count; i++)
            {
                var a = monsters[i];
                if (a.Airborne) continue;
                for (int j = i + 1; j < monsters.Count; j++)
                {
                    var b = monsters[j];
                    if (b.Airborne) continue;
                    float touch = a.Radius + b.Radius + 0.2f, care = touch * 2.2f + (a.Def.Kind == b.Def.Kind ? 0 : 1.5f);
                    float reach = care + (b.Def.Length + a.Def.Length) * 0.6f;
                    if (Vector3.DistanceSquared(a.S.Position, b.S.Position) > reach * reach) continue;
                    Nudge(a, b, b.S.Position, touch, care, true);
                    // Also mind the other one's flank, not just its nose.
                    Nudge(a, b, b.Trail.Roughly(b.S.Position, b.Def.TailLength * b.S.Scale * 0.35f), touch, care, false);
                    Nudge(b, a, a.Trail.Roughly(a.S.Position, a.Def.TailLength * a.S.Scale * 0.35f), touch, care, false);
                }
            }
        }

        void Nudge(Monster a, Monster b, Vector3 at, float touch, float care, bool both)
        {
            var d = a.S.Position - at; float l = d.Length();
            if (l >= care || l < 1e-4f) { if (l < 1e-4f) a.Avoid += new Vector3(0, 1, 0.3f); return; }
            d /= l; float push = 1 - l / care; push = push * push * 2.2f;
            // The big one does not step aside for the small one.
            float shareA = b.Radius / (a.Radius + b.Radius), shareB = 1 - shareA;
            if (!a.Dead) a.Avoid += d * (push * shareA * 2);
            if (both && !b.Dead) b.Avoid -= d * (push * shareB * 2);
            if (l < touch)
            {
                float fix = MathF.Min(1.6f, (touch - l) * 5);
                if (!a.Dead) a.Shove += d * (fix * shareA); if (both && !b.Dead) b.Shove -= d * (fix * shareB);
            }
        }

        // ------------------------------------------------------------------ being hit

        /// <summary>
        /// First part of the animal a sphere of this radius touches on its way from a to b. bind is the point in bind-pose space.
        /// Small parts win over the trunk they sit on, provided they are near where the thing went in.
        /// </summary>
        bool HitTest(Monster m, Vector3 a, Vector3 b, float radius, out MonsterPart part, out Vector3 bind, out Vector3 world)
        {
            part = MonsterPart.Body; bind = world = default;
            float scale = m.S.Scale, reach = m.Def.Length * scale + radius + 1;
            if (SimMath.SegmentDistanceSquared(m.S.Position, a, b, out _) > reach * reach) return false;
            var ab = b - a; float len = ab.Length(); var dir = len > 1e-5f ? ab / len : m.Dir;
            float first = float.MaxValue;
            for (int i = 0; i < m.Def.Parts.Length; i++)
            {
                float t = Entry(m, m.Def.Parts[i], a, dir, len, radius);
                if (t < first) first = t;
            }
            if (first == float.MaxValue) return false;
            for (int i = 0; i < m.Def.Parts.Length; i++)
            {
                var ps = m.Def.Parts[i];
                if (m.S.HasLost(ps.Part)) continue;
                if (ps.Part == MonsterPart.MouthInside && (!m.MouthOpen || Vector3.Dot(dir, m.Dir) > -0.25f)) continue;
                float t = Entry(m, ps, a, dir, len + ps.Radius * scale + 0.3f, radius);
                if (t > first + ps.Radius * scale + 0.25f * m.Radius) continue;
                part = ps.Part; world = a + dir * MathF.Min(t, len); bind = MonsterBody.ToBind(m.S, m.Trail, world, ps.Centre.Z);
                return true;
            }
            return false;
        }

        static float Entry(Monster m, in PartSphere ps, Vector3 a, Vector3 dir, float len, float radius)
        {
            var c = MonsterBody.ToWorld(m.S, m.Trail, ps.Centre); float r = ps.Radius * m.S.Scale + radius;
            var d = c - a; float along = Vector3.Dot(d, dir), off2 = d.LengthSquared() - along * along;
            if (off2 > r * r) return float.MaxValue;
            float t = along - MathF.Sqrt(r * r - off2);
            if (t < 0) t = d.LengthSquared() <= r * r ? 0 : float.MaxValue;
            return t <= len ? t : float.MaxValue;
        }
    }
}
