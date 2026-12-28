using System;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Chum.Game
{
    /// <summary>Keyboard and mouse, for playing without a headset. Click to hand the mouse to the game, Esc to get it back.</summary>
    public sealed class DesktopControls : IControls
    {
        readonly StringBuilder typed = new StringBuilder(); Keyboard listening; bool caught;
        public bool Headset => false;
        /// <summary>The mouse belongs to the game: it looks around and clicks are hands.</summary>
        public bool Caught => caught;
        /// <summary>The pointer is over a button: a click is meant for that and leaves the mouse free.</summary>
        public bool Keep;
        /// <summary>Of the mouse, 1 to 9. Two steps double it.</summary>
        public int Speed = 5;
#pragma warning disable 67
        public event Action<System.Numerics.Vector3, System.Numerics.Quaternion> HeadMoved;
#pragma warning restore 67

        /// <summary>Hands the mouse to the game.</summary>
        public void Take() { caught = true; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; typed.Clear(); }

        void Text(char c) { if (!char.IsControl(c)) typed.Append(c); }

        public void Read(ControlFrame f)
        {
            var k = Keyboard.current; var m = Mouse.current; f.HeadTracked = true; f.Keys = default; f.Typed = ""; f.Erase = f.Enter = false;
            if (k != listening) { if (listening != null) listening.onTextInput -= Text; listening = k; if (k != null) k.onTextInput += Text; }
            if (k == null || m == null) return;
            bool clicked = m.leftButton.wasPressedThisFrame && !Keep;
            if (k.escapeKey.wasPressedThisFrame || !Application.isFocused) { caught = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            else if (clicked && !caught) { Take(); return; }
            f.Typed = typed.ToString(); typed.Clear(); f.Erase = k.backspaceKey.wasPressedThisFrame; f.Enter = k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame;
            if (!caught) return;
            var look = m.delta.ReadValue() * (0.09f * Mathf.Pow(2, (Speed - 5) / 2f)); float wheel = m.scroll.ReadValue().y;
            f.Keys = new Keys
            {
                Look = new System.Numerics.Vector2(look.x, look.y),
                Move = new System.Numerics.Vector2((k.dKey.isPressed ? 1 : 0) - (k.aKey.isPressed ? 1 : 0), (k.wKey.isPressed ? 1 : 0) - (k.sKey.isPressed ? 1 : 0)),
                Jump = k.spaceKey.isPressed, ClickLeft = m.leftButton.isPressed, ClickRight = m.rightButton.isPressed, Swing = k.fKey.isPressed, Throw = k.rKey.isPressed, TriggerRight = k.eKey.isPressed, TriggerLeft = k.qKey.isPressed,
                Pack = k.tabKey.isPressed, Craft = k.cKey.isPressed, Clap = k.xKey.isPressed, Turn = k.tKey.isPressed, Talk = k.vKey.isPressed,
                Holster = k.digit1Key.isPressed ? 1 : k.digit2Key.isPressed ? 2 : k.digit3Key.isPressed ? 3 : k.digit4Key.isPressed ? 4 : 0, Wheel = wheel > 0.01f ? 1 : wheel < -0.01f ? -1 : 0,
            };
        }

        public void Vibrate(int hand, float strength) { }
        public void Close() { if (listening != null) listening.onTextInput -= Text; listening = null; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
    }
}
