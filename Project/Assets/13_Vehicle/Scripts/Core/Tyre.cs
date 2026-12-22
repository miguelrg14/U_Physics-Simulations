// Miguel Rodríguez Gallego
using UnityEngine;

namespace PhysicsSim.Vehicle
{
    /// <summary>
    ///     What a tyre gives for what it slips. Rubber does not hold until it breaks: it always slips a little to push, gives
    ///     the most at some 10 % of slip, and less when it slides for good.
    /// </summary>
    public static class Tyre
    {
        /// <summary> Metres that the tyre rolls until it has bent as much as it will: force does not come at once </summary>
        public const float Relaxation = 0.25f;
        public const float NominalLoad = 3100f;
        const float B = 14f, C = 1.55f, E = 0.25f;

        /// <summary> The magic formula of Pacejka: share of the grip for a slip (0.1: 10 %) </summary>
        public static float Curve(float slip)
        {
            float x = B * slip;
            return Mathf.Sin(C * Mathf.Atan(x - E * (x - Mathf.Atan(x))));
        }

        /// <summary> Slip at which it gives the most </summary>
        public static readonly float Peak = FindPeak();

        static float FindPeak()
        {
            float best = 0f, at = 0f;
            for (float s = 0.01f; s < 0.5f; s += 0.001f) if (Curve(s) > best) { best = Curve(s); at = s; }
            return at;
        }

        /// <summary> Twice the load is not twice the grip: that is why a car that leans grips less </summary>
        public static float Grip(float friction, float load) => friction * Mathf.Clamp(1f - 0.17f * (load / NominalLoad - 1f), 0.6f, 1.15f);

        /// <summary> Force along and across for a slip along and across: both share the same grip </summary>
        public static Vector2 Force(Vector2 slip, float friction, float load)
        {
            float s = slip.magnitude;
            if (s < 1e-6f || load <= 0f) return Vector2.zero;
            return slip * (Curve(s) / s * Grip(friction, load) * load);
        }
    }
}
