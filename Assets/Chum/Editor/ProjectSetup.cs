using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace Chum.Editor
{
    /// <summary>
    /// Puts the whole project in order without a single click: headset support for the Quest, graphics, build settings, scene list. Runs
    /// by itself when the project loads, before every build, and from the menu. Running it again changes nothing.
    /// </summary>
    public static class ProjectSetup
    {
        public const string Scene = "Assets/Scenes/Main.unity", Loader = "UnityEngine.XR.OpenXR.OpenXRLoader", Quest = "com.unity.openxr.feature.metaquest";
        /// <summary>Two ways to help a Quest: draw the rim of the lens more coarsely, and ask for steady speed. FrameGuard uses them.</summary>
        const string Foveation = "com.unity.openxr.feature.foveatedrendering", Speed = "com.unity.openxr.feature.extension.performance_settings";
        /// <summary>What Meta takes for headset games: Android 12L at least (every Quest since the second has it), made for Android 14.</summary>
        const int OldestAndroid = 32, MetaAndroid = 34;
        static readonly string[] questControllers = { "com.unity.openxr.feature.input.oculustouch", "com.unity.openxr.feature.input.metaquestplus", "com.unity.openxr.feature.input.metaquestpro" };

        [InitializeOnLoadMethod]
        static void OnLoad()
        {
            // The editor is still importing at this point; settings assets can only be made once it is done.
            EditorApplication.delayCall += WhenReady;
        }

        static void WhenReady()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += WhenReady; return; }
            // Once per start of the editor, and after that only when something is missing: this also runs after every change to a script.
            if (!SessionState.GetBool("Chum.SetUp", false) || Problems().Count > 0) try { Apply(); SessionState.SetBool("Chum.SetUp", true); } catch (Exception e) { Debug.LogException(e); }
            var wrong = Problems(); if (wrong.Count > 0) Debug.LogWarning("CHUM is not completely set up yet. Choose Chum > Set up project to try again.\n- " + string.Join("\n- ", wrong));
            // An untouched project opens on an empty scene; the game's own is more useful.
            if (!Application.isBatchMode && EditorSceneManager.sceneCount == 1 && string.IsNullOrEmpty(EditorSceneManager.GetActiveScene().path) && !EditorSceneManager.GetActiveScene().isDirty) EditorSceneManager.OpenScene(Scene);
        }

        [MenuItem("Chum/Set up project")]
        static void FromMenu()
        {
            Apply(); var wrong = Problems();
            if (wrong.Count == 0) EditorUtility.DisplayDialog("CHUM", "Everything is in place. Open Assets/Scenes/Main and press Play, or build for Android to play on a Quest.", "Good");
            else EditorUtility.DisplayDialog("CHUM", "Still missing:\n\n- " + string.Join("\n- ", wrong), "Close");
        }

        public static void Apply()
        {
            // Only the Quest gets headset support. The PC version is played with keyboard and mouse, and must not start anybody's headset software.
            Player(); Icons(); global::Chum.Editor.Pipeline.PipelineSetup.EnsureAll(); Headsets(BuildTargetGroup.Android, questControllers); Shaders(); Scenes();
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ the steps

        static void Player()
        {
            var android = NamedBuildTarget.Android; PlayerSettings.colorSpace = ColorSpace.Linear;
            if (PlayerSettings.GetScriptingBackend(android) != ScriptingImplementation.IL2CPP) PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64; PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)OldestAndroid; PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)MetaAndroid; PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto;
            PlayerSettings.Android.forceInternetPermission = true; PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity; PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft; PlayerSettings.runInBackground = true; PlayerSettings.enableFrameTimingStats = true;
            if (PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android)) PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android); if (apis.Length != 1 || apis[0] != GraphicsDeviceType.Vulkan) PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            if (string.IsNullOrEmpty(PlayerSettings.GetApplicationIdentifier(android)) || PlayerSettings.GetApplicationIdentifier(android).StartsWith("com.DefaultCompany")) PlayerSettings.SetApplicationIdentifier(android, "com.chum.survival");
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            // Plain Mono for the PC: Unity's build machines can make it for Windows from a Mac or Linux, which IL2CPP cannot.
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone) != ScriptingImplementation.Mono2x) PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.resizableWindow = true;
        }

        /// <summary>The app's own icon (Tools/art/icon.py draws it): one picture for everything, and Android's two layers and round one besides.</summary>
        static void Icons()
        {
            Texture2D Picture(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Chum/Icon/" + name + ".png");
            Texture2D art = Picture("icon"), round = Picture("icon_round"), back = Picture("icon_back"), front = Picture("icon_front");
            if (art == null || round == null || back == null || front == null) return;
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { art }, IconKind.Any);
            var android = NamedBuildTarget.Android;
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(android))   // none where the editor cannot build for Android
            {
                var icons = PlayerSettings.GetPlatformIcons(android, kind);
                foreach (var icon in icons) if (icon.maxLayerCount > 1) icon.SetTextures(back, front); else icon.SetTexture(kind.ToString().Contains("Round") ? round : art);
                PlayerSettings.SetPlatformIcons(android, kind, icons);
            }
        }

        static XRGeneralSettingsPerBuildTarget Everything(bool create)
        {
            if (EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out XRGeneralSettingsPerBuildTarget all) && all != null) return all;
            string found = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(); if (found != null) all = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(found);
            if (all == null) { if (!create) return null; if (!AssetDatabase.IsValidFolder("Assets/XR")) AssetDatabase.CreateFolder("Assets", "XR"); all = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>(); AssetDatabase.CreateAsset(all, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset"); }
            if (create) EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, all, true);
            return all;
        }

        static void Headsets(BuildTargetGroup group, string[] controllers)
        {
            var all = Everything(true); if (!all.HasSettingsForBuildTarget(group)) all.CreateDefaultSettingsForBuildTarget(group); if (!all.HasManagerSettingsForBuildTarget(group)) all.CreateDefaultManagerSettingsForBuildTarget(group);
            var general = all.SettingsForBuildTarget(group); var manager = all.ManagerSettingsForBuildTarget(group); if (!general.InitManagerOnStart) { general.InitManagerOnStart = true; EditorUtility.SetDirty(general); }
            if (!HasLoader(manager)) XRPackageMetadataStore.AssignLoader(manager, Loader, group);
            if (!HasLoader(manager))
            {
                // The same thing by hand: on the very first start the editor may not know the package's loaders yet, and then drops the one it was given.
                if (!AssetDatabase.IsValidFolder("Assets/XR/Loaders")) { if (!AssetDatabase.IsValidFolder("Assets/XR")) AssetDatabase.CreateFolder("Assets", "XR"); AssetDatabase.CreateFolder("Assets/XR", "Loaders"); }
                string path = "Assets/XR/Loaders/OpenXRLoader.asset"; var loader = AssetDatabase.LoadAssetAtPath<OpenXRLoader>(path); if (loader == null) { loader = ScriptableObject.CreateInstance<OpenXRLoader>(); AssetDatabase.CreateAsset(loader, path); }
                manager.TryAddLoader(loader);
            }
            EditorUtility.SetDirty(manager); EditorUtility.SetDirty(all);

            FeatureHelpers.RefreshFeatures(group); foreach (string id in controllers.Concat(new[] { Quest, Foveation, Speed })) { var f = FeatureHelpers.GetFeatureWithIdForBuildTarget(group, id); if (f == null || f.enabled) continue; f.enabled = true; EditorUtility.SetDirty(f); }
            var open = OpenXRSettings.GetSettingsForBuildTargetGroup(group); if (open != null) { open.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced; open.depthSubmissionMode = OpenXRSettings.DepthSubmissionMode.None; EditorUtility.SetDirty(open); }
            // Without this the game would ask every owner of a Quest Pro whether it may watch their eyes.
            var lens = FeatureHelpers.GetFeatureWithIdForBuildTarget(group, Foveation); if (lens != null) { var so = new SerializedObject(lens); var eyes = so.FindProperty("useEyeTracking"); if (eyes != null && eyes.boolValue) { eyes.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(lens); } }
            // Whatever else this version of the package wants and can put right by itself.
            foreach (var rule in Issues(group)) if (rule.error && rule.fixIt != null && rule.fixItAutomatic) try { rule.fixIt(); } catch (Exception e) { Debug.LogWarning("Could not put this right: " + rule.message + " " + e.Message); }
        }

        static bool HasLoader(XRManagerSettings m) => m != null && m.activeLoaders.Any(l => l is OpenXRLoaderBase);
        /// <summary>The package's own complaints. Some of its rules look at whichever platform is selected instead of the one asked about, and fall over when that is the PC: so it is only asked while the headset is selected.</summary>
        static List<OpenXRFeature.ValidationRule> Issues(BuildTargetGroup group)
        {
            var l = new List<OpenXRFeature.ValidationRule>(); if (EditorUserBuildSettings.selectedBuildTargetGroup != group) return l;
            try { OpenXRProjectValidation.GetCurrentValidationIssues(l, group); } catch (Exception e) { Debug.LogWarning("CHUM: the headset package could not check itself: " + e.Message); }
            return l;
        }

        // These two are found by name at run time, which a build cannot see.
        static void Shaders()
        {
            var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").FirstOrDefault(); if (settings == null) return;
            var file = new SerializedObject(settings); var list = file.FindProperty("m_AlwaysIncludedShaders"); if (list == null) return;
            foreach (string name in new[] { "Chum/Ui", "Chum/Ghost" })
            {
                var shader = Shader.Find(name); if (shader == null) continue; bool there = false; for (int i = 0; i < list.arraySize; i++) there |= list.GetArrayElementAtIndex(i).objectReferenceValue == shader;
                if (!there) { list.InsertArrayElementAtIndex(list.arraySize); list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader; }
            }
            file.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Scenes() { if (!SceneListed() && AssetDatabase.LoadAssetAtPath<SceneAsset>(Scene) != null) EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) }; }
        static bool SceneListed() => EditorBuildSettings.scenes.Length > 0 && EditorBuildSettings.scenes[0].path == Scene && EditorBuildSettings.scenes[0].enabled;

        // ------------------------------------------------------------------ the check

        /// <summary>What still stands between this project and a working build, in plain words. Empty when nothing does. quest: a build for the headset.</summary>
        public static List<string> Problems(bool quest = true)
        {
            var bad = new List<string>(); void Need(bool ok, string otherwise) { if (!ok) bad.Add(otherwise); }
            Need(AssetDatabase.LoadAssetAtPath<SceneAsset>(Scene) != null, "The scene " + Scene + " is missing or could not be imported."); Need(SceneListed(), Scene + " is not the first scene in the build.");
            bad.AddRange(global::Chum.Editor.Pipeline.PipelineSetup.Problems());
            Need(PlayerSettings.colorSpace == ColorSpace.Linear, "The colour space is not Linear.");
#if !ENABLE_INPUT_SYSTEM
            bad.Add("The Input System is switched off: Player settings, Active Input Handling should say Input System Package.");
#endif
            foreach (var layer in new Dictionary<int, string> { { 6, "Locomotion" }, { 7, "Grabbable" }, { 8, "PlayerBody" }, { 9, "Creature" }, { 10, "Gore" }, { 11, "Board" }, { 12, "OwnHead" } }) Need(LayerMask.LayerToName(layer.Key) == layer.Value, "Layer " + layer.Key + " should be called " + layer.Value + ".");
            foreach (string file in new[] { "Chum/Textures/Ui/ui_atlas", "Chum/Textures/Ui/ui_metrics" }) Need(Resources.Load(file) != null, "Assets/Chum/Resources/" + file + " is missing.");
            foreach (string path in AssetDatabase.FindAssets("t:Shader", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath)) { var shader = AssetDatabase.LoadAssetAtPath<Shader>(path); Need(shader != null && !ShaderUtil.ShaderHasError(shader), "The shader " + path + " does not compile."); }
            if (quest)
            {
                Need(PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) == ScriptingImplementation.IL2CPP, "The scripting backend for Android is not IL2CPP."); Need(PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64, "The Android build is not ARM64 only.");
                Need((int)PlayerSettings.Android.minSdkVersion == OldestAndroid && (int)PlayerSettings.Android.targetSdkVersion == MetaAndroid && PlayerSettings.Android.preferredInstallLocation == AndroidPreferredInstallLocation.Auto,
                    "Meta's store takes headset games only with minimum API level " + OldestAndroid + ", target API level " + MetaAndroid + " and install location Automatic."); Need(PlayerSettings.Android.forceInternetPermission, "The Internet permission is off, so nobody could join.");
                Need(PlayerSettings.GetGraphicsAPIs(BuildTarget.Android).FirstOrDefault() == GraphicsDeviceType.Vulkan, "Vulkan is not the graphics interface for Android.");
                Headset(BuildTargetGroup.Android, "Android", bad);
                var meta = FeatureHelpers.GetFeatureWithIdForBuildTarget(BuildTargetGroup.Android, Quest); Need(meta != null && meta.enabled, "The OpenXR feature 'Meta Quest Support' is not switched on for Android.");
                Need(questControllers.Any(id => { var f = FeatureHelpers.GetFeatureWithIdForBuildTarget(BuildTargetGroup.Android, id); return f != null && f.enabled; }), "No Quest controller profile is switched on for Android.");
                foreach (var rule in Issues(BuildTargetGroup.Android)) if (rule.error) bad.Add("OpenXR says: " + rule.message);
            }
            return bad;
        }

        static void Headset(BuildTargetGroup group, string name, List<string> bad)
        {
            var all = Everything(false); var general = all != null && all.HasSettingsForBuildTarget(group) ? all.SettingsForBuildTarget(group) : null;
            if (general == null || !HasLoader(general.Manager)) bad.Add("OpenXR is not the headset loader for " + name + "."); else if (!general.InitManagerOnStart) bad.Add("The headset is not started together with the game on " + name + ".");
        }
    }
}
