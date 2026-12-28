using System;
using System.Collections.Generic;
using System.Numerics;

namespace Chum.Core
{
    // Bodies: poses, water, hunger, bleeding, dying, washing ashore.
    public sealed partial class ServerWorld
    {
        sealed class Player
        {
            public readonly byte Id;
            public readonly PlayerState S;
            public Inventory Inv = new Inventory();
            public double JoinedAt, AliveSince;

            // Where the body is, worked out once a tick.
            public bool Wet;                // in the water, not over a deck
            public bool Reachable;          // wet, and deep enough for something with teeth
            public float Depth, Surface;    // still-water depth and wave height at the player
            public int OnRaft;              // raft whose deck they are over, 0 if none
            public double WetSince = -1000, DrySince;

            // Pose checking.
            public double PoseAt;
            public Vector3 TeleportTo; public double TeleportUntil;

            // Hands.
            public readonly double[] NextSwing = new double[2], NextPull = new double[2];
            public double NextStroke, NextTorchTick, NextNoise;
            public float CommandBudget = SimTuning.MaxCommandsPerSecond;
            public int OpenContainer;

            public float Breath = SimTuning.BreathSeconds;
            public DeathCause HurtBy; public int HurtByMonster; public double HurtAt = -1000;

            // The hunt (ServerWorld.Hunt.cs).
            public double FullAt = -1;      // when the meter reached 1 this time
            public double NextBiteAt, LastBiteAt = -1000;
            public Vector3 LastBiteFrom;
            public int BitesTaken;
            public double NextRecruit, NextReinforce;
            public bool PartyCalled;
            public float Window = Tuning.SafeWindowSeconds; // seconds a full meter takes in this water
            public bool Lured;              // bait close by has the pack's attention
            public int Orders;              // attack runs ordered since the last time they were out of reach
            public Vector3 LastWater;       // where they were last within reach
            public double OutOfReachSince;
            public readonly WaterPaths Paths = new WaterPaths();
            public double NextShake, HeldSince;

            // The body, once the sea has it.
            public bool Sunk;                       // dead in the sea: the body sinks and is torn at
            public Vector3 RemainsFrom; public float RemainsSurface, RemainsFloor;
            public double DiedAt, NextTear;
            public double HalveAt = double.MaxValue, RipBy, HeldAt, HalvedAt;    // ripped in two: not before, at the latest, when both had hold of it, when it gave (0: not yet)
            public bool Lengthwise; public Vector3 PullWay; public Monster First, Second;

            public Player(byte id) { Id = id; S = new PlayerState { Id = id }; }

            public bool Alive => S.Life == LifeState.Alive;
            public Vector3 Head => S.Pose.Head;
            public Vector3 Body => S.Pose.Head - new Vector3(0, SimTuning.BodyBelowHead, 0);
            public Vector3 HandAt(Hand h) => h == Hand.Left ? S.Pose.HandL : S.Pose.HandR;
            public bool HasArm(Hand h) => (S.LostLimbs & (h == Hand.Left ? LimbFlags.ArmLeft : LimbFlags.ArmRight)) == 0;
        }

        readonly Player[] players = new Player[Tuning.MaxPlayers + 1]; // by id
        readonly List<Player> active = new List<Player>(Tuning.MaxPlayers); // by ascending id
        int arrivals;

        Player Find(byte id) => id <= Tuning.MaxPlayers ? players[id] : null;

        // ------------------------------------------------------------------ poses

        void AcceptPose(Player p, in PlayerPose pose)
        {
            if (!p.Alive || p.S.GrabbedBy != 0) return;
            if (!SimMath.IsFinite(pose.Head) || !SimMath.IsFinite(pose.HandL) || !SimMath.IsFinite(pose.HandR)) return;
            var head = pose.Head;
            if (p.TeleportUntil > Now)
            {
                // We just moved this body; whatever was in flight from the old place is stale.
                if (Vector3.Distance(head, p.TeleportTo) > 10) return;
                p.TeleportUntil = 0; p.PoseAt = Now;
            }
            else
            {
                float allowed = 4 + 45 * (float)(Now - p.PoseAt + 0.1);
                if (Vector3.DistanceSquared(head, p.S.Pose.Head) > allowed * allowed) return;
                p.PoseAt = Now;
            }
            head.X = Math.Clamp(head.X, -2000, 2000); head.Z = Math.Clamp(head.Z, -2000, 2000); head.Y = Math.Clamp(head.Y, -90, 300);
            const float arm = Tuning.ReachMax + 0.4f;
            ref var s = ref p.S.Pose;
            s = pose;
            s.Head = head;
            s.HandL = head + SimMath.ClampLength(pose.HandL - pose.Head, arm); s.HandR = head + SimMath.ClampLength(pose.HandR - pose.Head, arm);
            s.HeadRot = SimMath.SafeRotation(pose.HeadRot); s.HandLRot = SimMath.SafeRotation(pose.HandLRot); s.HandRRot = SimMath.SafeRotation(pose.HandRRot);
            s.Velocity = SimMath.IsFinite(pose.Velocity) ? SimMath.ClampLength(pose.Velocity, 40) : Vector3.Zero;
            if (s.FrameRaft != 0 && !State.Rafts.ContainsKey(s.FrameRaft)) s.FrameRaft = 0;
        }

        /// <summary>Puts a body somewhere and ignores poses from the old place until the client has caught up.</summary>
        void MoveBody(Player p, Vector3 head)
        {
            ref var s = ref p.S.Pose;
            s.Head = head; s.HandL = head + new Vector3(-0.35f, -0.45f, 0.2f); s.HandR = head + new Vector3(0.35f, -0.45f, 0.2f);
            s.HeadRot = s.HandLRot = s.HandRRot = Quaternion.Identity; s.Velocity = Vector3.Zero; s.FrameRaft = 0; s.Flags = PoseFlags.None;
            p.TeleportTo = head; p.TeleportUntil = Now + 4; p.PoseAt = Now;
        }

        void PutAshore(Player p) => MoveBody(p, WorldGen.SpawnPoint(arrivals++));

        // ------------------------------------------------------------------ each tick

        void TickPlayers()
        {
            for (int i = 0; i < active.Count; i++)
            {
                var p = active[i];
                p.CommandBudget = MathF.Min(SimTuning.MaxCommandsPerSecond, p.CommandBudget + SimTuning.MaxCommandsPerSecond * dt);
                switch (p.S.Life)
                {
                    case LifeState.Dying:
                        if (p.Sunk) { SinkRemains(p); RipInTwo(p); if (Now - p.DiedAt >= SimTuning.TearBy) TearTheRest(p); }
                        if (Now - p.S.LifeChangedAt >= Tuning.DyingSeconds) { p.S.Life = LifeState.Dead; p.S.LifeChangedAt = Now; }
                        break;
                    case LifeState.Dead:
                        if (p.Sunk) SinkRemains(p);
                        if (Now - p.S.LifeChangedAt >= Tuning.RespawnSeconds) Respawn(p);
                        break;
                    default:
                        FeelWater(p); Metabolise(p);
                        break;
                }
                if (p.OpenContainer != 0 && !CanReachContainer(p, p.OpenContainer)) p.OpenContainer = 0;
            }
        }

        void FeelWater(Player p)
        {
            var h = p.Head;
            p.Depth = WorldGen.Depth(h.X, h.Z);
            p.Surface = p.Depth > 0 ? sea.Height(h.X, h.Z, OceanWaves.ShoreFactor(p.Depth)) : -100;
            p.OnRaft = 0;
            for (int i = 0; i < rafts.Count; i++)
            {
                var r = rafts[i];
                if (SimMath.FlatDistanceSquared(r.Centre, h) > (r.Reach + 1) * (r.Reach + 1)) continue;
                var local = r.S.ToLocal(h);
                if (local.Y > 0.1f && local.Y < 7f && RaftBuilding.OverDeck(r.S, local, 0.05f)) { p.OnRaft = r.S.Id; break; }
            }
            bool wet = p.S.GrabbedBy != 0 || (p.OnRaft == 0 && p.Depth > 0.05f && h.Y - SimTuning.WadeBelowHead < p.Surface);
            if (wet && !p.Wet)
            {
                p.WetSince = Now;
                if (Now - p.DrySince > 0.5 || p.DrySince == 0)
                {
                    var at = new Vector3(h.X, p.Surface, h.Z);
                    Emit(new GameEvent { Type = EventType.Splash, P = at, F = 1, V = p.S.Pose.Velocity, B = p.Id });
                    HearSplash(at, 1, p);
                }
            }
            else if (!wet && p.Wet) p.DrySince = Now;
            p.Wet = wet;
            p.Reachable = wet && p.Depth > Tuning.SafeWadeDepth;
        }

        void Metabolise(Player p)
        {
            var s = p.S;
            s.Hunger = MathF.Max(0, s.Hunger - Tuning.HungerPerMinute / 60 * dt);
            s.Thirst = MathF.Max(0, s.Thirst - Tuning.ThirstPerMinute / 60 * dt);

            bool under = p.Wet && p.Head.Y < p.Surface - 0.05f;
            p.Breath = under ? p.Breath - dt : MathF.Min(SimTuning.BreathSeconds, p.Breath + 4 * dt);
            if (s.Bleeding > 0)
            {
                float drip = s.Bleeding * dt;
                s.Bleeding = MathF.Max(0, s.Bleeding - SimTuning.ClotPerSecond * dt);
                if (Hurt(p, drip, DeathCause.BledOut, 0)) return;
            }
            else if (s.Hunger > 30 && s.Thirst > 30 && s.Health < 100) s.Health = MathF.Min(100, s.Health + Tuning.RegenPerSecond * dt);
            if (s.Hunger <= 0 && Hurt(p, Tuning.StarvePerSecond * dt, DeathCause.Starved, 0)) return;
            if (s.Thirst <= 0 && Hurt(p, Tuning.StarvePerSecond * dt, DeathCause.Thirst, 0)) return;
            if (p.Breath <= 0 && s.GrabbedBy == 0 && Hurt(p, SimTuning.DrownPerSecond * dt, DeathCause.Drowned, 0)) return;
            if (p.Head.Y < -85) { Die(p, DeathCause.FellOffTheMap, 0, Vector3.UnitY); return; }

            // A torch burns a couple of points at a time so that its lit flag (the odd bit) survives, and hates water.
            if (Now >= p.NextTorchTick)
            {
                p.NextTorchTick = Now + 0.36;
                for (int h = 0; h < 2; h++)
                {
                    var t = p.Inv.Hands[h];
                    if (t.Id != ItemId.Torch || !HeldLight.IsLit(t)) continue;
                    var at = p.HandAt((Hand)h);
                    if (p.Wet && at.Y < p.Surface) { p.Inv.Hands[h] = HeldLight.WithTorchLit(t, false); MirrorHands(p); continue; }
                    if (t.Durability <= 3) { p.Inv.Hands[h] = ItemStack.Empty; InventoryOps.Touch(p.Inv); } // burnt out
                    else p.Inv.Hands[h].Durability -= 2;
                    MirrorHands(p);
                }
            }
            TickFuses(p);
        }

        /// <summary>What others can see of an inventory. Call after anything in hands or worn slots changes.</summary>
        void MirrorHands(Player p)
        {
            p.S.HeldL = p.Inv.Hands[0]; p.S.HeldR = p.Inv.Hands[1];
            p.S.WornBack = p.Inv.Worn[0].Id; p.S.WornBody = p.Inv.Worn[1].Id;
        }

        // ------------------------------------------------------------------ getting hurt

        /// <summary>Takes health away. True when that killed them.</summary>
        bool Hurt(Player p, float amount, DeathCause cause, int monster, Vector3 impulse = default)
        {
            if (!p.Alive || amount <= 0) return false;
            p.S.Health -= amount;
            // Bleeding out from a bite is the biter's work as far as the wrist card is concerned.
            if (cause != DeathCause.BledOut) { p.HurtBy = cause; p.HurtByMonster = monster; p.HurtAt = Now; }
            else if (Now - p.HurtAt < 8 && p.HurtBy >= DeathCause.Ripjaws && p.HurtBy <= DeathCause.Leviathan) { cause = p.HurtBy; monster = p.HurtByMonster; }
            if (p.S.Health > 0) return false;
            Die(p, cause, monster, impulse);
            return true;
        }

        void Heal(Player p, float amount)
        {
            float before = p.S.Health;
            p.S.Health = Math.Clamp(before + amount, 0, 100);
            if (p.S.Health > before) Emit(new GameEvent { Type = EventType.PlayerHealed, A = p.Id, F = p.S.Health - before });
        }

        /// <summary>Legs first, then arms. None left to take: None.</summary>
        LimbFlags NextLimb(Player p)
        {
            var lost = p.S.LostLimbs; bool coin = rng.Chance(0.5f);
            if ((lost & (LimbFlags.LegLeft | LimbFlags.LegRight)) != (LimbFlags.LegLeft | LimbFlags.LegRight))
                return (lost & LimbFlags.LegLeft) != 0 ? LimbFlags.LegRight : (lost & LimbFlags.LegRight) != 0 ? LimbFlags.LegLeft : coin ? LimbFlags.LegLeft : LimbFlags.LegRight;
            if ((lost & (LimbFlags.ArmLeft | LimbFlags.ArmRight)) != (LimbFlags.ArmLeft | LimbFlags.ArmRight))
                return (lost & LimbFlags.ArmLeft) != 0 ? LimbFlags.ArmRight : (lost & LimbFlags.ArmRight) != 0 ? LimbFlags.ArmLeft : coin ? LimbFlags.ArmLeft : LimbFlags.ArmRight;
            return LimbFlags.None;
        }

        void LoseLimb(Player p, LimbFlags limb, Vector3 pull)
        {
            p.S.LostLimbs |= limb;
            p.S.Bleeding = MathF.Min(SimTuning.BleedMax, p.S.Bleeding + SimTuning.BleedPerLimb);
            for (int h = 0; h < 2; h++)
            {
                if ((limb & (h == 0 ? LimbFlags.ArmLeft : LimbFlags.ArmRight)) == 0) continue;
                CutTethersOf(p, (Hand)h);
                var held = p.Inv.Hands[h];
                if (held.IsEmpty) continue;
                p.Inv.Hands[h] = ItemStack.Empty; InventoryOps.Touch(p.Inv);
                SpawnLoose(held, p.HandAt((Hand)h), Quaternion.Identity, pull * 1.5f + new Vector3(0, 1.5f, 0), 0);
            }
            MirrorHands(p);
        }

        // ------------------------------------------------------------------ dying and coming back

        void Die(Player p, DeathCause cause, int monster, Vector3 impulse, bool swallowed = false)
        {
            if (!p.Alive) return;
            var s = p.S; bool eaten = cause >= DeathCause.Ripjaws && cause <= DeathCause.Leviathan;
            var at = p.Body;
            LetGoOf(p);
            s.Health = 0; s.Bleeding = 0; s.Life = LifeState.Dying; s.LifeChangedAt = Now; s.Deaths++;
            bool sea = InTheSea(p, cause), fed = Frenzy(p, sea) > 0 && !swallowed;
            // Teeth and blasts leave nothing whole. What the fish have in the sea comes apart under their bites instead, one piece at a time.
            // Sometimes they rip it in two: in the sea by pulling from either end, on a deck or a beach all at once.
            int halved = 0; p.HalveAt = double.MaxValue;
            if (cause == DeathCause.Explosion || swallowed) s.LostLimbs |= LimbFlags.Torn | LimbFlags.Burst;
            else if (eaten && !fed)
            {
                if (rng.Chance(0.5f)) { s.LostLimbs |= LimbFlags.Halved; halved = GameEvent.Halved | (rng.Chance(0.5f) ? GameEvent.Lengthwise : 0); }
                else s.LostLimbs |= LimbFlags.Torn | LimbFlags.Burst;
            }
            else if (fed && rng.Chance(SimTuning.HalveChance)) { p.HalveAt = Now + rng.Range(0.95f, 1.25f); p.RipBy = p.HalveAt + 0.9; p.Lengthwise = rng.Chance(0.5f); Pick(p); }
            SetPhase(p, HuntPhase.Safe); s.HuntMeter = 0;
            // F is not in the contract's note for this event: seconds this life lasted, for the wrist card.
            Emit(new GameEvent { Type = EventType.PlayerDied, A = p.Id, B = monster, C = (int)cause | (fed && cause != DeathCause.Explosion ? GameEvent.Fed : 0) | (sea ? GameEvent.Sea : 0) | halved, F = (float)(Now - p.AliveSince), P = at, V = impulse, Seed = NewSeed() });
            DropEverything(p, at);
            if (p.Wet) SpillBlood(at, 25);
        }

        /// <summary>Empties the pockets into a chum bag. No bag if there was nothing in them.</summary>
        void DropEverything(Player p, Vector3 at)
        {
            var all = new List<ItemStack>();
            RefundQueue(p, all);
            InventoryOps.TakeAll(p.Inv, all);
            MirrorHands(p);
            if (all.Count == 0) return;
            var c = NewContainer(ContainerKind.ChumBag, all.Count, p.S.Name);
            for (int i = 0; i < all.Count; i++) c.Slots[i] = all[i];
            var bag = SpawnLoose(ItemStack.Empty, at + new Vector3(0, 0.2f, 0), Quaternion.Identity, new Vector3(0, 1.5f, 0), 0);
            bag.S.ContainerId = c.Id; bag.S.ContainerKind = ContainerKind.ChumBag; bag.S.OwnerId = p.Id;
            bag.DiesAt = Now + Tuning.ChumBagLifetime; bag.Buoyant = true;
        }

        void Respawn(Player p)
        {
            var s = p.S;
            s.Life = LifeState.Alive; s.LifeChangedAt = Now; s.Health = 100; s.Hunger = 60; s.Thirst = 60; s.Bleeding = 0; s.LostLimbs = LimbFlags.None; p.Sunk = false;
            s.Wounds.Clear(); s.GrabbedBy = 0; s.HuntMeter = 0; s.Hunt = HuntPhase.Safe;
            p.Breath = SimTuning.BreathSeconds; p.AliveSince = Now; p.Wet = p.Reachable = false; p.FullAt = -1; p.BitesTaken = 0; p.HurtBy = DeathCause.Unknown;
            PutAshore(p);
            Emit(new GameEvent { Type = EventType.PlayerRespawned, A = p.Id, P = p.Head });
        }

        /// <summary>Frees a body from everything holding on to it or operated by it.</summary>
        void LetGoOf(Player p)
        {
            if (p.S.GrabbedBy != 0) ReleaseFromJaws(p, false);
            CutTethersOf(p, Hand.Left); CutTethersOf(p, Hand.Right);
            p.OpenContainer = 0;
            foreach (var kv in State.Structures) if (kv.Value.UsedBy == p.Id) kv.Value.UsedBy = 0;
        }

        // ------------------------------------------------------------------ remembering those who left

        /// <summary>What is kept of a player between visits.</summary>
        sealed class Memory
        {
            public Inventory Inv;
            public float Health, Hunger, Thirst, Bleeding, HuntMeter;
            public LimbFlags Lost;
            public ushort Kills, Deaths;
            public uint Fur;
            public Vector3 Head;        // raft-local when Raft is set
            public int Raft;
            public bool WasAlive;
            public float AliveFor;
        }

        readonly Dictionary<string, Memory> remembered = new Dictionary<string, Memory>();

        Memory Remember(Player p)
        {
            var s = p.S;
            var m = new Memory
            {
                Inv = p.Inv, Health = s.Health, Hunger = s.Hunger, Thirst = s.Thirst, Bleeding = s.Bleeding, HuntMeter = s.HuntMeter, Lost = s.LostLimbs,
                Kills = s.Kills, Deaths = s.Deaths, Fur = s.FurColor, Head = s.Pose.Head, WasAlive = p.Alive, AliveFor = (float)(Now - p.AliveSince),
            };
            if (p.OnRaft != 0 && State.Rafts.TryGetValue(p.OnRaft, out var r)) { m.Raft = p.OnRaft; m.Head = r.ToLocal(s.Pose.Head); }
            return m;
        }

        void Restore(Player p, Memory m)
        {
            var s = p.S;
            p.Inv = m.Inv; s.Kills = m.Kills; s.Deaths = m.Deaths;
            InventoryOps.Touch(p.Inv);
            if (!m.WasAlive) { s.Hunger = 60; s.Thirst = 60; PutAshore(p); return; } // they already lost their things
            s.Health = Math.Clamp(m.Health, 1, 100); s.Hunger = m.Hunger; s.Thirst = m.Thirst; s.Bleeding = m.Bleeding; s.LostLimbs = m.Lost; s.HuntMeter = m.HuntMeter;
            p.AliveSince = Now - m.AliveFor;
            if (m.Raft != 0 && State.Rafts.TryGetValue(m.Raft, out var r) && RaftBuilding.OverDeck(r, m.Head)) MoveBody(p, r.ToWorld(m.Head));
            else if (m.Raft != 0) PutAshore(p); // the raft is gone; do not dump them in the sea for it
            else MoveBody(p, m.Head);
        }
    }
}
