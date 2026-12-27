using System.IO;
using System.Linq;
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
            Debug.Log("CHUM: setting the project up."); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); ProjectSetup.Apply(); AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); Check();
            Debug.Log("CHUM: everything the build needs is in place.");
        }

        public static void Check()
        {
            var wrong = ProjectSetup.Problems(); if (wrong.Count > 0) throw new BuildFailedException("CHUM cannot be built yet:\n- " + string.Join("\n- ", wrong));
        }
    }

    /// <summary>The same check for every other way of building, so that no build ever ends in a black headset.</summary>
    sealed class BeforeEveryBuild : IPreprocessBuildWithReport
    {
        public int callbackOrder => -1000;
        public void OnPreprocessBuild(BuildReport report) { if (report.summary.platform == BuildTarget.Android || BuildPipeline.GetBuildTargetGroup(report.summary.platform) == BuildTargetGroup.Standalone) CloudBuild.Check(); }
    }

    /// <summary>
    /// What Unity does not work out by itself: hearing games announce themselves on a home network needs two Wi-Fi permissions, and talking
    /// needs the microphone, which must not keep the game off headsets that have none.
    /// </summary>
    sealed class Permissions : IPostGenerateGradleAndroidProject
    {
        const string Android = "http://schemas.android.com/apk/res/android";
        public int callbackOrder => 100;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string file = Path.Combine(path, "src/main/AndroidManifest.xml"); if (!File.Exists(file)) throw new BuildFailedException("Unity did not write an Android manifest at " + file + ".");
            var doc = new XmlDocument(); doc.Load(file); var root = doc.DocumentElement;
            foreach (string p in new[] { "INTERNET", "ACCESS_NETWORK_STATE", "ACCESS_WIFI_STATE", "CHANGE_WIFI_MULTICAST_STATE", "RECORD_AUDIO", "MODIFY_AUDIO_SETTINGS" }) Add(doc, root, "uses-permission", "android.permission." + p);
            Add(doc, root, "uses-feature", "android.hardware.microphone").SetAttribute("required", Android, "false"); doc.Save(file);
        }

        static XmlElement Add(XmlDocument doc, XmlElement root, string tag, string name)
        {
            var there = root.GetElementsByTagName(tag).OfType<XmlElement>().FirstOrDefault(e => e.GetAttribute("name", Android) == name); if (there != null) return there;
            var made = doc.CreateElement(tag); made.SetAttribute("name", Android, name); root.AppendChild(made); return made;
        }
    }
}
