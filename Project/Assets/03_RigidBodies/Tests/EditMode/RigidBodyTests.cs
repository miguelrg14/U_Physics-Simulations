// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;

namespace PhysicsSim.RigidBodies.Tests
{
    public class RigidBodyTests
    {
        const float Dt = 1f / 60f;

        static World Run(RigidScenario scenario, float seconds, Action<World> configure = null)
        {
            var world = new World();
            RigidScenarios.Load(world, scenario);
            configure?.Invoke(world);
            for (int i = 0; i < (int)(seconds * 60); i++) world.Step(Dt);
            return world;
        }

        // ------------------------------------------------------------------ shapes and collision

        [Test]
        public void PolygonInertiaMatchesTheBoxFormula()
        {
            Polygon.Box(1.5f, 0.5f).ComputeMass(2f, out float mass, out float inertia);
            Assert.AreEqual(2f * 3f * 1f, mass, 1e-5f);
            Assert.AreEqual(mass * (3f * 3f + 1f * 1f) / 12f, inertia, 1e-4f);
        }

        [Test]
        public void OverlappingBoxesTouchAlongAWholeFace()
        {
            var a = new Body(Polygon.Box(1, 1), new Vec2(0, 0), 1f);
            var b = new Body(Polygon.Box(0.5f, 0.5f), new Vec2(0.2f, 1.4f), 1f);
            var m = Collision.Collide(a, b);
            Assert.AreEqual(2, m.Count, "box resting on a face: two contact points");
            Assert.AreEqual(0f, m.Normal.X, 1e-5f);
            Assert.AreEqual(1f, m.Normal.Y, 1e-5f);
            Assert.AreEqual(-0.1f, m.P0.Separation, 1e-5f);
            Assert.AreEqual(-0.1f, m.P1.Separation, 1e-5f);
        }

        [Test]
        public void SeparatedShapesDoNotCollide()
        {
            var a = new Body(Polygon.Box(1, 1), new Vec2(0, 0), 1f, 0.3f);
            var b = new Body(Polygon.Regular(5, 1), new Vec2(2.6f, 0.4f), 1f);
            var c = new Body(new Circle(0.5f), new Vec2(0, 1.6f), 1f);
            Assert.AreEqual(0, Collision.Collide(a, b).Count);
            Assert.AreEqual(0, Collision.Collide(a, c).Count);
            Assert.AreEqual(0, Collision.Collide(b, c).Count);
        }

        [Test]
        public void ACircleOnACornerIsPushedAwayFromTheCorner()
        {
            var box = new Body(Polygon.Box(1, 1), new Vec2(0, 0), 1f);
            var ball = new Body(new Circle(0.5f), new Vec2(1.3f, 1.3f), 1f);
            var m = Collision.Collide(box, ball);
            Assert.AreEqual(1, m.Count);
            Assert.AreEqual(Math.Sqrt(0.5), m.Normal.X, 1e-4);
            Assert.AreEqual(Math.Sqrt(0.5), m.Normal.Y, 1e-4);
            Assert.AreEqual(Math.Sqrt(0.18) - 0.5, m.P0.Separation, 1e-4);
        }

        [Test]
        public void TheNormalAlwaysPointsFromAToB()
        {
            var ball = new Body(new Circle(0.5f), new Vec2(0, 1.3f), 1f);
            var box = new Body(Polygon.Box(1, 1), new Vec2(0, 0), 1f);
            Assert.AreEqual(-1f, Collision.Collide(ball, box).Normal.Y, 1e-5f);
            Assert.AreEqual(1f, Collision.Collide(box, ball).Normal.Y, 1e-5f);
        }

        // ------------------------------------------------------------------ dynamics

        [Test]
        public void AFreeCollisionConservesMomentum()
        {
            var world = new World { Gravity = Vec2.Zero };
            var a = world.Add(new Body(Polygon.Box(0.5f, 0.5f), new Vec2(-2, 0.1f), 1f));
            var b = world.Add(new Body(new Circle(0.7f), new Vec2(2, 0), 2f));
            a.Velocity = new Vec2(3, 0);
            b.Velocity = new Vec2(-1, 0.5f);
            a.Restitution = 0.5f;
            Vec2 before = a.Velocity * a.Mass + b.Velocity * b.Mass;
            for (int i = 0; i < 120; i++) world.Step(Dt);
            Vec2 after = a.Velocity * a.Mass + b.Velocity * b.Mass;
            Assert.AreEqual(before.X, after.X, 1e-3f);
            Assert.AreEqual(before.Y, after.Y, 1e-3f);
            Assert.Less(a.Velocity.X, 3f, "they did collide");
        }

        [Test]
        public void ABoxComesToRestOnTheGround()
        {
            var world = new World();
            RigidScenarios.Ground(world);
            var box = world.Add(new Body(Polygon.Box(0.5f, 0.5f), new Vec2(0, 3f), 1f, 0.4f));
            for (int i = 0; i < 240; i++) world.Step(Dt);
            Assert.Less(box.Velocity.Length, 1e-3f);
            Assert.Less(world.MaxPenetration(), 0.02f);
            Assert.AreEqual(0.5f, box.Position.Y, 0.02f, "lies flat on a face");
        }

        [Test]
        public void ThePyramidStandsWithWarmStarting()
        {
            var world = Run(RigidScenario.Pyramid, 10f);
            Assert.Less(world.KineticEnergy(), 1e-3f);
            var top = world.Bodies[world.Bodies.Count - 1];
            Assert.AreEqual(11.5f, top.Position.Y, 0.05f);
            Assert.AreEqual(0f, top.Position.X, 0.05f);
        }

        [Test]
        public void WithoutWarmStartingTheSameStackSinksAndSways()
        {
            float Drift(bool warm)
            {
                var world = Run(RigidScenario.Tower, 10f, w =>
                {
                    var s = w.Settings;
                    s.WarmStarting = warm;
                    w.Settings = s;
                });
                var top = world.Bodies[world.Bodies.Count - 1];
                return MathF.Abs(top.Position.X) + MathF.Abs(top.Position.Y - (0.4f + 15 * 0.8f));
            }
            float warmDrift = Drift(true), coldDrift = Drift(false);
            Assert.Less(warmDrift, 0.3f);
            Assert.Greater(coldDrift, 10f * warmDrift, $"warm {warmDrift:0.000}, cold {coldDrift:0.000}");
        }

        [Test]
        public void BallsBounceBackToRestitutionSquaredOfTheirHeight()
        {
            var world = new World();
            RigidScenarios.Load(world, RigidScenario.Bounce);
            var peak = new float[world.Bodies.Count];
            var rising = new bool[world.Bodies.Count];
            for (int i = 0; i < 300; i++)
            {
                world.Step(Dt);
                for (int b = 1; b < world.Bodies.Count; b++)
                {
                    var ball = world.Bodies[b];
                    if (ball.Velocity.Y > 0.5f) rising[b] = true;
                    if (rising[b]) peak[b] = MathF.Max(peak[b], ball.Position.Y - 0.5f);
                }
            }
            const float drop = 7.5f;
            for (int b = 1; b < world.Bodies.Count; b++)
            {
                float e = world.Bodies[b].Restitution;
                Assert.AreEqual(drop * e * e, peak[b], 0.1f * drop * e * e + 0.05f, $"restitution {e}");
            }
        }

        [Test]
        public void BoxesSlideOnlyWhenFrictionIsBelowTheTangentOfTheSlope()
        {
            var world = new World();
            RigidScenarios.Load(world, RigidScenario.Ramp);
            var start = new Vec2[world.Bodies.Count];
            for (int i = 0; i < start.Length; i++) start[i] = world.Bodies[i].Position;
            for (int i = 0; i < 120; i++) world.Step(Dt);

            float slope = MathF.Tan(RigidScenarios.RampAngleDegrees * MathF.PI / 180f);
            for (int i = 0; i < RigidScenarios.RampFriction.Length; i++)
            {
                float mu = RigidScenarios.RampFriction[i];
                float moved = (world.Bodies[2 + i].Position - start[2 + i]).Length;
                if (mu < slope) Assert.Greater(moved, 0.1f, $"μ {mu} slides");
                else Assert.Less(moved, 0.02f, $"μ {mu} holds");
            }
        }

        [Test]
        public void TheRandomPileSettles()
        {
            var world = Run(RigidScenario.Pile, 15f);
            Assert.Less(world.KineticEnergy(), 0.05f);
            Assert.Less(world.MaxPenetration(), 0.05f);
            foreach (var b in world.Bodies)
                if (!b.IsStatic) Assert.Greater(b.Position.Y, 0f, "nothing falls through the ground");
        }

        [Test]
        public void TheSolverIsDeterministic()
        {
            var a = Run(RigidScenario.Pile, 3f);
            var b = Run(RigidScenario.Pile, 3f);
            for (int i = 0; i < a.Bodies.Count; i++)
            {
                Assert.AreEqual(a.Bodies[i].Position.X, b.Bodies[i].Position.X);
                Assert.AreEqual(a.Bodies[i].Angle, b.Bodies[i].Angle);
            }
        }

        [Test]
        public void TheGrabSpringPullsABodyToTheMouse()
        {
            var world = new World { Gravity = Vec2.Zero };
            var box = world.Add(new Body(Polygon.Box(0.5f, 0.5f), new Vec2(0, 0), 1f));
            world.Grabbed = box;
            world.GrabLocalPoint = Vec2.Zero;
            world.GrabTarget = new Vec2(3, 2);
            for (int i = 0; i < 180; i++) world.Step(Dt);
            Assert.Less((box.Position - new Vec2(3, 2)).Length, 0.01f);
        }
    }
}
