using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Chum.Presentation;
using Chum.Rendering;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Chum.Editor.Pipeline
{
    /// <summary>The picture's side of the project set-up: one render pipeline for the headset and one for the PC, a material asset for every entry of the material table, and all models imported.</summary>
    public static class PipelineSetup
    {
        const string Folder = "Assets/Settings", Made = "Assets/Chum/Resources/Chum/Materials", Models = "Assets/Chum/Resources/Chum/Models", Creatures = "Assets/Chum/Resources/Chum/Textures/Creatures";

        /// <summary>Safe to call as often as you like.</summary>
        public static void EnsureAll()
        {
            var quest = Pipeline("Quest", false); var desktop = Pipeline("Desktop", true);
            // Everything in the default pipeline ends up in every build, so the smaller of the two is the default.
            if (GraphicsSettings.defaultRenderPipeline != quest) GraphicsSettings.defaultRenderPipeline = quest;
            using (var file = Settings("QualitySettings"))
            {
                var levels = file.FindProperty("m_QualitySettings");
                for (int i = 0; i < levels.arraySize; i++) { var l = levels.GetArrayElementAtIndex(i); l.FindPropertyRelative("customRenderPipeline").objectReferenceValue = l.FindPropertyRelative("name").stringValue == "Quest" ? quest : desktop; }
                file.ApplyModifiedPropertiesWithoutUndo();
            }
            // Scenery is drawn in crowds by code, which a build cannot see: 2 = keep every instancing variant.
            using (var file = Settings("GraphicsSettings")) { var p = file.FindProperty("m_InstancingStripping"); if (p != null) p.intValue = 2; file.ApplyModifiedPropertiesWithoutUndo(); }
            // URP keeps a second asset with its own shaders. The editor makes it when a window first draws; a build machine has no window.
            typeof(UniversalRenderPipelineAsset).Assembly.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineGlobalSettings")?.GetMethod("Ensure", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, new object[] { true });
            foreach (string path in Files()) if (!(AssetDatabase.LoadMainAssetAtPath(path) is GameObject)) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            foreach (var spec in Table()) Keep(spec);
            AssetDatabase.SaveAssets();
        }

        static SerializedObject Settings(string name) => new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/" + name + ".asset")[0]);
        static IEnumerable<string> Files() => Directory.Exists(Models) ? Directory.GetFiles(Models, "*.glb").Select(f => f.Replace('\\', '/')) : Enumerable.Empty<string>();
        static void Room(string folder) { if (AssetDatabase.IsValidFolder(folder)) return; string above = Path.GetDirectoryName(folder).Replace('\\', '/'); Room(above); AssetDatabase.CreateFolder(above, Path.GetFileName(folder)); }

        // ------------------------------------------------------------------ pipelines

        static UniversalRenderPipelineAsset Pipeline(string name, bool desktop)
        {
            Room(Folder); string at = Folder + "/" + name + "Renderer.asset"; var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(at);
            if (renderer == null) { renderer = ScriptableObject.CreateInstance<UniversalRendererData>(); AssetDatabase.CreateAsset(renderer, at); }
            ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
            // No bloom in the headset: a picture that goes through a second texture costs more there than the whole island.
            var post = desktop ? AssetDatabase.LoadAssetAtPath<PostProcessData>(UniversalRenderPipelineAsset.packagePath + "/Runtime/Data/PostProcessData.asset") : null; if (renderer.postProcessData != post) { renderer.postProcessData = post; EditorUtility.SetDirty(renderer); }
            Set(renderer, ("m_RenderingMode", 0), ("m_DepthPrimingMode", 0), ("m_CopyDepthMode", 0), ("m_IntermediateTextureMode", 0));

            at = Folder + "/" + name + "Pipeline.asset"; var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(at);
            if (asset == null) { asset = UniversalRenderPipelineAsset.Create(renderer); AssetDatabase.CreateAsset(asset, at); }
            int d = desktop ? 1 : 0;
            Set(asset, ("m_RequireDepthTexture", d), ("m_RequireOpaqueTexture", d), ("m_SupportsHDR", d), ("m_MSAA", 4), ("m_RenderScale", 1), ("m_MainLightRenderingMode", 1), ("m_MainLightShadowsSupported", 1),
                ("m_MainLightShadowmapResolution", desktop ? 4096 : 2048), ("m_ShadowDistance", desktop ? 110 : 40), ("m_ShadowCascadeCount", desktop ? 4 : 1), ("m_SoftShadowsSupported", d), ("m_SoftShadowQuality", 2),
                // Fires and torches reach the shaders by a way of their own.
                ("m_AdditionalLightsRenderingMode", 0), ("m_AdditionalLightShadowsSupported", 0), ("m_ReflectionProbeBlending", 0), ("m_ReflectionProbeBoxProjection", 0), ("m_MixedLightingSupported", 0), ("m_SupportsLightCookies", 0), ("m_SupportsLightLayers", 0),
                ("m_UseSRPBatcher", 1), ("m_SupportsDynamicBatching", 0), ("m_SupportsTerrainHoles", 0), ("m_EnableLODCrossFade", 0), ("m_UseAdaptivePerformance", 0), ("m_SupportDataDrivenLensFlare", 0), ("m_SupportScreenSpaceLensFlare", 0), ("m_GPUResidentDrawerMode", 0));
            return asset;
        }

        // By name of the stored field: several of these have no public way in.
        static void Set(UnityEngine.Object o, params (string field, float value)[] all)
        {
            using var file = new SerializedObject(o);
            foreach (var (field, value) in all)
            {
                var p = file.FindProperty(field); if (p == null) { Debug.LogWarning("This version of the render pipeline has no setting called " + field + "."); continue; }
                if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value != 0; else if (p.propertyType == SerializedPropertyType.Float) p.floatValue = value; else p.intValue = (int)value;
            }
            if (file.ApplyModifiedPropertiesWithoutUndo()) EditorUtility.SetDirty(o);
        }

        // ------------------------------------------------------------------ materials

        /// <summary>The material table, a creature for every texture set, and the clouds, whose shader is only ever asked for by name.</summary>
        public static List<MaterialSpec> Table()
        {
            var all = new List<MaterialSpec>(Materials.All) { new MaterialSpec { Name = "Clouds", Shader = Materials.CloudShader } };
            if (Directory.Exists(Creatures)) foreach (string f in Directory.GetFiles(Creatures, "*_A.png")) { string set = Path.GetFileNameWithoutExtension(f); set = set.Substring(0, set.Length - 2); if (set != "gore_atlas") all.Add(Materials.Find(char.ToUpperInvariant(set[0]) + set.Substring(1))); }
            return all;
        }

        // These assets are what carries the shaders into a build, with instancing switched on; whoever draws may use them or make its own from the same table.
        static void Keep(MaterialSpec spec)
        {
            var shader = Shader.Find(spec.Shader); if (shader == null) return; string at = Made + "/" + spec.Name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(at); bool changed = false;
            if (m == null) { Room(Made); m = new Material(shader) { name = spec.Name }; AssetDatabase.CreateAsset(m, at); changed = true; }
            if (m.shader != shader) { m.shader = shader; changed = true; }
            if (!m.enableInstancing) { m.enableInstancing = true; changed = true; }
            if (spec.Queue >= 0 && m.renderQueue != spec.Queue) { m.renderQueue = spec.Queue; changed = true; }
            foreach (var (property, value) in spec.Values) { var v = new Vector4(value.X, value.Y, value.Z, value.W); if (m.HasProperty(property) && m.GetVector(property) != v) { m.SetVector(property, v); changed = true; } }
            foreach (var (property, file) in spec.Textures) { var t = Resources.Load<Texture>("Chum/" + file); if (t != null && m.HasProperty(property) && m.GetTexture(property) != t) { m.SetTexture(property, t); changed = true; } }
            if (changed) EditorUtility.SetDirty(m);
        }

        // ------------------------------------------------------------------ the check

        public static List<string> Problems()
        {
            var bad = new List<string>(); var quest = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Folder + "/QuestPipeline.asset");
            if (GraphicsSettings.defaultRenderPipeline == null) bad.Add("No Universal Render Pipeline asset is assigned in Graphics settings.");
            if (quest == null) bad.Add("The render pipeline for the headset, " + Folder + "/QuestPipeline.asset, is missing."); else if (quest.msaaSampleCount != 4 || quest.supportsCameraDepthTexture || quest.supportsCameraOpaqueTexture || quest.supportsHDR) bad.Add("The render pipeline for the headset has settings that are too slow for it.");
            var levels = QualitySettings.names; if (levels.Length < 2 || levels[0] != "Quest" || levels[1] != "Desktop") bad.Add("The quality levels should be Quest and Desktop, in this order."); else for (int i = 0; i < 2; i++) if (QualitySettings.GetRenderPipelineAssetAt(i) == null) bad.Add("The quality level " + levels[i] + " has no render pipeline.");
            foreach (var spec in Table()) if (Shader.Find(spec.Shader) == null) bad.Add("The shader " + spec.Shader + " is missing or does not compile."); else if (AssetDatabase.LoadAssetAtPath<Material>(Made + "/" + spec.Name + ".mat") == null) bad.Add("The material " + spec.Name + " is missing from " + Made + ".");
            foreach (string path in Files()) { var go = AssetDatabase.LoadAssetAtPath<GameObject>(path); var info = go != null ? go.GetComponent<ModelInfo>() : null; if (info == null || info.Parts.Length == 0) bad.Add("The model " + Path.GetFileName(path) + " was not imported."); }
            return bad;
        }
    }

    /// <summary>The headset never asks for the desktop look, so its build need not spend minutes compiling it.</summary>
    sealed class LeaveOutDesktopLook : IPreprocessShaders
    {
        public int callbackOrder => 0;
        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (!shader.name.Contains("Chum/")) return; var word = new ShaderKeyword("CHUM_DESKTOP");
            for (int i = data.Count - 1; i >= 0; i--) if (data[i].buildTarget == BuildTarget.Android && data[i].shaderKeywordSet.IsEnabled(word)) data.RemoveAt(i);
        }
    }
}
