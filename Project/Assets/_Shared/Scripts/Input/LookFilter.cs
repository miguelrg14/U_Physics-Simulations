// Miguel Rodríguez Gallego
using UnityEngine;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     Mouse movement made fit to turn a camera. A frame that takes long gathers the movement of all that time and would turn
    ///     the view at once by what nobody saw coming, so such a frame only counts for the time a usual one takes. Browsers and
    ///     captured cursors also report a jump of hundreds of pixels now and then: one that comes from nowhere is dropped.
    /// </summary>
    public class LookFilter
    {
        /// <summary> Pixels per second no hand gets to from a standstill in one frame </summary>
        public const float Jump = 9000f;
        const int Settle = 2; // frames

        float usual = 1f / 60f, pace;
        bool wasLocked, doubted;
        int settling;

        /// <param name="moved"> What the mouse moved since the last frame, in pixels </param>
        /// <param name="dt"> How long the last frame took, in seconds </param>
        public Vector2 Step(Vector2 moved, float dt, bool locked)
        {
            dt = Mathf.Clamp(dt, 1f / 500f, 1f);
            // Capturing or freeing the cursor moves it to the centre, and that is reported as movement
            if (locked != wasLocked) { wasLocked = locked; settling = Settle; }
            float allowed = Mathf.Max(1f / 30f, usual * 1.5f);
            usual = Mathf.Lerp(usual, Mathf.Min(dt, 0.1f), 0.1f);
            if (settling > 0) { settling--; pace = 0f; doubted = false; return Vector2.zero; }

            float speed = moved.magnitude / Mathf.Max(dt, 1f / 120f);
            bool odd = speed > Jump && speed > pace * 4f;
            pace = odd ? pace : Mathf.Max(speed, pace * Mathf.Exp(-dt * 8f));
            // Once is a fault; twice in a row is a very quick hand
            if (odd && !doubted) { doubted = true; return Vector2.zero; }
            if (odd) pace = speed;
            doubted = false;
            return dt > allowed ? moved * (allowed / dt) : moved;
        }
    }
}
