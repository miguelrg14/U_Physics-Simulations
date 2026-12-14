// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.NBody
{
    public enum Scenario { SolarSystem, FigureEight, BinaryStar, Galaxy }

    /// <summary> Starting conditions of the demo, in units where G = 1 </summary>
    public static class Scenarios
    {
        /// <summary> Period of the figure-eight choreography (Chenciner &amp; Montgomery, 2000) </summary>
        public const double FigureEightPeriod = 6.32591398;

        public static string Label(Scenario s) => s switch
        {
            Scenario.SolarSystem => "Solar system",
            Scenario.FigureEight => "Figure eight",
            Scenario.BinaryStar => "Binary star",
            _ => "Galaxy",
        };

        public static void Load(NBodySystem system, Scenario scenario, int galaxyStars = 1500, int seed = 1)
        {
            system.Clear();
            system.G = 1.0;
            switch (scenario)
            {
                case Scenario.SolarSystem: SolarSystem(system); break;
                case Scenario.FigureEight: FigureEight(system); break;
                case Scenario.BinaryStar: BinaryStar(system); break;
                default: Galaxy(system, galaxyStars, seed); break;
            }
            system.RemoveNetMomentum();
        }

        /// <summary> Adds a body on a circular orbit around (cx, cy, cvx, cvy) of mass <paramref name="centralMass"/> </summary>
        public static int Circular(NBodySystem system, double cx, double cy, double cvx, double cvy, double centralMass,
                                   double radius, double angle, double m, bool clockwise = false)
        {
            double speed = Math.Sqrt(system.G * centralMass / radius);
            double x = cx + Math.Cos(angle) * radius, y = cy + Math.Sin(angle) * radius;
            double sign = clockwise ? -1 : 1;
            double vx = cvx - Math.Sin(angle) * speed * sign, vy = cvy + Math.Cos(angle) * speed * sign;
            return system.Add(x, y, vx, vy, m);
        }

        static void SolarSystem(NBodySystem s)
        {
            s.Softening = 0.01;
            const double sun = 1000;
            s.Add(0, 0, 0, 0, sun);
            // Neighbouring planets sit more than four mutual Hill radii apart; closer than about 3.5 they end up
            // in close encounters that fling the moon away (an earlier version of this scene did exactly that)
            Circular(s, 0, 0, 0, 0, sun, 8, 0.0, 0.3);
            Circular(s, 0, 0, 0, 0, sun, 15, 2.0, 1);
            int earth = Circular(s, 0, 0, 0, 0, sun, 26, 4.0, 3);
            // The moon orbits the third planet at about a sixth of its Hill radius (≈ 2.6), where its orbit is stable
            Circular(s, s.PositionX(earth), s.PositionY(earth), s.VelocityX(earth), s.VelocityY(earth), 3, 0.4, 0.0, 0.01);
            Circular(s, 0, 0, 0, 0, sun, 44, 1.0, 2);
        }

        static void FigureEight(NBodySystem s)
        {
            // Three equal masses chasing each other along one figure-eight curve
            s.Softening = 0.0;
            const double x = 0.97000436, y = -0.24308753, vx = -0.93240737, vy = -0.86473146;
            s.Add(x, y, -vx / 2, -vy / 2, 1);
            s.Add(-x, -y, -vx / 2, -vy / 2, 1);
            s.Add(0, 0, vx, vy, 1);
        }

        static void BinaryStar(NBodySystem s)
        {
            s.Softening = 0.01;
            // Two stars on a circular mutual orbit, a planet around both and one around a single star
            const double m1 = 300, m2 = 200, separation = 6;
            double total = m1 + m2;
            double speed = Math.Sqrt(s.G * total / separation);
            double r1 = separation * m2 / total, r2 = separation * m1 / total;
            s.Add(-r1, 0, 0, -speed * m2 / total, m1);
            s.Add(r2, 0, 0, speed * m1 / total, m2);
            Circular(s, 0, 0, 0, 0, total, 22, 1.0, 1);
            Circular(s, r2, 0, 0, speed * m1 / total, m2, 1.2, 0.0, 0.05);
        }

        static void Galaxy(NBodySystem s, int stars, int seed)
        {
            // A heavy core and a disc of light stars on near-circular orbits, two arms of extra density
            s.Softening = 0.3;
            var random = new Random(seed);
            const double core = 4000, starMass = 0.2, radius = 40;
            s.Add(0, 0, 0, 0, core);
            for (int i = 0; i < stars; i++)
            {
                double r = 3 + Math.Pow(random.NextDouble(), 0.7) * radius;
                double arm = (random.Next(2) * Math.PI) + r * 0.12;
                double angle = random.NextDouble() < 0.5 ? random.NextDouble() * Math.PI * 2 : arm + (random.NextDouble() - 0.5) * 0.6;
                // Mass inside the orbit: the core plus the share of the disc closer in
                double enclosed = core + starMass * stars * (r / (radius + 3));
                Circular(s, 0, 0, 0, 0, enclosed, r, angle, starMass);
            }
        }
    }
}
