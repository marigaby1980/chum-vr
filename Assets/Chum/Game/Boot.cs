using System;
using System.Collections;
using System.IO;
using Chum.Presentation;
using Chum.Rendering;
using UnityEngine;
using UnityEngine.XR.Management;

namespace Chum.Game
{
    /// <summary>The only thing in the scene. Picks headset or keyboard, checks that everything the game needs is there, and starts it.</summary>
    public sealed class Boot : MonoBehaviour
    {
        /// <summary>Why the game did not start, in plain words. Null when it did.</summary>
        public static string Trouble { get; private set; }
        public static GameLoop Game { get; private set; }
        /// <summary>Tests put their own devices here before the scene loads.</summary>
        public static Func<IControls> Devices;
        /// <summary>Tests may also bring their own way into a game, and ask for the pictures of another machine.</summary>
        public static Func<IDoors> Entrance; public static QualityTier? Tier;
        /// <summary>Where the island and the player's settings are kept. Tests use a folder of their own.</summary>
        public static string Folder { get => folder ?? Application.persistentDataPath; set => folder = value; }
        static string folder;

        IEnumerator Start()
        {
            Trouble = null; Game = null; Application.runInBackground = true; Screen.sleepTimeout = SleepTimeout.NeverSleep; Physics.simulationMode = SimulationMode.Script; Physics.autoSyncTransforms = false; Physics.gravity = new Vector3(0, -9.81f, 0);
            bool headset = false;
            try { headset = XRGeneralSettings.Instance != null && XRGeneralSettings.Instance.Manager != null && XRGeneralSettings.Instance.Manager.activeLoader != null; } catch (Exception e) { Debug.LogWarning("The headset could not be asked: " + e.Message); }
            if (Application.isMobilePlatform && !headset && Devices == null) { Fail("The game did not find the headset. Restart the headset and open the game again."); yield break; }
            yield return null; // one frame, so that a slow first load does not become the first step of physics
            try { Open(headset); }
            catch (Exception e) { Debug.LogException(e); Fail("The game could not start.\n" + e.Message); }
        }

        void Open(bool headset)
        {
            ChumGraphics.Initialize(Tier ?? (Application.isMobilePlatform ? QualityTier.Quest : QualityTier.Desktop));
            var picture = Resources.Load<Texture2D>("Chum/Textures/Ui/ui_atlas"); var metrics = Resources.Load<TextAsset>("Chum/Textures/Ui/ui_metrics");
            if (picture == null || metrics == null) throw new FileNotFoundException("The lettering is missing: Assets/Chum/Resources/Chum/Textures/Ui should hold ui_atlas.png and ui_metrics.bytes. In Unity, right-click that folder and choose Reimport.");
            var paper = Resources.Load<Material>("Chum/Materials/Ui"); if (paper == null) { var shader = Shader.Find("Chum/Ui"); if (shader == null) throw new FileNotFoundException("The shader Chum/Ui is missing from the build. In Unity, choose Chum > Set up project, then build again."); paper = new Material(shader); }
            paper.mainTexture = picture;
            var devices = Devices != null ? Devices() : headset ? new XrControls() : (IControls)new DesktopControls();
            var atlas = new UiFontAtlas(metrics.bytes); Game = GameLoop.Create(transform, devices, Entrance != null ? Entrance() : new Doors(), atlas, paper, Path.Combine(Folder, "player.txt"));
            // At a desk the screen sets the pace, and the keys are on screen until the mouse is taken.
            if (Devices == null && devices is DesktopControls desk) { QualitySettings.vSyncCount = 1; DesktopHelp.Create(transform, Game.Rig.Eye, atlas, paper, desk, Game.Player.Settings, Game.Save); }
            Game.Boards.View.Version = Application.version; if (headset) FrameGuard.Create(transform, Game.Boards.View);
        }

        // A sentence in front of the eyes, made of nothing but a font, for the day when everything else is missing.
        void Fail(string why)
        {
            Trouble = why; Debug.LogError(why); var eye = Camera.main; if (eye == null) { eye = new GameObject("Eye").AddComponent<Camera>(); eye.tag = "MainCamera"; eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = new Color(0.03f, 0.07f, 0.09f); }
            var g = new GameObject("Trouble"); g.transform.SetParent(eye.transform, false); g.transform.localPosition = new Vector3(0, 0, 2); var t = g.AddComponent<TextMesh>(); var font = Resources.Load<Font>("Chum/Fonts/Body"); if (font != null) { t.font = font; g.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            t.text = Wrap(why, 42); t.fontSize = 64; t.characterSize = 0.018f; t.anchor = TextAnchor.MiddleCenter; t.alignment = TextAlignment.Center; t.color = new Color(0.95f, 0.92f, 0.86f);
        }

        static string Wrap(string text, int width)
        {
            var s = new System.Text.StringBuilder(); int line = 0;
            foreach (var word in text.Replace("\n", " \n ").Split(' ')) { if (word == "\n") { s.Append('\n'); line = 0; continue; } if (line > 0 && line + word.Length > width) { s.Append('\n'); line = 0; } s.Append(word).Append(' '); line += word.Length + 1; }
            return s.ToString();
        }

        void OnDestroy() { Game = null; }
    }
}
