using System;
using UnityEngine;

/// <summary>Builds the official Gorilla Rig in code, with either the original player or ours on it, and moves its hands by script.</summary>
public sealed class LocomotionRig
{
    public GameObject Root; public Transform Head, Left, Right; public Rigidbody Body;
    public GorillaLocomotion.Player Ours; public OriginalLocomotion.Player Original;
    public Transform LeftFollower, RightFollower;
    public const int Ground = 6, PlayerBody = 8;

    public LocomotionRig(bool original, Vector3 headAt)
    {
        Physics.IgnoreLayerCollision(PlayerBody, PlayerBody);
        Root = new GameObject("Rig"); Root.SetActive(false); Root.layer = PlayerBody;
        Head = Child("Head", Root.transform); Left = Child("Left", Root.transform); Right = Child("Right", Root.transform);
        var sphere = Head.gameObject.AddComponent<SphereCollider>(); sphere.radius = 0.15f;
        var bodyT = Child("Body", Head); bodyT.localPosition = new Vector3(0, -0.24f, -0.06f); var capsule = bodyT.gameObject.AddComponent<CapsuleCollider>(); capsule.radius = 0.15f; capsule.height = 0.5f;
        LeftFollower = new GameObject("LF").transform; RightFollower = new GameObject("RF").transform;
        // Ours is as slick as in the game (Rig.cs). The official package has no physics material, so the original has Unity's usual friction.
        if (!original) sphere.material = capsule.material = new PhysicsMaterial("Fur") { dynamicFriction = 0, staticFriction = 0, bounciness = 0, frictionCombine = PhysicsMaterialCombine.Minimum };
        Body = Root.AddComponent<Rigidbody>(); Body.constraints = RigidbodyConstraints.FreezeRotation; Body.interpolation = RigidbodyInterpolation.Interpolate;
        Head.localPosition = new Vector3(0, 1.5f, 0); Left.localPosition = new Vector3(-0.25f, 1.2f, 0.3f); Right.localPosition = new Vector3(0.25f, 1.2f, 0.3f);
        Root.transform.position = headAt - Head.localPosition; LeftFollower.position = Left.position; RightFollower.position = Right.position;
        if (original)
        {
            var p = Original = Root.AddComponent<OriginalLocomotion.Player>();
            p.headCollider = sphere; p.bodyCollider = capsule; p.leftHandFollower = LeftFollower; p.rightHandFollower = RightFollower; p.leftHandTransform = Left; p.rightHandTransform = Right;
            p.velocityHistorySize = 8; p.velocityLimit = 0.4f; p.maxJumpSpeed = 6.5f; p.jumpMultiplier = 1.1f; p.locomotionEnabledLayers = 1 << Ground;
        }
        else
        {
            var p = Ours = Root.AddComponent<GorillaLocomotion.Player>();
            p.headCollider = sphere; p.bodyCollider = capsule; p.leftHandFollower = LeftFollower; p.rightHandFollower = RightFollower; p.leftHandTransform = Left; p.rightHandTransform = Right;
            p.velocityHistorySize = 8; p.velocityLimit = 0.4f; p.maxJumpSpeed = 6.5f; p.jumpMultiplier = 1.1f; p.locomotionEnabledLayers = 1 << Ground;
        }
        Root.SetActive(true);
    }

    static Transform Child(string name, Transform parent) { var g = new GameObject(name) { layer = PlayerBody }; g.transform.SetParent(parent, false); return g.transform; }

    public static BoxCollider Box(string name, Vector3 centre, Vector3 size, Quaternion? rotation = null)
    {
        var g = new GameObject(name) { layer = Ground }; g.transform.SetPositionAndRotation(centre, rotation ?? Quaternion.identity); var b = g.AddComponent<BoxCollider>(); b.size = size; return b;
    }

    /// <summary>Hand positions relative to the head, in rig space.</summary>
    public void Hands(Vector3 left, Vector3 right) { Left.localPosition = Head.localPosition + left; Right.localPosition = Head.localPosition + right; }

    public Vector3 HeadPos => Head.position;
}
