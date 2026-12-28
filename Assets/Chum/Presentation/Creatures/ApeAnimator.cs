using System;
using System.Numerics;
using Chum.Core;
using static Chum.Presentation.CreatureMath;

namespace Chum.Presentation
{
    /// <summary>
    /// Poses the ape from three tracked points. Head and hands are exact every frame; the fingers do what the hand is
    /// doing (open, reaching, flat on the ground, pointing, closed on the thing they hold); everything between and below them is
    /// invented here: shoulders that reach, elbows, a torso that hangs and swings, bandy legs that dangle, plant their feet,
    /// kick in the water or flail between somebody's teeth, a jaw that follows the voice, eyes that blink and look for trouble.
    /// </summary>
    public sealed class ApeAnimator : IApeAnimator
    {
        /// <summary>Shoulder to palm before the arm has to stretch.</summary>
        public const float Reach = 0.87f;
        /// <summary>Shoulder to the end of the stump when an arm has been bitten off (at the elbow).</summary>
        public const float StumpReach = 0.40f;

        sealed class Arm
        {
            public bool Left; public float Side;
            public int Clavicle, Upper, Fore, Hand, Thumb1, Thumb2;
            public readonly int[] FingerA = new int[3], FingerB = new int[3];
            public Quaternion UpperBind, ForeBind, HandBind;                    // inverse of the frames the bones are modelled in
            public Vector3 UpperAxis, ForeAxis, Along, Across, Back, CurlAxis, FanAxis; // of the hand, in bind space: to the fingertips, to the thumb, out of its back
            public Vector3 ThumbBindNear, ThumbBindFar;
            public readonly Vector3[] Knuckle = new Vector3[3];                 // along, across, back; from the centre of the palm
            public readonly float[] Length = new float[3], Sag = new float[3];  // first bone of each finger, and how much it droops as modelled
            public float UpperLength, ForeLength;
            // what is remembered from frame to frame
            public bool Placed; public Vector3 Pole, ThumbNear = new Vector3(0.62f, 0.74f, -0.26f), ThumbFar = new Vector3(0.78f, 0.55f, -0.30f); public float Roll, Spread;
            public readonly float[] CurlA = new float[3], CurlB = new float[3];
            // how the hand closes on the thing it holds, worked out once when it takes it
            public ItemId Held; public readonly float[] WrapA = new float[3], WrapB = new float[3]; public Vector3 WrapNear, WrapFar;
        }

        sealed class Leg
        {
            public float Side; public int Thigh, Shin, Foot; public Quaternion ThighBind, ShinBind; public float ThighLength, ShinLength;
            public Vector3 Plant, StepFrom; public int PlantRaft; public float Step = 1, Weight; public Vector3 Swing, SwingVelocity;
        }

        /// <summary>How far outside the bones the skin of the elbow folds. With the model's elbow this makes the outside of any bend a round one.</summary>
        const float ElbowPivot = 0.018f;
        /// <summary>Highest and lowest an upper arm points of its own accord: 31 and 46 degrees below the shoulders.</summary>
        const float ElbowHigh = -0.52f, ElbowLow = -0.72f;
        static readonly Vector3 elbowTo = Vector3.Normalize(new Vector3(0.35f, -0.10f, -0.93f)), elbowFrom = Vector3.Normalize(new Vector3(-0.75f, 0.50f, -0.43f)); // away from the body, up, forward
        const float FingerRadius = 0.0125f, TipSag = 9 * Deg;
        static readonly float[] tipLength = { 0.044f, 0.050f, 0.046f };
        const float AnkleHeight = 0.036f, JawShut = -2.2f * Deg, JawWide = 27 * Deg;

        readonly Rig rig;
        readonly int pelvis, spine, chest, neck, head, jaw, eyeL, eyeR, lidL, lidR;
        readonly Vector3 eyeMid;
        readonly Arm[] arms; readonly Leg[] legs;

        bool started; Vector3 lastHead, lastVelocity; double lastNow, jerkAt; float lastHealth = 100, jerkHard; int bitten, jerkNo;
        float yaw, kick, jawOpen, wet, blood, flush, fear, swim, breath; bool gone;
        Vector3 hang = -Vector3.UnitY, hangVelocity;
        double nextBlink, nextGlance; float glanceYaw, glancePitch, gazeYaw, gazePitch;
        Vector3 rootPosition; Quaternion rootRotation = Quaternion.Identity; float rootScale = 1; CreatureLook look;

        public SkeletonDef Skeleton => rig.Def;
        public Vector3 RootPosition => rootPosition;
        public Quaternion RootRotation => rootRotation;
        public float RootScale => rootScale;
        public BonePose[] Pose => rig.Pose;
        public CreatureLook Look => look;

        internal static readonly string[] Bones = BoneNames();
        static string[] BoneNames()
        {
            var n = new System.Collections.Generic.List<string> { "root", "pelvis", "spine", "chest", "neck", "head", "jaw" };
            foreach (var b in new[] { "eye", "lid", "clavicle", "upperarm", "forearm", "hand", "thumb1", "thumb2", "finger1a", "finger1b", "finger2a", "finger2b", "finger3a", "finger3b", "thigh", "shin", "foot" }) { n.Add(b + "_l"); n.Add(b + "_r"); }
            return n.ToArray();
        }

        public ApeAnimator(SkeletonDef skeleton)
        {
            rig = new Rig(skeleton);
            pelvis = rig.Find("pelvis"); spine = rig.Find("spine"); chest = rig.Find("chest"); neck = rig.Find("neck"); head = rig.Find("head"); jaw = rig.Find("jaw");
            eyeL = rig.Find("eye_l"); eyeR = rig.Find("eye_r"); lidL = rig.Find("lid_l"); lidR = rig.Find("lid_r"); eyeMid = (rig.Bind[eyeL] + rig.Bind[eyeR]) * 0.5f;
            arms = new[] { MakeArm("_l"), MakeArm("_r") }; legs = new[] { MakeLeg("_l"), MakeLeg("_r") };
        }

        Arm MakeArm(string s)
        {
            var a = new Arm { Left = s == "_l", Clavicle = rig.Find("clavicle" + s), Upper = rig.Find("upperarm" + s), Fore = rig.Find("forearm" + s), Hand = rig.Find("hand" + s), Thumb1 = rig.Find("thumb1" + s), Thumb2 = rig.Find("thumb2" + s) };
            for (int i = 0; i < 3; i++) { a.FingerA[i] = rig.Find("finger" + (i + 1) + "a" + s); a.FingerB[i] = rig.Find("finger" + (i + 1) + "b" + s); }
            var B = rig.Bind; a.Side = a.Left ? -1 : 1; Vector3 u = B[a.Fore] - B[a.Upper], f = B[a.Hand] - B[a.Fore]; a.UpperLength = u.Length(); a.ForeLength = f.Length();
            // Modelled with the points of the elbows facing backwards and the palms down.
            var point = -Vector3.UnitZ; a.UpperBind = Quaternion.Conjugate(CreatureMath.Look(u, Perp(point, Vector3.Normalize(u), point))); a.ForeBind = Quaternion.Conjugate(CreatureMath.Look(f, Perp(point, Vector3.Normalize(f), point))); a.ForeAxis = Vector3.Normalize(f);
            var fingers = Vector3.Normalize(B[a.FingerA[1]] - B[a.Hand]); // the middle finger leaves the wrist straight; a height of 4 mm is taken out below
            var back = Perp(Vector3.UnitY, fingers, Vector3.UnitZ); fingers = Vector3.Normalize(fingers - back * (0.004f / 0.105f)); back = Perp(Vector3.UnitY, fingers, Vector3.UnitZ);
            a.HandBind = Quaternion.Conjugate(CreatureMath.Look(fingers, back)); a.CurlAxis = Vector3.Normalize(Vector3.Cross(fingers, -back)); a.UpperAxis = Vector3.Normalize(u);
            a.Along = fingers; a.Back = back; a.Across = Vector3.Dot(B[a.Thumb1] - B[a.Hand], a.CurlAxis) > 0 ? a.CurlAxis : -a.CurlAxis; a.FanAxis = Vector3.Normalize(Vector3.Cross(a.Along, a.Across));
            for (int i = 0; i < 3; i++) { var k = B[a.FingerA[i]] - B[a.Hand] - fingers * ApeHands.PalmFromWrist; a.Knuckle[i] = new Vector3(Vector3.Dot(k, fingers), Vector3.Dot(k, a.Across), Vector3.Dot(k, back)); var d = B[a.FingerB[i]] - B[a.FingerA[i]]; float x = Vector3.Dot(d, fingers), y = Vector3.Dot(d, back); a.Length[i] = MathF.Sqrt(x * x + y * y); a.Sag[i] = MathF.Atan2(-y, x); }
            var t = Vector3.Normalize(B[a.Thumb2] - B[a.Thumb1]); a.ThumbBindNear = t; a.ThumbBindFar = Rotate(About(Vector3.Normalize(Vector3.Cross(t, -back)), 6 * Deg), t); a.Pole = point; return a;
        }

        Leg MakeLeg(string s)
        {
            var l = new Leg { Side = s == "_l" ? -1 : 1, Thigh = rig.Find("thigh" + s), Shin = rig.Find("shin" + s), Foot = rig.Find("foot" + s) }; var B = rig.Bind; Vector3 a = B[l.Shin] - B[l.Thigh], b = B[l.Foot] - B[l.Shin];
            l.ThighLength = a.Length(); l.ShinLength = b.Length(); l.ThighBind = Quaternion.Conjugate(CreatureMath.Look(a, Vector3.UnitZ)); l.ShinBind = Quaternion.Conjugate(CreatureMath.Look(b, Vector3.UnitZ)); return l;
        }

        public void Update(PlayerState p, WorldState world, double now, float dt, bool firstPerson)
        {
            dt = float.IsNaN(dt) ? 0 : Math.Clamp(dt, 0, 0.1f); var pose = p.Pose; var headRot = Safe(pose.HeadRot); var eyes = pose.Head; if (float.IsNaN(eyes.X + eyes.Y + eyes.Z)) return;
            bool lost(LimbFlags f) => (p.LostLimbs & f) != 0; bool dying = p.Life == LifeState.Dying, dead = p.Life == LifeState.Dead; float dyingFor = dying ? (float)Math.Max(0, now - p.LifeChangedAt) : 0;
            const LimbFlags everything = LimbFlags.LegLeft | LimbFlags.LegRight | LimbFlags.ArmLeft | LimbFlags.ArmRight | LimbFlags.Head | LimbFlags.Torn;
            rootScale = dead || (p.LostLimbs & (LimbFlags.Burst | LimbFlags.Halved)) != 0 || (p.LostLimbs & everything) == everything ? 0 : 1; // nothing left to draw: the gore has all of it

            // ---- which way the body faces: with the head, pulled round a little by the hands
            var hz = Rotate(headRot, Vector3.UnitZ); var hy = Rotate(headRot, Vector3.UnitY); var flat = hz - hy * hz.Y; flat.Y = 0; if (flat.LengthSquared() < 1e-6f) flat = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
            float headYaw = MathF.Atan2(flat.X, flat.Z); var reachMid = (pose.HandL + pose.HandR) * 0.5f - eyes; reachMid.Y = 0; float pull = reachMid.Length() > 0.12f && !dying ? Math.Clamp(Wrap(MathF.Atan2(reachMid.X, reachMid.Z) - headYaw), -1.2f, 1.2f) * 0.35f * Smooth(0.12f, 0.4f, reachMid.Length()) : 0;
            bool fresh = !started || Vector3.DistanceSquared(eyes, lastHead) > 9; if (fresh) { started = true; yaw = headYaw; hang = -Vector3.UnitY; hangVelocity = Vector3.Zero; lastVelocity = pose.Velocity; lastHealth = p.Health; foreach (var a in arms) a.Placed = false; foreach (var l in legs) { l.Weight = 0; l.Step = 1; l.Swing = Vector3.Zero; l.SwingVelocity = Vector3.Zero; l.Plant = eyes; } }
            float turn = Wrap(headYaw + pull - yaw); yaw = Wrap(yaw + turn * (1 - MathF.Exp(-9 * dt))); float over = Wrap(headYaw - yaw); if (MathF.Abs(over) > 1.1f) yaw = Wrap(headYaw - MathF.Sign(over) * 1.1f);
            var fwd = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)); var side = Vector3.Cross(Vector3.UnitY, fwd); int seed = p.Id * 31 + 7;

            // ---- moods
            lastVelocity = Ease(lastVelocity, pose.Velocity, 12, dt); var v = lastVelocity; if (!(v.LengthSquared() < 900)) v = lastVelocity = Vector3.Zero; float speed = v.Length();
            bool water = (pose.Flags & (PoseFlags.Swimming | PoseFlags.HeadUnderwater)) != 0; swim = Ease(swim, water ? 1 : 0, 6, dt);
            var hunter = Nearest(world, eyes, out float hunterDistance); fear = Ease(fear, p.Hunt >= HuntPhase.Closing && p.Hunt <= HuntPhase.Swarm || p.GrabbedBy != 0 || dying ? 1 : p.Hunt == HuntPhase.Noticed ? 0.4f : 0, 3, dt);
            MonsterState holder = null; if (p.GrabbedBy != 0) world.Monsters.TryGetValue(p.GrabbedBy, out holder);

            // ---- head: exact, except that a dying one lolls
            float limp = Smooth(0, 0.5f, dyingFor); var jerk = Vector3.Zero;
            if (dying)
            {
                headRot = Quaternion.Slerp(headRot, Quaternion.Normalize(About(Vector3.UnitY, yaw + 0.5f * Noise(now * 1.3, seed)) * About(Vector3.UnitX, 0.5f + 0.5f * Noise(now * 1.7, seed + 1)) * About(Vector3.UnitZ, 0.7f * Noise(now * 1.1, seed + 2))), limp);
                // Every bite shakes it, hardest when something comes off; in between it is only worried a little.
                int marks = p.Wounds.Count + 3 * CountBits((int)(p.LostLimbs & everything)); if (marks != bitten) { if (marks > bitten && dyingFor > 0.05f) { jerkHard = marks > bitten + 1 ? 1.5f : 1; jerkAt = now; jerkNo++; } bitten = marks; }
                if (now - jerkAt > 0.5 + 0.4 * Hash(jerkNo * 7 + seed) || now < jerkAt) { jerkAt = now; jerkHard = 0.45f; jerkNo++; }
                float since = (float)(now - jerkAt); var from = hunter != null ? Norm(hunter.Position - eyes, side) : side; float a = (Hash(jerkNo * 13 + seed) - 0.5f) * 5;
                jerk = Rotate(About(Vector3.UnitY, a), from) * (0.11f * jerkHard * MathF.Exp(-6 * since) * MathF.Sin(MathF.Min(since * 18, MathF.PI))) * Smooth(5.2f, 3.5f, dyingFor); eyes += jerk;
            }
            rig.At[head] = eyes - Rotate(headRot, eyeMid - rig.Bind[head]); rig.Turn[head] = headRot; rig.Scale[head] = 1;

            // ---- torso: hangs from the neck, trails behind the motion, swings on
            var target = -Vector3.UnitY - new Vector3(v.X, 0, v.Z) * 0.055f; if (target.Length() > 1.25f) target = Norm(target, -Vector3.UnitY) * 1.25f;
            if (swim > 0.01f) target = Vector3.Lerp(target, Norm(-Vector3.UnitY * 0.55f - v * 0.75f - fwd * 0.25f, -Vector3.UnitY), swim);
            if (dying) target = Vector3.Lerp(target, Norm(new Vector3(Noise(now * 0.6, seed + 3), -0.8f, Noise(now * 0.6, seed + 4)) - jerk * 6, -Vector3.UnitY), limp);
            if (holder != null) { var mouth = holder.Position + Rotate(holder.Rotation, new Vector3(0, -0.15f, 1.35f) * holder.Scale); target = Norm(mouth - eyes, target); hangVelocity += new Vector3(Noise(now * 7, seed + 5), Noise(now * 6, seed + 6), Noise(now * 7, seed + 7)) * (22 * dt); }
            Spring(ref hang, ref hangVelocity, target, firstPerson ? 13 : 9, firstPerson ? 0.8f : 0.45f, dt); if (float.IsNaN(hang.X) || hang.LengthSquared() > 25) { hang = -Vector3.UnitY; hangVelocity = Vector3.Zero; }
            var up = Norm(-hang, Vector3.UnitY); if (firstPerson) up = Norm(up + Vector3.UnitY, Vector3.UnitY);
            var hips = Stand(up, fwd); var trunk = Quaternion.Slerp(Stand(Norm(up + Vector3.UnitY * 0.8f * (1 - swim), up), fwd), hips, 0.35f); var neckTurn = Quaternion.Slerp(trunk, headRot, 0.4f);
            breath += dt * MathF.PI * 2 * (0.28f + 0.55f * fear + 0.25f * Smooth(1, 5, speed)); if (breath > 1000) breath -= 1000; float puff = 1 + (dying && dyingFor > 2.5f ? 0 : 0.014f + 0.012f * fear) * MathF.Sin(breath);
            rig.At[neck] = rig.At[head] - Rotate(neckTurn, rig.Bind[head] - rig.Bind[neck]); rig.Turn[neck] = neckTurn; rig.Scale[neck] = 1;
            if (firstPerson) rig.At[neck] -= fwd * 0.070f + up * 0.045f; // or the wearer looks at the inside of their own collar
            Above(chest, neck, trunk, puff); Above(spine, chest, Quaternion.Slerp(trunk, hips, 0.55f), 1); Above(pelvis, spine, hips, 1); if (rig.Parent[pelvis] >= 0) Above(rig.Parent[pelvis], pelvis, hips, 1);

            // ---- arms
            for (int i = 0; i < 2; i++)
            {
                var a = arms[i]; bool gone = lost(a.Left ? LimbFlags.ArmLeft : LimbFlags.ArmRight); var palm = a.Left ? pose.HandL : pose.HandR; var rot = Safe(a.Left ? pose.HandLRot : pose.HandRRot); if (float.IsNaN(palm.X + palm.Y + palm.Z)) palm = eyes + side * (a.Side * 0.4f) - Vector3.UnitY * 0.4f;
                var outward = side * a.Side; float grip = (a.Left ? pose.GripL : pose.GripR) / 255f, trigger = (a.Left ? pose.TriggerL : pose.TriggerR) / 255f; var held = (a.Left ? p.HeldL : p.HeldR).IsEmpty ? ItemId.None : (a.Left ? p.HeldL : p.HeldR).Id; bool touch = (pose.Flags & (a.Left ? PoseFlags.TouchLeft : PoseFlags.TouchRight)) != 0;
                if (dying) { var float_ = rig.At[neck] + outward * (0.40f + 0.08f * Noise(now * 1.1, seed + 11 + i)) + new Vector3(0, -0.01f + 0.20f * Noise(now * 0.9, seed + 13 + i), 0) + fwd * (0.17f + 0.17f * Noise(now * 1.2, seed + 15 + i)) - jerk * 1.5f; palm = Vector3.Lerp(palm, float_, limp); rot = Quaternion.Slerp(rot, Quaternion.Normalize(About(Vector3.UnitY, yaw + a.Side * 1.2f) * About(Vector3.UnitX, 0.8f + 0.6f * Noise(now * 1.5, seed + 17 + i))), limp); grip = Lerp(grip, 0.35f + 0.3f * Noise(now * 3, seed + 19 + i), limp); trigger = grip; }
                float far = PoseArm(a, world, palm, rot, trunk, outward, fwd, dt, gone); PoseFingers(a, held, grip, trigger, touch, far, palm, rot, world, now, seed + i, dt); if (gone) rig.Cut(a.Fore);
            }

            // ---- legs
            kick += dt * (swim > 0.3f ? 5.5f + 2.2f * MathF.Min(speed, 4) + 6 * fear : 3 + 9 * fear); if (kick > 1000 * MathF.PI) kick -= 1000 * MathF.PI;
            for (int i = 0; i < 2; i++) { PoseLeg(legs[i], legs[1 - i], world, hips, up, fwd, side, v, speed, i, dt, dying ? 0.5f : 0, holder != null || dying); if (lost(legs[i].Side < 0 ? LimbFlags.LegLeft : LimbFlags.LegRight)) rig.Cut(legs[i].Shin); }

            PoseFace(p, headRot, now, dt, seed, dying, dyingFor, hunter, hunterDistance, eyes); if (lost(LimbFlags.Head)) rig.Cut(head);

            // ---- what the skin looks like
            if (gone && !dying && !dead) { blood = 0; wet = 1; } gone = dying || dead; // the sea has washed whoever comes ashore again
            wet = water ? 1 : MathF.Max(world.Storm01 > 0.55f ? 0.7f : 0, wet - dt / 45); float hurt = Clamp01((1 - p.Health / 100) * 0.75f + (p.Bleeding > 0 ? 0.25f : 0) + (dying ? 0.6f : 0)) * (water ? 0.4f : 1); blood = hurt > blood ? Ease(blood, hurt, 6, dt) : Ease(blood, hurt, water ? 0.35f : 0.01f, dt);
            if (p.Health < lastHealth - 0.75f) flush = 1; lastHealth = p.Health; flush = MathF.Max(0, flush - dt * 5); look = new CreatureLook { Wetness = wet, BloodCoat = blood, Flush = flush };
            lastHead = pose.Head; lastNow = now; rootRotation = About(Vector3.UnitY, yaw); rootPosition = eyes - Vector3.UnitY * eyeMid.Y; rig.Export(rootPosition, rootRotation);
        }

        static int CountBits(int v) { int n = 0; for (; v != 0; v &= v - 1) n++; return n; }

        /// <summary>Places a parent so that its child, already placed, sits where the bind pose says.</summary>
        void Above(int parent, int child, Quaternion turn, float scale) { rig.At[parent] = rig.At[child] - Rotate(turn, rig.Bind[child] - rig.Bind[parent]); rig.Turn[parent] = turn; rig.Scale[parent] = scale; }

        /// <summary>Returns the distance from shoulder to wrist.</summary>
        float PoseArm(Arm a, WorldState world, Vector3 palm, Quaternion rot, Quaternion trunk, Vector3 outward, Vector3 fwd, float dt, bool gone)
        {
            var handTurn = Quaternion.Normalize(rot * a.HandBind); var wrist = ApeHands.Wrist(palm, rot);
            // the collarbone goes with a reaching hand, and up with a raised one
            rig.Bend(a.Clavicle, Quaternion.Identity); var shoulder = rig.At[a.Clavicle] + Rotate(trunk, rig.Bind[a.Upper] - rig.Bind[a.Clavicle]); var to = wrist - shoulder; float far = to.Length(); var dir = Norm(to, outward);
            var shift = dir * (0.075f * Smooth(0.45f, 0.80f, far)) + Vector3.UnitY * (0.035f * Smooth(0.0f, 0.5f, dir.Y)); var c = rig.At[a.Clavicle]; var bone = rig.Bind[a.Upper] - rig.Bind[a.Clavicle]; var rest = Rotate(trunk, Vector3.Normalize(bone)); var aim = Norm(shoulder + shift - c, rest);
            var axis = Vector3.Cross(rest, aim); float s = axis.Length(); var clav = s > 1e-4f ? Quaternion.Normalize(About(axis / s, MathF.Asin(MathF.Min(s, 1))) * trunk) : trunk; rig.Hang(a.Clavicle, clav);
            shoulder = c + aim * ((shoulder + shift - c).Length()); // the joint slides out a little as well as turning
            to = wrist - shoulder; float upper = a.UpperLength, fore = a.ForeLength, l = to.Length(); dir = Norm(to, outward); Fold(l, upper, fore, out float first, out float second, out float stretch);
            var side = Swivel(a, world, shoulder, dir, l, first, trunk, upper, dt);
            if (gone) { var d = Norm(palm - shoulder, outward); rig.Place(a.Upper, shoulder, Quaternion.Normalize(CreatureMath.Look(d, Perp(side, d, outward)) * a.UpperBind)); rig.Hang(a.Fore, rig.Turn[a.Upper]); rig.Hang(a.Hand, rig.Turn[a.Upper]); return far; }
            // The skin should fold about a point near the outside of the elbow, as over a real one, or the bend goes flat like a hose. The
            // forearm stays where two bones of fixed length put it; the upper arm leans in by a few degrees instead, which nobody can see.
            float lean = first - MathF.Asin(MathF.Min(0.2f, ElbowPivot * (1 - MathF.Cos(first + second)) / upper)); var elbow = shoulder + (dir * MathF.Cos(first) + side * MathF.Sin(first)) * (upper * stretch);
            Vector3 u = dir * MathF.Cos(lean) + side * MathF.Sin(lean), overU = side * MathF.Cos(lean) - dir * MathF.Sin(lean), f = dir * MathF.Cos(second) - side * MathF.Sin(second), overF = side * MathF.Cos(second) + dir * MathF.Sin(second);
            var upperTurn = Quaternion.Normalize(CreatureMath.Look(u, overU) * a.UpperBind); var foreTurn = Quaternion.Normalize(CreatureMath.Look(f, overF) * a.ForeBind);
            // the roll of the hand is shared out along the whole arm, so no joint is wrung like a towel
            float roll = a.Roll + Wrap(Twist(Quaternion.Conjugate(foreTurn) * handTurn, a.ForeAxis) - a.Roll); if (!(MathF.Abs(roll) < 4)) roll = Wrap(roll); a.Roll = roll; roll = Math.Clamp(roll, -2.8f, 2.8f);
            rig.Place(a.Upper, shoulder, Quaternion.Normalize(upperTurn * About(a.UpperAxis, roll * 0.12f))); rig.Place(a.Fore, elbow, Quaternion.Normalize(foreTurn * About(a.ForeAxis, roll * 0.52f))); rig.Place(a.Hand, wrist, handTurn); return far;
        }

        /// <summary>
        /// The side the elbow points to. It hangs 30 to 45 degrees below the line of the shoulders, outwards and a little back, so that from
        /// anywhere one sees upper arm, forearm and hand one after the other. No rule for this can be smooth for every direction a hand can
        /// take, so the two places where it is not lie where no hand gets: behind the shoulder and behind the head. The elbow points away
        /// from the one and towards the other, along the circles that join them.
        /// </summary>
        Vector3 Swivel(Arm a, WorldState world, Vector3 shoulder, Vector3 dir, float l, float first, Quaternion trunk, float upper, float dt)
        {
            var d = Rotate(Quaternion.Conjugate(trunk), dir); d.X *= a.Side; var to = Vector3.Normalize(elbowTo - Vector3.UnitX * (0.35f * Smooth(0.44f, 0.26f, l))); // a hand at the ribs has its elbow behind it, as in rowing
            var w = to / MathF.Max(1 - Vector3.Dot(d, to), 1e-3f) - elbowFrom / MathF.Max(1 - Vector3.Dot(d, elbowFrom), 1e-3f);
            var b = Perp(w, d, Vector3.UnitX); b = Level(b, d, Vector3.UnitY, first, ElbowHigh, false, 1.5f); b = Level(b, d, Vector3.UnitY, first, ElbowLow, true, 1.8f); b.X *= a.Side; b = Rotate(trunk, b);
            float floor = Ground(world, shoulder + dir * (upper * 0.5f) + b * 0.25f + Vector3.UnitY * 0.1f, out _) + 0.14f, need = (floor - shoulder.Y) / upper, under = need - dir.Y * MathF.Cos(first) - b.Y * MathF.Sin(first); // and never drags over the ground
            if (under > 0) b = Level(Perp(b + Rotate(trunk, Vector3.UnitX * a.Side) * (0.8f * Clamp01(under * 5)), dir, b), dir, Vector3.UnitY, first, need, true, 4);
            // It follows at the speed of an arm, whatever the hand does: from where it was, carried along with the hand, by the shorter way round.
            var was = Rotate(trunk, a.Pole); was -= dir * Vector3.Dot(was, dir);
            if (a.Placed && was.LengthSquared() > 1e-3f) { was = Vector3.Normalize(was); float off = MathF.Atan2(Vector3.Dot(Vector3.Cross(was, b), dir), Vector3.Dot(was, b)), step = Math.Clamp(off * (1 - MathF.Exp(-20 * dt)), -11 * dt, 11 * dt); b = Perp(Rotate(About(dir, step), was), dir, b); }
            a.Placed = true; a.Pole = Rotate(Quaternion.Conjugate(trunk), b); return b;
        }

        void PoseFingers(Arm a, ItemId held, float grip, float trigger, bool touch, float far, Vector3 palm, Quaternion rot, WorldState world, double now, int seed, float dt)
        {
            bool holds = held != ItemId.None; if (held != a.Held) { a.Held = held; if (holds) CloseOn(a, ApeHands.HoldOf(held)); }
            // Open and a little spread unless it has something to do. It spreads wide to slap or to reach for somebody.
            float open = holds ? 0 : 1 - Smooth(0.05f, 0.5f, grip); a.Spread = Ease(a.Spread, open * (touch ? 1 : 0.50f + 0.50f * Smooth(0.58f, 0.76f, far)), 16, dt); float wide = a.Spread;
            Vector3 along = Rotate(rot, Vector3.UnitZ), back = Rotate(rot, Vector3.UnitY), across = Rotate(rot, a.Left ? Vector3.UnitX : -Vector3.UnitX); float slope = 0, lift = 0; Vector3 on = palm, normal = back; bool rests = touch && !holds && Rests(world, palm, along, back, out on, out normal, out slope);
            for (int i = 0; i < 3; i++)
            {
                float near, tip, shut;
                if (holds) { near = a.WrapA[i]; tip = a.WrapB[i]; shut = Clamp01(near + 0.2f); }
                else
                {
                    // each finger hangs a little lower than the one before it, and none keeps quite still
                    float idle = 0.03f * Noise(now * 0.7, seed + 40 + i * 7); near = Lerp(0.08f + 0.07f * i + idle, -0.05f, wide); tip = Lerp(0.24f + 0.08f * i + idle, 0.04f, wide);
                    if (rests)
                    {
                        // fingertips on the ground: the first bone takes most of the way down, the second lies down on it
                        var k = a.Knuckle[i]; float d = Vector3.Dot(palm + along * k.X + across * k.Y + back * k.Z - on, normal) - FingerRadius; lift = d; float x = slope + MathF.Asin(Math.Clamp(d * 0.62f / a.Length[i], -0.95f, 0.95f)), y = slope + MathF.Asin(Math.Clamp(d * 0.38f / tipLength[i], -0.95f, 0.95f));
                        near = Math.Clamp(x - a.Sag[i], -0.5f, 1.1f); tip = Math.Clamp(y - x - TipSag, -0.25f, 1.0f);
                    }
                    // the trigger finger is its own master: a full grip without it points
                    float pull = Clamp01((trigger - 0.20f) / 0.75f); shut = i == 0 ? (touch ? MathF.Max(pull, grip * 0.85f) : pull) : grip; near = Lerp(near, 1.24f, shut); tip = Lerp(tip, 1.70f, shut);
                }
                a.CurlA[i] = Ease(a.CurlA[i], near, 26, dt); a.CurlB[i] = Ease(a.CurlB[i], tip, 26, dt);
                float fan = i == 0 ? 0.17f * wide - 0.13f * shut : i == 1 ? 0.03f * wide - 0.03f * shut : -0.15f * wide + 0.15f * shut;
                rig.Bend(a.FingerA[i], Quaternion.Normalize(About(a.CurlAxis, a.CurlA[i]) * About(a.FanAxis, fan))); rig.Bend(a.FingerB[i], About(a.CurlAxis, a.CurlB[i]));
            }
            // the thumb: directions of its two bones, as along, across, back
            Vector3 tn, tf; if (holds) { tn = a.WrapNear; tf = a.WrapFar; }
            else
            {
                tn = Vector3.Lerp(new Vector3(0.64f, 0.70f, -0.30f), new Vector3(0.46f, 0.88f, -0.08f), wide); tf = Vector3.Lerp(new Vector3(0.80f, 0.50f, -0.33f), new Vector3(0.58f, 0.80f, -0.12f), wide);
                if (rests) { float dip = Math.Clamp(lift / 0.085f, -0.2f, 0.7f) + 0.08f; tn.Z = -dip; tf.Z = -dip * 0.7f; }
                float fist = Clamp01(MathF.Max(grip, trigger * 0.5f)); tn = Vector3.Lerp(tn, new Vector3(0.66f, 0.20f, -0.72f), fist); tf = Vector3.Lerp(tf, new Vector3(0.74f, -0.52f, -0.42f), fist);
            }
            a.ThumbNear = Ease(a.ThumbNear, tn, 24, dt); a.ThumbFar = Ease(a.ThumbFar, tf, 24, dt); Vector3 n = InHand(a, a.ThumbNear), e = InHand(a, a.ThumbFar);
            var first = FromTo(a.ThumbBindNear, n); rig.Bend(a.Thumb1, first); rig.Bend(a.Thumb2, FromTo(a.ThumbBindFar, Rotate(Quaternion.Conjugate(first), e)));
        }

        static Vector3 InHand(Arm a, Vector3 d) => Norm(a.Along * d.X + a.Across * d.Y + a.Back * d.Z, a.Along);

        /// <summary>The ground under a hand that lies on it: a point, its normal and how far it falls away from the hand along the fingers.</summary>
        static bool Rests(WorldState world, Vector3 palm, Vector3 along, Vector3 back, out Vector3 on, out Vector3 normal, out float slope)
        {
            on = palm; normal = back; slope = 0; var flat = new Vector3(along.X, 0, along.Z); float l = flat.Length(); if (back.Y < 0.4f || l < 0.3f) return false; flat /= l;
            float here = Ground(world, palm + Vector3.UnitY * 0.10f, out _), ahead = Ground(world, palm + flat * 0.11f + Vector3.UnitY * 0.15f, out _), h = palm.Y - here; if (h < -0.06f || h > 0.13f || MathF.Abs(ahead - here) > 0.10f) return false;
            on.Y = here; var d = Vector3.Normalize(flat * 0.11f + Vector3.UnitY * (ahead - here)); normal = Norm(Vector3.UnitY - d * d.Y, Vector3.UnitY); slope = MathF.Atan2(-Vector3.Dot(d, back), Vector3.Dot(d, along)); return true;
        }

        /// <summary>Closes the fingers on a thing until they lie on its surface.</summary>
        static void CloseOn(Arm a, in ApeHands.Hold h)
        {
            // A finger here has two bones where a real one has three: only when it sinks into a thin handle does its tip come back to the palm.
            float skin = FingerRadius - (h.Flat ? 0.004f : Lerp(0.0125f, 0.004f, Smooth(0.024f, 0.055f, h.Height)));
            for (int i = 0; i < 3; i++)
            {
                float x = a.Knuckle[i].X, y = a.Knuckle[i].Z + h.Drop, near = Close(x, y, a.Length[i], -0.35f, 1.50f, skin, h), tip = Close(x + MathF.Cos(near) * a.Length[i], y - MathF.Sin(near) * a.Length[i], tipLength[i], near - 0.10f, near + 1.95f, skin, h);
                a.WrapA[i] = near - a.Sag[i]; a.WrapB[i] = tip - near - TipSag;
            }
            // the thumb goes round the other way and lies over the forefinger; round a big thing it cannot get that far
            float big = Smooth(0.024f, 0.065f, h.Height); a.WrapNear = Vector3.Lerp(new Vector3(0.26f, 0.20f, -0.94f), new Vector3(0.35f, 0.62f, -0.70f), big); a.WrapFar = Vector3.Lerp(new Vector3(0.74f, -0.26f, -0.62f), new Vector3(0.45f, 0.30f, -0.84f), big);
        }

        /// <summary>The angle at which a finger bone swinging down from (x, y) first touches the thing at the origin.</summary>
        static float Close(float x, float y, float length, float from, float to, float skin, in ApeHands.Hold h)
        {
            for (float a = from; a < to; a += 0.03f)
                for (int k = 1; k <= 4; k++)
                {
                    float l = length * k / 4, px = MathF.Abs(x + MathF.Cos(a) * l) - h.Length + h.Edge, py = MathF.Abs(y - MathF.Sin(a) * l) - h.Height + h.Edge, ox = MathF.Max(px, 0), oy = MathF.Max(py, 0);
                    if (MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(px, py), 0) - h.Edge < skin) return a;
                }
            return to;
        }

        void PoseLeg(Leg l, Leg other, WorldState world, Quaternion hips, Vector3 up, Vector3 fwd, Vector3 side, Vector3 v, float speed, int i, float dt, float slack, bool panic)
        {
            rig.Hang(l.Thigh, hips); var hip = rig.At[l.Thigh]; float length = l.ThighLength + l.ShinLength; var outward = side * l.Side; float ground = Ground(world, hip, out int raft); float gap = hip.Y - ground - AnkleHeight;
            // dangling: a loose pendulum under the hip, kicking when it swims
            float phase = MathF.Sin(kick + i * MathF.PI), lift = panic ? 1.1f : MathF.Max(0.55f * swim, 0); var down = -up; var swingTarget = -v * 0.05f * (1 - swim); swingTarget.Y = 0; Spring(ref l.Swing, ref l.SwingVelocity, swingTarget, 7.5f + i * 0.8f, 0.28f, dt);
            if (!(l.Swing.LengthSquared() < 4)) { l.Swing = Vector3.Zero; l.SwingVelocity = Vector3.Zero; }
            var loose = hip + Norm(down + fwd * (0.16f + lift * phase * 0.75f) + outward * (0.22f + 0.1f * MathF.Cos(kick * 0.5f + i)) + l.Swing, down) * (length * (0.93f - 0.12f * lift * (0.5f + 0.5f * MathF.Cos(kick + i * MathF.PI)))); if (loose.Y < ground + AnkleHeight) loose.Y = ground + AnkleHeight;
            // standing: feet stay where they were put and step after the body
            bool stand = gap < length * 1.02f && gap > -0.25f && speed < 1.7f && swim < 0.3f && !panic; l.Weight = Ease(l.Weight, stand ? 1 : 0, stand ? 12 : 9, dt);
            var foot = loose; float flat = 0;
            if (l.Weight > 0.01f)
            {
                RaftState r = null; if (raft != 0) world.Rafts.TryGetValue(raft, out r); var wish = hip + outward * 0.022f + fwd * 0.012f + new Vector3(v.X, 0, v.Z) * 0.10f; wish.Y = ground;
                if (l.PlantRaft != raft || l.Weight < 0.15f) { l.PlantRaft = raft; l.Plant = r != null ? r.ToLocal(wish) : wish; l.Step = 1; }
                var plant = r != null ? r.ToWorld(l.Plant) : l.Plant; var off = wish - plant; off.Y = 0;
                if (l.Step >= 1 && other.Step >= 1 && off.Length() > 0.055f + 0.02f * i) { l.StepFrom = l.Plant; var next = wish + off * 0.25f; next.Y = ground; l.Plant = r != null ? r.ToLocal(next) : next; l.Step = 0; plant = next; }
                float arc = 0; if (l.Step < 1) { l.Step = MathF.Min(1, l.Step + dt / 0.17f); var a = r != null ? r.ToWorld(l.StepFrom) : l.StepFrom; plant = Vector3.Lerp(a, plant, Smooth(0, 1, l.Step)); arc = 0.045f * MathF.Sin(l.Step * MathF.PI); }
                plant.Y = Ground(world, plant + Vector3.UnitY * 0.3f, out _) + AnkleHeight + arc; foot = Vector3.Lerp(loose, plant, l.Weight); flat = l.Weight * (1 - arc * 8);
            }
            var reach = foot - hip; float d = reach.Length(); if (d > length * 0.995f) foot = hip + reach * (length * 0.995f / d);
            var knee = Elbow(hip, foot, l.ThighLength, l.ShinLength, fwd * 0.9f + outward * 0.75f + up * 0.1f, out _, out _); Vector3 t = Norm(knee - hip, down), s = Norm(foot - knee, down); var toes = Norm(fwd + outward * 0.25f, fwd);
            rig.Place(l.Thigh, hip, Quaternion.Normalize(CreatureMath.Look(t, Perp(toes, t, up)) * l.ThighBind)); rig.Place(l.Shin, knee, Quaternion.Normalize(CreatureMath.Look(s, Perp(toes, s, up)) * l.ShinBind));
            var hanging = Quaternion.Slerp(rig.Turn[l.Shin], Quaternion.Normalize(Stand(up, toes) * About(Vector3.UnitX, 0.45f + slack + 0.35f * lift * phase)), 0.5f); rig.Place(l.Foot, foot, Quaternion.Slerp(hanging, Stand(Vector3.UnitY, toes), Clamp01(flat)));
        }

        void PoseFace(PlayerState p, Quaternion turn, double now, float dt, int seed, bool dying, float dyingFor, MonsterState hunter, float hunterDistance, Vector3 eyes)
        {
            // jaw: loudness opens it, a flutter on top makes syllables out of a slowly changing level
            float loud = Clamp01(p.Loudness), open = JawShut + JawWide * MathF.Sqrt(Smooth(0.01f, 0.75f, loud)) * (0.78f + 0.22f * Noise(now * 9, seed + 60)); open = MathF.Max(open, JawShut + fear * (5 + 2.5f * MathF.Sin(breath)) * Deg); if ((p.Pose.Flags & PoseFlags.ConchAtMouth) != 0) open = 5 * Deg;
            if (dying) open = Lerp(JawWide * (0.95f + 0.05f * Noise(now * 14, seed + 61)), 13 * Deg, Smooth(1.2f, 2.6f, dyingFor)); jawOpen = Ease(jawOpen, open, 26, dt); rig.Bend(jaw, About(Vector3.UnitX, jawOpen));

            // eyes: small jumps, or locked on whatever is coming, and then nobody blinks
            float alarm = hunter != null ? MathF.Max(fear, Smooth(12, 6, hunterDistance)) : fear;
            if (now >= nextGlance || now < nextGlance - 10) { int k = (int)((long)(now * 7) & 0xFFFFF); nextGlance = now + 0.7 + 1.9 * Hash(k + seed); glanceYaw = (Hash(k * 3 + seed) - 0.5f) * 26 * Deg; glancePitch = (Hash(k * 5 + seed) - 0.55f) * 14 * Deg; }
            float gy = glanceYaw, gp = glancePitch; if (hunter != null && hunterDistance < 22 && alarm > 0.25f) { var d = Rotate(Quaternion.Conjugate(turn), Norm(hunter.Position - eyes, Vector3.UnitZ)); if (d.Z > 0.2f) { gy = Math.Clamp(MathF.Atan2(d.X, d.Z), -30 * Deg, 30 * Deg); gp = Math.Clamp(-MathF.Asin(d.Y), -20 * Deg, 24 * Deg); } }
            if (dying) { float r = Smooth(1.6f, 3, dyingFor); gy = Lerp(gy, 0.1f, r); gp = Lerp(gp, -26 * Deg, r); } gazeYaw = Ease(gazeYaw, gy, 38, dt); gazePitch = Ease(gazePitch, gp, 38, dt); var gaze = Quaternion.Normalize(About(Vector3.UnitY, gazeYaw) * About(Vector3.UnitX, gazePitch)); rig.Bend(eyeL, gaze); rig.Bend(eyeR, gaze);

            // lids: shut is 58 degrees down from where they are modelled
            if (now > nextBlink + 0.16 || now < nextBlink - 10) { int k = (int)((long)(now * 3) & 0xFFFFF); nextBlink = now + (Hash(k + seed * 3) < 0.15f ? 0.12 : 1.6 + 3.8 * Hash(k * 11 + seed)); }
            float b = (float)(now - nextBlink), shut = b > 0 && b < 0.16f ? (1 - MathF.Abs(b / 0.08f - 1)) * (1 - alarm) : 0; float lid = Lerp(-9 * alarm + gazePitch / Deg * 0.35f, 58, MathF.Min(1, shut * 1.6f)); if (p.Health < 25 && !dying) lid = MathF.Max(lid, 16 + 5 * Noise(now * 0.8, seed + 62)); if (dying) lid = Lerp(-12, 24, Smooth(1.8f, 3.4f, dyingFor));
            var close = About(Vector3.UnitX, lid * Deg); rig.Bend(lidL, close); rig.Bend(lidR, close);
        }

        static Quaternion Safe(Quaternion q) { float l = q.LengthSquared(); return l > 0.01f && l < 100 ? Quaternion.Normalize(q) : Quaternion.Identity; }

        static MonsterState Nearest(WorldState world, Vector3 at, out float distance)
        {
            MonsterState best = null; float d = 1e9f; foreach (var kv in world.Monsters) { var m = kv.Value; if (m.Action >= MonsterAction.Dying) continue; float q = Vector3.DistanceSquared(m.Position, at); if (q < d) { d = q; best = m; } }
            distance = MathF.Sqrt(d); return best;
        }

        /// <summary>Height of whatever is under a point: a deck it is not already below, else the island or the sea floor.</summary>
        static float Ground(WorldState world, Vector3 at, out int raft)
        {
            float g = WorldGen.Height(at.X, at.Z); raft = 0;
            foreach (var kv in world.Rafts) { var r = kv.Value; if (Vector3.DistanceSquared(r.Position, at) > 400) continue; var l = r.ToLocal(at); if (l.Y < -0.12f || !r.Cells.ContainsKey(new CellCoord((int)MathF.Round(l.X / Tuning.CellSize), (int)MathF.Round(l.Z / Tuning.CellSize)))) continue; float y = r.ToWorld(new Vector3(l.X, 0, l.Z)).Y; if (y > g) { g = y; raft = r.Id; } }
            return g;
        }
    }
}
