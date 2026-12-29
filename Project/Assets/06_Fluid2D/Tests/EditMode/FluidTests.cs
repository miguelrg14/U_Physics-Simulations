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

        /// <summary>
        ///     Numbers taken from the plain C# loops before they became Burst jobs, on one thread. After one step they
        ///     agree almost to the last bit; after thirty, rounding has grown, so the whole fluid is compared
        /// </summary>
        [TestCase(FluidScenario.DamBreak, 2484, -5.00999737, 3.50814954, 61.244913, 1693.6013, -4.8245682, 2.6958261, 65.364169, 14762.544, -6.895, 0.305799, -1.369063)]
        [TestCase(FluidScenario.Obstacle, 2204, -5.52992602, 3.76816969, 61.183144, 1629.9371, -5.2750277, 2.8886446, 63.461666, 17340.313, -4.814997, 0.3058, -1.368895)]
        public void TheBurstJobsGiveWhatThePlainLoopsGave(FluidScenario scenario, int count, double x1, double y1, double d1, double e1,
            double x30, double y30, double d30, double e30, double px, double py, double pvy)
        {
            var fluid = new SphFluid { Parallel = false };
            FluidScenarios.Load(fluid, scenario, 0.13f);
            if (scenario == FluidScenario.Obstacle) { fluid.InteractionStrength = 40; fluid.InteractionX = -2; fluid.InteractionY = 2; }
            Assert.AreEqual(count, fluid.Count);
            (double x, double y, double d) Means()
            {
                double x = 0, y = 0, d = 0;
                for (int i = 0; i < fluid.Count; i++) { x += fluid.X(i); y += fluid.Y(i); d += fluid.Density(i); }
                return (x / fluid.Count, y / fluid.Count, d / fluid.Count);
            }
            fluid.Step(Dt);
            var one = Means();
            Assert.AreEqual(x1, one.x, 1e-5);
            Assert.AreEqual(y1, one.y, 1e-5);
            Assert.AreEqual(d1, one.d, 1e-3);
            Assert.AreEqual(e1, fluid.KineticEnergy(), e1 * 1e-3);
            Assert.AreEqual(px, fluid.X(100), 1e-4);
            Assert.AreEqual(py, fluid.Y(100), 1e-4);
            Assert.AreEqual(pvy, fluid.VelocityY(100), 1e-3);
            for (int i = 1; i < 30; i++) fluid.Step(Dt);
            var thirty = Means();
            Assert.AreEqual(x30, thirty.x, 5e-3);
            Assert.AreEqual(y30, thirty.y, 5e-3);
            Assert.AreEqual(d30, thirty.d, d30 * 5e-3);
            Assert.AreEqual(e30, fluid.KineticEnergy(), e30 * 0.02);
        }

        [Test]
        public void EveryViewOfTheWaterRenders()
        {
            if (UnityEngine.SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device");
            var go = new UnityEngine.GameObject("Water test camera", typeof(UnityEngine.Camera));
            var camera = go.GetComponent<UnityEngine.Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            camera.transform.position = new UnityEngine.Vector3(0f, 4.5f, -10f);
            var water = new Water2D(camera) { Tank = new UnityEngine.Rect(-8f, 0f, 16f, 9f) };
            try
            {
                var fluid = new SphFluid();
                FluidScenarios.Load(fluid, FluidScenario.DamBreak, 0.13f);
                fluid.Step(1f / 60f);
                water.Prepare(fluid, 0.13f);
                foreach (PhysicsSim.Shared.WaterView view in System.Enum.GetValues(typeof(PhysicsSim.Shared.WaterView)))
                {
                    water.View = view;
                    water.Render();
                    Assert.IsTrue(water.Picture.IsCreated(), $"{view}");
                }
            }
            finally
            {
                water.Dispose();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
