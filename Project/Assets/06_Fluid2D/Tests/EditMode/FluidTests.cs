// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace PhysicsSim.Fluid2D.Tests
{
    public class FluidTests
    {
        const float Dt = 1f / 60f;

        /// <summary> ∫ W dA over the plane, by summing the kernel over a fine grid </summary>
        static float Integrate(Func<float, float, float> kernel, float h)
        {
            const int n = 400;
            float cell = 2f * h / n, sum = 0;
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = -h + (i + 0.5f) * cell, y = -h + (j + 0.5f) * cell;
                sum += kernel(MathF.Sqrt(x * x + y * y), h) * cell * cell;
            }
            return sum;
        }

        [Test]
        public void EveryKernelIntegratesToOne()
        {
            Assert.AreEqual(1f, Integrate(Kernels.Spiky2, 0.35f), 2e-3f);
            Assert.AreEqual(1f, Integrate(Kernels.Spiky3, 0.35f), 2e-3f);
            Assert.AreEqual(1f, Integrate(Kernels.Poly6, 0.35f), 2e-3f);
        }

        [Test]
        public void KernelDerivativesMatchFiniteDifferences()
        {
            const float h = 0.35f, e = 1e-3f;
            foreach (float r in new[] { 0.05f, 0.15f, 0.3f })
            {
                Assert.AreEqual((Kernels.Spiky2(r + e, h) - Kernels.Spiky2(r - e, h)) / (2 * e), Kernels.Spiky2Derivative(r, h), 0.05f);
                Assert.AreEqual((Kernels.Spiky3(r + e, h) - Kernels.Spiky3(r - e, h)) / (2 * e), Kernels.Spiky3Derivative(r, h), 0.5f);
            }
        }

        [Test]
        public void TheGridFindsExactlyTheBruteForceNeighbours()
        {
            var fluid = new SphFluid();
            var random = new Random(4);
            for (int i = 0; i < 500; i++) fluid.Add((float)random.NextDouble() * 16f - 8f, (float)random.NextDouble() * 9f);
            fluid.ComputeForcesOnly();
            var grid = fluid.Grid;
            float h = fluid.SmoothingRadius;
            for (int i = 0; i < fluid.Count; i += 7)
            {
                var found = new HashSet<int>();
                int cx = grid.CellX(fluid.X(i)), cy = grid.CellY(fluid.Y(i));
                for (int gy = Math.Max(0, cy - 1); gy <= Math.Min(grid.Rows - 1, cy + 1); gy++)
                for (int gx = Math.Max(0, cx - 1); gx <= Math.Min(grid.Columns - 1, cx + 1); gx++)
                {
                    int cell = gy * grid.Columns + gx;
                    for (int s = grid.CellStart[cell]; s < grid.CellStart[cell + 1]; s++)
                    {
                        int j = grid.Sorted[s];
                        float dx = fluid.X(j) - fluid.X(i), dy = fluid.Y(j) - fluid.Y(i);
                        if (dx * dx + dy * dy < h * h) Assert.IsTrue(found.Add(j), "no particle twice");
                    }
                }
                var expected = new HashSet<int>();
                for (int j = 0; j < fluid.Count; j++)
                {
                    float dx = fluid.X(j) - fluid.X(i), dy = fluid.Y(j) - fluid.Y(i);
                    if (dx * dx + dy * dy < h * h) expected.Add(j);
                }
                Assert.IsTrue(expected.SetEquals(found));
            }
        }

        [Test]
        public void ARestingLatticeFeelsNoPressureInside()
        {
            // The rest density is measured from this very lattice, so interior particles are in balance
            var fluid = new SphFluid { GravityY = 0 };
            FluidScenarios.Load(fluid, FluidScenario.DamBreak, 0.13f);
            fluid.ComputeForcesOnly();
            int checkedCount = 0;
            for (int i = 0; i < fluid.Count; i++)
            {
                float x = fluid.X(i), y = fluid.Y(i);
                // Interior: more than a smoothing radius from every edge of the block
                if (x < fluid.MinX + 0.5f || x > fluid.MinX + 5.5f || y < 0.5f || y > 6.5f) continue;
                Assert.AreEqual(fluid.RestDensity, fluid.Density(i), 1e-2f * fluid.RestDensity);
                checkedCount++;
            }
            Assert.Greater(checkedCount, 100);
        }

        [Test]
        public void PairForcesConserveMomentum()
        {
            var fluid = new SphFluid { GravityY = 0, MinX = -50, MaxX = 50, MinY = -50, MaxY = 50 };
            var random = new Random(2);
            for (int i = 0; i < 400; i++)
                fluid.Add((float)random.NextDouble() * 3f, (float)random.NextDouble() * 3f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
            fluid.RestDensity = SphFluid.LatticeDensity(0.13f, fluid.SmoothingRadius);
            var (mx0, my0) = fluid.Momentum();
            for (int i = 0; i < 60; i++) fluid.Step(Dt);
            var (mx, my) = fluid.Momentum();
            Assert.AreEqual(mx0, mx, 0.05f);
            Assert.AreEqual(my0, my, 0.05f);
        }

        [Test, Timeout(900000)] // several minutes on a machine with few cores, such as those of the CI
        public void TheDamBreakSettlesNearRestDensity()
        {
            var fluid = new SphFluid();
            FluidScenarios.Load(fluid, FluidScenario.DamBreak, 0.13f);
            float peak = 0;
            for (int i = 0; i < 900; i++)
            {
                fluid.Step(Dt);
                peak = MathF.Max(peak, fluid.KineticEnergy());
            }
            Assert.Less(fluid.KineticEnergy(), peak / 10f, "the wave has died down");
            float sum = 0;
            for (int i = 0; i < fluid.Count; i++) sum += fluid.Density(i);
            Assert.AreEqual(1f, sum / fluid.Count / fluid.RestDensity, 0.05f, "nearly incompressible");
        }

        [Test, Timeout(900000)]
        public void NoParticleLeavesTheBoxOrEntersTheObstacle()
        {
            var fluid = new SphFluid();
            FluidScenarios.Load(fluid, FluidScenario.Obstacle, 0.13f);
            for (int i = 0; i < 300; i++) fluid.Step(Dt);
            for (int i = 0; i < fluid.Count; i++)
            {
                Assert.IsTrue(fluid.X(i) >= fluid.MinX && fluid.X(i) <= fluid.MaxX && fluid.Y(i) >= fluid.MinY && fluid.Y(i) <= fluid.MaxY);
                float dx = fluid.X(i) - fluid.ObstacleX, dy = fluid.Y(i) - fluid.ObstacleY;
                Assert.GreaterOrEqual(MathF.Sqrt(dx * dx + dy * dy), fluid.ObstacleRadius - 1e-3f);
            }
        }

        [Test]
        public void ParallelAndSerialGiveTheSameResult()
        {
            SphFluid Run(bool parallel)
            {
                var fluid = new SphFluid { Parallel = parallel };
                FluidScenarios.Load(fluid, FluidScenario.Drop, 0.15f);
                for (int i = 0; i < 60; i++) fluid.Step(Dt);
                return fluid;
            }
            var a = Run(true);
            var b = Run(false);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a.X(i), b.X(i));
                Assert.AreEqual(a.Y(i), b.Y(i));
            }
        }
    }
}
