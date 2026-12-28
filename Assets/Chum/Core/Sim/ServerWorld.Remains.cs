using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    public sealed partial class ServerWorld
    {
        const LimbFlags Everything = LimbFlags.LegLeft | LimbFlags.LegRight | LimbFlags.ArmLeft | LimbFlags.ArmRight | LimbFlags.Head | LimbFlags.Torn;
        // Where those who come for a body come from, as seen by its owner: ahead and to either side, where they can be watched and hide nothing.
        static readonly float[] places = { 0.35f, -0.35f, 0.85f, -0.85f, 0, 1.15f, -1.15f, 0.6f, -0.6f };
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
            p.RemainsFrom = p.Body; p.RemainsSurface = p.Surface; p.RemainsFloor = -p.Depth + Remains.OffFloor; p.DiedAt = Now; p.NextTear = Now + 0.3; p.S.Pose.Velocity = Vector3.Zero; p.HeldAt = p.HalvedAt = 0; p.First = p.Second = null;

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
            // Whoever is between the body and the eyes of its owner gets out of there before it takes its share.
            var off = m.S.Position - p.Body; bool behind = off.X * MathF.Sin(facing) + off.Z * MathF.Cos(facing) < -0.5f && off.LengthSquared() > 1.2f * 1.2f;
            m.Corpse = p.Id; m.Bearing = facing + places[place % places.Length]; m.Stage = behind ? 2 : 0; m.StageUntil = Now + (behind ? 0.8 : 3); m.Point = p.Body; m.Until = Now + SimTuning.MournSeconds * rng.Range(0.85f, 1.2f);
            if (!m.Airborne) SetAction(m, MonsterAction.Feed);
        }

        // ------------------------------------------------------------------ ripped in two

        // What one of the two that do it is up to. Below these, an animal feeds: 0 in, 1 teeth in, 2 out again.
        const int ToItsSide = 3, Lunges = 4, HasHold = 5, HasHalf = 6;

        /// <summary>
        /// Two take a body between them. Each goes round to its own side and waits there, they strike together, haul against each other until
        /// it gives (Remains.Stretch), and back away with a half each. If one is late it goes without it, and with nobody at all it comes
        /// apart just the same: what the sea takes is never left whole.
        /// </summary>
        void RipInTwo(Player p)
        {
            if (p.HalveAt == double.MaxValue || (p.S.LostLimbs & LimbFlags.Torn) != 0) return;
            if (p.HeldAt > 0) { if (Now >= p.HeldAt + Remains.Stretch) Halve(p); return; }
            if (!Fit(p.First, p) || !Fit(p.Second, p)) Pick(p);
            bool Has(Monster m) => m == null || m.Stage == HasHold;
            if (Now >= p.RipBy || (p.First != null || p.Second != null) && Has(p.First) && Has(p.Second)) Seize(p);
        }

        static bool Fit(Monster m, Player p) => m != null && !m.Dead && !m.Gone && !m.SendingOff && !m.Airborne && m.Corpse == p.Id && m.S.Action != MonsterAction.Stagger && m.S.Action != MonsterAction.Flee;

        /// <summary>Which two: one for either side, whoever can be there soonest without swimming through the other.</summary>
        void Pick(Player p)
        {
            float facing = SimMath.YawOf(p.S.Pose.HeadRot); var ahead = new Vector3(MathF.Sin(facing), 0, MathF.Cos(facing));
            // The left half goes to the left; ripped at the waist, the upper one goes to the right.
            p.PullWay = new Vector3(ahead.Z, 0, -ahead.X) * (p.Lengthwise ? -1 : 1);
            float Toll(Monster m, bool first)
            {
                var side = Remains.Side(p.PullWay, ahead, first, 0); var to = p.Body + side * 1.6f - m.S.Position; var off = SimMath.Flat(m.S.Position - p.Body);
                float toll = to.Length() + (Vector3.Dot(off, side) < 0.2f ? 1.5f : 0) + (m.S.Kind == MonsterKind.Hookmaw ? 8 : 0);
                return m.Stage >= ToItsSide && m == (first ? p.First : p.Second) ? toll * 0.5f : toll;   // no changing of minds half way
            }
            Monster a = null, b = null; float best = float.MaxValue;
            for (int i = 0; i < monsters.Count; i++)
            {
                if (!Fit(monsters[i], p)) continue;
                float one = Toll(monsters[i], true), other = Toll(monsters[i], false);
                if (a == null && b == null) { if (one < other) a = monsters[i]; else b = monsters[i]; }     // better one than none
                for (int j = 0; j < monsters.Count; j++)
                {
                    if (i == j || !Fit(monsters[j], p)) continue;
                    float both = one + Toll(monsters[j], false); if (both < best) { best = both; a = monsters[i]; b = monsters[j]; }
                }
            }
            foreach (var m in new[] { p.First, p.Second }) if (m != null && m != a && m != b && m.Corpse == p.Id && m.Stage >= ToItsSide) { m.Stage = 2; m.StageUntil = Now + 0.5; }
            p.First = a; p.Second = b;
            foreach (var m in new[] { a, b }) if (m != null && m.Stage < ToItsSide) { m.Stage = ToItsSide; m.Ready = false; m.Until = Math.Max(m.Until, Now + 6); }
        }

        Vector3 Teeth(Monster m) => m.S.Position + Vector3.Transform(Remains.Teeth(m.S.Kind) * m.S.Scale, m.S.Rotation);

        /// <summary>Both have it. From here on it is two halves that hang together, and everybody draws it that way.</summary>
        void Seize(Player p)
        {
            Monster Has(Monster m) => m != null && m.Corpse == p.Id && !m.Dead && (m.Stage == HasHold || Vector3.Distance(Teeth(m), p.Body) < 1.1f) ? m : null;
            var first = Has(p.First); var second = Has(p.Second);
            foreach (var m in new[] { p.First, p.Second })
                if (m != null && m != first && m != second && m.Corpse == p.Id) { m.Stage = 2; m.StageUntil = Now + 0.5; }
                else if (m != null && m.Stage != HasHold) { m.Stage = HasHold; SetAction(m, MonsterAction.GrabHold); }
            p.First = first; p.Second = second; p.HeldAt = Now; p.S.LostLimbs |= LimbFlags.Halved;
            Emit(new GameEvent { Type = EventType.CorpseHeld, A = p.Id, B = first?.S.Id ?? 0, C = second?.S.Id ?? 0, F = p.Lengthwise ? 1 : 0, P = p.Body, V = p.PullWay, Seed = NewSeed() });
            SpillBlood(p.Body, 15, p.Id);
        }

        /// <summary>It gives.</summary>
        void Halve(Player p)
        {
            Monster Still(Monster m) => m != null && m.Corpse == p.Id && !m.Dead && m.Stage == HasHold ? m : null;
            var first = Still(p.First); var second = Still(p.Second);
            p.S.LostLimbs |= LimbFlags.Halved; p.HalveAt = double.MaxValue; p.HalvedAt = Now;
            Emit(new GameEvent { Type = EventType.CorpseHalved, A = p.Id, B = first?.S.Id ?? 0, C = second?.S.Id ?? 0, F = p.Lengthwise ? 1 : 0, P = p.Body, V = p.PullWay, Seed = NewSeed() });
            SpillBlood(p.Body, 40, p.Id);
            foreach (var m in new[] { first, second }) if (m != null) { m.Stage = HasHalf; m.StageUntil = Now + rng.Range(1.9f, 2.4f); m.Until = Math.Max(m.Until, Now + 4); SetAction(m, MonsterAction.Thrash, true); }
        }

        /// <summary>One of the two, see RipInTwo.</summary>
        void Pull(Monster m, Player p)
        {
            bool first = m == p.First; float facing = SimMath.YawOf(p.S.Pose.HeadRot), size = m.S.Scale; var ahead = new Vector3(MathF.Sin(facing), 0, MathF.Cos(facing)); var up = Vector3.UnitY;
            var waist = Remains.Waist(p.Body, ahead); float held = p.HeldAt > 0 ? (float)(Now - p.HeldAt) : 0, given = p.HalvedAt > 0 ? (float)(Now - p.HalvedAt) : 0;
            var side = Remains.Side(p.PullWay, ahead, first, SimMath.Smooth(given / 0.7f)); var hold = waist + Remains.Hold(p.Lengthwise, first, side); var across = new Vector3(side.Z, 0, -side.X);
            if (m.Stage == ToItsSide)
            {
                float room = 0.55f + 0.35f * size; var post = hold + side * room; var from = Teeth(m) - hold; float outward = Vector3.Dot(from, side), off = (from - side * outward).Length();
                SetAction(m, MonsterAction.Feed);
                if (outward < 0.4f || outward > room + 1.3f || off > 0.35f + outward * 0.4f)
                {
                    m.Ready = false; var to = post + side * (0.45f * size) - m.S.Position;
                    Swim(m, Round(m, p, to), Math.Clamp(2.5f + to.Length() * 3, 4, m.Def.RushSpeed), 3);
                }
                else
                {
                    Haul(m, post + up * (0.05f * MathF.Sin((float)(Now * 5 % 1000) + m.S.Id)), -side, 4, 7);
                    m.Ready = Vector3.Dot(m.Dir, -side) > 0.93f && Vector3.Distance(Teeth(m), post) < 0.3f;
                }
                var other = first ? p.Second : p.First;
                if (Now >= p.HalveAt && m.Ready && (other == null || other.Ready || other.Stage > ToItsSide) || Now >= p.RipBy - 0.35)
                { m.Stage = Lunges; m.StageUntil = Now + m.Def.BiteHitTime; SetAction(m, MonsterAction.Bite, true); }
            }
            else if (m.Stage == Lunges)
            {
                // The jaws open on the way in and shut on the body.
                float way = Vector3.Distance(Teeth(m), hold), left = MathF.Max(dt, (float)(m.StageUntil - Now));
                Haul(m, hold, -side, Math.Clamp(way / left * 1.6f, 3, m.Def.RushSpeed), 10);
                if (Now >= m.StageUntil && way < 0.12f || Now >= m.StageUntil + 0.25) { m.Stage = HasHold; SetAction(m, MonsterAction.GrabHold); Mouthful(m, p, p.Body); }
            }
            else if (m.Stage == HasHold)
            {
                // Now one gains, now the other, and all the while it gets longer.
                float t = held * 2 * MathF.PI; var sway = p.PullWay * (0.05f * MathF.Sin(t * 1.2f)) + up * (0.025f * MathF.Sin(t * 2.1f + (first ? 0 : 2)));
                Haul(m, hold + side * Remains.Strain(held) + sway, -side + across * (0.10f * MathF.Sin(t * 2.6f + (first ? 1 : 3))), 5, 6);
                if (p.HeldAt == 0 && Now >= p.RipBy + 1) { m.Stage = 2; m.StageUntil = Now + 0.5; }
            }
            else
            {
                // Backwards, with its half, so that it can still be seen, and shaking it.
                float t = given * 2 * MathF.PI; var away = side * Remains.Recoil(given) + up * ((first ? 0.05f : -0.09f) * MathF.Min(given, 2));
                Haul(m, hold + away, -side + across * (0.22f * MathF.Sin(t * 0.9f + (first ? 0 : 2))) + up * (0.12f * MathF.Sin(t * 0.7f + (first ? 1 : 0))), 5, 4);
                if (Now >= m.StageUntil) { m.Stage = 2; m.StageUntil = Now + rng.Range(0.8f, 1.2f); SetAction(m, MonsterAction.Feed); if (first) p.First = null; else p.Second = null; }
            }
        }

        /// <summary>For an animal with its teeth in something: puts them where they are wanted, also backwards, and turns it to look that way.</summary>
        void Haul(Monster m, Vector3 teeth, Vector3 look, float fastest, float turn)
        {
            var pos = m.S.Position; var before = m.Dir; m.Dir = SimMath.RotateTowards(m.Dir, SimMath.SafeNormalize(look, m.Dir), turn * dt); m.Shove = Vector3.Zero;
            var way = teeth - Vector3.Transform(Remains.Teeth(m.S.Kind) * m.S.Scale, SimMath.Look(m.Dir, m.Roll)) - pos; float far = way.Length();
            var next = far < 1e-4f ? pos : pos + way * (MathF.Min(fastest * dt, far * MathF.Min(1, 16 * dt)) / far);
            m.Speed = MathF.Max(0, Vector3.Dot(next - pos, m.Dir) / dt);
            Constrain(m, pos, ref next, m.Radius); Settle(m, pos, next, before);
        }

        /// <summary>The way to go to get there without swimming through the space between a body and its owner, who watches from behind it.</summary>
        static Vector3 Round(Monster m, Player p, Vector3 to)
        {
            float facing = SimMath.YawOf(p.S.Pose.HeadRot); var ahead = new Vector3(MathF.Sin(facing), 0, MathF.Cos(facing)); var across = new Vector3(ahead.Z, 0, -ahead.X); const float wide = 1.9f;
            var rel = m.S.Position - p.Body; float along = Vector3.Dot(rel, ahead), aside = Vector3.Dot(rel, across), high = MathF.Abs(rel.Y);
            if (p.Alive || along > 0.1f || along < -Remains.Behind - 2 || MathF.Abs(aside) > wide || high > 2.5f) return to;
            float press = 1 - MathF.Abs(aside) / wide, out_ = MathF.Abs(aside) > 0.05f ? MathF.Sign(aside) : Vector3.Dot(to, across) < 0 ? -1 : 1;
            return SimMath.SafeNormalize(to, m.Dir) + across * (out_ * 2.6f * press) + new Vector3(0, -0.6f * press, 0);
        }

        // ------------------------------------------------------------------ feeding on it

        /// <summary>Tearing at a body: in, teeth in, a shake, out, and in again.</summary>
        void Feast(Monster m)
        {
            var p = Find(m.Corpse);
            if (p == null || Now >= m.Until) { m.Corpse = 0; SetAction(m, MonsterAction.Cruise); Wander(m); return; }
            // Once its owner is back on the beach the water over the spot stays busy a little longer.
            if (p.Sunk && !p.Alive) m.Point = p.Body;
            var body = m.Point; var to = body - m.S.Position; float d = to.Length(), head = m.Def.HeadLength * m.S.Scale; bool big = m.S.Kind == MonsterKind.Hookmaw;
            m.S.Rage01 = 1; m.Avoid *= 0.35f;
            if (m.Stage >= ToItsSide) { if (m == p.First || m == p.Second) { Pull(m, p); return; } m.Stage = 2; m.StageUntil = Now + 0.5; }
            // While two of them pull it apart, and just after, the others hold off, low and wide and beyond it, so that it can be seen.
            bool parting = p.HalveAt < double.MaxValue && Now > p.HalveAt - 0.4 || p.HalvedAt > 0 && Now < p.HalvedAt + 1.2;
            if (parting)
            {
                var wide = body + new Vector3(MathF.Sin(m.Bearing), -0.5f, MathF.Cos(m.Bearing)) * (big ? 8 : 4.5f);
                if (m.Stage != 2) SetAction(m, MonsterAction.Feed);
                Swim(m, Round(m, p, wide - m.S.Position), Hurry(m, big ? 3.5f : 5, d), 2.5f); m.Stage = 2; m.StageUntil = Now + 0.3; return;
            }
            if (m.Stage == 0)
            {
                m.Horizon = d; SetAction(m, MonsterAction.Feed);
                Swim(m, d < 1.2f ? to : Round(m, p, to), Math.Clamp(2.5f + d * 2, 3.5f, m.Def.RushSpeed * 0.85f), 2.2f);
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
                var spot = body + new Vector3(MathF.Sin(m.Bearing), -0.35f, MathF.Cos(m.Bearing)) * (big ? 6 : 2.6f);
                Swim(m, Round(m, p, spot - m.S.Position), Hurry(m, big ? 3.5f : 4.5f, d), 2);
                if (Now >= m.StageUntil || Vector3.DistanceSquared(spot, m.S.Position) < 0.8f) { m.Stage = 0; m.StageUntil = Now + 2.5; }
            }
        }

        /// <summary>Whoever is still far off comes as fast as it can. A body is watched for five seconds, and nobody wants to see them dawdle.</summary>
        static float Hurry(Monster m, float calm, float far) => MathF.Max(calm, MathF.Min(m.Def.RushSpeed * 0.85f, 1.2f * (far - 3)));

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
                    p.NextTear = Now + Math.Clamp((p.DiedAt + SimTuning.TearBy - 0.3 - Now) / Math.Max(1, left), 0.3, left < 2 ? 1.5 : 0.9) * rng.Range(0.8f, 1.05f);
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
            if (p.HalveAt < double.MaxValue) { if (p.HeldAt == 0) Seize(p); Halve(p); }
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
