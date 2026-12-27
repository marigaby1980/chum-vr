using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Chum.Editor
{
    /// <summary>For Unity's build service, where nobody is there to click. Pre-export method name: Chum.Editor.CloudBuild.PreExport</summary>
    public static class CloudBuild
    {
        public static void PreExport()
        {
            Debug.Log("CHUM: setting the project up.");
            // A headset, and Meta's upload page, only take a build that is numbered higher than the one before: the minutes since 2026 began.
            PlayerSettings.Android.bundleVersionCode = (int)(DateTime.UtcNow - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMinutes; Debug.Log("CHUM: this is build " + PlayerSettings.Android.bundleVersionCode + ".");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); ProjectSetup.Apply(); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); Link(); Check(EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android);
            Debug.Log("CHUM: everything the build needs is in place.");
        }

        /// <summary>
        /// Room codes go through Unity's online service, which wants to know the project a game belongs to. The files of this project do not say it,
        /// because anybody may read them. The build service says it twice: in the environment variable CHUM_UNITY_PROJECT of the configuration, and
        /// in a note of its own, which it only writes once the pre-export method is over. Without it everything but room codes works.
        /// </summary>
        internal static bool Link()
        {
            const string note = "Assets/__UnityCloud__/Resources/UnityCloudBuildManifest.json.txt", number = "([0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})";
            if (string.IsNullOrEmpty(Application.cloudProjectId))
            {
                var id = Regex.Match(Environment.GetEnvironmentVariable("CHUM_UNITY_PROJECT") ?? "", "^" + number + "$");
                if (!id.Success && File.Exists(note)) id = Regex.Match(File.ReadAllText(note), "\"projectId\"\\s*:\\s*\"(?:[^\"/]*/)?" + number + "\"");
                var player = Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings");
                if (id.Success && player != null)
                {
                    var file = new SerializedObject(player); var field = file.FindProperty("cloudProjectId"); var on = file.FindProperty("cloudEnabled");
                    if (field != null) field.stringValue = id.Groups[1].Value; if (on != null) on.boolValue = true; file.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets();
                }
            }
            bool known = !string.IsNullOrEmpty(Application.cloudProjectId); Debug.Log(known ? "CHUM: this build knows its Unity project, room codes can work." : "CHUM: this build does not know its Unity project yet; without it room codes will not work."); return known;
        }

        public static void Check(bool quest)
        {
            var wrong = ProjectSetup.Problems(quest); if (wrong.Count > 0) throw new BuildFailedException("CHUM cannot be built yet:\n- " + string.Join("\n- ", wrong));
        }
    }

    /// <summary>The same check for every other way of building, so that no build ever ends in a black headset.</summary>
    sealed class BeforeEveryBuild : IPreprocessBuildWithReport
    {
        public int callbackOrder => -1000;
        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android && BuildPipeline.GetBuildTargetGroup(report.summary.platform) != BuildTargetGroup.Standalone) return;
            // Half an hour of a build machine for a game in which nobody can meet anybody would be a waste.
            CloudBuild.Check(report.summary.platform == BuildTarget.Android); if (!CloudBuild.Link() && Directory.Exists("Assets/__UnityCloud__")) throw new BuildFailedException("CHUM: the build service did not say which Unity project this game belongs to, so room codes could not work.");
        }
    }

    /// <summary>Writes the manifest that really went into the game file to the log. A build machine's files are gone afterwards, its log is not.</summary>
    sealed class AfterEveryAndroidBuild : IPostprocessBuildWithReport
    {
        public int callbackOrder => 1000;
        public void OnPostprocessBuild(BuildReport report)
        {
            const string gradle = "Library/Bee/Android/Prj"; if (report.summary.platform != BuildTarget.Android || !Directory.Exists(gradle)) return;
            string packed = Directory.GetFiles(gradle, "AndroidManifest.xml", SearchOption.AllDirectories).Select(f => f.Replace('\\', '/')).Where(f => f.Contains("/launcher/build/intermediates/") && f.Contains("manifest"))
                .OrderByDescending(f => f.Contains("/packaged_manifests/") ? 2 : f.Contains("/merged_manifests/") ? 1 : 0).FirstOrDefault();
            Debug.Log(packed == null ? "CHUM: the packed manifest was not found." : "CHUM: this manifest is in the game file (" + packed + "):\n" + File.ReadAllText(packed));
        }
    }

    /// <summary>
    /// What Unity does not work out by itself: hearing games announce themselves on a home network needs two Wi-Fi permissions, talking
    /// needs the microphone, which must not keep the game off headsets that have none, and Meta wants the game kept out of the list of recent apps.
    /// </summary>
    sealed class Manifest : IPostGenerateGradleAndroidProject
    {
        const string Android = "http://schemas.android.com/apk/res/android";
        public int callbackOrder => 100;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string file = Path.Combine(path, "src/main/AndroidManifest.xml"); if (!File.Exists(file)) throw new BuildFailedException("Unity did not write an Android manifest at " + file + ".");
            var doc = new XmlDocument(); doc.Load(file); var root = doc.DocumentElement;
            foreach (string p in new[] { "INTERNET", "ACCESS_NETWORK_STATE", "ACCESS_WIFI_STATE", "CHANGE_WIFI_MULTICAST_STATE", "RECORD_AUDIO", "MODIFY_AUDIO_SETTINGS" }) Add(doc, root, "uses-permission", "android.permission." + p);
            Add(doc, root, "uses-feature", "android.hardware.microphone").SetAttribute("required", Android, "false");
            var starts = root.GetElementsByTagName("activity").OfType<XmlElement>().Where(a => a.GetElementsByTagName("action").OfType<XmlElement>().Any(e => e.GetAttribute("name", Android) == "android.intent.action.MAIN")).ToList();
            if (starts.Count == 0) throw new BuildFailedException("Nothing in " + file + " starts the game."); foreach (var a in starts) a.SetAttribute("excludeFromRecents", Android, "true");
            doc.Save(file);
        }

        static XmlElement Add(XmlDocument doc, XmlElement root, string tag, string name)
        {
            var there = root.GetElementsByTagName(tag).OfType<XmlElement>().FirstOrDefault(e => e.GetAttribute("name", Android) == name); if (there != null) return there;
            var made = doc.CreateElement(tag); made.SetAttribute("name", Android, name); root.AppendChild(made); return made;
        }
    }
}
