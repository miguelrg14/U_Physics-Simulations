// Miguel Rodríguez Gallego
using UnityEngine;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     Orthographic camera for 2D demos. It frames <see cref="View"/> (world units) in the part of the screen
    ///     left free by the settings panel, so the scene is never hidden behind it.
    ///     Middle or right drag pans, the wheel zooms around the mouse; R resets the view.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class Camera2D : MonoBehaviour
    {
        /// <summary> World rectangle that must be visible </summary>
        public Rect View = new Rect(-5, -5, 10, 10);
        public bool AllowPan = true;
        public bool AllowRightDragPan = false;

        Camera cam;
        float zoom = 1f;
        Vector2 pan;

        public Camera Camera => cam != null ? cam : cam = GetComponent<Camera>();

        void LateUpdate()
        {
            var c = Camera;
            c.orthographic = true;

            if (AllowPan && !LabInput.MouseOverPanel)
            {
                float scroll = LabInput.Scroll;
                if (Mathf.Abs(scroll) > 0f)
                {
                    // Zoom around the mouse: keep the point under it fixed
                    Vector3 before = c.ScreenToWorldPoint(LabInput.MousePosition);
                    zoom = Mathf.Clamp(zoom * Mathf.Pow(0.88f, scroll), 0.05f, 20f);
                    Apply(c);
                    Vector3 after = c.ScreenToWorldPoint(LabInput.MousePosition);
                    pan += (Vector2)(before - after);
                }
                if (LabInput.MiddleHeld || (AllowRightDragPan && LabInput.RightHeld))
                    pan -= LabInput.MouseDelta * (2f * c.orthographicSize / Mathf.Max(1, Screen.height));
            }
            if (LabInput.KeyDown(UnityEngine.InputSystem.Key.R) && LabInput.Shift)
            {
                zoom = 1f;
                pan = Vector2.zero;
            }

            Apply(c);
        }

        void Apply(Camera c)
        {
            // Fit View into the free fraction of the screen, then centre it there
            float free = Mathf.Max(0.2f, PanelGUI.FreeScreenFraction);
            float aspect = c.aspect * free;
            float size = Mathf.Max(View.height * 0.5f, View.width * 0.5f / aspect) * 1.05f * zoom;
            c.orthographicSize = size;

            float halfScreenWidth = size * c.aspect;
            // Shift the camera so View's centre sits in the middle of the free area:
            // the free area runs from left to left + free (fractions of the screen width)
            float left = PanelGUI.LeftScreenFraction;
            float freeCenter = left + free * 0.5f;
            float offset = halfScreenWidth * (1f - 2f * freeCenter);
            Vector2 center = View.center + pan;
            transform.position = new Vector3(center.x + offset, center.y, -10f);
            transform.rotation = Quaternion.identity;
        }
    }
}
