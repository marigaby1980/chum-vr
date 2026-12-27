using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // The clock every swimmer hears, and the director behind it: he calls a pack in while the clock runs and orders every
    // attack for a set moment, so the first bite can neither come early nor fail to come.
    public sealed partial class ServerWorld
    {
        readonly WaterMap water = new WaterMap();

        struct Blood { public Vector3 At; public double Until; public byte Owner; }
        readonly List<Blood> blood = new List<Blood>(32);

        void TickHunt()
        {
            for (int i = blood.Count - 1; i >= 0; i--) if (blood[i].Until <= Now) blood.RemoveAt(i);
            for (int i = 0; i < active.Count; i++) RunClock(active[i]);
            for (int i = 0; i < active.Count; i++) Direct(active[i]);
        }

        // ------------------------------------------------------------------ the clock

        void RunClock(Player p)
        {
            if (!p.Alive) return;
            var s = p.S;
            MakeNoise(p);
            if (s.GrabbedBy != 0) { s.HuntMeter = MathF.Max(1, s.HuntMeter); SetPhase(p, HuntPhase.Swarm); return; }
            if (p.Reachable)
            {
                p.LastWater = p.Body; p.OutOfReachSince = 0;
                p.Window = WindowFor(p); p.Lured = BaitNear(p.Body);
                if (!p.Lured) s.HuntMeter = MathF.Min(SimTuning.MeterMax, s.HuntMeter + dt / p.Window);
                if (s.HuntMeter < 1) p.FullAt = -1; else if (p.FullAt < 0) p.FullAt = Now;
                SetPhase(p, s.HuntMeter >= 1 ? HuntPhase.Swarm : s.HuntMeter >= SimTuning.MeterClosing ? HuntPhase.Closing : s.HuntMeter >= SimTuning.MeterNoticed ? HuntPhase.Noticed : HuntPhase.Splash);
                return;
            }
            if (Hopping(p)) return; // in the air between two strokes: the clock holds its breath
            if (p.OutOfReachSince == 0) p.OutOfReachSince = Now;
            p.Lured = false;
            s.HuntMeter = MathF.Max(0, MathF.Min(1, s.HuntMeter) - dt / Tuning.WindowRecoverSeconds * (p.Wet ? SimTuning.WadeRecover : 1));
            if (s.HuntMeter < 1) p.FullAt = -1;
            if (s.HuntMeter <= 0) p.PartyCalled = false;
            SetPhase(p, s.HuntMeter > 0 ? HuntPhase.Cooling : HuntPhase.Safe);
        }

        /// <summary>Seconds from first touch to first bite for this swimmer, here and now.</summary>
        float WindowFor(Player p)
        {
            float w = Tuning.SafeWindowSeconds;
            if (p.S.Bleeding > 0) w *= Tuning.WindowBleedingFactor;
            if (State.IsNight) w *= Tuning.WindowNightFactor;
            if (p.Depth > Tuning.ShelfDepth) w *= Tuning.WindowDeepFactor;
            for (int i = 0; i < blood.Count; i++)
                if (blood[i].Owner != p.Id && Vector3.DistanceSquared(blood[i].At, p.Body) < SimTuning.BloodRadius * SimTuning.BloodRadius) { w *= SimTuning.BloodCloudFactor; break; }
            return MathF.Max(Tuning.WindowFloor, w);
        }

        /// <summary>Out of the water for a moment only: jumping, not gone.</summary>
        bool Hopping(Player p) => !p.Wet && p.OnRaft == 0 && p.S.HuntMeter > 0 && p.Depth > Tuning.SafeWadeDepth && Now - p.DrySince < SimTuning.HopSeconds;

        /// <summary>Can something with teeth get at this body right now?</summary>
        bool Exposed(Player p) => p.Alive && p.S.GrabbedBy == 0 && (p.Reachable || (Hopping(p) && p.Body.Y - p.Surface < SimTuning.HopReach));

        void SetPhase(Player p, HuntPhase phase)
        {
            if (p.S.Hunt == phase) return;
            p.S.Hunt = phase;
            Emit(new GameEvent { Type = EventType.HuntPhaseChanged, A = p.Id, B = (int)phase });
        }

        // ------------------------------------------------------------------ noises and smells

        /// <summary>Everything near enough turns its head.</summary>
        void HearSplash(Vector3 at, float size, Player by)
        {
            float loud = Math.Clamp(MathF.Sqrt(MathF.Max(0, size)), 0.3f, 1.5f);
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i]; float range = m.Def.SplashRange * loud;
                if (Idle(m) && Vector3.DistanceSquared(m.S.Position, at) < range * range) Attend(m, at, 4);
            }
        }

        /// <summary>A cloud in the water. Idle animals within smelling distance come for a look.</summary>
        void SpillBlood(Vector3 at, float seconds, byte owner = 0)
        {
            bool known = false;
            for (int i = 0; i < blood.Count && !known; i++)
            {
                var b = blood[i];
                if (b.Owner != owner || Vector3.DistanceSquared(b.At, at) > 9) continue;
                b.Until = Math.Max(b.Until, Now + seconds); blood[i] = b; known = true;
            }
            if (!known)
            {
                if (blood.Count >= 32) blood.RemoveAt(0);
                blood.Add(new Blood { At = at, Until = Now + seconds, Owner = owner });
            }
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (Idle(m) && m.S.Action != MonsterAction.Investigate && Vector3.DistanceSquared(m.S.Position, at) < m.Def.SmellRange * m.Def.SmellRange) Attend(m, at, 6);
            }
        }

        /// <summary>Shouting next to the sea brings things to listen.</summary>
        void MakeNoise(Player p)
        {
            if (p.S.Loudness < Tuning.VoiceNoiseThreshold || Now < p.NextNoise) return;
            p.NextNoise = Now + 1.5;
            var h = p.Head; var shore = h; bool near = p.Depth > Tuning.SafeWadeDepth;
            for (int k = 0; k < 12 && !near; k++)
            {
                float a = k * (MathF.PI / 6), d = k % 2 == 0 ? SimTuning.VoiceShore * 0.5f : SimTuning.VoiceShore;
                shore = new Vector3(h.X + MathF.Sin(a) * d, -1, h.Z + MathF.Cos(a) * d);
                near = water.Depth(shore.X, shore.Z) > Tuning.SafeWadeDepth;
            }
            if (!near) return;
            float range = SimTuning.VoiceEarshot * (0.6f + p.S.Loudness);
            for (int i = 0; i < monsters.Count; i++) if (Idle(monsters[i]) && Vector3.DistanceSquared(monsters[i].S.Position, shore) < range * range) Attend(monsters[i], shore, 6);
        }

        void Attend(Monster m, Vector3 at, float seconds)
        { m.Point = at; m.Until = Now + seconds + Vector3.Distance(m.S.Position, at) / 5; SetAction(m, MonsterAction.Investigate); }

        /// <summary>The pack fights over the pieces for a while.</summary>
        void MournedBySwarm(Player p, Vector3 at)
        {
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m.Prey != p.Id || m.Dead) continue;
                bool alive = m.S.Action != MonsterAction.Stagger && m.S.Action != MonsterAction.Flee && !m.Airborne;
                Dismiss(m);
                if (alive && p.Wet) { m.Point = at; m.Until = Now + SimTuning.MournSeconds * rng.Range(0.8f, 1.2f); SetAction(m, MonsterAction.Feed); }
            }
        }

        // ------------------------------------------------------------------ the director

        void Direct(Player p)
        {
            if (!Exposed(p)) { p.Orders = 0; return; }
            if (p.Lured) { p.Orders = 0; return; }
            float meter = p.S.HuntMeter;
            if (meter < SimTuning.MeterNoticed) return; // so far they only heard something
            Recruit(p);
            double full = meter >= 1 ? Now : Now + (1 - meter) * p.Window;
            if (p.Orders == 0) p.NextBiteAt = full + 0.05;
            for (int guard = 0; guard < 3; guard++)
            {
                var m = BestAttacker(p, out float needs, out var side);
                if (m == null || Now + needs < p.NextBiteAt) return;
                m.Attacking = true; m.Landed = false; m.DueAt = Math.Max(p.NextBiteAt, Now + needs); SetAction(m, MonsterAction.Rush, true);
                p.LastBiteFrom = side; p.Orders++;
                p.NextBiteAt = m.DueAt + Tuning.SwarmBiteInterval * rng.Range(0.85f, 1.15f);
            }
        }

        /// <summary>Of those near enough to make it in time, the one furthest round from where the last bite came from.</summary>
        Monster BestAttacker(Player p, out float needs, out Vector3 side)
        {
            Monster best = null; needs = 0; side = default; float bestScore = float.MaxValue;
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m.Prey != p.Id || m.Attacking || Now < m.ReadyAt || m.S.Action != MonsterAction.Circle || m.Airborne) continue;
                if (p.Depth < m.Need + 0.15f || SimMath.FlatDistanceSquared(m.S.Position, p.Body) > SimTuning.AttackFrom * SimTuning.AttackFrom) continue;
                float t = TimeToBite(m, p); var from = SimMath.SafeNormalize(SimMath.Flat(m.S.Position - p.Body), -m.Dir);
                float late = MathF.Max(0, (float)(Now + t - Math.Max(p.NextBiteAt, Now))), score = late * 2.2f + t * 0.15f + 0.9f * Vector3.Dot(from, p.LastBiteFrom);
                if (score < bestScore) { bestScore = score; best = m; needs = t; side = from; }
            }
            return best;
        }

        /// <summary>Seconds this animal needs from where it is until its jaws meet in the swimmer.</summary>
        float TimeToBite(Monster m, Player p)
        {
            var to = p.Body - m.S.Position; float d = to.Length(), way = d;
            if (d > 4 && !water.Clear(m.S.Position, p.Body, m.Need)) { FindWays(p); way = Math.Clamp(p.Paths.Length(m.S.Position), d, d * 4 + 20); }
            float turn = d > 0.1f ? MathF.Acos(Math.Clamp(Vector3.Dot(m.Dir, to / d), -1f, 1f)) : 0;
            float v0 = MathF.Max(1, m.Speed), v1 = m.Def.RushSpeed, a = m.Def.Acceleration, run = MathF.Max(0, way - m.Def.HeadLength * m.S.Scale - m.Def.BiteReach * 0.4f);
            float gather = (v1 * v1 - v0 * v0) / (2 * a);
            float t = run < gather ? (MathF.Sqrt(v0 * v0 + 2 * a * run) - v0) / a : (v1 - v0) / a + (run - gather) / v1;
            return MathF.Max(t + turn / (m.Def.TurnRate * RunTurn) * 0.7f, m.Def.BiteHitTime) + 0.1f;
        }

        const float RunTurn = 2.4f; // animals on an attack run throw themselves into turns

        void FindWays(Player p)
        {
            if (Now - p.Paths.BuiltAt < 2.5 && SimMath.FlatDistanceSquared(p.Paths.Centre, p.Body) < 2.2f * 2.2f) return;
            p.Paths.Build(water, p.Body, 0.98f, Now);
        }

        // ------------------------------------------------------------------ calling the pack

        void Recruit(Player p)
        {
            if (Now < p.NextRecruit) return;
            p.NextRecruit = Now + 0.35;
            int have = 0, hunters = 0, swimmers = 0; bool big = false;
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m.Dead || m.S.Action == MonsterAction.Flee || m.SendingOff) continue;
                if (m.S.Kind == MonsterKind.Ripjaw) { hunters++; if (m.Prey == p.Id) have++; } else if (m.Prey == p.Id) big = true;
            }
            for (int i = 0; i < active.Count; i++) if (Exposed(active[i]) && active[i].S.HuntMeter >= SimTuning.MeterNoticed) swimmers++;
            int want = Math.Clamp(hunters / Math.Max(1, swimmers), SimTuning.PartyMin, SimTuning.PartyMax);
            float left = MathF.Max(0, 1 - p.S.HuntMeter) * p.Window;

            while (have < want)
            {
                Monster best = null; float bestWay = 10 + MathF.Max(0, left - SimTuning.RingSeconds) * SimTuning.ArriveSpeedMax * 0.85f; // in time for a turn or two round the ring
                for (int i = 0; i < monsters.Count; i++)
                {
                    var m = monsters[i];
                    if (m.S.Kind != MonsterKind.Ripjaw || !Available(m)) continue;
                    float way = SimMath.FlatDistance(m.S.Position, p.Body);
                    if (way >= bestWay) continue;
                    if (way > 5 && !water.Clear(m.S.Position, p.Body, m.Need)) { FindWays(p); way = MathF.Max(way, p.Paths.Length(m.S.Position)); }
                    if (way < bestWay) { bestWay = way; best = m; }
                }
                if (best == null) break;
                Enlist(best, p); have++;
            }
            if (!big) CallHookmaw(p, left);
            if (have > 0 && !p.PartyCalled && have >= want) { p.PartyCalled = true; p.NextReinforce = Now + SimTuning.ReinforceSeconds; }
            if (have >= want || Config.Quiet || (p.PartyCalled && Now < p.NextReinforce)) return;
            FromTheDark(p, p.PartyCalled && have > 0 ? 1 : want - have, left);
            p.PartyCalled = true; p.NextReinforce = Now + SimTuning.ReinforceSeconds;
        }

        void CallHookmaw(Player p, float left)
        {
            if (p.S.HuntMeter < 0.35f) return;
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m.S.Kind != MonsterKind.Hookmaw || !Available(m) || p.Depth < m.Need + 0.4f) continue;
                if (SimMath.FlatDistance(m.S.Position, p.Body) < 18 + left * m.Def.RushSpeed * 0.6f && water.Clear(m.S.Position, p.Body, m.Need)) { Enlist(m, p); return; }
            }
        }

        /// <summary>
        /// Nobody close enough: a few come in at the edge of sight, somewhere with a way through to the swimmer. Animals nobody
        /// can see give up their place for them, so the sea does not fill up.
        /// </summary>
        void FromTheDark(Player p, int count, float left)
        {
            FindWays(p);
            float far = Math.Clamp(8 + left * SimTuning.ArriveSpeedMax * 0.7f, 26, 35), best = float.MinValue; int spot = -1;
            for (int i = 0; i < WaterPaths.Cells; i++)
            {
                float way = p.Paths.LengthAt(i);
                if (way > far || way < 10) continue;
                var at = p.Paths.PointAt(i);
                float score = MathF.Min(NearestPlayer(at), SimTuning.Unseen + 1) * 3 + MathF.Min(water.Depth(at.X, at.Z), 14) * 0.6f + rng.Next01() * 9;
                if (score > best && !NearHull(at, 2)) { best = score; spot = i; }
            }
            if (spot < 0) { p.NextRecruit = Now + 0.2; return; }
            var from = p.Paths.PointAt(spot); var pack = NewPack(MonsterKind.Ripjaw, from);
            for (int k = 0; k < count; k++)
            {
                RetireFarthest();
                var at = from;
                for (int t = 0; t < 6; t++)
                {
                    float a = rng.Range(0f, 6.2832f), d = rng.Range(0.8f, 3.5f); var q = from + new Vector3(MathF.Sin(a) * d, 0, MathF.Cos(a) * d);
                    if (water.Depth(q.X, q.Z) > 1.2f && NearestPlayer(q) > MathF.Min(SimTuning.Unseen, NearestPlayer(from) - 1) && !NearHull(q, 1)) { at = q; break; }
                }
                float depth = WorldGen.Depth(at.X, at.Z);
                at.Y = -MathF.Max(0.4f, MathF.Min(depth - 0.6f, rng.Range(4f, 9f)));
                var m = SpawnMonster(MonsterKind.Ripjaw, at, SimMath.SafeNormalize(SimMath.Flat(p.Body - at), Vector3.UnitZ), rng.Range(0.88f, 1.12f));
                m.Pack = pack; m.Speed = 6;
                Enlist(m, p);
            }
        }

        void Enlist(Monster m, Player p)
        {
            m.Prey = p.Id; m.S.TargetPlayer = p.Id; m.Attacking = false; m.BoredAt = 0; m.ReadyAt = Now; m.Until = 0; m.RaftTarget = 0; m.S.TargetRaft = 0;
            int slot = 0; for (int i = 0; i < monsters.Count; i++) if (monsters[i] != m && monsters[i].Prey == p.Id) slot++;
            m.Slot = slot; m.Spin = (p.Id + p.S.Deaths & 1) == 0 ? 1 : -1;
            // They fan out on the way in, so that they turn up on all sides: straight on, then one to each hand, further round each time.
            var off = m.S.Position - p.Body; m.Bearing = MathF.Atan2(off.X, off.Z) + (slot % 2 == 0 ? 1 : -1) * ((slot + 1) / 2) * 1.05f;
            SetAction(m, MonsterAction.Circle);
        }

        /// <summary>Sends an animal back to its own business.</summary>
        void Dismiss(Monster m)
        {
            m.Prey = 0; m.S.TargetPlayer = 0; m.Attacking = false; m.BoredAt = 0; m.Boarding = false; m.FinDepth = m.Radius * 1.4f; m.Until = 0;
            if (m.S.Action != MonsterAction.Stagger && m.S.Action != MonsterAction.Flee && !m.Dead && !m.Airborne) SetAction(m, MonsterAction.Cruise);
        }

        float NearestPlayer(Vector3 at)
        { float d = float.MaxValue; for (int i = 0; i < active.Count; i++) d = MathF.Min(d, SimMath.FlatDistanceSquared(active[i].Head, at)); return d == float.MaxValue ? 10000 : MathF.Sqrt(d); }

        bool NearHull(Vector3 at, float margin)
        { for (int i = 0; i < rafts.Count; i++) if (SimMath.FlatDistance(rafts[i].Centre, at) < rafts[i].Reach + margin) return true; return false; }
    }
}
