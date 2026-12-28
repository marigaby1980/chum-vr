using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // Who is out there, where they roam, how a pack works a swimmer, and what it takes to kill one.
    public sealed partial class ServerWorld
    {
        /// <summary>A wandering point with a few animals keeping loosely around it.</summary>
        sealed class Pack
        {
            public int Id; public MonsterKind Kind; public Vector3 At, Goal; public double GoalUntil; public float Depth01 = 0.5f; public int Members = 1;
        }

        readonly List<Pack> packs = new List<Pack>(8);
        double nextCensus, nextRipjaw, nextHookmaw; int lastPack; bool populated;

        void TickMonsters()
        {
            if (Now >= nextCensus) { nextCensus = Now + 1; Census(); }
            WatchForLeviathan();
            for (int i = 0; i < packs.Count; i++) Roam(packs[i]);
            KeepApart();
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i]; m.Horizon = 1000;
                if (m.Dead) Drift(m); else if (m.Airborne) Fly(m); else Think(m);
                if (m.Victim != 0 && !m.Dead) Carry(m);
            }
            for (int i = monsters.Count - 1; i >= 0; i--) if (monsters[i].Gone) RemoveMonster(monsters[i]);
        }

        static bool Idle(Monster m) => m.Prey == 0 && m.RaftTarget == 0 && !m.SendingOff && !m.Airborne && (m.S.Action == MonsterAction.Cruise || m.S.Action == MonsterAction.Investigate);
        /// <summary>Idle, or only picking at scraps.</summary>
        static bool Available(Monster m) => Idle(m) || (m.S.Action == MonsterAction.Feed && m.Prey == 0 && m.FoodItem == 0 && !m.SendingOff);

        // ------------------------------------------------------------------ population

        Monster SpawnMonster(MonsterKind kind, Vector3 at, Vector3 dir, float scale)
        {
            var m = new Monster(MonsterTable.Get(kind), NewId(), at, dir, scale) { Born = Now };
            m.S.ActionStart = Now; m.DepthHere = WorldGen.Depth(at.X, at.Z);
            monsters.Add(m); State.Monsters[m.S.Id] = m.S;
            return m;
        }

        void RemoveMonster(Monster m)
        {
            if (m.Victim != 0) { var p = Find(m.Victim); if (p != null) ReleaseFromJaws(p, true); }
            DropEmbedded(m);
            monsters.Remove(m); State.Monsters.Remove(m.S.Id);
        }

        /// <summary>Takes the idle Ripjaw nobody can possibly see out of the world, so that another can turn up where it matters.</summary>
        void RetireFarthest()
        {
            Monster far = null; float best = 60;
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m.S.Kind != MonsterKind.Ripjaw || !Available(m) || m.S.Wounds.Count > 0) continue;
                float d = NearestPlayer(m.S.Position);
                if (d > best) { best = d; far = m; }
            }
            if (far != null) RemoveMonster(far);
        }

        int NewPack(MonsterKind kind, Vector3 at) { packs.Add(new Pack { Id = ++lastPack, Kind = kind, At = at, Goal = at, GoalUntil = 0 }); return lastPack; }
        Pack PackOf(Monster m) { for (int i = 0; i < packs.Count; i++) if (packs[i].Id == m.Pack) return packs[i]; return null; }

        /// <summary>Once a second: enough of everything, and nobody forgotten on the far side of the map.</summary>
        void Census()
        {
            int ripjaws = 0, hookmaws = 0, players = active.Count;
            for (int i = 0; i < packs.Count; i++) packs[i].Members = 0;
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m.Dead || m.SendingOff || m.S.Kind == MonsterKind.Leviathan) continue;
                if (m.S.Kind == MonsterKind.Ripjaw) ripjaws++; else hookmaws++;
                var k = PackOf(m); if (k != null) k.Members++;
                if (!Idle(m)) continue;
                float near = NearestPlayer(m.S.Position);
                if (near > SimTuning.ForgetDistance) { m.Gone = true; if (m.S.Kind == MonsterKind.Ripjaw) nextRipjaw = Math.Min(nextRipjaw, Now + 1); else nextHookmaw = Math.Min(nextHookmaw, Now + 1); }
            }
            for (int i = packs.Count - 1; i >= 0; i--) if (packs[i].Members == 0) packs.RemoveAt(i);
            if (players == 0) { populated = false; for (int i = 0; i < monsters.Count; i++) if (Idle(monsters[i])) monsters[i].Gone = true; return; }

            if (Config.Quiet) return;
            int want = SimTuning.RipjawsBase + SimTuning.RipjawsPerPlayer * players, big = Math.Min(SimTuning.HookmawsMax, (players + SimTuning.PlayersPerHookmaw - 1) / SimTuning.PlayersPerHookmaw);
            if (!populated)
            {
                populated = true;
                int missing = Math.Max(0, want - ripjaws), n = (missing + SimTuning.PackMax - 1) / SimTuning.PackMax;
                for (int i = 0; i < n; i++) BringPack(missing / n + (i < missing % n ? 1 : 0));
                for (int i = hookmaws; i < big; i++) BringHookmaw();
                nextRipjaw = Now + SimTuning.RespawnSeconds; nextHookmaw = Now + SimTuning.HookmawRespawnSeconds;
                return;
            }
            if (ripjaws >= want) nextRipjaw = Math.Max(nextRipjaw, Now + 2); // the wait starts when one is missing
            else if (Now >= nextRipjaw) { nextRipjaw = Now + SimTuning.RespawnSeconds; BringPack(Math.Min(want - ripjaws, SimTuning.PackMax)); }
            if (hookmaws < big && Now >= nextHookmaw) { nextHookmaw = Now + SimTuning.HookmawRespawnSeconds; BringHookmaw(); }
            for (int i = 0; i < monsters.Count && ripjaws > want + SimTuning.PartyMin; i++) if (monsters[i].S.Kind == MonsterKind.Ripjaw && Idle(monsters[i])) { monsters[i].SendingOff = true; ripjaws--; }
        }

        /// <summary>Somewhere in the open sea that nobody can see, but not too far from somebody.</summary>
        bool Offstage(float need, float near, float far, out Vector3 at)
        {
            at = default; bool found = false; float best = float.MaxValue;
            for (int t = 0; t < 40; t++)
            {
                var from = active.Count > 0 ? active[rng.Range(0, active.Count)].Head : Vector3.Zero;
                float a = rng.Range(0f, 6.2832f), d = rng.Range(near, far); var q = new Vector3(from.X + MathF.Sin(a) * d, 0, from.Z + MathF.Cos(a) * d);
                float depth = water.Depth(q.X, q.Z);
                if (depth < need || q.LengthSquared() > 900 * 900) continue;
                float score = MathF.Abs(NearestPlayer(q) - near) + rng.Range(0f, 20f);
                if (NearestPlayer(q) < near * 0.8f || score > best) continue;
                best = score; at = q; at.Y = -MathF.Min(depth * 0.6f, 14); found = true;
            }
            return found;
        }

        void BringPack(int count)
        {
            if (count <= 0 || !Offstage(4, 75, 150, out var at)) return;
            // Fill up a pack that has lost members rather than start a new one.
            int pack = 0; for (int i = 0; i < packs.Count; i++) if (packs[i].Kind == MonsterKind.Ripjaw && packs[i].Members < 5 && packs[i].Members + count <= SimTuning.PackMax + 1) { pack = packs[i].Id; packs[i].Members += count; break; }
            if (pack == 0) { pack = NewPack(MonsterKind.Ripjaw, at); packs[packs.Count - 1].Members = count; }
            var dir = SimMath.SafeNormalize(new Vector3(rng.Range(-1f, 1f), 0, rng.Range(-1f, 1f)), Vector3.UnitZ);
            for (int i = 0; i < count; i++)
            {
                var q = at + new Vector3(rng.Range(-4f, 4f), rng.Range(-1.5f, 1.5f), rng.Range(-4f, 4f));
                q.Y = MathF.Max(q.Y, 0.8f - WorldGen.Depth(q.X, q.Z));
                SpawnMonster(MonsterKind.Ripjaw, q, dir, rng.Range(0.85f, 1.15f)).Pack = pack;
            }
        }

        void BringHookmaw()
        {
            if (!Offstage(9, 90, 170, out var at)) return;
            var m = SpawnMonster(MonsterKind.Hookmaw, at, SimMath.SafeNormalize(new Vector3(rng.Range(-1f, 1f), 0, rng.Range(-1f, 1f)), Vector3.UnitZ), rng.Range(0.9f, 1.1f));
            m.Pack = NewPack(MonsterKind.Hookmaw, at);
        }

        // ------------------------------------------------------------------ roaming

        void Roam(Pack k)
        {
            if (Now >= k.GoalUntil || SimMath.FlatDistanceSquared(k.At, k.Goal) < 9)
            {
                bool big = k.Kind == MonsterKind.Hookmaw; float need = big ? 5 : 2.4f, best = float.MaxValue; var goal = k.At;
                float patrol = SimTuning.PatrolDistance * (State.IsNight ? 0.7f : 1) + (big ? 15 : 0);
                for (int t = 0; t < 10; t++)
                {
                    float a = rng.Range(0f, 6.2832f), d = rng.Range(15f, 60f); var q = new Vector3(k.At.X + MathF.Sin(a) * d, 0, k.At.Z + MathF.Cos(a) * d);
                    float depth = water.Depth(q.X, q.Z);
                    if (depth < need) continue;
                    float score = MathF.Abs(NearestPlayer(q) - patrol) + rng.Range(0f, 25f) + (big && depth < 8 ? 25 : 0);
                    if (score < best && water.Clear(k.At, q, need)) { best = score; goal = q; }
                }
                k.Goal = goal; k.GoalUntil = Now + 25; k.Depth01 = big ? rng.Range(0.55f, 0.85f) : rng.Range(0.12f, 0.75f);
            }
            var to = SimMath.Flat(k.Goal - k.At); float l = to.Length();
            if (l > 0.1f) k.At += to * (MathF.Min(l, MonsterTable.Get(k.Kind).CruiseSpeed * 0.9f * dt) / l);
        }

        void Wander(Monster m)
        {
            var k = PackOf(m); var pos = m.S.Position;
            if (k == null || SimMath.FlatDistanceSquared(k.At, pos) > 80 * 80 || (SimMath.FlatDistanceSquared(k.At, pos) > 35 * 35 && !water.Clear(pos, k.At, m.Need)))
            {
                // Lost the others, or there is an island in between.
                k = null;
                for (int i = 0; i < packs.Count && k == null; i++)
                    if (packs[i].Kind == m.S.Kind && m.S.Kind == MonsterKind.Ripjaw && packs[i].Members < SimTuning.PackMax && SimMath.FlatDistanceSquared(packs[i].At, pos) < 40 * 40 && water.Clear(pos, packs[i].At, m.Need)) k = packs[i];
                if (k == null) { m.Pack = NewPack(m.S.Kind, pos); k = packs[packs.Count - 1]; } else { m.Pack = k.Id; k.Members++; }
            }
            // A loose formation that keeps shuffling.
            float t = (float)(Now * 0.23 % 1000) + m.S.Id * 1.7f, spread = 1 + m.Radius * 5;
            var spot = k.At + new Vector3((MathF.Sin(t) + MathF.Sin(m.S.Id * 2.4f)) * spread, 0, (MathF.Cos(t * 0.83f) + MathF.Cos(m.S.Id * 2.4f)) * spread);
            float depth = m.DepthHere;
            spot.Y = -Math.Clamp(depth * k.Depth01 + MathF.Sin(t * 1.3f) * 0.6f, m.FinDepth, MathF.Max(m.FinDepth, depth - m.Radius - 0.4f));
            var to = spot - pos; float d = to.Length(), speed = m.Def.CruiseSpeed * Math.Clamp(0.55f + d * 0.08f, 0.6f, 1.9f);
            var heading = SimMath.SafeNormalize(SimMath.Flat(k.Goal - k.At), m.Dir);
            SetAction(m, MonsterAction.Cruise);
            Swim(m, d > spread * 1.5f ? to : heading * spread + to * 0.6f, speed);
        }

        void LookInto(Monster m)
        {
            if (Now >= m.Until) { SetAction(m, MonsterAction.Cruise); Wander(m); return; }
            var to = m.Point - m.S.Position; to.Y = -MathF.Max(1.2f, m.FinDepth) - m.S.Position.Y; float d = SimMath.Flat(to).Length();
            if (d > 3 + m.Radius * 4) Swim(m, to, m.Def.CruiseSpeed * 1.7f);
            else Swim(m, m.Dir + new Vector3(m.Dir.Z, 0, -m.Dir.X) * (0.7f * m.Spin) + new Vector3(0, to.Y * 0.1f, 0), m.Def.CruiseSpeed);
        }

        // ------------------------------------------------------------------ thinking

        void Think(Monster m)
        {
            if (m.S.Action == MonsterAction.Stagger)
            {
                if (Now < m.Until) { Swim(m, m.Dir + m.Outward * 0.6f, m.Def.CruiseSpeed * 0.5f); return; }
                m.Until = 0; SetAction(m, m.Prey != 0 ? MonsterAction.Circle : MonsterAction.Cruise);
            }
            if (m.S.Kind == MonsterKind.Leviathan) { ThinkLeviathan(m); return; }
            if (m.Victim != 0) { Hold(m); return; }
            if (m.S.Action == MonsterAction.Flee || m.SendingOff) { RunAway(m); return; }
            if (m.Corpse != 0) { Feast(m); return; }
            if (m.Prey != 0) { Hunt(m); return; }
            if (m.RaftTarget != 0) { Raid(m); return; }
            if (m.S.Kind == MonsterKind.Hookmaw && LooksForRaft(m)) { Raid(m); return; }
            switch (m.S.Action)
            {
                case MonsterAction.Feed: Feed(m); break;
                case MonsterAction.Investigate: LookInto(m); break;
                default: Wander(m); break;
            }
        }

        void RunAway(Monster m)
        {
            float near = float.MaxValue; var from = m.S.Position - m.Dir;
            for (int i = 0; i < active.Count; i++) { float d = SimMath.FlatDistanceSquared(active[i].Head, m.S.Position); if (d < near) { near = d; from = active[i].Head; } }
            var away = SimMath.SafeNormalize(SimMath.Flat(m.S.Position - from), m.Dir) + m.Dir * 0.8f; away.Y = m.S.Position.Y > -5 ? -0.35f : 0;
            Swim(m, away, m.S.Action == MonsterAction.Flee ? m.Def.RushSpeed * 0.75f : m.Def.CruiseSpeed * 1.8f, 1.6f);
            if (m.SendingOff) { if (near > 65 * 65) m.Gone = true; }
            else if (Now >= m.Until) m.SendingOff = true; // it does not come back for more
        }

        // ------------------------------------------------------------------ feeding

        void Feed(Monster m)
        {
            bool over = Now >= m.Until;
            if (m.FoodItem != 0) { var bait = FindLoose(m.FoodItem); if (bait == null || bait.BaitUntil <= Now) over = true; else m.Point = bait.S.Position; }
            else if (m.FoodBody != 0) { var body = FindMonster(m.FoodBody); if (body == null) over = true; else m.Point = MonsterBody.ToWorld(body.S, body.Trail, new Vector3(0, 0, -body.Def.TailLength * 0.35f)); }
            if (over) { m.FoodItem = m.FoodBody = 0; SetAction(m, MonsterAction.Cruise); Wander(m); return; }
            Dart(m);
        }

        /// <summary>In, a mouthful, out, and round again.</summary>
        void Dart(Monster m)
        {
            var to = m.Point - m.S.Position; float d = to.Length();
            if (m.Stage == 0)
            {
                m.Avoid *= 0.5f; Swim(m, to, Math.Clamp(2 + d * 1.5f, 3.5f, m.Def.RushSpeed * 0.8f), 1.7f);
                if (d > m.Def.HeadLength * m.S.Scale + 0.6f + m.Radius) return;
                m.Stage = 1; m.StageUntil = Now + rng.Range(0.5f, 1.0f); m.Outward = m.Dir + new Vector3(rng.Range(-1f, 1f), rng.Range(-0.6f, 0.1f), rng.Range(-1f, 1f));
                var body = m.FoodBody != 0 ? FindMonster(m.FoodBody) : null;
                if (body != null) { body.Meals++; body.Until -= 3; SpillBlood(m.Point, 10); }
            }
            else { Swim(m, m.Outward, 4.5f, 1.4f); if (Now >= m.StageUntil) m.Stage = 0; }
        }

        // ------------------------------------------------------------------ working a swimmer

        void Hunt(Monster m)
        {
            var p = Find(m.Prey);
            if (p == null || !p.Alive) { Dismiss(m); Wander(m); return; }
            m.S.Rage01 = Math.Clamp(p.S.HuntMeter - 0.3f, 0, 1);
            if (m.S.Action == MonsterAction.Bite) { CloseJaws(m, p); return; }
            if (m.S.Action == MonsterAction.Thrash) { Thrash(m, p); return; }
            if (p.Lured)
            {
                m.Attacking = false;
                var bait = FindLoose(m.FoodItem);
                if (bait == null || bait.BaitUntil <= Now) { bait = NearestBait(p.Body); m.FoodItem = bait?.S.Id ?? 0; m.Stage = 0; }
                if (bait != null) { m.Point = bait.S.Position; SetAction(m, MonsterAction.Feed); Dart(m); return; }
            }
            if (m.S.Action == MonsterAction.Feed) { m.FoodItem = 0; SetAction(m, MonsterAction.Circle); m.ReadyAt = Now + 0.3; }

            if (Exposed(p) || p.S.GrabbedBy != 0) { m.BoredAt = 0; if (m.Attacking && p.S.GrabbedBy == 0) Run(m, p); else { m.Attacking = false; Stalk(m, p); } return; }
            // It got out. Hang about for a while, and take it out on whatever it is standing on.
            m.Attacking = false;
            if (m.BoredAt == 0) m.BoredAt = Now + SimTuning.LoseInterest;
            if (Now >= m.BoredAt) { Dismiss(m); Wander(m); return; }
            var raft = p.OnRaft != 0 ? FindRaft(p.OnRaft) : null;
            if (m.S.Action == MonsterAction.RamRaft)
            {
                if (!Ram(m, raft, m.Def.RaftBite, 60)) return;
                m.Boarding = false; if (m.S.Action == MonsterAction.RamRaft) { SetAction(m, MonsterAction.Circle); Away(m, p.Body, 0.8f); }
                return;
            }
            if (m.S.Action != MonsterAction.Circle) SetAction(m, MonsterAction.Circle);
            if (raft != null && Now >= raft.NextNibble && SimMath.FlatDistance(m.S.Position, raft.Centre) < raft.Reach + 9 && AimAtHull(m, raft))
            { raft.NextNibble = Now + SimTuning.NibbleEvery * rng.Range(0.7f, 1.3f); m.Stage = 0; m.StageUntil = Now + 2.5; SetAction(m, MonsterAction.RamRaft); }
            else Stalk(m, p);
        }

        /// <summary>Rising from below, then round and round, closer and higher as the clock runs down.</summary>
        void Stalk(Monster m, Player p)
        {
            var pos = m.S.Position; bool big = m.S.Kind == MonsterKind.Hookmaw;
            if (m.S.Action == MonsterAction.Rush) SetAction(m, MonsterAction.Circle);
            if (Now < m.Until && m.S.Action == MonsterAction.Circle) { Swim(m, m.Outward, m.Def.RushSpeed * 0.6f, 1.6f); return; } // still peeling off
            float meter = MathF.Min(1, p.S.HuntMeter), inner = 0; var centre = Exposed(p) || p.S.GrabbedBy != 0 ? p.Body : p.LastWater;
            if (p.OnRaft != 0) { var r = FindRaft(p.OnRaft); if (r != null) { centre = r.Centre; inner = r.Reach + m.Radius; } }
            float rising = SimMath.Smooth((meter - 0.1f) / 0.5f), closing = SimMath.Smooth((meter - SimTuning.MeterClosing) / 0.35f);
            float radius = inner + (big ? 11 - 4 * closing : 10 - 3 * rising - 2.7f * closing) + (m.Slot % 3) * 0.7f;
            float below = big ? 6 - 3 * closing : (5.5f - 3 * rising) * (1 - closing);
            m.FinDepth = m.Radius * (1.4f - 0.5f * closing);

            var off = SimMath.Flat(pos - centre); float dist = off.Length(); var outward = dist > 0.05f ? off / dist : -SimMath.SafeNormalize(SimMath.Flat(m.Dir), Vector3.UnitZ);
            float floor = -m.DepthHere + m.Radius + 0.3f, wantY = MathF.Max(floor, (p.Surface > -50 ? p.Surface : 0) - m.FinDepth - below);
            if (dist > radius * 1.4f + 1.5f)
            {
                // Still on its way. The later the hour the faster it comes, and only out of sight may it cheat a little.
                float left = MathF.Max(0.3f, (0.75f - meter) * p.Window), top = NearestPlayer(pos) > 15 ? SimTuning.ArriveSpeedMax : m.Def.RushSpeed;
                float speed = p.S.Hunt == HuntPhase.Cooling || p.S.Hunt == HuntPhase.Safe ? m.Def.CruiseSpeed * 1.5f : Math.Clamp((dist - radius) / left, m.Def.CruiseSpeed * 1.3f, top);
                var goal = centre; float round = SimMath.WrapAngle(m.Bearing - MathF.Atan2(off.X, off.Z));
                if (dist < 45)
                {
                    float a = m.Bearing - round + Math.Clamp(round, -1.2f, 1.2f); var side = centre + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * (radius * 1.1f);
                    if (water.Depth(side.X, side.Z) > m.Need + 0.3f) goal = side;
                }
                if (Exposed(p) && !water.Clear(pos, centre, m.Need)) { FindWays(p); if (p.Paths.Next(water, pos, 1f, out var next)) goal = next; }
                var to = goal - pos; to.Y = MathF.Max(floor, MathF.Min(wantY, -MathF.Min(5, dist * 0.3f))) - pos.Y; to.Y = Math.Clamp(to.Y, -0.5f * dist, 0.5f * dist);
                Swim(m, to, speed, 1.4f);
                return;
            }

            float ahead = 1.5f + m.Speed * 0.6f; var along = new Vector3(outward.Z, 0, -outward.X) * m.Spin;
            var nextSpot = centre + SimMath.SafeNormalize(outward * radius + along * ahead, outward) * radius;
            bool blocked = water.Depth(nextSpot.X, nextSpot.Z) < m.Need + 0.1f;
            if (blocked && Now > m.ThinkAt)
            {
                // Land in the way of the circle: turn back, or cut the circle short when there is land all round.
                var other = centre + SimMath.SafeNormalize(outward * radius - along * ahead, outward) * radius; m.ThinkAt = Now + 1.1;
                if (water.Depth(other.X, other.Z) >= m.Need + 0.1f) { m.Spin = -m.Spin; along = -along; blocked = false; }
            }
            if (blocked) radius *= 0.55f;

            // Even spacing: hang back behind the one in front, hurry away from the one behind.
            float mine = MathF.Atan2(off.X, off.Z), front = MathF.PI, back = MathF.PI;
            for (int i = 0; i < monsters.Count; i++)
            {
                var o = monsters[i];
                if (o == m || o.Prey != m.Prey || o.Attacking || o.Dead) continue;
                float gap = SimMath.WrapAngle(MathF.Atan2(o.S.Position.X - centre.X, o.S.Position.Z - centre.Z) - mine) * m.Spin;
                if (gap > 0) front = MathF.Min(front, gap); else back = MathF.Min(back, -gap);
            }
            float pace = (big ? 3.2f : 4.2f + 1.4f * closing) * (1 + 0.35f * (front - back) / (front + back + 0.1f));
            var dir = along + outward * Math.Clamp((radius - dist) * 0.4f / (1 + m.Radius), -0.9f, 0.9f); dir.Y = Math.Clamp((wantY - pos.Y) * 0.4f, -0.6f, 0.6f);
            Swim(m, dir + SimMath.ClampLength(p.S.Pose.Velocity * 0.12f, 0.5f), pace, 1.5f);
        }

        /// <summary>On its way in, timed so that the jaws meet at DueAt.</summary>
        void Run(Monster m, Player p)
        {
            float meter = p.S.HuntMeter;
            if (meter < 1) m.DueAt = Math.Max(m.DueAt, Now + (1 - meter) * p.Window + 0.04); // something bought them a moment
            float left = (float)(m.DueAt - Now), hit = m.Def.BiteHitTime; var v = p.S.Pose.Velocity;
            var aim = p.Body + SimMath.ClampLength(v, 6) * Math.Clamp(left, 0, 0.4f); var to = aim - m.Jaws; float d = to.Length();
            m.FinDepth = m.Radius * 0.6f; m.Avoid *= 0.2f; m.Horizon = MathF.Max(0.2f, d - 0.5f);
            if (left < hit + dt * 0.5f && d < m.Def.BiteReach * 0.4f + m.Speed * hit + 0.3f) { SetAction(m, MonsterAction.Bite); CloseJaws(m, p); return; }
            if (Now > m.DueAt + 2.2) { m.Attacking = false; SetAction(m, MonsterAction.Circle); m.ReadyAt = Now + 0.5; Stalk(m, p); return; }
            if (d < 0.8f && left > 0.5f) { m.Attacking = false; SetAction(m, MonsterAction.Circle); m.ReadyAt = Now; Away(m, p.Body, 0.5f); Stalk(m, p); return; } // too early: a brush past the legs
            float speed = left > hit ? Math.Clamp((d - m.Def.BiteReach * 0.3f) / MathF.Max(0.05f, left), 2.5f, m.Def.RushSpeed) : m.Def.RushSpeed;
            if (d > 4 && !water.Clear(m.S.Position, p.Body, m.Need)) { FindWays(p); if (p.Paths.Next(water, m.S.Position, 1f, out var next)) { next.Y = m.S.Position.Y; to = next - m.S.Position; m.Horizon = 1000; } }
            Swim(m, to, speed, RunTurn);
        }

        void CloseJaws(Monster m, Player p)
        {
            float t = (float)(Now - m.S.ActionStart), hit = m.Def.BiteHitTime; var to = p.Body - m.Jaws;
            m.FinDepth = m.Radius * 0.6f; m.Avoid *= 0.2f; m.Horizon = MathF.Max(0.2f, to.Length() - 0.4f);
            Swim(m, m.Landed ? m.Dir : to, m.Landed ? m.Def.CruiseSpeed : MathF.Max(m.Speed, 4), RunTurn);
            if (!m.Landed && t >= hit - 1e-4f && Now - p.LastBiteAt >= SimTuning.BiteSpacing)
            {
                m.Landed = true;
                // The one rule: no teeth before the clock has run out.
                if (Exposed(p) && !p.Lured && p.S.HuntMeter >= 1 && Vector3.Distance(m.Jaws, p.Body) <= m.Def.BiteReach + 0.4f) { SinkTeeth(m, p); return; }
            }
            if (t < m.Def.BiteSeconds) return;
            m.Attacking = false; SetAction(m, MonsterAction.Circle); m.ReadyAt = Now + rng.Range(0.9f, 1.7f); Away(m, p.Body, 0.7f);
        }

        /// <summary>Peels off sideways and down, for this long.</summary>
        void Away(Monster m, Vector3 from, float seconds)
        {
            var side = new Vector3(m.Dir.Z, 0, -m.Dir.X) * m.Spin; m.Until = Now + seconds;
            m.Outward = SimMath.SafeNormalize(m.Dir + side * 0.7f + SimMath.SafeNormalize(SimMath.Flat(m.S.Position - from), side) * 0.4f + new Vector3(0, -0.35f, 0), m.Dir);
        }

        void Thrash(Monster m, Player p)
        {
            // Teeth in, shaking from side to side.
            float t = (float)(Now - m.S.ActionStart); var side = new Vector3(m.Dir.Z, 0, -m.Dir.X) * MathF.Sin(t * 26);
            m.Avoid *= 0.2f; Swim(m, m.Dir + side * 0.9f + new Vector3(0, -0.25f, 0), 2.5f, 3);
            if (Now < m.Until) return;
            m.Attacking = false; SetAction(m, MonsterAction.Circle); m.ReadyAt = Now + rng.Range(0.9f, 1.6f); Away(m, p.Body, 0.7f);
        }

        void SinkTeeth(Monster m, Player p)
        {
            var body = p.Body; var pull = SimMath.SafeNormalize(m.S.Position - body + new Vector3(0, -0.2f, 0), -m.Dir);
            p.LastBiteFrom = SimMath.SafeNormalize(SimMath.Flat(pull), p.LastBiteFrom); p.BitesTaken++; p.LastBiteAt = Now;
            var lost = rng.Chance(Tuning.LimbTearChance) ? NextLimb(p) : LimbFlags.None;
            p.S.Bleeding = MathF.Min(SimTuning.BleedMax, p.S.Bleeding + SimTuning.BleedPerBite);
            float damage = m.Def.BiteDamage * (1 - BiteArmour(p));
            // Marks on the ape sit in its own space: feet at 0, facing +Z.
            float side = rng.Chance(0.5f) ? 1 : -1; bool low = (p.S.LostLimbs & (LimbFlags.LegLeft | LimbFlags.LegRight)) != (LimbFlags.LegLeft | LimbFlags.LegRight);
            p.S.Wounds.Add(new WoundMark { Position = low ? new Vector3(side * 0.08f, rng.Range(0.08f, 0.24f), 0.03f) : new Vector3(side * rng.Range(0.05f, 0.13f), rng.Range(0.24f, 0.42f), rng.Range(-0.08f, 0.09f)), Radius = rng.Range(0.05f, 0.09f), Bornf = (float)Now });
            if (p.S.Wounds.Count > Tuning.MaxWounds) p.S.Wounds.RemoveAt(0);
            Emit(new GameEvent { Type = EventType.PlayerBitten, A = p.Id, B = m.S.Id, C = (int)lost, F = damage, P = body + new Vector3(0, low ? -0.15f : 0.05f, 0) + pull * 0.1f, V = pull, Seed = NewSeed() });
            if (lost != LimbFlags.None) LoseLimb(p, lost, pull * 3);
            SpillBlood(body, 14, p.Id);
            bool big = m.S.Kind == MonsterKind.Hookmaw;
            if (Hurt(p, damage, big ? DeathCause.Hookmaw : DeathCause.Ripjaws, m.S.Id, pull * (big ? 7 : 4))) return;
            if (big) { Grab(m, p); return; }
            SetAction(m, MonsterAction.Thrash); m.Until = Now + (lost != LimbFlags.None ? 0.75f : 0.4f);
        }

        static float BiteArmour(Player p) { var d = p.Inv.Worn[1].IsEmpty ? null : ItemTable.Get(p.Inv.Worn[1].Id); return d == null ? 0 : Math.Clamp(d.BiteArmor, 0, 0.9f); }

        // ------------------------------------------------------------------ biting rafts

        /// <summary>Picks the open side of a hull that is easiest to get at. False when there is no water deep enough next to any.</summary>
        bool AimAtHull(Monster m, Raft r)
        {
            float best = float.MaxValue;
            foreach (var kv in r.S.Cells)
                for (int s = 0; s < 4; s++)
                {
                    if (r.S.Cells.ContainsKey(RaftBuilding.Side(kv.Key, s))) continue;
                    var dir = RaftBuilding.SideDirection(s); var at = r.S.ToWorld(kv.Key.LocalCentre + dir * (Tuning.CellSize / 2 + 1 + m.Radius * 2));
                    if (water.Depth(at.X, at.Z) < m.Need + 0.3f) continue;
                    float score = SimMath.FlatDistance(at, m.S.Position) + rng.Range(0f, 3f);
                    if (score < best) { best = score; m.CellTarget = kv.Key; m.Outward = dir; }
                }
            return best < float.MaxValue;
        }

        /// <summary>Lines up, then goes straight at the hull. True once it is over, whether or not it hit.</summary>
        bool Ram(Monster m, Raft r, float bite, float shove)
        {
            if (r == null || !r.S.Cells.ContainsKey(m.CellTarget)) return true;
            var edge = r.S.ToWorld(m.CellTarget.LocalCentre + m.Outward * (Tuning.CellSize / 2) - new Vector3(0, Tuning.DeckThickness * 0.6f, 0));
            var outward = SimMath.SafeNormalize(SimMath.Flat(Vector3.Transform(m.Outward, r.S.Rotation)), Vector3.UnitZ); float size = m.Radius;
            m.FinDepth = size * 0.7f;
            if (m.Stage == 0)
            {
                var to = edge + outward * (3 + size * 6) - new Vector3(0, size + 0.4f, 0) - m.S.Position;
                if (to.Length() > 1.2f + size * 1.5f && Now < m.StageUntil) { Swim(m, to, MathF.Max(5, m.Def.CruiseSpeed * 2), 1.6f); return false; }
                m.Stage = 1; m.StageUntil = Now + 3;
            }
            m.Boarding = true; m.Avoid *= 0.3f; var line = edge - m.Jaws; m.Horizon = MathF.Max(0.2f, line.Length() - 0.3f);
            Swim(m, line, m.Def.RushSpeed, RunTurn);
            if (Vector3.Distance(m.Jaws, edge) > 0.6f + size) return Now > m.StageUntil;
            PushRaft(r, edge, -outward * MathF.Min(shove, r.Mass * 1.2f)); float tip = 1.5f * MathF.Min(1, shove / (r.Mass * 1.2f)); r.RateX += outward.X * tip; r.RateZ += outward.Z * tip; // it comes from below: the struck side goes up
            m.Speed *= 0.3f; m.Shove += outward * (1 + size);
            var spikes = SpikesOn(r.S.Id, m.CellTarget, m.Outward);
            if (spikes == null) DamageCell(r, m.CellTarget, bite, m.S.Id, edge, -outward * 3);
            else { Wound(m, MonsterPart.Jaw, SimTuning.SpikeDamage, 0, new Vector3(0, -0.1f, m.Def.HeadLength * 0.7f), outward); HurtStructure(spikes, bite * 0.4f, -outward * 2); }
            return true;
        }

        StructureState SpikesOn(int raft, CellCoord cell, Vector3 outward)
        {
            foreach (var kv in State.Structures)
            {
                var s = kv.Value;
                if (s.Kind == StructureKind.SpikeRam && s.RaftId == raft && RaftBuilding.CellOf(s).Equals(cell) && Vector3.Dot(Vector3.Transform(Vector3.UnitZ, s.Rotation), outward) > 0.7f) return s;
            }
            return null;
        }

        // ------------------------------------------------------------------ out of the water

        void Leap(Monster m, Vector3 velocity)
        {
            m.Airborne = true; m.Air = velocity; SetAction(m, MonsterAction.Breach, true);
            Emit(new GameEvent { Type = EventType.MonsterBreach, A = m.S.Id, P = m.S.Position, V = velocity });
        }

        void Fly(Monster m)
        {
            var pos = m.S.Position; var before = m.Dir;
            m.Air.Y -= 9.81f * dt; var next = pos + m.Air * dt;
            for (int i = 0; i < rafts.Count; i++)
            {
                // Beside a raft, never through it.
                var r = rafts[i];
                if (SimMath.FlatDistance(r.Centre, next) > r.Reach + m.Radius + 1) continue;
                var local = r.S.ToLocal(next);
                if (local.Y < 2 + m.Radius && RaftBuilding.OverDeck(r.S, local, m.Radius * 0.8f)) next += SimMath.SafeNormalize(SimMath.Flat(next - r.Centre), Vector3.UnitX) * (4 * dt);
            }
            m.Dir = SimMath.RotateTowards(m.Dir, SimMath.SafeNormalize(m.Air, m.Dir), 3.5f * dt);
            m.DepthHere = WorldGen.Depth(next.X, next.Z); float surface = sea.Height(next.X, next.Z), floor = -m.DepthHere + m.Radius;
            if (next.Y < floor) next.Y = floor;
            Settle(m, pos, next, before);
            if (m.S.Kind == MonsterKind.Hookmaw && m.Victim == 0) SnatchInPassing(m);
            if (m.Air.Y > 0 || next.Y > surface - m.Radius * 0.6f) return;
            m.Airborne = false; m.Speed = m.Air.Length() * 0.75f;
            var at = new Vector3(next.X, surface, next.Z); float size = m.Def.Length * m.S.Scale;
            Emit(new GameEvent { Type = EventType.Splash, P = at, F = size * 0.8f, V = m.Air });
            for (int i = 0; i < rafts.Count; i++)
            {
                var away = SimMath.Flat(rafts[i].Centre - at);
                if (away.Length() < 7 + rafts[i].Reach) PushRaft(rafts[i], rafts[i].Centre, SimMath.SafeNormalize(away, Vector3.UnitX) * (MathF.Min(rafts[i].Mass, 40 * size) * 0.6f));
            }
            if (m.Victim == 0) SetAction(m, m.Prey != 0 ? MonsterAction.Circle : MonsterAction.Cruise);
        }

        // ------------------------------------------------------------------ being hurt

        /// <summary>Hurts an animal. bind is where, in its straight bind-pose space; dir is which way the blow went, in the world.</summary>
        float Wound(Monster m, MonsterPart part, float amount, byte by, Vector3 bind, Vector3 dir)
        {
            if (m.Dead || !(amount > 0)) return 0;
            bool lit = m.S.Kind == MonsterKind.Leviathan && part == MonsterPart.Gills && GillsLit(m);
            float damage = amount * (lit ? MonsterTable.LitGillMultiplier : m.Def.Multiplier(part)), full = m.Def.Health * m.S.Scale;
            m.Health -= damage; m.S.Health01 = Math.Clamp(m.Health / full, 0, 1); m.HurtAt = Now; if (by != 0) m.HurtBy = by;
            var world = MonsterBody.ToWorld(m.S, m.Trail, bind);
            Emit(new GameEvent { Type = EventType.MonsterHit, A = m.S.Id, B = by, C = (int)part, F = damage, P = bind, V = dir, Seed = NewSeed() });
            m.S.Wounds.Add(new WoundMark { Position = bind, Radius = Math.Clamp(0.05f + damage * 0.0022f, 0.06f, 0.2f) * MathF.Sqrt(m.Def.BodyRadius / 0.28f), Bornf = (float)Now, Part = part });
            if (m.S.Wounds.Count > Tuning.MaxWounds) m.S.Wounds.RemoveAt(0);
            if (part == MonsterPart.FinLeft || part == MonsterPart.FinRight || part == MonsterPart.Tail || part == MonsterPart.Lure)
            {
                m.PartDamage[(int)part] += damage;
                if (m.PartDamage[(int)part] >= m.Def.MaxPartDamage * m.S.Scale && !m.S.HasLost(part))
                {
                    m.S.LostParts |= (ushort)(1 << (int)part);
                    Emit(new GameEvent { Type = EventType.MonsterPartLost, A = m.S.Id, C = (int)part, P = bind, V = dir, Seed = NewSeed() });
                }
            }
            SpillBlood(world, 10);
            if (m.Victim != 0) m.HurtWhileHolding += damage;
            if (m.Health <= 0) { Kill(m, by, dir * MathF.Min(12, damage * 0.06f), Math.Clamp(-m.Health / full * 2, 0, 1)); return damage; }
            React(m, damage, damage / full);
            return damage;
        }

        void React(Monster m, float damage, float share)
        {
            if (m.S.Kind != MonsterKind.Ripjaw) m.S.Rage01 = 1 - m.S.Health01;
            if (m.S.Kind == MonsterKind.Leviathan) { m.HurtWhileHolding += damage; return; }
            if (m.Airborne || m.Victim != 0) return;
            if (m.S.Health01 < m.Def.FleeBelow && !BleedingPreyNear(m))
            { if (m.Prey != 0) Dismiss(m); m.RaftTarget = 0; m.S.TargetRaft = 0; m.Boarding = false; m.Until = Now + 12; SetAction(m, MonsterAction.Flee); return; }
            if (share < 0.16f) return;
            // A real blow knocks it off whatever it was doing.
            m.Attacking = false; m.Boarding = false; m.Stage = 0; m.Until = Now + 0.5 + share; m.ReadyAt = m.Until + 0.6;
            m.Outward = new Vector3(m.Dir.Z, -0.3f, -m.Dir.X) * (rng.Chance(0.5f) ? 1 : -1); SetAction(m, MonsterAction.Stagger, true);
        }

        bool BleedingPreyNear(Monster m)
        { for (int i = 0; i < active.Count; i++) if (active[i].S.Bleeding > 0 && Exposed(active[i]) && Vector3.DistanceSquared(active[i].Head, m.S.Position) < 20 * 20) return true; return false; }

        void Kill(Monster m, byte by, Vector3 impulse, float overkill)
        {
            if (m.Dead) return;
            if (m.Victim != 0) { var held = Find(m.Victim); if (held != null) ReleaseFromJaws(held, true); }
            var prey = Find(m.Prey); if (prey != null) prey.NextReinforce = Math.Max(prey.NextReinforce, Now + SimTuning.ReinforceSeconds);
            if (m.Prey != 0) Dismiss(m);
            m.Health = 0; m.S.Health01 = 0; m.S.TargetRaft = 0; m.RaftTarget = 0; m.Boarding = false; m.Airborne = false; m.S.Rage01 = 0;
            m.Air = new Vector3(0, m.S.Velocity.Y, 0);
            SetAction(m, MonsterAction.Dying, true); m.Until = Now + m.Def.DyingSeconds; m.Shove += SimMath.ClampLength(impulse, 4) * 0.3f;
            var killer = Find(by); if (killer != null) killer.S.Kills++;
            if (m.S.Kind == MonsterKind.Ripjaw) nextRipjaw = Math.Max(nextRipjaw, Now + SimTuning.RespawnSeconds); else if (m.S.Kind == MonsterKind.Hookmaw) nextHookmaw = Now + SimTuning.HookmawRespawnSeconds; else LeviathanDied();
            Emit(new GameEvent { Type = EventType.MonsterDied, A = m.S.Id, B = by, P = m.S.Position, V = impulse, F = overkill, Seed = NewSeed() });
            SpillBlood(m.S.Position, 30);
        }

        /// <summary>Blown apart from the inside: no carcass, just rain, and some of the loot in it. The burst is announced before the death.</summary>
        void BurstMonster(Monster m, byte by)
        {
            var at = m.S.Position;
            Emit(new GameEvent { Type = EventType.MonsterBurst, A = m.S.Id, B = by, P = at, Seed = NewSeed() });
            Kill(m, by, Vector3.UnitY * 6, 1);
            foreach (var l in m.Def.Loot)
                for (int left = Math.Max(1, l.Count / 2); left > 0; left -= 2)
                    SpawnLoose(new ItemStack(l.Id, Math.Min(2, left)), at + new Vector3(rng.Range(-.6f, .6f), 0.2f, rng.Range(-.6f, .6f)), SimMath.Yaw(rng.Range(0f, 6f)), new Vector3(rng.Range(-4f, 4f), rng.Range(4f, 9f), rng.Range(-4f, 4f)), 0);
            m.Gone = true;
        }

        // ------------------------------------------------------------------ afterwards

        /// <summary>Rolls over, comes up, and drifts with the current until it is used up or sinks.</summary>
        void Drift(Monster m)
        {
            if (m.S.Action == MonsterAction.Dying && Now >= m.Until)
            { SetAction(m, MonsterAction.Carcass); m.Until = Now + SimTuning.CarcassLifetime; CallToCarcass(m); }
            var pos = m.S.Position; float r = m.Radius; bool sinking = m.S.Action == MonsterAction.Carcass && Now >= m.Until;
            m.FinDepth = r * 0.07f;             // gas in the belly: it floats high enough to be cut up from a deck
            m.Dir = SimMath.RotateTowards(m.Dir, SimMath.SafeNormalize(SimMath.Flat(m.Dir), Vector3.UnitZ), 0.8f * dt);
            m.Speed = SimMath.Approach(m.Speed, 0, 3 * dt);
            float top = sea.Height(pos.X, pos.Z, OceanWaves.ShoreFactor(m.DepthHere)) - m.FinDepth; var drift = WorldGen.Current(pos.X, pos.Z);
            m.Air.Y += ((sinking ? -0.7f : Math.Clamp((top - pos.Y) * 1.6f, -1.6f, 1.1f)) - m.Air.Y) * MathF.Min(1, 3 * dt);
            var next = pos + (m.Dir * m.Speed + m.Shove + new Vector3(drift.X * 0.7f, m.Air.Y, drift.Y * 0.7f)) * dt;
            m.Shove *= MathF.Max(0, 1 - 1.2f * dt);
            Constrain(m, pos, ref next, r);
            m.Roll += (1.9f - m.Roll) *         // on its side with a flank up; Tools/art/creatures/cuts.py opens and sags it for that
                MathF.Min(1, 1.3f * dt);
            m.S.Velocity = (next - pos) / dt; m.S.Position = next; m.S.Rotation = SimMath.Look(m.Dir, m.Roll);
            m.Trail.Straighten(next, m.Dir, MathF.Min(1, 0.9f * dt)); m.Trail.Follow(m.S, dt);
            if (sinking && (pos.Y < -m.DepthHere + r + 0.3f || pos.Y < -25 || Now > m.Until + 40)) m.Gone = true;
        }

        void CallToCarcass(Monster body)
        {
            int guests = 0;
            for (int i = 0; i < monsters.Count && guests < 5; i++)
            {
                var m = monsters[i];
                if (!Idle(m) || m.S.Kind != MonsterKind.Ripjaw || Vector3.DistanceSquared(m.S.Position, body.S.Position) > m.Def.SmellRange * m.Def.SmellRange) continue;
                m.FoodBody = body.S.Id; m.FoodItem = 0; m.Until = Now + rng.Range(25f, 50f); m.Stage = 0; SetAction(m, MonsterAction.Feed); guests++;
            }
        }
    }
}
