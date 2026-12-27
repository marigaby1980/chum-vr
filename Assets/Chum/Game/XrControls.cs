using System;
using Chum.Rendering;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR.OpenXR.Input;

namespace Chum.Game
{
    /// <summary>Any OpenXR headset and its two controllers. Bindings go by usage, so new controllers work without being named here.</summary>
    public sealed class XrControls : IControls
    {
        sealed class Side
        {
            public InputAction Position, Rotation, Tracked, Grip, Trigger, Stick, StickClick, Primary, Secondary, Haptic; public System.Numerics.Quaternion ToPalm; public float BuzzedAt;
        }
        readonly Side[] sides = new Side[2]; readonly InputActionMap map = new InputActionMap("Chum"); readonly InputAction head, headRotation;

        public bool Headset => true;
        public event Action<System.Numerics.Vector3, System.Numerics.Quaternion> HeadMoved;

        public XrControls()
        {
            head = Add("Head", "<XRHMD>/centerEyePosition", "Vector3"); headRotation = Add("HeadRotation", "<XRHMD>/centerEyeRotation", "Quaternion");
            for (int i = 0; i < 2; i++)
            {
                string hand = "<XRController>{" + (i == 0 ? "LeftHand" : "RightHand") + "}/", n = i == 0 ? "Left" : "Right";
                sides[i] = new Side
                {
                    Position = Add(n + "Position", hand + "devicePosition", "Vector3"), Rotation = Add(n + "Rotation", hand + "deviceRotation", "Quaternion"), Tracked = Add(n + "Tracked", hand + "isTracked", "Button"),
                    Grip = Add(n + "Grip", hand + "{Grip}", "Axis"), Trigger = Add(n + "Trigger", hand + "{Trigger}", "Axis"), Stick = Add(n + "Stick", hand + "{Primary2DAxis}", "Vector2"), StickClick = Add(n + "StickClick", hand + "{Primary2DAxisClick}", "Button"),
                    Primary = Add(n + "Primary", hand + "{PrimaryButton}", "Button"), Secondary = Add(n + "Secondary", hand + "{SecondaryButton}", "Button"), Haptic = map.AddAction(n + "Haptic", InputActionType.PassThrough, hand + "{Haptic}"),
                    // The grip pose has its axis along a held stick; the game wants fingers forward and the back of the hand up.
                    ToPalm = Rot.Look(new System.Numerics.Vector3(0, -1, 0), new System.Numerics.Vector3(i == 0 ? -1 : 1, 0, 0)),
                };
            }
            map.Enable(); InputSystem.onAfterUpdate += AfterUpdate;
        }

        InputAction Add(string name, string path, string type) => map.AddAction(name, InputActionType.Value, path, expectedControlLayout: type);

        // The head is read once more right before drawing: the difference is what keeps the world still when you turn your head.
        void AfterUpdate() { if (InputState.currentUpdateType == InputUpdateType.BeforeRender) HeadMoved?.Invoke(head.ReadValue<Vector3>().ToNumerics(), Sane(headRotation.ReadValue<Quaternion>())); }

        static System.Numerics.Quaternion Sane(Quaternion q) => q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w < 0.5f ? System.Numerics.Quaternion.Identity : q.ToNumerics();

        public void Read(ControlFrame f)
        {
            f.HeadTracked = head.activeControl != null || head.controls.Count > 0; f.Head = head.ReadValue<Vector3>().ToNumerics(); f.HeadRotation = Sane(headRotation.ReadValue<Quaternion>());
            for (int i = 0; i < 2; i++)
            {
                var s = sides[i]; ref var h = ref f.Hands[i]; bool there = s.Position.controls.Count > 0;
                // A hand that is out of sight for a moment stays where it was instead of jumping to the floor.
                if (there && s.Tracked.ReadValue<float>() > 0.5f) { h.Position = s.Position.ReadValue<Vector3>().ToNumerics(); h.Rotation = System.Numerics.Quaternion.Normalize(Sane(s.Rotation.ReadValue<Quaternion>()) * s.ToPalm); h.Tracked = true; }
                else if (!there) h.Tracked = false;
                h.Grip = s.Grip.ReadValue<float>(); h.Trigger = s.Trigger.ReadValue<float>(); h.Stick = new System.Numerics.Vector2(s.Stick.ReadValue<Vector2>().x, s.Stick.ReadValue<Vector2>().y);
                h.StickClick = s.StickClick.IsPressed(); h.Primary = s.Primary.IsPressed(); h.Secondary = s.Secondary.IsPressed();
            }
        }

        public void Vibrate(int hand, float strength)
        {
            var s = sides[hand]; if (strength < 0.02f || Time.unscaledTime - s.BuzzedAt < 0.03f || s.Haptic.controls.Count == 0) return;
            s.BuzzedAt = Time.unscaledTime; OpenXRInput.SendHapticImpulse(s.Haptic, strength, 0.045f, s.Haptic.controls[0].device);
        }

        public void Close() { InputSystem.onAfterUpdate -= AfterUpdate; map.Disable(); map.Dispose(); }
    }
}
