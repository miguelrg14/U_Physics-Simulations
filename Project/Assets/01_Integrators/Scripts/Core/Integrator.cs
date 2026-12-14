// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.Integrators
{
    public enum IntegratorKind
    {
        /// <summary> x += v·dt, v += a(x)·dt with the old x and v. First order, gains energy </summary>
        ExplicitEuler,
        /// <summary> v += a(x)·dt, then x += v·dt with the new v. First order, symplectic </summary>
        SemiImplicitEuler,
        /// <summary> Velocity Verlet (leapfrog). Second order, symplectic, time-reversible </summary>
        VelocityVerlet,
        /// <summary> Classic fourth-order Runge-Kutta. Very accurate per step, not symplectic: energy drifts </summary>
        RungeKutta4,
    }

    /// <summary>
    ///     Positions, velocities and time of one simulation, plus the cached acceleration at the current positions
    ///     (Velocity Verlet reuses it, so it needs one force evaluation per step instead of two).
    /// </summary>
    public sealed class SimulationState
    {
        public readonly double[] Position;
        public readonly double[] Velocity;
        public readonly double[] Acceleration;
        public double Time;
        public bool AccelerationValid;
        /// <summary> Number of calls to <see cref="IDynamicalSystem.Acceleration"/>: the cost of the method </summary>
        public long Evaluations;

        public SimulationState(int dimensions)
        {
            Position = new double[dimensions];
            Velocity = new double[dimensions];
            Acceleration = new double[dimensions];
        }

        public static SimulationState Initial(IDynamicalSystem system)
        {
            var state = new SimulationState(system.Dimensions);
            system.Initial(state.Position, state.Velocity);
            return state;
        }

        public double Energy(IDynamicalSystem system) => system.Energy(Position, Velocity);

        public bool IsFinite
        {
            get
            {
                for (int i = 0; i < Position.Length; i++)
                    if (!double.IsFinite(Position[i]) || !double.IsFinite(Velocity[i])) return false;
                return true;
            }
        }
    }

    /// <summary>
    ///     Advances a <see cref="SimulationState"/> by one time step with the chosen method.
    ///     Holds its own scratch buffers, so stepping allocates nothing.
    /// </summary>
    public sealed class Integrator
    {
        public readonly IntegratorKind Kind;
        readonly IDynamicalSystem system;
        readonly int n;
        readonly double[] a, x2, v2, k1x, k1v, k2x, k2v, k3x, k3v, k4x, k4v;

        public Integrator(IntegratorKind kind, IDynamicalSystem system)
        {
            Kind = kind;
            this.system = system ?? throw new ArgumentNullException(nameof(system));
            n = system.Dimensions;
            a = new double[n];
            x2 = new double[n];
            v2 = new double[n];
            k1x = new double[n]; k1v = new double[n];
            k2x = new double[n]; k2v = new double[n];
            k3x = new double[n]; k3v = new double[n];
            k4x = new double[n]; k4v = new double[n];
        }

        /// <summary> Force evaluations each step needs (after the first one for Verlet) </summary>
        public static int EvaluationsPerStep(IntegratorKind kind) => kind == IntegratorKind.RungeKutta4 ? 4 : 1;

        public static string Label(IntegratorKind kind) => kind switch
        {
            IntegratorKind.ExplicitEuler => "Explicit Euler",
            IntegratorKind.SemiImplicitEuler => "Semi-implicit Euler",
            IntegratorKind.VelocityVerlet => "Velocity Verlet",
            _ => "Runge-Kutta 4",
        };

        public void Step(SimulationState s, double dt)
        {
            switch (Kind)
            {
                case IntegratorKind.ExplicitEuler: ExplicitEuler(s, dt); break;
                case IntegratorKind.SemiImplicitEuler: SemiImplicitEuler(s, dt); break;
                case IntegratorKind.VelocityVerlet: VelocityVerlet(s, dt); break;
                default: RungeKutta4(s, dt); break;
            }
            s.Time += dt;
        }

        void Evaluate(SimulationState s, double[] position, double[] result)
        {
            system.Acceleration(position, result);
            s.Evaluations++;
        }

        void ExplicitEuler(SimulationState s, double dt)
        {
            // Both updates use the state at the start of the step
            Evaluate(s, s.Position, a);
            for (int i = 0; i < n; i++)
            {
                s.Position[i] += s.Velocity[i] * dt;
                s.Velocity[i] += a[i] * dt;
            }
            s.AccelerationValid = false;
        }

        void SemiImplicitEuler(SimulationState s, double dt)
        {
            // The position moves with the velocity it has *after* the kick: that single change makes it symplectic
            Evaluate(s, s.Position, a);
            for (int i = 0; i < n; i++)
            {
                s.Velocity[i] += a[i] * dt;
                s.Position[i] += s.Velocity[i] * dt;
            }
            s.AccelerationValid = false;
        }

        void VelocityVerlet(SimulationState s, double dt)
        {
            if (!s.AccelerationValid)
            {
                Evaluate(s, s.Position, s.Acceleration);
                s.AccelerationValid = true;
            }
            // x(t+dt) = x + v dt + ½ a dt²; then v(t+dt) = v + ½ (a(t) + a(t+dt)) dt
            for (int i = 0; i < n; i++)
                s.Position[i] += s.Velocity[i] * dt + 0.5 * s.Acceleration[i] * dt * dt;
            Evaluate(s, s.Position, a);
            for (int i = 0; i < n; i++)
            {
                s.Velocity[i] += 0.5 * (s.Acceleration[i] + a[i]) * dt;
                s.Acceleration[i] = a[i];
            }
        }

        void RungeKutta4(SimulationState s, double dt)
        {
            // The state is (x, v) and its derivative is (v, a(x)); four slopes are blended with weights 1, 2, 2, 1
            Array.Copy(s.Velocity, k1x, n);
            Evaluate(s, s.Position, k1v);

            for (int i = 0; i < n; i++)
            {
                x2[i] = s.Position[i] + 0.5 * dt * k1x[i];
                v2[i] = s.Velocity[i] + 0.5 * dt * k1v[i];
            }
            Array.Copy(v2, k2x, n);
            Evaluate(s, x2, k2v);

            for (int i = 0; i < n; i++)
            {
                x2[i] = s.Position[i] + 0.5 * dt * k2x[i];
                v2[i] = s.Velocity[i] + 0.5 * dt * k2v[i];
            }
            Array.Copy(v2, k3x, n);
            Evaluate(s, x2, k3v);

            for (int i = 0; i < n; i++)
            {
                x2[i] = s.Position[i] + dt * k3x[i];
                v2[i] = s.Velocity[i] + dt * k3v[i];
            }
            Array.Copy(v2, k4x, n);
            Evaluate(s, x2, k4v);

            for (int i = 0; i < n; i++)
            {
                s.Position[i] += dt / 6.0 * (k1x[i] + 2.0 * k2x[i] + 2.0 * k3x[i] + k4x[i]);
                s.Velocity[i] += dt / 6.0 * (k1v[i] + 2.0 * k2v[i] + 2.0 * k3v[i] + k4v[i]);
            }
            s.AccelerationValid = false;
        }
    }
}
