using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public enum RigidbodyInterpolation { None, Interpolate, Extrapolate }
    public enum CollisionDetectionMode { Discrete, Continuous, ContinuousDynamic, ContinuousSpeculative }
    [Flags] public enum RigidbodyConstraints { None = 0, FreezeRotation = 112, FreezeAll = 126 }
    public enum ForceMode { Force, Impulse = 1, VelocityChange = 2, Acceleration = 5 }
    public enum SimulationMode { FixedUpdate, Update, Script }
    public enum QueryTriggerInteraction { UseGlobal, Ignore, Collide }

    public class PhysicsMaterial : Object { public float dynamicFriction = 0.6f, staticFriction = 0.6f, bounciness; public PhysicsMaterialCombine frictionCombine, bounceCombine; public PhysicsMaterial() { } public PhysicsMaterial(string n) { name = n; } }
    public enum PhysicsMaterialCombine { Average, Multiply, Minimum, Maximum }

    public struct LayerMask
    {
        public int value; public static implicit operator int(LayerMask m) => m.value; public static implicit operator LayerMask(int v) => new LayerMask { value = v };
        static readonly string[] names = new string[32];
        public static string LayerToName(int l) => names[l] ?? "";
        public static int NameToLayer(string n) => Array.IndexOf(names, n);
    }

    public struct RaycastHit
    {
        public Vector3 point, normal; public float distance; public Collider collider;
        public Rigidbody rigidbody => collider == null ? null : collider.attachedRigidbody;
        public Transform transform => rigidbody != null ? rigidbody.transform : collider == null ? null : collider.transform;
        public Vector2 textureCoord => default;
    }

    public class Collision { public Collider collider; public Rigidbody rigidbody; public Vector3 relativeVelocity; public GameObject gameObject => rigidbody != null ? rigidbody.gameObject : collider.gameObject; }

    public abstract class Collider : Component
    {
        public bool enabled { get; set; } = true;
        public bool isTrigger { get; set; }
        public PhysicsMaterial sharedMaterial { get; set; }
        public PhysicsMaterial material { get => sharedMaterial; set => sharedMaterial = value; }
        public Rigidbody attachedRigidbody => gameObject.GetComponentInParent<Rigidbody>();
        internal override void OnAdded() => Physics.Colliders.Add(this);
        internal override void OnRemoved() => Physics.Colliders.Remove(this);
        /// <summary>Signed distance from a world point to the surface, and the way out.</summary>
        internal abstract float Distance(Vector3 p, out Vector3 normal);
        public virtual Bounds bounds => new Bounds(transform.position, Vector3.one);
        public Vector3 ClosestPoint(Vector3 p) { float d = Distance(p, out var n); return d <= 0 ? p : p - n * d; }
        internal bool Live => !destroyed && enabled && gameObject.activeInHierarchy;
        public bool Raycast(Ray ray, out RaycastHit hit, float max) => Physics.CastOne(this, ray.origin, 0, ray.direction, max, out hit);
    }

    public class SphereCollider : Collider
    {
        public Vector3 center; public float radius = 0.5f;
        internal override float Distance(Vector3 p, out Vector3 n)
        {
            var s = transform.lossyScale; float r = radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)); var d = p - transform.TransformPoint(center); float m = d.magnitude;
            n = m > 1e-7f ? d / m : Vector3.up; return m - r;
        }
        public override Bounds bounds => new Bounds(transform.TransformPoint(center), Vector3.one * radius * 2 * transform.lossyScale.x);
    }

    public class CapsuleCollider : Collider
    {
        public Vector3 center; public float radius = 0.5f, height = 1; public int direction = 1;
        internal void Segment(out Vector3 a, out Vector3 b, out float r)
        {
            var s = transform.lossyScale; float along = Mathf.Abs(s[direction]), across = 0; for (int i = 0; i < 3; i++) if (i != direction) across = Mathf.Max(across, Mathf.Abs(s[i]));
            r = radius * across; float half = Mathf.Max(0, height * along / 2 - r); var axis = Vector3.zero; axis[direction] = 1; var w = transform.rotation * axis; var c = transform.TransformPoint(center); a = c - w * half; b = c + w * half;
        }
        internal override float Distance(Vector3 p, out Vector3 n)
        {
            Segment(out var a, out var b, out float r); var ab = b - a; float t = ab.sqrMagnitude < 1e-10f ? 0 : Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude); var d = p - (a + ab * t); float m = d.magnitude;
            n = m > 1e-7f ? d / m : Vector3.right; return m - r;
        }
        public override Bounds bounds { get { Segment(out var a, out var b, out float r); var x = new Bounds(a, Vector3.zero); x.Encapsulate(b); x.Expand(r * 2); return x; } }
    }

    public class BoxCollider : Collider
    {
        public Vector3 center, size = Vector3.one;
        internal override float Distance(Vector3 p, out Vector3 n)
        {
            var s = transform.lossyScale; var h = new Vector3(Mathf.Abs(size.x * s.x), Mathf.Abs(size.y * s.y), Mathf.Abs(size.z * s.z)) / 2; var rot = transform.rotation;
            var l = Quaternion.Inverse(rot) * (p - transform.TransformPoint(center)); var q = new Vector3(Mathf.Abs(l.x), Mathf.Abs(l.y), Mathf.Abs(l.z)) - h;
            var o = Vector3.Max(q, Vector3.zero); float m = o.magnitude; Vector3 g; float d;
            if (m > 1e-7f) { d = m; g = o / m; }
            else { d = Mathf.Max(q.x, q.y, q.z); g = q.x == d ? Vector3.right : q.y == d ? Vector3.up : Vector3.forward; }
            g = new Vector3(g.x * Mathf.Sign(l.x), g.y * Mathf.Sign(l.y), g.z * Mathf.Sign(l.z)); n = rot * g; return d;
        }
        public override Bounds bounds { get { var c = transform.TransformPoint(center); var b = new Bounds(c, Vector3.zero); for (int i = 0; i < 8; i++) b.Encapsulate(transform.TransformPoint(center + new Vector3((i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2) - 0.5f).Scaled(size))); return b; } }
    }

    static class VectorExtra { public static Vector3 Scaled(this Vector3 a, Vector3 b) => Vector3.Scale(a, b); }

    [Flags] public enum MeshColliderCookingOptions { None = 0, CookForFasterSimulation = 2, EnableMeshCleaning = 4, WeldColocatedVertices = 8, UseFastMidphase = 16 }
    public class MeshCollider : Collider
    {
        public bool convex; public Mesh sharedMesh; public MeshColliderCookingOptions cookingOptions;
        internal override float Distance(Vector3 p, out Vector3 n)
        {
            n = Vector3.up; if (sharedMesh == null) return 1e6f; var v = sharedMesh.vertices; var t = sharedMesh.triangles; float best = 1e6f;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = transform.TransformPoint(v[t[i]]), b = transform.TransformPoint(v[t[i + 1]]), c = transform.TransformPoint(v[t[i + 2]]); var q = Closest(p, a, b, c); var d = p - q; float m = d.magnitude;
                if (m < best) { best = m; n = m > 1e-6f ? d / m : Vector3.Cross(b - a, c - a).normalized; }
            }
            return best;
        }
        static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a; float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap); if (d1 <= 0 && d2 <= 0) return a;
            var bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp); if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2; if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            var cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp); if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6; if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4; if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
            float k = 1 / (va + vb + vc); return a + ab * (vb * k) + ac * (vc * k);
        }
    }

    /// <summary>Test helper: ground given by a height function.</summary>
    public class HeightCollider : Collider
    {
        public Func<float, float, float> Height = (x, z) => 0;
        internal override float Distance(Vector3 p, out Vector3 n)
        {
            const float e = 0.05f; float h = Height(p.x, p.z); n = new Vector3(Height(p.x - e, p.z) - Height(p.x + e, p.z), 2 * e, Height(p.x, p.z - e) - Height(p.x, p.z + e)).normalized; return (p.y - h) * n.y;
        }
        public override Bounds bounds => new Bounds(Vector3.zero, Vector3.one * 4000);
    }

    public class Rigidbody : Component
    {
        public float mass = 1; public bool useGravity = true; public bool isKinematic { get; set; }
        public float linearDamping { get; set; } public float angularDamping { get; set; } = 0.05f;
        public RigidbodyInterpolation interpolation { get; set; }
        public CollisionDetectionMode collisionDetectionMode { get; set; }
        public RigidbodyConstraints constraints { get; set; }
        public bool freezeRotation { get => constraints == RigidbodyConstraints.FreezeRotation; set => constraints = value ? RigidbodyConstraints.FreezeRotation : RigidbodyConstraints.None; }
        public bool detectCollisions { get; set; } = true;
        Vector3 v;
        public Vector3 linearVelocity
        {
            get => v;
            set { if (!float.IsFinite(value.sqrMagnitude)) throw new InvalidOperationException("Rigidbody.linearVelocity assign attempt is not valid: " + value); if (isKinematic) { Debug.LogWarning("Setting linear velocity of a kinematic body is not supported."); return; } v = value; }
        }
        public Vector3 velocity { get => linearVelocity; set => linearVelocity = value; } // the old name, for the untouched original
        public Vector3 angularVelocity { get; set; }
        internal Vector3 body, before; internal Quaternion bodyRot = Quaternion.identity; internal int seen = -1; Vector3 pending; internal bool fresh;
        public Vector3 position { get { Sync(); return body; } set { body = before = value; transform.PhysicsWrite(value, transform.rotation); seen = transform.DeepVersion; } }
        public Quaternion rotation { get { Sync(); return bodyRot; } set { bodyRot = value; transform.PhysicsWrite(transform.position, value); seen = transform.DeepVersion; } }
        public void AddForce(Vector3 f, ForceMode m = ForceMode.Force)
        {
            if (!float.IsFinite(f.sqrMagnitude)) throw new InvalidOperationException("AddForce assign attempt is not valid: " + f);
            pending += m == ForceMode.VelocityChange ? f : m == ForceMode.Impulse ? f / mass : m == ForceMode.Acceleration ? f * Time.fixedDeltaTime : f / mass * Time.fixedDeltaTime;
        }
        public void MovePosition(Vector3 p) { body = p; transform.PhysicsWrite(p, transform.rotation); seen = transform.DeepVersion; }
        public void MoveRotation(Quaternion r) { bodyRot = r; transform.PhysicsWrite(transform.position, r); seen = transform.DeepVersion; }
        public void WakeUp() { } public void Sleep() { }
        internal override void OnAdded() { Physics.Bodies.Add(this); body = before = transform.position; bodyRot = transform.rotation; seen = transform.DeepVersion; }
        internal override void OnRemoved() => Physics.Bodies.Remove(this);
        // Anything that moved the transform wins over the simulated position, exactly as in Unity.
        internal void Sync() { int d = transform.DeepVersion; if (d != seen) { body = before = transform.position; bodyRot = transform.rotation; seen = d; } }
        internal void TakeForces() { v += pending; pending = Vector3.zero; }
        internal void SetV(Vector3 nv) => v = nv;
    }

    public static class Physics
    {
        public static readonly List<Collider> Colliders = new List<Collider>();
        public static readonly List<Rigidbody> Bodies = new List<Rigidbody>();
        static readonly bool[,] ignore = new bool[32, 32];
        public static Vector3 gravity = new Vector3(0, -9.81f, 0);
        public static bool autoSyncTransforms { get; set; }
        public static SimulationMode simulationMode { get; set; }
        public static void Simulate(float step) { if (simulationMode != SimulationMode.Script) { Debug.LogError("Physics.Simulate(...) was called but simulationMode is not set to Script"); return; } Step(step); foreach (var b in Bodies) if (!b.isKinematic) b.transform.PhysicsWrite(b.body, b.bodyRot); }
        public static bool queriesHitTriggers { get; set; } = true;
        public static bool queriesHitBackfaces { get; set; }
        public static bool reuseCollisionCallbacks { get; set; }
        public static float defaultContactOffset { get; set; } = 0.01f;
        public static int defaultSolverIterations { get; set; } = 6;
        public const int DefaultRaycastLayers = -5, AllLayers = -1;
        public static int SyncCount;
        internal static void Reset() { simulationMode = SimulationMode.FixedUpdate; Colliders.Clear(); Bodies.Clear(); Array.Clear(ignore, 0, ignore.Length); gravity = new Vector3(0, -9.81f, 0); }
        public static void SyncTransforms() { SyncCount++; foreach (var b in Bodies) b.Sync(); }
        public static void IgnoreLayerCollision(int a, int b, bool v = true) { ignore[a, b] = ignore[b, a] = v; }
        public static bool GetIgnoreLayerCollision(int a, int b) => ignore[a, b];

        internal static bool CastOne(Collider c, Vector3 o, float r, Vector3 dir, float max, out RaycastHit hit)
        {
            hit = default; float t = 0; if (c.Distance(o, out _) <= r + 1e-6f) return false; // Unity ignores what the cast starts inside
            for (int i = 0; i < 96 && t <= max; i++)
            {
                float d = c.Distance(o + dir * t, out var n) - r;
                if (d < 2e-5f) { var p = o + dir * t - n * r; hit = new RaycastHit { collider = c, distance = t, normal = n, point = p }; return true; }
                t += Mathf.Max(d, 1e-5f);
            }
            return false;
        }

        static bool Wanted(Collider c, int mask, QueryTriggerInteraction q) => c.Live && (mask & 1 << c.gameObject.layer) != 0 && (!c.isTrigger || (q == QueryTriggerInteraction.UseGlobal ? queriesHitTriggers : q == QueryTriggerInteraction.Collide));

        public static bool SphereCast(Vector3 origin, float radius, Vector3 direction, out RaycastHit hit, float max = Mathf.Infinity, int mask = DefaultRaycastLayers, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal)
        {
            hit = default; float m = direction.magnitude; if (!(m > 1e-15f) || max < 0) return false; direction /= m; bool any = false; max = Mathf.Min(max, 2000);
            foreach (var c in Colliders) if (Wanted(c, mask, q) && CastOne(c, origin, radius, direction, any ? hit.distance : max, out var h) && (!any || h.distance < hit.distance)) { hit = h; any = true; }
            return any;
        }
        public static bool Raycast(Vector3 o, Vector3 d, out RaycastHit hit, float max = Mathf.Infinity, int mask = DefaultRaycastLayers, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal) => SphereCast(o, 0, d, out hit, max, mask, q);
        public static bool Raycast(Ray r, out RaycastHit hit, float max = Mathf.Infinity, int mask = DefaultRaycastLayers, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal) => SphereCast(r.origin, 0, r.direction, out hit, max, mask, q);
        public static bool Raycast(Vector3 o, Vector3 d, float max = Mathf.Infinity, int mask = DefaultRaycastLayers, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal) => SphereCast(o, 0, d, out _, max, mask, q);
        public static bool Linecast(Vector3 a, Vector3 b, out RaycastHit hit, int mask = DefaultRaycastLayers) => SphereCast(a, 0, b - a, out hit, (b - a).magnitude, mask);
        public static bool Linecast(Vector3 a, Vector3 b, int mask = DefaultRaycastLayers) => SphereCast(a, 0, b - a, out _, (b - a).magnitude, mask);
        public static int SphereCastNonAlloc(Vector3 o, float r, Vector3 d, RaycastHit[] results, float max = Mathf.Infinity, int mask = DefaultRaycastLayers, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal)
        {
            int n = 0; float m = d.magnitude; if (m < 1e-9f) return 0; d /= m; max = Mathf.Min(max, 2000);
            foreach (var c in Colliders) if (n < results.Length && Wanted(c, mask, q)) { if (c.Distance(o, out _) <= r) results[n++] = new RaycastHit { collider = c, normal = -d, point = Vector3.zero }; else if (CastOne(c, o, r, d, max, out var h)) results[n++] = h; }
            return n;
        }
        public static int RaycastNonAlloc(Vector3 o, Vector3 d, RaycastHit[] results, float max = Mathf.Infinity, int mask = DefaultRaycastLayers, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal) => SphereCastNonAlloc(o, 0, d, results, max, mask, q);
        public static int OverlapSphereNonAlloc(Vector3 p, float r, Collider[] results, int mask = AllLayers, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal)
        {
            int n = 0; foreach (var c in Colliders) if (n < results.Length && Wanted(c, mask, q) && c.Distance(p, out _) <= r) results[n++] = c; return n;
        }
        public static bool CheckSphere(Vector3 p, float r, int mask = DefaultRaycastLayers, QueryTriggerInteraction q = QueryTriggerInteraction.UseGlobal) { foreach (var c in Colliders) if (Wanted(c, mask, q) && c.Distance(p, out _) <= r) return true; return false; }

        // One step of a very plain solver: enough to stand, slide, fall and be pushed out of things.
        internal static void Step(float dt)
        {
            foreach (var b in Bodies)
            {
                b.Sync(); if (b.isKinematic || !b.gameObject.activeInHierarchy) continue;
                b.before = b.body; b.TakeForces(); var v = b.linearVelocity; if (b.useGravity) v += gravity * dt; v *= Mathf.Max(0, 1 - b.linearDamping * dt); b.SetV(v);
                int sub = Mathf.Clamp(Mathf.CeilToInt(v.magnitude * dt / 0.05f), 1, 12);
                for (int s = 0; s < sub; s++) { b.body += b.linearVelocity * (dt / sub); b.transform.PhysicsWrite(b.body, b.bodyRot); Resolve(b); }
                b.seen = b.transform.DeepVersion;
            }
        }

        // Of two materials the stronger rule counts: average, minimum, multiply, maximum, in that order.
        static float Friction(PhysicsMaterial a, PhysicsMaterial b)
        {
            float x = a?.dynamicFriction ?? 0.6f, y = b?.dynamicFriction ?? 0.6f; int Rank(PhysicsMaterial m) => m == null ? 0 : m.frictionCombine == PhysicsMaterialCombine.Minimum ? 1 : m.frictionCombine == PhysicsMaterialCombine.Multiply ? 2 : m.frictionCombine == PhysicsMaterialCombine.Maximum ? 3 : 0;
            switch (Math.Max(Rank(a), Rank(b))) { case 1: return Mathf.Min(x, y); case 2: return x * y; case 3: return Mathf.Max(x, y); default: return (x + y) / 2; }
        }

        static void Resolve(Rigidbody b)
        {
            var mine = b.gameObject.GetComponentsInChildren<Collider>();
            for (int it = 0; it < 4; it++)
            {
                bool any = false;
                foreach (var c in mine)
                {
                    if (!c.Live || c.isTrigger) continue; Vector3 a, e; float r;
                    if (c is SphereCollider sc) { a = e = sc.transform.TransformPoint(sc.center); r = sc.radius; } else if (c is CapsuleCollider cc) cc.Segment(out a, out e, out r); else continue;
                    foreach (var o in Colliders)
                    {
                        if (!o.Live || o.isTrigger || ignore[c.gameObject.layer, o.gameObject.layer] || ReferenceEquals(o.attachedRigidbody, b)) continue;
                        float best = float.MaxValue; Vector3 bn = Vector3.up;
                        for (int i = 0; i <= 4; i++) { float d = o.Distance(Vector3.Lerp(a, e, i / 4f), out var n) - r; if (d < best) { best = d; bn = n; } }
                        if (best >= 0) continue;
                        any = true; b.body += bn * Mathf.Min(-best, 0.2f); b.transform.PhysicsWrite(b.body, b.bodyRot); var v = b.linearVelocity; float vn = Vector3.Dot(v, bn);
                        if (vn < 0)
                        {
                            v -= bn * vn; float mu = Friction(o.sharedMaterial, c.sharedMaterial); float vt = v.magnitude;
                            v = vt > 1e-6f ? v * Mathf.Max(0, 1 + mu * vn / vt) : v; b.SetV(v);
                        }
                        if (c is SphereCollider s2) a = e = s2.transform.TransformPoint(s2.center); else ((CapsuleCollider)c).Segment(out a, out e, out r);
                    }
                }
                if (!any) break;
            }
        }

        // Unity draws an interpolated body between its last two physics positions, and setting the transform afterwards writes that older position back.
        internal static void Interpolate(float alpha)
        {
            if (simulationMode == SimulationMode.Script) return;
            foreach (var b in Bodies)
            {
                if (b.isKinematic || b.transform.DeepVersion != b.seen) continue;
                b.transform.PhysicsWrite(b.interpolation == RigidbodyInterpolation.Interpolate ? Vector3.Lerp(b.before, b.body, Mathf.Clamp01(alpha)) : b.body, b.bodyRot);
            }
        }
    }
}
