// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;
using UnityEngine;
using PhysicsSim.Fluid3D;

namespace PhysicsSim.FluidPlanet.Tests
{
    public class FluidPlanetTests
    {
        const float Dt = 1f / 60f;

        /// <summary> A small planet, so the CPU reference runs it in test time </summary>
        static Sph3DSettings SmallPlanet(float amplitude = 0.2f) => new Sph3DSettings
        {
            BoxX = 5f, BoxY = 5f, BoxZ = 5f, BoxBottom = -2.5f,
            RadialGravity = true, Planet = new PlanetSdf { Radius = 1.2f, Amplitude = amplitude },
        };

        static float RadiusOf(Sph3DReference f, int i) => MathF.Sqrt(f.Px[i] * f.Px[i] + f.Py[i] * f.Py[i] + f.Pz[i] * f.Pz[i]);

        [Test]
        public void WithoutTerrainTheSdfIsTheSphereDistance()
        {
            var planet = new PlanetSdf { Radius = 2f, Amplitude = 0f };
            Assert.AreEqual(1f, planet.Distance(3f, 0f, 0f), 1e-5f);
            Assert.AreEqual(-0.5f, planet.Distance(0f, -1.5f, 0f), 1e-5f);
            var (nx, ny, nz) = planet.Normal(1f, 2f, 2f);
            Assert.AreEqual(1f / 3f, nx, 1e-3f);
            Assert.AreEqual(2f / 3f, ny, 1e-3f);
            Assert.AreEqual(2f / 3f, nz, 1e-3f);
        }

        [Test]
        public void TheSdfIsZeroOnTheTerrainAndSignedAroundIt()
        {
            var planet = new PlanetSdf();
            var random = new System.Random(3);
            for (int k = 0; k < 200; k++)
            {
                var d = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f).normalized;
                float surface = planet.Radius + planet.Height(d.x, d.y, d.z);
                Assert.AreEqual(0f, planet.Distance(d.x * surface, d.y * surface, d.z * surface), 1e-4f);
                Assert.Greater(planet.Distance(d.x * (surface + 0.1f), d.y * (surface + 0.1f), d.z * (surface + 0.1f)), 0f);
                Assert.Less(planet.Distance(d.x * (surface - 0.1f), d.y * (surface - 0.1f), d.z * (surface - 0.1f)), 0f);
            }
        }

        [Test]
        public void TheBakedTerrainOfTheCpuEngineMatchesTheSdf()
        {
            var planet = new PlanetSdf { Radius = 1.7f, Amplitude = 0.6f };
            using var table = new PlanetTable(Unity.Collections.Allocator.Temp);
            var random = new System.Random(5);
            float worstDistance = 0, worstAngle = 0;
            for (int k = 0; k < 20000; k++)
            {
                var d = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f).normalized;
                // Within the reach of the terrain, above and below the ground
                var p = d * (planet.Radius + planet.Amplitude * (2f * (float)random.NextDouble() - 1f));
                float distance = table.Distance(new Unity.Mathematics.float3(p.x, p.y, p.z), planet.Radius, planet.Amplitude, out var n);
                worstDistance = Mathf.Max(worstDistance, Mathf.Abs(planet.Distance(p.x, p.y, p.z) - distance));
                var (nx, ny, nz) = planet.Normal(p.x, p.y, p.z);
                worstAngle = Mathf.Max(worstAngle, Vector3.Angle(new Vector3(nx, ny, nz), new Vector3(n.x, n.y, n.z)));
            }
            UnityEngine.Debug.Log($"planet table: distance off by {worstDistance:0.00000}, normal by {worstAngle:0.000} degrees");
            Assert.Less(worstDistance, 1e-3f);
            Assert.Less(worstAngle, 1f);
        }

        [Test]
        public void GravityPointsToTheCentreAndFallsWithTheSquareOfTheDistance()
        {
            var settings = SmallPlanet();
            var fluid = new Sph3DReference(settings, 1);
            var (sx, sy, sz) = fluid.GravityAt(0f, 1.2f, 0f);
            Assert.AreEqual(0f, sx, 1e-6f);
            Assert.AreEqual(settings.Gravity, sy, 1e-4f, "surface gravity at the base radius");
            Assert.AreEqual(0f, sz, 1e-6f);
            var (fx, fy, fz) = fluid.GravityAt(2.4f, 0f, 0f);
            Assert.AreEqual(settings.Gravity / 4f, fx, 1e-4f, "half as close to the centre, a quarter of the pull");
            var (dx, dy, dz) = fluid.GravityAt(1f, -2f, 2f);
            float length = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
            Assert.AreEqual(-1f / 3f, dx / length, 1e-4f);
            Assert.AreEqual(2f / 3f, dy / length, 1e-4f);
            Assert.AreEqual(-2f / 3f, dz / length, 1e-4f);
        }

        [Test]
        public void TheShellStartsAboveTheGround()
        {
            var settings = SmallPlanet();
            var fluid = new Sph3DReference(settings, 20000);
            fluid.AddShell(1.0f, 1.6f, 0.1f);
            Assert.Greater(fluid.Count, 1000);
            for (int i = 0; i < fluid.Count; i++)
                // At least half a spacing clear, less the 1 % jitter added afterwards
                Assert.GreaterOrEqual(settings.Planet.Distance(fluid.Px[i], fluid.Py[i], fluid.Pz[i]), 0.05f - 0.002f);
        }

        [Test, Timeout(900000)] // several minutes on a machine with few cores, such as those of the CI
        public void TheOceanFallsSettlesAndNeverEntersTheGround()
        {
            var settings = SmallPlanet();
            var fluid = new Sph3DReference(settings, 20000);
            fluid.AddShell(1.6f, 1.75f, 0.1f);
            float startRadius = 0;
            for (int i = 0; i < fluid.Count; i++) startRadius += RadiusOf(fluid, i);
            startRadius /= fluid.Count;

            float peak = 0;
            for (int step = 0; step < 150; step++)
            {
                fluid.Step(Dt);
                peak = MathF.Max(peak, fluid.KineticEnergy());
                if (step % 25 != 0) continue;
                for (int i = 0; i < fluid.Count; i++)
                    Assert.GreaterOrEqual(settings.Planet.Distance(fluid.Px[i], fluid.Py[i], fluid.Pz[i]), -1e-3f, "inside the ground");
            }
            float endRadius = 0;
            for (int i = 0; i < fluid.Count; i++) endRadius += RadiusOf(fluid, i);
            endRadius /= fluid.Count;
            Assert.Less(endRadius, startRadius - 0.2f, "the water fell");
            Assert.Less(fluid.KineticEnergy(), peak / 3f, "and is settling");
        }

        [Test]
        public void GpuAndCpuOceansAgree()
        {
            if (!GpuFluid3D.Supported) Assert.Ignore("Compute shaders are not available (for example with -nographics)");
            var settings = SmallPlanet();
            var cpu = new Sph3DReference(settings, 20000);
            cpu.AddShell(1.6f, 1.7f, 0.1f);
            using var gpu = new GpuFluid3D(settings, cpu.Px.Length, new Vector3(settings.BoxX, settings.BoxY, settings.BoxZ));
            var p = new Vector3[cpu.Count];
            for (int i = 0; i < cpu.Count; i++) p[i] = new Vector3(cpu.Px[i], cpu.Py[i], cpu.Pz[i]);
            gpu.Load(p, new Vector3[cpu.Count], cpu.Count);
            for (int i = 0; i < 20; i++)
            {
                cpu.Step(Dt);
                gpu.Step(Dt);
            }
            var positions = new Vector3[cpu.Count];
            gpu.Positions.GetData(positions);
            float gpuRadius = 0, cpuRadius = 0;
            for (int i = 0; i < cpu.Count; i++)
            {
                gpuRadius += positions[i].magnitude;
                cpuRadius += RadiusOf(cpu, i);
            }
            Assert.AreEqual(cpuRadius / cpu.Count, gpuRadius / cpu.Count, 0.005f);
        }

        static CpuFluid3D CpuEngine(Sph3DReference reference)
        {
            var s = reference.Settings;
            var engine = new CpuFluid3D(s, reference.Px.Length, new Vector3(s.BoxX, s.BoxY, s.BoxZ));
            var p = new Vector3[reference.Count];
            for (int i = 0; i < reference.Count; i++) p[i] = new Vector3(reference.Px[i], reference.Py[i], reference.Pz[i]);
            engine.Load(p, new Vector3[reference.Count], reference.Count);
            return engine;
        }

        [Test]
        public void TheCpuEngineMatchesTheReferenceOnThePlanet()
        {
            var settings = SmallPlanet();
            settings.Substeps = 1;
            var reference = new Sph3DReference(settings, 20000);
            reference.AddShell(1.4f, 1.55f, 0.1f);
            using var engine = CpuEngine(reference);
            // Long enough to reach the ground, so the two collisions are compared too
            for (int step = 0; step < 16; step++)
            {
                reference.Step(Dt / 4f);
                engine.Step(Dt / 4f);
                for (int i = 0; i < reference.Count; i++)
                {
                    if (step == 0) Assert.AreEqual(reference.Density[i], engine.Density(i).x, reference.Density[i] * 1e-4f);
                    var p = engine.Position(i);
                    Assert.AreEqual(reference.Px[i], p.x, 2e-3f);
                    Assert.AreEqual(reference.Py[i], p.y, 2e-3f);
                    Assert.AreEqual(reference.Pz[i], p.z, 2e-3f);
                }
            }
        }

        [Test]
        public void TheCpuOceanFallsAndNeverEntersTheGround()
        {
            var settings = SmallPlanet();
            var reference = new Sph3DReference(settings, 20000);
            reference.AddShell(1.6f, 1.75f, 0.1f);
            using var engine = CpuEngine(reference);
            float start = 0;
            for (int i = 0; i < engine.Count; i++) start += ((Vector3)engine.Position(i)).magnitude;
            for (int step = 0; step < 150; step++)
            {
                engine.Step(Dt);
                if (step % 25 != 0) continue;
                for (int i = 0; i < engine.Count; i++)
                {
                    var p = engine.Position(i);
                    Assert.GreaterOrEqual(settings.Planet.Distance(p.x, p.y, p.z), -1e-3f, "inside the ground");
                }
            }
            float end = 0;
            for (int i = 0; i < engine.Count; i++) end += ((Vector3)engine.Position(i)).magnitude;
            Assert.Less(end / engine.Count, start / engine.Count - 0.2f, "the water fell");
        }

        [Test]
        public void TheSceneRunsWithTheCpuEngine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device");
            Fluid3DEngine.ForceCpu = true;
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/09_FluidPlanet/Scenes/FL_FluidPlanet.unity");
            var demo = UnityEngine.Object.FindAnyObjectByType<FluidPlanetDemo>();
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            void Call(string name, params object[] args) => typeof(FluidPlanetDemo).GetMethod(name, hidden).Invoke(demo, args);
            T Field<T>(string name) => (T)typeof(FluidPlanetDemo).GetField(name, hidden).GetValue(demo);
            try
            {
                Call("Awake");
                Assert.IsNull(Field<string>("error"));
                var scenario = typeof(FluidPlanetDemo).GetNestedType("Scenario", hidden);
                foreach (var value in Enum.GetValues(scenario))
                {
                    Call("Load", value);
                    for (int i = 0; i < 5; i++) Call("Update");
                    Call("LateUpdate");
                    var fluid = (CpuFluid3D)Field<Fluid3DEngine>("fluid");
                    Assert.That(fluid.Count, Is.InRange(3000, 14000), $"{value}");
                    for (int i = 0; i < fluid.Count; i++) Assert.IsFalse(float.IsNaN(fluid.Position(i).x), $"{value}");
                    UnityEngine.Debug.Log($"COUNT planet {value} {fluid.Count}");
                }
            }
            finally
            {
                Fluid3DEngine.ForceCpu = false;
                UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
                Call("OnDestroy");
            }
        }

        [Test]
        public void EveryViewOfThePlanetRenders()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device");
            Fluid3DEngine.ForceCpu = true;
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/09_FluidPlanet/Scenes/FL_FluidPlanet.unity");
            var demo = UnityEngine.Object.FindAnyObjectByType<FluidPlanetDemo>();
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            void Call(string name) => typeof(FluidPlanetDemo).GetMethod(name, hidden).Invoke(demo, null);
            try
            {
                Call("Awake");
                for (int i = 0; i < 3; i++) Call("Update");
                var water = (WaterRenderer)typeof(FluidPlanetDemo).GetField("water", hidden).GetValue(demo);
                foreach (PhysicsSim.Shared.WaterView view in Enum.GetValues(typeof(PhysicsSim.Shared.WaterView)))
                {
                    water.View = view;
                    Call("LateUpdate");
                    water.Render();
                    Assert.IsTrue(water.Picture.IsCreated(), $"{view}");
                }
            }
            finally
            {
                Fluid3DEngine.ForceCpu = false;
                UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
                Call("OnDestroy");
            }
        }
    }
}
