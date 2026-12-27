using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Class)] public class DefaultExecutionOrder : Attribute { public int order; public DefaultExecutionOrder(int order) { this.order = order; } }
    [AttributeUsage(AttributeTargets.Class)] public class DisallowMultipleComponent : Attribute { }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)] public class RequireComponent : Attribute { public RequireComponent(Type t) { } }
    [AttributeUsage(AttributeTargets.Class)] public class AddComponentMenu : Attribute { public AddComponentMenu(string s) { } }
    [AttributeUsage(AttributeTargets.Field)] public class SerializeField : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public class HideInInspector : Attribute { }
    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }
    [AttributeUsage(AttributeTargets.Method)] public class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeLoadType loadType; public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t = RuntimeInitializeLoadType.AfterSceneLoad) { loadType = t; } }

    [Flags] public enum HideFlags { None = 0, HideInHierarchy = 1, DontSave = 52, HideAndDontSave = 61 }

    public class Object
    {
        static int nextId = 1;
        readonly int id = nextId++;
        internal bool destroyed;
        string objectName = "";
        public virtual string name { get => objectName; set => objectName = value; }
        public HideFlags hideFlags { get; set; }
        public int GetInstanceID() => id;
        public static bool operator ==(Object a, Object b)
        {
            bool an = a is null || a.destroyed, bn = b is null || b.destroyed;
            return an || bn ? an && bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) => !(a == b);
        public static implicit operator bool(Object o) => o != null;
        public override bool Equals(object o) => ReferenceEquals(this, o);
        public override int GetHashCode() => id;
        public static void Destroy(Object o, float delay = 0) { if (o != null) Engine.DestroyLater(o, delay); }
        public static void DestroyImmediate(Object o) { if (o != null) Engine.DestroyNow(o); }
        public static void DontDestroyOnLoad(Object o) { }
        public static T FindFirstObjectByType<T>() where T : Object => Engine.Behaviours.OfType<T>().FirstOrDefault(o => o != null);
        public static T FindAnyObjectByType<T>() where T : Object => FindFirstObjectByType<T>();
        public static T Instantiate<T>(T original) where T : Object => (T)Clone(original);
        public static GameObject Instantiate(GameObject original, Transform parent, bool worldPositionStays) { var g = (GameObject)Clone(original); g.transform.SetParent(parent, worldPositionStays); return g; }
        static Object Clone(Object o)
        {
            if (o == null) throw new ArgumentException("The Object you want to instantiate is null.");
            if (o is GameObject g)
            {
                var c = new GameObject(g.name + "(Clone)") { layer = g.layer };
                c.transform.localPosition = g.transform.localPosition; c.transform.localRotation = g.transform.localRotation; c.transform.localScale = g.transform.localScale;
                foreach (var t in g.transform.children) { var k = (GameObject)Clone(t.gameObject); k.name = t.name; k.transform.SetParent(c.transform, false); }
                return c;
            }
            return (Object)o.MemberwiseClone();
        }
        public override string ToString() => $"{name} ({GetType().Name})";
    }

    public class ScriptableObject : Object { public static T CreateInstance<T>() where T : ScriptableObject, new() => new T(); }

    public class Component : Object
    {
        public GameObject gameObject { get; internal set; }
        public Transform transform => gameObject.transform;
        public override string name { get => gameObject.name; set => gameObject.name = value; }
        public string tag { get => gameObject.tag; set => gameObject.tag = value; }
        public bool CompareTag(string t) => gameObject.tag == t;
        public T GetComponent<T>() => gameObject.GetComponent<T>();
        public bool TryGetComponent<T>(out T c) => gameObject.TryGetComponent(out c);
        public T GetComponentInParent<T>() => gameObject.GetComponentInParent<T>();
        public T GetComponentInChildren<T>() => gameObject.GetComponentInChildren<T>();
        public T GetComponentInChildren<T>(bool includeInactive) => gameObject.GetComponentInChildren<T>(includeInactive);
        public T[] GetComponentsInChildren<T>() => gameObject.GetComponentsInChildren<T>();
        public T[] GetComponentsInChildren<T>(bool includeInactive) => gameObject.GetComponentsInChildren<T>(includeInactive);
        internal virtual void OnAdded() { }
        internal virtual void OnRemoved() { }
    }

    public class Behaviour : Component
    {
        bool on = true;
        public bool enabled { get => on; set { if (on == value) return; on = value; Engine.RefreshActive(this); } }
        public bool isActiveAndEnabled => !destroyed && on && gameObject.activeInHierarchy;
    }

    public class MonoBehaviour : Behaviour
    {
        internal bool awoken, started, live;
        public Coroutine StartCoroutine(IEnumerator routine) => Engine.StartCoroutine(this, routine);
        public void StopAllCoroutines() => Engine.StopCoroutines(this);
        public static void print(object o) => Debug.Log(o);
    }

    public class YieldInstruction { }
    public class Coroutine : YieldInstruction { internal MonoBehaviour owner; internal IEnumerator routine; internal float wakeAt; internal bool done; }
    public class WaitForSeconds : YieldInstruction { internal float seconds; public WaitForSeconds(float s) { seconds = s; } }
    public class WaitForEndOfFrame : YieldInstruction { }

    public sealed class GameObject : Object
    {
        internal readonly List<Component> components = new List<Component>();
        public Transform transform { get; }
        public int layer { get; set; }
        public string tag { get; set; } = "Untagged";
        bool self = true;
        public GameObject() : this("New Game Object") { }
        public GameObject(string name) { this.name = name; transform = new Transform { gameObject = this }; components.Add(transform); Engine.Roots.Add(transform); }
        public GameObject(string name, params Type[] types) : this(name) { foreach (var t in types) AddComponent(t); }
        public bool activeSelf => self;
        public bool activeInHierarchy { get { for (var t = transform; !(t is null); t = t.parentRaw) if (!t.gameObject.self) return false; return !destroyed; } }
        public void SetActive(bool v) { if (self == v) return; self = v; Engine.RefreshTree(transform); }
        public T AddComponent<T>() where T : Component => (T)AddComponent(typeof(T));
        public Component AddComponent(Type t)
        {
            if (destroyed) throw new MissingReferenceException($"The object of type GameObject '{name}' has been destroyed but you are still trying to access it.");
            if (typeof(Renderer).IsAssignableFrom(t) && components.Any(c => c is Renderer && !c.destroyed)) { Debug.LogError($"Can't add component '{t.Name}' to {name} because it conflicts with an existing Renderer"); return null; }
            if ((t == typeof(Rigidbody) || t == typeof(MeshFilter) || t == typeof(Camera)) && components.Any(c => c.GetType() == t && !c.destroyed)) { Debug.LogError($"Can't add component '{t.Name}' to {name} because such a component is already added"); return null; }
            var c = (Component)Activator.CreateInstance(t, true); c.gameObject = this; components.Add(c); c.OnAdded();
            if (c is Behaviour b) Engine.Register(b);
            return c;
        }
        public T GetComponent<T>() { for (int i = 0; i < components.Count; i++) if (components[i] is T t && !components[i].destroyed) return t; return default; }
        public Component GetComponent(Type t) => components.FirstOrDefault(c => t.IsInstanceOfType(c) && !c.destroyed);
        public bool TryGetComponent<T>(out T c) { c = GetComponent<T>(); return c != null; }
        public T GetComponentInParent<T>() { for (var t = transform; !(t is null); t = t.parentRaw) { var c = t.gameObject.GetComponent<T>(); if (c != null) return c; } return default; }
        public T GetComponentInChildren<T>(bool includeInactive = false) { var l = GetComponentsInChildren<T>(includeInactive); return l.Length > 0 ? l[0] : default; }
        public T[] GetComponentsInChildren<T>(bool includeInactive = false)
        {
            var l = new List<T>();
            void Walk(Transform t) { if (!includeInactive && !t.gameObject.activeSelf) return; foreach (var c in t.gameObject.components) if (c is T x && !c.destroyed) l.Add(x); foreach (var k in t.children) Walk(k); }
            Walk(transform); return l.ToArray();
        }
        public static GameObject CreatePrimitive(PrimitiveType type)
        {
            var g = new GameObject(type.ToString()); g.AddComponent<MeshFilter>(); g.AddComponent<MeshRenderer>();
            if (type == PrimitiveType.Cube) g.AddComponent<BoxCollider>(); else if (type == PrimitiveType.Sphere) g.AddComponent<SphereCollider>(); else g.AddComponent<CapsuleCollider>();
            return g;
        }
        public static GameObject Find(string name) => Engine.Roots.Where(t => t.name == name && !t.destroyed).Select(t => t.gameObject).FirstOrDefault();
    }

    public class MissingReferenceException : Exception { public MissingReferenceException(string m) : base(m) { } }
    public enum PrimitiveType { Sphere, Capsule, Cylinder, Cube, Plane, Quad }
    public enum Space { World, Self }

    public class Transform : Component, IEnumerable
    {
        internal Transform parentRaw;
        internal readonly List<Transform> children = new List<Transform>();
        Vector3 lp, ls = Vector3.one; Quaternion lr = Quaternion.identity;
        internal int version; // bumped whenever user code moves this transform; the physics step compares it

        void Touch() { version++; }
        void Alive() { if (destroyed || gameObject.destroyed) throw new MissingReferenceException($"The object of type 'Transform' ('{gameObject.name}') has been destroyed but you are still trying to access it."); }
        static void Check(Vector3 v, string what) { if (!float.IsFinite(v.x) || !float.IsFinite(v.y) || !float.IsFinite(v.z)) throw new InvalidOperationException($"transform.{what} assign attempt is not valid. Input {what} is {v}."); }
        static void Check(Quaternion q, string what) { float m = Quaternion.Dot(q, q); if (!float.IsFinite(m) || MathF.Abs(m - 1) > 0.02f) throw new InvalidOperationException($"transform.{what} assign attempt is not valid. Input {what} is {q}."); }

        public Vector3 localPosition { get { Alive(); return lp; } set { Alive(); Check(value, "localPosition"); lp = value; Touch(); } }
        public Quaternion localRotation { get { Alive(); return lr; } set { Alive(); Check(value, "localRotation"); lr = value.normalized; Touch(); } }
        public Vector3 localScale { get { Alive(); return ls; } set { Alive(); Check(value, "localScale"); ls = value; Touch(); } }
        public Vector3 localEulerAngles { get => localRotation.eulerAngles; set => localRotation = Quaternion.Euler(value); }
        public Vector3 lossyScale { get { var s = ls; for (var p = parentRaw; !(p is null); p = p.parentRaw) s = Vector3.Scale(s, p.ls); return s; } }
        public Vector3 position
        {
            get { Alive(); return parentRaw is null ? lp : parentRaw.TransformPoint(lp); }
            set { Alive(); Check(value, "position"); lp = parentRaw is null ? value : parentRaw.InverseTransformPoint(value); Touch(); }
        }
        public Quaternion rotation
        {
            get { Alive(); return parentRaw is null ? lr : (parentRaw.rotation * lr).normalized; }
            set { Alive(); Check(value, "rotation"); lr = (parentRaw is null ? value : Quaternion.Inverse(parentRaw.rotation) * value).normalized; Touch(); }
        }
        public Vector3 eulerAngles { get => rotation.eulerAngles; set => rotation = Quaternion.Euler(value); }
        public Vector3 forward { get => rotation * Vector3.forward; set => rotation = Quaternion.LookRotation(value); }
        public Vector3 up { get => rotation * Vector3.up; set => rotation = Quaternion.FromToRotation(Vector3.up, value); }
        public Vector3 right { get => rotation * Vector3.right; set => rotation = Quaternion.FromToRotation(Vector3.right, value); }
        public Matrix4x4 localToWorldMatrix => Matrix4x4.TRS(position, rotation, lossyScale);
        public void SetPositionAndRotation(Vector3 p, Quaternion r) { rotation = r; position = p; }
        public void SetLocalPositionAndRotation(Vector3 p, Quaternion r) { localPosition = p; localRotation = r; }
        public void GetPositionAndRotation(out Vector3 p, out Quaternion r) { p = position; r = rotation; }
        // Step by step through the parents, as Unity does it: a turned child in a parent that is squeezed one way has no single scale of its own.
        public Vector3 TransformPoint(Vector3 p) { var v = localPosition + localRotation * Vector3.Scale(localScale, p); return parentRaw is null ? v : parentRaw.TransformPoint(v); }
        public Vector3 InverseTransformPoint(Vector3 p) { var v = Quaternion.Inverse(localRotation) * ((parentRaw is null ? p : parentRaw.InverseTransformPoint(p)) - localPosition); var s = localScale; return new Vector3(v.x / s.x, v.y / s.y, v.z / s.z); }
        public Vector3 TransformDirection(Vector3 d) => rotation * d;
        public Vector3 InverseTransformDirection(Vector3 d) => Quaternion.Inverse(rotation) * d;
        public Vector3 TransformVector(Vector3 d) => rotation * Vector3.Scale(lossyScale, d);
        public void Translate(Vector3 d, Space s = Space.Self) => position += s == Space.Self ? rotation * d : d;
        public void Rotate(Vector3 e, Space s = Space.Self) { if (s == Space.Self) localRotation = localRotation * Quaternion.Euler(e); else rotation = Quaternion.Euler(e) * rotation; }
        public void Rotate(float x, float y, float z) => Rotate(new Vector3(x, y, z));
        public void RotateAround(Vector3 point, Vector3 axis, float angle) { var q = Quaternion.AngleAxis(angle, axis); var p = point + q * (position - point); rotation = q * rotation; position = p; }
        public void LookAt(Vector3 p) { if ((p - position).sqrMagnitude > 1e-10f) rotation = Quaternion.LookRotation(p - position); }
        public void LookAt(Vector3 p, Vector3 up) { if ((p - position).sqrMagnitude > 1e-10f) rotation = Quaternion.LookRotation(p - position, up); }
        public Transform parent { get => parentRaw is null || parentRaw.destroyed ? null : parentRaw; set => SetParent(value, true); }
        public Transform root { get { var t = this; while (!(t.parentRaw is null)) t = t.parentRaw; return t; } }
        public void SetParent(Transform p) => SetParent(p, true);
        public void SetParent(Transform p, bool worldPositionStays)
        {
            Alive(); if (p is object && p.destroyed) p = null;
            Vector3 wp = position; Quaternion wr = rotation; var ws = lossyScale; bool was = gameObject.activeInHierarchy;
            if (parentRaw is null) Engine.Roots.Remove(this); else parentRaw.children.Remove(this);
            parentRaw = p; if (p is null) Engine.Roots.Add(this); else p.children.Add(this);
            if (worldPositionStays) { var ps = p is null ? Vector3.one : p.lossyScale; ls = new Vector3(ws.x / ps.x, ws.y / ps.y, ws.z / ps.z); rotation = wr; position = wp; }
            Touch(); if (gameObject.activeInHierarchy != was) Engine.RefreshTree(this);
        }
        public int childCount => children.Count;
        public Transform GetChild(int i) => children[i];
        public Transform Find(string path)
        {
            var t = this; foreach (var part in path.Split('/')) { t = t.children.FirstOrDefault(c => c.name == part); if (t is null) return null; }
            return t;
        }
        public bool IsChildOf(Transform p) { for (var t = this; !(t is null); t = t.parentRaw) if (ReferenceEquals(t, p)) return true; return false; }
        public void SetAsLastSibling() { }
        public int GetSiblingIndex() => parentRaw is null ? Engine.Roots.IndexOf(this) : parentRaw.children.IndexOf(this);
        public bool hasChanged { get; set; }
        public IEnumerator GetEnumerator() => children.ToArray().GetEnumerator();
        internal void PhysicsWrite(Vector3 p, Quaternion r) { int v = version; lr = parentRaw is null ? r : (Quaternion.Inverse(parentRaw.rotation) * r).normalized; lp = parentRaw is null ? p : parentRaw.InverseTransformPoint(p); version = v; }
        internal int DeepVersion { get { int v = version; for (var t = parentRaw; !(t is null); t = t.parentRaw) v += t.version; return v; } }
    }

    public static class Debug
    {
        public static readonly List<string> Errors = new List<string>();
        public static readonly List<string> Warnings = new List<string>();
        public static readonly List<string> Logs = new List<string>();
        public static bool Echo;
        public static void Log(object o) { Logs.Add(o?.ToString()); if (Echo) Console.WriteLine("[log] " + o); }
        public static void Log(object o, Object c) => Log(o);
        public static void LogWarning(object o) { Warnings.Add(o?.ToString()); if (Echo) Console.WriteLine("[warn] " + o); }
        public static void LogWarning(object o, Object c) => LogWarning(o);
        public static void LogError(object o) { Errors.Add(o?.ToString()); if (Echo) Console.WriteLine("[ERROR] " + o); }
        public static void LogError(object o, Object c) => LogError(o);
        public static void LogException(Exception e) { Errors.Add(e.ToString()); if (Echo) Console.WriteLine("[EXCEPTION] " + e); }
        public static void LogException(Exception e, Object c) => LogException(e);
        public static void DrawLine(Vector3 a, Vector3 b, Color c = default, float d = 0) { }
        public static void DrawRay(Vector3 a, Vector3 b, Color c = default, float d = 0) { }
    }

    public static class Time
    {
        public static float deltaTime { get; internal set; }
        public static float unscaledDeltaTime => deltaTime;
        public static float smoothDeltaTime => deltaTime;
        public static float time { get; internal set; }
        public static double timeAsDouble { get; internal set; }
        public static float unscaledTime => time;
        public static double unscaledTimeAsDouble => timeAsDouble;
        public static float realtimeSinceStartup => time;
        public static double realtimeSinceStartupAsDouble => timeAsDouble;
        public static float fixedTime { get; internal set; }
        public static float fixedDeltaTime { get; set; } = 0.02f;
        public static float maximumDeltaTime { get; set; } = 0.1f;
        public static float timeScale { get; set; } = 1;
        public static int frameCount { get; internal set; }
        public static bool inFixedTimeStep { get; internal set; }
    }

    /// <summary>The player loop: FixedUpdate and physics, Update, LateUpdate, in script execution order, with Unity's Awake/OnEnable/Start rules.</summary>
    public static class Engine
    {
        public static readonly List<Transform> Roots = new List<Transform>();
        public static readonly List<Behaviour> Behaviours = new List<Behaviour>();
        static readonly List<(Object o, double at)> doomed = new List<(Object, double)>();
        static readonly List<Coroutine> coroutines = new List<Coroutine>();
        static readonly Dictionary<(Type, string), MethodInfo> messages = new Dictionary<(Type, string), MethodInfo>();
        static readonly Dictionary<Type, int> orders = new Dictionary<Type, int>();
        static double fixedClock;
        public static Action BeforeUpdate; // the place where the Input System would run

        public static void Reset()
        {
            foreach (var r in Roots.ToArray()) if (!r.destroyed) DestroyNow(r.gameObject);
            Roots.Clear(); Behaviours.Clear(); doomed.Clear(); coroutines.Clear(); BeforeUpdate = null; Physics.Reset();
            Debug.Errors.Clear(); Debug.Warnings.Clear(); Debug.Logs.Clear();
            Time.time = 0; Time.timeAsDouble = 0; Time.fixedTime = 0; fixedClock = 0; Time.frameCount = 0; Time.deltaTime = 0; Time.fixedDeltaTime = 0.02f; Time.timeScale = 1;
            Application.ResetForTests();
        }

        static int Order(Type t) { if (!orders.TryGetValue(t, out int o)) orders[t] = o = t.GetCustomAttribute<DefaultExecutionOrder>(true)?.order ?? 0; return o; }

        static void Call(Behaviour b, string message)
        {
            if (!messages.TryGetValue((b.GetType(), message), out var m))
            {
                for (var t = b.GetType(); t != null && m == null; t = t.BaseType) m = t.GetMethod(message, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                messages[(b.GetType(), message)] = m;
            }
            if (m == null) return;
            try { m.Invoke(b, null); } catch (TargetInvocationException e) { Debug.LogException(e.InnerException); }
        }

        internal static void Register(Behaviour b) { Behaviours.Add(b); RefreshActive(b); }

        internal static void RefreshTree(Transform t)
        {
            foreach (var c in t.gameObject.components.ToArray()) if (c is Behaviour b && !b.destroyed) RefreshActive(b);
            foreach (var k in t.children.ToArray()) RefreshTree(k);
        }

        internal static void RefreshActive(Behaviour b)
        {
            if (!(b is MonoBehaviour m)) return;
            if (m.gameObject.activeInHierarchy && !m.awoken) { m.awoken = true; Call(m, "Awake"); }
            bool want = m.isActiveAndEnabled && m.awoken;
            if (want && !m.live) { m.live = true; Call(m, "OnEnable"); }
            else if (!want && m.live) { m.live = false; Call(m, "OnDisable"); }
        }

        internal static void DestroyLater(Object o, float delay) => doomed.Add((o, Time.timeAsDouble + delay));
        internal static void DestroyNow(Object o)
        {
            if (o.destroyed) return;
            if (o is GameObject g)
            {
                foreach (var k in g.transform.children.ToArray()) DestroyNow(k.gameObject);
                foreach (var c in g.components.ToArray()) if (!(c is Transform)) DestroyNow(c);
                if (g.transform.parentRaw is null) Roots.Remove(g.transform); else g.transform.parentRaw.children.Remove(g.transform);
                g.transform.destroyed = true;
            }
            else if (o is Component c)
            {
                if (c is MonoBehaviour m) { if (m.live) { m.live = false; Call(m, "OnDisable"); } if (m.awoken) Call(m, "OnDestroy"); }
                c.OnRemoved(); c.gameObject.components.Remove(c); if (c is Behaviour b) Behaviours.Remove(b);
            }
            o.destroyed = true;
        }

        static List<Behaviour> Sorted() => Behaviours.Where(b => b is MonoBehaviour m && m.live).OrderBy(b => Order(b.GetType())).ToList();

        static void All(string message)
        {
            foreach (var b in Sorted())
            {
                var m = (MonoBehaviour)b; if (!m.live || m.destroyed) continue;
                if (!m.started) { m.started = true; Call(m, "Start"); if (!m.live || m.destroyed) continue; }
                Call(m, message);
            }
        }

        public static void Frame(float dt)
        {
            dt = Math.Min(dt, Time.maximumDeltaTime) * Time.timeScale;
            Time.frameCount++; Time.deltaTime = dt; Time.timeAsDouble += dt; Time.time = (float)Time.timeAsDouble;
            while (fixedClock + Time.fixedDeltaTime <= Time.timeAsDouble)
            {
                fixedClock += Time.fixedDeltaTime; Time.fixedTime = (float)fixedClock; Time.inFixedTimeStep = true; Time.deltaTime = Time.fixedDeltaTime;
                All("FixedUpdate"); if (Physics.simulationMode == SimulationMode.FixedUpdate) Physics.Step(Time.fixedDeltaTime); Time.inFixedTimeStep = false; Time.deltaTime = dt;
            }
            Physics.Interpolate((float)((Time.timeAsDouble - fixedClock) / Time.fixedDeltaTime));
            BeforeUpdate?.Invoke();
            All("Update"); RunCoroutines(); All("LateUpdate"); Application.RaiseBeforeRender();
            for (int i = 0; i < doomed.Count; i++) if (doomed[i].at <= Time.timeAsDouble) { var o = doomed[i].o; doomed.RemoveAt(i--); DestroyNow(o); }
        }

        public static void Run(float seconds, float dt = 1f / 72) { int n = (int)MathF.Ceiling(seconds / dt); for (int i = 0; i < n; i++) Frame(dt); }

        internal static Coroutine StartCoroutine(MonoBehaviour owner, IEnumerator r) { var c = new Coroutine { owner = owner, routine = r }; coroutines.Add(c); Advance(c); return c; }
        internal static void StopCoroutines(MonoBehaviour owner) => coroutines.RemoveAll(c => ReferenceEquals(c.owner, owner));
        static void RunCoroutines() { foreach (var c in coroutines.ToArray()) if (c.owner == null) coroutines.Remove(c); else if (c.owner.gameObject.activeInHierarchy && Time.time >= c.wakeAt) Advance(c); }
        static void Advance(Coroutine c)
        {
            try { if (!c.routine.MoveNext()) { c.done = true; coroutines.Remove(c); return; } c.wakeAt = c.routine.Current is WaitForSeconds w ? Time.time + w.seconds : 0; }
            catch (Exception e) { Debug.LogException(e); coroutines.Remove(c); }
        }
    }
}
