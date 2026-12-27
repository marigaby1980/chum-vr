using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // The Leviathan: calls from the deep, circles, rams, wraps itself round a raft and squeezes. One at a time, and it leaves again.
    public sealed partial class ServerWorld
    {
        double atSea;                       // seconds somebody has been out at sea since the last visit
        float leviathanHealth01 = 1;        // it remembers what was done to it
        int leviathan;                      // id while it is here
        readonly List<CellCoord> squeezed = new List<CellCoord>(Tuning.MaxCellsPerRaft);

        static bool GillsLit(Monster m) => m.S.Action == MonsterAction.Rush || m.S.Action == MonsterAction.Bite || m.S.Action == MonsterAction.Coil || m.S.Action == MonsterAction.RamRaft;

        void WatchForLeviathan()
        {
            if (leviathan != 0 || Config.Quiet) return;
            Player far = null; bool lost = false;
            for (int i = 0; i < active.Count; i++)
            {
                var p = active[i];
                if (!p.Alive) continue;
                float r2 = p.Head.X * p.Head.X + p.Head.Z * p.Head.Z;
                if (r2 < SimTuning.AtSeaRadius * SimTuning.AtSeaRadius || water.Depth(p.Head.X, p.Head.Z) < 12) continue;
                if (far == null || r2 > far.Head.X * far.Head.X + far.Head.Z * far.Head.Z) far = p;
                lost |= r2 > Tuning.WorldRadius * Tuning.WorldRadius;
            }
            if (far == null) return;
            atSea += dt;
            if (atSea < SimTuning.LeviathanEvery && !lost) return;
            SummonLeviathan(far.Head);
        }

        void SummonLeviathan(Vector3 near)
        {
            for (int t = 0; t < 24; t++)
            {
                float a = rng.Range(0f, 6.2832f), d = rng.Range(85f, 115f); var at = new Vector3(near.X + MathF.Sin(a) * d, 0, near.Z + MathF.Cos(a) * d);
                float depth = water.Depth(at.X, at.Z);
                if (depth < 24 || !water.Clear(at, near, 11)) continue;
                at.Y = -MathF.Min(depth - 4, 26);
                var m = SpawnMonster(MonsterKind.Leviathan, at, SimMath.SafeNormalize(SimMath.Flat(near - at), Vector3.UnitZ), 1);
                m.Health = m.Def.Health * leviathanHealth01; m.S.Health01 = leviathanHealth01; m.S.Rage01 = 1 - leviathanHealth01;
                m.Until = Now + SimTuning.LeviathanStays; m.Stage = 0; m.StageUntil = Now + 9; leviathan = m.S.Id; atSea = 0;
                SetAction(m, MonsterAction.Investigate);
                Emit(new GameEvent { Type = EventType.MonsterRoar, A = m.S.Id, F = 1 });
                return;
            }
        }

        void LeviathanDied() { leviathan = 0; leviathanHealth01 = 1; atSea = -SimTuning.LeviathanAfterKill; }

        void LeviathanLeaves(Monster m)
        {
            m.SendingOff = true; m.RaftTarget = 0; m.S.TargetRaft = 0; m.Boarding = false; m.S.TargetPlayer = 0; SetAction(m, MonsterAction.Cruise);
            leviathanHealth01 = MathF.Min(1, m.S.Health01 + SimTuning.LeviathanHeals);
        }

        void ThinkLeviathan(Monster m)
        {
            if (m.SendingOff)
            {
                var out_ = SimMath.SafeNormalize(SimMath.Flat(m.S.Position), m.Dir); out_.Y = m.S.Position.Y > -25 ? -0.5f : 0;
                Swim(m, out_, m.Def.CruiseSpeed * 2);
                if (NearestPlayer(m.S.Position) > 130 || m.S.Position.Y < -45) { m.Gone = true; leviathan = 0; atSea = 0; }
                return;
            }
            var prey = LeviathanPrey(m, out var raft);
            bool outside = prey != null && SimMath.Flat(prey.Head).LengthSquared() > Tuning.WorldRadius * Tuning.WorldRadius;
            if (prey == null)
            {
                // Somebody leaps high out of the water, or a smaller mouth has got hold of him: it waits, on its way, for what comes down again.
                if (m.Hungry == 0) m.Hungry = Now;
                if (Now - m.Hungry > SimTuning.LeviathanSearches) { LeviathanLeaves(m); return; }
                if (m.S.Action == MonsterAction.Rush || m.S.Action == MonsterAction.Bite || m.S.Action == MonsterAction.RamRaft || m.S.Action == MonsterAction.Coil) { m.Boarding = false; Rest(m, 5); }
                m.S.TargetPlayer = 0; m.S.TargetRaft = 0; var on = SimMath.SafeNormalize(SimMath.Flat(m.Dir), Vector3.UnitZ); on.Y = Math.Clamp((-6 - m.S.Position.Y) * 0.1f, -0.4f, 0.4f); Swim(m, on, m.Def.CruiseSpeed); return;
            }
            m.Hungry = 0;
            if (Now >= m.Until && !outside && m.S.Action != MonsterAction.Coil) { LeviathanLeaves(m); return; }
            m.S.TargetPlayer = prey.Id; m.S.TargetRaft = raft?.S.Id ?? 0;
            var centre = raft != null ? raft.Centre : SimMath.Flat(prey.Body); float reach = raft?.Reach ?? 1;

            switch (m.S.Action)
            {
                case MonsterAction.RamRaft:
                    if (raft != null && !Ram(m, raft, m.Def.RaftBite, 2600)) return;
                    m.Boarding = false; Rest(m, 9); return;
                case MonsterAction.Coil: Squeeze(m, raft); return;
                case MonsterAction.Rush: case MonsterAction.Bite: SwallowWhole(m, prey); return;
            }

            // Circling: first deep and wide, then with its back out of the water.
            if (Now >= m.StageUntil)
            {
                if (raft == null || Exposed(prey)) { if (Exposed(prey) && prey.S.HuntMeter >= 1 && prey.Depth > m.Need + 1) { m.Landed = false; m.StageUntil = Now + 9; SetAction(m, MonsterAction.Rush); Emit(new GameEvent { Type = EventType.MonsterRoar, A = m.S.Id, F = 1 }); return; } }
                else if (water.Depth(centre.X, centre.Z) > m.Need + 2)
                {
                    m.HurtWhileHolding = 0; m.Stage = 0;
                    if (rng.Chance(0.5f) || !AimAtHull(m, raft)) { m.StageUntil = Now + 14; m.Count = 0; SetAction(m, MonsterAction.Coil); }
                    else { m.StageUntil = Now + 7; SetAction(m, MonsterAction.RamRaft); }
                    Emit(new GameEvent { Type = EventType.MonsterRoar, A = m.S.Id, F = 1 });
                    return;
                }
                m.StageUntil = Now + 3;
            }
            var off = SimMath.Flat(m.S.Position - centre); float dist = off.Length(), ring = reach + 19; var outward = SimMath.SafeNormalize(off, Vector3.UnitX); var along = new Vector3(outward.Z, 0, -outward.X) * m.Spin;
            // Nobody is struck by something they have not seen coming: on its way it always has the whole round, back out of the water, still before it.
            if (dist > ring * 1.7f) { m.StageUntil = Math.Max(m.StageUntil, Now + SimTuning.LeviathanShows); var to = centre - m.S.Position; to.Y = MathF.Max(-14, -dist * 0.3f) - m.S.Position.Y; Swim(m, to, m.Def.CruiseSpeed * 2.4f); return; }
            var ahead = m.S.Position + along * 12;
            if (water.Depth(ahead.X, ahead.Z) < m.Need + 1 && Now > m.ThinkAt) { m.Spin = -m.Spin; m.ThinkAt = Now + 5; }
            m.FinDepth = m.Radius * 0.8f; SetAction(m, MonsterAction.Circle);
            float wave = -3.4f + 2.2f * MathF.Sin((float)(Now % 1000) * 0.9f); // porpoising, so that its back comes out in arches
            var dir = along + outward * Math.Clamp((ring - dist) * 0.12f, -0.8f, 0.8f); dir.Y = Math.Clamp((wave - m.S.Position.Y) * 0.3f, -0.5f, 0.5f);
            Swim(m, dir, m.Def.CruiseSpeed * 1.8f, 1.2f);
        }

        void Rest(Monster m, float seconds) { m.Stage = 0; m.FinDepth = m.Radius * 1.4f; m.StageUntil = Now + seconds * rng.Range(0.8f, 1.3f); if (!m.Dead) SetAction(m, MonsterAction.Circle, true); }

        /// <summary>Whoever is furthest out, on a raft or in the water.</summary>
        Player LeviathanPrey(Monster m, out Raft raft)
        {
            Player best = null; raft = null; float score = float.MaxValue;
            for (int i = 0; i < active.Count; i++)
            {
                var p = active[i];
                if (!p.Alive || (p.OnRaft == 0 && !Exposed(p))) continue;
                float d = SimMath.FlatDistance(p.Head, m.S.Position);
                if (d > 190 || water.Depth(p.Head.X, p.Head.Z) < m.Need) continue;
                if (p.Id == m.S.TargetPlayer) d *= 0.6f;
                if (Exposed(p) && p.S.HuntMeter >= 1) d *= 0.5f;
                if (d < score) { score = d; best = p; }
            }
            if (best != null && best.OnRaft != 0) raft = FindRaft(best.OnRaft);
            return best;
        }

        /// <summary>Straight at a swimmer whose time is up, mouth open.</summary>
        void SwallowWhole(Monster m, Player p)
        {
            var to = p.Body - m.Jaws; float d = to.Length(); m.FinDepth = m.Radius * 0.4f; m.Horizon = MathF.Max(1, d); m.Boarding = true;
            if (m.S.Action == MonsterAction.Rush)
            {
                Swim(m, to, m.Def.RushSpeed, 2);
                if (d < m.Def.BiteReach * 0.4f + m.Speed * m.Def.BiteHitTime) { m.Landed = false; SetAction(m, MonsterAction.Bite); }
                else if (Now >= m.StageUntil || !Exposed(p)) { m.Boarding = false; Rest(m, 5); }
                return;
            }
            float t = (float)(Now - m.S.ActionStart);
            Swim(m, m.Landed ? m.Dir + new Vector3(0, -0.4f, 0) : to, m.Def.RushSpeed * 0.8f, 2);
            if (!m.Landed && t >= m.Def.BiteHitTime)
            {
                m.Landed = true;
                for (int i = 0; i < active.Count; i++)
                {
                    var v = active[i];
                    if (!Exposed(v) || v.S.HuntMeter < 1 || Vector3.Distance(m.Jaws, v.Body) > m.Def.BiteReach) continue;
                    Emit(new GameEvent { Type = EventType.Swallowed, A = v.Id, B = m.S.Id });
                    Die(v, DeathCause.Leviathan, m.S.Id, m.Dir * 8);
                }
            }
            if (t >= m.Def.BiteSeconds) { m.Boarding = false; Rest(m, 7); }
        }

        /// <summary>Round and round the hull until it is wrapped, then the squeeze: every cell the body touches cracks.</summary>
        void Squeeze(Monster m, Raft r)
        {
            if (r == null || m.HurtWhileHolding >= SimTuning.HurtToUncoil || Now >= m.StageUntil)
            {
                bool hurt = m.HurtWhileHolding >= SimTuning.HurtToUncoil; m.Boarding = false;
                if (hurt) { Emit(new GameEvent { Type = EventType.MonsterRoar, A = m.S.Id, F = 1 }); m.Outward = new Vector3(m.Dir.Z, -0.6f, -m.Dir.X); m.Until = Math.Max(m.Until, Now + 1.6); }
                Rest(m, hurt ? 14 : 10); return;
            }
            var off = SimMath.Flat(m.S.Position - r.Centre); float dist = off.Length(), ring = r.Reach + m.Radius + 0.5f; var outward = SimMath.SafeNormalize(off, Vector3.UnitX); var along = new Vector3(outward.Z, 0, -outward.X) * m.Spin;
            m.Boarding = true; m.FinDepth = m.Radius * 0.5f; m.Avoid = Vector3.Zero; m.Horizon = 2;
            var dir = along + outward * Math.Clamp((ring - dist) * 0.35f, -1.2f, 0.8f); dir.Y = Math.Clamp((-1.2f - m.S.Position.Y) * 0.4f, -0.6f, 0.6f);
            Swim(m, dir, dist > ring * 2 ? m.Def.RushSpeed * 0.8f : 7.5f, 2.6f);
            if (m.Stage == 0)
            {
                // Count the time spent close in; once it has gone most of the way round, it tightens.
                if (dist < ring + 2.5f) m.Count++;
                if (m.Count * dt * m.Speed < 2 * MathF.PI * ring * 0.8f) return;
                m.Stage = 1; m.StageUntil = Now + SimTuning.CoilSeconds; m.ThinkAt = Now;
            }
            if (Now < m.ThinkAt) return;
            m.ThinkAt = Now + 0.5; float reach = m.Radius + Tuning.CellSize * 0.75f + 0.5f; squeezed.Clear();
            foreach (var kv in r.S.Cells)
            {
                var at = r.S.ToWorld(kv.Key.LocalCentre);
                for (float z = 0; z < m.Def.TailLength; z += 1.4f)
                    if (SimMath.FlatDistanceSquared(m.Trail.At(m.S.Position, z, out _), at) < reach * reach) { squeezed.Add(kv.Key); break; }
            }
            PushRaft(r, r.Centre + outward * r.Reach, along * (r.Mass * 0.5f));
            for (int i = 0; i < squeezed.Count; i++) if (r.S.Cells.ContainsKey(squeezed[i])) DamageCell(r, squeezed[i], m.Def.CoilDamage * 0.5f, m.S.Id, r.S.ToWorld(squeezed[i].LocalCentre), outward * 2);
        }
    }
}
