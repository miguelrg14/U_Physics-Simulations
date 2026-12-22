// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Vehicle
{
    /// <summary> A flat place for the tests, as slippery as one says at each point </summary>
    public sealed class Plain : IGround
    {
        public Func<float, float, float> Friction = (x, z) => 1.05f;
        public Func<float, float, float> Shape = (x, z) => 0f;

        public float Height(float x, float z, out Vector3 normal, out float friction)
        {
            const float e = 0.05f;
            float h = Shape(x, z);
            normal = new Vector3(h - Shape(x + e, z), e, h - Shape(x, z + e)).normalized;
            friction = Friction(x, z);
            return h;
        }
    }

    /// <summary> A closed road over low hills, with the line of least bend through it and how fast each point can be taken </summary>
    public sealed class Circuit : IGround
    {
        public const float HalfWidth = 5.2f, Kerb = 1.1f, Asphalt = 1.05f, Grass = 0.45f;
        static readonly Vector2[] Knots =
        {
            new Vector2(-70, -86), new Vector2(0, -90), new Vector2(75, -88), new Vector2(128, -72), new Vector2(142, -28), new Vector2(112, 4), new Vector2(66, -6), new Vector2(34, -34),
            new Vector2(4, -22), new Vector2(14, 14), new Vector2(58, 40), new Vector2(98, 62), new Vector2(84, 100), new Vector2(36, 98), new Vector2(-14, 66), new Vector2(-42, 74),
            new Vector2(-74, 102), new Vector2(-116, 84), new Vector2(-120, 38), new Vector2(-88, 12), new Vector2(-92, -22), new Vector2(-132, -42), new Vector2(-124, -76),
        };

        public readonly Vector2[] Middle, Normal, Line;
        public readonly float[] Offset, Pace, Bend;
        public readonly float Spacing, Length;
        public int Count => Middle.Length;

        public Circuit(bool racingLine = true, float grip = Asphalt)
        {
            // Points at equal distances along a smooth curve through the knots
            var dense = new List<Vector2>();
            int n = Knots.Length;
            for (int i = 0; i < n; i++)
                for (int k = 0; k < 60; k++) dense.Add(Smooth(Knots[(i + n - 1) % n], Knots[i], Knots[(i + 1) % n], Knots[(i + 2) % n], k / 60f));
            float total = 0f;
            for (int i = 0; i < dense.Count; i++) total += Vector2.Distance(dense[i], dense[(i + 1) % dense.Count]);
            int count = Mathf.RoundToInt(total / 2.5f);
            Length = total;
            Spacing = total / count;
            Middle = new Vector2[count]; Normal = new Vector2[count]; Line = new Vector2[count];
            Offset = new float[count]; Pace = new float[count]; Bend = new float[count];
            float walked = 0f;
            for (int i = 0, d = 0; i < count; i++)
            {
                float want = i * Spacing, step;
                while (walked + (step = Vector2.Distance(dense[d % dense.Count], dense[(d + 1) % dense.Count])) < want) { walked += step; d++; }
                Middle[i] = Vector2.Lerp(dense[d % dense.Count], dense[(d + 1) % dense.Count], (want - walked) / step);
            }
            for (int i = 0; i < count; i++)
            {
                Vector2 t = (Middle[(i + 1) % count] - Middle[(i + count - 1) % count]).normalized;
                Normal[i] = new Vector2(t.y, -t.x); // to the right
            }
            if (racingLine) Straighten();
            for (int i = 0; i < count; i++) Line[i] = Middle[i] + Normal[i] * Offset[i];
            SetGrip(grip);
        }

        /// <summary> What the road grips: 1.05 dry, 0.6 in the rain </summary>
        public float Grip { get; private set; }

        public void SetGrip(float grip) { Grip = grip; FindPace(grip); }

        static Vector2 Smooth(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
            => 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));

        /// <summary> Moves each point across the road until the line bends as little as it can: wide, in to the apex, and wide again </summary>
        void Straighten()
        {
            const float room = HalfWidth - 1.15f;
            int n = Count;
            Vector2 P(int i) { i = ((i % n) + n) % n; return Middle[i] + Normal[i] * Offset[i]; }
            // First in long strides, for the long curves
            foreach (int stride in new[] { 8, 4, 2, 1 })
                for (int pass = 0; pass < 500; pass++)
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 g = P(i - 2 * stride) - 4f * P(i - stride) + 6f * P(i) - 4f * P(i + stride) + P(i + 2 * stride);
                        Offset[i] = Mathf.Clamp(Offset[i] - Vector2.Dot(g, Normal[i]) / 6f, -room, room);
                    }
        }

        /// <summary> As fast as the bend allows, and then only what the brakes and the engine can join together </summary>
        void FindPace(float grip)
        {
            int n = Count;
            float side = grip * Car.Gravity * 0.92f;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = Line[(i + n - 2) % n], b = Line[i], c = Line[(i + 2) % n];
                float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                Bend[i] = -2f * area / Mathf.Max(1e-3f, (b - a).magnitude * (c - b).magnitude * (c - a).magnitude); // to the right: positive
                Pace[i] = Mathf.Min(62f, Mathf.Sqrt(side / Mathf.Max(1e-4f, Mathf.Abs(Bend[i]))));
            }
            for (int lap = 0; lap < 2; lap++)
            {
                for (int i = n - 1; i >= 0; i--) Pace[i] = Mathf.Min(Pace[i], Join(Pace[(i + 1) % n], i, side, 0.82f * side, 100f));
                for (int i = 0; i < n; i++) Pace[(i + 1) % n] = Mathf.Min(Pace[(i + 1) % n], Join(Pace[i], (i + 1) % n, side, 0.6f * side, 215f));
            }
        }

        /// <summary> Speed one point away: the grip used to turn is not there to speed up or brake </summary>
        float Join(float v, int at, float side, float most, float power)
        {
            float used = Mathf.Clamp01(v * v * Mathf.Abs(Bend[at]) / side);
            float free = Mathf.Min(most * Mathf.Sqrt(1f - used * used), power / Mathf.Max(5f, v) * (power > 200f ? 1f : 100f));
            return Mathf.Sqrt(v * v + 2f * free * Spacing);
        }

        /// <summary> Low hills. The road follows them </summary>
        public static float Hills(float x, float z) => 2.2f * Mathf.Sin(x * 0.021f + 0.6f) * Mathf.Cos(z * 0.026f) + 1.1f * Mathf.Sin(x * 0.043f - z * 0.031f);

        [ThreadStatic] static int hint;

        /// <summary> Metres to the right of the middle of the road, and the nearest point of it </summary>
        public float Across(float x, float z, out int nearest) => Across(x, z, ref hint, out nearest);

        float Across(float x, float z, ref int from, out int nearest)
        {
            var p = new Vector2(x, z);
            int n = Count, best = Mathf.Clamp(from, 0, n - 1);
            float d = (Middle[best] - p).sqrMagnitude;
            // Nearly always it is next to the last one
            for (int way = -1; way <= 1; way += 2)
                while (true) { int k = (best + way + n) % n; float e = (Middle[k] - p).sqrMagnitude; if (e >= d) break; d = e; best = k; }
            if (d > 144f) for (int i = 0; i < n; i++) { float e = (Middle[i] - p).sqrMagnitude; if (e < d) { d = e; best = i; } }
            from = nearest = best;
            return Vector2.Dot(p - Middle[best], Normal[best]);
        }

        public float Height(float x, float z, out Vector3 normal, out float friction)
        {
            const float e = 0.2f;
            float h = Hills(x, z);
            normal = new Vector3(h - Hills(x + e, z), e, h - Hills(x, z + e)).normalized;
            float d = Across(x, z, out int near);
            friction = Mathf.Abs(d) < HalfWidth + Kerb && (Middle[near] - new Vector2(x, z)).sqrMagnitude < 64f ? Grip : Grass * Grip / Asphalt;
            return h;
        }
    }

    /// <summary> Looks at a point ahead on the line and goes to it, no faster than the line says </summary>
    public sealed class Driver
    {
        public int Near;
        public float Worst; // farthest from the line, in metres
        public int Laps;
        public double LapTime, LastLap, BestLap;
        float steer;

        public void Take(Car car, Circuit road, float dt, float nerve = 1f)
        {
            int n = road.Count, before = Near;
            road.Across(car.Position.x, car.Position.z, out Near);
            LapTime += dt;
            if (before > n * 3 / 4 && Near < n / 4) { Laps++; LastLap = LapTime; if (Laps > 1) BestLap = BestLap > 0 ? Math.Min(BestLap, LapTime) : LapTime; LapTime = 0; }
            float v = Mathf.Max(0f, car.Speed), ahead = 3.5f + 0.32f * v;
            Vector2 at = Point(road, ahead / road.Spacing), here = new Vector2(car.Position.x, car.Position.z), to = at - here;
            Vector3 f = car.Forward;
            var way = new Vector2(f.x, f.z).normalized;
            float side = to.x * way.y - to.y * way.x, far = to.magnitude;
            // The circle that goes through here, looking this way, and through that point
            float bend = 2f * side / Mathf.Max(1f, far * far);
            float drift = v > 4f ? Mathf.Atan2(Vector3.Dot(car.Velocity, car.Rotation * Vector3.right), v) : 0f;
            float want = Mathf.Atan(bend * car.WheelBase) + (v * bend - car.Turning.y) * 0.08f;
            float over = 0f;
            if (v > 4f)
            {
                // Turning the wheels more than what grips the most is no use. If the tail goes, this is also what
                // points them to where the car really goes
                float goes = Mathf.Atan2(Vector3.Dot(car.Velocity, car.Rotation * Vector3.right) + car.Turning.y * car.Wheels[0].Mount.z, v), most = Tyre.Peak * 1.05f;
                over = Mathf.Max(0f, Mathf.Abs(want - goes) - most);
                want = Mathf.Clamp(want, goes - most, goes + most);
            }
            steer = Mathf.MoveTowards(steer, Mathf.Clamp(want / Car.MostSteer, -1f, 1f), dt * 7f);
            car.Steer = steer;
            Worst = Mathf.Max(Worst, Mathf.Abs(Vector2.Dot(here - road.Line[Near], road.Normal[Near])));
            float pace = nerve * Speed(road, 0.09f * v / road.Spacing);
            float gap = pace - v;
            car.Throttle = Mathf.Clamp01(0.25f + gap * 0.6f) * (gap > -0.5f ? 1f : 0f) * Mathf.Clamp01(1.6f - 6f * Mathf.Abs(drift)) * Mathf.Clamp01(1f - over * 8f);
            car.Brake = Mathf.Clamp01((-gap - 0.3f) * 0.45f);
            car.HandBrake = 0f;
            car.Reverse = false;
        }

        Vector2 Point(Circuit r, float steps) { int i = (int)steps; return Vector2.Lerp(r.Line[(Near + i) % r.Count], r.Line[(Near + i + 1) % r.Count], steps - i); }
        float Speed(Circuit r, float steps) { int i = (int)steps; return Mathf.Lerp(r.Pace[(Near + i) % r.Count], r.Pace[(Near + i + 1) % r.Count], steps - i); }

        public void Start(Circuit road, Car car, int at)
        {
            Near = at; LapTime = 0; Worst = 0f; Laps = 0; LastLap = BestLap = 0; steer = 0f;
            Vector2 p = road.Line[at], q = road.Line[(at + 2) % road.Count], d = q - p;
            road.Across(p.x, p.y, out Near);
            car.Place(new Vector3(p.x, Circuit.Hills(p.x, p.y), p.y), Mathf.Atan2(d.x, d.y), 0f);
        }
    }
}
