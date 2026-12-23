// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;

namespace PhysicsSim.Smoke.Tests
{
    public class SmokeTests
    {
        const float Dt = 1f / 60f;

        static SmokeGrid Plume(int frames)
        {
            var grid = new SmokeGrid(96, 64, 0.1f);
            for (int f = 0; f < frames; f++)
            {
                grid.Splat(48f, 5f, 4f, 0.3f, 1f, 0f, 0f);
                grid.Step(Dt);
            }
            return grid;
        }

        /// <summary> A copy of a plume's velocity with an extra buoyant kick that has not been projected yet </summary>
        static SmokeGrid SmoothDivergentField(PressureSolver solver, int iterations)
        {
            var source = Plume(90);
            var grid = new SmokeGrid(96, 64, 0.1f) { Solver = solver, PressureIterations = iterations };
            Array.Copy(source.U, grid.U, source.U.Length);
            Array.Copy(source.V, grid.V, source.V.Length);
            for (int j = 1; j < grid.Height; j++)
            for (int i = 0; i < grid.Width; i++)
                grid.V[grid.IndexV(i, j)] += 1.5f * (source.Temperature[source.Index(i, j - 1)] + source.Temperature[source.Index(i, j)]);
            return grid;
        }

        static SmokeGrid NoiseField(PressureSolver solver, int iterations)
        {
            var grid = new SmokeGrid(96, 64, 0.1f) { Solver = solver, PressureIterations = iterations };
            var random = new Random(3);
            for (int k = 0; k < grid.U.Length; k++) grid.U[k] = (float)random.NextDouble() * 2 - 1;
            for (int k = 0; k < grid.V.Length; k++) grid.V[k] = (float)random.NextDouble() * 2 - 1;
            return grid;
        }

        static float Reduction(SmokeGrid grid)
        {
            grid.Project(Dt);
            return grid.DivergenceBeforeProjection / grid.ResidualDivergence;
        }

        [Test]
        public void EnoughSorIterationsRemoveTheDivergence()
        {
            Assert.Greater(Reduction(SmoothDivergentField(PressureSolver.SOR, 400)), 1000f);
        }

        [Test]
        public void OnSmoothFieldsSorBeatsGaussSeidelWhichBeatsJacobi()
        {
            float jacobi = Reduction(SmoothDivergentField(PressureSolver.Jacobi, 200));
            float gaussSeidel = Reduction(SmoothDivergentField(PressureSolver.GaussSeidel, 200));
            float sor = Reduction(SmoothDivergentField(PressureSolver.SOR, 200));
            Assert.Greater(gaussSeidel, jacobi, $"Jacobi {jacobi:0.0}×, Gauss-Seidel {gaussSeidel:0.0}×");
            Assert.Greater(sor, 4f * gaussSeidel, $"Gauss-Seidel {gaussSeidel:0.0}×, SOR {sor:0.0}×");
        }

        [Test]
        public void OnNoiseWithFewIterationsOverrelaxationHurts()
        {
            float gaussSeidel = Reduction(NoiseField(PressureSolver.GaussSeidel, 10));
            float sor = Reduction(NoiseField(PressureSolver.SOR, 10));
            float jacobi = Reduction(NoiseField(PressureSolver.Jacobi, 10));
            Assert.Greater(gaussSeidel, jacobi);
            Assert.Less(sor, gaussSeidel, "ω = 1.9 overshoots cell-to-cell errors");
        }

        [Test]
        public void SemiLagrangianAdvectionCreatesNoNewExtremesEvenWithAHugeStep()
        {
            var grid = new SmokeGrid(64, 64, 0.1f) { Dissipation = 0, Buoyancy = 0, Weight = 0, VorticityStrength = 0 };
            grid.Splat(20f, 20f, 6f, 0.8f, 0f, 0f, 0f);
            for (int k = 0; k < grid.U.Length; k++) grid.U[k] = 3f;
            // 2 s steps: 60 cells per step, far beyond any CFL limit
            for (int i = 0; i < 10; i++) grid.Step(2f);
            foreach (float s in grid.Smoke)
            {
                Assert.IsFalse(float.IsNaN(s));
                Assert.LessOrEqual(s, 0.8f + 1e-5f);
                Assert.GreaterOrEqual(s, 0f);
            }
        }

        [Test]
        public void WithoutVelocityAdvectionChangesNothing()
        {
            var grid = new SmokeGrid(32, 32, 0.1f) { Dissipation = 0, Buoyancy = 0, Weight = 0, VorticityStrength = 0 };
            grid.Splat(16f, 16f, 5f, 0.7f, 0f, 0f, 0f);
            var before = (float[])grid.Smoke.Clone();
            grid.Step(Dt);
            for (int c = 0; c < before.Length; c++) Assert.AreEqual(before[c], grid.Smoke[c], 1e-6f);
        }

        [Test]
        public void HotSmokeRises()
        {
            var grid = Plume(20);
            float early = grid.SmokeCenterY();
            for (int f = 0; f < 60; f++)
            {
                grid.Splat(48f, 5f, 4f, 0.3f, 1f, 0f, 0f);
                grid.Step(Dt);
            }
            Assert.Greater(grid.SmokeCenterY(), early + 5f);
        }

        [Test]
        public void NothingFlowsThroughASolid()
        {
            var grid = new SmokeGrid(96, 64, 0.1f);
            grid.SetSolidDisc(48f, 30f, 8f);
            for (int f = 0; f < 240; f++)
            {
                grid.Splat(48f, 5f, 4f, 0.3f, 1f, 0f, 0f);
                grid.Step(Dt);
            }
            for (int j = 0; j < grid.Height; j++)
            for (int i = 0; i < grid.Width; i++)
            {
                if (!grid.Solid[grid.Index(i, j)]) continue;
                Assert.AreEqual(0f, grid.Smoke[grid.Index(i, j)]);
                Assert.AreEqual(0f, grid.U[grid.IndexU(i, j)]);
                Assert.AreEqual(0f, grid.V[grid.IndexV(i, j)]);
            }
            // The obstacle spans rows 22 to 38: smoke above it must have gone around
            float above = 0;
            for (int j = 40; j < grid.Height; j++)
            for (int i = 0; i < grid.Width; i++)
                above += grid.Smoke[grid.Index(i, j)];
            Assert.Greater(above, 20f, "the smoke went around it");
        }

        [Test]
        public void BilinearSamplingHitsStoredValuesAtTheirPositions()
        {
            var grid = new SmokeGrid(8, 8, 1f);
            for (int k = 0; k < grid.Smoke.Length; k++) grid.Smoke[k] = k;
            // Cell (3, 2) stores its value at its centre (3.5, 2.5)
            Assert.AreEqual(grid.Smoke[grid.Index(3, 2)], grid.SampleScalar(grid.Smoke, 3.5f, 2.5f), 1e-4f);
            // Halfway between two centres: the average
            Assert.AreEqual(0.5f * (grid.Smoke[grid.Index(3, 2)] + grid.Smoke[grid.Index(4, 2)]), grid.SampleScalar(grid.Smoke, 4f, 2.5f), 1e-4f);
        }

        /// <summary> Numbers taken from the plain C# loops before they became Burst jobs </summary>
        [TestCase(PressureSolver.GaussSeidel, 9.380589, 16.32222, 145.2746, 118.4527, 46.8127, 198.6959, 24.36245, 6086.235, 4611.1, 847.196)]
        [TestCase(PressureSolver.Jacobi, 9.384265, 16.33271, 131.1611, 97.1164, 31.7038, 204.0677, 24.68621, 6102.077, 4688.605, 780.931)]
        [TestCase(PressureSolver.SOR, 9.392972, 16.35309, 2997.305, 548.0827, 4617.59, 186.494, 23.52014, 12850.56, 4762.54, 146657.2)]
        public void TheBurstJobsGiveWhatThePlainLoopsGave(PressureSolver solver, double smoke1, double y1, double u1, double v1, double p1,
            double smoke30, double y30, double u30, double v30, double p30)
        {
            var grid = new SmokeGrid(160, 90, 0.1f) { Solver = solver };
            grid.SetSolidDisc(80, 60, 8);
            if (solver == PressureSolver.SOR) grid.Inflow = 1.5f;
            static double Sum(float[] field)
            {
                double s = 0;
                foreach (float f in field) s += Math.Abs(f);
                return s;
            }
            for (int step = 1; step <= 30; step++)
            {
                grid.Splat(80, 6, 5, 0.25f, 1.2f, 0, 0);
                grid.Splat(6, 40, 3, 0.3f, 0.6f, 6, 0.4f);
                grid.Step(Dt);
                if (step != 1 && step != 30) continue;
                double tolerance = step == 1 ? 2e-4 : 0.01;
                Assert.AreEqual(step == 1 ? smoke1 : smoke30, grid.TotalSmoke(), (step == 1 ? smoke1 : smoke30) * tolerance, "smoke");
                Assert.AreEqual(step == 1 ? y1 : y30, grid.SmokeCenterY(), (step == 1 ? y1 : y30) * tolerance, "height");
                Assert.AreEqual(step == 1 ? u1 : u30, Sum(grid.U), (step == 1 ? u1 : u30) * tolerance, "u");
                Assert.AreEqual(step == 1 ? v1 : v30, Sum(grid.V), (step == 1 ? v1 : v30) * tolerance, "v");
                Assert.AreEqual(step == 1 ? p1 : p30, Sum(grid.Pressure), (step == 1 ? p1 : p30) * tolerance, "pressure");
            }
        }
    }
}
