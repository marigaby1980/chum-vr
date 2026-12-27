using System;
using GorillaLocomotion;
using UnityEngine;
using Xunit;

[Collection("Engine")]
public class LocomotionTests
{
    const float Dt = 1f / 72;

    /// <summary>A plausible gorilla run: both arms swing, plant below the shoulders and pull back, half a cycle apart.</summary>
    static (Vector3, Vector3) Lope(float t, float rate = 1.6f, float stride = 0.45f, float dip = -0.62f)
    {
        Vector3 Hand(float phase, float side)
        {
            float p = Mathf.Repeat(t * rate + phase, 1);
            if (p < 0.5f) { float k = p / 0.5f; return new Vector3(side * 0.25f, dip, Mathf.Lerp(stride, -stride, k)); }          // pushing back along the ground
            float s = (p - 0.5f) / 0.5f; return new Vector3(side * 0.25f, dip + 0.35f * Mathf.Sin(s * Mathf.PI), Mathf.Lerp(-stride, stride, s)); // swinging forward
        }
        return (Hand(0, -1), Hand(0.5f, 1));
    }

    [Fact]
    public void OnSolidGroundWeMoveExactlyLikeTheOriginal()
    {
        Vector3[] Run(bool original)
        {
            Engine.Reset(); Time.fixedDeltaTime = Dt; LocomotionRig.Box("Ground", new Vector3(0, -1, 0), new Vector3(200, 2, 200)); LocomotionRig.Box("Wall", new Vector3(0, 2, 9), new Vector3(6, 6, 1)); LocomotionRig.Box("Step", new Vector3(0, 0, 5), new Vector3(4, 0.5f, 1.5f));
            var rig = new LocomotionRig(original, new Vector3(0, 0.6f, 0)); var path = new Vector3[72 * 8];
            Engine.BeforeUpdate = () => { var (l, r) = Lope(Time.time); rig.Hands(l, r); };
            for (int i = 0; i < path.Length; i++) { Engine.Frame(Dt); path[i] = rig.HeadPos; }
            Assert.Empty(Debug.Errors); return path;
        }
        var a = Run(true); var b = Run(false);
        for (int i = 0; i < a.Length; i++) Assert.True((a[i] - b[i]).magnitude < 1e-3f, $"frame {i}: original {a[i]} ours {b[i]}");
        Assert.True(a[^1].z > 2.5f, "the scripted lope should actually get somewhere: " + a[^1]);
    }

    static (LocomotionRig rig, MovingSurface raft) OnRaft(Func<float, (Vector3 p, Quaternion r)> motion, Vector3 headOverDeck)
    {
        var root = new GameObject("Raft") { layer = LocomotionRig.Ground }; var rb = root.AddComponent<Rigidbody>(); rb.isKinematic = true;
        var box = root.AddComponent<BoxCollider>(); box.center = new Vector3(0, -0.16f, 0); box.size = new Vector3(7.5f, 0.32f, 7.5f);
        var s = root.AddComponent<MovingSurface>(); s.localBounds = new Bounds(new Vector3(0, 0.5f, 0), new Vector3(7.5f, 1.6f, 7.5f));
        var (p0, r0) = motion(0); s.MoveTo(p0, r0, 0); var rig = new LocomotionRig(false, p0 + r0 * headOverDeck);
        Physics.simulationMode = SimulationMode.Script; rig.Body.interpolation = RigidbodyInterpolation.None;
        return (rig, s);
    }

    /// <summary>The order GameLoop uses: rafts, then their riders, then one physics step, then Player.Update.</summary>
    static void Drive(LocomotionRig rig, MovingSurface raft, Func<float, (Vector3 p, Quaternion r)> motion)
    {
        if (raft != null) { var (p, r) = motion(Time.time); raft.MoveTo(p, r, Time.deltaTime); }
        rig.Ours.FollowSurfaces(); Physics.SyncTransforms(); Physics.Simulate(Time.deltaTime);
    }

    [Fact]
    public void LopingOnASailingRaftIsLopingOnTheBeach()
    {
        // Relative to the deck the path must match the path on solid ground, whatever the raft does at constant speed.
        Vector3[] Run(Vector3 velocity)
        {
            Engine.Reset(); (Vector3, Quaternion) M(float t) => (new Vector3(10, 3, 5) + velocity * t, Quaternion.identity);
            var (rig, raft) = OnRaft(M, new Vector3(0, 0.5f, -3)); rig.Hands(new Vector3(-0.3f, 0, 0.3f), new Vector3(0.3f, 0, 0.3f)); Engine.BeforeUpdate = () => Drive(rig, raft, M); Engine.Run(1);
            float t0 = Time.time; var from = rig.HeadPos - raft.transform.position; var path = new Vector3[72 * 3];
            Engine.BeforeUpdate = () => { Drive(rig, raft, M); var (l, r) = Lope(Time.time - t0); rig.Hands(l, r); };
            for (int i = 0; i < path.Length; i++) { Engine.Frame(Dt); path[i] = rig.HeadPos - raft.transform.position - from; }
            Assert.Empty(Debug.Errors); return path;
        }
        var still = Run(Vector3.zero); var sailing = Run(new Vector3(1.5f, 0, 4));
        for (int i = 0; i < still.Length; i++) Assert.True((still[i] - sailing[i]).magnitude < 0.06f, $"frame {i}: still {still[i]} sailing {sailing[i]}");
        Assert.True(still[^1].z > 1.2f, "should have moved along the deck: " + still[^1]);
    }

    [Fact]
    public void StandingOnAHeavingTurningRaftKeepsYouInPlaceAndTurnsYouWithIt()
    {
        Engine.Reset();
        (Vector3, Quaternion) M(float t) => (new Vector3(2.5f * t, 0.6f * Mathf.Sin(t * 1.4f), 0.3f * Mathf.Sin(t)), Quaternion.Euler(6 * Mathf.Sin(t * 1.3f), 14 * t, 5 * Mathf.Sin(t * 0.9f)));
        var (rig, raft) = OnRaft(M, new Vector3(2, 0.6f, 1)); rig.Hands(new Vector3(-0.3f, -0.1f, 0.3f), new Vector3(0.3f, -0.1f, 0.3f));
        Engine.BeforeUpdate = () => Drive(rig, raft, M);
        Engine.Run(1); Vector3 Local() => Quaternion.Inverse(raft.transform.rotation) * (rig.HeadPos - raft.transform.position); var start = Local(); float yaw = rig.Root.transform.eulerAngles.y, raftYaw = raft.transform.eulerAngles.y;
        float worst = 0; for (int i = 0; i < 72 * 20; i++) { Engine.Frame(Dt); var d = Local() - start; d.y = 0; worst = Mathf.Max(worst, d.magnitude); Assert.Same(raft, rig.Ours.RidingSurface); }
        Assert.True(worst < 0.15f, "drifted " + worst);
        Assert.InRange(Mathf.Abs(Mathf.DeltaAngle(rig.Root.transform.eulerAngles.y - yaw, raft.transform.eulerAngles.y - raftYaw)), 0, 4);
        Assert.InRange(Vector3.Angle(rig.Root.transform.up, Vector3.up), 0, 0.01f);
    }

    [Fact]
    public void PlantedHandsHoldOnToARaftThatRollsAndYouStayPut()
    {
        Engine.Reset();
        (Vector3, Quaternion) M(float t) => (new Vector3(3 * t, 0.5f * Mathf.Sin(t * 1.4f), 0), Quaternion.Euler(8 * Mathf.Sin(t), 10 * t, 6 * Mathf.Sin(t * 1.2f)));
        var (rig, raft) = OnRaft(M, new Vector3(0, 0.6f, 0)); rig.Hands(new Vector3(-0.3f, -0.6f, 0.2f), new Vector3(0.3f, -0.6f, 0.2f));
        Engine.BeforeUpdate = () => Drive(rig, raft, M); Engine.Run(1);
        // The deck rolls under arms that hold still, so now one hand carries, now the other, now both. Whichever is planted must not creep.
        Vector3 Local(Vector3 w) => Quaternion.Inverse(raft.transform.rotation) * (w - raft.transform.position);
        Vector3 left = Local(rig.LeftFollower.position), right = Local(rig.RightFollower.position), head = Local(rig.HeadPos); bool l = rig.Ours.wasLeftHandTouching, r = rig.Ours.wasRightHandTouching; int held = 0;
        for (int i = 0; i < 72 * 10; i++)
        {
            Engine.Frame(Dt); Vector3 nl = Local(rig.LeftFollower.position), nr = Local(rig.RightFollower.position);
            if (rig.Ours.wasLeftHandTouching != rig.Ours.wasRightHandTouching) { if (l && rig.Ours.wasLeftHandTouching) Assert.True((nl - left).magnitude < 0.002f, $"left crept {(nl - left).magnitude} at {i}"); if (r && rig.Ours.wasRightHandTouching) Assert.True((nr - right).magnitude < 0.002f, $"right crept {(nr - right).magnitude} at {i}"); }
            left = nl; right = nr; l = rig.Ours.wasLeftHandTouching; r = rig.Ours.wasRightHandTouching; if (l || r) held++;
        }
        Assert.True(held > 700, "held for " + held); var moved = Local(rig.HeadPos) - head; moved.y = 0; Assert.True(moved.magnitude < 0.25f, "wandered " + moved); Assert.Empty(Debug.Errors);
    }

    [Theory, InlineData(5f), InlineData(12f), InlineData(25f)]
    public void RestingOnASlopeWithBothHandsBusyYouStayWhereYouAre(float degrees)
    {
        // Somebody at the crafting board on a sloping beach: both hands in the air, slick fur, and the sea waiting below.
        Engine.Reset(); Time.fixedDeltaTime = Dt; LocomotionRig.Box("Beach", new Vector3(0, -1, 0), new Vector3(200, 2, 200), Quaternion.Euler(degrees, 0, 0));
        var rig = new LocomotionRig(false, new Vector3(0, 0.62f, 0)); rig.Hands(new Vector3(-0.3f, 0, 0.3f), new Vector3(0.3f, 0, 0.3f)); Engine.BeforeUpdate = null; Engine.Run(1.5f);
        var from = rig.HeadPos; Engine.Run(20); Assert.True((rig.HeadPos - from).magnitude < 0.05f, $"slid {(rig.HeadPos - from).magnitude} m on {degrees} degrees"); Assert.Empty(Debug.Errors);
    }

    [Theory, InlineData(0f, 3f), InlineData(0f, 6f), InlineData(10f, 3f), InlineData(-10f, 3f)]
    public void ASlideEndsWhereTheOriginalsEnds(float degrees, float speed)
    {
        float Slide(bool original)
        {
            Engine.Reset(); Time.fixedDeltaTime = Dt; LocomotionRig.Box("Ground", new Vector3(0, -1, 0), new Vector3(200, 2, 200), Quaternion.Euler(degrees, 0, 0));
            var rig = new LocomotionRig(original, new Vector3(0, 0.6f, 0)); rig.Hands(new Vector3(-0.3f, 0, 0.3f), new Vector3(0.3f, 0, 0.3f)); Engine.BeforeUpdate = null; Engine.Run(1);
            var from = rig.HeadPos; rig.Body.linearVelocity = Quaternion.Euler(degrees, 0, 0) * new Vector3(0, 0, speed); Engine.Run(4); return (rig.HeadPos - from).magnitude;
        }
        float original = Slide(true), ours = Slide(false); float theory = speed * speed / (2 * 9.81f * (0.6f * Mathf.Cos(degrees * Mathf.Deg2Rad) - Mathf.Sin(degrees * Mathf.Deg2Rad)));
        Assert.InRange(original, theory * 0.8f, theory * 1.2f); Assert.InRange(ours, theory * 0.93f, theory * 1.07f);
    }

    [Fact]
    public void LettingGoOfAFastRaftKeepsItsSpeed()
    {
        Engine.Reset(); var v = new Vector3(5, 0, 0); (Vector3, Quaternion) M(float t) => (new Vector3(0, 5, 0) + v * t, Quaternion.identity);
        var (rig, raft) = OnRaft(M, new Vector3(0, 0.6f, 0)); Vector3 rest = new Vector3(0.3f, -0.6f, 0.1f); rig.Hands(new Vector3(-0.3f, -0.6f, 0.1f), rest);
        Engine.BeforeUpdate = () => Drive(rig, raft, M); Engine.Run(1.0f);
        // Push straight down hard with both hands: a jump.
        float overDeck = rig.HeadPos.x - raft.transform.position.x; float t0 = Time.time; Engine.BeforeUpdate = () => { Drive(rig, raft, M); float k = Mathf.Clamp01((Time.time - t0) / 0.16f); rig.Hands(new Vector3(-0.3f, -0.6f - 0.4f * k, 0.1f), new Vector3(0.3f, -0.6f - 0.4f * k, 0.1f)); };
        Engine.Run(0.5f);
        Assert.Null(rig.Ours.RidingSurface); Assert.InRange(rig.Ours.Velocity.x, 4.5f, 5.5f); Assert.True(rig.HeadPos.y > 5.8f, "should be in the air: " + rig.HeadPos);
        // And we come down on the same planks.
        t0 = Time.time; Engine.BeforeUpdate = () => { Drive(rig, raft, M); rig.Hands(new Vector3(-0.3f, -0.1f, 0.3f), new Vector3(0.3f, -0.1f, 0.3f)); }; Engine.Run(1.2f);
        Assert.Same(raft, rig.Ours.RidingSurface); Assert.InRange(rig.HeadPos.x - raft.transform.position.x - overDeck, -0.05f, 0.05f);
    }

    [Fact]
    public void AStoneFallingRaftIsReleasedWithItsVelocityWhenItBreaksUp()
    {
        Engine.Reset(); (Vector3, Quaternion) M(float t) => (new Vector3(3 * t, 4, 0), Quaternion.identity);
        var (rig, raft) = OnRaft(M, new Vector3(0, 0.6f, 0)); rig.Hands(new Vector3(-0.3f, -0.1f, 0.3f), new Vector3(0.3f, -0.1f, 0.3f));
        Engine.BeforeUpdate = () => Drive(rig, raft, M); Engine.Run(1); Assert.InRange(rig.Ours.Velocity.x, 2.6f, 3.4f);
        UnityEngine.Object.Destroy(raft.gameObject); Engine.Run(0.1f);
        Assert.InRange(rig.Ours.Velocity.x, 2.6f, 3.4f); Assert.Null(rig.Ours.RidingSurface); Assert.Empty(Debug.Errors);
    }

    [Fact]
    public void ARisingDeckNeverPassesThroughAHoveringHand()
    {
        Engine.Reset(); (Vector3, Quaternion) M(float t) => (new Vector3(0, 1.2f * Mathf.Sin(t * 2.2f), 0), Quaternion.identity); // up to 2.6 m/s
        var (rig, raft) = OnRaft(M, new Vector3(0, 0.6f, 0));
        Engine.BeforeUpdate = () => { Drive(rig, raft, M); rig.Hands(new Vector3(-0.3f, -0.42f + 0.02f * Mathf.Sin(Time.time * 9), 0.2f), new Vector3(0.3f, -0.42f, 0.2f)); };
        for (int i = 0; i < 72 * 12; i++) { Engine.Frame(Dt); Assert.True(rig.LeftFollower.position.y > raft.transform.position.y + 0.02f, $"hand below the deck at frame {i}"); }
    }

    [Fact]
    public void BloodOnTheDeckMakesPushesSlip()
    {
        float Push(float slip)
        {
            Engine.Reset(); var ground = LocomotionRig.Box("Ground", new Vector3(0, -1, 0), new Vector3(200, 2, 200)); ground.gameObject.AddComponent<Surface>().slipPercentage = slip;
            var rig = new LocomotionRig(false, new Vector3(0, 0.6f, 0)); rig.Hands(new Vector3(-0.25f, 0.2f, 0), new Vector3(0.25f, -0.62f, 0.4f)); Engine.Run(0.5f); float z = rig.HeadPos.z, t0 = Time.time;
            Engine.BeforeUpdate = () => rig.Hands(new Vector3(-0.25f, 0.2f, 0), new Vector3(0.25f, -0.62f, 0.4f - 0.8f * Mathf.Clamp01((Time.time - t0) / 0.5f))); Engine.Run(0.5f); return rig.HeadPos.z - z;
        }
        float dry = Push(0), wet = Push(0.6f); Assert.True(dry > 0.7f, "dry " + dry); Assert.InRange(wet, 0.15f * dry, 0.65f * dry);
    }

    [Fact]
    public void AStumpIsShortButStillPushes()
    {
        Engine.Reset(); LocomotionRig.Box("Ground", new Vector3(0, -1, 0), new Vector3(200, 2, 200)); var rig = new LocomotionRig(false, new Vector3(0, 0.6f, 0)); rig.Ours.leftArmLength = 0.6f;
        rig.Hands(new Vector3(-0.8f, 0.5f, 0.6f), new Vector3(0.25f, 0.2f, 0)); Engine.Run(0.5f); Assert.InRange((rig.LeftFollower.position - rig.HeadPos).magnitude, 0.5f, 0.61f);
        float y = rig.HeadPos.y; rig.Hands(new Vector3(-0.1f, -1.2f, 0.1f), new Vector3(0.25f, 0.2f, 0)); Engine.Run(0.4f); Assert.True(rig.HeadPos.y > y + 0.03f, $"stump should lift the body: {y} -> {rig.HeadPos.y}");
    }

    [Fact]
    public void AShoveThrowsYouEvenWhileHoldingOn()
    {
        Engine.Reset(); LocomotionRig.Box("Ground", new Vector3(0, -1, 0), new Vector3(200, 2, 200)); var rig = new LocomotionRig(false, new Vector3(0, 0.6f, 0)); rig.Hands(new Vector3(-0.3f, -0.6f, 0.2f), new Vector3(0.3f, -0.6f, 0.2f)); Engine.Run(0.5f);
        rig.Ours.Shove(new Vector3(4, 3, 0)); Engine.Run(0.5f); Assert.True(rig.HeadPos.x > 0.8f, "thrown to " + rig.HeadPos);
    }

    [Fact]
    public void TeleportPutsTheHeadExactlyThereWithNoLeftoverMotion()
    {
        Engine.Reset(); LocomotionRig.Box("Ground", new Vector3(0, -1, 0), new Vector3(400, 2, 400)); var rig = new LocomotionRig(false, new Vector3(0, 0.6f, 0)); Engine.BeforeUpdate = () => { var (l, r) = Lope(Time.time); rig.Hands(l, r); }; Engine.Run(2);
        Engine.BeforeUpdate = null; rig.Hands(new Vector3(-0.3f, 0, 0.3f), new Vector3(0.3f, 0, 0.3f)); rig.Ours.Teleport(new Vector3(50, 0.52f, -40), 90); Engine.Run(0.5f);
        Assert.InRange((rig.HeadPos - new Vector3(50, 0.5f, -40)).magnitude, 0, 0.1f); Assert.InRange(rig.Head.eulerAngles.y, 89, 91); Assert.Empty(Debug.Errors);
    }
}

[CollectionDefinition("Engine", DisableParallelization = true)] public class EngineCollection { }
