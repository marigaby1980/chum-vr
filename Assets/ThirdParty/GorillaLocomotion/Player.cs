namespace GorillaLocomotion
{
    using UnityEngine;

    // CHUM: this is the official GorillaLocomotion player with the few changes a raft game needs, each marked "CHUM:". The untouched
    // original is next to this file in Original~. On solid ground the two move identically (Tools/dotnet/Game.Tests checks it).
    [DefaultExecutionOrder(-100)] // CHUM: after the controllers were read and the rafts moved, before anything that uses the hands
    public class Player : MonoBehaviour
    {
        private static Player _instance;

        public static Player Instance { get { return _instance; } }

        public SphereCollider headCollider;
        public CapsuleCollider bodyCollider;

        public Transform leftHandFollower;
        public Transform rightHandFollower;

        public Transform rightHandTransform;
        public Transform leftHandTransform;

        private Vector3 lastLeftHandPosition;
        private Vector3 lastRightHandPosition;
        private Vector3 lastHeadPosition;

        private Rigidbody playerRigidBody;

        public int velocityHistorySize;
        public float maxArmLength = 1.5f;
        public float unStickDistance = 1f;

        public float velocityLimit;
        public float maxJumpSpeed;
        public float jumpMultiplier;
        public float minimumRaycastDistance = 0.05f;
        public float defaultSlideFactor = 0.03f;
        public float defaultPrecision = 0.995f;

        private Vector3[] velocityHistory;
        private int velocityIndex;
        private Vector3 currentVelocity;
        private Vector3 denormalizedVelocityAverage;
        private bool jumpHandIsLeft;
        private Vector3 lastPosition;

        public Vector3 rightHandOffset;
        public Vector3 leftHandOffset;

        public LayerMask locomotionEnabledLayers;

        public bool wasLeftHandTouching;
        public bool wasRightHandTouching;

        public bool disableMovement = false;

        // CHUM: an arm that got bitten off reaches less far. Same meaning as maxArmLength, for one side.
        public float leftArmLength = 1.5f;
        public float rightArmLength = 1.5f;

        // CHUM: where the body hangs, relative to the head and its heading.
        public Vector3 bodyOffset = new Vector3(0, -0.24f, -0.06f);

        // CHUM: ground that moves. Each hand remembers which moving surface it is planted on and the body remembers which one it rides.
        // Every frame starts by carrying all of it along with the surface; after that the original code below runs as if the surface
        // were solid ground. While riding, the rigidbody's velocity and the velocity history are relative to the surface, so when you
        // let go you keep its speed on top of your own.
        private const float standDistance = 0.08f;
        private const float hoverMargin = 0.25f;
        private MovingSurface leftHandSurface, rightHandSurface, ridingSurface;
        private const float grip = 0.6f; // Unity's ordinary friction
        private Vector3 groundNormal = Vector3.up;
        private float groundGrip = grip;
        private Vector3 ridingVelocity;
        private MovingSurface hitSurface;
        private float hitSlip;
        private float looseUntil = -1f;
        private int followedInFrame = -1;

        /// <summary>CHUM: velocity in the world, whatever you are riding.</summary>
        public Vector3 Velocity { get { return playerRigidBody.linearVelocity + ridingVelocity; } }
        /// <summary>CHUM: the raft you are standing on or hanging from, or null.</summary>
        public MovingSurface RidingSurface { get { return ridingSurface; } }
        /// <summary>CHUM: true while the body itself rests on something.</summary>
        public bool IsStanding { get; private set; }
        /// <summary>CHUM: what a hand is planted on, or null for solid ground and empty air.</summary>
        public MovingSurface HandSurface(bool forLeftHand) { return forLeftHand ? leftHandSurface : rightHandSurface; }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
            }
            else
            {
                _instance = this;
            }
            InitializeValues();
        }

        public void InitializeValues()
        {
            playerRigidBody = GetComponent<Rigidbody>();
            velocityHistory = new Vector3[velocityHistorySize];
            lastLeftHandPosition = leftHandFollower.transform.position;
            lastRightHandPosition = rightHandFollower.transform.position;
            lastHeadPosition = headCollider.transform.position;
            velocityIndex = 0;
            lastPosition = transform.position;
        }

        private Vector3 CurrentLeftHandPosition()
        {
            float armLength = Mathf.Min(maxArmLength, leftArmLength); // CHUM
            if ((PositionWithOffset(leftHandTransform, leftHandOffset) - headCollider.transform.position).magnitude < armLength)
            {
                return PositionWithOffset(leftHandTransform, leftHandOffset);
            }
            else
            {
                return headCollider.transform.position + (PositionWithOffset(leftHandTransform, leftHandOffset) - headCollider.transform.position).normalized * armLength;
            }
        }

        private Vector3 CurrentRightHandPosition()
        {
            float armLength = Mathf.Min(maxArmLength, rightArmLength); // CHUM
            if ((PositionWithOffset(rightHandTransform, rightHandOffset) - headCollider.transform.position).magnitude < armLength)
            {
                return PositionWithOffset(rightHandTransform, rightHandOffset);
            }
            else
            {
                return headCollider.transform.position + (PositionWithOffset(rightHandTransform, rightHandOffset) - headCollider.transform.position).normalized * armLength;
            }
        }

        private Vector3 PositionWithOffset(Transform transformToModify, Vector3 offsetVector)
        {
            return transformToModify.position + transformToModify.rotation * offsetVector;
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f) return; // CHUM: a paused frame would divide by zero below and poison the velocity history
            FollowSurfaces(); // CHUM: does nothing when whoever moved the rafts already called it
            bool gripping = Time.time >= looseUntil; // CHUM: false for a moment after something knocked you off your hands

            bool leftHandColliding = false;
            bool rightHandColliding = false;
            Vector3 finalPosition;
            Vector3 rigidBodyMovement = Vector3.zero;
            Vector3 firstIterationLeftHand = Vector3.zero;
            Vector3 firstIterationRightHand = Vector3.zero;
            RaycastHit hitInfo;

            bodyCollider.transform.eulerAngles = new Vector3(0, headCollider.transform.eulerAngles.y, 0);
            // CHUM: hang the body straight down instead of letting it swing with the head, so looking at your hands does not drop you into the sand
            bodyCollider.transform.position = headCollider.transform.position + bodyCollider.transform.rotation * bodyOffset;

            //left hand

            Vector3 distanceTraveled = CurrentLeftHandPosition() - lastLeftHandPosition + Vector3.down * 2f * 9.8f * Time.deltaTime * Time.deltaTime;

            if (gripping && IterativeCollisionSphereCast(lastLeftHandPosition, minimumRaycastDistance, distanceTraveled, defaultPrecision, out finalPosition, true))
            {
                TakeHold(true); // CHUM
                if (hitSlip > defaultSlideFactor) lastLeftHandPosition = finalPosition; // CHUM: on blood the anchor slides along with the hand

                //this lets you stick to the position you touch, as long as you keep touching the surface this will be the zero point for that hand
                if (wasLeftHandTouching)
                {
                    firstIterationLeftHand = lastLeftHandPosition - CurrentLeftHandPosition();
                }
                else
                {
                    firstIterationLeftHand = finalPosition - CurrentLeftHandPosition();
                }
                playerRigidBody.linearVelocity = Vector3.zero;

                leftHandColliding = true;
            }

            //right hand

            distanceTraveled = CurrentRightHandPosition() - lastRightHandPosition + Vector3.down * 2f * 9.8f * Time.deltaTime * Time.deltaTime;

            if (gripping && IterativeCollisionSphereCast(lastRightHandPosition, minimumRaycastDistance, distanceTraveled, defaultPrecision, out finalPosition, true))
            {
                TakeHold(false); // CHUM
                if (hitSlip > defaultSlideFactor) lastRightHandPosition = finalPosition; // CHUM

                if (wasRightHandTouching)
                {
                    firstIterationRightHand = lastRightHandPosition - CurrentRightHandPosition();
                }
                else
                {
                    firstIterationRightHand = finalPosition - CurrentRightHandPosition();
                }

                playerRigidBody.linearVelocity = Vector3.zero;

                rightHandColliding = true;
            }

            //average or add

            if ((leftHandColliding || wasLeftHandTouching) && (rightHandColliding || wasRightHandTouching))
            {
                //this lets you grab stuff with both hands at the same time
                rigidBodyMovement = (firstIterationLeftHand + firstIterationRightHand) / 2;
            }
            else
            {
                rigidBodyMovement = firstIterationLeftHand + firstIterationRightHand;
            }

            //check valid head movement

            if (IterativeCollisionSphereCast(lastHeadPosition, headCollider.radius, headCollider.transform.position + rigidBodyMovement - lastHeadPosition, defaultPrecision, out finalPosition, false))
            {
                rigidBodyMovement = finalPosition - lastHeadPosition;
                //last check to make sure the head won't phase through geometry
                if (Physics.Raycast(lastHeadPosition, headCollider.transform.position - lastHeadPosition + rigidBodyMovement, out hitInfo, (headCollider.transform.position - lastHeadPosition + rigidBodyMovement).magnitude + headCollider.radius * defaultPrecision * 0.999f, locomotionEnabledLayers.value))
                {
                    rigidBodyMovement = lastHeadPosition - headCollider.transform.position;
                }
            }

            if (rigidBodyMovement != Vector3.zero)
            {
                transform.position = transform.position + rigidBodyMovement;
            }

            lastHeadPosition = headCollider.transform.position;

            //do final left hand position

            distanceTraveled = CurrentLeftHandPosition() - lastLeftHandPosition;

            if (IterativeCollisionSphereCast(lastLeftHandPosition, minimumRaycastDistance, distanceTraveled, defaultPrecision, out finalPosition, !((leftHandColliding || wasLeftHandTouching) && (rightHandColliding || wasRightHandTouching))))
            {
                lastLeftHandPosition = finalPosition;
                leftHandColliding = gripping; // CHUM: was "true"
                if (gripping) TakeHold(true); // CHUM
            }
            else
            {
                lastLeftHandPosition = CurrentLeftHandPosition();
            }

            //do final right hand position

            distanceTraveled = CurrentRightHandPosition() - lastRightHandPosition;

            if (IterativeCollisionSphereCast(lastRightHandPosition, minimumRaycastDistance, distanceTraveled, defaultPrecision, out finalPosition, !((leftHandColliding || wasLeftHandTouching) && (rightHandColliding || wasRightHandTouching))))
            {
                lastRightHandPosition = finalPosition;
                rightHandColliding = gripping; // CHUM: was "true"
                if (gripping) TakeHold(false); // CHUM
            }
            else
            {
                lastRightHandPosition = CurrentRightHandPosition();
            }

            StoreVelocities();

            if ((rightHandColliding || leftHandColliding) && !disableMovement)
            {
                if (denormalizedVelocityAverage.magnitude > velocityLimit)
                {
                    if (denormalizedVelocityAverage.magnitude * jumpMultiplier > maxJumpSpeed)
                    {
                        playerRigidBody.linearVelocity = denormalizedVelocityAverage.normalized * maxJumpSpeed;
                    }
                    else
                    {
                        playerRigidBody.linearVelocity = jumpMultiplier * denormalizedVelocityAverage;
                    }
                }
            }

            //check to see if left hand is stuck and we should unstick it

            if (leftHandColliding && (CurrentLeftHandPosition() - lastLeftHandPosition).magnitude > unStickDistance && !Physics.SphereCast(headCollider.transform.position, minimumRaycastDistance * defaultPrecision, CurrentLeftHandPosition() - headCollider.transform.position, out hitInfo, (CurrentLeftHandPosition() - headCollider.transform.position).magnitude - minimumRaycastDistance, locomotionEnabledLayers.value))
            {
                lastLeftHandPosition = CurrentLeftHandPosition();
                leftHandColliding = false;
            }

            //check to see if right hand is stuck and we should unstick it

            if (rightHandColliding && (CurrentRightHandPosition() - lastRightHandPosition).magnitude > unStickDistance && !Physics.SphereCast(headCollider.transform.position, minimumRaycastDistance * defaultPrecision, CurrentRightHandPosition() - headCollider.transform.position, out hitInfo, (CurrentRightHandPosition() - headCollider.transform.position).magnitude - minimumRaycastDistance, locomotionEnabledLayers.value))
            {
                lastRightHandPosition = CurrentRightHandPosition();
                rightHandColliding = false;
            }

            leftHandFollower.position = lastLeftHandPosition;
            rightHandFollower.position = lastRightHandPosition;

            wasLeftHandTouching = leftHandColliding;
            wasRightHandTouching = rightHandColliding;

            // CHUM: with both hands free you ride whatever your body rests on, or nothing at all in the air.
            if (!leftHandColliding) leftHandSurface = null;
            if (!rightHandColliding) rightHandSurface = null;
            MovingSurface underBody = SurfaceUnderBody();
            if (!leftHandColliding && !rightHandColliding) RideOn(underBody);
            Settle(!leftHandColliding && !rightHandColliding); // CHUM
        }

        private bool IterativeCollisionSphereCast(Vector3 startPosition, float sphereRadius, Vector3 movementVector, float precision, out Vector3 endPosition, bool singleHand)
        {
            RaycastHit hitInfo;
            Vector3 movementToProjectedAboveCollisionPlane;
            Surface gorillaSurface;
            float slipPercentage;
            //first spherecast from the starting position to the final position
            if (CollisionsSphereCast(startPosition, sphereRadius * precision, movementVector, precision, out endPosition, out hitInfo))
            {
                //if we hit a surface, do a bit of a slide. this makes it so if you grab with two hands you don't stick 100%, and if you're pushing along a surface while braced with your head, your hand will slide a bit

                //take the surface normal that we hit, then along that plane, do a spherecast to a position a small distance away to account for moving perpendicular to that surface
                Vector3 firstPosition = endPosition;
                gorillaSurface = hitInfo.collider.GetComponent<Surface>();
                // CHUM: a Surface with 0 slip (a deck nobody has bled on yet) behaves like any other ground
                slipPercentage = gorillaSurface != null && gorillaSurface.slipPercentage > 0f ? gorillaSurface.slipPercentage : (!singleHand ? defaultSlideFactor : 0.001f);
                hitSurface = MovingSurface.Of(hitInfo.collider); // CHUM
                hitSlip = slipPercentage; // CHUM
                movementToProjectedAboveCollisionPlane = Vector3.ProjectOnPlane(startPosition + movementVector - firstPosition, hitInfo.normal) * slipPercentage;
                if (CollisionsSphereCast(endPosition, sphereRadius, movementToProjectedAboveCollisionPlane, precision * precision, out endPosition, out hitInfo))
                {
                    //if we hit trying to move perpendicularly, stop there and our end position is the final spot we hit
                    return true;
                }
                //if not, try to move closer towards the true point to account for the fact that the movement along the normal of the hit could have moved you away from the surface
                else if (CollisionsSphereCast(movementToProjectedAboveCollisionPlane + firstPosition, sphereRadius, startPosition + movementVector - (movementToProjectedAboveCollisionPlane + firstPosition), precision * precision * precision, out endPosition, out hitInfo))
                {
                    //if we hit, then return the spot we hit
                    return true;
                }
                else
                {
                    //this shouldn't really happe, since this means that the sliding motion got you around some corner or something and let you get to your final point. back off because something strange happened, so just don't do the slide
                    endPosition = firstPosition;
                    return true;
                }
            }
            //as kind of a sanity check, try a smaller spherecast. this accounts for times when the original spherecast was already touching a surface so it didn't trigger correctly
            else if (CollisionsSphereCast(startPosition, sphereRadius * precision * 0.66f, movementVector.normalized * (movementVector.magnitude + sphereRadius * precision * 0.34f), precision * 0.66f, out endPosition, out hitInfo))
            {
                endPosition = startPosition;
                hitSurface = MovingSurface.Of(hitInfo.collider); // CHUM
                hitSlip = 0f; // CHUM
                return true;
            } else
            {
                endPosition = Vector3.zero;
                return false;
            }
        }

        private bool CollisionsSphereCast(Vector3 startPosition, float sphereRadius, Vector3 movementVector, float precision, out Vector3 finalPosition, out RaycastHit hitInfo)
        {
            //kind of like a souped up spherecast. includes checks to make sure that the sphere we're using, if it touches a surface, is pushed away the correct distance (the original sphereradius distance). since you might
            //be pushing into sharp corners, this might not always be valid, so that's what the extra checks are for

            //initial spherecase
            RaycastHit innerHit;
            if (Physics.SphereCast(startPosition, sphereRadius * precision, movementVector, out hitInfo, movementVector.magnitude + sphereRadius * (1 - precision), locomotionEnabledLayers.value))
            {
                //if we hit, we're trying to move to a position a sphereradius distance from the normal
                finalPosition = hitInfo.point + hitInfo.normal * sphereRadius;

                //check a spherecase from the original position to the intended final position
                if (Physics.SphereCast(startPosition, sphereRadius * precision * precision, finalPosition - startPosition, out innerHit, (finalPosition - startPosition).magnitude + sphereRadius * (1 - precision * precision), locomotionEnabledLayers.value))
                {
                    finalPosition = startPosition + (finalPosition - startPosition).normalized * Mathf.Max(0, hitInfo.distance - sphereRadius * (1f - precision * precision));
                    hitInfo = innerHit;
                }
                //bonus raycast check to make sure that something odd didn't happen with the spherecast. helps prevent clipping through geometry
                else if (Physics.Raycast(startPosition, finalPosition - startPosition, out innerHit, (finalPosition - startPosition).magnitude + sphereRadius * precision * precision * 0.999f, locomotionEnabledLayers.value))
                {
                    finalPosition = startPosition;
                    hitInfo = innerHit;
                    return true;
                }
                return true;
            }
            //anti-clipping through geometry check
            else if (Physics.Raycast(startPosition, movementVector, out hitInfo, movementVector.magnitude + sphereRadius * precision * 0.999f, locomotionEnabledLayers.value))
            {
                finalPosition = startPosition;
                return true;
            }
            else
            {
                finalPosition = Vector3.zero;
                return false;
            }
        }

        public bool IsHandTouching(bool forLeftHand)
        {
            if (forLeftHand)
            {
                return wasLeftHandTouching;
            }
            else
            {
                return wasRightHandTouching;
            }
        }

        public void Turn(float degrees)
        {
            transform.RotateAround(headCollider.transform.position, transform.up, degrees);
            // CHUM: with snap turning a free hand would sweep across half the room and catch on whatever is in between
            if (!wasLeftHandTouching) lastLeftHandPosition = TurnFreeHand(lastLeftHandPosition, degrees);
            if (!wasRightHandTouching) lastRightHandPosition = TurnFreeHand(lastRightHandPosition, degrees);
            denormalizedVelocityAverage = Quaternion.Euler(0, degrees, 0) * denormalizedVelocityAverage;
            for (int i = 0; i < velocityHistory.Length; i++)
            {
                velocityHistory[i] = Quaternion.Euler(0, degrees, 0) * velocityHistory[i];
            }
        }

        private void StoreVelocities()
        {
            velocityIndex = (velocityIndex + 1) % velocityHistorySize;
            Vector3 oldestVelocity = velocityHistory[velocityIndex];
            currentVelocity = (transform.position - lastPosition) / Time.deltaTime;
            denormalizedVelocityAverage += (currentVelocity - oldestVelocity) / (float)velocityHistorySize;
            velocityHistory[velocityIndex] = currentVelocity;
            lastPosition = transform.position;
        }

        // ------------------------------------------------------------------------------------------------ CHUM: everything below is new

        /// <summary>Puts the head at a point, looking along a heading, and forgets all motion. For respawning.</summary>
        public void Teleport(Vector3 headPosition, float headingDegrees)
        {
            Transform head = headCollider.transform;
            transform.RotateAround(head.position, Vector3.up, Mathf.DeltaAngle(head.eulerAngles.y, headingDegrees));
            transform.position += headPosition - head.position;
            ForgetMotion();
        }

        /// <summary>Call after moving the rig by hand (teleports, being carried in a monster's mouth).</summary>
        public void ForgetMotion()
        {
            ridingSurface = null; ridingVelocity = Vector3.zero;
            leftHandSurface = rightHandSurface = null;
            wasLeftHandTouching = wasRightHandTouching = false;
            IsStanding = false;
            if (!playerRigidBody.isKinematic) playerRigidBody.linearVelocity = Vector3.zero;
            lastLeftHandPosition = CurrentLeftHandPosition();
            lastRightHandPosition = CurrentRightHandPosition();
            leftHandFollower.position = lastLeftHandPosition;
            rightHandFollower.position = lastRightHandPosition;
            lastHeadPosition = headCollider.transform.position;
            lastPosition = transform.position;
            denormalizedVelocityAverage = Vector3.zero;
            for (int i = 0; i < velocityHistory.Length; i++) velocityHistory[i] = Vector3.zero;
        }

        /// <summary>Knocks the player about: a monster's tail, an explosion. For looseSeconds the hands cannot hold on.</summary>
        public void Shove(Vector3 velocityChange, float looseSeconds = 0.15f)
        {
            playerRigidBody.linearVelocity += velocityChange;
            if (looseSeconds > 0f) looseUntil = Mathf.Max(looseUntil, Time.time + looseSeconds);
        }

        // Ordinary ground is the "surface" null, so a hand on the beach also stops you from drifting off with a raft.
        private void TakeHold(bool left)
        {
            bool otherHandDecides;
            if (left)
            {
                leftHandSurface = hitSurface;
                otherHandDecides = wasRightHandTouching && ReferenceEquals(rightHandSurface, ridingSurface);
            }
            else
            {
                rightHandSurface = hitSurface;
                otherHandDecides = wasLeftHandTouching && ReferenceEquals(leftHandSurface, ridingSurface);
            }
            if (!otherHandDecides) RideOn(hitSurface);
        }

        private void RideOn(MovingSurface next)
        {
            if (ReferenceEquals(next, ridingSurface)) return;
            Vector3 before = ridingVelocity;
            ridingSurface = next;
            ridingVelocity = next != null ? next.VelocityAt(headCollider.transform.position) : Vector3.zero;

            // Same motion, seen from the new surface.
            Vector3 shift = before - ridingVelocity;
            playerRigidBody.linearVelocity += shift;
            denormalizedVelocityAverage += shift;
            for (int i = 0; i < velocityHistory.Length; i++) velocityHistory[i] += shift;
            lastPosition -= shift * Time.deltaTime;
        }

        private static bool Gone(MovingSurface surface) { return !ReferenceEquals(surface, null) && (surface == null || !surface.isActiveAndEnabled); }

        /// <summary>Moves the player along with the raft. Call it once a frame, after the rafts have moved and before the physics step, so
        /// that the step never sees a deck that has moved without the player on it. The rigidbody must not be interpolated: an
        /// interpolated transform lags behind the physics position, and moving it here would throw that difference away every frame.</summary>
        public void FollowSurfaces()
        {
            if (followedInFrame == Time.frameCount) return;
            followedInFrame = Time.frameCount;

            if (Gone(leftHandSurface)) leftHandSurface = null;
            if (Gone(rightHandSurface)) rightHandSurface = null;
            if (Gone(ridingSurface)) RideOn(null);

            if (ridingSurface != null)
            {
                // The point that must not slip: between the planted hands, else under the body.
                bool left = wasLeftHandTouching && ReferenceEquals(leftHandSurface, ridingSurface);
                bool right = wasRightHandTouching && ReferenceEquals(rightHandSurface, ridingSurface);
                Vector3 pivot = left && right ? (lastLeftHandPosition + lastRightHandPosition) / 2f
                    : left ? lastLeftHandPosition : right ? lastRightHandPosition
                    : headCollider.transform.position + Vector3.up * (bodyOffset.y - bodyCollider.height / 2f);
                Vector3 carried = ridingSurface.Carry(pivot);
                // Only the heading turns with the raft. Pitch and roll move you but never tilt your view.
                Quaternion turn = Quaternion.Euler(0f, ridingSurface.YawStep, 0f);
                transform.SetPositionAndRotation(carried + turn * (transform.position - pivot), turn * transform.rotation);
                lastPosition = carried + turn * (lastPosition - pivot);
                lastHeadPosition = carried + turn * (lastHeadPosition - pivot);
                playerRigidBody.linearVelocity = turn * playerRigidBody.linearVelocity;
                denormalizedVelocityAverage = turn * denormalizedVelocityAverage;
                for (int i = 0; i < velocityHistory.Length; i++) velocityHistory[i] = turn * velocityHistory[i];
                ridingVelocity = ridingSurface.VelocityAt(headCollider.transform.position);
            }

            lastLeftHandPosition = FollowHand(lastLeftHandPosition, wasLeftHandTouching, leftHandSurface);
            lastRightHandPosition = FollowHand(lastRightHandPosition, wasRightHandTouching, rightHandSurface);
        }

        // A free hand near a raft moves with it too. Otherwise a deck that rises on a wave could pass through the hand between two frames.
        private Vector3 FollowHand(Vector3 hand, bool touching, MovingSurface plantedOn)
        {
            if (touching) return plantedOn != null ? plantedOn.Carry(hand) : hand;
            MovingSurface near = MovingSurface.Near(hand, hoverMargin);
            if (near == null) near = ridingSurface;
            return near != null ? near.Carry(hand) : hand;
        }

        /// <summary>The original body rubs against everything with Unity's ordinary friction. Here the colliders are slick, so that the edge of a raft
        /// never catches you on the way out of the water, and only what you stand on holds you, just as much as it always did: you stay put on
        /// a sloping beach or a rocking deck with both hands busy, and a sailing raft you land on takes you along.</summary>
        private void Settle(bool handsFree)
        {
            if (!handsFree || !IsStanding || !playerRigidBody.useGravity || Time.time < looseUntil) return;
            Vector3 velocity = playerRigidBody.linearVelocity, along = Vector3.ProjectOnPlane(velocity, groundNormal);
            if (Vector3.Dot(velocity, groundNormal) > 0.3f) return; // on the way up
            Vector3 pull = Vector3.ProjectOnPlane(Physics.gravity, groundNormal) * Time.deltaTime; // what the slope adds in the coming physics step
            float hold = groundGrip * -Vector3.Dot(Physics.gravity, groundNormal) * Time.deltaTime; // the most that friction can take away until then
            playerRigidBody.linearVelocity = velocity - along - pull + Vector3.MoveTowards(along + pull, Vector3.zero, Mathf.Max(0f, hold));
        }

        private MovingSurface SurfaceUnderBody()
        {
            float radius = bodyCollider.radius * 0.9f;
            IsStanding = Physics.SphereCast(bodyCollider.transform.position, radius, Vector3.down, out RaycastHit hit, bodyCollider.height / 2f - radius + standDistance, locomotionEnabledLayers.value);
            groundNormal = IsStanding ? hit.normal : Vector3.up;
            Surface surface = IsStanding ? hit.collider.GetComponent<Surface>() : null;
            groundGrip = surface != null ? grip * (1f - Mathf.Clamp01(surface.slipPercentage)) : grip;
            return IsStanding ? MovingSurface.Of(hit.collider) : null;
        }

        private Vector3 TurnFreeHand(Vector3 hand, float degrees)
        {
            Vector3 head = headCollider.transform.position;
            Vector3 arm = Quaternion.AngleAxis(degrees, transform.up) * (hand - head);
            bool blocked = Physics.SphereCast(head, minimumRaycastDistance * defaultPrecision, arm, out _, arm.magnitude, locomotionEnabledLayers.value);
            return blocked ? hand : head + arm;
        }
    }
}