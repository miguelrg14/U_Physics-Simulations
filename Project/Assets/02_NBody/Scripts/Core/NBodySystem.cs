// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace PhysicsSim.NBody
{
    public enum ForceMethod
    {
        /// <summary> Every pair, once (Newton's third law): n(n-1)/2 interactions </summary>
        BruteForce,
        /// <summary> Quadtree; far groups of bodies act as one mass at their centre of mass </summary>
        BarnesHut,
    }

    /// <summary>
    ///     Bodies pulling on each other with Newtonian gravity in 2D, stepped with Velocity Verlet
    ///     (kick-drift-kick), the symplectic method demo 01 showed keeps orbits closed.
    ///     Gravity is softened: a = G m r / (r² + ε²)^(3/2), so close passes stay finite.
    ///     Plain C# with structure-of-arrays storage, so it can be copied cheaply for orbit prediction and tested.
    /// </summary>
    public sealed class NBodySystem
    {
        public double G = 1.0;
        public double Softening = 0.05;
        public ForceMethod Method = ForceMethod.BruteForce;
        /// <summary> Barnes-Hut opening angle: a node of size s at distance d is used whole when s / d &lt; θ </summary>
        public double Theta = 0.5;

        public int Count { get; private set; }
        public double Time { get; private set; }
        /// <summary> Gravitational interactions computed by the last force evaluation </summary>
        public long LastInteractions { get; private set; }

        double[] px = new double[16], py = new double[16];
        double[] vx = new double[16], vy = new double[16];
        double[] ax = new double[16], ay = new double[16];
        double[] mass = new double[16];
        bool accelerationValid;
        readonly QuadTree tree = new QuadTree();

        public double PositionX(int i) => px[i];
        public double PositionY(int i) => py[i];
        public double VelocityX(int i) => vx[i];
        public double VelocityY(int i) => vy[i];
        public double Mass(int i) => mass[i];

        public int Add(double x, double y, double velocityX, double velocityY, double m)
        {
            if (m <= 0) throw new ArgumentOutOfRangeException(nameof(m), "mass must be positive");
            if (Count == px.Length) Grow(Count * 2);
            int i = Count++;
            px[i] = x; py[i] = y; vx[i] = velocityX; vy[i] = velocityY; mass[i] = m;
            accelerationValid = false;
            return i;
        }

        public void Clear()
        {
            Count = 0;
            Time = 0;
            accelerationValid = false;
        }

        void Grow(int capacity)
        {
            Array.Resize(ref px, capacity); Array.Resize(ref py, capacity);
            Array.Resize(ref vx, capacity); Array.Resize(ref vy, capacity);
            Array.Resize(ref ax, capacity); Array.Resize(ref ay, capacity);
            Array.Resize(ref mass, capacity);
        }

        /// <summary> Independent copy (same settings), for orbit prediction </summary>
        public NBodySystem Clone()
        {
            var copy = new NBodySystem { G = G, Softening = Softening, Method = Method, Theta = Theta };
            copy.Grow(Math.Max(16, Count));
            Array.Copy(px, copy.px, Count); Array.Copy(py, copy.py, Count);
            Array.Copy(vx, copy.vx, Count); Array.Copy(vy, copy.vy, Count);
            Array.Copy(ax, copy.ax, Count); Array.Copy(ay, copy.ay, Count);
            Array.Copy(mass, copy.mass, Count);
            copy.Count = Count;
            copy.Time = Time;
            copy.accelerationValid = accelerationValid;
            return copy;
        }

        /// <summary> Changing the method or its settings changes the forces: the cached ones are stale </summary>
        public void InvalidateForces() => accelerationValid = false;

        // ------------------------------------------------------------------ stepping

        /// <summary> One Velocity Verlet step: half kick, drift, new forces, half kick. One force evaluation per step </summary>
        public void Step(double dt)
        {
            if (Count == 0) return;
            if (!accelerationValid) ComputeAccelerations();

            double half = 0.5 * dt;
            for (int i = 0; i < Count; i++)
            {
                vx[i] += ax[i] * half;
                vy[i] += ay[i] * half;
                px[i] += vx[i] * dt;
                py[i] += vy[i] * dt;
            }
            ComputeAccelerations();
            for (int i = 0; i < Count; i++)
            {
                vx[i] += ax[i] * half;
                vy[i] += ay[i] * half;
            }
            Time += dt;
        }

        public void ComputeAccelerations()
        {
            Array.Clear(ax, 0, Count);
            Array.Clear(ay, 0, Count);
            LastInteractions = Method == ForceMethod.BarnesHut ? BarnesHut() : BruteForce();
            accelerationValid = true;
        }

        long BruteForce()
        {
            double eps2 = Softening * Softening;
            for (int i = 0; i < Count; i++)
            {
                double xi = px[i], yi = py[i], mi = mass[i];
                double axi = 0, ayi = 0;
                for (int j = i + 1; j < Count; j++)
                {
                    double dx = px[j] - xi, dy = py[j] - yi;
                    double r2 = dx * dx + dy * dy + eps2;
                    double inv = 1.0 / (r2 * Math.Sqrt(r2));
                    // Same pull on both bodies, opposite directions: momentum is conserved exactly
                    double si = G * mass[j] * inv, sj = G * mi * inv;
                    axi += dx * si; ayi += dy * si;
                    ax[j] -= dx * sj; ay[j] -= dy * sj;
                }
                ax[i] += axi;
                ay[i] += ayi;
            }
            return (long)Count * (Count - 1) / 2;
        }

        long BarnesHut()
        {
            tree.Build(px, py, mass, Count);
            long interactions = 0;
            double eps2 = Softening * Softening;
            for (int i = 0; i < Count; i++)
            {
                interactions += tree.Accelerate(i, px[i], py[i], G, eps2, Theta, out double x, out double y);
                ax[i] = x;
                ay[i] = y;
            }
            return interactions;
        }

        // ------------------------------------------------------------------ conserved quantities

        public double KineticEnergy()
        {
            double e = 0;
            for (int i = 0; i < Count; i++) e += 0.5 * mass[i] * (vx[i] * vx[i] + vy[i] * vy[i]);
            return e;
        }

        /// <summary> Softened potential energy, every pair: O(n²) </summary>
        public double PotentialEnergy()
        {
            double e = 0, eps2 = Softening * Softening;
            for (int i = 0; i < Count; i++)
            for (int j = i + 1; j < Count; j++)
            {
                double dx = px[j] - px[i], dy = py[j] - py[i];
                e -= G * mass[i] * mass[j] / Math.Sqrt(dx * dx + dy * dy + eps2);
            }
            return e;
        }

        public double TotalEnergy() => KineticEnergy() + PotentialEnergy();

        public (double x, double y) Momentum()
        {
            double x = 0, y = 0;
            for (int i = 0; i < Count; i++)
            {
                x += mass[i] * vx[i];
                y += mass[i] * vy[i];
            }
            return (x, y);
        }

        public (double x, double y) CenterOfMass()
        {
            double x = 0, y = 0, m = 0;
            for (int i = 0; i < Count; i++)
            {
                x += mass[i] * px[i];
                y += mass[i] * py[i];
                m += mass[i];
            }
            return m > 0 ? (x / m, y / m) : (0, 0);
        }

        /// <summary> Shifts velocities so the total momentum is zero: the system as a whole stays in view </summary>
        public void RemoveNetMomentum()
        {
            var (mx, my) = Momentum();
            double total = 0;
            for (int i = 0; i < Count; i++) total += mass[i];
            if (total <= 0) return;
            for (int i = 0; i < Count; i++)
            {
                vx[i] -= mx / total;
                vy[i] -= my / total;
            }
            accelerationValid = false;
        }

        public double AccelerationX(int i) => ax[i];
        public double AccelerationY(int i) => ay[i];

        /// <summary> Exact (direct sum) acceleration of body <paramref name="i"/>: O(n), to measure Barnes-Hut's error </summary>
        public (double x, double y) ExactAcceleration(int i)
        {
            double x = 0, y = 0, eps2 = Softening * Softening;
            for (int j = 0; j < Count; j++)
            {
                if (j == i) continue;
                double dx = px[j] - px[i], dy = py[j] - py[i];
                double r2 = dx * dx + dy * dy + eps2;
                double s = G * mass[j] / (r2 * Math.Sqrt(r2));
                x += dx * s;
                y += dy * s;
            }
            return (x, y);
        }

        /// <summary> Index of the body nearest to (x, y), or -1 </summary>
        public int Nearest(double x, double y, double maxDistance)
        {
            int best = -1;
            double bestD2 = maxDistance * maxDistance;
            for (int i = 0; i < Count; i++)
            {
                double dx = px[i] - x, dy = py[i] - y, d2 = dx * dx + dy * dy;
                if (d2 < bestD2) { bestD2 = d2; best = i; }
            }
            return best;
        }

        /// <summary> Accelerations of the last evaluation, for tests </summary>
        public void CopyAccelerations(List<(double x, double y)> into)
        {
            if (!accelerationValid) ComputeAccelerations();
            into.Clear();
            for (int i = 0; i < Count; i++) into.Add((ax[i], ay[i]));
        }
    }
}
