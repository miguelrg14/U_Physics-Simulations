// Miguel Rodríguez Gallego
using UnityEngine;

namespace PhysicsSim.Afloat
{
    /// <summary> Hands on the helm: sails a boat to a mark, or keeps its head to the sea </summary>
    public sealed class Pilot
    {
        /// <summary> No boat sails closer to the wind than this </summary>
        public const float Close = 48f * Mathf.Deg2Rad;
        public int Tack = 1, Tacks;
        public float Course;
        float since;

        public static float Around(float a) { while (a > Mathf.PI) a -= 2f * Mathf.PI; while (a < -Mathf.PI) a += 2f * Mathf.PI; return a; }

        public static void Steer(Body b, float course)
        {
            float off = Around(course - b.Yaw), turning = (b.Turn * b.Spin).y;
            b.Helm = Mathf.Clamp(off * 1.8f - turning * 1.1f, -1f, 1f);
            // Going backwards the rudder works the other way
            if (b.Speed < -0.15f) b.Helm = -b.Helm;
        }

        /// <summary> Sheets in or out for the wind there is, eases when it lays the boat over, and leans out </summary>
        public static void Trim(Body b, Vector3 wind)
        {
            Vector3 a = Quaternion.Inverse(b.Turn) * (wind - b.Velocity);
            float from = Mathf.Abs(Mathf.Atan2(-a.x, -a.z)), over = Mathf.Max(0f, Mathf.Abs(b.Heel) - 0.25f);
            foreach (var s in b.Sails) s.Sheet = Mathf.Clamp(from - 0.33f + over * 3f, 0.12f, 1.5f);
            // Against the heel, and against the way it is going (the roll rate is minus Spin.z)
            float want = Mathf.Clamp(-b.Heel * 4f + b.Spin.z * 2f, -1f, 1f);
            // Without wind to lean against they sit on the windward side
            b.Crew = Mathf.MoveTowards(b.Crew, want, 0.02f);
        }

        /// <summary> To a mark, zigzagging when it lies where the wind comes from </summary>
        public void Sail(Body b, Vector3 mark, float windFrom, Vector3 wind, float dt)
        {
            Vector3 to = mark - b.Position;
            float bearing = Mathf.Atan2(to.x, to.z), off = Around(bearing - windFrom);
            since += dt;
            if (Mathf.Abs(off) > Close) Course = bearing;
            else
            {
                // Change tack when the mark is well over on the other side
                if (off * Tack < -0.62f && since > 6f) { Tack = -Tack; since = 0f; Tacks++; }
                Course = windFrom + Tack * Close;
            }
            if (Mathf.Abs(off) > Close) Tack = off >= 0f ? 1 : -1;
            Steer(b, Course);
            Trim(b, wind);
        }

        /// <summary> Bows into the waves with just enough way on to steer </summary>
        public static void HeadToSea(Body b, float wavesTowards, float speed = 2f)
        {
            Steer(b, wavesTowards + Mathf.PI);
            b.Throttle = Mathf.Clamp(0.45f + (speed - b.Speed) * 0.5f, 0.1f, 1f);
        }
    }
}
