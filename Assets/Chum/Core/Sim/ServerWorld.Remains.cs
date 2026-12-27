using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    public sealed partial class ServerWorld
    {
        const LimbFlags Everything = LimbFlags.LegLeft | LimbFlags.LegRight | LimbFlags.ArmLeft | LimbFlags.ArmRight | LimbFlags.Head | LimbFlags.Torn;
        // Where those who come for a body come from, as seen by its owner: straight ahead, then to either side, where it can be watched.
        static readonly float[] places = { 0, 1.0f, -1.0f, 1.9f, -1.9f, 0.5f, -0.5f, 1.45f, -1.45f };
        readonly List<Monster> after = new List<Monster>(16);

        /// <summary>Is this a body the sea can get at? Also in mid-jump: it falls back in.</summary>
        bool InTheSea(Player p, DeathCause cause) => cause != DeathCause.Leviathan && cause != DeathCause.FellOffTheMap && p.OnRaft == 0 && p.Depth > Tuning.SafeWadeDepth && p.Body.Y - p.Surface < SimTuning.HopReach + 0.5f;

        /// <summary>
        /// Lets go whatever was hunting them. When the body is in the sea, brings it back to tear the body apart, along with everything else that is
        /// near enough, and more out of the gloom if that is not enough. Returns how many came.
        /// </summary>
        int Frenzy(Player p, bool sea)
        {
            after.Clear();
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m.Corpse == p.Id) m.Corpse = 0;
                if (m.Prey != p.Id || m.Dead) continue;
                bool able = m.S.Action != MonsterAction.Stagger && m.S.Action != MonsterAction.Flee;
                Dismiss(m);
                if (able && sea) after.Add(m);
            }
            p.Sunk = sea;
            if (!sea) return 0;
            p.RemainsFrom = p.Body; p.RemainsSurface = p.Surface; p.RemainsFloor = -p.Depth + Remains.OffFloor; p.DiedAt = Now; p.NextTear = Now + 0.3; p.S.Pose.Velocity = Vector3.Zero;

            float facing = SimMath.YawOf(p.S.Pose.HeadRot); int came = 0, fish = 0;
            foreach (var m in after) { Come(m, p, facing, came++); if (m.S.Kind == MonsterKind.Ripjaw) fish++; }
            while (fish < SimTuning.FeastFish)
            {
                Monster best = null; float near = SimTuning.FeastReach;
                for (int i = 0; i < monsters.Count; i++)
                {
                    var m = monsters[i];
                    if (m.S.Kind != MonsterKind.Ripjaw || m.Corpse == p.Id || !Available(m)) continue;
                    float way = SimMath.FlatDistance(m.S.Position, p.Body);
                    if (way < near && (way < 5 || water.Clear(m.S.Position, p.Body, m.Need))) { near = way; best = m; }
                }
                if (best == null) break;
                Come(best, p, facing, came++); fish++;
            }
            if (fish < SimTuning.FeastFish && !Config.Quiet) FromTheDark(p, SimTuning.FeastFish - fish, 8, 13, m => { m.Speed = 9; Come(m, p, facing, came++); });
            return came;
        }

        void Come(Monster m, Player p, float facing, int place)
        {
            m.Prey = 0; m.S.TargetPlayer = 0; m.Attacking = false; m.BoredAt = 0; m.FoodItem = m.FoodBody = 0; m.RaftTarget = 0; m.S.TargetRaft = 0; m.Boarding = false;
            m.Corpse = p.Id; m.Bearing = facing + places[place % places.Length]; m.Stage = 0; m.StageUntil = Now + 3; m.Point = p.Body; m.Until = Now + SimTuning.MournSeconds * rng.Range(0.85f, 1.2f);
            if (!m.Airborne) SetAction(m, MonsterAction.Feed);
        }

        /// <summary>
        /// Ripped in two: the two nearest come in from either side, get their teeth in, and pull until it gives. Whoever is not there in time
        /// is left out, and with nobody at all it comes apart just the same.
        /// </summary>
        void RipInTwo(Player p)
        {
            if (Now < p.HalveAt || (p.S.LostLimbs & (LimbFlags.Halved | LimbFlags.Torn)) != 0) return;
            if (!p.Pulling)
            {
                p.Pulling = true; p.RipBy = Now + 1.3; float facing = SimMath.YawOf(p.S.Pose.HeadRot);
                // The left half goes to the left; at the waist it does not matter which of them has which end.
                var way = new Vector3(MathF.Cos(facing), 0, -MathF.Sin(facing)) * (p.Lengthwise ? -1 : 1); p.PullWay = way;
                Monster a = null, b = null; float da = float.MaxValue, db = float.MaxValue;
                for (int i = 0; i < monsters.Count; i++)
                {
                    var m = monsters[i]; if (m.Corpse != p.Id || m.Dead) continue;
                    float d = Vector3.DistanceSquared(m.S.Position, p.Body); if (d < da) { b = a; db = da; a = m; da = d; } else if (d < db) { b = m; db = d; }
                }
                // Each from the side it is on, so that they do not swim through one another.
                if (a != null && b != null && Vector3.Dot(a.S.Position - b.S.Position, way) < 0) (a, b) = (b, a);
                p.First = a; p.Second = b; Take(a, way); Take(b, -way);
                return;
            }
            bool Holding(Monster m) => m == null || m.Corpse != p.Id || m.Dead || m.Stage == 4;
            if ((p.First != null || p.Second != null) && Holding(p.First) && Holding(p.Second) || Now >= p.RipBy) Halve(p);
        }

        void Take(Monster m, Vector3 way)
        {
            if (m == null) return;
            m.Stage = 3; m.Bearing = MathF.Atan2(way.X, way.Z); m.Until = Math.Max(m.Until, Now + 5);
        }

        void Halve(Player p)
        {
            Monster Still(Monster m) => m != null && m.Corpse == p.Id && !m.Dead && Vector3.Distance(m.Jaws, p.Body) < 2.5f ? m : null;
            var first = Still(p.First); var second = Still(p.Second);
            p.S.LostLimbs |= LimbFlags.Halved; p.HalveAt = double.MaxValue; p.HalvedAt = Now;
            Emit(new GameEvent { Type = EventType.CorpseHalved, A = p.Id, B = first?.S.Id ?? 0, C = second?.S.Id ?? 0, F = p.Lengthwise ? 1 : 0, P = p.Body, V = p.PullWay, Seed = NewSeed() });
            SpillBlood(p.Body, 40, p.Id);
            foreach (var m in new[] { p.First, p.Second }) if (m != null && m.Corpse == p.Id) { m.Stage = 5; m.StageUntil = Now + rng.Range(1.3f, 1.8f); }
            p.First = p.Second = null;
        }

        /// <summary>One of the two that pull a body apart: in from its side (3), teeth in and tugging (4), and once it gives, away with its half (5).</summary>
        void Pull(Monster m, Vector3 body, float ahead)
        {
            var way = new Vector3(MathF.Sin(m.Bearing), 0, MathF.Cos(m.Bearing)); var to = body - m.S.Position;
            if (m.Stage == 3)
            {
                SetAction(m, MonsterAction.Feed);
                Swim(m, to + way * 0.2f, Math.Clamp(3 + to.Length() * 2.5f, 4, m.Def.RushSpeed), 3);
                if (Vector3.Distance(m.Jaws, body) < 0.45f + m.Radius) { m.Stage = 4; SetAction(m, MonsterAction.Thrash); m.Speed = MathF.Min(m.Speed, 0.5f); }
            }
            else if (m.Stage == 4)
            {
                var shake = new Vector3(way.Z, 0, -way.X) * MathF.Sin((float)(Now - m.S.ActionStart) * 18) * 0.6f;
                Swim(m, to + way * 0.35f + shake, 0.5f, 4);
                if (Now >= m.Until) { m.Stage = 2; m.StageUntil = Now + 0.6; }
            }
            else
            {
                // Off with it, to its side and away from whoever is watching, so that they see it go.
                var on = new Vector3(MathF.Sin(ahead), 0, MathF.Cos(ahead));
                SetAction(m, MonsterAction.Feed); Swim(m, way * 0.8f + on * 0.7f + new Vector3(0, -0.2f, 0), 1.8f, 3);
                if (Now >= m.StageUntil) { m.Stage = 2; m.StageUntil = Now + rng.Range(0.8f, 1.2f); }
            }
        }

        /// <summary>Tearing at a body: in, teeth in, a shake, out, and in again.</summary>
        void Feast(Monster m)
        {
            var p = Find(m.Corpse);
            if (p == null || Now >= m.Until) { m.Corpse = 0; SetAction(m, MonsterAction.Cruise); Wander(m); return; }
            // Once its owner is back on the beach the water over the spot stays busy a little longer.
            if (p.Sunk && !p.Alive) m.Point = p.Body;
            var body = m.Point; var to = body - m.S.Position; float d = to.Length(), head = m.Def.HeadLength * m.S.Scale; bool big = m.S.Kind == MonsterKind.Hookmaw;
            m.S.Rage01 = 1; m.Avoid *= 0.35f;
            if (m.Stage >= 3) { Pull(m, body, SimMath.YawOf(p.S.Pose.HeadRot)); return; }
            // While it is pulled apart, and just after, those on its owner's side of it hold off, low and wide, so that it can be seen.
            bool parting = p.HalveAt < double.MaxValue && p.Pulling || (p.S.LostLimbs & LimbFlags.Halved) != 0 && Now < p.HalvedAt + 1.8;
            if (parting && MathF.Cos(m.Bearing - SimMath.YawOf(p.S.Pose.HeadRot)) < 0.3f)
            {
                var wide = body + new Vector3(MathF.Sin(m.Bearing), -0.45f, MathF.Cos(m.Bearing)) * (big ? 8 : 5.5f);
                if (m.Stage != 2) SetAction(m, MonsterAction.Feed);
                Swim(m, wide - m.S.Position, big ? 3.5f : 5, 2.5f); m.Stage = 2; m.StageUntil = Now + 0.4; return;
            }
            if (m.Stage == 0)
            {
                m.Horizon = d; SetAction(m, MonsterAction.Feed);
                Swim(m, to, Math.Clamp(2.5f + d * 2, 3.5f, m.Def.RushSpeed * 0.85f), 2.2f);
                bool close = d < head + 0.3f + m.Radius;
                if (Vector3.Distance(m.Jaws, body) < 0.35f + m.Radius || (close && Vector3.Dot(m.Dir, SimMath.SafeNormalize(to, m.Dir)) > 0.6f))
                {
                    Mouthful(m, p, body); m.Stage = 1; m.StageUntil = Now + rng.Range(0.45f, 0.75f); SetAction(m, MonsterAction.Thrash); m.Speed = MathF.Min(m.Speed, 1.2f);
                }
                else if (close || Now >= m.StageUntil) { m.Stage = 2; m.StageUntil = Now + rng.Range(0.4f, 0.8f); }  // past it, or cannot get at it: round again
            }
            else if (m.Stage == 1)
            {
                // Teeth in, shaking from side to side.
                float t = (float)(Now - m.S.ActionStart); var side = new Vector3(m.Dir.Z, 0, -m.Dir.X) * MathF.Sin(t * (big ? 11 : 24));
                Swim(m, m.Dir + side * 0.8f + new Vector3(0, -0.2f, 0), 0.7f, 3);
                if (Now >= m.StageUntil) { m.Stage = 2; m.StageUntil = Now + rng.Range(0.5f, 0.9f); SetAction(m, MonsterAction.Feed); }
            }
            else
            {
                var spot = body + new Vector3(MathF.Sin(m.Bearing), -0.25f, MathF.Cos(m.Bearing)) * (big ? 6 : 2.6f);
                Swim(m, spot - m.S.Position, big ? 3.5f : 4.5f, 2);
                if (Now >= m.StageUntil || Vector3.DistanceSquared(spot, m.S.Position) < 0.8f) { m.Stage = 0; m.StageUntil = Now + 2.5; }
            }
        }

        /// <summary>One bite out of a body. While its owner is still watching, every so often something comes off.</summary>
        void Mouthful(Monster m, Player p, Vector3 body)
        {
            var torn = LimbFlags.None;
            if (p.Sunk && p.S.Life == LifeState.Dying && Now >= p.NextTear)
            {
                torn = NextPiece(p);
                if (torn != LimbFlags.None)
                {
                    p.S.LostLimbs |= torn;
                    // Spread what is left over the time that is left, so that it is taken apart and not all at once.
                    int left = 0; for (var rest = (int)(Everything & ~p.S.LostLimbs); rest != 0; rest &= rest - 1) left++;
                    p.NextTear = Now + Math.Clamp((p.DiedAt + SimTuning.TearBy - 0.3 - Now) / Math.Max(1, left), 0.3, 0.9) * rng.Range(0.8f, 1.05f);
                }
            }
            if (p.Sunk && p.S.Wounds.Count < Tuning.MaxWounds && (p.S.LostLimbs & (LimbFlags.Torn | LimbFlags.Halved)) == 0)
                p.S.Wounds.Add(new WoundMark { Position = new Vector3(rng.Range(-0.12f, 0.12f), rng.Range(0.2f, 0.45f), rng.Range(-0.08f, 0.1f)), Radius = rng.Range(0.06f, 0.1f), Bornf = (float)Now });
            var pull = SimMath.SafeNormalize(SimMath.Flat(m.S.Position - body), -m.Dir) * (m.S.Kind == MonsterKind.Hookmaw ? 5 : 3) + new Vector3(0, -0.8f, 0);
            Emit(new GameEvent { Type = EventType.CorpseBitten, A = p.Id, B = m.S.Id, C = (int)torn, P = body, V = pull, Seed = NewSeed() });
            SpillBlood(body, 12, p.Id);
        }

        /// <summary>Legs first, then arms, then the head, and the trunk last of all. Two halves are only fed on.</summary>
        LimbFlags NextPiece(Player p)
        {
            if ((p.S.LostLimbs & LimbFlags.Halved) != 0 || p.HalveAt < double.MaxValue) return LimbFlags.None;
            var limb = NextLimb(p);
            if (limb != LimbFlags.None) return limb;
            if ((p.S.LostLimbs & LimbFlags.Head) == 0) return LimbFlags.Head;
            return (p.S.LostLimbs & LimbFlags.Torn) == 0 ? LimbFlags.Torn : LimbFlags.None;
        }

        /// <summary>Whatever the fish have not managed by the end comes apart now, at once.</summary>
        void TearTheRest(Player p)
        {
            if (p.HalveAt < double.MaxValue) Halve(p);
            if ((p.S.LostLimbs & LimbFlags.Halved) != 0) return;
            var rest = Everything & ~p.S.LostLimbs;
            if (rest == LimbFlags.None) return;
            int by = 0; float near = 25;
            for (int i = 0; i < monsters.Count; i++)
            {
                if (monsters[i].Corpse != p.Id) continue;
                float d = Vector3.DistanceSquared(monsters[i].S.Position, p.Body); if (d < near) { near = d; by = monsters[i].S.Id; }
            }
            p.S.LostLimbs |= rest;
            Emit(new GameEvent { Type = EventType.CorpseBitten, A = p.Id, B = by, C = (int)rest, P = p.Body, V = new Vector3(0, -1, 0), Seed = NewSeed() });
        }

        /// <summary>The body goes down, and everyone sees it go.</summary>
        void SinkRemains(Player p)
        {
            var move = Remains.At(p.RemainsFrom, p.RemainsSurface, p.RemainsFloor, (float)(Now - p.DiedAt)) - p.Body;
            p.S.Pose.Head += move; p.S.Pose.HandL += move; p.S.Pose.HandR += move;
        }
    }
}
