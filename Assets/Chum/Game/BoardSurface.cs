using System.Collections.Generic;
using System.Runtime.InteropServices;
using Chum.Core;
using Chum.Presentation;
using Chum.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Chum.Game
{
    /// <summary>Draws one board: its list as a single mesh with a single material, and small models for the things in its pockets.</summary>
    public sealed class BoardSurface : MonoBehaviour
    {
        struct Piece { public string Name; public Transform At, Model; public int Lamp; public ItemId Lit; }
        static readonly VertexAttributeDescriptor[] layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.Float32, 4),
        };
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        public Board Board; UiMeshBuilder builder; readonly UiMeshData data = new UiMeshData(); Mesh mesh; MeshRenderer face; int shown = -1; readonly List<Piece> pieces = new List<Piece>();

        /// <summary>The time of day, for the lamp over the things on the boards.</summary>
        public static float Hour = 12;
        static readonly int tint = Shader.PropertyToID("_Tint"), glow = Shader.PropertyToID("_Glow"); static MaterialPropertyBlock block;

        // Steps of a sixth are fine enough; the lamp follows the sun, and that is slow.
        void Light(ref Piece p, ItemId item)
        {
            int step = Mathf.RoundToInt(BoardLamp.Strength(Board.Rotation, Hour) * 6); if (p.Lamp == step && p.Lit == item) return; p.Lamp = step; p.Lit = item;
            block ??= new MaterialPropertyBlock(); var t = BoardLamp.Tint(item, step / 6f); block.SetVector(tint, new Vector4(t.X, t.Y, t.Z, 1)); block.SetVector(glow, new Vector4(0, 0, 0, BoardLamp.Awake(item)));
            foreach (var r in p.Model.GetComponentsInChildren<MeshRenderer>(true)) r.SetPropertyBlock(block);
        }

        public static BoardSurface Create(Transform parent, Board board, UiMeshBuilder builder, Material material)
        {
            var g = new GameObject("Board " + board.Id) { layer = Layers.Board }; g.transform.SetParent(parent, false); var s = g.AddComponent<BoardSurface>(); s.Board = board; s.builder = builder;
            s.mesh = new Mesh { name = "Board" }; s.mesh.MarkDynamic(); g.AddComponent<MeshFilter>().sharedMesh = s.mesh; s.face = g.AddComponent<MeshRenderer>(); s.face.sharedMaterial = material;
            s.face.shadowCastingMode = ShadowCastingMode.Off; s.face.receiveShadows = false; s.face.lightProbeUsage = LightProbeUsage.Off; s.face.reflectionProbeUsage = ReflectionProbeUsage.Off; g.SetActive(false); return s;
        }

        public void Show()
        {
            bool on = Board.Open && Board.List.Elements.Count > 0; if (gameObject.activeSelf != on) gameObject.SetActive(on); if (!on) return;
            transform.SetPositionAndRotation(Board.Position.ToUnity(), Board.Rotation.ToUnity()); transform.localScale = Vector3.one * Board.Scale;
            if (shown == Board.List.Version) return;
            shown = Board.List.Version; builder.Build(Board.List, data);
            mesh.SetVertexBufferParams(data.Vertices.Length, layout); mesh.SetVertexBufferData(data.Vertices, 0, 0, data.VertexCount, 0, Quiet);
            mesh.SetIndexBufferParams(data.Indices.Length, IndexFormat.UInt32); mesh.SetIndexBufferData(data.Indices, 0, 0, data.IndexCount, Quiet);
            mesh.subMeshCount = 1; mesh.SetSubMesh(0, new SubMeshDescriptor(0, data.IndexCount), Quiet); mesh.bounds = new Bounds(Vector3.zero, new Vector3(Board.List.Width * 1.2f, Board.List.Height * 1.2f, 0.2f));
            Pieces();
        }

        /// <summary>Long thin things have a second model just for boards, with the head large enough to tell them apart.</summary>
        static string OnBoard(string name)
        {
            if (!drawn.TryGetValue(name, out var use)) drawn[name] = use = Resources.Load<GameObject>("Chum/Models/" + name + "_icon") != null ? name + "_icon" : name;
            return use;
        }
        static readonly System.Collections.Generic.Dictionary<string, string> drawn = new System.Collections.Generic.Dictionary<string, string>();

        void Pieces()
        {
            int n = 0; var all = Board.List.Elements;
            for (int i = 0; i < all.Count; i++)
            {
                var e = all[i]; if (e.Kind != UiKind.Model) continue;
                string name = e.Item != ItemId.None ? ItemTable.Get(e.Item)?.Model : e.ModelName; if (string.IsNullOrEmpty(name)) continue; name = OnBoard(name);
                if (n == pieces.Count) pieces.Add(default);
                var p = pieces[n];
                if (p.Name != name || p.At == null)
                {
                    if (p.At != null) Destroy(p.At.gameObject);
                    var frame = new GameObject("Piece") { layer = Layers.Board }; frame.transform.SetParent(transform, false); pieces[n] = p = new Piece { Name = name, At = frame.transform, Model = Look.Spawn(name, frame.transform, Layers.Board).transform };
                    p.Model.localPosition = Vector3.zero; p.Model.localScale = Vector3.one;
                }
                Light(ref p, e.Item); pieces[n] = p; n++; if (!p.At.gameObject.activeSelf) p.At.gameObject.SetActive(true);
                // ItemFit turns the model and then presses it flat; a transform does it the other way round, so the frame presses and the model in it turns.
                var box = Look.Size(name, p.Model.gameObject); var m = ItemFit.OnBoard(e, box.min.ToNumerics(), box.max.ToNumerics());
                var x = new Vector3(m.M11, m.M21, m.M31); var y = new Vector3(m.M12, m.M22, m.M32); var z = new Vector3(m.M13, m.M23, m.M33); float sx = x.magnitude, sy = y.magnitude, sz = z.magnitude;
                m.M11 /= sx; m.M21 /= sx; m.M31 /= sx; m.M12 /= sy; m.M22 /= sy; m.M32 /= sy; m.M13 /= sz; m.M23 /= sz; m.M33 /= sz;
                p.At.localPosition = new Vector3(m.M41, m.M42, m.M43); p.At.localScale = new Vector3(sx, sy, sz); p.Model.localRotation = System.Numerics.Quaternion.CreateFromRotationMatrix(m).ToUnity();
            }
            for (; n < pieces.Count; n++) if (pieces[n].At != null && pieces[n].At.gameObject.activeSelf) pieces[n].At.gameObject.SetActive(false);
        }
    }

    /// <summary>Models by name, never null: a model that is missing is an empty object and one line in the log.</summary>
    public static class Look
    {
        static readonly Dictionary<string, Bounds> sizes = new Dictionary<string, Bounds>(); static readonly HashSet<string> missing = new HashSet<string>();
        public static void Forget() { sizes.Clear(); missing.Clear(); }

        public static GameObject Spawn(string name, Transform parent, int layer = -1)
        {
            GameObject g = null; if (!string.IsNullOrEmpty(name) && !missing.Contains(name) && ModelLibrary.Prefab(name) != null) g = ModelLibrary.Spawn(name, parent);
            if (g == null) { if (missing.Add(name ?? "")) Debug.LogWarning("There is no model called '" + name + "' in Assets/Chum/Resources/Chum/Models, so it stays invisible."); g = new GameObject(name ?? "nothing"); g.transform.SetParent(parent, false); }
            if (layer >= 0) SetLayer(g.transform, layer);
            return g;
        }

        public static void SetLayer(Transform t, int layer) { t.gameObject.layer = layer; for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer); }

        /// <summary>The box a model fills, in its own space.</summary>
        public static Bounds Size(string name, GameObject of)
        {
            if (sizes.TryGetValue(name, out var b)) return b;
            bool first = true; b = new Bounds(Vector3.zero, Vector3.one * 0.1f);
            foreach (var f in of.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null) continue; var m = f.sharedMesh.bounds;
                for (int i = 0; i < 8; i++) { var p = of.transform.InverseTransformPoint(f.transform.TransformPoint(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)))); if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p); }
            }
            return sizes[name] = b;
        }

        public static Transform Find(Transform t, string name) { if (t.name == name) return t; for (int i = 0; i < t.childCount; i++) { var f = Find(t.GetChild(i), name); if (f != null) return f; } return null; }
    }
}
