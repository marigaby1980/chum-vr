using UnityEngine;
using UnityEngine.InputSystem;

namespace Chum.Game
{
    /// <summary>What someone at a keyboard needs to know, over the picture: how to take the mouse, which keys do what, and the way out.</summary>
    sealed class DesktopHelp : MonoBehaviour
    {
        static readonly string[,] keys =
        {
            { "WASD, mouse", "walk and look" }, { "Space", "jump, and leap out of the water" }, { "Left / right click", "right / left hand grabs or lets go" },
            { "F, R", "swing and throw what you hold" }, { "E, Q", "use the right / left trigger" }, { "Tab, C", "pack and crafting" }, { "1 to 4", "holsters" },
            { "X, T", "clap, turn what you build" }, { "V", "talk, if your mic is set to push to talk" }, { "Esc, Alt + Enter", "free the mouse, window or full screen" },
        };

        DesktopControls controls; Font body, title; GUIStyle big, line, key, hint, button; Texture2D shade, dot;

        public static void Create(Transform parent, DesktopControls controls)
        {
            var help = new GameObject("Keys").AddComponent<DesktopHelp>(); help.transform.SetParent(parent, false); help.controls = controls;
        }

        void Awake()
        {
            body = Resources.Load<Font>("Chum/Fonts/Body"); title = Resources.Load<Font>("Chum/Fonts/Title");
            shade = Plain(new Color(0.04f, 0.07f, 0.09f, 0.82f)); dot = Plain(new Color(1, 0.96f, 0.9f, 0.7f));
        }

        static Texture2D Plain(Color c) { var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; t.SetPixel(0, 0, c); t.Apply(); return t; }

        void OnDestroy() { Destroy(shade); Destroy(dot); }

        void OnGUI()
        {
            if (big == null) Styles();
            float scale = Mathf.Min(Screen.height / 900f, Screen.width / 1200f), width = Screen.width / scale, height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            if (controls.Caught)
            {
                controls.Keep = default;
                GUI.DrawTexture(new Rect(width / 2 - 2, height / 2 - 2, 4, 4), dot);
                GUI.Label(new Rect(16, height - 34, 400, 24), "Esc: keys and quit", hint);
                return;
            }
            var panel = new Rect(width / 2 - 320, height / 2 - 270, 640, 540); GUI.DrawTexture(panel, shade);
            GUI.Label(new Rect(panel.x, panel.y + 14, panel.width, 58), "CHUM", big);
            GUI.Label(new Rect(panel.x, panel.y + 70, panel.width, 30), "Click anywhere to play", line);
            for (int i = 0; i < keys.GetLength(0); i++)
            {
                float y = panel.y + 116 + i * 34;
                GUI.Label(new Rect(panel.x + 30, y, 210, 30), keys[i, 0], key); GUI.Label(new Rect(panel.x + 258, y, 370, 30), keys[i, 1], line);
            }
            var quit = new Rect(panel.center.x - 90, panel.yMax - 62, 180, 42);
            // A click on the button must not first take the mouse. Input positions count from the bottom left, in screen pixels.
            controls.Keep = new Rect(quit.x * scale, Screen.height - quit.yMax * scale, quit.width * scale, quit.height * scale);
            if (GUI.Button(quit, "Quit game", button)) Application.Quit();
        }

        void Styles()
        {
            GUIStyle Text(Font f, int size, Color colour, TextAnchor at) => new GUIStyle(GUI.skin.label) { font = f, fontSize = size, alignment = at, wordWrap = false, normal = { textColor = colour } };
            big = Text(title, 46, new Color(0.93f, 0.32f, 0.27f), TextAnchor.MiddleCenter); line = Text(body, 20, new Color(0.93f, 0.9f, 0.84f), TextAnchor.MiddleLeft);
            key = Text(body, 20, new Color(1, 0.76f, 0.32f), TextAnchor.MiddleRight); hint = Text(body, 15, new Color(1, 0.96f, 0.9f, 0.65f), TextAnchor.MiddleLeft);
            button = new GUIStyle(GUI.skin.button) { font = body, fontSize = 20 };
        }
    }
}
