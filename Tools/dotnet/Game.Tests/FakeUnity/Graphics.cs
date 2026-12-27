using System;
using System.Collections.Generic;

namespace UnityEngine
{
    namespace Rendering
    {
        public enum IndexFormat { UInt16, UInt32 }
        public enum ShadowCastingMode { Off, On, TwoSided, ShadowsOnly }
        public enum LightProbeUsage { Off, BlendProbes }
        public enum ReflectionProbeUsage { Off, BlendProbes }
        public enum VertexAttribute { Position, Normal, Tangent, Color, TexCoord0, TexCoord1, TexCoord2, TexCoord3, TexCoord4, TexCoord5, TexCoord6, TexCoord7, BlendWeight, BlendIndices }
        public enum VertexAttributeFormat { Float32, Float16, UNorm8 }
        [Flags] public enum MeshUpdateFlags { Default = 0, DontValidateIndices = 1, DontResetBoneBounds = 2, DontNotifyMeshUsers = 4, DontRecalculateBounds = 8 }
        public struct VertexAttributeDescriptor
        {
            public VertexAttribute attribute; public VertexAttributeFormat format; public int dimension, stream;
            public VertexAttributeDescriptor(VertexAttribute a, VertexAttributeFormat f = VertexAttributeFormat.Float32, int d = 3, int s = 0) { attribute = a; format = f; dimension = d; stream = s; }
        }
        public struct SubMeshDescriptor { public int indexStart, indexCount; public MeshTopology topology; public SubMeshDescriptor(int s, int c, MeshTopology t = MeshTopology.Triangles) { indexStart = s; indexCount = c; topology = t; } }
    }
    public enum MeshTopology { Triangles, Quads = 2, Lines, LineStrip, Points }

    public class Mesh : Object
    {
        public Vector3[] vertices { get; set; } = Array.Empty<Vector3>();
        public Vector3[] normals { get; set; } = Array.Empty<Vector3>();
        public Vector2[] uv { get; set; } = Array.Empty<Vector2>();
        public Color[] colors { get; set; } = Array.Empty<Color>();
        public int[] triangles { get; set; } = Array.Empty<int>();
        public Bounds bounds { get; set; }
        public int vertexCount { get; private set; }
        public int IndexCount { get; private set; }
        public int subMeshCount { get; set; } = 1;
        public Rendering.IndexFormat indexFormat { get; set; }
        public bool isReadable => true;
        public void MarkDynamic() { }
        public void Clear() { vertexCount = 0; IndexCount = 0; }
        public void Clear(bool keep) => Clear();
        public void RecalculateBounds() { if (vertices.Length == 0) return; var b = new Bounds(vertices[0], Vector3.zero); foreach (var v in vertices) b.Encapsulate(v); bounds = b; }
        public void RecalculateNormals() { }
        public void SetVertices(List<Vector3> v) => vertices = v.ToArray();
        public void SetTriangles(List<int> t, int sub) => triangles = t.ToArray();
        public void SetVertexBufferParams(int count, params Rendering.VertexAttributeDescriptor[] a) => vertexCount = count;
        public void SetVertexBufferData<T>(T[] data, int from, int to, int count, int stream = 0, Rendering.MeshUpdateFlags f = 0) where T : struct { if (from + count > data.Length || to + count > vertexCount) throw new ArgumentOutOfRangeException(nameof(count), $"{count} vertices into a buffer of {vertexCount}"); }
        public void SetIndexBufferParams(int count, Rendering.IndexFormat f) => IndexCount = count;
        public void SetIndexBufferData<T>(T[] data, int from, int to, int count, Rendering.MeshUpdateFlags f = 0) where T : struct { if (from + count > data.Length || to + count > IndexCount) throw new ArgumentOutOfRangeException(nameof(count)); }
        public void SetSubMesh(int i, Rendering.SubMeshDescriptor d, Rendering.MeshUpdateFlags f = 0) { }
        public void UploadMeshData(bool done) { }
    }

    public class Renderer : Component
    {
        public bool enabled { get; set; } = true;
        public Material sharedMaterial { get; set; }
        public Material material { get => sharedMaterial ??= new Material((Shader)null); set => sharedMaterial = value; }
        public Material[] sharedMaterials { get => new[] { sharedMaterial }; set => sharedMaterial = value.Length > 0 ? value[0] : null; }
        public Rendering.ShadowCastingMode shadowCastingMode { get; set; }
        public Rendering.LightProbeUsage lightProbeUsage { get; set; }
        public Rendering.ReflectionProbeUsage reflectionProbeUsage { get; set; }
        public bool receiveShadows { get; set; }
        public Bounds bounds => new Bounds(transform.position, Vector3.one * 0.3f);
        public int sortingOrder { get; set; }
        public void SetPropertyBlock(MaterialPropertyBlock b) { }
        public void GetPropertyBlock(MaterialPropertyBlock b) { }
    }
    public class MeshRenderer : Renderer { }
    public class SkinnedMeshRenderer : Renderer { }
    public class MeshFilter : Component { public Mesh sharedMesh { get; set; } public Mesh mesh { get => sharedMesh ??= new Mesh(); set => sharedMesh = value; } }
    public class MaterialPropertyBlock { public void SetVector(int id, Vector4 v) { } public void SetColor(int id, Color c) { } public void SetColor(string id, Color c) { } public void SetFloat(int id, float v) { } public void SetFloat(string id, float v) { } public void Clear() { } }
    public class Shader : Object { public static Shader Find(string n) => null; public static int PropertyToID(string n) => n.GetHashCode(); public static void SetGlobalFloat(int id, float v) { } public static void SetGlobalVector(int id, Vector4 v) { } public static void SetGlobalColor(int id, Color c) { } }
    public class Material : Object
    {
        public Shader shader { get; set; } public Color color { get; set; } public int renderQueue { get; set; } public Texture mainTexture { get; set; } public bool enableInstancing { get; set; }
        public Material(Shader s) { shader = s; } public Material(Material m) { shader = m?.shader; }
        public void SetVector(string n, Vector4 v) { } public void SetColor(string n, Color c) { } public void SetColor(int n, Color c) { } public void SetFloat(string n, float v) { } public void SetFloat(int n, float v) { } public void SetTexture(string n, Texture t) { } public void SetInt(string n, int v) { }
        public void EnableKeyword(string k) { } public void DisableKeyword(string k) { } public bool HasProperty(string n) => false; public void SetOverrideTag(string a, string b) { }
    }
    public class Texture : Object { public int width { get; set; } = 1; public int height { get; set; } = 1; public FilterMode filterMode { get; set; } public TextureWrapMode wrapMode { get; set; } }
    public enum FilterMode { Point, Bilinear, Trilinear } public enum TextureWrapMode { Repeat, Clamp } public enum TextureFormat { RGBA32 = 4, R8 = 63 }
    public class Texture2D : Texture { public Texture2D(int w, int h) { width = w; height = h; } public Texture2D(int w, int h, TextureFormat f, bool mips) : this(w, h) { } public static Texture2D whiteTexture => new Texture2D(4, 4); public void SetPixels32(Color32[] c) { } public void Apply() { } public void Apply(bool a, bool b) { } }

    public enum CameraClearFlags { Skybox = 1, SolidColor, Depth, Nothing }
    public enum StereoTargetEyeMask { None, Left, Right, Both }
    public class Camera : Behaviour
    {
        public static Camera main => Engine.Behaviours.Find(b => b is Camera c && c.isActiveAndEnabled) as Camera;
        public float nearClipPlane { get; set; } = 0.3f; public float farClipPlane { get; set; } = 1000; public float fieldOfView { get; set; } = 60; public float aspect { get; set; } = 1.777f;
        public CameraClearFlags clearFlags { get; set; } public Color backgroundColor { get; set; } public int cullingMask { get; set; } = -1; public bool allowHDR { get; set; } public bool allowMSAA { get; set; } public float depth { get; set; }
        public StereoTargetEyeMask stereoTargetEye { get; set; } public bool stereoEnabled => false; public int pixelWidth => Screen.width; public int pixelHeight => Screen.height;
        public Ray ScreenPointToRay(Vector3 p) => ViewportPointToRay(new Vector3(p.x / Screen.width, p.y / Screen.height, 0));
        public Ray ViewportPointToRay(Vector3 v) { float h = Mathf.Tan(fieldOfView * Mathf.Deg2Rad / 2); return new Ray(transform.position, transform.rotation * new Vector3((v.x * 2 - 1) * h * aspect, (v.y * 2 - 1) * h, 1)); }
        public Vector3 WorldToViewportPoint(Vector3 w) { var l = transform.InverseTransformPoint(w); float h = Mathf.Tan(fieldOfView * Mathf.Deg2Rad / 2); return new Vector3(l.x / l.z / (h * aspect) / 2 + 0.5f, l.y / l.z / h / 2 + 0.5f, l.z); }
    }
    public enum LightType { Spot, Directional, Point } public enum LightShadows { None, Hard, Soft }
    public class Light : Behaviour { public LightType type { get; set; } public Color color { get; set; } public float intensity { get; set; } public float range { get; set; } public LightShadows shadows { get; set; } }
    public static class Screen { public static int width { get; set; } = 1280; public static int height { get; set; } = 720; public static int sleepTimeout { get; set; } public static bool fullScreen { get; set; } }
    public static class SleepTimeout { public const int NeverSleep = -1; }
    public enum CursorLockMode { None, Locked, Confined } public static class Cursor { public static CursorLockMode lockState { get; set; } public static bool visible { get; set; } = true; }
    public static class QualitySettings { public static int vSyncCount { get; set; } public static int antiAliasing { get; set; } public static float lodBias { get; set; } = 1; public static string[] names => new[] { "Quest", "Desktop" }; public static void SetQualityLevel(int i, bool e) { } public static int GetQualityLevel() => 1; }

    public class AudioListener : Behaviour { public static float volume { get; set; } = 1; }
    public class AudioClip : Object { public float length => 1; }
    public class AudioSource : Behaviour { public AudioClip clip { get; set; } public float volume { get; set; } = 1; public float pitch { get; set; } = 1; public bool loop { get; set; } public bool isPlaying { get; private set; } public float spatialBlend { get; set; } public void Play() => isPlaying = true; public void Stop() => isPlaying = false; }

    public class TextAsset : Object { public byte[] bytes { get; set; } = Array.Empty<byte>(); public string text => System.Text.Encoding.UTF8.GetString(bytes); }
    public static class Resources
    {
        public static string ProjectRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "../../../"));
        public static Func<string, Type, Object> Loader = (p, t) => null;
        public static T Load<T>(string path) where T : Object => Loader(path, typeof(T)) as T;
        public static void UnloadUnusedAssets() { }
    }
}
