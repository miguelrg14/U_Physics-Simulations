// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;

namespace PhysicsSim.Integrators.Tests
{
    public class IntegratorTests
    {
        static readonly IntegratorKind[] AllKinds = (IntegratorKind[])Enum.GetValues(typeof(IntegratorKind));

        /// <summary> Runs <paramref name="system"/> with one method until <paramref name="duration"/>, calling back after each step </summary>
        static SimulationState Run(IDynamicalSystem system, IntegratorKind kind, double dt, double duration, Action<SimulationState> afterStep = null)
        {
            var integrator = new Integrator(kind, system);
            var state = SimulationState.Initial(system);
            int steps = (int)Math.Round(duration / dt);
            for (int i = 0; i < steps; i++)
            {
                integrator.Step(state, dt);
                afterStep?.Invoke(state);
            }
            return state;
        }

        static double SpringError(IntegratorKind kind, double dt, double duration)
        {
            var spring = new SpringSystem();
            var state = Run(spring, kind, dt, duration);
            return Math.Abs(state.Position[0] - spring.ExactPosition(state.Time));
        }

        [Test]
        public void EveryMethodFollowsTheExactSpringWithASmallStep([ValueSource(nameof(AllKinds))] IntegratorKind kind)
        {
            Assert.Less(SpringError(kind, 0.0005, 3.0), 5e-3);
        }

        [TestCase(IntegratorKind.ExplicitEuler, 1)]
        [TestCase(IntegratorKind.SemiImplicitEuler, 1)]
        [TestCase(IntegratorKind.VelocityVerlet, 2)]
        [TestCase(IntegratorKind.RungeKutta4, 4)]
        public void HalvingTheStepDividesTheErrorBy2ToTheOrder(IntegratorKind kind, int order)
        {
            // Global error ~ C·dt^p, so error(dt) / error(dt/2) ~ 2^p
            double coarse = SpringError(kind, 0.01, 1.0);
            double fine = SpringError(kind, 0.005, 1.0);
            double ratio = coarse / fine;
            double expected = Math.Pow(2, order);
            Assert.That(ratio, Is.InRange(expected * 0.85, expected * 1.15), $"ratio {ratio:0.00}");
        }

        [Test]
        public void ExplicitEulerKeepsAddingEnergyToTheSpring()
        {
            var spring = new SpringSystem();
            double initial = spring.Energy(new[] { spring.Amplitude }, new[] { 0.0 });
            double previous = initial;
            bool alwaysGrows = true;
            var end = Run(spring, IntegratorKind.ExplicitEuler, 0.01, spring.Period * 10, s =>
            {
                double energy = s.Energy(spring);
                if (energy < previous) alwaysGrows = false;
                previous = energy;
            });
            // Each step multiplies the energy by exactly 1 + (ω dt)²
            Assert.IsTrue(alwaysGrows);
            Assert.Greater(end.Energy(spring), initial * 2.0);
        }

        [TestCase(IntegratorKind.SemiImplicitEuler, 0.03)]
        [TestCase(IntegratorKind.VelocityVerlet, 0.001)]
        public void SymplecticMethodsKeepTheEnergyBoundedForAThousandPeriods(IntegratorKind kind, double tolerance)
        {
            var spring = new SpringSystem();
            double initial = spring.Energy(new[] { spring.Amplitude }, new[] { 0.0 });
            double worst = 0;
            Run(spring, kind, 0.02, spring.Period * 1000, s => worst = Math.Max(worst, Math.Abs(s.Energy(spring) / initial - 1.0)));
            Assert.Less(worst, tolerance);
        }

        [Test]
        public void RungeKutta4SlowlyLosesEnergy()
        {
            var spring = new SpringSystem();
            double initial = spring.Energy(new[] { spring.Amplitude }, new[] { 0.0 });
            var end = Run(spring, IntegratorKind.RungeKutta4, 0.1, spring.Period * 200);
            double energy = end.Energy(spring);
            Assert.Less(energy, initial, "RK4 is not symplectic: the spring's amplitude decays");
            Assert.Greater(energy, initial * 0.95, "but very slowly");
        }

        [Test]
        public void VerletKeepsTheOrbitClosedWhileExplicitEulerLetsThePlanetEscape()
        {
            var orbit = new OrbitSystem();
            double minRadius = double.MaxValue, maxRadius = 0;
            Run(orbit, IntegratorKind.VelocityVerlet, 0.01, orbit.Period * 20, s =>
            {
                double r = OrbitSystem.Radius(s.Position);
                minRadius = Math.Min(minRadius, r);
                maxRadius = Math.Max(maxRadius, r);
            });
            Assert.That(minRadius, Is.InRange(orbit.Periapsis * 0.98, orbit.Periapsis * 1.02));
            Assert.That(maxRadius, Is.InRange(orbit.Apoapsis * 0.98, orbit.Apoapsis * 1.02));

            var euler = Run(orbit, IntegratorKind.ExplicitEuler, 0.01, orbit.Period * 20);
            var initial = SimulationState.Initial(orbit);
            Assert.Greater(euler.Energy(orbit), initial.Energy(orbit) + 0.05, "Explicit Euler pumps energy into the orbit");
        }

        [Test]
        public void TheBigPendulumSwingKeepsItsEnergyWithVerlet()
        {
            var pendulum = new PendulumSystem();
            var initial = SimulationState.Initial(pendulum);
            double e0 = initial.Energy(pendulum);
            double worst = 0;
            Run(pendulum, IntegratorKind.VelocityVerlet, 0.01, 100.0, s => worst = Math.Max(worst, Math.Abs(s.Energy(pendulum) / e0 - 1.0)));
            Assert.Less(worst, 0.005);
        }

        [Test]
        public void VerletNeedsOneForceEvaluationPerStepAndRk4Four()
        {
            var spring = new SpringSystem();
            var verlet = Run(spring, IntegratorKind.VelocityVerlet, 0.01, 1.0);
            var rk4 = Run(spring, IntegratorKind.RungeKutta4, 0.01, 1.0);
            // Verlet evaluates once more on its first step, to prime the cached acceleration
            Assert.AreEqual(101, verlet.Evaluations);
            Assert.AreEqual(400, rk4.Evaluations);
        }

        [Test]
        public void SteppingIsDeterministic([ValueSource(nameof(AllKinds))] IntegratorKind kind)
        {
            var orbit = new OrbitSystem();
            var a = Run(orbit, kind, 0.02, 10.0);
            var b = Run(orbit, kind, 0.02, 10.0);
            Assert.AreEqual(a.Position[0], b.Position[0]);
            Assert.AreEqual(a.Velocity[1], b.Velocity[1]);
        }
    }
}
