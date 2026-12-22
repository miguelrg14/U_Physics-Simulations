// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Collision3D
{
    public sealed class Body
    {
        public int Id;
        public Shape Shape;
        public Vector3 Position, Velocity, Spin;
        public Quaternion Rotation = Quaternion.identity;
        public float Mass, InvMass;
        /// <summary> One over the moment of inertia about each of its axes </summary>
        public Vector3 InvInertia;
        public float Friction = 0.6f, Bounce;
        /// <summary> Share of the spin lost per second, or round things would roll for ever </summary>
        public float Drag = 0.2f;
        public bool Asleep;
        public float Still;
        public int Look;

        public Vector3 Min, Max;
        internal Vector3 X, Y, Z; // its axes in the world
        public int Island;

        public bool Fixed => InvMass == 0f;

        public Vector3 Turned(Vector3 torque) =>
            X * (InvInertia.x * Vector3.Dot(X, torque)) + Y * (InvInertia.y * Vector3.Dot(Y, torque)) + Z * (InvInertia.z * Vector3.Dot(Z, torque));

        public Vector3 AngularMomentum
        {
            get
            {
                if (Fixed) return Vector3.zero;
                return X * (Vector3.Dot(X, Spin) / InvInertia.x) + Y * (Vector3.Dot(Y, Spin) / InvInertia.y) + Z * (Vector3.Dot(Z, Spin) / InvInertia.z);
            }
        }

        public float Energy => Fixed ? 0f : 0.5f * Mass * Velocity.sqrMagnitude + 0.5f * Vector3.Dot(Spin, AngularMomentum);

        public void Place()
        {
            X = Rotation * Vector3.right; Y = Rotation * Vector3.up; Z = Rotation * Vector3.forward;
        }

        public void Bound(float margin)
        {
            var p = Shape.Points;
            float grow = Shape.Radius + margin;
            if (p.Length == 1) { Min = Position - Vector3.one * grow; Max = Position + Vector3.one * grow; return; }
            Vector3 low = Vector3.one * float.MaxValue, high = -low;
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 q = X * p[i].x + Y * p[i].y + Z * p[i].z;
                low = Vector3.Min(low, q); high = Vector3.Max(high, q);
            }
            Min = Position + low - Vector3.one * grow; Max = Position + high + Vector3.one * grow;
        }
    }

    /// <summary> Something that ties two bodies together, solved along with the contacts </summary>
    public interface IJoint
    {
        Body A { get; }
        Body B { get; }
        /// <summary> Once per step, with the length of the substep </summary>
        void Prepare(float h);
        /// <summary> At the start of each substep: its own forces and the pushes it ended the last one with </summary>
        void Start(float h);
        void Solve(float h, bool soft);
    }

    /// <summary>
    ///     Rigid bodies in 3D. Contacts are found once per step and solved in several short substeps, as soft springs first
    ///     and then once more without them, so that pushing bodies apart adds no speed (Catto, "Solver2D", 2024). Groups of
    ///     bodies at rest go to sleep
    /// </summary>
    public sealed class World
    {
        public readonly List<Body> Bodies = new List<Body>();
        public readonly List<Contact> Contacts = new List<Contact>();
        public readonly Tree Tree = new Tree();
        public readonly List<IJoint> Joints = new List<IJoint>();
        /// <summary> Times the joints are gone through in each substep: a chain needs more than a pile </summary>
        public int JointRounds = 4;
        /// <summary> Pairs that never touch, as an arm and its shoulder </summary>
        readonly HashSet<long> apart = new HashSet<long>();
        public Vector3 Gravity = new Vector3(0f, -9.81f, 0f);
        public int Substeps = 4;
        public bool Sleeping = true, WarmStart = true;
        /// <summary> How to run a loop: on many threads or on this one </summary>
        public Action<int, int, Action<int>> For = (from, to, body) => { for (int i = from; i < to; i++) body(i); };

        public int Pairs { get; private set; }
        public int Awake { get; private set; }
        public int Islands { get; private set; }
        public float GjkSteps { get; private set; }

        readonly Dictionary<long, Contact> known = new Dictionary<long, Contact>();
        readonly Stack<Contact> spare = new Stack<Contact>();
        readonly List<Contact> pending = new List<Contact>();
        readonly List<int> near = new List<int>();
        readonly Stack<int> stack = new Stack<int>();
        [ThreadStatic] static Manifold manifold;
        int stamp;
        int[] root = new int[64];

        const float SleepAfter = 0.5f, SleepSpeed = 0.06f, MostPushOut = 3f;

        public Body Add(Shape shape, Vector3 position, Quaternion rotation, float density)
        {
            var b = new Body { Id = Bodies.Count, Shape = shape, Position = position, Rotation = Turn.Unit(rotation) };
            if (density > 0f)
            {
                b.Mass = shape.Volume * density;
                b.InvMass = 1f / b.Mass;
                b.InvInertia = new Vector3(1f / shape.Inertia.x, 1f / shape.Inertia.y, 1f / shape.Inertia.z) / density;
            }
            b.Place();
            Bodies.Add(b);
            return b;
        }

        static long Key(Body a, Body b) => a.Id < b.Id ? (long)a.Id << 32 | (uint)b.Id : (long)b.Id << 32 | (uint)a.Id;
        public void KeepApart(Body a, Body b) => apart.Add(Key(a, b));

        public void Step(float dt)
        {
            Find(dt);
            Group(dt);
            float h = dt / Substeps;
            Prepare(h);
            foreach (var j in Joints) if (!j.A.Asleep || !j.B.Asleep) j.Prepare(h);
            for (int s = 0; s < Substeps; s++)
            {
                foreach (var b in Bodies) if (!b.Fixed && !b.Asleep) b.Velocity += Gravity * h;
                if (WarmStart || s > 0) Warm();
                foreach (var j in Joints) if (!j.A.Asleep || !j.B.Asleep) j.Start(h);
                Join(h, true);
                Solve(h, true);
                foreach (var b in Bodies) if (!b.Fixed && !b.Asleep) Move(b, h);
                Join(h, false);
                Solve(h, false);
            }
            Rebound();
        }

        void Join(float h, bool soft)
        {
            if (Joints.Count == 0) return;
            for (int round = 0; round < JointRounds; round++)
                foreach (var j in Joints) if (!j.A.Asleep || !j.B.Asleep) j.Solve(h, soft);
        }

        /// <summary> Without forces what stays the same is the angular momentum, not the spin: that is why a book tumbles </summary>
        static void Move(Body b, float h)
        {
            b.Position += b.Velocity * h;
            if (b.Spin == Vector3.zero) return;
            var momentum = b.AngularMomentum;
            // The spin half way through, for a turn exact to the second order
            var half = b.Rotation;
            b.Rotation = Turn.Spin(half, b.Spin, h / 2f);
            b.Place();
            var middle = b.Turned(momentum);
            b.Rotation = Turn.Spin(half, middle, h);
            b.Place();
            b.Spin = b.Turned(momentum) * (1f - b.Drag * h);
        }

        // ───────────────────────────── Who touches whom ─────────────────────────────

        void Find(float dt)
        {
            foreach (var b in Bodies)
            {
                if (b.Asleep) continue;
                b.Bound(Manifold.Margin / 2f);
                // As far as it can go in this step
                Vector3 go = b.Velocity * dt;
                b.Min = Vector3.Min(b.Min, b.Min + go); b.Max = Vector3.Max(b.Max, b.Max + go);
            }
            Tree.Build(Bodies);
            stamp++;
            pending.Clear(); Contacts.Clear();
            Pairs = 0;
            foreach (var a in Bodies)
            {
                if (a.Fixed || a.Asleep) continue;
                near.Clear();
                Tree.Query(a.Min, a.Max, near, stack);
                foreach (int j in near)
                {
                    var b = Bodies[j];
                    // Two awake bodies find each other twice
                    if (b == a || !b.Fixed && !b.Asleep && b.Id < a.Id) continue;
                    Body first = a.Id < b.Id ? a : b, second = first == a ? b : a;
                    long key = (long)first.Id << 32 | (uint)second.Id;
                    if (apart.Count > 0 && apart.Contains(key)) continue;
                    if (!known.TryGetValue(key, out var c))
                    {
                        c = spare.Count > 0 ? spare.Pop() : new Contact();
                        c.A = first; c.B = second; c.Count = 0;
                        known[key] = c;
                    }
                    c.Stamp = stamp;
                    pending.Add(c);
                    Pairs++;
                }
            }
            For(0, pending.Count, i => (manifold ?? (manifold = new Manifold())).Update(pending[i]));
            // Contacts between sleepers are kept as they were
            dead.Clear();
            long steps = 0;
            foreach (var pair in known)
            {
                var c = pair.Value;
                bool sleeping = (c.A.Asleep || c.A.Fixed) && (c.B.Asleep || c.B.Fixed);
                if (c.Stamp != stamp && !sleeping) { dead.Add(pair.Key); continue; }
                if (c.Stamp == stamp) steps += c.GjkSteps;
                if (c.Count > 0) Contacts.Add(c);
            }
            GjkSteps = Pairs > 0 ? steps / (float)Pairs : 0f;
            foreach (long key in dead) { spare.Push(known[key]); known.Remove(key); }
            // In the same order whatever way they were found, for the same result every time
            Contacts.Sort((p, q) => p.A.Id != q.A.Id ? p.A.Id.CompareTo(q.A.Id) : p.B.Id.CompareTo(q.B.Id));
        }

        readonly List<long> dead = new List<long>();

        // ───────────────────────────── Islands ─────────────────────────────

        int Root(int i)
        {
            while (root[i] != i) i = root[i] = root[root[i]];
            return i;
        }

        void Group(float dt)
        {
            int n = Bodies.Count;
            if (root.Length < n) root = new int[n * 2];
            for (int i = 0; i < n; i++) root[i] = i;
            foreach (var c in Contacts)
            {
                if (c.A.Fixed || c.B.Fixed) continue;
                int a = Root(c.A.Id), b = Root(c.B.Id);
                if (a != b) root[Mathf.Max(a, b)] = Mathf.Min(a, b);
            }
            foreach (var j in Joints)
            {
                if (j.A.Fixed || j.B.Fixed) continue;
                int a = Root(j.A.Id), b = Root(j.B.Id);
                if (a != b) root[Mathf.Max(a, b)] = Mathf.Min(a, b);
            }
            // An island sleeps when all of it has been still for a while, and wakes up all at once
            var calm = new float[n];
            for (int i = 0; i < n; i++) calm[i] = float.MaxValue;
            Awake = Islands = 0;
            foreach (var b in Bodies)
            {
                if (b.Fixed) continue;
                if (!b.Asleep) b.Still = b.Velocity.sqrMagnitude + b.Spin.sqrMagnitude * b.Shape.Reach * b.Shape.Reach < SleepSpeed * SleepSpeed ? b.Still + dt : 0f;
                b.Island = Root(b.Id);
                if (b.Island == b.Id) Islands++;
                calm[b.Island] = Mathf.Min(calm[b.Island], b.Still);
            }
            foreach (var b in Bodies)
            {
                if (b.Fixed) continue;
                bool sleep = Sleeping && calm[b.Island] >= SleepAfter;
                if (b.Asleep && !sleep) b.Still = 0f;
                b.Asleep = sleep;
                if (sleep) { b.Velocity = b.Spin = Vector3.zero; b.Still = Mathf.Max(b.Still, SleepAfter); } else Awake++;
            }
        }

        public void WakeAll()
        {
            foreach (var b in Bodies) { b.Asleep = false; b.Still = 0f; }
        }

        // ───────────────────────────── Pushes ─────────────────────────────

        float biasRate, massScale, pushScale;

        void Prepare(float h)
        {
            // A spring as stiff as the substep allows, and heavily damped
            float hertz = Mathf.Min(30f, 0.25f / h), omega = 2f * Mathf.PI * hertz, a1 = 20f + h * omega, a2 = h * omega * a1, a3 = 1f / (1f + a2);
            biasRate = omega / a1; massScale = a2 * a3; pushScale = a3;
            for (int i = Contacts.Count - 1; i >= 0; i--)
            {
                var c = Contacts[i];
                if ((c.A.Asleep || c.A.Fixed) && (c.B.Asleep || c.B.Fixed)) { Contacts[i] = Contacts[Contacts.Count - 1]; asleep.Add(c); Contacts.RemoveAt(Contacts.Count - 1); continue; }
            }
            foreach (var c in Contacts)
            {
                Body a = c.A, b = c.B;
                for (int k = 0; k < c.Count; k++)
                {
                    ref var p = ref c.Points[k];
                    p.MassN = 1f / Give(a, b, p.ArmA, p.ArmB, c.Normal);
                    p.Mass1 = 1f / Give(a, b, p.ArmA, p.ArmB, c.Along1);
                    p.Mass2 = 1f / Give(a, b, p.ArmA, p.ArmB, c.Along2);
                    p.Approach = Vector3.Dot(b.Velocity + Vector3.Cross(b.Spin, p.ArmB) - a.Velocity - Vector3.Cross(a.Spin, p.ArmA), c.Normal);
                    p.MostPush = 0f;
                    if (!WarmStart) p.Push = p.Slide1 = p.Slide2 = 0f;
                    // What is left when the turns of both are taken away, to follow it during the substeps
                    p.Separation -= Vector3.Dot(p.ArmB + b.Position - p.ArmA - a.Position, c.Normal);
                }
            }
        }

        readonly List<Contact> asleep = new List<Contact>();

        static float Give(Body a, Body b, Vector3 ra, Vector3 rb, Vector3 n)
        {
            Vector3 x = Vector3.Cross(ra, n), y = Vector3.Cross(rb, n);
            return a.InvMass + b.InvMass + Vector3.Dot(x, a.Turned(x)) + Vector3.Dot(y, b.Turned(y));
        }

        static void Push(Body a, Body b, in ContactPoint p, Vector3 impulse)
        {
            if (a.InvMass > 0f) { a.Velocity -= impulse * a.InvMass; a.Spin -= a.Turned(Vector3.Cross(p.ArmA, impulse)); }
            if (b.InvMass > 0f) { b.Velocity += impulse * b.InvMass; b.Spin += b.Turned(Vector3.Cross(p.ArmB, impulse)); }
        }

        void Warm()
        {
            foreach (var c in Contacts)
                for (int k = 0; k < c.Count; k++)
                {
                    ref var p = ref c.Points[k];
                    Push(c.A, c.B, p, c.Normal * p.Push + c.Along1 * p.Slide1 + c.Along2 * p.Slide2);
                }
        }

        void Solve(float h, bool soft)
        {
            foreach (var c in Contacts)
            {
                Body a = c.A, b = c.B;
                Vector3 n = c.Normal, between = b.Position - a.Position;
                float friction = Mathf.Sqrt(a.Friction * b.Friction);
                for (int k = 0; k < c.Count; k++)
                {
                    ref var p = ref c.Points[k];
                    Vector3 v = b.Velocity + Vector3.Cross(b.Spin, p.ArmB) - a.Velocity - Vector3.Cross(a.Spin, p.ArmA);
                    float gap = p.Separation + Vector3.Dot(b.Rotation * p.LocalB + between - a.Rotation * p.LocalA, n);
                    float bias = 0f, mass = 1f, slack = 0f;
                    if (gap > 0f) bias = gap / h; // not there yet: it may come closer, but not go through
                    else if (soft) { bias = Mathf.Max(biasRate * gap, -MostPushOut); mass = massScale; slack = pushScale; }
                    float push = -p.MassN * mass * (Vector3.Dot(v, n) + bias) - slack * p.Push, was = p.Push;
                    p.Push = Mathf.Max(0f, was + push);
                    p.MostPush = Mathf.Max(p.MostPush, p.Push);
                    Push(a, b, p, n * (p.Push - was));
                }
                for (int k = 0; k < c.Count; k++)
                {
                    ref var p = ref c.Points[k];
                    Vector3 v = b.Velocity + Vector3.Cross(b.Spin, p.ArmB) - a.Velocity - Vector3.Cross(a.Spin, p.ArmA);
                    float x = p.Slide1 - p.Mass1 * Vector3.Dot(v, c.Along1), y = p.Slide2 - p.Mass2 * Vector3.Dot(v, c.Along2);
                    // Both ways share one limit, so it is the same in every direction
                    float most = friction * p.Push, length = Mathf.Sqrt(x * x + y * y);
                    if (length > most) { float f = most / length; x *= f; y *= f; }
                    Vector3 impulse = c.Along1 * (x - p.Slide1) + c.Along2 * (y - p.Slide2);
                    p.Slide1 = x; p.Slide2 = y;
                    Push(a, b, p, impulse);
                }
            }
        }

        /// <summary> Bounces come at the end, from the speed they had before </summary>
        void Rebound()
        {
            foreach (var c in Contacts)
            {
                float bounce = Mathf.Max(c.A.Bounce, c.B.Bounce);
                if (bounce == 0f) continue;
                for (int k = 0; k < c.Count; k++)
                {
                    ref var p = ref c.Points[k];
                    if (p.Approach > -1f || p.MostPush == 0f) continue;
                    Vector3 v = c.B.Velocity + Vector3.Cross(c.B.Spin, p.ArmB) - c.A.Velocity - Vector3.Cross(c.A.Spin, p.ArmA);
                    float push = -p.MassN * (Vector3.Dot(v, c.Normal) + bounce * p.Approach), was = p.Push;
                    p.Push = Mathf.Max(0f, was + push);
                    Push(c.A, c.B, p, c.Normal * (p.Push - was));
                }
            }
            Contacts.AddRange(asleep);
            asleep.Clear();
        }

        // ───────────────────────────── Rays ─────────────────────────────

        public Body Hit(Vector3 origin, Vector3 way, out float distance)
        {
            Body best = null;
            distance = float.MaxValue;
            foreach (var b in Bodies)
            {
                float d = Hit(b, origin, way);
                if (d >= 0f && d < distance) { distance = d; best = b; }
            }
            return best;
        }

        static float Hit(Body b, Vector3 origin, Vector3 way)
        {
            var back = Turn.Back(b.Rotation);
            Vector3 o = back * (origin - b.Position), d = back * way;
            if (b.Shape.Faces.Length == 0)
            {
                // Marching to the nearest point of the core is enough for balls and capsules
                float t = 0f;
                for (int i = 0; i < 40; i++)
                {
                    Vector3 p = o + d * t;
                    Vector3 near = b.Shape.Points[0];
                    if (b.Shape.Points.Length == 2) near.y = Mathf.Clamp(p.y, b.Shape.Points[0].y, b.Shape.Points[1].y);
                    float gap = (p - near).magnitude - b.Shape.Radius;
                    if (gap < 1e-3f) return t;
                    t += gap;
                    if (t > 500f) break;
                }
                return -1f;
            }
            float enter = 0f, leave = float.MaxValue;
            for (int f = 0; f < b.Shape.Faces.Length; f++)
            {
                Vector3 n = b.Shape.Normals[f];
                float gap = Vector3.Dot(n, b.Shape.Points[b.Shape.Faces[f][0]] - o), speed = Vector3.Dot(n, d);
                if (Mathf.Abs(speed) < 1e-7f) { if (gap < 0f) return -1f; continue; }
                float t = gap / speed;
                if (speed < 0f) enter = Mathf.Max(enter, t); else leave = Mathf.Min(leave, t);
            }
            return enter <= leave ? enter : -1f;
        }
    }
}
