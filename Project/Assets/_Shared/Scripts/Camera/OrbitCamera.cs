// Miguel Rodríguez Gallego
using UnityEngine;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     3D camera that orbits a target: right drag to orbit, middle drag to pan, wheel to zoom.
    ///     Ignores the mouse while it is over the settings panel.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class OrbitCamera : MonoBehaviour
    {
        public Vector3 Target = Vector3.zero;
        public float Distance = 10f;
        public float Yaw = 30f;
        public float Pitch = 25f;
        public float MinDistance = 1f;
        public float MaxDistance = 200f;
        public float OrbitSpeed = 0.25f;

        void LateUpdate()
        {
            if (!LabInput.MouseOverPanel)
            {
                if (LabInput.RightHeld)
                {
                    Vector2 delta = LabInput.MouseDelta;
                    Yaw += delta.x * OrbitSpeed;
                    Pitch = Mathf.Clamp(Pitch - delta.y * OrbitSpeed, -89f, 89f);
                }
                if (LabInput.MiddleHeld)
                {
                    Vector2 delta = LabInput.MouseDelta * (Distance * 0.0015f);
                    Target -= transform.right * delta.x + transform.up * delta.y;
                }
                float scroll = LabInput.Scroll;
                if (Mathf.Abs(scroll) > 0f)
                    Distance = Mathf.Clamp(Distance * Mathf.Pow(0.88f, scroll), MinDistance, MaxDistance);
            }

            var rotation = Quaternion.Euler(Pitch, Yaw, 0f);
            transform.SetPositionAndRotation(Target - rotation * Vector3.forward * Distance, rotation);
        }
    }
}
