// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.Integrators
{
    /// <summary>
    ///     A conservative mechanical system: positions x and velocities v of the same dimension, and an acceleration
    ///     that depends only on the positions (a = F(x) / m). That restriction is what lets Verlet and semi-implicit
    ///     Euler be symplectic, and it covers springs, pendulums and gravity.
    /// </summary>
    public interface IDynamicalSystem
    {
        string Name { get; }
        int Dimensions { get; }

        /// <summary> Writes a(x) into <paramref name="acceleration"/> </summary>
        void Acceleration(double[] position, double[] acceleration);

        /// <summary> Total energy (kinetic + potential) per unit mass </summary>
        double Energy(double[] position, double[] velocity);

        /// <summary> Starting state of the demo </summary>
        void Initial(double[] position, double[] velocity);
    }

    /// <summary> Mass on a spring: a = -(k/m) x. Has an exact solution, so the error can be measured directly </summary>
    public sealed class SpringSystem : IDynamicalSystem
    {
        public readonly double Stiffness;
        public readonly double Mass;
        public readonly double Amplitude;

        public SpringSystem(double stiffness = 4.0, double mass = 1.0, double amplitude = 1.0)
        {
            Stiffness = stiffness;
            Mass = mass;
            Amplitude = amplitude;
        }

        public string Name => "Spring";
        public int Dimensions => 1;
        public double AngularFrequency => Math.Sqrt(Stiffness / Mass);
        public double Period => 2.0 * Math.PI / AngularFrequency;

        public void Acceleration(double[] x, double[] a) => a[0] = -Stiffness / Mass * x[0];

        public double Energy(double[] x, double[] v) => 0.5 * v[0] * v[0] + 0.5 * Stiffness / Mass * x[0] * x[0];

        public void Initial(double[] x, double[] v)
        {
            x[0] = Amplitude;
            v[0] = 0.0;
        }

        /// <summary> Exact position at time t when released from rest at the amplitude </summary>
        public double ExactPosition(double t) => Amplitude * Math.Cos(AngularFrequency * t);

        public double ExactVelocity(double t) => -Amplitude * AngularFrequency * Math.Sin(AngularFrequency * t);
    }

    /// <summary> Rigid pendulum: θ'' = -(g/L) sin θ. Non-linear: wide swings take longer than small ones </summary>
    public sealed class PendulumSystem : IDynamicalSystem
    {
        public readonly double Gravity;
        public readonly double Length;
        public readonly double StartAngle;

        public PendulumSystem(double gravity = 9.81, double length = 1.0, double startAngle = 2.0)
        {
            Gravity = gravity;
            Length = length;
            StartAngle = startAngle;
        }

        public string Name => "Pendulum";
        public int Dimensions => 1;

        public void Acceleration(double[] x, double[] a) => a[0] = -Gravity / Length * Math.Sin(x[0]);

        /// <summary> Per unit mass: ½ L² θ'² + g L (1 - cos θ) </summary>
        public double Energy(double[] x, double[] v) =>
            0.5 * Length * Length * v[0] * v[0] + Gravity * Length * (1.0 - Math.Cos(x[0]));

        public void Initial(double[] x, double[] v)
        {
            x[0] = StartAngle;
            v[0] = 0.0;
        }
    }

    /// <summary> A planet around a fixed star: a = -GM r / |r|³, starting at periapsis of an ellipse of eccentricity e </summary>
    public sealed class OrbitSystem : IDynamicalSystem
    {
        public readonly double GM;
        public readonly double Periapsis;
        public readonly double Eccentricity;

        public OrbitSystem(double gm = 1.0, double periapsis = 1.0, double eccentricity = 0.5)
        {
            GM = gm;
            Periapsis = periapsis;
            Eccentricity = eccentricity;
        }

        public string Name => "Orbit";
        public int Dimensions => 2;
        public double Apoapsis => Periapsis * (1.0 + Eccentricity) / (1.0 - Eccentricity);
        public double SemiMajorAxis => (Periapsis + Apoapsis) * 0.5;
        public double Period => 2.0 * Math.PI * Math.Sqrt(SemiMajorAxis * SemiMajorAxis * SemiMajorAxis / GM);

        public void Acceleration(double[] x, double[] a)
        {
            double r2 = x[0] * x[0] + x[1] * x[1];
            double r = Math.Sqrt(r2);
            double k = -GM / (r2 * r);
            a[0] = k * x[0];
            a[1] = k * x[1];
        }

        public double Energy(double[] x, double[] v) =>
            0.5 * (v[0] * v[0] + v[1] * v[1]) - GM / Math.Sqrt(x[0] * x[0] + x[1] * x[1]);

        public void Initial(double[] x, double[] v)
        {
            // At periapsis the velocity is perpendicular to the radius: v = sqrt(GM (1 + e) / r_p)
            x[0] = Periapsis;
            x[1] = 0.0;
            v[0] = 0.0;
            v[1] = Math.Sqrt(GM * (1.0 + Eccentricity) / Periapsis);
        }

        public static double Radius(double[] x) => Math.Sqrt(x[0] * x[0] + x[1] * x[1]);
    }
}
