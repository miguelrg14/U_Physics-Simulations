// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace PhysicsSim.Fracture.Tests
{
    public class GrainTests
    {
        [TestCase(0)]
        [TestCase(3)]
        public void Grains_FillTheBoxExactly(int regularity)
        {
            var grains = Grains.Fill(Shape.Box(-1, 0, 2, 1.5), 300, regularity, 1);
            Assert.AreEqual(4.5, grains.Sum(g => g.Area), 1e-6);
            Assert.That(grains.Count, Is.InRange(250, 330));
            foreach (var g in grains)
                for (int k = 0; k < g.X.Length; k++)
                {
                    Assert.That(g.X[k], Is.InRange(-1 - 1e-6, 2 + 1e-6));
                    Assert.That(g.Y[k], Is.InRange(-1e-6, 1.5 + 1e-6));
                }
        }

        [Test]
        public void Neighbours_AgreeOnTheSideTheyShare()
        {
            var grains = Grains.Fill(Shape.Box(0, 0, 2, 2), 200, 1, 2);
            for (int i = 0; i < grains.Count; i++)
                for (int k = 0; k < grains[i].X.Length; k++)
                {
                    int j = grains[i].Across[k];
                    double length = Side(grains[i], k);
                    if (j < 0 || length < 1e-6) continue;
                    int back = Array.IndexOf(grains[j].Across, i);
                    Assert.GreaterOrEqual(back, 0);
                    Assert.AreEqual(length, Side(grains[j], back), 1e-6);
                }
        }

        static double Side(Grain g, int k)
        {
            int q = (k + 1) % g.X.Length;
            return Math.Sqrt(Math.Pow(g.X[q] - g.X[k], 2) + Math.Pow(g.Y[q] - g.Y[k], 2));
        }

        [Test]
        public void AHole_IsLeftEmpty()
        {
            var shape = Shape.Box(-3, 0, 3, 2.5);
            shape.HoleRadius = 2;
            var grains = Grains.Fill(shape, 500, 1, 3);
            // The side of a grain is straight and the arch is not, so a little may be missing or left over
            Assert.AreEqual(shape.Area, grains.Sum(g => g.Area), shape.Area * 0.01);
            foreach (var g in grains)
                Assert.Greater(Math.Sqrt(g.CenterX * g.CenterX + g.CenterY * g.CenterY), 2.0);
        }
    }

    public class SolidTests
    {
        static Solid Box(int grains, double width, double height, int seed = 1)
        {
            var s = new Solid(Grains.Fill(Shape.Box(0, 0, width, height), grains, 1, seed), 0, seed) { GravityY = 0, CanBreak = false };
            return s;
        }

        [TestCase(2.0)]
        [TestCase(3.0)]
        public void Beam_BendsAsTheoryPredicts(double length)
        {
            double h = Scenarios.BeamHeight, tip = 0, tension = 0;
            const int seeds = 3;
            for (int seed = 1; seed <= seeds; seed++)
            {
                var s = Scenarios.Make(Scenario.Beam, 300, 1, 0, 1e12, length, seed);
                var end = Enumerable.Range(0, s.Count).Where(i => s.X[i] > length - 0.2).ToArray();
                tip += end.Average(i => s.Outline[i].CenterY - s.Y[i]) / seeds;
                tension += s.Bonds.Where(b => s.Outline[b.A].CenterX > -0.15).Max(b => b.Tension) / seeds;
            }
            double load = 2000 * 9.81 * h, inertia = h * h * h / 12;
            // Bending and, since it is thick for its length, shear
            double expected = load * Math.Pow(length, 4) / (8 * 80e6 * inertia) + load * length * length / (2 * 40e6 * h * 5 / 6);
            Assert.AreEqual(expected, tip, expected * 0.06);
            double theory = Scenarios.BeamTension(length, h, 2000, 9.81);
            Assert.AreEqual(theory, tension, theory * 0.15);
        }

        [Test]
        public void Beam_HoldsOrFalls_DependingOnItsLength()
        {
            Solid After(double length)
            {
                var s = Scenarios.Make(Scenario.Beam, 200, 1, 0.2, 1e6, length, 1);
                while (s.Time < 0.15) s.Step();
                return s;
            }
            Assert.AreEqual(0, After(2.2).BrokenCount, "theory: 0.48 of the 1 MPa it stands");
            var fallen = After(4.2); // 1.73 MPa
            Assert.Greater(fallen.Pieces, 1);
            int first = Array.FindIndex(fallen.Bonds, b => b.Broken && b.BrokenAt == fallen.Bonds.Where(x => x.Broken).Min(x => x.BrokenAt));
            var start = fallen.Outline[fallen.Bonds[first].A];
            Assert.Less(start.CenterX, 0.7, "it starts by the wall");
            Assert.Greater(start.CenterY, Scenarios.BeamBase + Scenarios.BeamHeight / 2, "and at the top, which is what is stretched");
        }

        [Test]
        public void ABlow_TravelsAtTheSpeedOfSound()
        {
            var s = Box(400, 8, 0.5);
            for (int i = 0; i < s.Count; i++)
                if (s.X[i] < 0.3) s.VX[i] = 1;
            var far = Enumerable.Range(0, s.Count).Where(i => s.X[i] > 6.8 && s.X[i] < 7.2).ToArray();
            while (far.Average(i => s.VX[i]) < 0.1 && s.Time < 1) s.Step();
            Assert.AreEqual(7.0 / s.WaveSpeed, s.Time, 7.0 / s.WaveSpeed * 0.1);
        }

        [Test]
        public void AFreePiece_KeepsItsMomentum_AndGainsNoEnergy()
        {
            var s = Box(150, 1.5, 1);
            var random = new Random(1);
            for (int i = 0; i < s.Count; i++)
            {
                s.VX[i] = random.NextDouble() * 4 - 1;
                s.VY[i] = random.NextDouble() * 4 + 8; // well above the ground
                s.Y[i] += 5;
            }
            double px = Momentum(s, s.VX), py = Momentum(s, s.VY), energy = s.Energy();
            s.CanBreak = true;
            s.Strength = 2e5;
            for (int i = 0; i < 1000; i++) s.Step();
            Assert.Greater(s.BrokenCount, 0);
            Assert.AreEqual(px, Momentum(s, s.VX), Math.Abs(px) * 1e-9);
            Assert.AreEqual(py, Momentum(s, s.VY), Math.Abs(py) * 1e-9);
            Assert.Less(s.Energy(), energy);
        }

        static double Momentum(Solid s, double[] v)
        {
            double sum = 0;
            for (int i = 0; i < s.Count; i++) sum += s.Mass[i] * v[i];
            return sum;
        }

        [Test]
        public void MakingTinyGrainsHeavier_HardlyChangesTheWeight()
        {
            var s = Box(400, 2, 2);
            Assert.AreEqual(2000 * 4, s.Mass.Sum(), 2000 * 4 * 0.005);
        }

        [Test]
        public void Stress_OfAPulledPlate_IsThePullOverItsWidth()
        {
            var s = Scenarios.Make(Scenario.Plate, 300, 1, 0, 1e12, 0, 1);
            while (s.Time < 0.05) s.Step();
            double[] xx = new double[s.Count], yy = new double[s.Count], xy = new double[s.Count];
            s.Stress(xx, yy, xy);
            var middle = Enumerable.Range(0, s.Count).Where(i => Math.Abs(s.X[i]) < 1 && Math.Abs(s.Y[i] - 2.3) < 0.8).ToArray();
            double pull = s.PullForce / Scenarios.PlateWidth;
            // Both ends move 6 cm/s: 6 mm over the 3.1 m between the grips, by a stiffness of 80 MPa
            Assert.AreEqual(80e6 * 0.006 / 3.1, pull, pull * 0.12);
            Assert.AreEqual(pull, middle.Average(i => yy[i]), pull * 0.1);
            Assert.AreEqual(0, middle.Average(i => xx[i]), pull * 0.1);
        }

        static double Peak(double notch, int seed)
        {
            var s = Scenarios.Make(Scenario.Plate, 250, 1, 0.3, 1e6, notch, seed);
            double peak = 0;
            while (s.Time < 0.35 && !(s.Time > 0.05 && s.PullForce < peak * 0.5))
            {
                s.Step();
                peak = Math.Max(peak, s.PullForce);
            }
            return peak / Scenarios.PlateWidth;
        }

        [Test]
        public void ACut_WeakensAPlateFarMoreThanTheWidthItTakes()
        {
            double whole = (Peak(0, 1) + Peak(0, 2)) / 2, cut = (Peak(0.9, 1) + Peak(0.9, 2)) / 2;
            // It leaves 70 % of the width
            Assert.Less(cut, whole * 0.55);
        }

        [Test]
        public void AHit_BreaksTheSlab_AndTheRubbleStaysOnTheGround()
        {
            var s = Scenarios.Make(Scenario.Slab, 200, 1, 0.4, 1e6, 0, 1);
            Assert.AreEqual(0, s.BrokenCount, "its own weight is nothing to it");
            s.Balls.Add(Scenarios.Ball(-2.2, 2.2, 28, 0, 0.32));
            while (s.Time < 1.2) s.Step();
            Assert.Greater(s.Pieces, 5);
            for (int i = 0; i < s.Count; i++)
            {
                Assert.IsFalse(double.IsNaN(s.X[i]));
                Assert.Greater(s.Y[i], -0.05);
                Assert.Less(Math.Sqrt(s.VX[i] * s.VX[i] + s.VY[i] * s.VY[i]), 45);
            }
        }

        [Test]
        public void Pieces_AreWhatIsStillGlued()
        {
            var s = Box(200, 2, 1);
            Assert.AreEqual(1, s.Pieces);
            s.Cut(1, -1, 1, 2);
            Assert.AreEqual(2, s.Pieces);
            for (int i = 0; i < s.Bonds.Length; i++)
                if (!s.Bonds[i].Broken) Assert.AreEqual(s.Piece[s.Bonds[i].A], s.Piece[s.Bonds[i].B]);
        }
        /// <summary> Numbers taken from the plain C# step before it became a Burst job: the slab hit by the ball </summary>
        [Test]
        public void TheBurstStepGivesWhatThePlainLoopGave()
        {
            var s = Scenarios.Make(Scenario.Slab, 600, 1, 0.4, 1e6, 0.8, 1);
            float time = (-1.6f + 4.8f) / 28f, rise = 0.5f * (float)-s.GravityY * time;
            s.Balls.Add(Scenarios.Ball(-4.8f, 2.3f, 28, rise, 0.32f));
            while (s.Time < 0.13) s.Step();
            Assert.AreEqual(370, s.BrokenCount);
            Assert.AreEqual(57, s.Pieces);
            Assert.AreEqual(33.695565037902774, s.CrackLength, 1e-9);
            Assert.AreEqual(14.801203100471126, s.X.Sum(), 1e-6);
            Assert.AreEqual(1071.1089081325017, s.Y.Sum(), 1e-6);
            Assert.AreEqual(-1.4706548940936568, s.Balls[0].X, 1e-9);
        }
    }
}
