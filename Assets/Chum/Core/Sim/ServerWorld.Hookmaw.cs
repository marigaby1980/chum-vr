using System;
using System.Numerics;

namespace Chum.Core
{
    // The Hookmaw: takes a swimmer in its jaws and dives, batters rafts, and leaps along the side to pluck somebody off the edge.
    public sealed partial class ServerWorld
    {
        // ------------------------------------------------------------------ in its jaws

        void Grab(Monster m, Player p)
        {
            LetGoOf(p);
            p.S.GrabbedBy = m.S.Id; p.HeldSince = Now; p.NextShake = Now; p.S.Pose.FrameRaft = 0;
            m.Victim = p.Id; m.Struggle = 0; m.HurtWhileHolding = 0; m.Attacking = false; m.Boarding = false; m.RaftTarget = 0; m.S.TargetRaft = 0;
            m.Prey = p.Id; m.S.TargetPlayer = p.Id;
            if (!m.Airborne) SetAction(m, MonsterAction.GrabHold, true);
            Emit(new GameEvent { Type = EventType.PlayerGrabbed, A = p.Id, B = m.S.Id });
        }

        /// <summary>Down and round, shaking, until it swallows or is made to let go.</summary>
        void Hold(Monster m)
        {
            var p = Find(m.Victim);
            if (p == null || !p.Alive || p.S.GrabbedBy != m.S.Id) { m.Victim = 0; Dismiss(m); Wander(m); return; }
            if (m.S.Action != MonsterAction.GrabHold) SetAction(m, MonsterAction.GrabHold, true);
            if (m.Struggle >= SimTuning.ShakesToFree || m.HurtWhileHolding >= SimTuning.HurtToFree)
            {
                ReleaseFromJaws(p, true);
                m.Until = Now + 1.2; m.ReadyAt = Now + 4; m.Outward = new Vector3(m.Dir.Z, -0.5f, -m.Dir.X); SetAction(m, MonsterAction.Stagger, true);
                return;
            }
            float t = (float)(Now - p.HeldSince); var side = new Vector3(m.Dir.Z, 0, -m.Dir.X);
            float wantY = -MathF.Min(m.DepthHere - m.Radius - 0.5f, 7);
            var dir = m.Dir + side * (0.5f * m.Spin + 0.8f * MathF.Sin(t * 9)); dir.Y = Math.Clamp((wantY - m.S.Position.Y) * 0.25f, -0.7f, 0.5f);
            Swim(m, dir, 5, 2);
            if (Hurt(p, m.Def.HoldDamage * (1 - BiteArmour(p)) * dt, DeathCause.Hookmaw, m.S.Id, m.Dir * 5)) return;
            if (t < m.Def.SwallowSeconds) return;
            Emit(new GameEvent { Type = EventType.Swallowed, A = p.Id, B = m.S.Id });
            Die(p, DeathCause.Hookmaw, m.S.Id, m.Dir * 5, true);
        }

        /// <summary>The body goes where the jaws go.</summary>
        void Carry(Monster m)
        {
            var p = Find(m.Victim);
            if (p == null || p.S.GrabbedBy != m.S.Id) return;
            ref var s = ref p.S.Pose; var l = s.HandL - s.Head; var r = s.HandR - s.Head;
            s.Head = m.Jaws + new Vector3(0, SimTuning.BodyBelowHead, 0); s.HandL = s.Head + SimMath.ClampLength(l, 0.9f); s.HandR = s.Head + SimMath.ClampLength(r, 0.9f);
            s.Velocity = m.S.Velocity; s.FrameRaft = 0; p.PoseAt = Now;
        }

        /// <summary>Opens the jaws. alive: the player is let go and swims on; otherwise there is nothing left to let go of.</summary>
        void ReleaseFromJaws(Player p, bool alive)
        {
            var m = FindMonster(p.S.GrabbedBy);
            p.S.GrabbedBy = 0;
            if (m != null) { m.Victim = 0; m.Attacking = false; if (m.S.Action == MonsterAction.GrabHold) SetAction(m, MonsterAction.Circle); }
            if (!alive || !p.Alive) return;
            // The client was being carried; let it pick up from here instead of where it last stood.
            var pose = p.S.Pose; MoveBody(p, pose.Head); p.S.Pose.HeadRot = pose.HeadRot; p.S.Pose.HandL = pose.HandL; p.S.Pose.HandR = pose.HandR; p.TeleportUntil = Now + 1.5;
            Emit(new GameEvent { Type = EventType.PlayerReleased, A = p.Id, B = m?.S.Id ?? 0 });
        }

        void ShakeFree(Player p, float strength)
        {
            var m = FindMonster(p.S.GrabbedBy);
            if (m == null || Now < p.NextShake) return;
            p.NextShake = Now + SimTuning.ShakeInterval; m.Struggle += Math.Clamp(strength, 0, 1);
        }

        // ------------------------------------------------------------------ rafts

        /// <summary>Rolls the dice now and then on a crewed raft in deep enough water.</summary>
        bool LooksForRaft(Monster m)
        {
            if (Now < m.ReadyAt) return false;
            m.ReadyAt = Now + rng.Range(3f, 6f);
            for (int i = 0; i < rafts.Count; i++)
            {
                var r = rafts[i];
                if (Now < r.PeaceUntil || r.S.Cells.Count == 0 || !Crewed(r) || SimMath.FlatDistance(m.S.Position, r.Centre) > 95) continue;
                if (water.Depth(r.Centre.X, r.Centre.Z) < m.Need + 2 || !water.Clear(m.S.Position, r.Centre, m.Need)) continue;
                r.PeaceUntil = Now + SimTuning.RaidPause; // one at a time, and not again for a while
                m.RaftTarget = r.S.Id; m.S.TargetRaft = r.S.Id; m.Count = 0; m.Until = Now + rng.Range(0.8f, 1.3f) * SimTuning.RaidEvery;
                SetAction(m, MonsterAction.Circle);
                Emit(new GameEvent { Type = EventType.MonsterRoar, A = m.S.Id, F = 0.45f });
                return true;
            }
            return false;
        }

        bool Crewed(Raft r) { for (int i = 0; i < active.Count; i++) if (active[i].Alive && active[i].OnRaft == r.S.Id) return true; return false; }

        void EndRaid(Monster m)
        {
            var r = FindRaft(m.RaftTarget); if (r != null) r.PeaceUntil = Now + SimTuning.RaidPause;
            m.RaftTarget = 0; m.S.TargetRaft = 0; m.Boarding = false; m.Stage = 0; m.ReadyAt = Now + SimTuning.RaidPause * 0.6f; m.FinDepth = m.Radius * 1.4f; SetAction(m, MonsterAction.Cruise);
        }

        void Raid(Monster m)
        {
            var r = FindRaft(m.RaftTarget);
            if (r == null || m.Count >= SimTuning.RaidBites || water.Depth(r.Centre.X, r.Centre.Z) < m.Need + 0.8f || SimMath.FlatDistance(m.S.Position, r.Centre) > 110 || (!Crewed(r) && m.S.Action == MonsterAction.Circle))
            { EndRaid(m); Wander(m); return; }
            r.PeaceUntil = Math.Max(r.PeaceUntil, Now + 20);
            switch (m.S.Action)
            {
                case MonsterAction.RamRaft:
                    if (!Ram(m, r, m.Def.RaftBite, 700)) return;
                    if (m.Dead || m.S.Action != MonsterAction.RamRaft) return;
                    Regroup(m, r); return;
                case MonsterAction.Rush: LineUpLeap(m, r); return;
            }
            // Prowling: a wide circle with the lure showing in the deep.
            SetAction(m, MonsterAction.Circle);
            if (Now >= m.Until)
            {
                if (m.S.HasLost(MonsterPart.Tail) || !PickSnatch(m, r))
                {
                    if (!AimAtHull(m, r)) { EndRaid(m); Wander(m); return; }
                    m.Stage = 0; m.StageUntil = Now + 4; SetAction(m, MonsterAction.RamRaft);
                }
                Emit(new GameEvent { Type = EventType.MonsterRoar, A = m.S.Id, F = 0.7f });
                return;
            }
            var off = SimMath.Flat(m.S.Position - r.Centre); float dist = off.Length(), ring = r.Reach + 9; var outward = SimMath.SafeNormalize(off, Vector3.UnitX);
            if (dist > ring * 1.6f) { var to = r.Centre - m.S.Position; to.Y = -5 - m.S.Position.Y; Swim(m, to, m.Def.CruiseSpeed * 2.2f); return; }
            var along = new Vector3(outward.Z, 0, -outward.X) * m.Spin; var next = m.S.Position + along * 5;
            if (water.Depth(next.X, next.Z) < m.Need + 0.4f && Now > m.ThinkAt) { m.Spin = -m.Spin; m.ThinkAt = Now + 2; }
            var dir = along + outward * Math.Clamp((ring - dist) * 0.2f, -0.8f, 0.8f); dir.Y = Math.Clamp((-4 - m.S.Position.Y) * 0.3f, -0.5f, 0.5f);
            Swim(m, dir, m.Def.CruiseSpeed * 1.5f, 1.2f);
        }

        void Regroup(Monster m, Raft r)
        {
            m.Count++; m.Boarding = false; m.Stage = 0; m.FinDepth = m.Radius * 1.4f; SetAction(m, MonsterAction.Circle);
            m.Until = Now + SimTuning.RaidEvery * rng.Range(0.7f, 1.2f);
        }

        // ------------------------------------------------------------------ the leap

        /// <summary>Is somebody standing too close to an open edge with deep water along it? Then run up beside the raft and jump.</summary>
        bool PickSnatch(Monster m, Raft r)
        {
            if (!rng.Chance(0.6f)) return false;
            for (int i = 0; i < active.Count; i++)
            {
                var p = active[i];
                if (!p.Alive || p.OnRaft != r.S.Id || p.S.GrabbedBy != 0) continue;
                var local = r.S.ToLocal(p.Body); var cell = RaftBuilding.CellAt(local);
                if (RaftBuilding.EdgeDistance(r.S, local) > SimTuning.SnatchEdge) continue;
                for (int s = 0; s < 4; s++)
                {
                    var side = RaftBuilding.SideDirection(s); float past = Tuning.CellSize / 2 - Vector3.Dot(local - cell.LocalCentre, side);
                    if (past > SimTuning.SnatchEdge || r.S.Cells.ContainsKey(RaftBuilding.Side(cell, s))) continue;
                    m.Victim = 0; m.CellTarget = cell; m.Outward = side; m.S.TargetPlayer = p.Id;
                    var a = RunUp(m, r, out var along, out _); var b = a + along * 16;
                    if (!water.Clear(a, b, m.Need + 0.5f)) { m.Spin = -m.Spin; a = RunUp(m, r, out along, out _); b = a + along * 16; if (!water.Clear(a, b, m.Need + 0.5f)) continue; }
                    m.Stage = 0; m.StageUntil = Now + 6; SetAction(m, MonsterAction.Rush);
                    return true;
                }
            }
            return false;
        }

        const float LeapUp = 6.4f, LeapAlong = 6.6f;

        /// <summary>Start of the run: under water, outside the chosen edge, far enough back that the top of the leap comes level with the cell.</summary>
        Vector3 RunUp(Monster m, Raft r, out Vector3 along, out Vector3 edge)
        {
            var outward = SimMath.SafeNormalize(SimMath.Flat(Vector3.Transform(m.Outward, r.S.Rotation)), Vector3.UnitZ);
            along = new Vector3(outward.Z, 0, -outward.X) * m.Spin;
            edge = r.S.ToWorld(m.CellTarget.LocalCentre + m.Outward * (Tuning.CellSize / 2)) + outward * (m.Radius + 0.35f);
            return edge - along * 13 - new Vector3(0, 3.5f, 0);
        }

        void LineUpLeap(Monster m, Raft r)
        {
            if (!r.S.Cells.ContainsKey(m.CellTarget)) { Regroup(m, r); return; }
            var start = RunUp(m, r, out var along, out var edge); var pos = m.S.Position; m.Boarding = true;
            if (m.Stage == 0)
            {
                var to = start - pos;
                if (to.Length() > 3 && Now < m.StageUntil) { Swim(m, to, m.Def.RushSpeed * 0.65f, 1.6f); return; }
                m.Stage = 1; m.StageUntil = Now + 3.5;
            }
            // Where it has to break the surface for the top of the arc to pass the edge.
            var launch = edge - along * (LeapAlong * LeapUp / 9.81f); launch.Y = 0; var line = launch - pos;
            m.FinDepth = m.Radius * 0.5f; m.Horizon = 1.5f;
            Swim(m, line, m.Def.RushSpeed, RunTurn);
            float togo = Vector3.Dot(SimMath.Flat(line), along);
            if (togo < 1.2f && Vector3.Dot(m.Dir, along) > 0.5f && pos.Y > -2.6f) { var drift = SimMath.Flat(line) - along * togo; Leap(m, along * LeapAlong + SimMath.ClampLength(drift, 1.2f) + SimMath.Flat(r.S.Velocity) + new Vector3(0, LeapUp, 0)); m.Count++; m.Boarding = false; m.Stage = 0; m.Until = Now + SimTuning.RaidEvery; }
            else if (togo < -3 || Now > m.StageUntil) Regroup(m, r);
        }

        /// <summary>Whoever is still within reach of the jaws as it goes by comes along.</summary>
        void SnatchInPassing(Monster m)
        {
            for (int i = 0; i < active.Count; i++)
            {
                var p = active[i];
                if (!p.Alive || p.S.GrabbedBy != 0 || p.OnRaft == 0 || Vector3.DistanceSquared(m.Jaws, p.Body) > 2.0f * 2.0f) continue;
                float damage = m.Def.BiteDamage * 0.5f * (1 - BiteArmour(p)); // caught by the scruff, not square in the teeth
                Emit(new GameEvent { Type = EventType.PlayerBitten, A = p.Id, B = m.S.Id, F = damage, P = p.Body, V = m.Dir, Seed = NewSeed() });
                p.S.Bleeding = MathF.Min(SimTuning.BleedMax, p.S.Bleeding + SimTuning.BleedPerBite);
                if (!Hurt(p, damage, DeathCause.Hookmaw, m.S.Id, m.Dir * 5)) Grab(m, p);
                return;
            }
        }
    }
}
