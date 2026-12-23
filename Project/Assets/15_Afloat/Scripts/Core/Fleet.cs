// Miguel Rodríguez Gallego
using UnityEngine;

namespace PhysicsSim.Afloat
{
    /// <summary> The boats of the demo: their lines, weights, keels, sails and engines </summary>
    public static class Fleet
    {
        public static readonly Lines Fishing = new Lines { Length = 9f, Beam = 3.3f, Depth = 1.45f, Stern = 0.72f, BowPower = 2.3f, SternPower = 3f, Round = 0.32f, Sheer = 0.55f, Rocker = 0.35f };
        public static readonly Lines Dinghy = new Lines { Length = 4.2f, Beam = 1.6f, Depth = 0.52f, Stern = 0.75f, BowPower = 2.1f, SternPower = 2.5f, Round = 0.2f, Sheer = 0.12f, Rocker = 0.16f };
        public static readonly Lines Barge = new Lines { Length = 16f, Beam = 6f, Depth = 1.8f, Stern = 0.85f, BowPower = 7f, SternPower = 7f, Round = 0.07f, Sheer = 0.12f, Rocker = 0.5f };

        /// <summary> Floating upright: volume under the water line, and where its centre is </summary>
        public static Displaced Upright(Solid solid, float draught) => Displaced.Under(solid.Points, solid.Triangles, draught, true);

        public static float DraughtFor(Solid solid, float volume)
        {
            float a = solid.Low.y, b = solid.High.y;
            for (int i = 0; i < 26; i++) { float m = (a + b) / 2f; if (Displaced.Under(solid.Points, solid.Triangles, m).Volume < volume) a = m; else b = m; }
            return a;
        }

        /// <summary> A shaped hull weighing what it displaces at its draught, trimmed level, placed at rest </summary>
        static Body Shaped(Lines lines, float mass, float height, string name, Vector3 gyration = default)
        {
            var hull = lines.Make(-1f, 1f, 14, 4);
            float draught = DraughtFor(hull, mass / Sea.Density);
            var under = Upright(hull, draught);
            if (gyration == default) gyration = new Vector3(lines.Length * 0.25f, lines.Length * 0.25f, lines.Beam * 0.38f);
            var b = new Body(hull, mass, new Vector3(0f, height, under.Centre.z), gyration) { Lines = lines, Shaped = true, Name = name };
            // A part of the damping that would stop it from swinging at all
            float bg = height - under.Centre.y;
            float Critical(float inertia, float stiffness) => 2f * Mathf.Sqrt(inertia * mass * Sea.G * Mathf.Max(0.2f, stiffness));
            b.Damping = new Vector3(0.18f * Critical(b.Inertia.x * 1.1f, under.InertiaPitch / under.Volume - bg), 0f, 0.11f * Critical(b.Inertia.z * 1.3f, under.InertiaRoll / under.Volume - bg));
            return b.Place(new Vector3(0f, -draught, 0f));
        }

        public static Body NewFishing()
        {
            var b = Shaped(Fishing, 11000f, 0.65f, "Fishing boat");
            b.Thrust = 9000f; b.Pitch = 8f; b.Propeller = new Vector3(0f, 0.15f, -4.1f);
            b.Fins.Add(new Fin { At = new Vector3(0f, 0.25f, -4.45f), Area = 0.45f, Aspect = 2f, Steers = true });
            b.Fins.Add(new Fin { At = new Vector3(0f, 0.1f, -2.6f), Area = 1.2f, Aspect = 0.5f });
            return b;
        }

        public const float Crew = 150f, DinghyHull = 100f;

        public static Body NewDinghy()
        {
            var b = Shaped(Dinghy, DinghyHull + Crew, 0.36f, "Dinghy", new Vector3(1.1f, 1.1f, 0.65f));
            b.CrewMass = Crew; b.CrewReach = 0.95f; b.HelmRange = 0.6f;
            b.Added = new Vector3(0.4f, 0.8f, 0.05f); b.AddedSpin = new Vector3(0.6f, 0.1f, 0.3f);
            b.Pressure = 0.35f; b.Radiation = 0.15f; b.Damping.z *= 3f;
            float z = b.Gravity.z;
            b.Fins.Add(new Fin { At = new Vector3(0f, -0.35f, z + 0.1f), Area = 0.32f, Aspect = 3.5f });
            b.Fins.Add(new Fin { At = new Vector3(0f, -0.15f, -2.15f), Area = 0.11f, Aspect = 3f, Steers = true });
            b.Sails.Add(new Sail { Area = 6.5f, Aspect = 4f, Height = 2.5f, Mast = z + 0.45f, Foot = 2.1f });
            b.Sails.Add(new Sail { Area = 2.4f, Aspect = 3.5f, Height = 1.8f, Mast = z + 1.45f, Foot = 1.1f });
            return b;
        }

        public static Body NewBarge()
        {
            var b = Shaped(Barge, 68000f, 1.25f, "Barge");
            b.Fins.Add(new Fin { At = new Vector3(0f, 0.3f, -7.4f), Area = 1.6f, Aspect = 1f });
            b.Added = new Vector3(0.6f, 0.9f, 0.1f);
            return b;
        }

        /// <summary> The barge's hull as a coaster with its hold in one or in several pieces </summary>
        public static Body NewCoaster(int compartments)
        {
            var b = NewBarge(); b.Name = "Coaster";
            b.Bulkheads(compartments);
            return b;
        }

        /// <summary> Opens a hole low in the side, at s along the boat </summary>
        public static void Hole(Body b, float s, float area)
        {
            var c = b.Compartments[Mathf.Clamp(Mathf.FloorToInt((s + 0.9f) / 1.8f * b.Compartments.Count), 0, b.Compartments.Count - 1)];
            c.Hole = new Vector3(b.Lines.Width(s, 0.25f), 0.25f, s * b.Lines.Length / 2f); c.HoleArea = area;
        }

        public static Vector3 Wind(float speed, float from) => new Vector3(-Mathf.Sin(from), 0f, -Mathf.Cos(from)) * speed;

        /// <summary> A box of one density, as a fraction of water's </summary>
        public static Body NewBox(Vector3 size, float density, string name = "Box")
        {
            var hull = Solid.Box(size);
            var b = new Body(hull, hull.Volume * Sea.Density * density, Vector3.zero) { Name = name };
            b.Added = new Vector3(0.3f, 0.5f, 0.3f); b.AddedSpin = new Vector3(0.2f, 0.2f, 0.2f);
            return b.Place(new Vector3(0f, size.y * (0.5f - density), 0f));
        }

        public static Body NewBall(float radius, float density)
        {
            var hull = Solid.Ball(radius, 10, 8);
            var b = new Body(hull, hull.Volume * Sea.Density * density, Vector3.zero, Vector3.one * (radius * 0.63f)) { Name = "Buoy" };
            return b.Place(Vector3.zero);
        }
    }
}
