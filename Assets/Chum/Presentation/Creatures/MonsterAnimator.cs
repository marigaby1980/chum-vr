using System;
using System.Numerics;
using Chum.Core;
using static Chum.Presentation.CreatureMath;

namespace Chum.Presentation
{
    /// <summary>
    /// Poses all three monsters. The head is exactly where the server says; the body follows the path the head has swum, with
    /// the same SwimTrail the server tests hits against, plus a swimming wave that grows towards the tail. Jaws gape before a
    /// bite and meet at MonsterDef.BiteHitTime, which is the moment the damage lands.
    /// </summary>
    public sealed class MonsterAnimator : IMonsterAnimator
    {
        /// <summary>A Hookmaw under this share of its health trails its own guts.</summary>
        public const float GutsBelow = 0.4f;
        public const int GutPoints = 16;

        readonly MonsterKind kind; readonly MonsterDef def; readonly Rig rig;
        readonly int head, jaw, jawHinge, jawTop, jawBottom, jawL, jawR, eyeL, eyeR, dorsal, gillL, gillR, tail;
        readonly int[] trunk, finL, finR, lure; readonly int[] partBone = new int[10]; readonly Vector3[] partAt = new Vector3[10];
        readonly SwimTrail[] trails = new SwimTrail[1]; float trailScale = -1;

        bool started; Vector3 lastPosition; double lastNow, lastAction = -1; float beat, wave = 1, speed, turnRate, lastYaw, jaw01, jawFrom, awash, flush, lastHealth = 1, glow, eyeGlow = 1, blood, roll, rollRate, sail = 0.5f, wet = 1, eyeYaw, eyePitch;
        Vector3 lureTip, lureVelocity; readonly Vector3[] guts = new Vector3[GutPoints], gutsBefore = new Vector3[GutPoints]; bool gutsOut;
        Vector3 rootPosition; Quaternion rootRotation = Quaternion.Identity; float rootScale = 1; CreatureLook look;
        Vector3 aside; readonly SightLine.Bar[] bars; // how far out of somebody's view it is drawn

        public SkeletonDef Skeleton => rig.Def;
        public int MonsterId { get; private set; }
        public Vector3 RootPosition => rootPosition;
        public Quaternion RootRotation => rootRotation;
        public float RootScale => rootScale;
        public BonePose[] Pose => rig.Pose;
        public CreatureLook Look => look;
        /// <summary>World points of the intestines a badly wounded Hookmaw drags along, belly first. Zero = nothing hangs out.</summary>
        public int GutCount => gutsOut ? GutPoints : 0;
        public Vector3[] Guts => guts;
        public float GutRadius => 0.075f * rootScale;

        /// <summary>The bones a model must have (Docs/ASSETS.md).</summary>
        internal static string[] Bones(MonsterKind kind)
        {
            switch (kind)
            {
                case MonsterKind.Ripjaw: return "root head jaw eye_l eye_r gill_l gill_r fin_l fin_r dorsal spine1 spine2 spine3 spine4 spine5 spine6 spine7 spine8 tail".Split(' ');
                case MonsterKind.Hookmaw: return "root head jaw jaw_hinge lure1 lure2 lure3 lure_tip eye_l eye_r fin_l1 fin_l2 fin_r1 fin_r2 spine1 spine2 spine3 spine4 spine5 spine6 spine7 tail".Split(' ');
                default: var s = "root head jaw_top jaw_bottom jaw_l jaw_r eye_l eye_r horn_l horn_r neck1 neck2 neck3 neck4"; for (int i = 1; i <= 28; i++) s += " spine" + i; return (s + " tail").Split(' ');
            }
        }

        public MonsterAnimator(MonsterKind kind, SkeletonDef skeleton)
        {
            this.kind = kind; def = MonsterTable.Get(kind); rig = new Rig(skeleton); int F(string n) => rig.Find(n);
            head = F("head"); jaw = F("jaw"); jawHinge = F("jaw_hinge"); jawTop = F("jaw_top"); jawBottom = F("jaw_bottom"); jawL = F("jaw_l"); jawR = F("jaw_r"); eyeL = F("eye_l"); eyeR = F("eye_r"); dorsal = F("dorsal"); gillL = F("gill_l"); gillR = F("gill_r"); tail = F("tail");
            finL = kind == MonsterKind.Hookmaw ? new[] { F("fin_l1"), F("fin_l2") } : new[] { F("fin_l"), -1 }; finR = kind == MonsterKind.Hookmaw ? new[] { F("fin_r1"), F("fin_r2") } : new[] { F("fin_r"), -1 };
            lure = new[] { F("lure1"), F("lure2"), F("lure3"), F("lure_tip") };
            int n = 0; bool Trunk(string b) => b.StartsWith("spine", StringComparison.Ordinal) || b.StartsWith("neck", StringComparison.Ordinal) || b == "tail"; foreach (var b in skeleton.Names) if (Trunk(b)) n++;
            trunk = new int[n]; n = 0; for (int i = 0; i < skeleton.Names.Length; i++) if (Trunk(skeleton.Names[i])) trunk[n++] = i; bars = new SightLine.Bar[n + 5];
            // one hit sphere and the bone that carries it for every part, for PartPosition
            for (int p = 0; p < 10; p++)
            {
                partAt[p] = new Vector3(0, 0, -def.BodyRadius); foreach (var s in def.Parts) if ((int)s.Part == p) { partAt[p] = s.Centre; break; }
                int b = (MonsterPart)p switch { MonsterPart.Jaw => jaw >= 0 ? jaw : jawBottom, MonsterPart.Eye => eyeL, MonsterPart.FinLeft => finL[0], MonsterPart.FinRight => finR[0], MonsterPart.Tail => tail, MonsterPart.Lure => lure[3], MonsterPart.Head => head, MonsterPart.MouthInside => head, _ => -1 };
                partBone[p] = b >= 0 ? b : TrunkAt(partAt[p].Z);
            }
        }

        int TrunkAt(float z) { int best = head; float d = MathF.Abs(rig.Bind[head].Z - z); foreach (var b in trunk) { float q = MathF.Abs(rig.Bind[b].Z - z); if (q < d) { d = q; best = b; } } return best; }

        public Vector3 PartPosition(MonsterPart part) { int p = Math.Clamp((int)part, 0, 9); return rig.Carry(partBone[p], partAt[p]); }

        public void Update(MonsterState m, WorldState world, double now, float dt)
        {
            dt = float.IsNaN(dt) ? 0 : Math.Clamp(dt, 0, 0.1f); var at = m.Position; var rot = Quaternion.Normalize(m.Rotation); if (float.IsNaN(at.X + at.Y + at.Z + rot.X + rot.W)) return; float size = Math.Clamp(m.Scale, 0.05f, 10);
            var fwd = Rotate(rot, Vector3.UnitZ); if (trailScale != size) { trails[0] = SwimTrail.Of(def, size); trailScale = size; started = false; }
            var trail = trails[0]; bool fresh = !started || Vector3.DistanceSquared(at, lastPosition) > 36 * size * size + 400; if (fresh) { trail.Reset(at, fwd); started = true; lastPosition = at; lastYaw = MathF.Atan2(fwd.X, fwd.Z); lastHealth = m.Health01; jaw01 = 0.05f; lureVelocity = Vector3.Zero; lureTip = Vector3.Zero; gutsOut = false; }
            float t = (float)Math.Clamp(now - m.ActionStart, 0, 1e6); var act = m.Action; bool dying = act == MonsterAction.Dying, corpse = act == MonsterAction.Carcass, alive = !dying && !corpse;
            MonsterId = m.Id; rig.Size = size; rootPosition = at; rootRotation = rot; rootScale = size; if (aside != Vector3.Zero && gutsOut) for (int i = 0; i < GutPoints; i++) { guts[i] -= aside; gutsBefore[i] -= aside; }

            // ---- pace: the tail beats as fast as the animal swims, and it leans into its turns
            float vel = m.Velocity.Length(); if (float.IsNaN(vel) || vel > 60) vel = 0; speed = Ease(speed, vel, 6, dt); float yawNow = MathF.Atan2(fwd.X, fwd.Z); if (dt > 1e-4f) turnRate = Ease(turnRate, Math.Clamp(Wrap(yawNow - lastYaw) / dt, -4, 4), 6, dt); lastYaw = yawNow;
            float length = def.Length * size, hz = MathF.Max(kind == MonsterKind.Ripjaw ? 0.7f : kind == MonsterKind.Hookmaw ? 0.33f : 0.09f, speed / (length * (kind == MonsterKind.Leviathan ? 0.30f : 0.62f))); if (act == MonsterAction.Thrash || act == MonsterAction.GrabHold) hz = MathF.Max(hz, kind == MonsterKind.Ripjaw ? 3.2f : 1.4f); if (act == MonsterAction.Stagger) hz *= 1.6f;
            if (!alive) hz = dying ? 1.5f * MathF.Exp(-t * 2f / def.DyingSeconds) * (kind == MonsterKind.Leviathan ? 0.4f : 2) : 0; beat += dt * hz * 2 * MathF.PI; if (beat > 1000 * MathF.PI) beat -= 1000 * MathF.PI;
            float amount = act switch { MonsterAction.Rush => 0.8f, MonsterAction.Bite => 0.55f, MonsterAction.Thrash => 1.15f, MonsterAction.GrabHold => 1.0f, MonsterAction.Coil => 0.35f, MonsterAction.Stagger => 1.3f, MonsterAction.Dying => 1.1f * Smooth(1, 0.4f, t / def.DyingSeconds), MonsterAction.Carcass => 0.05f, _ => 0.75f + 0.25f * Smooth(0, def.CruiseSpeed, speed) }; wave = Ease(wave, amount * (1 - 0.55f * Smooth(0.6f, 2.2f, trail.Bend)), 5, dt); // a body bent like a bow has no room left to beat

            // ---- roll: the server banks the animal in turns and turns it belly up when it dies; the body follows the head like a wrung towel
            var level = Norm(Vector3.Cross(Vector3.UnitY, fwd), Rotate(rot, Vector3.UnitX)); var top = Rotate(rot, Vector3.UnitY); float rollNow = MathF.Atan2(-Vector3.Dot(top, level), Vector3.Dot(top, Vector3.Cross(fwd, level))); if (fresh) { roll = rollNow; rollRate = 0; }
            if (dt > 1e-4f) rollRate = Ease(rollRate, Math.Clamp(Wrap(rollNow - roll) / dt, -8, 8), 8, dt); roll = rollNow; if (!alive) trail.Straighten(at, Norm(new Vector3(fwd.X, 0, fwd.Z), fwd), MathF.Min(1, 0.9f * dt));
            trail.Follow(m, dt); float wring = -rollRate * (kind == MonsterKind.Ripjaw ? 0.16f : kind == MonsterKind.Hookmaw ? 0.30f : 0.75f); var spin = About(Vector3.UnitZ, dying && kind == MonsterKind.Ripjaw ? 0.35f * MathF.Sin(t * 14) * MathF.Exp(-t * 2) : 0);

            // ---- head
            var target = Vector3.Zero; bool hasTarget = false; if (world.Players.TryGetValue(m.TargetPlayer, out var prey) && prey.Life != LifeState.Dead) { target = prey.Pose.Head; hasTarget = true; } else if (m.TargetRaft != 0 && world.Rafts.TryGetValue(m.TargetRaft, out var raft)) { target = raft.Position; hasTarget = true; }
            float shake = 0, nod = 0; switch (act) { case MonsterAction.Thrash: shake = 0.42f * MathF.Sin(t * 2 * MathF.PI * (kind == MonsterKind.Ripjaw ? 3.6f : 1.3f)); nod = 0.10f * MathF.Sin(t * 9); break; case MonsterAction.GrabHold: shake = 0.16f * MathF.Sin(t * 5.5f) + 0.08f * Noise(now * 4, m.Id); nod = 0.10f * MathF.Sin(t * 3.1f) - 0.12f; break; case MonsterAction.Feed: shake = 0.14f * Noise(now * 3.2, m.Id); nod = 0.12f * MathF.Sin(t * 5); break; case MonsterAction.Stagger: shake = 0.4f * MathF.Exp(-t * 3) * MathF.Sin(t * 16); nod = -0.35f * MathF.Exp(-t * 2.5f); break; case MonsterAction.Bite: nod = -0.20f * Smooth(0, 0.5f, t / def.BiteHitTime) * Smooth(1.25f, 1.0f, t / def.BiteHitTime) + 0.10f * Smooth(0.9f, 1, t / def.BiteHitTime) * Smooth(2.2f, 1.2f, t / def.BiteHitTime); break; case MonsterAction.Coil: nod = -0.25f + 0.08f * MathF.Sin(t * 1.3f); break; case MonsterAction.Dying: shake = 0.3f * Noise(now * 5, m.Id) * MathF.Exp(-t * 3 / def.DyingSeconds); nod = -0.25f * MathF.Exp(-t * 2 / def.DyingSeconds); break; default: shake = -0.10f * wave * MathF.Sin(beat + 0.5f); break; }
            var headTurn = Quaternion.Normalize(rot * spin * About(Vector3.UnitY, shake) * About(Vector3.UnitX, nod)); int root = rig.Parent[head]; if (root >= 0) rig.Place(root, at, rot); rig.Place(head, at, headTurn);

            // ---- trunk along the path swum; SwimTrail keeps it from folding, and MonsterBody asks the same trail, so hits and pictures agree
            float back = def.TailLength;
            foreach (int b in trunk)
            {
                float s = -rig.Bind[b].Z, u = s / back; trail.Frame(m, MathF.Max(s, 0) * size, out var p, out var f, out var right, out var up);
                float phase = beat - u * 2 * MathF.PI * (kind == MonsterKind.Leviathan ? 2.2f : 0.85f), swing = wave * (kind == MonsterKind.Leviathan ? 0.030f * MathF.Min(1, u * 4) : 0.085f * u * MathF.Sqrt(u)) * back * size; p += right * (swing * MathF.Sin(phase)); float k = wave * (kind == MonsterKind.Leviathan ? 0.34f * MathF.Min(1, u * 4) : 0.62f * u); var yaw = About(Vector3.UnitY, k * MathF.Cos(phase)); // the slope of the wave
                float late = Math.Clamp(wring * u, -2.2f, 2.2f);
                var turn = Quaternion.Normalize(Axes(right, up, f) * yaw * About(Vector3.UnitZ, late)); var lift = new Vector3(rig.Bind[b].X, rig.Bind[b].Y, 0) * size; rig.Place(b, p + Rotate(turn, lift), turn);
            }
            rig.Bend(tail, Quaternion.Normalize(About(Vector3.UnitY, 0.38f * wave * MathF.Cos(beat - 2 * MathF.PI * 0.85f - 0.9f)))); // the tail fin drags behind its root

            PoseJaws(m, act, t, target, hasTarget, dt, now, world); PoseFins(m, act, t, now, dt); PoseEyes(headTurn, at, target, hasTarget && alive, now, dt, m.Id); if (lure[0] >= 0) PoseLure(headTurn, size, now, m.Id, dt, alive);

            if (m.HasLost(MonsterPart.FinLeft)) rig.Cut(finL[0]); if (m.HasLost(MonsterPart.FinRight)) rig.Cut(finR[0]); if (m.HasLost(MonsterPart.Tail)) rig.Cut(tail); if (m.HasLost(MonsterPart.Lure)) rig.Cut(lure[1]);
            PoseGuts(m, dt, alive); Shade(m, act, t, now, dt, alive); lastPosition = at; lastNow = now; rig.Export(rootPosition, rootRotation);
        }

        /// <summary>After Update, for whoever watches their own body from outside: out of their view with it, see SightLine. Without anybody watching it goes back to where it is.</summary>
        public void StepAside(Vector3 eye, Vector3 body, bool watching, float dt)
        {
            if (!watching && aside == Vector3.Zero || float.IsNaN(dt)) return; dt = Math.Clamp(dt, 0, 0.1f);
            if (!watching) aside = SightLine.Rest(aside, dt);
            else
            {
                int n = 0; float r = def.BodyRadius * rootScale; var before = rig.Carry(head, rig.Bind[head] + new Vector3(0, 0, def.HeadLength * 0.95f)); float thick = r * 0.45f; void Bar(Vector3 to, float now) { if (n < bars.Length) bars[n++] = new SightLine.Bar(before, thick, to, now); before = to; thick = now; }
                Bar(rig.At[head], r); foreach (int b in trunk) Bar(rig.At[b], r * MathF.Max(0.22f, 1 - 0.8f * MathF.Max(0, -rig.Bind[b].Z) / def.TailLength));
                // The fins and what stands up on its back.
                for (int side = 0; side < 2; side++)
                {
                    var fin = side == 0 ? finL : finR; int root = fin[0]; if (root < 0 || rig.Scale[root] <= 0) continue; var way = fin[1] >= 0 ? (rig.Bind[fin[1]] - rig.Bind[root]) * 2.2f : new Vector3(MathF.Sign(rig.Bind[root].X) * 0.30f, -0.16f, -0.26f);
                    before = rig.At[root]; thick = r * 0.30f; Bar(rig.Carry(fin[1] >= 0 ? fin[1] : root, rig.Bind[root] + way), r * 0.15f);
                }
                if (kind == MonsterKind.Ripjaw && dorsal >= 0) { before = rig.At[dorsal]; thick = r * 0.4f; Bar(rig.Carry(dorsal, rig.Bind[dorsal] + new Vector3(0, 0.26f, -0.12f)), r * 0.3f); }
                aside = SightLine.Step(eye, body, new ReadOnlySpan<SightLine.Bar>(bars, 0, n), aside, dt);
            }
            if (aside == Vector3.Zero) return;
            rootPosition += aside; for (int i = 0; i < rig.At.Length; i++) rig.At[i] += aside; if (gutsOut) for (int i = 0; i < GutPoints; i++) { guts[i] += aside; gutsBefore[i] += aside; }
        }

        /// <summary>How far open the mouth is, 0 shut .. 1 as wide as it goes.</summary>
        float Gape(MonsterState m, MonsterAction act, float t, float distance, double now)
        {
            float hit = def.BiteHitTime, reach = def.BiteReach * m.Scale;
            switch (act)
            {
                case MonsterAction.Investigate: return 0.08f;
                case MonsterAction.Circle: float c = t % 2.7f; return 0.10f + 0.30f * Smooth(2.0f, 2.3f, c) * Smooth(2.42f, 2.36f, c); // a snap at nothing, now and then
                case MonsterAction.Rush: return MathF.Max(0.16f + 0.30f * Smooth(0, 0.7f, t), Lerp(0.95f, 0.46f, awash) * Smooth(reach * 4.0f, reach * 1.6f, distance)); // half out of the water it bares its teeth: further open, the lower half of the threat would be under water
                case MonsterAction.Bite: return t < hit ? Smooth(0, hit * 0.55f, t) * (1 - Smooth(hit * 0.78f, hit, t)) : 0.10f * Smooth(hit * 1.3f, hit * 2, t);
                case MonsterAction.Thrash: return 0.32f + 0.04f * MathF.Abs(MathF.Sin(t * 11)); // teeth in flesh do not quite meet
                case MonsterAction.Feed: return 0.10f + 0.34f * MathF.Pow(MathF.Abs(MathF.Sin(t * MathF.PI * (kind == MonsterKind.Ripjaw ? 2.1f : 0.8f))), 0.7f);
                case MonsterAction.Breach: return 0.95f * Smooth(0.0f, 0.25f, t) * (1 - 0.85f * Smooth(0.75f, 0.95f, t));
                case MonsterAction.GrabHold: return 0.30f - 0.10f * MathF.Pow(MathF.Max(0, MathF.Sin(t * 6.3f)), 3) + 0.65f * Smooth(def.SwallowSeconds - 0.45f, def.SwallowSeconds - 0.15f, t) * Smooth(def.SwallowSeconds + 0.12f, def.SwallowSeconds, t);
                case MonsterAction.RamRaft: float r = t % 1.6f; return 0.20f + 0.70f * Smooth(0.2f, 0.7f, r) * Smooth(1.0f, 0.86f, r);
                case MonsterAction.Coil: return 0.45f + 0.25f * Noise(now * 0.8, m.Id);
                case MonsterAction.Stagger: return 0.15f + 0.65f * MathF.Exp(-t * 2.2f);
                case MonsterAction.Flee: return 0.12f;
                case MonsterAction.Dying: return 0.42f + 0.5f * MathF.Exp(-t * 2.4f / def.DyingSeconds) * (0.7f + 0.3f * MathF.Sin(t * 13));
                case MonsterAction.Carcass: return 0.42f;
                default: return 0.045f + 0.025f * MathF.Sin((float)(now * 1.7 % 1000) + m.Id);
            }
        }

        void PoseJaws(MonsterState m, MonsterAction act, float t, Vector3 target, bool hasTarget, float dt, double now, WorldState world)
        {
            awash = Ease(awash, act == MonsterAction.Rush && kind == MonsterKind.Ripjaw ? Smooth(-0.55f, -0.15f, (m.Position.Y - OceanWaves.Height(m.Position.X, m.Position.Z, now, world.Storm01)) / rig.Size) : 0, 6, dt);
            float open = Gape(m, act, t, hasTarget ? Vector3.Distance(target, m.Position) : 1e3f, now);
            if (m.ActionStart != lastAction) { lastAction = m.ActionStart; jawFrom = jaw01; }
            // a bite runs on the clock, so the jaws meet on the very frame the damage lands; everything else eases
            jaw01 = act == MonsterAction.Bite ? Lerp(jawFrom, open, Smooth(0, def.BiteHitTime * 0.3f, t)) : Ease(jaw01, open, act == MonsterAction.Circle || act == MonsterAction.GrabHold ? 22 : 11, dt);
            switch (kind)
            {
                case MonsterKind.Ripjaw: rig.Bend(jaw, About(Vector3.UnitX, jaw01 * 50 * Deg)); break;
                case MonsterKind.Hookmaw:
                    // the hinge lets go and slides forward as the jaw drops: that is how the mouth gets wider than the animal. At 24 + 40 degrees
                    // the skin is exactly as it was sculpted (Tools/art/creatures/hookmaw.py); a full gape goes on past 90
                    float k = jaw01 * 1.45f; rig.Bend(jawHinge, About(Vector3.UnitX, 24 * k * Deg)); rig.At[jawHinge] += Rotate(rig.Turn[head], new Vector3(0, -0.10f, 0.10f) * (k * rig.Size)); rig.Bend(jaw, About(Vector3.UnitX, 40 * k * Deg)); break;
                default:
                    rig.Bend(jawTop, About(Vector3.UnitX, -jaw01 * 42 * Deg)); rig.Bend(jawBottom, About(Vector3.UnitX, jaw01 * 56 * Deg)); rig.Bend(jawL, About(Vector3.UnitY, -jaw01 * 54 * Deg)); rig.Bend(jawR, About(Vector3.UnitY, jaw01 * 54 * Deg)); rig.Bend(rig.Find("horn_l"), Quaternion.Identity); rig.Bend(rig.Find("horn_r"), Quaternion.Identity); break;
            }
        }

        void PoseFins(MonsterState m, MonsterAction act, float t, double now, float dt)
        {
            bool alive = act < MonsterAction.Dying; float rush = act == MonsterAction.Rush || act == MonsterAction.Flee ? 1 : 0; sail = Ease(sail, alive ? act == MonsterAction.Circle || act == MonsterAction.Bite || act == MonsterAction.Thrash ? 1 : rush > 0 ? 0.1f : 0.55f : 0.2f, 4, dt);
            rig.Bend(dorsal, About(Vector3.UnitX, -(1 - sail) * 26 * Deg)); // folds back when it sprints, stands up to threaten
            float breathe = alive ? 0.5f + 0.5f * MathF.Sin(beat * 0.5f + 1) : 0.6f, gill = (0.05f + 0.22f * breathe * (0.5f + 0.5f * m.Rage01 + 0.4f * rush)) * (alive ? 1 : 1.6f); 
            Gill(gillL, gill); Gill(gillR, -gill);
            float row = act == MonsterAction.GrabHold || act == MonsterAction.RamRaft ? 0.55f : 0.20f, stroke = alive ? MathF.Sin(beat * (kind == MonsterKind.Hookmaw ? 1 : 0.5f)) : 0, steer = Math.Clamp(turnRate * 0.25f, -0.4f, 0.4f), sweep = rush * 0.55f + (alive ? 0 : 0.2f);
            for (int i = 0; i < 2; i++)
            {
                var fin = i == 0 ? finL : finR; if (fin[0] < 0) continue; float s = i == 0 ? -1 : 1; var q = About(Vector3.UnitY, s * sweep) * About(Vector3.UnitZ, s * (row * stroke - 0.10f)) * About(Vector3.UnitX, -s * steer + 0.25f * row * MathF.Cos(beat)); rig.Bend(fin[0], Quaternion.Normalize(q));
                if (fin[1] >= 0) rig.Bend(fin[1], Quaternion.Normalize(About(Vector3.UnitY, s * sweep * 0.6f) * About(Vector3.UnitZ, s * row * 0.9f * (alive ? MathF.Sin(beat - 0.9f) : 0.3f))));
            }
        }

        /// <summary>A flap over the gills. The skin round it goes half with the skull and half with the neck, and so does the flap, or a shaking head turns it inside out.</summary>
        void Gill(int b, float angle)
        {
            if (b < 0) return; var open = About(Vector3.UnitY, angle); if (rig.Parent[b] != head || trunk.Length == 0) { rig.Bend(b, open); return; }
            const float Neck = 0.55f; int n = trunk[0]; rig.Place(b, Vector3.Lerp(rig.Carry(head, rig.Bind[b]), rig.Carry(n, rig.Bind[b]), Neck), Quaternion.Normalize(Quaternion.Slerp(rig.Turn[head], rig.Turn[n], Neck) * open));
        }

        void PoseEyes(Quaternion headTurn, Vector3 at, Vector3 target, bool look, double now, float dt, int id)
        {
            float yaw = 0.25f * Noise(now * 0.5, id + 5), pitch = 0.12f * Noise(now * 0.4, id + 6); if (look) { var d = Rotate(Quaternion.Conjugate(headTurn), Norm(target - at, Vector3.UnitZ)); yaw = Math.Clamp(MathF.Atan2(d.X, MathF.Max(d.Z, 0.2f)), -0.55f, 0.55f); pitch = Math.Clamp(-MathF.Asin(Math.Clamp(d.Y, -1, 1)), -0.45f, 0.45f); }
            eyeYaw = Ease(eyeYaw, yaw, 14, dt); eyePitch = Ease(eyePitch, pitch, 14, dt); var q = Quaternion.Normalize(About(Vector3.UnitY, eyeYaw) * About(Vector3.UnitX, eyePitch)); rig.Bend(eyeL, q); rig.Bend(eyeR, q);
        }

        /// <summary>The fishing rod: its tip is on a spring, and each joint bends a bit further towards where the tip went.</summary>
        void PoseLure(Quaternion headTurn, float size, double now, int id, float dt, bool alive)
        {
            var root = rig.Bind[lure[0]]; var rest = rig.At[head] + Rotate(headTurn, (rig.Bind[lure[3]] - rig.Bind[head]) * size); if (lureTip == Vector3.Zero || Vector3.DistanceSquared(lureTip, rest) > 9 * size * size) { lureTip = rest; lureVelocity = Vector3.Zero; }
            var idle = Rotate(headTurn, new Vector3(0.16f * MathF.Sin((float)(now * 1.3 % 1000) + id), 0.08f * MathF.Sin((float)(now * 2.1 % 1000)), 0)) * size; Spring(ref lureTip, ref lureVelocity, rest + (alive ? idle : new Vector3(0, -0.6f * size, 0)), 7, 0.16f, dt); if (!(lureVelocity.LengthSquared() < 1e6f)) { lureTip = rest; lureVelocity = Vector3.Zero; }
            rig.Bend(lure[0], Quaternion.Identity); var inv = Quaternion.Conjugate(headTurn); Vector3 a = Vector3.Normalize(rig.Bind[lure[3]] - root), b = Norm(Rotate(inv, lureTip - rig.At[lure[0]]), a); var axis = Vector3.Cross(a, b); float s = axis.Length(), angle = MathF.Min(MathF.Atan2(s, Vector3.Dot(a, b)), 1.1f); var n = s > 1e-4f ? axis / s : Vector3.UnitX;
            rig.Bend(lure[0], About(n, angle * 0.45f)); rig.Bend(lure[1], About(n, angle * 0.40f)); rig.Bend(lure[2], About(n, angle * 0.50f)); rig.Bend(lure[3], About(n, angle * 0.55f));
        }

        void PoseGuts(MonsterState m, float dt, bool alive)
        {
            bool want = kind == MonsterKind.Hookmaw && m.Health01 < GutsBelow && m.ButcherStage < 2; float step = 0.21f * rootScale; int belly = TrunkAt(-2.2f); var from = rig.Carry(belly, new Vector3(0.10f, -0.80f, -2.2f)); var back = Rotate(rig.Turn[belly], -Vector3.UnitZ);
            if (want && !gutsOut) for (int i = 0; i < GutPoints; i++) guts[i] = gutsBefore[i] = from + back * (step * 0.3f * i); gutsOut = want; if (!want) return;
            for (float left = dt; left > 1e-5f;)
            {
                float h = MathF.Min(left, 1f / 60f); left -= h; float keep = MathF.Exp(-2.6f * h);
                for (int i = 1; i < GutPoints; i++) { var v = (guts[i] - gutsBefore[i]) * keep; float l = v.Length(); if (!(l < 0.5f)) v = l > 0 && l < 1e6f ? v * (0.5f / l) : Vector3.Zero; gutsBefore[i] = guts[i]; float sway = 0.35f * MathF.Sin(beat * 0.7f - i * 0.6f); guts[i] += v + (new Vector3(0, guts[i].Y < 0 ? -0.35f : -6f, 0) + Rotate(rig.Turn[belly], Vector3.UnitX) * sway) * (h * h); }
                for (int k = 0; k < 4; k++) { guts[0] = from; for (int i = 1; i < GutPoints; i++) { var d = guts[i] - guts[i - 1]; float l = d.Length(); if (l < 1e-5f) { d = back; l = 1; } float e = (l - step) / l; if (e <= 0) continue; if (i == 1) guts[i] -= d * e; else { guts[i - 1] += d * (e * 0.5f); guts[i] -= d * (e * 0.5f); } } }
            }
            guts[0] = from;
        }

        void Shade(MonsterState m, MonsterAction act, float t, double now, float dt, bool alive)
        {
            if (m.Health01 < lastHealth - 0.002f) flush = 1; lastHealth = m.Health01; flush = MathF.Max(0, flush - dt * 5); bool strike = act == MonsterAction.Rush || act == MonsterAction.Bite || act == MonsterAction.Coil || act == MonsterAction.RamRaft;
            float g;
            if (kind == MonsterKind.Leviathan) g = !alive ? 0 : strike ? 0.88f + 0.12f * MathF.Sin((float)(now * 9 % 1000)) : 0.07f + 0.04f * MathF.Sin((float)(now * 1.1 % 1000)); // coals; lit means it can be hurt there
            else g = !alive ? 0 : act == MonsterAction.Rush ? 0 : act == MonsterAction.Bite || act == MonsterAction.GrabHold ? 1 : 0.62f + 0.38f * MathF.Sin((float)(now * 1.6 % 1000) + m.Id) * (0.7f + 0.3f * Noise(now * 6, m.Id)); // the little light goes out: now it is coming
            glow = Ease(glow, g, alive ? 9 : 1.2f, dt); eyeGlow = Ease(eyeGlow, alive ? 0.75f + 0.25f * m.Rage01 : 0, alive ? 4 : 1.4f, dt); blood = Ease(blood, Clamp01((1 - m.Health01) * 0.8f), 1.5f, dt); wet = Ease(wet, m.Position.Y > 0.6f * rootScale && !alive ? 0.75f : 1, 0.5f, dt);
            look = new CreatureLook { EyeGlow = eyeGlow * (kind == MonsterKind.Hookmaw && !m.HasLost(MonsterPart.Lure) ? 1 + 1.6f * glow * Clamp01(-0.5f * m.Position.Y) : 1), // its own lamp shines in its eyes
                GlandGlow = m.HasLost(MonsterPart.Lure) ? 0 : glow, Wetness = wet, BloodCoat = blood, Flush = flush, Strip = act == MonsterAction.Carcass ? MathF.Max(0.02f, Clamp01(m.ButcherStage / 4f)) : 0 };
        }
    }
}
