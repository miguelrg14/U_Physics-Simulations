// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;

namespace PhysicsSim.Cloth.Tests
{
    public class ClothTests
    {
        const float Dt = 1f / 60f;

        static ClothSim Settled(ClothScenario scenario, ClothMethod method, int iterations, int substeps = 1,
                                float stiffness = 1f, float compliance = 0f, float seconds = 6f, bool ball = true)
        {
            var sim = new ClothSim
            {
                Method = method, Iterations = iterations, Substeps = substeps, Stiffness = stiffness, Compliance = compliance,
            };
            ClothScenarios.Load(sim, scenario, 0f);
            // Without the ball the whole weight hangs from the links, which is what the stiffness tests measure
            sim.ObstacleEnabled &= ball;
            for (int i = 0; i < (int)(seconds * 60); i++) sim.Step(Dt);
            return sim;
        }

        [Test]
        public void AnXpbdLinkIsASpringOfStiffnessOneOverCompliance()
        {
            // One mass hanging from a pinned point: it settles where the spring force k·Δ equals m·g, so Δ = m g α
            var sim = new ClothSim { Method = ClothMethod.XPBD, Iterations = 4, Compliance = 0.01f, Damping = 2f };
            sim.AddParticle(0, 0, 0);
            sim.AddParticle(0, -1, 0.5f);
            sim.AddLink(0, 1);
            for (int i = 0; i < 600; i++) sim.Step(Dt);
            Assert.AreEqual(0.5f * 9.81f * 0.01f, -1f - sim.Y(1), 1e-4f);
        }

        [Test]
        public void PbdGetsStifferWithMoreIterations()
        {
            float few = Settled(ClothScenario.Cloth, ClothMethod.PBD, 5, stiffness: 0.05f, ball: false).Stretch();
            float many = Settled(ClothScenario.Cloth, ClothMethod.PBD, 40, stiffness: 0.05f, ball: false).Stretch();
            Assert.Greater(few, 3f * many, $"5 iterations {few:P2}, 40 iterations {many:P2}");
        }

        [Test]
        public void XpbdStiffnessDoesNotDependOnTheIterationCount()
        {
            float few = Settled(ClothScenario.Cloth, ClothMethod.XPBD, 5, compliance: 0.005f, ball: false).Stretch();
            float many = Settled(ClothScenario.Cloth, ClothMethod.XPBD, 40, compliance: 0.005f, ball: false).Stretch();
            Assert.Greater(many, 0.01f, "visibly elastic");
            Assert.AreEqual(many, few, 0.05f * many, $"5 iterations {few:P2}, 40 iterations {many:P2}");
        }

        [Test]
        public void XpbdWithZeroComplianceIsVerletWithRelaxation()
        {
            var verlet = Settled(ClothScenario.Cloth, ClothMethod.Verlet, 10);
            var xpbd = Settled(ClothScenario.Cloth, ClothMethod.XPBD, 10);
            Assert.AreEqual(verlet.Stretch(), xpbd.Stretch(), 1e-3f);
        }

        [Test]
        public void SubstepsBeatIterationsOnAHeavyRope()
        {
            // Same cost (10 passes per frame), very different result: small steps converge far better (Macklin 2019)
            float iterations = Settled(ClothScenario.Rope, ClothMethod.XPBD, 10, substeps: 1).Stretch();
            float substeps = Settled(ClothScenario.Rope, ClothMethod.XPBD, 1, substeps: 10).Stretch();
            Assert.Less(substeps * 4f, iterations, $"iterations {iterations:P2}, substeps {substeps:P2}");
        }

        [Test]
        public void PinnedParticlesNeverMove()
        {
            var sim = Settled(ClothScenario.Curtain, ClothMethod.XPBD, 10, seconds: 2f);
            for (int i = 0; i < 21; i++)
            {
                Assert.IsTrue(sim.IsPinned(i));
                Assert.AreEqual(-2.5f + i * 0.25f, sim.X(i), 1e-6f);
                Assert.AreEqual(4f, sim.Y(i), 1e-6f);
            }
        }

        [Test]
        public void PullingTooFarTearsTheCloth()
        {
            var sim = new ClothSim { Method = ClothMethod.XPBD, Iterations = 10, Tearing = true, TearRatio = 1.5f };
            ClothScenarios.Load(sim, ClothScenario.Curtain, 0f);
            sim.Tearing = true;
            sim.WindX = 0;
            for (int i = 0; i < 60; i++) sim.Step(Dt);
            Assert.AreEqual(0, sim.BrokenCount(), "hanging alone it holds");

            int bottomMiddle = sim.Count - 11;
            sim.Grabbed = bottomMiddle;
            sim.GrabX = sim.X(bottomMiddle);
            for (int i = 0; i < 120; i++)
            {
                sim.GrabY = sim.Y(bottomMiddle) - 0.1f;
                sim.Step(Dt);
            }
            Assert.Greater(sim.BrokenCount(), 0);
        }

        [Test]
        public void TheKnifeCutsEveryLinkItCrosses()
        {
            var sim = new ClothSim();
            ClothScenarios.Grid(sim, 0f, 0f, 5, 5, 1f, true);
            // A horizontal cut between rows 1 and 2 crosses 5 vertical and 8 diagonal links
            int cut = sim.Cut(-1f, -1.5f, 5f, -1.5f);
            Assert.AreEqual(5 + 8, cut);
            Assert.AreEqual(13, sim.BrokenCount());
        }

        [Test]
        public void TheClothDrapesOverTheBallWithoutPassingThrough()
        {
            var sim = Settled(ClothScenario.Cloth, ClothMethod.XPBD, 10, compliance: 0.001f);
            for (int i = 0; i < sim.Count; i++)
            {
                float dx = sim.X(i) - sim.ObstacleX, dy = sim.Y(i) - sim.ObstacleY;
                Assert.GreaterOrEqual(MathF.Sqrt(dx * dx + dy * dy), sim.ObstacleRadius - 1e-3f);
            }
        }

        [Test]
        public void ABigTimeStepDoesNotExplode()
        {
            var sim = new ClothSim { Method = ClothMethod.XPBD, Iterations = 5, Compliance = 1e-5f };
            ClothScenarios.Load(sim, ClothScenario.Cloth, 0f);
            for (int i = 0; i < 60; i++) sim.Step(0.1f);
            for (int i = 0; i < sim.Count; i++)
            {
                Assert.IsFalse(float.IsNaN(sim.X(i)) || float.IsInfinity(sim.X(i)));
                Assert.Less(MathF.Abs(sim.Y(i)), 50f);
            }
        }
    }
}
