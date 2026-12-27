using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // Everything lying about: flying, sticking, floating, sinking, burning down and blowing up.
    public sealed partial class ServerWorld
    {
        sealed class Loose
        {
            public readonly WorldItemState S = new WorldItemState();
            public double DiesAt = double.MaxValue;
            public double BaitUntil;        // in the water and smelling until then
            public double FuseAt;           // when it goes off, 0 = not burning
            public bool Buoyant, Bolt, Wet, Gone;
            public float Damage;            // left in it: what the first animal it hits will take at full speed
            public float DepthHere = 100, Roll;
        }

        readonly List<Loose> loose = new List<Loose>(SimTuning.MaxItems);
        int itemBeat;

        Loose FindLoose(int id) { if (id != 0) for (int i = 0; i < loose.Count; i++) if (loose[i].S.Id == id && !loose[i].Gone) return loose[i]; return null; }

        /// <summary>Where it really is; things stuck in an animal bend along with its body.</summary>
        Vector3 PlaceOf(Loose l)
        {
            if (l.S.Frame != AnchorKind.Monster) return State.WorldPosition(l.S);
            var m = FindMonster(l.S.FrameId); return m == null ? l.S.Position : MonsterBody.ToWorld(m.S, m.Trail, l.S.Position);
        }

        /// <summary>Puts a pile into the world, in the air and moving. It finds its own way to the ground or the water.</summary>
        Loose SpawnLoose(ItemStack stack, Vector3 at, Quaternion rot, Vector3 velocity, byte thrownBy)
        {
            if (loose.Count >= SimTuning.MaxItems) MakeRoom();
            var l = new Loose { DiesAt = Now + SimTuning.ItemLifetime, Buoyant = stack.IsEmpty || LooseTable.Floats(stack.Id) };
            l.S.Id = NewId(); l.S.Stack = stack; l.S.Motion = ItemMotion.Flying; l.S.Frame = AnchorKind.World; l.S.Position = at; l.S.Rotation = rot;
            l.S.Velocity = velocity; l.S.ThrownBy = thrownBy; l.S.SpawnedAt = Now;
            if (Fuse.IsLit(stack)) l.FuseAt = Now + Fuse.Left(stack);
            if (stack.Id == ItemId.LeviathanHeart) l.DiesAt = double.MaxValue;
            float depth = WorldGen.Depth(at.X, at.Z); l.Wet = depth > 0 && at.Y < sea.Height(at.X, at.Z, OceanWaves.ShoreFactor(depth));
            loose.Add(l); State.Items[l.S.Id] = l.S;
            return l;
        }

        void SpawnGift(ItemId id, float x, float z)
        { var l = SpawnLoose(new ItemStack(id), new Vector3(x, WorldGen.Height(x, z) + 0.05f, z), Quaternion.Identity, Vector3.Zero, 0); l.S.Motion = ItemMotion.Resting; l.DiesAt = double.MaxValue; }

        /// <summary>The beach is full: the oldest thing nobody would miss goes.</summary>
        void MakeRoom()
        {
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < loose.Count; i++)
                {
                    var l = loose[i];
                    if (l.Gone || l.S.ContainerId != 0 || l.DiesAt == double.MaxValue || (pass == 0 && (l.S.Motion == ItemMotion.Flying || l.S.Motion == ItemMotion.Embedded || HasTether(l)))) continue;
                    Vanish(l); State.Items.Remove(l.S.Id); return; // the list itself is tidied at the end of TickItems; somebody may be walking it
                }
        }

        void Vanish(Loose l)
        {
            l.Gone = true; State.Items.Remove(l.S.Id); DropTethersOn(l);
            if (l.S.ContainerId != 0) State.Containers.Remove(l.S.ContainerId);
        }

        void TickItems()
        {
            itemBeat++;
            for (int i = 0, n = loose.Count; i < n; i++)
            {
                var l = loose[i];
                if (l.Gone) continue;
                if (Now >= l.DiesAt) { Vanish(l); continue; }
                if (l.FuseAt > 0)
                {
                    l.S.Stack = Fuse.With(l.S.Stack, (float)(l.FuseAt - Now));
                    if (Now >= l.FuseAt) { var at = PlaceOf(l); byte by = l.S.ThrownBy; Vanish(l); Explode(at, by, null); continue; }
                }
                if (l.BaitUntil > 0) { if (Now >= l.BaitUntil) { Vanish(l); continue; } if ((itemBeat + i) % 45 == 0) SpillBlood(l.S.Position, 4); }
                switch (l.S.Motion)
                {
                    case ItemMotion.Flying: Hurl(l); break;
                    case ItemMotion.Floating: Bob(l, (itemBeat + i) % 8 == 0); break;
                    case ItemMotion.Sinking: Sink(l); break;
                }
            }
            for (int i = loose.Count - 1; i >= 0; i--) if (loose[i].Gone) { State.Items.Remove(loose[i].S.Id); loose.RemoveAt(i); }
        }

        static bool Points(ItemDef d) => d != null && ((d.Tool & (ToolClass.Stab | ToolClass.Tethered)) != 0 && (d.Tool & ToolClass.Throwable) != 0 || d.Id == ItemId.BallistaBolt);

        // ------------------------------------------------------------------ in the air

        void Hurl(Loose l)
        {
            var s = l.S; var def = s.Stack.IsEmpty ? null : ItemTable.Get(s.Stack.Id); bool points = Points(def);
            s.Velocity.Y -= 9.81f * (l.Bolt ? SimTuning.BoltGravity : 1) * dt;
            if (l.Wet)
            {
                // Water stops a coconut in a metre and lets a spear run on a good deal further.
                s.Velocity *= MathF.Exp((points ? -1.1f : -4.5f) * dt);
                if (s.Velocity.LengthSquared() < (points ? 6 : 2.5f)) { s.Motion = l.Buoyant ? ItemMotion.Floating : ItemMotion.Sinking; l.Damage = 0; return; }
            }
            var a = s.Position; var b = a + s.Velocity * dt;
            if (points) s.Rotation = PointAlong(SimMath.SafeNormalize(s.Velocity, -Vector3.UnitY));
            else if (!l.Wet) { l.Roll = MathF.Min(9, s.Velocity.Length() * 0.8f); var axis = SimMath.SafeNormalize(new Vector3(s.Velocity.Z, 0.2f, -s.Velocity.X), Vector3.UnitX); s.Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis, l.Roll * dt) * s.Rotation); }

            if (l.Damage > 0 || l.FuseAt > 0)
            {
                Monster struck = null; float near = float.MaxValue; MonsterPart part = MonsterPart.Body; Vector3 bind = default, world = default;
                for (int i = 0; i < monsters.Count; i++)
                {
                    var m = monsters[i];
                    if (m.Dead || !HitTest(m, a, b, points ? 0.05f : 0.10f, out var pt, out var bd, out var wd)) continue;
                    float d = Vector3.DistanceSquared(a, wd); if (d < near) { near = d; struck = m; part = pt; bind = bd; world = wd; }
                }
                if (struck != null) { Strike(l, def, struck, part, bind, world); return; }
            }
            for (int i = 0; i < rafts.Count; i++)
            {
                var r = rafts[i];
                if (SimMath.FlatDistanceSquared(r.Centre, b) > (r.Reach + 1.5f) * (r.Reach + 1.5f)) continue;
                var la = r.S.ToLocal(a); var lb = r.S.ToLocal(b) - Vector3.Transform(r.S.Velocity, Quaternion.Conjugate(r.S.Rotation)) * dt;
                if (la.Y < -0.12f || lb.Y > 0.05f) continue;
                float t = la.Y <= 0.05f ? 0 : (la.Y - 0.05f) / MathF.Max(1e-4f, la.Y - lb.Y); var on = Vector3.Lerp(la, lb, Math.Clamp(t, 0, 1));
                if (!RaftBuilding.OverDeck(r.S, on)) continue;
                on.Y = 0.05f; Touchdown(l, def, points, r, r.S.ToWorld(on), Vector3.Transform(Vector3.UnitY, r.S.Rotation), on);
                return;
            }
            float ground = WorldGen.Height(b.X, b.Z);
            if (b.Y <= ground + 0.05f)
            {
                // Step back to about where it went in; a second look is plenty for something the size of a coconut.
                float over = a.Y - (WorldGen.Height(a.X, a.Z) + 0.05f), under = ground + 0.05f - b.Y; var at = Vector3.Lerp(a, b, over > 0 ? over / (over + under) : 0);
                at.Y = WorldGen.Height(at.X, at.Z) + 0.05f; Touchdown(l, def, points, null, at, WorldGen.Normal(at.X, at.Z), at);
                return;
            }
            s.Position = b; l.DepthHere = -ground;
            if (ground >= 0) { l.Wet = false; return; }
            float surface = sea.Height(b.X, b.Z, OceanWaves.ShoreFactor(-ground)); bool wet = b.Y < surface;
            if (wet && !l.Wet) Plunge(l, def, new Vector3(b.X, surface, b.Z));
            l.Wet = wet;
        }

        void Plunge(Loose l, ItemDef def, Vector3 at)
        {
            float mass = def == null ? 8 : def.Weight * l.S.Stack.Count, size = Math.Clamp(0.12f + 0.025f * mass * l.S.Velocity.Length(), 0.12f, 1);
            Emit(new GameEvent { Type = EventType.Splash, P = at, F = size, V = l.S.Velocity, A = l.S.Id, B = l.S.ThrownBy });
            HearSplash(at, size, Find(l.S.ThrownBy));
            if (def == null || (def.Tool & ToolClass.Bait) == 0 || l.BaitUntil > 0) return;
            l.BaitUntil = Now + (def.Id == ItemId.ChumBucket ? SimTuning.BucketSeconds : SimTuning.MeatSeconds * Math.Min(3, (int)l.S.Stack.Count)); l.Damage = 0;
            SpillBlood(at, (float)(l.BaitUntil - Now));
            for (int i = 0; i < monsters.Count; i++)
            {
                // Those with nothing better to do come and eat; those busy with somebody close by are told by the hunt clock.
                var m = monsters[i];
                if (!Available(m) || Vector3.DistanceSquared(m.S.Position, at) > m.Def.SmellRange * m.Def.SmellRange * 0.5f) continue;
                m.FoodItem = l.S.Id; m.FoodBody = 0; m.Stage = 0; m.Until = l.BaitUntil; m.Point = at; SetAction(m, MonsterAction.Feed);
            }
        }

        Loose NearestBait(Vector3 at)
        {
            Loose best = null; float near = SimTuning.BaitRange * SimTuning.BaitRange;
            for (int i = 0; i < loose.Count; i++)
            {
                var l = loose[i];
                if (l.BaitUntil <= Now || l.Gone) continue;
                float d = Vector3.DistanceSquared(l.S.Position, at); if (d < near) { near = d; best = l; }
            }
            return best;
        }
        bool BaitNear(Vector3 at) => NearestBait(at) != null;

        /// <summary>Weapon models lie along +Y, business end up.</summary>
        static Quaternion PointAlong(Vector3 dir)
        {
            float dot = dir.Y;
            if (dot < -0.9999f) return Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
            return Quaternion.Normalize(new Quaternion(Vector3.Cross(Vector3.UnitY, dir), 1 + dot));
        }

        // ------------------------------------------------------------------ arriving

        void Strike(Loose l, ItemDef def, Monster m, MonsterPart part, Vector3 bind, Vector3 world)
        {
            var s = l.S; var dir = SimMath.SafeNormalize(s.Velocity, m.Dir); byte by = s.ThrownBy;
            if (l.FuseAt > 0 && part == MonsterPart.MouthInside) { Vanish(l); Explode(world, by, m); return; } // down the hatch
            float speed = (s.Velocity - m.S.Velocity).Length(), amount = l.Damage * (l.Bolt ? 1 : Math.Clamp(speed / SimTuning.ThrowFullSpeed, 0.3f, 1.25f)); bool points = Points(def);
            l.Damage = 0; m.Shove += dir * (MathF.Min(2, def.Weight * speed * 0.25f) / (1 + 6 * m.Radius));
            Wound(m, part, amount, by, bind, dir);
            bool broken = def.MaxDurability > 0 && Wear(ref s.Stack);
            if (broken) { Vanish(l); return; }
            if (points && speed > SimTuning.EmbedSpeed && !m.Gone)
            {
                // A point that bites turns inwards: nothing sticks to a hide by lying along it.
                dir = SimMath.SafeNormalize(dir - 0.9f * Vector3.Transform(SimMath.SafeNormalize(new Vector3(bind.X, bind.Y, 0), Vector3.UnitY), m.S.Rotation), dir);
                s.Motion = ItemMotion.Embedded; s.Frame = AnchorKind.Monster; s.FrameId = m.S.Id; s.Position = bind;
                s.Rotation = Quaternion.Normalize(Quaternion.Conjugate(m.S.Rotation) * PointAlong(dir)); s.Velocity = Vector3.Zero; l.DiesAt = Now + SimTuning.ItemLifetime;
                Emit(new GameEvent { Type = EventType.ItemEmbedded, A = s.Id, B = (int)AnchorKind.Monster, C = m.S.Id, P = world, V = dir });
                return;
            }
            s.Position = world - dir * 0.15f; s.Velocity = dir * (-0.2f * speed) + new Vector3(0, 1, 0);
        }

        void Touchdown(Loose l, ItemDef def, bool points, Raft r, Vector3 at, Vector3 normal, Vector3 local)
        {
            var s = l.S; float speed = s.Velocity.Length(); var dir = SimMath.SafeNormalize(s.Velocity, -Vector3.UnitY);
            if (r != null) s.Velocity -= r.S.Velocity;
            if (!points && speed > 3.2f && !l.Wet)
            {
                // One or two hops before it settles.
                float into = Vector3.Dot(s.Velocity, normal); if (into < 0) s.Velocity -= normal * (into * 1.3f);
                s.Velocity *= 0.5f; s.Position = at + normal * 0.03f; l.Damage = 0;
                if (r != null) s.Velocity += r.S.Velocity;
                return;
            }
            bool sticks = points && speed > SimTuning.EmbedSpeed; float yaw = MathF.Atan2(dir.X, dir.Z);
            // Long things lie down, round things stay as they came to rest.
            var lying = sticks ? PointAlong(dir) : IsLong(def) ? SimMath.Tilt(normal) * SimMath.Yaw(yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2) : SimMath.Tilt(normal) * SimMath.Yaw(yaw);
            s.Motion = sticks ? ItemMotion.Embedded : ItemMotion.Resting; s.Velocity = Vector3.Zero; l.Damage = 0; l.Wet = false;
            if (r != null) { s.Frame = AnchorKind.Raft; s.FrameId = r.S.Id; s.Position = local; s.Rotation = Quaternion.Normalize(Quaternion.Conjugate(r.S.Rotation) * lying); }
            else { s.Frame = AnchorKind.World; s.FrameId = 0; s.Position = at; s.Rotation = lying; }
            if (sticks) Emit(new GameEvent { Type = EventType.ItemEmbedded, A = s.Id, B = (int)(r != null ? AnchorKind.Raft : AnchorKind.World), C = s.FrameId, P = at, V = dir });
        }

        static bool IsLong(ItemDef d) => d != null && (d.Category == ItemCategory.Tool || d.Category == ItemCategory.Weapon) && d.Reach > 0.3f && d.Id != ItemId.BoomCoconut && d.Id != ItemId.ChumBucket;

        // ------------------------------------------------------------------ in the water

        void Bob(Loose l, bool look)
        {
            var s = l.S; var pos = s.Position;
            if (look) l.DepthHere = WorldGen.Depth(pos.X, pos.Z);
            var drift = WorldGen.Current(pos.X, pos.Z); var want = new Vector3(drift.X, 0, drift.Y);
            for (int i = 0; i < rafts.Count; i++)
            {
                // Bumps along the outside of a hull instead of coming up through the deck.
                var r = rafts[i];
                if (SimMath.FlatDistanceSquared(r.Centre, pos) > (r.Reach + 0.8f) * (r.Reach + 0.8f) || !RaftBuilding.OverDeck(r.S, r.S.ToLocal(pos), 0.25f)) continue;
                want = SimMath.Flat(r.S.Velocity) + SimMath.SafeNormalize(SimMath.Flat(pos - r.Centre), Vector3.UnitX) * 1.6f;
            }
            float ease = MathF.Min(1, 1.5f * dt), surface = sea.Height(pos.X, pos.Z, OceanWaves.ShoreFactor(l.DepthHere));
            s.Velocity.X += (want.X - s.Velocity.X) * ease; s.Velocity.Z += (want.Z - s.Velocity.Z) * ease;
            float rise = (surface - 0.03f - pos.Y) * 5; s.Velocity.Y = Math.Clamp(rise, -4, 1.8f);
            pos += s.Velocity * dt; s.Position = pos; l.Wet = true;
            if (look && !s.Stack.IsEmpty)
            {
                // Eases round to lying flat, the way a log would.
                var flat = IsLong(ItemTable.Get(s.Stack.Id)) ? SimMath.Yaw(SimMath.YawOf(s.Rotation)) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2) : SimMath.Yaw(SimMath.YawOf(s.Rotation));
                s.Rotation = Quaternion.Normalize(Quaternion.Slerp(s.Rotation, flat, 0.15f));
            }
            if (l.DepthHere > 0.12f) return;
            s.Motion = ItemMotion.Resting; s.Position = new Vector3(pos.X, WorldGen.Height(pos.X, pos.Z) + 0.05f, pos.Z); s.Velocity = Vector3.Zero; l.Wet = false;
        }

        void Sink(Loose l)
        {
            var s = l.S; s.Velocity = new Vector3(s.Velocity.X * (1 - 1.5f * dt), SimMath.Approach(s.Velocity.Y, -1.5f, 4 * dt), s.Velocity.Z * (1 - 1.5f * dt));
            var pos = s.Position + s.Velocity * dt; float ground = WorldGen.Height(pos.X, pos.Z);
            if (pos.Y > ground + 0.05f) { s.Position = pos; return; }
            Touchdown(l, s.Stack.IsEmpty ? null : ItemTable.Get(s.Stack.Id), false, null, new Vector3(pos.X, ground + 0.05f, pos.Z), WorldGen.Normal(pos.X, pos.Z), pos);
        }

        /// <summary>The deck under some things is gone: they fall.</summary>
        void RehomeItems(Raft r)
        {
            for (int i = 0; i < loose.Count; i++)
            {
                var s = loose[i].S;
                if (s.Frame != AnchorKind.Raft || s.FrameId != r.S.Id || r.S.Cells.ContainsKey(RaftBuilding.CellAt(s.Position))) continue;
                var at = r.S.ToWorld(s.Position); var rot = r.S.Rotation * s.Rotation;
                LetFall(loose[i], at - new Vector3(0, 0.3f, 0), rot, r.S.Velocity);
            }
        }

        void DropEmbedded(Monster m)
        {
            for (int i = 0; i < loose.Count; i++)
                if (loose[i].S.Frame == AnchorKind.Monster && loose[i].S.FrameId == m.S.Id) LetFall(loose[i], PlaceOf(loose[i]), m.S.Rotation * loose[i].S.Rotation, Vector3.Zero);
        }

        void LetFall(Loose l, Vector3 at, Quaternion rot, Vector3 velocity)
        {
            var s = l.S; s.Motion = ItemMotion.Flying; s.Frame = AnchorKind.World; s.FrameId = 0; s.Position = at; s.Rotation = Quaternion.Normalize(rot); s.Velocity = velocity;
            l.DepthHere = WorldGen.Depth(at.X, at.Z); l.Wet = l.DepthHere > 0 && at.Y < sea.Height(at.X, at.Z, OceanWaves.ShoreFactor(l.DepthHere)); l.Damage = 0;
        }

        /// <summary>One use. True when that was the last one. Odds decide the fraction, so a 90-use blade lasts 90 uses on average.</summary>
        bool Wear(ref ItemStack s)
        {
            var d = ItemTable.Get(s.Id);
            if (d == null || d.MaxDurability <= 0 || s.Id == ItemId.Torch) return false;
            float cost = 1000f / d.MaxDurability; int whole = (int)cost; if (rng.Chance(cost - whole)) whole++;
            if (s.Durability <= whole) { s = ItemStack.Empty; return true; }
            s.Durability -= (ushort)whole; return false;
        }

        // ------------------------------------------------------------------ boom

        /// <summary>Counts down whatever is fizzing in somebody's hands, holsters and pockets.</summary>
        void TickFuses(Player p)
        {
            Burn(p, p.Inv.Hands); Burn(p, p.Inv.Belt); Burn(p, p.Inv.Pack);
        }

        void Burn(Player p, ItemStack[] slots)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (!Fuse.IsLit(slots[i])) continue;
                float left = Fuse.Left(slots[i]) - dt;
                if (left > 0.005f) { slots[i] = Fuse.With(slots[i], left); if (slots == p.Inv.Hands) MirrorHands(p); continue; }
                var at = slots == p.Inv.Hands ? p.HandAt((Hand)i) : p.Body; var jaws = FindMonster(p.S.GrabbedBy);
                slots[i] = ItemStack.Empty; InventoryOps.Touch(p.Inv); MirrorHands(p); Explode(at, p.Id, jaws);
                return;
            }
        }

        /// <summary>A boom coconut going off. inside is the animal that swallowed it, if any.</summary>
        void Explode(Vector3 at, byte by, Monster inside)
        {
            float power = ItemTable.Get(ItemId.BoomCoconut).ThrowDamage, reach = SimTuning.BlastRadius, depth = WorldGen.Depth(at.X, at.Z);
            bool under = depth > 0 && at.Y < sea.Height(at.X, at.Z, OceanWaves.ShoreFactor(depth));
            Emit(new GameEvent { Type = EventType.Explosion, P = at, F = reach, C = under || inside != null ? 1 : 0 });
            if (inside != null && !inside.Dead)
            {
                if (inside.S.Kind != MonsterKind.Leviathan && inside.Health <= inside.Def.InsideBlast) BurstMonster(inside, by);
                else Wound(inside, MonsterPart.MouthInside, inside.Def.InsideBlast / inside.Def.Multiplier(MonsterPart.MouthInside), by, new Vector3(0, 0, inside.Def.HeadLength * 0.5f), inside.Dir);
            }
            for (int i = 0; i < monsters.Count; i++)
            {
                var m = monsters[i];
                if (m == inside || m.Dead || SimMath.FlatDistance(m.S.Position, at) > m.Def.Length * m.S.Scale + reach) continue;
                float near = reach; int part = -1;
                for (int k = 0; k < m.Def.Parts.Length; k++)
                {
                    var ps = m.Def.Parts[k];
                    if (ps.Part == MonsterPart.MouthInside || m.S.HasLost(ps.Part)) continue;
                    float d = Vector3.Distance(MonsterBody.ToWorld(m.S, m.Trail, ps.Centre), at) - ps.Radius * m.S.Scale; if (d < near) { near = d; part = k; }
                }
                if (part < 0) continue;
                var ps2 = m.Def.Parts[part]; var world = MonsterBody.ToWorld(m.S, m.Trail, ps2.Centre); var dir = SimMath.SafeNormalize(world - at, Vector3.UnitY); float f = Falloff(near);
                m.Shove += dir * (6 * f / (0.7f + m.Radius));
                Wound(m, ps2.Part, power * f, by, MonsterBody.ToBind(m.S, m.Trail, world - dir * (ps2.Radius * m.S.Scale), ps2.Centre.Z), dir);
            }
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var p = active[i];
                if (!p.Alive) continue;
                float f = Falloff(Vector3.Distance(p.Body, at)); if (f > 0) Hurt(p, power * f, DeathCause.Explosion, 0, SimMath.SafeNormalize(p.Body - at, Vector3.UnitY) * (12 * f));
            }
            for (int i = rafts.Count - 1; i >= 0; i--)
            {
                var r = rafts[i];
                if (SimMath.FlatDistance(r.Centre, at) > r.Reach + reach) continue;
                PushRaft(r, at, SimMath.SafeNormalize(SimMath.Flat(r.Centre - at), Vector3.UnitX) * MathF.Min(500, r.Mass));
                squeezed.Clear(); foreach (var kv in r.S.Cells) if (Vector3.Distance(r.S.ToWorld(kv.Key.LocalCentre), at) < reach) squeezed.Add(kv.Key);
                for (int k = 0; k < squeezed.Count; k++)
                {
                    if (!r.S.Cells.ContainsKey(squeezed[k])) continue;
                    var c = r.S.ToWorld(squeezed[k].LocalCentre); DamageCell(r, squeezed[k], power * Falloff(Vector3.Distance(c, at)) * SimTuning.BlastOnWood, 0, c, SimMath.SafeNormalize(c - at, Vector3.UnitY) * 6);
                }
            }
            hit.Clear(); foreach (var kv in State.Structures) if (Vector3.Distance(State.WorldPosition(kv.Value) + new Vector3(0, 0.5f, 0), at) < reach) hit.Add(kv.Key);
            for (int i = 0; i < hit.Count; i++)
                if (State.Structures.TryGetValue(hit[i], out var st)) { var c = State.WorldPosition(st) + new Vector3(0, 0.5f, 0); HurtStructure(st, power * Falloff(Vector3.Distance(c, at)) * SimTuning.BlastOnWood, SimMath.SafeNormalize(c - at, Vector3.UnitY) * 6); }
            for (int i = 0; i < loose.Count; i++)
            {
                var l = loose[i]; if (l.Gone || l.S.Frame == AnchorKind.Monster) continue;
                var c = PlaceOf(l); float f = Falloff(Vector3.Distance(c, at)); if (f <= 0) continue;
                if (l.S.Stack.Id == ItemId.BoomCoconut) { double soon = Now + rng.Range(0.08f, 0.3f); l.FuseAt = l.FuseAt > 0 ? Math.Min(l.FuseAt, soon) : soon; } // one sets off the next
                if (l.S.Motion == ItemMotion.Resting) LetFall(l, c + new Vector3(0, 0.1f, 0), State.WorldRotation(l.S), SimMath.SafeNormalize(c - at + new Vector3(0, 0.6f, 0), Vector3.UnitY) * (7 * f));
            }
            HearSplash(at, 2.2f, null);
        }

        readonly List<int> hit = new List<int>(32);
        static float Falloff(float d) => Math.Clamp((SimTuning.BlastRadius - d) / (SimTuning.BlastRadius - SimTuning.BlastCore), 0, 1);
    }
}
