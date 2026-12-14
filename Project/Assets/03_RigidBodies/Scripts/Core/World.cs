// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace PhysicsSim.RigidBodies
{
    public struct SolverSettings
    {
        public int Iterations;
        /// <summary> Start each step from last step's impulses: stacks settle in a few iterations instead of many </summary>
        public bool WarmStarting;
        /// <summary> Clamp the accumulated impulse instead of each increment (Catto): without it stacks jitter </summary>
        public bool AccumulateImpulses;
        /// <summary> Fraction of the overlap removed per step </summary>
        public float Baumgarte;
        /// <summary> Overlap allowed without correction, so resting contacts do not flicker on and off </summary>
        public float Slop;
        /// <summary> Closing speed below which bodies do not bounce, so resting bodies stay at rest </summary>
        public float RestitutionThreshold;

        public static SolverSettings Default => new SolverSettings
        {
            Iterations = 10,
            WarmStarting = true,
            AccumulateImpulses = true,
            Baumgarte = 0.2f,
            Slop = 0.01f,
            RestitutionThreshold = 1f,
        };
    }

    /// <summary>
    ///     2D rigid body world: broad phase (sweep and prune on x), narrow phase (<see cref="Collision"/>),
    ///     sequential impulses with warm starting (<see cref="Arbiter"/>), semi-implicit Euler integration.
    /// </summary>
    public sealed class World
    {
        public Vec2 Gravity = new Vec2(0, -9.81f);
        public SolverSettings Settings = SolverSettings.Default;

        public readonly List<Body> Bodies = new List<Body>();
        public readonly List<Arbiter> Arbiters = new List<Arbiter>();
        readonly Dictionary<long, Arbiter> arbiterByPair = new Dictionary<long, Arbiter>();

        /// <summary> Pairs whose bounding boxes overlapped in the last step </summary>
        public int BroadPhasePairs { get; private set; }
        public int ContactCount { get; private set; }
        int stamp;

        // Grab joint: a damped spring from a point on a body to the mouse
        public Body Grabbed;
        public Vec2 GrabLocalPoint, GrabTarget;
        public float GrabStiffness = 120f;

        readonly List<int> order = new List<int>();
        float[] minX = new float[64], maxX = new float[64], minY = new float[64], maxY = new float[64];

        public Body Add(Body body)
        {
            body.Id = Bodies.Count;
            Bodies.Add(body);
            return body;
        }

        public void Clear()
        {
            Bodies.Clear();
            Arbiters.Clear();
            arbiterByPair.Clear();
            Grabbed = null;
        }

        public void Step(float dt)
        {
            if (dt <= 0) return;
            float invDt = 1f / dt;

            BroadPhase();

            // Forces -> velocities
            ApplyGrab();
            foreach (var b in Bodies)
            {
                if (b.IsStatic) continue;
                b.Velocity += (Gravity + b.Force * b.InvMass) * dt;
                b.AngularVelocity += b.InvInertia * b.Torque * dt;
            }

            var settings = Settings;
            foreach (var arbiter in Arbiters) arbiter.PreStep(invDt, settings);
            for (int i = 0; i < settings.Iterations; i++)
                foreach (var arbiter in Arbiters)
                    arbiter.ApplyImpulses(settings);

            // Velocities -> positions
            foreach (var b in Bodies)
            {
                b.Force = Vec2.Zero;
                b.Torque = 0;
                if (b.IsStatic) continue;
                b.Position += b.Velocity * dt;
                b.Angle += b.AngularVelocity * dt;
                b.UpdateRotation();
            }
        }

        void ApplyGrab()
        {
            if (Grabbed == null || Grabbed.IsStatic) return;
            // Spring and critical damping scaled by the body's mass, so light and heavy bodies follow alike
            Vec2 anchor = Grabbed.ToWorld(GrabLocalPoint);
            float k = GrabStiffness * Grabbed.Mass;
            float c = 2f * MathF.Sqrt(GrabStiffness) * Grabbed.Mass;
            Vec2 force = (GrabTarget - anchor) * k - Grabbed.VelocityAt(anchor) * c;
            Grabbed.ApplyForceAt(force, anchor);
            // Some rotational drag, or a body held by a corner spins forever
            Grabbed.AngularVelocity *= 0.98f;
        }

        void BroadPhase()
        {
            int n = Bodies.Count;
            if (minX.Length < n)
            {
                Array.Resize(ref minX, n * 2); Array.Resize(ref maxX, n * 2);
                Array.Resize(ref minY, n * 2); Array.Resize(ref maxY, n * 2);
            }
            order.Clear();
            for (int i = 0; i < n; i++)
            {
                var b = Bodies[i];
                float r = b.Shape.BoundingRadius;
                minX[i] = b.Position.X - r; maxX[i] = b.Position.X + r;
                minY[i] = b.Position.Y - r; maxY[i] = b.Position.Y + r;
                order.Add(i);
            }
            // Sweep and prune: sorted by left edge, a body only needs checking against the ones that start before it ends
            order.Sort((p, q) => minX[p].CompareTo(minX[q]));

            stamp++;
            int pairs = 0, contacts = 0;
            for (int oi = 0; oi < n; oi++)
            {
                int i = order[oi];
                for (int oj = oi + 1; oj < n; oj++)
                {
                    int j = order[oj];
                    if (minX[j] > maxX[i]) break;
                    if (minY[j] > maxY[i] || maxY[j] < minY[i]) continue;
                    Body a = Bodies[Math.Min(i, j)], b = Bodies[Math.Max(i, j)];
                    if (a.IsStatic && b.IsStatic) continue;
                    pairs++;

                    var manifold = Collision.Collide(a, b);
                    if (manifold.Count == 0) continue;
                    long key = ((long)a.Id << 32) | (uint)b.Id;
                    if (!arbiterByPair.TryGetValue(key, out var arbiter))
                    {
                        arbiter = new Arbiter(a, b);
                        arbiterByPair.Add(key, arbiter);
                    }
                    arbiter.Update(manifold, Settings.WarmStarting);
                    arbiter.Stamp = stamp;
                    contacts += arbiter.Count;
                }
            }

            // Keep only pairs that touched this step, in a stable order (by pair key) so runs are deterministic
            Arbiters.Clear();
            List<long> stale = null;
            foreach (var kv in arbiterByPair)
            {
                if (kv.Value.Stamp == stamp) Arbiters.Add(kv.Value);
                else (stale ??= new List<long>()).Add(kv.Key);
            }
            if (stale != null) foreach (long key in stale) arbiterByPair.Remove(key);
            Arbiters.Sort((p, q) => p.A.Id != q.A.Id ? p.A.Id.CompareTo(q.A.Id) : p.B.Id.CompareTo(q.B.Id));

            BroadPhasePairs = pairs;
            ContactCount = contacts;
        }

        public Body BodyAt(Vec2 point)
        {
            for (int i = Bodies.Count - 1; i >= 0; i--)
                if (!Bodies[i].IsStatic && Bodies[i].Contains(point)) return Bodies[i];
            return null;
        }

        public float KineticEnergy()
        {
            float e = 0;
            foreach (var b in Bodies) if (!b.IsStatic) e += b.KineticEnergy();
            return e;
        }

        /// <summary> Deepest overlap among the current contacts (positive number) </summary>
        public float MaxPenetration()
        {
            float worst = 0;
            foreach (var a in Arbiters)
                for (int i = 0; i < a.Count; i++)
                    worst = MathF.Max(worst, -a.Contacts[i].Separation);
            return worst;
        }
    }
}
