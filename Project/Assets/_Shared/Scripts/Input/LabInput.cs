// Miguel Rodríguez Gallego
using UnityEngine;
using UnityEngine.InputSystem;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     Thin, null-safe wrapper over the Input System devices, so demos read keys and the mouse in one line
    ///     and keep working when a device is missing (tests, WebGL before focus).
    /// </summary>
    public static class LabInput
    {
        public static bool KeyDown(Key key) => Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;

        public static bool KeyHeld(Key key) => Keyboard.current != null && Keyboard.current[key].isPressed;

        public static bool Shift => KeyHeld(Key.LeftShift) || KeyHeld(Key.RightShift);

        /// <summary> Mouse position in screen pixels, origin bottom-left (same as Camera.ScreenToWorldPoint) </summary>
        public static Vector2 MousePosition => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;

        public static Vector2 MouseDelta => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;

        /// <summary> Wheel movement in notches (positive = away from the user) </summary>
        public static float Scroll => Mouse.current != null ? Mouse.current.scroll.ReadValue().y / 120f : 0f;

        public static bool LeftDown => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public static bool LeftHeld => Mouse.current != null && Mouse.current.leftButton.isPressed;
        public static bool LeftUp => Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame;
        public static bool RightDown => Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
        public static bool RightHeld => Mouse.current != null && Mouse.current.rightButton.isPressed;
        public static bool MiddleHeld => Mouse.current != null && Mouse.current.middleButton.isPressed;

        /// <summary> True when the mouse is over the settings panel, so world clicks can be ignored </summary>
        public static bool MouseOverPanel => PanelGUI.MouseOverPanel(MousePosition);
    }
}
