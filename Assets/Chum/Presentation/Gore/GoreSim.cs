using System;
using System.Numerics;
using Chum.Core;

namespace Chum.Presentation
{
    /// <summary>
    /// The mess. Feed it every GameEvent when it is due and call Update once per frame; then draw what is in the arrays.
    /// Which piece goes where comes from the seed in the event, so everybody sees the same limb fly the same way.
    /// Nothing is allocated after construction.
    /// </summary>
    public sealed class GoreSim
    {
        public Droplet[] Droplets { get; private set; } public int DropletCount { get; private set; }
        public Chunk[] Chunks { get; private set; } public int ChunkCount { get; private set; }
        public Splat[] Splats { get; private set; } public int SplatCount { get; private set; }
        public GutRope[] Guts { get; private set; } public int GutCount { get; private set; }
        public Vector3[] GutPoints { get; private set; }
        public BloodCloud[] Clouds { get; private set; } public int CloudCount { get; private set; }
        /// <summary>Blood that hangs in the water as strands. Clouds are only the gloom round it.</summary>
        public BloodInk Ink { get; private set; }
        /// <summary>Flesh that still holds two pieces together and thins out as they are pulled apart.</summary>
        public struct Sinew { public Vector3 A, B; public float Radius, Stretch; public int Seed; }
        public readonly Sinew[] Sinews = new Sinew[28]; public int SinewCount { get; private set; }

        /// <summary>Where a point of a monster's bind pose is on screen right now. Set it to the animator's answer; without it the body is taken as stiff.</summary>
        public Func<MonsterState, Vector3, Vector3> PlaceOnBody;
        /// <summary>The same for what it has between its teeth, which goes with its head and with nothing else.</summary>
        public Func<MonsterState, Vector3, Vector3> PlaceOnHead;
        /// <summary>Where a bone of this player's ape is on screen right now; null when it is not to be seen. Without it the limbs of a body that is torn in two start from the pose it was modelled in.</summary>
        public Func<int, string, Vector3?> PlaceOnApe;
        /// <summary>The arms and legs of half bodies, by Chunk.Limbs - 1.</summary>
        public readonly LooseLimbs Limbs = new LooseLimbs();
        /// <summary>Where the player looks from. Drops that fly into it add to OnLens (0..1 and up); whoever draws the visor takes that and sets it to 0.</summary>
        public Vector3 Eye = new Vector3(0, -1e6f, 0);

        // Nothing solid comes closer to the eyes than this. Two eyes cannot agree on a slab of meat a hand's breadth away, and it would hide the whole kill.
        const float Near = 0.32f, NearInDeath = 0.75f; float dyingHere;
        float Room => dyingHere > 0 ? NearInDeath : Near;
        public float OnLens;

        public const int SplatShapes = 8, PointsPerGut = 14;

        struct DropMind { public float Age, Life; public bool Under; }
        struct ChunkMind { public int Id, Raft; public Vector3 Velocity, Spin, Local; public Quaternion Turn; public float Age, Life, Radius, Size, Drip, Afloat, Hold; public int Jaws; public Vector3 Grip; public bool Resting, Wet, Floats, Held; public Vector3 Tooth; public Quaternion TurnTo; public float Blend, BlendBy, Rise; public bool Half, Gulp; public Vector3 Cut; public float Still; }
        /// <summary>A body that two mouths have between them, in two halves that still hang together. The second event says that it gave.</summary>
        struct Pair { public byte Player; public int A, B, Hauls; public bool Lengthwise; public Vector3 At, Way; public float Age; }
        struct Tie { public int A, B, Seed; public Vector3 OnA, OnB; public float Age, Life, Rest, Max, Radius; }
        struct SplatMind { public float Dry, Slid, Full; }
        struct GutMind { public bool Used; public int A, B, Monster; public Vector3 Anchor, OnA, OnB; public float Age, Life, Link, Seed; }
        struct CloudMind { public float Age, Radius, Ink, Grow, Life; }
        struct Spurt { public byte Player; public LimbFlags Limb; public float Age, Beat; }

        const float SpurtSeconds = 6, DrySeconds = 180, CloudGrow = 6, CloudFade = 40;

        readonly IGoreWorld world;
        GoreSettings settings;
        DropMind[] dropMind; ChunkMind[] chunkMind; SplatMind[] splatMind; GutMind[] gutMind; CloudMind[] cloudMind; Vector3[] gutWas;
        readonly Tie[] ties = new Tie[36]; int tieCount; readonly Pair[] pairs = new Pair[4]; int pairCount; bool rich;
        readonly Spurt[] spurts = new Spurt[16]; int spurtCount;
        Rng idle = new Rng(77);     // for things that need not match between players
        int nextChunk = 1, dropCursor, splatCursor; float lastStep = 1 / 72f;
        int burst; byte swallowed; double burstAt, swallowedAt;

        // Looked up once; Index searches by name.
        static readonly int MeatA = GoreMeshes.Index("gib_meat_a"), BoneA = GoreMeshes.Index("gib_bone_a"), BoneB = GoreMeshes.Index("gib_bone_b"), Rib = GoreMeshes.Index("gib_rib"), Skull = GoreMeshes.Index("gib_skull_shard"),
            Head = GoreMeshes.Index("gib_ape_head"), Arm = GoreMeshes.Index("gib_ape_arm"), HandGib = GoreMeshes.Index("gib_ape_hand"), Leg = GoreMeshes.Index("gib_ape_leg"), Foot = GoreMeshes.Index("gib_ape_foot"),
            Torso = GoreMeshes.Index("gib_ape_torso"), Pelvis = GoreMeshes.Index("gib_ape_pelvis"), Heart = GoreMeshes.Index("gib_heart"), EyeGib = GoreMeshes.Index("gib_eye"), Liver = GoreMeshes.Index("gib_liver"),
            RipTail = GoreMeshes.Index("gib_ripjaw_tail"), RipFin = GoreMeshes.Index("gib_ripjaw_fin"), Fin = GoreMeshes.Index("gib_monster_fin"), Tooth = GoreMeshes.Index("gib_monster_tooth"), Fur = GoreMeshes.Index("gib_fur_scrap");

        public GoreSim(GoreSettings settings, IGoreWorld world) { this.world = world; Settings = settings; }

        public GoreSettings Settings
        {
            get => settings;
            set
            {
                bool same = Droplets != null && value.MaxDroplets == settings.MaxDroplets && value.MaxChunks == settings.MaxChunks && value.MaxSplats == settings.MaxSplats && value.MaxGuts == settings.MaxGuts && value.MaxClouds == settings.MaxClouds;
                settings = value;
                if (same) { if (value.Amount <= 0) Clear(); return; }
                int d = Math.Max(1, value.MaxDroplets), c = Math.Max(1, value.MaxChunks), s = Math.Max(1, value.MaxSplats), g = Math.Max(1, value.MaxGuts), k = Math.Max(1, value.MaxClouds);
                Droplets = new Droplet[d]; dropMind = new DropMind[d]; Chunks = new Chunk[c]; chunkMind = new ChunkMind[c]; Splats = new Splat[s]; splatMind = new SplatMind[s];
                Guts = new GutRope[g]; gutMind = new GutMind[g]; GutPoints = new Vector3[g * PointsPerGut]; gutWas = new Vector3[g * PointsPerGut]; Clouds = new BloodCloud[k]; cloudMind = new CloudMind[k];
                rich = value.MaxDroplets >= 1000; Ink = new BloodInk(rich, FindCut);
                Clear();
            }
        }

        /// <summary>Hoses everything down: a new session, or gore switched off.</summary>
        public void Clear()
        { DropletCount = ChunkCount = SplatCount = GutCount = CloudCount = spurtCount = tieCount = pairCount = SinewCount = dropCursor = splatCursor = 0; OnLens = 0; Ink.Clear(); for (int i = 0; i < gutMind.Length; i++) gutMind[i] = default; }

        // ------------------------------------------------------------------ what happened

        public void Handle(GameEvent e, WorldState state)
        {
            if (settings.Amount <= 0) return;
            // A bite may come without a seed; build one from what everybody knows about it.
            var r = new Rng(e.Seed != 0 ? e.Seed : unchecked((uint)(e.A * 7919 + e.B * 104729 + (int)(e.Time * 30))) | 1);
            switch (e.Type)
            {
                case EventType.PlayerBitten: Bitten(ref r, e, state); break;
                case EventType.Swallowed: swallowed = (byte)e.A; swallowedAt = e.Time; break;
                case EventType.PlayerDied: Died(ref r, e, state); break;
                case EventType.CorpseBitten: CorpseBitten(ref r, e, state); break;
                case EventType.CorpseHeld: CorpseHeld(ref r, e, state); break;
                case EventType.CorpseHalved: CorpseHalved(ref r, e, state); break;
                case EventType.PlayerRespawned: case EventType.LimbRegrown: for (int i = spurtCount - 1; i >= 0; i--) if (spurts[i].Player == e.A) spurts[i] = spurts[--spurtCount]; break;
                case EventType.MonsterHit: MonsterHit(ref r, e, state); break;
                case EventType.MonsterPartLost: PartLost(ref r, e, state); break;
                case EventType.MonsterDied: if (burst != e.A || Math.Abs(e.Time - burstAt) > 1) MonsterDied(ref r, e, state); break;
                case EventType.MonsterBurst: burst = e.A; burstAt = e.Time; Burst(ref r, e, state); break;
                case EventType.ButcherCut: Butchered(ref r, e, state); break;
            }
        }

        void Bitten(ref Rng r, in GameEvent e, WorldState state)
        {
            state.Players.TryGetValue((byte)e.A, out var p); uint fur = p?.FurColor ?? 0; float hard = Math.Clamp(e.F / 18, 0.6f, 2); var dir = Unit(e.V, Vector3.UnitY); bool under = Under(e.P);
            Spray(ref r, e.P, dir + new Vector3(0, 0.45f, 0), 0.7f, (int)(r.Range(60, 121) * hard), 1.5f, 6.5f, 0.02f, under);
            int bits = 1 + (hard > 1.2f ? 2 : 0);
            for (int i = 0; i < bits; i++) Fling(ref r, MeatA + r.Range(0, 4), e.P, dir * r.Range(1f, 3f) + Any(ref r) * 1.2f + new Vector3(0, 1.6f, 0), r.Range(0.5f, 0.8f), fur, 1, 40);
            Fling(ref r, Fur, e.P, dir * r.Range(0.5f, 2f) + Any(ref r) + new Vector3(0, 1.5f, 0), r.Range(0.7f, 1.1f), fur, 0.7f, 30);
            if (Under(e.P - new Vector3(0, 0.3f, 0))) Cloud(e.P, 1.2f, 0.6f);
            if (e.C == 0) return;
            var limb = (LimbFlags)e.C; bool arm = (limb & (LimbFlags.ArmLeft | LimbFlags.ArmRight)) != 0;
            Fling(ref r, arm ? Arm : Leg, e.P, dir * r.Range(2.5f, 4.5f) + Any(ref r) + new Vector3(0, 2.2f, 0), 1, fur, 0.6f, 60); Fling(ref r, r.Chance(0.5f) ? BoneA : BoneB, e.P, dir * 2 + Any(ref r) * 2 + new Vector3(0, 2, 0), 0.7f, 0, 0.9f, 45);
            if (spurtCount < spurts.Length) spurts[spurtCount++] = new Spurt { Player = (byte)e.A, Limb = limb };
        }

        void Died(ref Rng r, in GameEvent e, WorldState state)
        {
            if (Vector3.DistanceSquared(e.P, Eye) < 0.9f * 0.9f) dyingHere = 9; // it is me, or somebody in my arms
            for (int i = spurtCount - 1; i >= 0; i--) if (spurts[i].Player == e.A) spurts[i] = spurts[--spurtCount];
            var cause = e.Cause; bool torn = cause >= DeathCause.Ripjaws && cause <= DeathCause.Leviathan || cause == DeathCause.Explosion;
            if ((e.C & GameEvent.Fed) != 0)
            {
                // The body is still in one piece: what comes off it comes off bite by bite.
                state.Players.TryGetValue((byte)e.A, out var whole); bool wet = Under(e.P);
                Spray(ref r, e.P, Vector3.UnitY * 0.5f + Unit(Limit(e.V, 6), Vector3.UnitY) * 0.4f, 1.2f, 180, 1, 5, 0.022f, wet); Cloud(e.P, 1.8f, 0.7f);
                for (int i = 0; i < 3; i++) Fling(ref r, MeatA + r.Range(0, 4), e.P + Any(ref r) * 0.1f, Any(ref r) * 1.4f + Vector3.UnitY, r.Range(0.3f, 0.55f), whole?.FurColor ?? 0, 1, 40);
                return;
            }
            if ((e.C & GameEvent.Halved) != 0) { HalvedThereAndThen(ref r, e, state); return; }
            if (!torn) { if (cause == DeathCause.BledOut) { if (Under(e.P)) Cloud(e.P, 3, 0.8f); else Spray(ref r, e.P, Vector3.UnitY, 1, 60, 0.5f, 2, 0.022f, false); } return; }
            state.Players.TryGetValue((byte)e.A, out var p); uint fur = p?.FurColor ?? 0; var lost = p?.LostLimbs ?? LimbFlags.None; bool under = Under(e.P);
            if (swallowed == e.A && Math.Abs(e.Time - swallowedAt) < 1)
            {
                // Gone in one bite: what the jaws cut off is all that comes back up.
                swallowed = 0; Spray(ref r, e.P, Vector3.UnitY, 0.9f, 260, 2, 7, 0.026f, under); Cloud(e.P, 2.4f, 0.9f);
                Fling(ref r, HandGib, e.P, Any(ref r) * 1.5f + new Vector3(0, 2, 0), 1, fur, 0.6f, 70); Fling(ref r, Foot, e.P, Any(ref r) * 1.5f + new Vector3(0, 1.5f, 0), 1, fur, 0.6f, 70);
                for (int i = 0; i < 5; i++) Fling(ref r, MeatA + r.Range(0, 4), e.P, Any(ref r) * 2.5f + new Vector3(0, 1.5f, 0), r.Range(0.6f, 1), fur, 1, 45);
                return;
            }
            // Whoever is nearest does the pulling; nobody near means the blast did it.
            Vector3 p0 = default, p1 = default, p2 = default; int pulls = 0, jaws0 = 0, jaws1 = 0; float d0 = 64, d1 = 64, d2 = 64;
            foreach (var kv in state.Monsters)
            {
                var m = kv.Value; if (m.Action >= MonsterAction.Dying) continue;
                float d = Vector3.DistanceSquared(m.Position, e.P); var to = Unit(m.Position - e.P, Vector3.UnitX);
                if (d < d0) { p2 = p1; d2 = d1; p1 = p0; d1 = d0; jaws1 = jaws0; p0 = to; d0 = d; jaws0 = kv.Key; pulls++; } else if (d < d1) { p1 = to; d1 = d; jaws1 = kv.Key; pulls++; } else if (d < d2) { p2 = to; d2 = d; pulls++; }
            }
            pulls = Math.Min(3, pulls); float force = cause == DeathCause.Explosion ? 9 : cause == DeathCause.Ripjaws ? 3.2f : 5; var push = Limit(e.V, 6) * 0.35f; int turn = 0;
            Vector3 Pull(ref Rng q)
            {
                var way = pulls == 0 ? Any(ref q) : (turn % pulls) switch { 0 => p0, 1 => p1, _ => p2 }; turn++;
                return Unit(way + Any(ref q) * 0.7f, Vector3.UnitY) * (force * q.Range(0.6f, 1.25f)) + push + new Vector3(0, q.Range(1.5f, 3.5f), 0);
            }
            float yaw = p == null ? 0 : SimMath.YawOf(p.Pose.HeadRot); var right = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw)); var up = Vector3.UnitY;
            int torso = Fling(ref r, Torso, e.P + up * 0.06f, Pull(ref r) * 0.7f, 1, fur, under ? 0.42f : 0.75f, 90), pelvis = Fling(ref r, Pelvis, e.P - up * 0.12f, Pull(ref r) * 0.7f, 1, fur, under ? 0.42f : 0.8f, 90);
            int head = Fling(ref r, Head, e.P + up * 0.33f, Pull(ref r) + up, 1, fur, 0.45f, 90), arm = -1;
            if ((lost & LimbFlags.ArmLeft) == 0) arm = Fling(ref r, Arm, e.P - right * 0.17f + up * 0.12f, Pull(ref r), 1, fur, 0.5f, 80); if ((lost & LimbFlags.ArmRight) == 0) arm = Fling(ref r, Arm, e.P + right * 0.17f + up * 0.12f, Pull(ref r), 1, fur, 0.5f, 80);
            int leg = -1; if ((lost & LimbFlags.LegLeft) == 0) leg = Fling(ref r, Leg, e.P - right * 0.08f - up * 0.2f, Pull(ref r), 1, fur, 0.5f, 80); if ((lost & LimbFlags.LegRight) == 0) leg = Fling(ref r, Leg, e.P + right * 0.08f - up * 0.2f, Pull(ref r), 1, fur, 0.5f, 80);
            // The two nearest have their teeth in it and pull it in half; flesh gives before they do.
            if (cause == DeathCause.Ripjaws) { if (d0 < 6) Bite(state, torso, jaws0, r.Range(3f, 6f)); if (d1 < 6) Bite(state, leg >= 0 ? leg : pelvis, jaws1, r.Range(2.5f, 5f)); }
            for (int i = 0; i < 4; i++) Join(torso, pelvis, new Vector3(0.05f * (i - 1.5f), -0.19f, 0.04f * ((i & 1) * 2 - 1)), new Vector3(0.045f * (i - 1.5f), 0.10f, 0.03f * ((i & 1) * 2 - 1)), 0.16f, r.Range(0.8f, 1.3f), r.Range(0.014f, 0.030f), r.Range(1.4f, 4f), (int)r.Next());
            Join(torso, head, new Vector3(0, 0.13f, 0), new Vector3(0, -0.18f, 0), 0.04f, 0.55f, 0.030f, r.Range(1f, 3f), 3); Join(torso, head, new Vector3(0.03f, 0.12f, 0.02f), new Vector3(0.03f, -0.18f, -0.02f), 0.08f, 0.6f, 0.014f, 3, 4);
            Join(torso, arm, new Vector3(0.19f, 0.08f, 0), new Vector3(-0.27f, 0, 0), 0.04f, 0.5f, 0.026f, r.Range(1f, 3f), 5); float last = r.Range(2f, 4.5f); for (int i = 0; i < 3; i++) Join(pelvis, leg, new Vector3(-0.08f + 0.03f * i, -0.08f, 0.03f * (i - 1)), new Vector3(0.025f * (i - 1), 0.10f, 0.02f * (i & 1)), 0.10f, 1.2f - 0.2f * i, 0.030f - 0.007f * i, last * (1 - 0.2f * i), 6 + i);
            int meat = r.Range(10, 17); for (int i = 0; i < meat; i++) Fling(ref r, MeatA + r.Range(0, 4), e.P + Any(ref r) * 0.1f, Pull(ref r) * r.Range(0.4f, 1.2f), r.Range(0.6f, 1.15f), fur, 1, r.Range(35f, 60f));
            for (int i = 0; i < 4; i++) Fling(ref r, Rib, e.P + Any(ref r) * 0.08f, Pull(ref r) * r.Range(0.6f, 1.2f), 1, 0, 0.8f, 60);
            Fling(ref r, Skull, e.P + up * 0.3f, Pull(ref r), 1, 0, 0.8f, 60); Fling(ref r, Heart, e.P, Pull(ref r) * 0.8f, 1, 0, 1, 70); Fling(ref r, Liver, e.P, Pull(ref r) * 0.6f, 0.9f, 0, 1, 60);
            Fling(ref r, EyeGib, e.P + up * 0.36f, Pull(ref r) * 1.2f, 1, 0, 0.3f, 60); Fling(ref r, EyeGib, e.P + up * 0.36f, Pull(ref r) * 1.2f, 1, 0, 0.3f, 60);
            for (int i = 0; i < 3; i++) Fling(ref r, Fur, e.P + Any(ref r) * 0.15f, Pull(ref r) * 0.6f, r.Range(0.8f, 1.3f), fur, 0.7f, 40);
            String(ref r, e.P, torso, pelvis, 0, default, 0.95f, 0.016f, 80); String(ref r, e.P, torso, -1, 0, default, 0.6f, 0.013f, 60);
            Spray(ref r, e.P, up * 0.7f + Unit(push, Vector3.Zero) * 0.5f, 1.1f, 500, 1.5f, 8.5f, 0.024f, under);
            Cloud(e.P, 2.8f, 1);
        }

        // ------------------------------------------------------------------ ripped in two

        // Where p.Body of the rules is in the ape as it was modelled, and where its waist is; metres above the feet, forwards from the spine.
        static readonly Vector3 bodyInApe = new Vector3(0, 0.20f, 0.089f);
        const float WaistInApe = 0.265f;
        // Once round an ape seen from the side, just inside its skin: up, and forwards. Crotch, belly, chest, face, crown, nape, back.
        static readonly Vector2[] profile = { new Vector2(0.17f, 0.02f), new Vector2(0.22f, 0.085f), new Vector2(0.30f, 0.095f), new Vector2(0.38f, 0.08f), new Vector2(0.46f, 0.06f), new Vector2(0.54f, 0.115f), new Vector2(0.63f, 0.07f), new Vector2(0.68f, -0.01f), new Vector2(0.60f, -0.10f), new Vector2(0.47f, -0.085f), new Vector2(0.37f, -0.10f), new Vector2(0.26f, -0.10f) };

        /// <summary>Room for the arms and legs of one more half; -1 when there are too many about.</summary>
        int FreeLimbs() { for (int s = 1; s <= LooseLimbs.Most; s++) { bool used = false; for (int i = 0; i < ChunkCount; i++) used |= Chunks[i].Limbs == s; if (!used) return s - 1; } return -1; }

        int OpenPair(int player) { for (int i = 0; i < pairCount; i++) if (pairs[i].Player == player) return i; return -1; }

        /// <summary>Two have their teeth in it. From now on it is two halves with everything between them stretched ever further.</summary>
        void CorpseHeld(ref Rng r, in GameEvent e, WorldState state)
        {
            var way = Unit(new Vector3(e.V.X, 0, e.V.Z), Vector3.UnitX); bool lengthwise = e.F > 0.5f; var ahead = Remains.Ahead(way, lengthwise); bool under = Under(e.P);
            int i = Part(ref r, e, way, ahead, lengthwise, state); if (i < 0) return; ref var p = ref pairs[i]; var waist = Remains.Waist(e.P, ahead);
            Take(state, p.A, e.B, lengthwise, true, way, ahead, r.Range(3.4f, 4.6f)); Take(state, p.B, e.C, lengthwise, false, way, ahead, r.Range(3.4f, 4.6f));
            for (int k = 0; k < 2; k++) { var side = Remains.Side(way, ahead, k == 0, 0); Spray(ref r, waist + Remains.Hold(lengthwise, k == 0, side), side * -0.3f + Vector3.UnitY * 0.5f, 0.8f, 60, 0.8f, 3, 0.02f, under, 0.4f); }
        }

        /// <summary>It gave.</summary>
        void CorpseHalved(ref Rng r, in GameEvent e, WorldState state)
        {
            var way = Unit(new Vector3(e.V.X, 0, e.V.Z), Vector3.UnitX); bool lengthwise = e.F > 0.5f; var ahead = Remains.Ahead(way, lengthwise);
            int i = OpenPair(e.A); if (i < 0) { i = Part(ref r, e, way, ahead, lengthwise, state); if (i < 0) return; Take(state, pairs[i].A, e.B, lengthwise, true, way, ahead, r.Range(2.5f, 3.6f)); Take(state, pairs[i].B, e.C, lengthwise, false, way, ahead, r.Range(2.5f, 3.6f)); }
            Give(ref r, i, Remains.Waist(e.P, ahead), way, 1.8f, state);
        }

        /// <summary>Ripped in two on a deck or a beach, in one go: the halves fly apart.</summary>
        void HalvedThereAndThen(ref Rng r, in GameEvent e, WorldState state)
        {
            state.Players.TryGetValue((byte)e.A, out var p); float yaw = p == null ? 0 : SimMath.YawOf(p.Pose.HeadRot); bool lengthwise = (e.C & GameEvent.Lengthwise) != 0;
            var way = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw)) * (lengthwise ? -1 : 1); var ahead = Remains.Ahead(way, lengthwise); int i = Part(ref r, e, way, ahead, lengthwise, state); if (i >= 0) Give(ref r, i, Remains.Waist(e.P, ahead), way, 3.4f, state);
        }

        /// <summary>The body in two halves, each exactly where it was and standing as it stood, joined all round the tear by flesh that has not given yet.</summary>
        int Part(ref Rng r, in GameEvent e, Vector3 way, Vector3 ahead, bool lengthwise, WorldState state)
        {
            state.Players.TryGetValue((byte)e.A, out var p); uint fur = p?.FurColor ?? 0; var gone = p?.LostLimbs ?? LimbFlags.None; bool under = Under(e.P); var at = e.P; int who = e.A;
            var stood = CreatureMath.Axes(Vector3.Cross(Vector3.UnitY, ahead), Vector3.UnitY, ahead);
            int Half(ref Rng q, in HalfBody.Half h)
            {
                int id = Fling(ref q, h.Mesh, at + Vector3.Transform(h.InApe - bodyInApe, stood), Vector3.Zero, 1, fur, under ? 0.4f : 0.8f, 90); int i = IndexOf(id);
                if (i >= 0) { Chunks[i].Rotation = stood; Chunks[i].Gone = gone; chunkMind[i].Spin = Vector3.Zero; chunkMind[i].Half = true; chunkMind[i].Rise = -0.15f; int slot = FreeLimbs(); if (slot >= 0) { Limbs.Start(slot, Chunks[i], who, PlaceOnApe); Chunks[i].Limbs = slot + 1; } }
                return id;
            }
            ref readonly var ha = ref lengthwise ? ref HalfBody.Left : ref HalfBody.Top; ref readonly var hb = ref lengthwise ? ref HalfBody.Right : ref HalfBody.Bottom; int a = Half(ref r, ha), b = Half(ref r, hb); Vector3 inA = ha.InApe, inB = hb.InApe;
            if (a <= 0 || b <= 0) return -1;
            // Skin and flesh all round. Each strand has its own breaking point, so that it tears a little further with every haul.
            for (int i = 0; i < 12; i++)
            {
                float turn = (i + r.Range(-0.3f, 0.3f)) * MathF.PI / 6; var on = lengthwise ? new Vector3(0, profile[i].X, profile[i].Y) : new Vector3(0.122f * MathF.Sin(turn), WaistInApe, -0.01f + 0.095f * MathF.Cos(turn));
                var into = lengthwise ? new Vector3(0.012f, 0, 0) : new Vector3(0, -0.012f, 0); float strong = r.Next01();
                Join(a, b, on - into - inA, on + into - inB, 0.01f, 0.09f + 0.62f * strong * strong, r.Range(0.016f, 0.030f), r.Range(2.5f, 5f), (int)r.Next());
            }
            if (pairCount == pairs.Length) { for (int i = 1; i < pairCount; i++) pairs[i - 1] = pairs[i]; pairCount--; }
            pairs[pairCount] = new Pair { Player = (byte)e.A, A = a, B = b, Lengthwise = lengthwise, At = Remains.Waist(at, ahead), Way = way }; return pairCount++;
        }

        /// <summary>
        /// Puts a half between the teeth that have it: by the shoulder or the shin, whichever is nearest to them. How it hangs from there while
        /// it is pulled at, and how when it has come away, with the torn side towards the middle.
        /// </summary>
        void Take(WorldState state, int id, int monster, bool lengthwise, bool first, Vector3 way, Vector3 ahead, float seconds)
        {
            int i = IndexOf(id); if (i < 0 || monster == 0 || !state.Monsters.TryGetValue(monster, out var by)) return;
            ref var c0 = ref chunkMind[i]; c0.Jaws = monster; c0.Hold = c0.Age + seconds; c0.Grip = Remains.Teeth(by.Kind); c0.Held = true; c0.Blend = 0; c0.BlendBy = 0;
            ref readonly var h = ref HalfBody.Of(Chunks[i].Mesh); c0.Tooth = h.Held - h.InApe;
            c0.Turn = Hang(way, ahead, lengthwise, first, 0, lengthwise ? 0 : 0.52f, 0); c0.TurnTo = Hang(way, ahead, lengthwise, first, 0, lengthwise ? 0.20f : 0.56f, 0);
            if (by.Kind == MonsterKind.Leviathan) c0.Jaws = 0;
        }

        /// <summary>
        /// How a half hangs from the mouth that has it, as seen from that animal's head. lean: how far it lies over towards the mouth, 0 upright,
        /// 1 level. twist: how far its torn side is turned towards whoever watches from behind, in radians.
        /// </summary>
        static Quaternion Hang(Vector3 way, Vector3 ahead, bool lengthwise, bool first, float open, float lean, float twist)
        {
            var side = Remains.Side(way, ahead, first, open); var up = Vector3.UnitY; float c = MathF.Cos(lean * MathF.PI / 2), n = MathF.Sin(lean * MathF.PI / 2), sign = first ? 1 : -1; Vector3 top, right;
            if (lengthwise) { top = up * c + side * n; right = (up * n - side * c) * sign; } else { top = up * c + side * (n * sign); right = side * (c * sign) - up * n; }
            right = right * MathF.Cos(twist) - Vector3.Cross(right, top) * (MathF.Sin(twist) * sign);
            return Quaternion.Normalize(Quaternion.Conjugate(SimMath.Look(-side)) * CreatureMath.Axes(right, top, Vector3.Cross(right, top)));
        }

        /// <summary>The end of a pair: what was between the halves is out, and they go their own ways.</summary>
        void Give(ref Rng r, int pair, Vector3 at, Vector3 way, float force, WorldState state)
        {
            var p = pairs[pair]; for (int i = pair + 1; i < pairCount; i++) pairs[i - 1] = pairs[i]; pairCount--; bool under = Under(at); var up = Vector3.UnitY; var ahead = Remains.Ahead(way, p.Lengthwise); uint fur = 0;
            for (int k = 0; k < 2; k++)
            {
                int i = IndexOf(k == 0 ? p.A : p.B); if (i < 0) continue; ref var m = ref chunkMind[i]; fur = Chunks[i].Tint; if (k == 0) at = (at + Chunks[i].Position) * 0.5f; else at = (at * 2 + Chunks[i].Position) / 3;
                if (m.Jaws != 0)
                {
                    // Off it goes, hanging out behind and opening towards whoever watches.
                    m.Turn = Quaternion.Slerp(m.Turn, m.TurnTo, m.Blend); m.TurnTo = Hang(way, ahead, p.Lengthwise, k == 0, 1, p.Lengthwise ? 0.48f : 0.74f, p.Lengthwise ? 0.45f : 0.25f); m.Blend = 0; m.BlendBy = 0.6f; m.Hold = m.Age + r.Range(2.4f, 3.4f);
                }
                else { m.Velocity = way * ((k == 0 ? 1 : -1) * force * (under ? 0.6f : 1)) + new Vector3(0, under ? 0.15f : 2.2f, 0); m.Spin = Any(ref r) * r.Range(0.6f, 2f); }
            }
            // The last strands go one after the other.
            for (int i = 0; i < tieCount; i++) if (ties[i].A == p.A && ties[i].B == p.B) ties[i].Max = MathF.Max(ties[i].Max, r.Range(0.25f, 1.0f));
            var cutA = p.Lengthwise ? new Vector3(0.05f, -0.10f, 0) : new Vector3(0.02f, WaistInApe + 0.03f - HalfBody.Top.InApe.Y, 0); var cutB = p.Lengthwise ? new Vector3(-0.05f, -0.10f, 0) : new Vector3(-0.01f, WaistInApe - 0.02f - HalfBody.Bottom.InApe.Y, 0); var low = new Vector3(0, p.Lengthwise ? -0.06f : 0, 0.03f);
            String(ref r, at, p.A, p.B, 0, default, 1.75f, 0.019f, 90, cutA, cutB); String(ref r, at, p.A, p.B, 0, default, 1.30f, 0.015f, 90, cutA + low, cutB + low);
            String(ref r, at, p.A, -1, 0, default, 0.75f, 0.015f, 60, cutA - low); String(ref r, at, p.B, -1, 0, default, 0.60f, 0.014f, 60, cutB - low);
            Fling(ref r, Heart, at, Any(ref r) * 0.8f + up * 0.6f, 1, 0, 1, 70); Fling(ref r, Liver, at, Any(ref r) * 0.8f, 0.9f, 0, 1, 60);
            for (int i = 0; i < 4; i++) Fling(ref r, Rib, at + Any(ref r) * 0.08f, Any(ref r) * 2 + up, 1, 0, 0.8f, 60);
            for (int i = 0; i < 9; i++) Fling(ref r, MeatA + r.Range(0, 4), at + Any(ref r) * 0.1f, Any(ref r) * (under ? 2.4f : 2.2f) + up * (under ? 0.1f : 1.8f), r.Range(0.4f, 0.85f), fur, 1, 45);
            if (p.Lengthwise) for (int i = 0; i < 3; i++) Fling(ref r, Skull, at + up * 0.3f, Any(ref r) * 1.6f + up, 0.8f, 0, 0.8f, 60);
            for (int k = 0; k < 2; k++)
            {
                // Each half pours it out where it is torn, and goes on doing so wherever it is dragged.
                int id = k == 0 ? p.A : p.B; if (!FindChunk(id, k == 0 ? cutA : cutB, out var from)) from = at; var out_ = way * (k == 0 ? -1 : 1);
                Spray(ref r, from, out_ * 0.8f + up * 0.25f, 0.8f, under ? 110 : 260, 1.5f, 7, 0.022f, under, 0); int i = IndexOf(id); if (i < 0) continue; chunkMind[i].Cut = k == 0 ? cutA : cutB;
                if (under) for (int j = 0; j < 3; j++) Ink.Pour(from, Any(ref r) * 0.16f + up * 0.05f, r.Range(0.018f, 0.034f), r.Range(1.6f, 3.4f), r.Range(1.8f, 3f), 0.95f, id);
            }
            var past = Beyond(at, 0.45f); Spray(ref r, past, up, 1.2f, under ? 90 : 260, 1, 6, 0.022f, under, 0.7f); Cloud(Beyond(at, 0.9f), under ? 2.2f : 3.2f, under ? 0.5f : 1);
        }

        /// <summary>A little further from the eyes: what only colours the water should not hide what happens in it.</summary>
        Vector3 Beyond(Vector3 at, float by) { var way = at - Eye; float far = way.Length(); return far < 30 && far > 0.2f ? at + way * (by / far) : at; }

        /// <summary>While they haul: with every haul something gives, and it bleeds.</summary>
        void Haul(float dt)
        {
            for (int i = pairCount - 1; i >= 0; i--)
            {
                ref var p = ref pairs[i]; p.Age += dt; if (p.Age > Remains.Stretch + 1.5f) { pairs[i] = pairs[--pairCount]; continue; } // never heard that it gave
                float s = p.Age / Remains.Stretch; int due = s > 0.82f ? 3 : s > 0.46f ? 2 : s > 0.14f ? 1 : 0; if (due <= p.Hauls) continue; p.Hauls = due;
                int a = IndexOf(p.A), b = IndexOf(p.B); if (a < 0 || b < 0) continue; var at = (Chunks[a].Position + Chunks[b].Position) * 0.5f; if (!p.Lengthwise) at.Y -= 0.02f; bool under = Under(at);
                Spray(ref idle, at, p.Way * ((due & 1) * 2 - 1) - Vector3.UnitY * 0.4f, 1.1f, 40 + 25 * due, 0.7f, 2.6f, 0.018f, under, 0.18f);
                for (int k = 0; k < due; k++) Fling(ref idle, MeatA + idle.Range(0, 4), at + Any(ref idle) * 0.08f, Any(ref idle) * 1.2f, idle.Range(0.2f, 0.4f), Chunks[a].Tint, 1, 30);
            }
        }

        /// <summary>One bite out of a body that the sea has: blood and shreds, and every so often a piece comes off and goes with the jaws.</summary>
        void CorpseBitten(ref Rng r, in GameEvent e, WorldState state)
        {
            state.Players.TryGetValue((byte)e.A, out var p); uint fur = p?.FurColor ?? 0; var at = e.P; bool under = Under(at); var pull = Unit(e.V, Vector3.UnitY); var up = Vector3.UnitY;
            Spray(ref r, at + Any(ref r) * 0.15f, pull + up * 0.3f, 0.8f, 90, 1.2f, 5, 0.022f, under, 0.5f); if (under) Cloud(at, 1.3f, 0.45f);
            if (r.Chance(0.55f)) Fling(ref r, MeatA + r.Range(0, 4), at + Any(ref r) * 0.15f, pull * r.Range(0.8f, 2) + Any(ref r), r.Range(0.35f, 0.65f), fur, 1, 40);
            if (r.Chance(0.3f)) Fling(ref r, Fur, at + Any(ref r) * 0.2f, pull + Any(ref r), r.Range(0.6f, 1.1f), fur, 0.7f, 30);
            var bits = (LimbFlags)e.C;
            if (bits == LimbFlags.None)
            {
                // Now and then a loose piece is snatched up instead.
                if (e.B != 0 && r.Chance(0.35f)) for (int i = 0; i < ChunkCount; i++) if (chunkMind[i].Jaws == 0 && !chunkMind[i].Resting && Vector3.DistanceSquared(Chunks[i].Position, at) < 1.2f * 1.2f) { Bite(state, chunkMind[i].Id, e.B, r.Range(1f, 2.5f)); break; }
                return;
            }
            float yaw = p == null ? 0 : SimMath.YawOf(p.Pose.HeadRot); var right = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw)); int first = 0;
            int Off(ref Rng q, int mesh, Vector3 from, float blood) { int id = Fling(ref q, mesh, from, pull * q.Range(1.2f, 2.6f) + Any(ref q) * 0.6f + new Vector3(0, q.Range(0.2f, 1), 0), 1, fur, blood, 80); if (first <= 0) first = id; return id; }
            void Stump(LimbFlags limb) { if (spurtCount < spurts.Length) spurts[spurtCount++] = new Spurt { Player = (byte)(p?.Id ?? 0), Limb = limb }; }
            if ((bits & LimbFlags.LegLeft) != 0) { Off(ref r, Leg, at - right * 0.08f - up * 0.2f, 0.5f); Stump(LimbFlags.LegLeft); }
            if ((bits & LimbFlags.LegRight) != 0) { Off(ref r, Leg, at + right * 0.08f - up * 0.2f, 0.5f); Stump(LimbFlags.LegRight); }
            if ((bits & LimbFlags.ArmLeft) != 0) { Off(ref r, Arm, at - right * 0.17f + up * 0.12f, 0.5f); Stump(LimbFlags.ArmLeft); }
            if ((bits & LimbFlags.ArmRight) != 0) { Off(ref r, Arm, at + right * 0.17f + up * 0.12f, 0.5f); Stump(LimbFlags.ArmRight); }
            if ((bits & LimbFlags.Head) != 0) { Off(ref r, Head, at + up * 0.33f, 0.45f); Stump(LimbFlags.Head); Spray(ref r, at + up * 0.2f, up, 0.6f, 120, 1.5f, 5, 0.022f, under); }
            if ((bits & LimbFlags.Torn) != 0)
            {
                // The trunk goes last, and it comes apart in the middle with everything that was in it.
                int torso = Off(ref r, Torso, at + up * 0.06f, under ? 0.42f : 0.75f), pelvis = Off(ref r, Pelvis, at - up * 0.12f, under ? 0.42f : 0.8f);
                for (int i = 0; i < 4; i++) Join(torso, pelvis, new Vector3(0.05f * (i - 1.5f), -0.19f, 0.04f * ((i & 1) * 2 - 1)), new Vector3(0.045f * (i - 1.5f), 0.10f, 0.03f * ((i & 1) * 2 - 1)), 0.16f, r.Range(0.8f, 1.3f), r.Range(0.014f, 0.030f), r.Range(1.4f, 4f), (int)r.Next());
                for (int i = 0; i < 4; i++) Fling(ref r, Rib, at + Any(ref r) * 0.08f, pull * r.Range(0.5f, 2) + Any(ref r), 1, 0, 0.8f, 60);
                for (int i = 0; i < 6; i++) Fling(ref r, MeatA + r.Range(0, 4), at + Any(ref r) * 0.1f, pull * r.Range(0.5f, 2) + Any(ref r) * 1.2f, r.Range(0.5f, 1), fur, 1, 45);
                Fling(ref r, Heart, at, Any(ref r) * 1.5f, 1, 0, 1, 70); Fling(ref r, Liver, at, Any(ref r), 0.9f, 0, 1, 60);
                String(ref r, at, torso, pelvis, 0, default, 0.95f, 0.016f, 80); String(ref r, at, torso, -1, 0, default, 0.6f, 0.013f, 60);
                Spray(ref r, at, up * 0.4f + pull, 1.2f, 300, 1.5f, 6.5f, 0.024f, under); Cloud(at, 2.2f, 0.8f);
                // Another mouth has the other half.
                int other = 0; float near = 3 * 3; foreach (var kv in state.Monsters) { float d = Vector3.DistanceSquared(kv.Value.Position, at); if (kv.Key != e.B && kv.Value.Action < MonsterAction.Dying && d < near) { near = d; other = kv.Key; } }
                if (other != 0) Bite(state, pelvis, other, r.Range(1.5f, 3.5f));
            }
            if (e.B != 0 && first > 0) Bite(state, first, e.B, r.Range(1.5f, 3f));
        }

        void MonsterHit(ref Rng r, in GameEvent e, WorldState state)
        {
            if (!state.Monsters.TryGetValue(e.A, out var m)) return;
            var at = On(m, e.P); var dir = Unit(e.V, Vector3.UnitY); bool under = Under(at); int n = (int)Math.Clamp(12 + e.F * 1.1f, 14, 150);
            Spray(ref r, at, -dir + new Vector3(0, 0.6f, 0), 0.6f, n * 2 / 3, 1.5f, 5.5f, 0.02f, under); Spray(ref r, at, dir, 0.5f, n / 3, 2, 7, 0.018f, under);
            if (e.F >= 14) Fling(ref r, MeatA + r.Range(0, 4), at, -dir * 1.5f + Any(ref r) + new Vector3(0, 2, 0), MathF.Min(1.6f, 0.5f + e.F * 0.006f), 0, 0.9f, 35);
            if ((MonsterPart)e.C == MonsterPart.Jaw && r.Chance(0.5f)) Fling(ref r, Tooth, at, -dir * 2 + Any(ref r) * 1.5f + new Vector3(0, 2.5f, 0), m.Kind == MonsterKind.Ripjaw ? 0.6f : 1.4f, 0, 0.5f, 40);
            if (under) Cloud(at, Math.Clamp(0.5f + e.F * 0.015f, 0.6f, 2.2f), 0.6f);
        }

        void PartLost(ref Rng r, in GameEvent e, WorldState state)
        {
            if (!state.Monsters.TryGetValue(e.A, out var m)) return;
            var at = On(m, e.P); var part = (MonsterPart)e.C; var dir = Unit(e.V, Vector3.UnitY); bool rip = m.Kind == MonsterKind.Ripjaw; float big = (rip ? 1 : 2.2f) * m.Scale;
            int mesh = part == MonsterPart.Lure ? Liver : part == MonsterPart.Tail && rip ? RipTail : rip ? RipFin : Fin;
            Fling(ref r, mesh, at, dir * 3 + Any(ref r) * 1.5f + new Vector3(0, 3.5f, 0), part == MonsterPart.Lure ? 1.6f : rip ? m.Scale : part == MonsterPart.Tail ? 1.6f * m.Scale : m.Scale, 0, 0.6f, 80);
            for (int i = 0; i < 3; i++) Fling(ref r, MeatA + r.Range(0, 4), at, Any(ref r) * 2.5f + new Vector3(0, 2, 0), 0.6f * big, 0, 1, 45);
            Spray(ref r, at, dir + new Vector3(0, 0.8f, 0), 0.8f, 110, 1.5f, 7, 0.024f, Under(at)); if (Under(at)) Cloud(at, 2 * MathF.Sqrt(big), 0.8f);
        }

        void MonsterDied(ref Rng r, in GameEvent e, WorldState state)
        {
            state.Monsters.TryGetValue(e.A, out var m); var kind = m?.Kind ?? MonsterKind.Ripjaw; var def = MonsterTable.Get(kind); float scale = m?.Scale ?? 1, wide = def.BodyRadius * scale;
            float big = kind == MonsterKind.Ripjaw ? 0.9f : kind == MonsterKind.Hookmaw ? 2.1f : 3.2f; var belly = new Vector3(0, -def.BodyRadius * 0.8f, -def.TailLength * 0.3f);
            var at = m != null ? On(m, belly) : e.P; var push = Limit(e.V, 6) * 0.4f; bool under = Under(at); float messy = 0.7f + 0.6f * Math.Clamp(e.F, 0, 1);
            Vector3 Out(ref Rng q) => Any(ref q) * q.Range(1f, 3.5f) * messy + push + new Vector3(0, q.Range(0.5f, 3f), 0);
            int meat = kind == MonsterKind.Ripjaw ? 7 : 13; for (int i = 0; i < meat; i++) Fling(ref r, MeatA + r.Range(0, 4), at + Any(ref r) * wide * 0.4f, Out(ref r), r.Range(0.6f, 1.2f) * big, 0, 1, r.Range(45f, 75f));
            for (int i = 0; i < 4; i++) Fling(ref r, Rib, at + Any(ref r) * wide * 0.4f, Out(ref r), r.Range(0.9f, 1.4f) * big, 0, 0.8f, 70);
            Fling(ref r, Liver, at, Out(ref r) * 0.7f, 1.1f * big, 0, 1, 70); Fling(ref r, Heart, at, Out(ref r) * 0.8f, 1.1f * big, 0, 1, 70);
            int hoses = kind == MonsterKind.Ripjaw ? 1 : 2; for (int i = 0; i < hoses; i++) String(ref r, at, -1, -1, m?.Id ?? 0, belly * (1 + 0.25f * i), (kind == MonsterKind.Ripjaw ? 1.1f : 3.5f) * scale, 0.02f * MathF.Sqrt(big), 240);
            Spray(ref r, at, new Vector3(0, 0.6f, 0) + Unit(push, Vector3.Zero) * 0.6f, 1.2f, kind == MonsterKind.Ripjaw ? 420 : 700, 1.5f, 6 + 2 * messy, 0.02f + 0.006f * big, under);
            Cloud(at, 4 * wide, 1);
        }

        void Burst(ref Rng r, in GameEvent e, WorldState state)
        {
            state.Monsters.TryGetValue(e.A, out var m); bool small = (m?.Kind ?? MonsterKind.Ripjaw) == MonsterKind.Ripjaw; float big = small ? 0.8f : 1.8f;
            for (int ring = 0; ring < 3; ring++) Spray(ref r, e.P + new Vector3(0, 0.3f, 0), new Vector3(0, 1.4f - 0.3f * ring, 0), 0.8f, 340, 4 + 2 * ring, 9 + 3 * ring, 0.028f, false); // straight up, and then it rains
            for (int i = 0; i < (small ? 14 : 26); i++) Fling(ref r, r.Chance(0.75f) ? MeatA + r.Range(0, 4) : r.Chance(0.5f) ? Rib : BoneA, e.P, Any(ref r) * r.Range(2f, 6f) + new Vector3(0, r.Range(4f, 10f), 0), r.Range(0.4f, 1f) * big, 0, 1, 50);
            for (int i = 0; i < 5; i++) Fling(ref r, Tooth, e.P, Any(ref r) * 5 + new Vector3(0, 7, 0), small ? 0.6f : 1.4f, 0, 0.6f, 50);
            Fling(ref r, small ? RipFin : Fin, e.P, Any(ref r) * 4 + new Vector3(0, 8, 0), 1, 0, 0.7f, 60);
            Cloud(e.P, small ? 3.5f : 7, 1);
        }

        void Butchered(ref Rng r, in GameEvent e, WorldState state)
        {
            if (!state.Monsters.TryGetValue(e.A, out var m)) return;
            var at = On(m, e.P); Spray(ref r, at, Vector3.UnitY, 0.9f, 22, 0.8f, 2.8f, 0.018f, Under(at));
            if (r.Chance(0.4f)) Fling(ref r, MeatA + r.Range(0, 4), at, Any(ref r) + new Vector3(0, 1.5f, 0), r.Range(0.4f, 0.7f), 0, 1, 25);
            if (Under(at - new Vector3(0, 0.4f, 0))) Cloud(at, 1.2f, 0.4f);
        }

        // ------------------------------------------------------------------ making things

        /// <summary>How a monster's head is turned where this point of it is, shaking and all.</summary>
        Quaternion HeadTurn(MonsterState m, Vector3 bind)
        {
            var at = OnHead(m, bind); var z = Unit(OnHead(m, bind + Vector3.UnitZ * 0.2f) - at, Vector3.UnitZ); var x = OnHead(m, bind + Vector3.UnitX * 0.2f) - at; x = Unit(x - z * Vector3.Dot(x, z), Vector3.UnitX);
            return Quaternion.Normalize(CreatureMath.Axes(x, Vector3.Cross(z, x), z));
        }
        Vector3 OnHead(MonsterState m, Vector3 bind) => PlaceOnHead != null ? PlaceOnHead(m, bind) : m.Position + Vector3.Transform(bind * m.Scale, m.Rotation);
        Vector3 On(MonsterState m, Vector3 bind) => PlaceOnBody != null ? PlaceOnBody(m, bind) : m.Position + Vector3.Transform(bind * m.Scale, m.Rotation);
        bool Under(Vector3 at) => at.Y < world.WaterHeight(at.X, at.Z) - 0.04f;
        static Vector3 Unit(Vector3 v, Vector3 otherwise) { float l = v.LengthSquared(); return l > 1e-8f && !float.IsNaN(l) && !float.IsInfinity(l) ? v / MathF.Sqrt(l) : otherwise; }
        static Vector3 Limit(Vector3 v, float max) { float l = v.Length(); return l > max ? v * (max / l) : l >= 0 ? v : Vector3.Zero; }
        static Vector3 Any(ref Rng r) { float y = r.Range(-1f, 1f), a = r.Range(0f, 6.2832f), h = MathF.Sqrt(1 - y * y); return new Vector3(h * MathF.Sin(a), y, h * MathF.Cos(a)); }

        void Spray(ref Rng r, Vector3 at, Vector3 dir, float spread, int count, float slow, float fast, float size, bool under, float fog = 0.95f)
        {
            count = (int)(count * settings.Amount * (settings.MaxDroplets < 1000 ? 0.6f : 1) * (under ? 0.4f : 1)); dir = Unit(dir, Vector3.UnitY);
            if (under)
            {
                // A drop needs air round it. In the sea the same blood leaves as strands, with a few shreds of meat among them.
                int strands = Math.Clamp(count / 6, 2, rich ? 30 : 12); Ink.Burst(at, dir, 0.35f + spread, strands, 0.2f + fast * 0.13f, size * 1.1f, 0.6f + 0.02f * strands, 4 + 0.1f * strands, fog); count /= 12;
            }
            for (int i = 0; i < count; i++)
            {
                float k = r.Next01(); var v = Unit(dir + Any(ref r) * (spread * r.Next01()), dir) * (slow + (fast - slow) * k * k); float s = size * (0.45f + 1.3f * r.Next01() * r.Next01());
                AddDrop(at + Any(ref r) * 0.05f, under ? v * 0.5f : v, s, r.Range(0.1f, 0.7f), under ? r.Range(0.6f, 1.4f) : 4.5f, under);
            }
        }

        void AddDrop(Vector3 at, Vector3 v, float size, float dark, float life, bool under)
        {
            int i = DropletCount; if (i < Droplets.Length) DropletCount++; else { i = dropCursor; dropCursor = (dropCursor + 1) % Droplets.Length; }
            Droplets[i] = new Droplet { Position = at, Velocity = v, Size = size, Darkness = dark }; dropMind[i] = new DropMind { Life = life, Under = under };
        }

        int Fling(ref Rng r, int mesh, Vector3 at, Vector3 v, float scale, uint tint, float blood, float life)
        {
            var spin = Any(ref r) * r.Range(3f, 14f); var turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Any(ref r), r.Range(0f, 3f)));
            if (settings.Amount < 1 && r.Next01() > settings.Amount && mesh != Torso && mesh != Pelvis && !HalfBody.Is(mesh)) return -1;
            int i = ChunkCount;
            if (i < Chunks.Length) ChunkCount++;
            else { float old = -1; for (int k = 0; k < ChunkCount; k++) { float a = chunkMind[k].Age / chunkMind[k].Life + (chunkMind[k].Resting ? 0.5f : 0); if (a > old) { old = a; i = k; } } }
            bool bone = mesh == BoneA || mesh == BoneB || mesh == Rib || mesh == Skull || mesh == Tooth;
            float radius = (mesh == HalfBody.Bottom.Mesh ? 0.12f : HalfBody.Is(mesh) ? 0.16f : mesh == Torso || mesh == Head ? 0.13f : mesh == Pelvis ? 0.1f : mesh == Arm || mesh == Leg ? 0.06f : mesh == RipTail || mesh == Fin ? 0.16f : bone || mesh == EyeGib ? 0.03f : 0.055f) * scale;
            Chunks[i] = new Chunk { Mesh = mesh, Position = at, Rotation = turn, Scale = scale, Blood = bone ? blood * 0.45f : blood, Tint = tint };
            chunkMind[i] = new ChunkMind { Id = nextChunk++, Velocity = Under(at) ? v * 0.5f : v, Spin = spin, Life = life, Radius = radius, Size = scale, Floats = !bone, Afloat = r.Range(15f, 45f), Rise = bone ? -0.45f : r.Chance(0.3f) ? 1 : r.Range(-0.16f, 0.05f) };
            if (Under(at) && !bone && radius > 0.058f && blood > 0.4f && scale > 0.9f) Trail(i);
            return chunkMind[i].Id;
        }

        /// <summary>A piece that bleeds as it goes through the water draws a strand behind it.</summary>
        void Trail(int i) => Ink.Pour(Chunks[i].Position, chunkMind[i].Velocity * 0.08f, MathF.Min(0.05f, chunkMind[i].Radius * 0.42f), 3.0f + chunkMind[i].Radius * 14, 1.8f, 0.9f, chunkMind[i].Id);

        void Bite(WorldState state, int id, int monster, float seconds)
        {
            int i = IndexOf(id); if (i < 0 || !state.Monsters.TryGetValue(monster, out var m)) return; var mouth = Vector3.Zero; foreach (var p in MonsterTable.Get(m.Kind).Parts) if (p.Part == MonsterPart.MouthInside) mouth = p.Centre;
            // Across the mouth and flat between the rows of teeth, so that both ends hang out and the fangs go in: the trunk askew, a limb with its cut end to the front.
            ref var c = ref chunkMind[i]; c.Jaws = monster; c.Velocity *= 0.2f; c.Hold = seconds; bool trunk = c.Radius > 0.1f; var across = new Quaternion(-0.5f, -0.5f, -0.5f, 0.5f);
            c.Grip = mouth + (trunk ? new Vector3(0, -0.095f, 0.17f) : new Vector3(0.06f, -0.085f, 0.13f));     // where the long fangs are
            c.Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, trunk ? -0.75f : 0.6f) * across * (trunk ? Quaternion.CreateFromYawPitchRoll(0, 0.12f, 0.15f) : Quaternion.CreateFromYawPitchRoll(0.4f, 3.0f, 0)));
        }

        void Join(int a, int b, Vector3 onA, Vector3 onB, float rest, float max, float radius, float life, int seed)
        { if (a > 0 && b > 0 && tieCount < ties.Length) ties[tieCount++] = new Tie { A = a, B = b, OnA = onA, OnB = onB, Rest = rest, Max = max, Radius = radius, Life = life, Seed = seed & 1023 }; }

        /// <summary>Intestines: tied to one or two pieces, or hanging out of a monster.</summary>
        void String(ref Rng r, Vector3 at, int a, int b, int monster, Vector3 anchor, float length, float radius, float life, Vector3 onA = default, Vector3 onB = default)
        {
            int slot = 0; float old = -1; if (settings.MaxGuts <= 0) return;
            for (int i = 0; i < gutMind.Length; i++) { if (!gutMind[i].Used) { slot = i; break; } float t = gutMind[i].Age / gutMind[i].Life; if (t > old) { old = t; slot = i; } }
            gutMind[slot] = new GutMind { Used = true, A = a, B = b, Monster = monster, Anchor = anchor, OnA = onA, OnB = onB, Life = life, Link = length / (PointsPerGut - 1), Seed = r.Next01() }; Guts[slot].Radius = radius;
            for (int i = 0; i < PointsPerGut; i++) { var p = at + Any(ref r) * (0.03f + length * 0.06f); GutPoints[slot * PointsPerGut + i] = p; gutWas[slot * PointsPerGut + i] = p - Any(ref r) * 0.02f; }
            gutRadius[slot % gutRadius.Length] = radius;
        }
        readonly float[] gutRadius = new float[64];

        void Cloud(Vector3 at, float radius, float ink)
        {
            if (settings.MaxClouds <= 0) return;
            float top = world.WaterHeight(at.X, at.Z); if (at.Y > top + 1.2f) return; // too high up to colour the water yet
            at.Y = MathF.Min(at.Y, top - 0.15f); ink *= 0.4f + 0.6f * MathF.Min(1, settings.Amount); int i = -1; float worst = float.MaxValue;
            for (int k = 0; k < CloudCount; k++) if (Vector3.Distance(Clouds[k].Position, at) < 0.45f * MathF.Max(radius, cloudMind[k].Radius) && cloudMind[k].Age < 12) { i = k; break; }
            if (i >= 0)
            {
                // More of the same: feed the cloud that is there.
                ref var c = ref cloudMind[i]; float share = radius / (radius + c.Radius); Clouds[i].Position = Vector3.Lerp(Clouds[i].Position, at, share * 0.5f);
                c.Radius = MathF.Min(MathF.Max(9, radius), MathF.Pow(c.Radius * c.Radius * c.Radius + radius * radius * radius, 1 / 3f)); c.Ink = MathF.Min(1, c.Ink + ink * 0.4f); c.Age = MathF.Min(c.Age, CloudGrow * 0.5f);
                return;
            }
            if (CloudCount < Clouds.Length) i = CloudCount++; else for (int k = 0; k < CloudCount; k++) { float v = Clouds[k].Density * cloudMind[k].Radius; if (v < worst) { worst = v; i = k; } }
            Clouds[i] = new BloodCloud { Position = at, Radius = radius * 0.2f }; cloudMind[i] = new CloudMind { Radius = radius, Ink = ink, Grow = CloudGrow, Life = CloudFade };
        }

        /// <summary>v: how it came down. A fast slanting drop throws its splash on ahead, a heavy one leaves a pool, a piece that slides a smear.</summary>
        void Stain(Vector3 at, Vector3 normal, int raft, float size, WorldState state, Vector3 v, bool slides = false)
        {
            var flat = v - normal * Vector3.Dot(v, normal);
            if (raft != 0) { if (!state.Rafts.TryGetValue(raft, out var r)) return; var back = Quaternion.Conjugate(r.Rotation); at = r.ToLocal(at); normal = Vector3.Transform(normal, back); flat = Vector3.Transform(flat, back); }
            float along = flat.Length(); int shape = slides ? 6 : along > 1.6f && idle.Chance(0.7f) ? 3 + idle.Range(0, 2) : size > 0.075f || idle.Chance(0.35f) ? idle.Range(0, 3) : 7; if (shape == 0 && size > 0.09f && idle.Chance(0.3f)) shape = 5;
            int i = SplatCount;
            if (i < Splats.Length) SplatCount++;
            else
            {
                // Full: the smallest of a few old ones makes room, so that pools outlive specks.
                i = splatCursor; for (int k = 1; k < 6; k++) { int j = (splatCursor + k * 7) % Splats.Length; if (Splats[j].Size < Splats[i].Size) i = j; } splatCursor = (splatCursor + 1) % Splats.Length;
            }
            float spin = shape >= 3 && shape <= 6 && along > 0.2f ? MathF.Atan2(flat.X, flat.Z) + idle.Range(-0.3f, 0.3f) : idle.Range(0f, 6.2832f);
            Splats[i] = new Splat { Position = at + normal * 0.004f, Normal = normal, RaftId = raft, Size = size, Spin = spin, Wetness = 1, Shape = (byte)shape }; splatMind[i] = new SplatMind { Full = size };
        }

        // ------------------------------------------------------------------ every frame

        public void Update(WorldState state, double now, float dt)
        {
            if (settings.Amount <= 0 || !(dt > 0)) return;
            dt = MathF.Min(dt, 0.1f);
            dyingHere -= dt; Pump(state, dt); MoveDrops(state, dt); Haul(dt); MoveChunks(state, dt); KeepOff(); Stretch(dt); SwingLimbs(dt); Ink.Step(world, dt); Age(state, dt); DragGuts(state, dt);
            lastStep = dt;
        }

        /// <summary>Stumps: in time with a heart that is giving up.</summary>
        void Pump(WorldState state, float dt)
        {
            for (int i = spurtCount - 1; i >= 0; i--)
            {
                ref var s = ref spurts[i]; s.Age += dt;
                if (s.Age > SpurtSeconds || !state.Players.TryGetValue(s.Player, out var p) || p.Life == LifeState.Dead) { spurts[i] = spurts[--spurtCount]; continue; }
                float left = 1 - s.Age / SpurtSeconds; s.Beat += dt * (1 + 1.4f * left); float beat = s.Beat - MathF.Floor(s.Beat);
                if (beat > 0.22f) continue;
                float yaw = SimMath.YawOf(p.Pose.HeadRot); var right = new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw)); bool leftSide = (s.Limb & (LimbFlags.ArmLeft | LimbFlags.LegLeft)) != 0, arm = (s.Limb & (LimbFlags.ArmLeft | LimbFlags.ArmRight)) != 0;
                bool neck = s.Limb == LimbFlags.Head; var side = neck ? Vector3.Zero : leftSide ? -right : right; var at = p.Pose.Head + side * (arm ? 0.17f : 0.08f) - new Vector3(0, neck ? 0.12f : arm ? 0.22f : 0.52f, 0); bool under = Under(at);
                float n = 190 * left * dt * settings.Amount; int count = (int)n + (idle.Chance(n - (int)n) ? 1 : 0); var dir = neck ? Vector3.UnitY : arm ? side + new Vector3(0, 0.5f, 0) : side * 0.4f - new Vector3(0, 0.6f, 0);
                for (int k = 0; k < count; k++) AddDrop(at, Unit(dir + Any(ref idle) * 0.25f, dir) * (1 + 3 * left * idle.Next01()) + p.Pose.Velocity * 0.5f, 0.012f + 0.014f * idle.Next01(), 0.15f, under ? 0.9f : 4, under);
                if (under && beat < dt * 2.4f) Cloud(at, 0.9f, 0.35f);
            }
        }

        void MoveDrops(WorldState state, float dt)
        {
            float air = MathF.Exp(-0.35f * dt), water = MathF.Exp(-5 * dt); bool crowded = SplatCount > Splats.Length * 3 / 4;
            for (int i = DropletCount - 1; i >= 0; i--)
            {
                ref var d = ref Droplets[i]; ref var m = ref dropMind[i]; m.Age += dt; d.Age01 = MathF.Min(1, m.Age / m.Life); bool gone = m.Age >= m.Life;
                if (m.Under) { d.Velocity = d.Velocity * water + new Vector3(0, -0.15f * dt, 0); d.Position += d.Velocity * dt; }
                else if (!gone)
                {
                    d.Velocity *= air; d.Velocity.Y -= 9.81f * dt; var to = d.Position + d.Velocity * dt;
                    if (Vector3.DistanceSquared(to, Eye) < 0.09f) { OnLens += d.Size * 1.5f; gone = true; }
                    else if (world.Sweep(d.Position, to, 0, out var at, out var normal, out int raft) && at.Y > world.WaterHeight(at.X, at.Z) - 0.05f)
                    { gone = true; if (idle.Chance(crowded ? 0.12f : 0.38f)) Stain(at, normal, raft, d.Size * idle.Range(2.5f, 6f), state, d.Velocity); }
                    else if (to.Y < 3 && to.Y < world.WaterHeight(to.X, to.Z)) gone = true;
                    else d.Position = to;
                }
                if (!gone) continue;
                int last = --DropletCount; Droplets[i] = Droplets[last]; dropMind[i] = dropMind[last];
            }
            if (dropCursor >= Math.Max(1, DropletCount)) dropCursor = 0;
        }

        void MoveChunks(WorldState state, float dt)
        {
            for (int i = ChunkCount - 1; i >= 0; i--)
            {
                ref var c = ref Chunks[i]; ref var m = ref chunkMind[i]; m.Age += dt;
                if (m.Age >= m.Life || m.Gulp && m.Size < 0.12f) { int last = --ChunkCount; Chunks[i] = Chunks[last]; chunkMind[i] = chunkMind[last]; continue; }
                c.Scale = m.Size * Math.Clamp((m.Life - m.Age) / 2, 0.02f, 1);
                if (m.Jaws == 0) Swallow(state, c.Position, ref m);
                if (m.Jaws != 0)
                {
                    if (m.Age < m.Hold && state.Monsters.TryGetValue(m.Jaws, out var by) && by.Action < MonsterAction.Dying)
                    {
                        if (m.Half)
                        {
                            // It swings about the teeth, and the teeth go with the head, however hard that shakes.
                            m.Blend = m.BlendBy > 0 ? MathF.Min(1, m.Blend + dt / m.BlendBy) : Remains.Strain(m.Age) / 0.12f; var hang = HeadTurn(by, m.Grip) * Quaternion.Slerp(m.Turn, m.TurnTo, SimMath.Smooth(m.Blend));
                            c.Rotation = Quaternion.Normalize(Quaternion.Slerp(c.Rotation, Quaternion.Normalize(hang), 1 - MathF.Exp(-13 * dt))); var there = OnHead(by, m.Grip) - Vector3.Transform(m.Tooth * c.Scale, c.Rotation); var step = Vector3.Lerp(c.Position, there, m.Age > 0.35f ? 1 : 1 - MathF.Exp(-(8 + 60 * m.Age) * dt));
                            m.Velocity = Limit((step - c.Position) / dt, 3); c.Position = step; m.Wet = Under(step); continue;
                        }
                        // The snapping jaws suck it in, and the teeth hold it from where they meet it: a piece never jumps across the water.
                        var mouth = OnHead(by, m.Grip); var way = mouth - c.Position; float far = way.Length(); m.Held |= far < 0.12f;
                        var held = c.Position + (m.Held ? way * (1 - MathF.Exp(-22 * dt)) : way * (MathF.Min(far, (m.Radius > 0.1f ? 3f + 6f * m.Age : 0.7f + 2.2f * m.Age) * dt) / far)); m.Velocity = Limit((held - c.Position) / dt, 6); c.Position = held;
                        c.Rotation = Quaternion.Slerp(c.Rotation, Quaternion.Normalize(HeadTurn(by, m.Grip) * m.Turn), 1 - MathF.Exp(-14 * dt)); m.Wet = true; if (m.Held) { c.Crush += (1 - c.Crush) * (1 - MathF.Exp(-12 * dt)); if (m.Gulp) m.Size *= MathF.Exp(-7 * dt); } continue;
                    }
                    m.Jaws = 0;
                }
                if (m.Resting) { Ride(state, ref c, ref m, dt); if (m.Resting) continue; }

                float top = world.WaterHeight(c.Position.X, c.Position.Z); bool wet = c.Position.Y < top;
                if (wet && !m.Wet && m.Radius > 0.05f && m.Velocity.Y < -1) { Cloud(c.Position, 0.5f + 3 * m.Radius, 0.4f); Trail(i); }
                m.Wet = wet;
                if (wet)
                {
                    m.Afloat -= dt; m.Velocity *= MathF.Exp(-2.6f * dt); m.Spin *= MathF.Exp(-1.8f * dt);
                    // A few pieces come up and lie on the sea; most hang in it where they came off, each sinking at its own pace.
                    bool up = m.Floats && m.Afloat > 0 && m.Rise > 0.5f; float skin = top - (m.Afloat > 0 && !up ? 0.12f + m.Radius : 0.04f), want = up ? Math.Clamp((skin - c.Position.Y) * 3, -1, 0.5f) : m.Afloat > 0 ? MathF.Min(m.Rise, (skin - c.Position.Y) * 3) : MathF.Min(m.Rise, -0.25f); m.Velocity.Y += (want - m.Velocity.Y) * MathF.Min(1, 3 * dt);
                    var drift = WorldGen.Current(c.Position.X, c.Position.Z); m.Velocity.X += (drift.X - m.Velocity.X) * dt * 0.8f; m.Velocity.Z += (drift.Y - m.Velocity.Z) * dt * 0.8f;
                    if (up && c.Position.Y > top - 0.12f) c.Position.Y += (top - 0.04f - c.Position.Y) * MathF.Min(1, 4 * dt);
                    c.Blood = MathF.Max(0.25f, c.Blood - 0.01f * dt); // the sea washes it
                }
                else m.Velocity.Y -= 9.81f * dt;
                var to = c.Position + m.Velocity * dt; float spin = m.Spin.Length();
                if (spin > 0.05f) c.Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(m.Spin / spin, spin * dt) * c.Rotation);
                if (world.Sweep(c.Position, to, m.Radius * 0.7f, out var at, out var normal, out int raft) && (!wet || raft == 0))
                {
                    float into = Vector3.Dot(m.Velocity, normal); c.Position = at + normal * (m.Radius * 0.7f);
                    if (!wet && into < -1) { Stain(at, normal, raft, 0.10f + m.Radius * idle.Range(1.6f, 2.8f), state, m.Velocity); if (idle.Chance(0.4f)) Stain(at + (m.Velocity - normal * into) * 0.05f, normal, raft, 0.10f + m.Radius * 2.2f, state, m.Velocity, true); }
                    m.Velocity -= normal * (into * 1.25f); m.Velocity *= 0.55f; m.Spin *= 0.5f;
                    if (m.Velocity.LengthSquared() < 0.35f)
                    {
                        m.Resting = true; m.Raft = raft;
                        if (raft != 0 && state.Rafts.TryGetValue(raft, out var r)) { m.Local = r.ToLocal(c.Position); m.Turn = Quaternion.Conjugate(r.Rotation) * c.Rotation; }
                    }
                }
                else c.Position = to;
                // Trails while it flies.
                if (wet || m.Age > 1.6f || c.Blood < 0.6f) continue;
                m.Drip += dt * 34 * settings.Amount; while (m.Drip > 1) { m.Drip -= 1; AddDrop(c.Position, m.Velocity * 0.6f + Any(ref idle) * 0.4f, 0.01f + 0.012f * idle.Next01(), 0.4f, 3, false); }
            }
        }

        void KeepOff()
        {
            for (int i = 0; i < ChunkCount; i++)
            {
                ref var c = ref Chunks[i]; ref var m = ref chunkMind[i]; if (m.Resting || !Aside(ref c.Position, Room + m.Radius, i, out var away)) continue;
                float into = Vector3.Dot(m.Velocity, away); if (into < 0) m.Velocity -= away * into;
            }
        }

        /// <summary>Moves a point out of the space before the eyes. True if it was in there.</summary>
        bool Aside(ref Vector3 p, float room, int seed, out Vector3 away)
        {
            away = p - Eye; float far = away.Length(); if (far >= room) return false;
            away = far > 1e-3f ? away / far : Vector3.Normalize(new Vector3(MathF.Sin(seed * 2.4f), -0.4f, MathF.Cos(seed * 2.4f))); p = Eye + away * room; return true;
        }

        /// <summary>How far the eyes are from a line between two points.</summary>
        float ToEye(Vector3 a, Vector3 b) { var d = b - a; float t = Math.Clamp(Vector3.Dot(Eye - a, d) / MathF.Max(1e-6f, d.LengthSquared()), 0, 1); return Vector3.Distance(Eye, a + d * t); }

        /// <summary>Holds joined pieces together until the flesh between them tears.</summary>
        void Stretch(float dt)
        {
            SinewCount = 0;
            for (int i = tieCount - 1; i >= 0; i--)
            {
                ref var t = ref ties[i]; t.Age += dt; int a = IndexOf(t.A), b = IndexOf(t.B); if (a < 0 || b < 0) { ties[i] = ties[--tieCount]; continue; }
                ref var ca = ref Chunks[a]; ref var cb = ref Chunks[b]; var pa = ca.Position + Vector3.Transform(t.OnA * ca.Scale, ca.Rotation); var pb = cb.Position + Vector3.Transform(t.OnB * cb.Scale, cb.Rotation);
                var d = pb - pa; float l = d.Length(); bool fixA = chunkMind[a].Jaws != 0 || chunkMind[a].Resting, fixB = chunkMind[b].Jaws != 0 || chunkMind[b].Resting;   // jaws are stronger than sinew
                // A dozen of them snap in one place, and that place is what everybody looks at: hardly a cloud from each.
                if (l > t.Max || t.Age > t.Life) { if (Under(pa)) Ink.Burst((pa + pb) * 0.5f, l > 1e-4f ? d / l : Vector3.UnitY, 0.5f, 3, 0.4f, t.Radius * 0.7f, 0.5f, 3, 0.16f); ties[i] = ties[--tieCount]; continue; }
                if (l > t.Rest && !(fixA && fixB))
                {
                    var pull = d * ((l - t.Rest) / l * MathF.Min(1, 14 * dt)); float share = fixA ? 0 : fixB ? 1 : 0.5f;
                    ca.Position += pull * share; cb.Position -= pull * (1 - share); chunkMind[a].Velocity += pull * (share * 2.5f); chunkMind[b].Velocity -= pull * ((1 - share) * 2.5f);
                }
                float seen = Math.Clamp((ToEye(pa, pb) - Room * 0.6f) / (Room * 0.6f), 0, 1); if (seen < 0.05f) continue; // a strand right across the view thins out to nothing
                Sinews[SinewCount++] = new Sinew { A = pa, B = pb, Radius = t.Radius * seen * MathF.Min(1, (t.Life - t.Age) * 3), Stretch = Math.Clamp((l - t.Rest) / MathF.Max(0.01f, t.Max - t.Rest), 0, 1), Seed = t.Seed };
            }
        }

        /// <summary>Arms and legs come after everything that moves the trunk they hang from.</summary>
        void SwingLimbs(float dt)
        {
            Limbs.Tick(dt, lastStep > 1e-4f ? Math.Clamp(dt / lastStep, 0.3f, 3) : 1);
            for (int i = 0; i < ChunkCount; i++)
            {
                ref var c = ref Chunks[i]; if (c.Limbs == 0) continue; ref var m = ref chunkMind[i]; m.Still = m.Resting ? m.Still + dt : 0;
                Limbs.Swing(c.Limbs - 1, c, m.Jaws != 0, m.Still > 3, world, Eye, Room);
            }
        }

        int IndexOf(int id) { if (id > 0) for (int i = 0; i < ChunkCount; i++) if (chunkMind[i].Id == id) return i; return -1; }

        void Ride(WorldState state, ref Chunk c, ref ChunkMind m, float dt)
        {
            if (m.Raft == 0) return;
            if (!state.Rafts.TryGetValue(m.Raft, out var r)) { m.Resting = false; m.Raft = 0; m.Velocity = Vector3.Zero; return; }
            var down = Vector3.Transform(-Vector3.UnitY, Quaternion.Conjugate(r.Rotation)); float slope = MathF.Sqrt(down.X * down.X + down.Z * down.Z);
            if (slope > 0.09f) m.Local += new Vector3(down.X, 0, down.Z) * ((slope - 0.09f) * 2.2f * dt / slope); // slithers about in a swell
            c.Position = r.ToWorld(m.Local); c.Rotation = r.Rotation * m.Turn;
            if (RaftBuilding.OverDeck(r, m.Local)) return;
            m.Resting = false; m.Raft = 0; m.Velocity = r.Velocity;
        }

        /// <summary>A mouth that is busy near by takes the smaller pieces: they go in between the teeth and down.</summary>
        void Swallow(WorldState state, Vector3 at, ref ChunkMind m)
        {
            if (!m.Wet || !m.Floats || m.Half || m.Radius > 0.08f || m.Age < 1.2f || (m.Id + (int)(m.Age * 10)) % 5 != 0) return;
            foreach (var kv in state.Monsters)
            {
                var a = kv.Value; if (a.Action != MonsterAction.Feed && a.Action != MonsterAction.Bite && a.Action != MonsterAction.Thrash) continue;
                var teeth = Remains.Teeth(a.Kind); if (Vector3.DistanceSquared(OnHead(a, teeth), at) > 0.42f * 0.42f * a.Scale * a.Scale) continue;
                m.Jaws = kv.Key; m.Grip = teeth - new Vector3(0, 0.02f, 0.30f); m.Hold = m.Age + 2; m.Held = false; m.Gulp = true; m.Turn = Quaternion.Identity; Ink.Burst(at, Vector3.UnitY, 1, 4, 0.5f, 0.018f, 0.5f, 3, 0.4f); return;
            }
        }

        void Age(WorldState state, float dt)
        {
            for (int i = CloudCount - 1; i >= 0; i--)
            {
                ref var c = ref Clouds[i]; ref var m = ref cloudMind[i]; m.Age += dt;
                if (m.Age >= m.Grow + m.Life) { int last = --CloudCount; Clouds[i] = Clouds[last]; cloudMind[i] = cloudMind[last]; continue; }
                float open = 1 - MathF.Pow(1 - MathF.Min(1, m.Age / m.Grow), 3), fade = 1 - SimMath.Smooth((m.Age - m.Grow * 0.5f) / m.Life); c.Radius += (m.Radius * (0.15f + 0.85f * open) - c.Radius) * MathF.Min(1, 4 * dt);
                c.Density = m.Ink * fade * MathF.Min(1, m.Age * 5); var drift = WorldGen.Current(c.Position.X, c.Position.Z); c.Position += new Vector3(drift.X, 0, drift.Y) * (0.6f * dt);
            }
            float rain = Math.Clamp((state.Storm01 - 0.3f) * 1.6f, 0, 1);
            for (int i = SplatCount - 1; i >= 0; i--)
            {
                ref var s = ref Splats[i]; ref var m = ref splatMind[i]; m.Dry += dt / DrySeconds; s.Wetness = MathF.Max(0, 1 - m.Dry);
                if (rain > 0) { s.Size -= m.Full * rain * dt / 25; s.Wetness = MathF.Max(s.Wetness, 0.5f * rain); }
                RaftState r = null; bool gone = s.Size < m.Full * 0.15f || m.Dry > 4 || (s.RaftId != 0 && !state.Rafts.TryGetValue(s.RaftId, out r)) || (r != null && !RaftBuilding.OverDeck(r, s.Position));
                if (gone) { int last = --SplatCount; Splats[i] = Splats[last]; splatMind[i] = splatMind[last]; continue; }
                if (s.Wetness < 0.35f || m.Slid > 0.3f) continue;
                // Still runny: creeps downhill, whichever way that is on a tilting deck.
                var down = r != null ? Vector3.Transform(-Vector3.UnitY, Quaternion.Conjugate(r.Rotation)) : -Vector3.UnitY; down -= s.Normal * Vector3.Dot(down, s.Normal); float slope = down.Length();
                if (slope < 0.03f) continue;
                float run = slope * 0.09f * (s.Wetness - 0.3f) * MathF.Min(2, s.Size * 14) * dt; s.Position += down * (run / slope); m.Slid += run;
            }
            if (splatCursor >= Math.Max(1, SplatCount)) splatCursor = 0;
        }

        bool FindChunk(int id, Vector3 on, out Vector3 at) { int i = IndexOf(id); at = i < 0 ? default : Chunks[i].Position + Vector3.Transform(on * Chunks[i].Scale, Chunks[i].Rotation); return i >= 0; }
        /// <summary>Where a piece bleeds from.</summary>
        bool FindCut(int id, out Vector3 at) { int i = IndexOf(id); at = i < 0 ? default : Chunks[i].Position + Vector3.Transform(chunkMind[i].Cut * Chunks[i].Scale, Chunks[i].Rotation); return i >= 0; }
        bool FindChunk(int id, out Vector3 at) { at = default; if (id > 0) for (int i = 0; i < ChunkCount; i++) if (chunkMind[i].Id == id) { at = Chunks[i].Position; return true; } return false; }

        void DragGuts(WorldState state, float dt)
        {
            // Below 40 % a Hookmaw trails its own insides.
            foreach (var kv in state.Monsters)
            {
                var m = kv.Value; if (m.Kind != MonsterKind.Hookmaw || m.Health01 >= 0.4f || m.Action >= MonsterAction.Dying) continue;
                bool has = false; for (int i = 0; i < gutMind.Length; i++) has |= gutMind[i].Used && gutMind[i].Monster == m.Id;
                if (!has) { var anchor = new Vector3(0.2f, -0.85f, -1.9f); String(ref idle, On(m, anchor), -1, -1, m.Id, anchor, 3.2f * m.Scale, 0.034f, 600); }
            }
            GutCount = 0; float step = lastStep > 1e-4f ? Math.Clamp(dt / lastStep, 0.3f, 3) : 1;
            for (int g = 0; g < gutMind.Length; g++)
            {
                ref var s = ref gutMind[g]; if (!s.Used) continue;
                s.Age += dt; if (s.Age > s.Life) { s.Used = false; continue; }
                int first = g * PointsPerGut, end = first + PointsPerGut - 1; bool a = FindChunk(s.A, s.OnA, out var pa), b = FindChunk(s.B, s.OnB, out var pb);
                if (s.Monster != 0) { if (state.Monsters.TryGetValue(s.Monster, out var m) && m.ButcherStage < 3) { pa = On(m, s.Anchor); a = true; } else { s.Monster = 0; s.Life = MathF.Min(s.Life, s.Age + 20); } }
                float length = s.Link * (PointsPerGut - 1);
                if (a && b && Vector3.Distance(pa, pb) > length * (1.02f + 0.16f * s.Seed))
                {
                    // As soon as it is taut it tears, at either end, and springs back.
                    bool keepA = s.Seed * 7 % 1 < 0.5f; if (keepA) { s.B = -1; b = false; } else { s.A = -1; a = false; } var home = keepA ? pa : pb;
                    for (int i = first; i <= end; i++) { float loose = (keepA ? i - first : end - i) / (PointsPerGut - 1f); gutWas[i] -= Unit(home - GutPoints[i], Vector3.UnitY) * (loose * 4.5f * dt) + Any(ref idle) * (loose * 1.2f * dt); }
                }
                for (int i = first; i <= end; i++)
                {
                    // Whatever is dragged through water flutters, most where it is loose.
                    if (GutPoints[i].Y < world.WaterHeight(GutPoints[i].X, GutPoints[i].Z))
                    {
                        float u = (i - first) / (PointsPerGut - 1f), loose = a && b ? 2.4f * u * (1 - u) : a ? u : b ? 1 - u : 0.35f, fast = MathF.Min(5, Vector3.Distance(GutPoints[i], gutWas[i]) / MathF.Max(dt, 1e-4f)), beat = s.Age * 8.5f + (b && !a ? 1 : -1) * u * 7.5f + s.Seed * 40;
                        var along = Unit(GutPoints[Math.Min(i + 1, end)] - GutPoints[Math.Max(i - 1, first)], Vector3.UnitZ); var side = Unit(Vector3.Cross(along, MathF.Abs(along.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX), Vector3.UnitX); var up = Vector3.Cross(side, along);
                        gutWas[i] -= (side * MathF.Sin(beat) + up * MathF.Cos(beat * 0.77f + 1)) * (loose * (0.8f + 3.6f * fast) * dt * dt);
                    }
                    var p = GutPoints[i]; bool wet = p.Y < world.WaterHeight(p.X, p.Z); var v = Limit((p - gutWas[i]) * step, 14 * dt) * MathF.Exp((wet ? -3.5f : -0.4f) * dt);
                    gutWas[i] = p; GutPoints[i] = p + v + new Vector3(0, (wet ? -0.35f : -9.81f) * dt * dt, 0);
                }
                for (int k = 0; k < 6; k++)
                {
                    if (a) GutPoints[first] = pa; if (b) GutPoints[end] = pb;
                    for (int i = first; i < end; i++)
                    {
                        var d = GutPoints[i + 1] - GutPoints[i]; float l = d.Length(); if (l < 1e-5f) { GutPoints[i + 1].Y += 1e-3f; continue; }
                        bool holdA = a && i == first, holdB = b && i + 1 == end; var fix = d * ((l - s.Link) / l); if (l < s.Link) fix *= 0.3f; // slack is allowed to bunch up
                        if (holdA && holdB) continue; if (holdA) GutPoints[i + 1] -= fix; else if (holdB) GutPoints[i] += fix; else { GutPoints[i] += fix * 0.5f; GutPoints[i + 1] -= fix * 0.5f; }
                    }
                }
                float radius = gutRadius[g % gutRadius.Length];
                for (int i = first + (a ? 1 : 0); i <= end - (b ? 1 : 0); i++)
                    if (world.Sweep(gutWas[i], GutPoints[i], radius, out var at, out var normal, out _)) { GutPoints[i] = at + normal * radius; gutWas[i] = Vector3.Lerp(gutWas[i], GutPoints[i], 0.6f); }
                for (int i = first; i <= end; i++) if (Aside(ref GutPoints[i], Room + radius, i, out _)) gutWas[i] = GutPoints[i];
                Guts[GutCount++] = new GutRope { First = first, Count = PointsPerGut, Radius = radius * MathF.Min(1, (s.Life - s.Age) * 0.5f) };
            }
        }
    }
}
