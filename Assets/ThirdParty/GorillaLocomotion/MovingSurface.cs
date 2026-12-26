// CHUM: new file, not part of the original GorillaLocomotion.
namespace GorillaLocomotion
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Ground that moves: put it on the root of a raft, next to a kinematic Rigidbody. Whoever moves the raft calls MoveTo once
    /// per rendered frame, before Player.Update, and Physics.SyncTransforms after the last raft has moved.
    /// </summary>
    [DisallowMultipleComponent]
    public class MovingSurface : MonoBehaviour
    {
        /// <summary>Everything that belongs to this surface, in its own space. Hands inside it (plus a margin) move with it.</summary>
        public Bounds localBounds = new Bounds(Vector3.zero, Vector3.one);

        private const float smoothing = 0.08f;       // seconds; hides frame time jitter in the velocity people jump off with
        private const float teleportDistance = 4f;   // further than this in one frame is a correction, not a movement

        private static readonly List<MovingSurface> all = new List<MovingSurface>();

        private Vector3 lastPosition, position;
        private Quaternion lastRotation = Quaternion.identity, rotation = Quaternion.identity;
        private Vector3 linear, angular;             // world space, angular in radians per second
        private int movedInFrame = -1;
        private bool placed;

        private void OnEnable() { if (!all.Contains(this)) all.Add(this); placed = false; linear = angular = Vector3.zero; }
        private void OnDisable() { all.Remove(this); }

        public void MoveTo(Vector3 newPosition, Quaternion newRotation, float deltaTime)
        {
            if (!placed) { position = newPosition; rotation = newRotation; placed = true; }
            lastPosition = position; lastRotation = rotation;
            position = newPosition; rotation = newRotation;
            transform.SetPositionAndRotation(newPosition, newRotation);
            movedInFrame = Time.frameCount;

            if (deltaTime <= 0f || (position - lastPosition).sqrMagnitude > teleportDistance * teleportDistance) return;
            Quaternion turn = rotation * Quaternion.Inverse(lastRotation);
            if (turn.w < 0f) turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
            // For the small turns of one frame the vector part of the quaternion is half the rotation vector.
            Vector3 spin = new Vector3(turn.x, turn.y, turn.z) * (2f / deltaTime);
            float k = 1f - Mathf.Exp(-deltaTime / smoothing);
            linear = Vector3.Lerp(linear, (position - lastPosition) / deltaTime, k);
            angular = Vector3.Lerp(angular, spin, k);
        }

        private bool MovedThisFrame { get { return movedInFrame == Time.frameCount; } }

        /// <summary>Where a point that was fixed to this surface last frame is now.</summary>
        public Vector3 Carry(Vector3 lastFramePoint)
        {
            if (!MovedThisFrame) return lastFramePoint;
            return position + rotation * (Quaternion.Inverse(lastRotation) * (lastFramePoint - lastPosition));
        }

        /// <summary>Degrees the surface turned about the vertical this frame.</summary>
        public float YawStep
        {
            get
            {
                if (!MovedThisFrame) return 0f;
                Quaternion turn = rotation * Quaternion.Inverse(lastRotation);
                return Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(turn.y, turn.w) * Mathf.Rad2Deg);
            }
        }

        public Vector3 VelocityAt(Vector3 worldPoint) { return linear + Vector3.Cross(angular, worldPoint - position); }

        public bool Contains(Vector3 worldPoint, float margin)
        {
            Vector3 p = Quaternion.Inverse(rotation) * (worldPoint - position) - localBounds.center;
            Vector3 e = localBounds.extents;
            return Mathf.Abs(p.x) <= e.x + margin && Mathf.Abs(p.y) <= e.y + margin && Mathf.Abs(p.z) <= e.z + margin;
        }

        /// <summary>The surface a point is on or just next to, or null.</summary>
        public static MovingSurface Near(Vector3 worldPoint, float margin)
        {
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].Contains(worldPoint, margin)) return all[i];
            return null;
        }

        public static MovingSurface Of(Collider collider)
        {
            if (collider == null) return null;
            Rigidbody body = collider.attachedRigidbody;
            return body != null && body.TryGetComponent(out MovingSurface surface) ? surface : null;
        }
    }
}
