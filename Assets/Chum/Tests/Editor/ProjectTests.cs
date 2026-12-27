using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Chum.Core;
using Chum.Game;
using Chum.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Chum.Tests
{
    /// <summary>Everything the game asks for by name really is in the project, and the project is ready to build.</summary>
    public sealed class ProjectTests
    {
        static void Nothing(IEnumerable<string> missing, string what) { var l = missing.Distinct().OrderBy(x => x).ToList(); Assert.IsEmpty(l, l.Count + " " + what + ":\n" + string.Join("\n", l)); }
        static IEnumerable<string> Code() => Directory.GetFiles("Assets/Chum", "*.cs", SearchOption.AllDirectories).Where(f => !f.Replace('\\', '/').Contains("/Tests/")).Select(File.ReadAllText);
        static IEnumerable<string> Named(string pattern) => Code().SelectMany(t => Regex.Matches(t, pattern).Cast<Match>()).Select(m => m.Groups[1].Value).Distinct();

        [Test]
        public void Every_model_is_there()
        {
            var names = new List<string> { "ape", "chum_bag", "flotsam_crate", "flotsam_barrel" };
            names.AddRange(ItemTable.All.Select(i => i.Model)); names.AddRange(CellTable.All.SelectMany(c => new[] { c.Model, c.Model + "_damaged" })); names.AddRange(StructureTable.All.Select(s => s.Model)); names.AddRange(MonsterTable.All.Select(m => m.Model));
            names.AddRange(NodeTable.All.SelectMany(n => n.Models)); names.AddRange(NodeTable.All.Select(n => NodeTable.DepletedModel(n.Kind))); names.AddRange(WorldGen.Props.Select(p => p.Model));
            Nothing(names.Where(n => !string.IsNullOrEmpty(n) && Resources.Load<GameObject>("Chum/Models/" + n) == null), "models are missing from Assets/Chum/Resources/Chum/Models");
        }

        [Test]
        public void Every_sound_is_there()
        {
            var names = Named("(?:Sound|SoundHere|SoundBank\\.\\w+|Play|PlayHere|PlayOn|Loop)\\((?:[^\"()]*\\? )?\"([a-z][a-z0-9_]+)\"").Concat(Named("sound = \"([a-z][a-z0-9_]+)\""));
            Nothing(names.Where(n => Resources.Load<AudioClip>("Chum/Audio/" + n) == null && Resources.Load<AudioClip>("Chum/Audio/" + n + "_1") == null), "sounds are missing from Assets/Chum/Resources/Chum/Audio");
        }

        [Test]
        public void The_lettering_has_every_icon()
        {
            Assert.IsNotNull(Resources.Load<Texture2D>("Chum/Textures/Ui/ui_atlas"), "ui_atlas.png is missing."); var data = Resources.Load<TextAsset>("Chum/Textures/Ui/ui_metrics"); Assert.IsNotNull(data, "ui_metrics.bytes is missing.");
            var atlas = new UiFontAtlas(data.bytes); Nothing(Named("\"(icon_[a-z_]+)\"").Where(n => !atlas.TryIcon(n, out _)), "icons are missing from the interface atlas");
        }

        [Test]
        public void Every_shader_compiles()
        {
            var bad = new List<string>();
            foreach (string path in AssetDatabase.FindAssets("t:Shader", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path); if (shader == null) { bad.Add(path + ": not imported"); continue; }
                foreach (var m in ShaderUtil.GetShaderMessages(shader)) if (m.severity == ShaderCompilerMessageSeverity.Error) bad.Add(path + "(" + m.line + "): " + m.message);
                if (ShaderUtil.ShaderHasError(shader)) bad.Add(path + ": has errors");
            }
            Nothing(bad, "shader errors");
        }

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
