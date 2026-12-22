// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace PhysicsSim.Fluid3D.Tests
{
    public class Fluid3DTests
    {
        const float Dt = 1f / 60f;
        const float Spacing = 0.1f;

        static Sph3DSettings SmallBox() => new Sph3DSettings { BoxX = 2f, BoxY = 2f, BoxZ = 1f };

        static Sph3DReference DamBreak(Sph3DSettings settings)
        {
            var fluid = new Sph3DReference(settings, 8000);
            fluid.AddBlock(-0.5f * settings.BoxX, 0f, -0.5f * settings.BoxZ, 0.8f, 1.2f, settings.BoxZ, Spacing);
            return fluid;
        }

        /// <summary> ∫ W dV over the ball, as ∫₀ʰ 4π r² W(r) dr with the midpoint rule </summary>
        static float Integrate(Func<float, float, float> kernel, float h)
        {
            const int n = 20000;
            float dr = h / n, sum = 0;
            for (int i = 0; i < n; i++)
            {
                float r = (i + 0.5f) * dr;
                sum += 4f * MathF.PI * r * r * kernel(r, h) * dr;
            }
            return sum;
        }

        [Test]
        public void EveryKernelIntegratesToOne()
        {
            Assert.AreEqual(1f, Integrate(Kernels3D.Spiky2, 0.2f), 1e-3f);
            Assert.AreEqual(1f, Integrate(Kernels3D.Spiky3, 0.2f), 1e-3f);
            Assert.AreEqual(1f, Integrate(Kernels3D.Poly6, 0.2f), 1e-3f);
        }

        [Test]
        public void KernelDerivativesMatchFiniteDifferences()
        {
            const float h = 0.2f, e = 1e-4f;
            foreach (float r in new[] { 0.03f, 0.1f, 0.17f })
            {
                float d2 = (Kernels3D.Spiky2(r + e, h) - Kernels3D.Spiky2(r - e, h)) / (2 * e);
                float d3 = (Kernels3D.Spiky3(r + e, h) - Kernels3D.Spiky3(r - e, h)) / (2 * e);
                Assert.AreEqual(d2, Kernels3D.Spiky2Derivative(r, h), MathF.Abs(d2) * 0.01f);
                Assert.AreEqual(d3, Kernels3D.Spiky3Derivative(r, h), MathF.Abs(d3) * 0.01f);
            }
        }

        [Test]
        public void TheCountingSortGroupsParticlesByCell()
        {
            var settings = SmallBox();
            var fluid = new Sph3DReference(settings, 4000);
            var random = new System.Random(5);
            for (int i = 0; i < 3000; i++)
                fluid.Add((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f, (float)random.NextDouble() - 0.5f);
            fluid.SortByCell();
            int cells = fluid.CellsX * fluid.CellsY * fluid.CellsZ;
            Assert.AreEqual(fluid.Count, fluid.CellStart(cells));
            for (int c = 0; c < cells; c++)
            {
                int z = c / (fluid.CellsX * fluid.CellsY), y = c / fluid.CellsX % fluid.CellsY, x = c % fluid.CellsX;
                for (int s = fluid.CellStart(c); s < fluid.CellStart(c + 1); s++)
                {
                    Assert.AreEqual(x, fluid.CellCoord(fluid.Px[s], -1f, fluid.CellsX));
                    Assert.AreEqual(y, fluid.CellCoord(fluid.Py[s], 0f, fluid.CellsY));
                    Assert.AreEqual(z, fluid.CellCoord(fluid.Pz[s], -0.5f, fluid.CellsZ));
                }
            }
        }

        [Test]
        public void GridDensitiesMatchBruteForce()
        {
            var settings = SmallBox();
            var fluid = new Sph3DReference(settings, 4000);
            var random = new System.Random(6);
            for (int i = 0; i < 2000; i++)
                fluid.Add((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f, (float)random.NextDouble() - 0.5f);
            fluid.ComputeDensities();
            float h = settings.SmoothingRadius;
            for (int i = 0; i < fluid.Count; i += 13)
            {
                float d = 0;
                for (int j = 0; j < fluid.Count; j++)
                {
                    float dx = fluid.Px[j] - fluid.Px[i], dy = fluid.Py[j] - fluid.Py[i], dz = fluid.Pz[j] - fluid.Pz[i];
                    d += Kernels3D.Spiky2(MathF.Sqrt(dx * dx + dy * dy + dz * dz), h);
                }
                Assert.AreEqual(d, fluid.Density[i], d * 1e-4f);
            }
        }

        [Test]
        public void ARestingLatticeMeasuresTheRestDensityInside()
        {
            var settings = SmallBox();
            var fluid = DamBreak(settings);
            fluid.ComputeDensities();
            int inside = 0;
            for (int i = 0; i < fluid.Count; i++)
            {
                float x = fluid.Px[i], y = fluid.Py[i], z = fluid.Pz[i];
                if (x < -0.75f || x > -0.45f || y < 0.25f || y > 0.95f || z < -0.25f || z > 0.25f) continue;
                Assert.AreEqual(settings.RestDensity, fluid.Density[i], settings.RestDensity * 0.01f);
                inside++;
            }
            Assert.Greater(inside, 50);
        }

        [Test]
        public void PairForcesConserveMomentum()
        {
            var settings = new Sph3DSettings { Gravity = 0, BoxX = 12, BoxY = 12, BoxZ = 12 };
            var fluid = new Sph3DReference(settings, 2000);
            var random = new System.Random(2);
            for (int i = 0; i < 1500; i++)
                fluid.Add((float)random.NextDouble(), 6f + (float)random.NextDouble(), (float)random.NextDouble(),
                          (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
            var before = fluid.Momentum();
            for (int i = 0; i < 20; i++) fluid.Step(Dt);
            var after = fluid.Momentum();
            Assert.AreEqual(before.x, after.x, 0.05f);
            Assert.AreEqual(before.y, after.y, 0.05f);
            Assert.AreEqual(before.z, after.z, 0.05f);
        }

        [Test, Timeout(900000)] // several minutes on a machine with few cores, such as those of the CI
        public void TheDamBreakSettlesNearRestDensity()
        {
            var settings = SmallBox();
            var fluid = DamBreak(settings);
            float peak = 0;
            for (int i = 0; i < 240; i++)
            {
                fluid.Step(Dt);
                peak = MathF.Max(peak, fluid.KineticEnergy());
            }
            Assert.Less(fluid.KineticEnergy(), peak / 5f, "the wave has died down");
            fluid.ComputeDensities();
            float max = 0;
            for (int i = 0; i < fluid.Count; i++)
            {
                Assert.IsFalse(float.IsNaN(fluid.Px[i]));
                max = MathF.Max(max, fluid.Density[i]);
            }
            Assert.Less(max, 1.15f * settings.RestDensity, "nearly incompressible");
        }

        [Test]
        public void TwoParticlesOnTheSameSpotSeparate()
        {
            // Walls clamp particles into corners, where two can land on exactly the same point
            var settings = new Sph3DSettings { Gravity = 0, BoxX = 2f, BoxY = 2f, BoxZ = 2f };
            var fluid = new Sph3DReference(settings, 2);
            fluid.Add(0f, 1f, 0f);
            fluid.Add(0f, 1f, 0f);
            for (int i = 0; i < 10; i++) fluid.Step(Dt);
            float dx = fluid.Px[1] - fluid.Px[0], dy = fluid.Py[1] - fluid.Py[0], dz = fluid.Pz[1] - fluid.Pz[0];
            Assert.Greater(MathF.Sqrt(dx * dx + dy * dy + dz * dz), 0.01f);
            Assert.AreEqual(1f, 0.5f * (fluid.Py[0] + fluid.Py[1]), 1e-4f, "and neither flies off: the pair is pushed equally both ways");
        }

        // ------------------------------------------------------------------ GPU against the CPU reference

        static void RequireGpu()
        {
            if (!GpuFluid3D.Supported) Assert.Ignore("Compute shaders are not available (for example with -nographics)");
        }

        static GpuFluid3D Upload(Sph3DReference cpu)
        {
            var s = cpu.Settings;
            var gpu = new GpuFluid3D(s, cpu.Px.Length, new Vector3(s.BoxX, s.BoxY, s.BoxZ));
            var p = new Vector3[cpu.Count];
            var v = new Vector3[cpu.Count];
            for (int i = 0; i < cpu.Count; i++)
            {
                p[i] = new Vector3(cpu.Px[i], cpu.Py[i], cpu.Pz[i]);
                v[i] = new Vector3(cpu.Vx[i], cpu.Vy[i], cpu.Vz[i]);
            }
            gpu.Load(p, v, cpu.Count);
            return gpu;
        }

        [Test]
        public void TheGpuSortBuildsTheSameCellRangesAsTheCpu()
        {
            RequireGpu();
            var cpu = DamBreak(SmallBox());
            using var gpu = Upload(cpu);
            cpu.ComputeDensities();
            gpu.ComputeDensities();
            var starts = gpu.ReadCellStart();
            int cells = cpu.CellsX * cpu.CellsY * cpu.CellsZ;
            Assert.AreEqual(cells, gpu.CellCount);
            for (int c = 0; c <= cells; c++) Assert.AreEqual(cpu.CellStart(c), (int)starts[c], $"cell {c}");
        }

        [Test]
        public void GpuDensitiesMatchTheCpu()
        {
            RequireGpu();
            var cpu = DamBreak(SmallBox());
            // Move the particles first, so the comparison is not of a perfect lattice
            for (int i = 0; i < 10; i++) cpu.Step(Dt);
            using var gpu = Upload(cpu);
            cpu.ComputeDensities();
            gpu.ComputeDensities();

            // Inside a cell the GPU order depends on atomics, so match particles by position
            var expected = new Dictionary<Vector3, float>();
            for (int i = 0; i < cpu.Count; i++) expected[new Vector3(cpu.Px[i], cpu.Py[i], cpu.Pz[i])] = cpu.Density[i];
            var positions = new Vector3[cpu.Count];
            var densities = new Vector2[cpu.Count];
            gpu.Positions.GetData(positions);
            gpu.Densities.GetData(densities);
            for (int i = 0; i < cpu.Count; i++)
            {
                Assert.IsTrue(expected.TryGetValue(positions[i], out float d), "the GPU kept every particle");
                Assert.AreEqual(d, densities[i].x, d * 1e-4f);
            }
        }

        [Test]
        public void GpuAndCpuRunsAgreeOverHalfASecond()
        {
            RequireGpu();
            var cpu = DamBreak(SmallBox());
            using var gpu = Upload(cpu);
            for (int i = 0; i < 30; i++)
            {
                cpu.Step(Dt);
                gpu.Step(Dt);
            }
            var positions = new Vector3[cpu.Count];
            gpu.Positions.GetData(positions);
            Vector3 gpuCentre = Vector3.zero, cpuCentre = Vector3.zero;
            for (int i = 0; i < cpu.Count; i++)
            {
                gpuCentre += positions[i];
                cpuCentre += new Vector3(cpu.Px[i], cpu.Py[i], cpu.Pz[i]);
            }
            gpuCentre /= cpu.Count;
            cpuCentre /= cpu.Count;
            Assert.Less(Vector3.Distance(gpuCentre, cpuCentre), 0.01f, $"GPU {gpuCentre}, CPU {cpuCentre}");
        }
    }
}
