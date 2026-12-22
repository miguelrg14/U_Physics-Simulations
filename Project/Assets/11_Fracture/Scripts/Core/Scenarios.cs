// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.Fracture
{
    public enum Scenario
    {
        /// <summary> A slab standing on the ground, hit from the side </summary>
        Slab,

        /// <summary> A beam held at one end only, with its own weight </summary>
        Beam,

        /// <summary> A plate with a cut in one edge, pulled from above and below </summary>
        Plate,

        /// <summary> An arch over a gap, with a weight dropped on it </summary>
        Bridge,
    }

    public static class Scenarios
    {
        public const double BeamHeight = 0.6, BeamBase = 2.6;
        public const double PlateWidth = 3, PlateHeight = 3.4, PlateBottom = 0.6, PullSpeed = 0.06;

        /// <summary> Most tension at the root of a beam that holds its own weight: 3 ρ g L² / h, from beam theory </summary>
        public static double BeamTension(double length, double height, double density, double gravity) => 3 * density * gravity * length * length / height;

        public static Solid Make(Scenario scenario, int grains, int regularity, double unevenness, double strength, double extra, int seed)
        {
            Solid s;
            switch (scenario)
            {
                case Scenario.Slab:
                    s = New(Shape.Box(-1.6, 0, 1.6, 3.6), grains, regularity, unevenness, seed);
                    Hold(s, (x, y) => y < 0.12);
                    break;
                case Scenario.Beam:
                {
                    double length = extra;
                    s = New(Shape.Box(-0.5, BeamBase, length, BeamBase + BeamHeight), grains, regularity, unevenness, seed);
                    Hold(s, (x, y) => x < 0);
                    break;
                }
                case Scenario.Plate:
                    s = New(Shape.Box(-PlateWidth / 2, PlateBottom, PlateWidth / 2, PlateBottom + PlateHeight), grains, regularity, unevenness, seed);
                    s.GravityY = 0;
                    double middle = PlateBottom + PlateHeight / 2;
                    if (extra > 0) s.Cut(-PlateWidth / 2 - 1, middle, -PlateWidth / 2 + extra, middle);
                    Hold(s, (x, y) => Math.Abs(y - middle) > PlateHeight / 2 - 0.15);
                    for (int i = 0; i < s.Count; i++)
                        if (s.Held[i]) s.HeldVY[i] = PullSpeed * Math.Sign(s.Y[i] - middle);
                    break;
                default:
                {
                    var shape = Shape.Box(-3.6, 0, 3.6, 2.9);
                    shape.HoleRadius = 2.35;
                    shape.HoleY = 0;
                    s = New(shape, grains, regularity, unevenness, seed);
                    Hold(s, (x, y) => y < 0.15);
                    break;
                }
            }
            s.Strength = strength;
            if (s.GravityY != 0) s.Settle(scenario == Scenario.Beam ? 0.5 : 0.15);
            return s;
        }

        static Solid New(Shape shape, int grains, int regularity, double unevenness, int seed) =>
            new Solid(Grains.Fill(shape, grains, regularity, seed), unevenness, seed);

        static void Hold(Solid s, Func<double, double, bool> where)
        {
            for (int i = 0; i < s.Count; i++) s.Held[i] = where(s.X[i], s.Y[i]);
        }

        /// <summary> A steel ball, 7,800 kg/m³ </summary>
        public static Ball Ball(double x, double y, double vx, double vy, double radius) =>
            new Ball { X = x, Y = y, VX = vx, VY = vy, Radius = radius, Mass = 7800 * Math.PI * radius * radius };
    }
}
