// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace PhysicsSim.NBody.Tests
{
    public class NBodyTests
    {
        static NBodySystem RandomCluster(int count, int seed)
        {
            var random = new Random(seed);
            var system = new NBodySystem { Softening = 0.1 };
            for (int i = 0; i < count; i++)
                system.Add(random.NextDouble() * 100 - 50, random.NextDouble() * 100 - 50,
                           random.NextDouble() - 0.5, random.NextDouble() - 0.5, 0.5 + random.NextDouble());
            return system;
        }

        static double Distance(NBodySystem s, int a, int b)
        {
            double dx = s.PositionX(a) - s.PositionX(b), dy = s.PositionY(a) - s.PositionY(b);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        [Test]
        public void ACircularOrbitStaysCircularForAHundredOrbits()
        {
            var s = new NBodySystem { Softening = 0 };
            s.Add(0, 0, 0, 0, 1000);
            Scenarios.Circular(s, 0, 0, 0, 0, 1000, 10, 0, 1e-6);
            double period = 2 * Math.PI * Math.Sqrt(1000.0 / 1000.0);
            double min = double.MaxValue, max = 0;
            for (int i = 0; i < (int)(100 * period / 0.005); i++)
            {
                s.Step(0.005);
                double r = Distance(s, 0, 1);
                min = Math.Min(min, r);
                max = Math.Max(max, r);
            }
            Assert.That(min, Is.GreaterThan(9.99));
            Assert.That(max, Is.LessThan(10.01));
        }

        [Test]
        public void BruteForceConservesMomentumToRoundingError()
        {
            var s = RandomCluster(60, 3);
            s.RemoveNetMomentum();
            for (int i = 0; i < 500; i++) s.Step(0.01);
            var (px, py) = s.Momentum();
            Assert.Less(Math.Sqrt(px * px + py * py), 1e-9);
        }

        [Test]
        public void TheSolarSystemKeepsItsEnergyWithVerlet()
        {
            var s = new NBodySystem();
            Scenarios.Load(s, Scenario.SolarSystem);
            double e0 = s.TotalEnergy();
            double worst = 0;
            for (int i = 0; i < 20000; i++)
            {
                s.Step(0.005);
                if (i % 100 == 0) worst = Math.Max(worst, Math.Abs(s.TotalEnergy() / e0 - 1));
            }
            Assert.Less(worst, 1e-3);
        }

        [Test]
        public void TheFigureEightReturnsToItsStartAfterOnePeriod()
        {
            var s = new NBodySystem();
            Scenarios.Load(s, Scenario.FigureEight);
            double x0 = s.PositionX(0), y0 = s.PositionY(0);
            const double dt = 0.0005;
            int steps = (int)Math.Round(Scenarios.FigureEightPeriod / dt);
            for (int i = 0; i < steps; i++) s.Step(dt);
            double dx = s.PositionX(0) - x0, dy = s.PositionY(0) - y0;
            Assert.Less(Math.Sqrt(dx * dx + dy * dy), 1e-3);
        }

        [Test]
        public void BarnesHutWithThetaZeroIsTheDirectSum()
        {
            var brute = RandomCluster(300, 7);
            var tree = brute.Clone();
            tree.Method = ForceMethod.BarnesHut;
            tree.Theta = 0;
            var a = new List<(double x, double y)>();
            var b = new List<(double x, double y)>();
            brute.CopyAccelerations(a);
            tree.CopyAccelerations(b);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].x, b[i].x, 1e-9 * (1 + Math.Abs(a[i].x)));
                Assert.AreEqual(a[i].y, b[i].y, 1e-9 * (1 + Math.Abs(a[i].y)));
            }
        }

        static double MeanRelativeError(NBodySystem s, double theta)
        {
            var tree = s.Clone();
            tree.Method = ForceMethod.BarnesHut;
            tree.Theta = theta;
            tree.ComputeAccelerations();
            double total = 0;
            for (int i = 0; i < tree.Count; i++)
            {
                var (ex, ey) = tree.ExactAcceleration(i);
                double dx = tree.AccelerationX(i) - ex, dy = tree.AccelerationY(i) - ey;
                total += Math.Sqrt(dx * dx + dy * dy) / Math.Sqrt(ex * ex + ey * ey);
            }
            return total / tree.Count;
        }

        [Test]
        public void BarnesHutErrorShrinksWithTheOpeningAngle()
        {
            var s = RandomCluster(800, 11);
            double coarse = MeanRelativeError(s, 1.0);
            double medium = MeanRelativeError(s, 0.5);
            double fine = MeanRelativeError(s, 0.25);
            Assert.Less(medium, coarse);
            Assert.Less(fine, medium);
            Assert.Less(medium, 0.03, "θ = 0.5 is within 3 % on average");
        }

        [Test]
        public void BarnesHutNeedsFarFewerInteractionsForManyBodies()
        {
            var s = RandomCluster(4000, 5);
            s.Method = ForceMethod.BarnesHut;
            s.Theta = 0.5;
            s.ComputeAccelerations();
            long brute = 4000L * 3999 / 2;
            Assert.Less(s.LastInteractions * 4, brute, $"{s.LastInteractions:N0} against {brute:N0}");
        }

        [Test]
        public void TheTreeRootHoldsTheTotalMassAtTheCentreOfMass()
        {
            var s = RandomCluster(500, 2);
            var tree = new QuadTree();
            var px = new double[s.Count];
            var py = new double[s.Count];
            var m = new double[s.Count];
            double total = 0;
            for (int i = 0; i < s.Count; i++) { px[i] = s.PositionX(i); py[i] = s.PositionY(i); m[i] = s.Mass(i); total += m[i]; }
            tree.Build(px, py, m, s.Count);
            var (cx, cy) = s.CenterOfMass();
            Assert.AreEqual(total, tree.RootMass, 1e-9);
            Assert.AreEqual(cx, tree.RootCenterX, 1e-9);
            Assert.AreEqual(cy, tree.RootCenterY, 1e-9);
        }

        [Test]
        public void BodiesOnTopOfEachOtherDoNotBreakTheTree()
        {
            var s = new NBodySystem { Method = ForceMethod.BarnesHut, Softening = 0.1 };
            for (int i = 0; i < 10; i++) s.Add(1, 1, 0, 0, 1);
            s.Add(5, 5, 0, 0, 1);
            Assert.DoesNotThrow(() => s.Step(0.01));
            for (int i = 0; i < s.Count; i++) Assert.IsFalse(double.IsNaN(s.PositionX(i)));
        }

        [Test]
        public void ThePredictionMatchesWhatTheSimulationThenDoes()
        {
            var s = new NBodySystem();
            Scenarios.Load(s, Scenario.BinaryStar);
            var paths = new List<List<(double x, double y)>>();
            OrbitPredictor.Predict(s, 0.004, 500, -1, paths);
            for (int i = 0; i < 500; i++) s.Step(0.004);
            for (int b = 0; b < s.Count; b++)
            {
                Assert.AreEqual(s.PositionX(b), paths[b][500].x, 1e-12);
                Assert.AreEqual(s.PositionY(b), paths[b][500].y, 1e-12);
            }
        }

        [Test]
        public void PathsRelativeToABodyKeepThatBodyStill()
        {
            var s = new NBodySystem();
            Scenarios.Load(s, Scenario.SolarSystem);
            var paths = new List<List<(double x, double y)>>();
            OrbitPredictor.Predict(s, 0.005, 400, 3, paths);
            foreach (var (x, y) in paths[3])
            {
                Assert.AreEqual(s.PositionX(3), x, 1e-9);
                Assert.AreEqual(s.PositionY(3), y, 1e-9);
            }
        }

        [Test]
        public void TheMoonStaysWithItsPlanet()
        {
            var s = new NBodySystem();
            Scenarios.Load(s, Scenario.SolarSystem);
            for (int i = 0; i < 10000; i++)
            {
                s.Step(0.005);
                Assert.Less(Distance(s, 3, 4), 0.6);
            }
        }
    }
}
