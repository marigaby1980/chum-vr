using Chum.Rendering;
using GorillaLocomotion;
using UnityEngine;

namespace Chum.Game
{
    /// <summary>The player's body in Unity terms: the original Gorilla rig, built in code, with a camera that is separate from the head collider.</summary>
    public sealed class Rig
    {
        public readonly Transform Root, Head, Left, Right, LeftFollower, RightFollower, View; public readonly Camera Eye; public readonly Rigidbody Body; public readonly Player Walker;
        readonly bool headset;
        public bool Frozen { get; private set; }

        public Rig(Transform parent, bool headset)
        {
            this.headset = headset; Physics.IgnoreLayerCollision(Layers.PlayerBody, Layers.PlayerBody);
            var root = new GameObject("Rig") { layer = Layers.PlayerBody }; root.SetActive(false); root.transform.SetParent(parent, false); Root = root.transform;
            Head = Child("Head", Root); Left = Child("Left hand", Root); Right = Child("Right hand", Root); View = Child("Eyes", Root);
            var sphere = Head.gameObject.AddComponent<SphereCollider>(); sphere.radius = 0.15f;
            var trunk = Child("Body", Head); trunk.localPosition = new Vector3(0, -0.24f, -0.06f); var capsule = trunk.gameObject.AddComponent<CapsuleCollider>(); capsule.radius = 0.15f; capsule.height = 0.5f; capsule.enabled = headset;
            // Skin that sticks to nothing: hands hold you up, not friction.
            var slick = new PhysicsMaterial("Fur") { dynamicFriction = 0, staticFriction = 0, bounciness = 0, frictionCombine = PhysicsMaterialCombine.Minimum }; sphere.material = slick; capsule.material = slick;
            LeftFollower = Child("Left palm", parent); RightFollower = Child("Right palm", parent);
            Body = root.AddComponent<Rigidbody>(); Body.constraints = RigidbodyConstraints.FreezeRotation; Body.interpolation = RigidbodyInterpolation.None; Body.linearDamping = 0; Body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            Head.localPosition = View.localPosition = headset ? new Vector3(0, 1.2f, 0) : Vector3.zero; Left.localPosition = Head.localPosition + new Vector3(-0.2f, -0.3f, 0.3f); Right.localPosition = Head.localPosition + new Vector3(0.2f, -0.3f, 0.3f);
            LeftFollower.position = Left.position; RightFollower.position = Right.position;
            var p = Walker = root.AddComponent<Player>();
            p.headCollider = sphere; p.bodyCollider = capsule; p.leftHandFollower = LeftFollower; p.rightHandFollower = RightFollower; p.leftHandTransform = Left; p.rightHandTransform = Right;
            p.velocityHistorySize = 8; p.velocityLimit = 0.4f; p.maxJumpSpeed = 6.5f; p.jumpMultiplier = 1.1f; p.locomotionEnabledLayers = Layers.LocomotionMask;
            p.enabled = headset;

            Eye = View.gameObject.AddComponent<Camera>(); View.gameObject.tag = "MainCamera"; Eye.nearClipPlane = 0.04f; Eye.farClipPlane = 1400; Eye.fieldOfView = 74; Eye.cullingMask = ~(1 << Layers.OwnHead); View.gameObject.AddComponent<AudioListener>();
            root.SetActive(true);
        }

        static Transform Child(string name, Transform parent) { var g = new GameObject(name) { layer = Layers.PlayerBody }; g.transform.SetParent(parent, false); return g.transform; }

        /// <summary>Dying, being carried or loading: nothing pushes the body and the hands push nothing.</summary>
        public void Freeze(bool on)
        {
            if (on == Frozen) return;
            Frozen = on; if (on) { if (!Body.isKinematic) Body.linearVelocity = Vector3.zero; Walker.enabled = false; Body.isKinematic = true; return; }
            Body.isKinematic = false; Body.linearVelocity = Vector3.zero; Walker.enabled = headset; Walker.ForgetMotion();
        }

        /// <summary>Puts the head somewhere, looking along a heading in radians. Without a headset the caller turns the view itself.</summary>
        public void Teleport(Vector3 head, float heading)
        {
            if (headset) { Walker.Teleport(head, heading * Mathf.Rad2Deg); LeftFollower.position = Left.position; RightFollower.position = Right.position; }
            else MoveHead(head);
            if (!Body.isKinematic) Body.linearVelocity = Vector3.zero; Physics.SyncTransforms();
        }

        public void MoveHead(Vector3 to) { Root.position += to - Head.position; }
    }
}
