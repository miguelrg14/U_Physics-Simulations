// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;

namespace PhysicsSim.SoftBodies.Tests
{
    public class SoftBodyTests
    {
        const float Dt = 1f / 60f;

        static void Run(SoftWorld world, float seconds)
        {
            for (int i = 0; i < (int)(seconds * 60); i++) world.Step(Dt);
        }

        [Test]
        public void TheShoelaceAreaOfASquareRing()
        {
            var world = new SoftWorld();
            var b = world.AddBody(SoftScenarios.BoxRing(3, 2, 2f, 1f, 0.25f), 1f);
            Assert.AreEqual(2f, world.Area(b), 1e-4f);
            Assert.AreEqual(2f, b.RestArea, 1e-4f);
        }

        [Test]
        public void ShapeMatchingFindsTheRotationOfARigidlyRotatedShape()
        {
            var world = new SoftWorld();
            var rest = SoftScenarios.BoxRing(0, 0, 2f, 1f, 0.25f);
            var body = world.AddBody(rest, 1f);
            // Same particles, rotated 0.7 rad and moved: a fresh body records them as its current positions
            var turned = new SoftWorld();
            var moved = turned.AddBody(SoftScenarios.BoxRing(5, 1, 2f, 1f, 0.25f, 0.7f), 1f);
            // Measure the rotation of the turned ring against the first body's rest shape
            float angle = BestRotationAgainst(world, body, turned, moved);
            Assert.AreEqual(0.7f, angle, 1e-4f);
        }

        static float BestRotationAgainst(SoftWorld restWorld, SoftBody rest, SoftWorld world, SoftBody current)
        {
            var (rcx, rcy) = restWorld.Center(rest);
            var (cx, cy) = world.Center(current);
            float dot = 0, cross = 0;
            for (int k = 0; k < rest.Count; k++)
            {
                float qx = restWorld.X(rest.First + k) - rcx, qy = restWorld.Y(rest.First + k) - rcy;
                float px = world.X(current.First + k) - cx, py = world.Y(current.First + k) - cy;
                dot += qx * px + qy * py;
                cross += qx * py - qy * px;
            }
            return MathF.Atan2(cross, dot);
        }

        [Test]
        public void FullShapeMatchingMakesABodyRigid()
        {
            var world = new SoftWorld { GravityY = 0, Damping = 0 };
            var body = world.AddBody(SoftScenarios.BoxRing(0, 0, 2f, 1f, 0.25f), 1f);
            body.UseShapeMatching = true;
            body.ShapeStiffness = 1f;
            // With stiffness 1 every particle ends each substep exactly on the rotated rest shape
            var (cx, cy) = world.Center(body);
            world.SetVelocity(body, 1f, 0.5f);
            Run(world, 1f);
            var (nx, ny) = world.Center(body);
            float angle = world.BestRotation(body, nx, ny);
            for (int k = 0; k < body.Count; k++)
            {
                var (gx, gy) = world.Goal(body, k, nx, ny, angle);
                Assert.AreEqual(gx, world.X(body.First + k), 1e-4f);
                Assert.AreEqual(gy, world.Y(body.First + k), 1e-4f);
            }
            Assert.AreEqual(cx + 1f, nx, 1e-3f, "and it keeps moving at its velocity");
            Assert.AreEqual(cy + 0.5f, ny, 1e-3f);
        }

        [Test]
        public void ShapeMatchingConservesMomentum()
        {
            var world = new SoftWorld { GravityY = 0, Damping = 0 };
            var body = world.AddBody(SoftScenarios.CircleRing(0, 0, 1f, 20), 1f);
            body.UseShapeMatching = true;
            body.ShapeStiffness = 0.3f;
            world.SetVelocity(body, 2f, -1f);
            // Squash it so shape matching has work to do
            world.Grabbed = body.First;
            world.GrabX = 0.2f;
            world.GrabY = 0f;
            world.Step(Dt);
            world.Grabbed = -1;
            var (mx0, my0) = world.Momentum();
            Run(world, 2f);
            var (mx, my) = world.Momentum();
            // Float rounding over 1440 substeps: relative tolerance
            float tolerance = 1e-3f * MathF.Sqrt(mx0 * mx0 + my0 * my0);
            Assert.AreEqual(mx0, mx, tolerance);
            Assert.AreEqual(my0, my, tolerance);
        }

        [Test]
        public void ABalloonKeepsItsAreaUnderLoad()
        {
            var world = new SoftWorld();
            SoftScenarios.Load(world, SoftScenario.Pressure);
            Run(world, 6f);
            foreach (var b in world.Bodies)
            {
                if (b.Tag != (int)SoftKind.Balloon) continue;
                Assert.AreEqual(b.Pressure, world.Area(b) / b.RestArea, 0.02f, "area follows the pressure, with a block on top");
            }
        }

        [Test]
        public void PressureInflatesAndDeflates()
        {
            float AreaAt(float pressure)
            {
                var world = new SoftWorld();
                SoftScenarios.Ground(world);
                var b = SoftScenarios.Add(world, SoftKind.Balloon, 0, 2, 2f);
                b.Pressure = pressure;
                Run(world, 3f);
                return world.Area(b) / b.RestArea;
            }
            Assert.AreEqual(0.6f, AreaAt(0.6f), 0.02f);
            Assert.AreEqual(1.4f, AreaAt(1.4f), 0.03f);
        }

        [Test]
        public void ALoneBalloonDoesNotRollAway()
        {
            var world = new SoftWorld();
            SoftScenarios.Ground(world);
            var b = SoftScenarios.Add(world, SoftKind.Balloon, 0, 1.5f, 2f);
            Run(world, 10f);
            Assert.Less(MathF.Abs(world.Center(b).x), 0.3f);
        }

        [Test]
        public void NothingFallsThroughTheGroundOrLeavesTheBox()
        {
            foreach (SoftScenario scenario in Enum.GetValues(typeof(SoftScenario)))
            {
                var world = new SoftWorld();
                SoftScenarios.Load(world, scenario);
                Run(world, 8f);
                for (int i = 0; i < world.Count; i++)
                {
                    Assert.GreaterOrEqual(world.Y(i), -0.01f, scenario.ToString());
                    Assert.LessOrEqual(MathF.Abs(world.X(i)), 9.01f, scenario.ToString());
                }
            }
        }

        [Test]
        public void BodiesBarelyOverlapInThePit()
        {
            var world = new SoftWorld();
            SoftScenarios.Load(world, SoftScenario.Pit);
            Run(world, 10f);
            int inside = 0;
            foreach (var a in world.Bodies)
            foreach (var b in world.Bodies)
            {
                if (a == b) continue;
                for (int k = 0; k < a.Count; k++)
                    if (world.Contains(b, world.X(a.First + k), world.Y(a.First + k))) inside++;
            }
            Assert.Less(inside, world.Count / 10, $"{inside} of {world.Count} particles inside another body");
        }

        [Test]
        public void ThePitComesToRest()
        {
            var world = new SoftWorld();
            SoftScenarios.Load(world, SoftScenario.Pit);
            Run(world, 15f);
            float energy = 0;
            for (int i = 0; i < world.Count; i++)
                energy += 0.5f * (world.VelocityX(i) * world.VelocityX(i) + world.VelocityY(i) * world.VelocityY(i)) / world.InvMass(i);
            Assert.Less(energy, 1f);
        }
    }
}
