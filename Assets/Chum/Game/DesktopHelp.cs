using System;
using Chum.Presentation;
using Chum.Rendering;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Chum.Game
{
    /// <summary>
    /// What a player at a desk sees over the picture: the keys while the mouse is free, a crosshair once the game has it. It is a board like all the
    /// others, held right in front of the lens, so it looks like the rest of the game and shows up wherever the camera is looked through.
    /// </summary>
    [DefaultExecutionOrder(31000)]
    public sealed class DesktopHelp : MonoBehaviour
    {
        const float Ahead = 0.07f; // past the near plane, and nearer than anything in the world comes

        readonly Board board = new Board(BoardId.Card); readonly KeysCard card = new KeysCard(); BoardSurface face; UiPainter painter; Camera eye; DesktopControls controls; PlayerSettings settings; Action save;
        (bool keys, bool full, int over, bool down, int speed, float wide, float high) drawn;

        public static DesktopHelp Create(Transform parent, Camera eye, UiFontAtlas atlas, Material paper, DesktopControls controls, PlayerSettings settings, Action save)
        {
            var help = new GameObject("Keys").AddComponent<DesktopHelp>(); help.transform.SetParent(parent, false); help.eye = eye; help.controls = controls; help.settings = settings; help.save = save; help.painter = new UiPainter(atlas);
            // After the darkness and the sign that hangs in it: the way out has to show even while nothing else does.
            help.face = BoardSurface.Create(help.transform, help.board, new UiMeshBuilder(atlas), new Material(paper) { name = "Ui over the picture", renderQueue = 4200 }); help.board.Open = true; controls.Speed = settings.MouseSpeed; return help;
        }

        void LateUpdate()
        {
            if (eye == null) return;
            float high = 2 * Ahead * Mathf.Tan(eye.fieldOfView * Mathf.Deg2Rad / 2), wide = high * eye.aspect, fit = KeysCard.Fit(high, wide); wide /= fit; high /= fit;
            var mouse = Mouse.current; bool keys = !controls.Caught, down = false; int over = 0;
            if (keys && drawn.keys && mouse != null)
            {
                var at = mouse.position.ReadValue(); down = mouse.leftButton.isPressed;
                if (UiHit.Action(board.List, (at.x / Screen.width - 0.5f) * wide, (at.y / Screen.height - 0.5f) * high, 0, out int action, out _)) over = action;
                if (mouse.leftButton.wasPressedThisFrame) Click(over);
            }
            // A click on a button must not hand the mouse to the game as well.
            controls.Keep = over != 0 && over != KeysCard.Play;
            var now = (keys, Screen.fullScreen, over, down, settings.MouseSpeed, wide, high);
            if (now != drawn)
            {
                drawn = now; var input = new UiInput { Hover = over, Press = down ? over : 0, Desktop = true, Time = Time.time }; card.Full = Screen.fullScreen; card.Speed = settings.MouseSpeed;
                if (keys) card.Draw(painter, board.List, input, wide, high); else KeysCard.Aim(painter, board.List, input, wide, high);
            }
            board.Position = (eye.transform.position + eye.transform.forward * Ahead).ToNumerics(); board.Rotation = eye.transform.rotation.ToNumerics(); board.Scale = fit; face.Show();
        }

        void Click(int action)
        {
            switch (action)
            {
                case KeysCard.Quit: Application.Quit(); break;
                case KeysCard.Window:
                    if (Screen.fullScreen) Screen.SetResolution(1280, 720, FullScreenMode.Windowed); else { var r = Screen.currentResolution; Screen.SetResolution(r.width, r.height, FullScreenMode.FullScreenWindow); }
                    break;
                case KeysCard.Slower: case KeysCard.Faster:
                    settings.MouseSpeed = Mathf.Clamp(settings.MouseSpeed + (action == KeysCard.Faster ? 1 : -1), 1, KeysCard.Fastest); controls.Speed = settings.MouseSpeed; save?.Invoke(); break;
            }
        }
    }
}
