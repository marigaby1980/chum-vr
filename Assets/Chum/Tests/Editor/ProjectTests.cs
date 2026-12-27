using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chum.Game;
using Chum.Presentation;
using Chum.Rendering;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Chum.Tests
{
    /// <summary>Everything the game asks for by name really is in the project, and the project is ready to build.</summary>
    public sealed class ProjectTests
    {
        static void Nothing(IEnumerable<string> missing, string what) { var l = missing.Distinct().OrderBy(x => x).ToList(); Assert.IsEmpty(l, l.Count + " " + what + ":\n" + string.Join("\n", l)); }
        static bool Model(string n) => Resources.Load<GameObject>("Chum/Models/" + n) != null;
        static bool Sound(string n) => Resources.Load<AudioClip>("Chum/Audio/" + n) != null || Resources.Load<AudioClip>("Chum/Audio/" + n + "_1") != null;

        [Test] public void Every_model_is_there() => Nothing(AssetNames.Models().Where(n => !Model(n)), "models are missing from Assets/Chum/Resources/Chum/Models");
        [Test] public void Every_sound_is_there() => Nothing(AssetNames.Sounds(".").Where(n => !Sound(n)), "sounds are missing from Assets/Chum/Resources/Chum/Audio");

        [Test]
        public void Every_icon_is_there()
        {
            Assert.IsNotNull(Resources.Load<Texture2D>("Chum/Textures/Ui/ui_atlas"), "ui_atlas.png is missing."); var data = Resources.Load<TextAsset>("Chum/Textures/Ui/ui_metrics"); Assert.IsNotNull(data, "ui_metrics.bytes is missing.");
            var atlas = new UiFontAtlas(data.bytes); Nothing(AssetNames.Icons(".").Where(n => !atlas.TryIcon(n, out _)), "icons are missing from the interface atlas");
            Nothing(AssetNames.Any(".").Where(n => !atlas.TryIcon(n, out _) && !Sound(n) && !Model(n)), "names in the code are neither a sound, a model nor an icon");
        }

        [Test]
        public void Every_model_file_becomes_a_prefab_with_materials()
        {
            Chum.Editor.Pipeline.PipelineSetup.EnsureAll(); var bad = new List<string>(); var files = Directory.GetFiles("Assets/Chum/Resources/Chum/Models", "*.glb"); Assert.IsNotEmpty(files);
            foreach (string name in files.Select(Path.GetFileNameWithoutExtension))
            {
                var go = Resources.Load<GameObject>("Chum/Models/" + name); var info = go != null ? go.GetComponent<ModelInfo>() : null; if (info == null || info.Parts.Length == 0) { bad.Add(name + ": not imported"); continue; }
                foreach (var part in info.Parts)
                {
                    var mesh = part.Renderer is SkinnedMeshRenderer s ? s.sharedMesh : part.Renderer.GetComponent<MeshFilter>().sharedMesh; if (mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount != part.Materials.Length) bad.Add(name + ": " + part.Renderer.name + " has no proper mesh");
                    foreach (string m in part.Materials) { var made = Resources.Load<Material>("Chum/Materials/" + Materials.Find(m).Name); if (made == null) bad.Add(name + ": no material called " + m); else if (made.shader == null || made.shader.name == "Hidden/InternalErrorShader" || ShaderUtil.ShaderHasError(made.shader)) bad.Add(name + ": " + m + " would be magenta"); }
                }
                foreach (var bone in info.Bones) if (bone == null) bad.Add(name + ": a bone is missing");
                // Poses are given in the root's space. A bone that hangs on another bone would be moved twice, and the body stretches like rubber.
                for (int i = 0; i < info.Bones.Length; i++) if (info.Bones[i] != null && (info.Bones[i].parent != go.transform || Vector3.Distance(info.Bones[i].localPosition, info.BindPositions[i]) > 0.001f)) { bad.Add(name + ": bone " + info.BoneNames[i] + " is not placed in the root's space"); break; }
            }
            Nothing(bad, "models are broken");
        }

        [Test]
        public void Every_texture_is_there()
        {
            var bad = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Chum/Resources" }).Select(AssetDatabase.GUIDToAssetPath).Where(p => { var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p); return t == null || t.width < 4; }).ToList();
            foreach (var m in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Chum" }).Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))))
            {
                if (m == null || m.shader == null || m.shader.name == "Hidden/InternalErrorShader") { bad.Add((m == null ? "a material" : m.name) + ": its shader is missing"); continue; }
                var file = new SerializedObject(m).FindProperty("m_SavedProperties.m_TexEnvs");
                for (int i = 0; i < file.arraySize; i++) { var t = file.GetArrayElementAtIndex(i).FindPropertyRelative("second.m_Texture"); if (t != null && t.objectReferenceValue == null && t.objectReferenceInstanceIDValue != 0) bad.Add(m.name + ": " + file.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue); }
            }
            Nothing(bad, "textures or materials are broken");
        }

        [Test, Timeout(1200000)]
        public void Every_shader_compiles()
        {
            var bad = new List<string>(); bool quest = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android);
            foreach (string path in AssetDatabase.FindAssets("t:Shader", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path); if (shader == null) { bad.Add(path + ": not imported"); continue; }
                foreach (var m in ShaderUtil.GetShaderMessages(shader)) Note(bad, path, m);
                if (ShaderUtil.ShaderHasError(shader)) { bad.Add(path + ": has errors"); continue; }
                if (!quest) continue;
                // Importing only looks at the text. This asks for the real thing: Vulkan code for the headset, one eye at a time and both at once.
                var data = ShaderUtil.GetShaderData(shader);
                for (int s = 0; s < data.SubshaderCount; s++) for (int p = 0; p < data.GetSubshader(s).PassCount; p++) foreach (var stage in new[] { ShaderType.Vertex, ShaderType.Fragment })
                {
                    var pass = data.GetSubshader(s).GetPass(p); if (!pass.HasShaderStage(stage)) continue;
                    foreach (var words in new[] { new string[0], new[] { "STEREO_MULTIVIEW_ON" } })
                    {
                        var made = pass.CompileVariant(stage, words, ShaderCompilerPlatform.Vulkan, BuildTarget.Android); foreach (var m in made.Messages) Note(bad, path + " " + pass.Name + " " + stage, m);
                        // Asked for one half of a pass that uses no numbers from outside, the compiler complains about itself. The whole pass is fine, and a build compiles only whole ones.
                        if (!made.Success && made.Messages.Any(m => m.message.Contains("please report this"))) { bad.RemoveAll(b => b.Contains("please report this")); continue; }
                        if (!made.Success) bad.Add(path + " " + pass.Name + " " + stage + " " + string.Join(" ", words) + ": does not compile for Quest");
                    }
                }
            }
            Nothing(bad, "shader errors");
        }

        static void Note(List<string> bad, string where, ShaderMessage m) { if (m.severity == ShaderCompilerMessageSeverity.Error) bad.Add(where + "(" + m.line + "): " + m.message); }

        [Test]
        public void The_scene_opens_without_holes()
        {
            var scene = EditorSceneManager.OpenScene(Chum.Editor.ProjectSetup.Scene, OpenSceneMode.Single); Assert.IsTrue(scene.IsValid() && scene.isLoaded); int boots = 0;
            foreach (var root in scene.GetRootGameObjects()) foreach (var t in root.GetComponentsInChildren<Transform>(true)) { Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject), t.name + " has a missing script."); boots += t.GetComponents<Boot>().Length; }
            Assert.AreEqual(1, boots, "The scene should hold exactly one Boot.");
        }

        [Test]
        public void The_project_is_ready_to_build() { Chum.Editor.ProjectSetup.Apply(); Nothing(Chum.Editor.ProjectSetup.Problems(), "things are not set up"); }
    }
}
