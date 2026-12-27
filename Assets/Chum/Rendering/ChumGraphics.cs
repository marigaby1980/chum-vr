using System.Collections.Generic;
using Chum.Presentation;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Chum.Rendering
{
    public enum QualityTier { Quest, Desktop }

    /// <summary>What every shader needs before the first picture: the tier's keyword and quality level, and the textures all materials share.</summary>
    public static class ChumGraphics
    {
        public static QualityTier Tier { get; private set; }
        internal static bool Desktop => Tier == QualityTier.Desktop;
        static bool ready;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => ready = false;          // the Editor can enter play mode without reloading statics

        /// <summary>Call once before anything is spawned: builds texture arrays, picks shader keywords and gore budgets for the tier.</summary>
        public static void Initialize(QualityTier tier)
        {
            if (ready && Tier == tier) return;
            Tier = tier; ready = true;
            if (Desktop) Shader.EnableKeyword("CHUM_DESKTOP"); else Shader.DisableKeyword("CHUM_DESKTOP");
            int level = System.Array.IndexOf(QualitySettings.names, tier.ToString());
            if (level >= 0 && QualitySettings.GetQualityLevel() != level) QualitySettings.SetQualityLevel(level, true);

            foreach (var t in Materials.Shared) Shader.SetGlobalTexture(t.Property, t.IsArray ? Stack(t) : Load(t.Files[0]));

            var noise = Resources.Load<TextAsset>("Chum/" + Materials.CloudNoise); int n = Materials.CloudNoiseSize;
            if (noise == null || noise.bytes.Length < n * n * n * 2) { Debug.LogError("Chum/" + Materials.CloudNoise + ".bytes is missing from the build or too short: there will be no clouds."); return; }
            var cube = new Texture3D(n, n, n, GraphicsFormat.R8G8_UNorm, TextureCreationFlags.None) { name = "Cloud noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            cube.SetPixelData(noise.bytes, 0); cube.Apply(false, true);
            Shader.SetGlobalTexture("_ChumCloudNoise", cube);
        }

        /// <summary>Fewer pixels and shorter shadows, for a graphics chip that cannot keep up. Not in the editor, where this would be written into the project.</summary>
        public static void Soften(float sharpness, float shadows)
        {
            if (Application.isEditor || !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset now)) return;
            if (!Mathf.Approximately(now.renderScale, sharpness)) now.renderScale = sharpness;
            if (!Mathf.Approximately(now.shadowDistance, shadows)) now.shadowDistance = shadows;
        }

        internal static Texture2D Load(string file)
        {
            var t = Resources.Load<Texture2D>("Chum/" + file);
            if (t == null) Debug.LogError("Texture Resources/Chum/" + file + " is missing from the build.");
            return t;
        }

        /// <summary>Copies the layers on the graphics card, still compressed. They all need the same size, format and mip count.</summary>
        static Texture Stack(TextureSpec spec)
        {
            var files = new Texture2D[spec.Files.Length]; Texture2D first = null;
            for (int i = 0; i < files.Length; i++) { files[i] = Load(spec.Files[i]); if (first == null) first = files[i]; }
            if (first == null) return null;
            if (!SystemInfo.IsFormatSupported(first.graphicsFormat, GraphicsFormatUsage.Sample)) return Unpacked(spec, files, first);
            var all = new Texture2DArray(first.width, first.height, files.Length, first.graphicsFormat, TextureCreationFlags.MipChain, first.mipmapCount)
            { name = spec.Property, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = Desktop ? 8 : 4 };
            all.Apply(false, true);                      // before the copies: afterwards it would upload empty memory over them
            for (int i = 0; i < files.Length; i++)
            {
                var f = files[i]; if (f == null) continue;
                if (f.width == first.width && f.height == first.height && f.graphicsFormat == first.graphicsFormat && f.mipmapCount == first.mipmapCount) Graphics.CopyTexture(f, 0, all, i);
                else Debug.LogError($"{spec.Files[i]} is {f.width} x {f.height} {f.graphicsFormat} with {f.mipmapCount} mips, but {first.name} is {first.width} x {first.height} {first.graphicsFormat} with {first.mipmapCount}. Import them alike.");
            }
            foreach (var f in files) if (f != null) Resources.UnloadAsset(f);
            return all;
        }

        /// <summary>
        /// The headset's packing (ASTC) means nothing to the graphics card of a PC. Unity's editor unpacks such pictures one by one, but has no
        /// stack of them, so with Quest chosen as the target they are drawn into one.
        /// </summary>
        static Texture Unpacked(TextureSpec spec, Texture2D[] files, Texture2D first)
        {
            var format = GraphicsFormatUtility.IsSRGBFormat(first.graphicsFormat) ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm;
            var all = new RenderTexture(new RenderTextureDescriptor(first.width, first.height, format, 0) { dimension = TextureDimension.Tex2DArray, volumeDepth = files.Length, useMipMap = true, autoGenerateMips = false })
            { name = spec.Property, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            all.Create();
            for (int i = 0; i < files.Length; i++) if (files[i] != null) Graphics.Blit(files[i], all, 0, i);
            all.GenerateMips(); return all;
        }
    }

    /// <summary>One shared material per entry of Chum.Presentation.Materials, made when it is first needed.</summary>
    public static class ChumMaterials
    {
        static readonly Dictionary<string, Material> made = new Dictionary<string, Material>(System.StringComparer.OrdinalIgnoreCase);
        static readonly int glow = Shader.PropertyToID("_Glow"), tint = Shader.PropertyToID("_Tint"), atlasId = Shader.PropertyToID("_MainTex");
        static Material valid, invalid;

        /// <summary>By the name a model file uses for its slot, e.g. "Prop" or "Ripjaw".</summary>
        public static Material Get(string name)
        {
            if (made.TryGetValue(name, out var m) && m != null) return m;
            return made[name] = Build(Materials.Find(name));
        }

        static Material Build(MaterialSpec spec)
        {
            var shader = Shader.Find(spec.Shader);
            if (shader == null) throw new System.IO.FileNotFoundException("The shader " + spec.Shader + " is missing from the build. Run Chum.Editor.Pipeline.PipelineSetup.EnsureAll(), it puts it under Always Included Shaders.");
            var m = new Material(shader) { name = spec.Name, enableInstancing = true };
            if (spec.Queue >= 0) m.renderQueue = spec.Queue;
            foreach (var (property, value) in spec.Values) m.SetVector(property, value.ToUnity4());
            foreach (var (property, file) in spec.Textures) { var t = ChumGraphics.Load(file); if (t != null) m.SetTexture(property, t); }
            return m;
        }

        /// <summary>For boards and name tags.</summary>
        public static Material Ui(Texture atlas) { var m = Get("Ui"); if (atlas != null) m.SetTexture(atlasId, atlas); return m; }

        /// <summary>Where something would be built: teal when it fits, red when it does not.</summary>
        public static Material Ghost(bool fits)
        {
            ref var m = ref valid; if (!fits) m = ref invalid;
            if (m == null) { m = new Material(Get("Ghost")); m.SetVector(tint, fits ? new Vector4(0.036f, 0.63f, 0.49f, 0.55f) : new Vector4(1.0f, 0.09f, 0.04f, 0.55f)); }
            return m;
        }

        static MaterialPropertyBlock block;
        /// <summary>Glow glands and lantern flames inside a prop: 0 asleep, 1 as bright as a lit lantern.</summary>
        public static void Wake(GameObject model, float zeroToOne)
        {
            block ??= new MaterialPropertyBlock(); block.SetVector(glow, new Vector4(0, 0, 0, zeroToOne));
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true)) r.SetPropertyBlock(zeroToOne > 0 ? block : null);
        }
    }

    static class NumericsConversion
    {
        public static Vector4 ToUnity4(this System.Numerics.Vector4 v) => new Vector4(v.X, v.Y, v.Z, v.W);

        /// <summary>System.Numerics multiplies row vectors, Unity column vectors: the same numbers, transposed.</summary>
        public static Matrix4x4 ToUnity(this in System.Numerics.Matrix4x4 m) => new Matrix4x4(
            new Vector4(m.M11, m.M12, m.M13, m.M14), new Vector4(m.M21, m.M22, m.M23, m.M24), new Vector4(m.M31, m.M32, m.M33, m.M34), new Vector4(m.M41, m.M42, m.M43, m.M44));
    }
}
