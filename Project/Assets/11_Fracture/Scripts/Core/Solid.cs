// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace PhysicsSim.Fracture
{
    /// <summary> Two grains glued along the side they share </summary>
    public struct Bond
    {
        public int A, B;

        /// <summary> Middle of the shared side from the centre of each grain, and its direction out of A, before anything moved </summary>
        public double AX, AY, BX, BY, NormalX, NormalY;
        public double Length;

        /// <summary> Newtons per square metre for each metre the faces move apart: E over the distance between the grains </summary>
        public double Stiffness;

        /// <summary> Its own strength as a multiple of the material's </summary>
        public double Strength;
        public bool Broken;
        public double BrokenAt;

        /// <summary> Tension at the worst end of the side, the last time it was looked at (Pa) </summary>
        public double Tension;

        /// <summary> Which side of A it is, to draw it </summary>
        public int Side;
    }

    /// <summary> A heavy round thing to hit with </summary>
    public sealed class Ball
    {
        public double X, Y, VX, VY, Angle, Spin, Radius, Mass;
        internal double FX, FY, Torque;
    }

    /// <summary>
    ///     A brittle solid as rigid grains joined by elastic sides (a rigid-body-spring network). Each side carries
    ///     a force and a moment, so there is a stress in it that can be compared with what the material stands: when
    ///     it is more, the side breaks, its load goes to its neighbours, and that is how a crack runs.
    /// </summary>
    public sealed class Solid
    {
        // Material, per metre of depth
        public double Density = 2000, Stiffness = 80e6;

        /// <summary> Tension it stands, in pascals. In shear it stands twice that, and more when pressed together. </summary>
        public double Strength = 1e6;
        public double Friction = 0.6, GravityY = -9.81;

        /// <summary> Share of critical damping of the fastest vibration of one grain </summary>
        public double Damping = 0.12;
        public bool CanBreak = true;

        public int Count { get; private set; }
        public double[] X, Y, Angle, VX, VY, Spin, Mass, Inertia;

        /// <summary> Held in place, or moved at a set speed </summary>
        public bool[] Held;
        public double[] HeldVX, HeldVY;
        public Grain[] Outline;

        /// <summary> Piece each grain belongs to, numbered from 0 </summary>
        public int[] Piece;
        public int Pieces { get; private set; }
        public Bond[] Bonds;
        public readonly List<Ball> Balls = new List<Ball>();

        public double Time { get; private set; }
        public int BrokenCount { get; private set; }
        public double CrackLength { get; private set; }
        public double LastBreak { get; private set; } = -1e9;
        public double TimeStep { get; private set; }
        public int ContactPairs => pairCount;

        /// <summary> Total force on the grains held, by what they are tied to (N per metre of depth) </summary>
        public double HeldForceX { get; private set; }
        public double HeldForceY { get; private set; }

        /// <summary> Force needed to go on moving the grains that are pulled upwards (N per metre of depth) </summary>
        public double PullForce { get; private set; }

        /// <summary> Speed of sound along a bar: how fast the news of a hit travels </summary>
        public double WaveSpeed => Math.Sqrt(Stiffness / Density);

        const int ContactEvery = 4, SearchEvery = 16;

        double[] cos, sin, fx, fy, torque, radius;
        // The corners of all grains in a row, those of grain i from firstCorner[i] to firstCorner[i + 1], and for the side
        // that starts at each corner its outward normal and its distance from the centre
        double[] cornerX, cornerY, normalX, normalY, offset;
        int[] firstCorner;
        double size, smallest;
        bool piecesStale;
        int steps;
        // Grains that may touch, two numbers for each pair
        int[] pairList = new int[512];
        int pairCount;
        readonly Dictionary<long, List<int>> buckets = new Dictionary<long, List<int>>();
        readonly Stack<List<int>> spare = new Stack<List<int>>();

        public Solid(IReadOnlyList<Grain> grains, double unevenness, int seed, double density = 2000, double stiffness = 80e6)
        {
            Density = density;
            Stiffness = stiffness;
            int n = Count = grains.Count;
            X = new double[n]; Y = new double[n]; Angle = new double[n]; VX = new double[n]; VY = new double[n]; Spin = new double[n];
            Mass = new double[n]; Inertia = new double[n]; Held = new bool[n]; HeldVX = new double[n]; HeldVY = new double[n];
            Piece = new int[n]; Outline = new Grain[n];
            cos = new double[n]; sin = new double[n]; fx = new double[n]; fy = new double[n]; torque = new double[n]; radius = new double[n];
            firstCorner = new int[n + 1];
            for (int i = 0; i < n; i++) firstCorner[i + 1] = firstCorner[i] + grains[i].X.Length;
            int corners = firstCorner[n];
            cornerX = new double[corners]; cornerY = new double[corners]; normalX = new double[corners]; normalY = new double[corners]; offset = new double[corners];
            var random = new Random(seed);
            var bonds = new List<Bond>();
            double area = 0;
            for (int i = 0; i < n; i++)
            {
                var g = Outline[i] = grains[i];
                area += g.Area;
                X[i] = g.CenterX;
                Y[i] = g.CenterY;
                cos[i] = 1;
                Mass[i] = Density * g.Area;
                int m = g.X.Length;
                int at = firstCorner[i];
                double inertia = 0;
                for (int k = 0; k < m; k++)
                {
                    int q = (k + 1) % m;
                    double ax = g.X[k] - X[i], ay = g.Y[k] - Y[i], bx = g.X[q] - X[i], by = g.Y[q] - Y[i];
                    cornerX[at + k] = ax;
                    cornerY[at + k] = ay;
                    radius[i] = Math.Max(radius[i], Math.Sqrt(ax * ax + ay * ay));
                    inertia += (ax * by - bx * ay) * (ax * ax + ax * bx + bx * bx + ay * ay + ay * by + by * by) / 12;
                    double length = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
                    if (length < 1e-9) continue; // a corner cut to nothing: leaves a side that never decides a contact
                    normalX[at + k] = (by - ay) / length;
                    normalY[at + k] = (ax - bx) / length;
                    offset[at + k] = normalX[at + k] * ax + normalY[at + k] * ay;
                    int j = g.Across[k];
                    if (j <= i) continue;
                    double mx = (g.X[k] + g.X[q]) / 2, my = (g.Y[k] + g.Y[q]) / 2;
                    double dx = grains[j].CenterX - X[i], dy = grains[j].CenterY - Y[i];
                    // Uneven glue: some sides are weaker than others, as in any real material
                    double strength = 1 + unevenness * (random.NextDouble() + random.NextDouble() - 1);
                    bonds.Add(new Bond
                    {
                        A = i, B = j, AX = mx - X[i], AY = my - Y[i], BX = mx - grains[j].CenterX, BY = my - grains[j].CenterY,
                        NormalX = normalX[at + k], NormalY = normalY[at + k], Length = length, Side = k, Strength = strength,
                        Stiffness = Stiffness / Math.Abs(dx * normalX[at + k] + dy * normalY[at + k]),
                    });
                }
                Inertia[i] = Density * inertia;
            }
            Bonds = bonds.ToArray();
            size = Math.Sqrt(area / n);
            ChooseTimeStep();
            FindPieces();
        }

        /// <summary> The stiffest grain for its mass sets how long a step can be before the springs overshoot </summary>
        void ChooseTimeStep()
        {
            var push = new double[Count];
            var twist = new double[Count];
            foreach (var b in Bonds)
            {
                double k = b.Stiffness * b.Length, bend = k * b.Length * b.Length / 12;
                push[b.A] += k;
                push[b.B] += k;
                twist[b.A] += bend + k * (b.AX * b.AX + b.AY * b.AY);
                twist[b.B] += bend + k * (b.BX * b.BX + b.BY * b.BY);
            }
            // A few tiny grains would slow down all the others. Those are made heavier, up to the pace of the common ones:
            // they are little of the whole, and how fast they shake on their own changes nothing that can be seen
            var pace = new double[Count];
            for (int i = 0; i < Count; i++) pace[i] = push[i] / Mass[i];
            Array.Sort(pace);
            double fastest = 1.6 * pace[Count / 2];
            for (int i = 0; i < Count; i++)
            {
                Mass[i] = Math.Max(Mass[i], push[i] / fastest);
                Inertia[i] = Math.Max(Inertia[i], twist[i] / fastest);
            }
            // Two neighbours moving against each other are twice as stiff
            smallest = 1 / Math.Sqrt(2 * fastest);
            TimeStep = 0.9 * smallest;
        }

        /// <summary> Glue already broken along a line: a notch cut before starting </summary>
        public void Cut(double ax, double ay, double bx, double by)
        {
            for (int k = 0; k < Bonds.Length; k++)
            {
                ref var b = ref Bonds[k];
                double x0 = X[b.A], y0 = Y[b.A], x1 = X[b.B], y1 = Y[b.B];
                double s0 = (bx - ax) * (y0 - ay) - (by - ay) * (x0 - ax), s1 = (bx - ax) * (y1 - ay) - (by - ay) * (x1 - ax);
                double t0 = (x1 - x0) * (ay - y0) - (y1 - y0) * (ax - x0), t1 = (x1 - x0) * (by - y0) - (y1 - y0) * (bx - x0);
                if (s0 * s1 >= 0 || t0 * t1 >= 0 || b.Broken) continue;
                b.Broken = true;
                b.BrokenAt = double.NegativeInfinity;
            }
            FindPieces();
        }

        /// <summary> Lets the weight settle in slowly, so that turning gravity on isn't itself a blow </summary>
        public void Settle(double seconds)
        {
            bool could = CanBreak;
            CanBreak = false;
            double gravity = GravityY;
            int n = (int)(seconds / TimeStep);
            for (int i = 0; i < n; i++)
            {
                GravityY = gravity * Math.Min(1, 2.0 * i / n);
                Step();
                double keep = 1 - 3 * TimeStep / seconds * 4;
                for (int k = 0; k < Count; k++)
                {
                    VX[k] *= keep;
                    VY[k] *= keep;
                    Spin[k] *= keep;
                }
            }
            GravityY = gravity;
            CanBreak = could;
            Time = 0;
        }

        /// <summary>
        ///     One time step. The arithmetic is in <see cref="Kernel"/>, compiled by Burst: the sides first, then,
        ///     after the pieces and the pairs that may touch have been brought up to date, contacts and movement
        /// </summary>
        public unsafe void Step()
        {
            var balls = stackalloc BallState[Balls.Count];
            for (int i = 0; i < Balls.Count; i++) balls[i] = BallState.From(Balls[i]);
            Totals totals = new Totals
            {
                BrokenCount = BrokenCount, CrackLength = CrackLength, LastBreak = LastBreak, PiecesStale = piecesStale,
            };

            fixed (double* px = X, py = Y, pa = Angle, pvx = VX, pvy = VY, pspin = Spin, pm = Mass, pi = Inertia, phx = HeldVX, phy = HeldVY,
                           pcos = cos, psin = sin, pfx = fx, pfy = fy, pt = torque, pr = radius,
                           plx = cornerX, ply = cornerY, psx = normalX, psy = normalY, psd = offset)
            fixed (bool* held = Held)
            fixed (int* first = firstCorner)
            fixed (Bond* bonds = Bonds)
            {
                var kernel = new Kernel
                {
                    X = px, Y = py, Angle = pa, VX = pvx, VY = pvy, Spin = pspin, Mass = pm, Inertia = pi, HeldVX = phx, HeldVY = phy,
                    Cos = pcos, Sin = psin, Fx = pfx, Fy = pfy, Torque = pt, Radius = pr,
                    CornerX = plx, CornerY = ply, NormalX = psx, NormalY = psy, Offset = psd, First = first, Held = held, Bonds = bonds,
                    Balls = balls, Totals = &totals, Count = Count, BondCount = Bonds.Length, BallCount = Balls.Count,
                    Dt = TimeStep, Calm = 2 * Damping * smallest, Time = Time, Strength = Strength, Friction = Friction,
                    GravityY = GravityY, Stiffness = Stiffness, Size = size, CanBreak = CanBreak,
                };
                kernel.Run();
                BrokenCount = totals.BrokenCount;
                CrackLength = totals.CrackLength;
                LastBreak = totals.LastBreak;
                piecesStale = totals.PiecesStale;

                if (steps % SearchEvery == 0)
                {
                    if (piecesStale) FindPieces();
                    FindPairs();
                }
                kernel.Second = true;
                kernel.Contact = steps % ContactEvery == 0;
                fixed (int* touching = pairList)
                {
                    kernel.Pairs = touching;
                    kernel.PairCount = pairCount;
                    kernel.Run();
                }
            }
            steps++;
            HeldForceX = totals.HeldForceX;
            HeldForceY = totals.HeldForceY;
            PullForce = totals.PullForce;
            for (int i = 0; i < Balls.Count; i++) balls[i].CopyTo(Balls[i]);
            Time += TimeStep;
        }

        /// <summary> Which grains still hang together: union-find over the sides that are left </summary>
        public void FindPieces()
        {
            piecesStale = false;
            var parent = new int[Count];
            for (int i = 0; i < Count; i++) parent[i] = i;
            int Root(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }
            foreach (var b in Bonds)
                if (!b.Broken) parent[Root(b.A)] = Root(b.B);
            var number = new int[Count];
            Pieces = 0;
            for (int i = 0; i < Count; i++)
                if (Root(i) == i) number[i] = Pieces++;
            for (int i = 0; i < Count; i++) Piece[i] = number[Root(i)];
        }

        // ------------------------------------------------------------------ contacts

        /// <summary> Grains of different pieces that are close enough to touch before the next search </summary>
        void FindPairs()
        {
            pairCount = 0;
            if (Pieces < 2) return;
            foreach (var list in buckets.Values)
            {
                list.Clear();
                spare.Push(list);
            }
            buckets.Clear();
            double cell = size * 2.5, margin = size * 0.15;
            for (int i = 0; i < Count; i++)
            {
                long key = Key((int)Math.Floor(X[i] / cell), (int)Math.Floor(Y[i] / cell));
                if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = spare.Count > 0 ? spare.Pop() : new List<int>();
                list.Add(i);
            }
            for (int i = 0; i < Count; i++)
            {
                int gx = (int)Math.Floor(X[i] / cell), gy = (int)Math.Floor(Y[i] / cell);
                for (int oy = -1; oy <= 1; oy++)
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        if (!buckets.TryGetValue(Key(gx + ox, gy + oy), out var list)) continue;
                        foreach (int j in list)
                        {
                            if (j <= i || Piece[i] == Piece[j]) continue;
                            double dx = X[j] - X[i], dy = Y[j] - Y[i], reach = radius[i] + radius[j] + margin;
                            if (dx * dx + dy * dy < reach * reach) AddPair(i, j);
                        }
                    }
            }
        }

        static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        // ------------------------------------------------------------------ measurements

        /// <summary> Mean stress in each grain from the forces on its sides: σ = Σ r ⊗ f / area (Pa, tension positive) </summary>
        public void Stress(double[] xx, double[] yy, double[] xy)
        {
            Array.Clear(xx, 0, Count);
            Array.Clear(yy, 0, Count);
            Array.Clear(xy, 0, Count);
            foreach (var b in Bonds)
            {
                if (b.Broken) continue;
                int i = b.A, j = b.B;
                double ax = cos[i] * b.AX - sin[i] * b.AY, ay = sin[i] * b.AX + cos[i] * b.AY;
                double bx = cos[j] * b.BX - sin[j] * b.BY, by = sin[j] * b.BX + cos[j] * b.BY;
                double k = b.Stiffness * b.Length, px = k * (X[j] + bx - X[i] - ax), py = k * (Y[j] + by - Y[i] - ay);
                xx[i] += ax * px;
                yy[i] += ay * py;
                xy[i] += (ax * py + ay * px) / 2;
                xx[j] -= bx * px;
                yy[j] -= by * py;
                xy[j] -= (bx * py + by * px) / 2;
            }
            for (int i = 0; i < Count; i++)
            {
                xx[i] /= Outline[i].Area;
                yy[i] /= Outline[i].Area;
                xy[i] /= Outline[i].Area;
            }
        }

        /// <summary> Movement, height and what is stored in the glue (J per metre of depth) </summary>
        public double Energy()
        {
            double e = 0;
            for (int i = 0; i < Count; i++)
                e += Mass[i] * (VX[i] * VX[i] + VY[i] * VY[i]) / 2 + Inertia[i] * Spin[i] * Spin[i] / 2 - Mass[i] * GravityY * Y[i];
            foreach (var b in Bonds)
            {
                if (b.Broken) continue;
                double dx = X[b.B] + cos[b.B] * b.BX - sin[b.B] * b.BY - X[b.A] - cos[b.A] * b.AX + sin[b.A] * b.AY;
                double dy = Y[b.B] + sin[b.B] * b.BX + cos[b.B] * b.BY - Y[b.A] - sin[b.A] * b.AX - cos[b.A] * b.AY;
                double turn = Angle[b.B] - Angle[b.A];
                e += b.Stiffness * b.Length / 2 * (dx * dx + dy * dy + b.Length * b.Length / 12 * turn * turn);
            }
            foreach (var ball in Balls)
                e += ball.Mass * (ball.VX * ball.VX + ball.VY * ball.VY) / 2 + ball.Mass * ball.Radius * ball.Radius * ball.Spin * ball.Spin / 4 - ball.Mass * GravityY * ball.Y;
            return e;
        }

        /// <summary> A corner of a grain where it is now </summary>
        public (double x, double y) Corner(int i, int k)
        {
            double x = cornerX[firstCorner[i] + k], y = cornerY[firstCorner[i] + k];
            return (X[i] + cos[i] * x - sin[i] * y, Y[i] + sin[i] * x + cos[i] * y);
        }

        void AddPair(int a, int b)
        {
            if (pairCount * 2 == pairList.Length) Array.Resize(ref pairList, pairList.Length * 2);
            pairList[2 * pairCount] = a;
            pairList[2 * pairCount + 1] = b;
            pairCount++;
        }

        struct BallState
        {
            public double X, Y, VX, VY, Angle, Spin, Radius, Mass;

            public static BallState From(Ball b) => new BallState
            {
                X = b.X, Y = b.Y, VX = b.VX, VY = b.VY, Angle = b.Angle, Spin = b.Spin, Radius = b.Radius, Mass = b.Mass,
            };

            public void CopyTo(Ball b)
            {
                b.X = X; b.Y = Y; b.VX = VX; b.VY = VY; b.Angle = Angle; b.Spin = Spin;
            }
        }

        struct Totals
        {
            public int BrokenCount;
            public double CrackLength, LastBreak, HeldForceX, HeldForceY, PullForce;
            public bool PiecesStale;
        }

        /// <summary> The arithmetic of a step over the arrays of the solid, pinned while it runs </summary>
        [BurstCompile(CompileSynchronously = true)]
        unsafe struct Kernel : IJob
        {
            [NativeDisableUnsafePtrRestriction] public double* X, Y, Angle, VX, VY, Spin, Mass, Inertia, HeldVX, HeldVY, Cos, Sin, Fx, Fy, Torque, Radius;
            [NativeDisableUnsafePtrRestriction] public double* CornerX, CornerY, NormalX, NormalY, Offset;
            [NativeDisableUnsafePtrRestriction] public int* First, Pairs;
            [NativeDisableUnsafePtrRestriction] public bool* Held;
            [NativeDisableUnsafePtrRestriction] public Bond* Bonds;
            [NativeDisableUnsafePtrRestriction] public BallState* Balls;
            [NativeDisableUnsafePtrRestriction] public Totals* Totals;
            public int Count, BondCount, BallCount, PairCount;
            public double Dt, Calm, Time, Strength, Friction, GravityY, Stiffness, Size;
            public bool CanBreak, Second, Contact;

            public void Execute()
            {
                if (!Second)
                {
                    Sides();
                    return;
                }
                if (Contact) Contacts(Dt * ContactEvery);
                Move();
            }

            void Sides()
            {
                double calm = Calm;
                for (int i = 0; i < Count; i++)
                {
                    Torque[i] = 0;
                    Fx[i] = 0;
                    Fy[i] = Mass[i] * GravityY;
                }

                for (int k = 0; k < BondCount; k++)
                {
                    ref var b = ref Bonds[k];
                    if (b.Broken) continue;
                    int i = b.A, j = b.B;
                    double ci = Cos[i], si = Sin[i], cj = Cos[j], sj = Sin[j];
                    double ax = ci * b.AX - si * b.AY, ay = si * b.AX + ci * b.AY, bx = cj * b.BX - sj * b.BY, by = sj * b.BX + cj * b.BY;
                    // How far apart the two faces have moved at the middle of the side, and how fast
                    double dx = X[j] + bx - X[i] - ax, dy = Y[j] + by - Y[i] - ay, turn = Angle[j] - Angle[i];
                    double vx = VX[j] - Spin[j] * by - VX[i] + Spin[i] * ay, vy = VY[j] + Spin[j] * bx - VY[i] - Spin[i] * ax;
                    double force = b.Stiffness * b.Length;
                    double px = force * (dx + calm * vx), py = force * (dy + calm * vy);
                    double moment = force * b.Length * b.Length / 12 * (turn + calm * (Spin[j] - Spin[i]));
                    Fx[i] += px;
                    Fy[i] += py;
                    Fx[j] -= px;
                    Fy[j] -= py;
                    Torque[i] += ax * py - ay * px + moment;
                    Torque[j] -= bx * py - by * px + moment;

                    double nx = ci * b.NormalX - si * b.NormalY, ny = si * b.NormalX + ci * b.NormalY;
                    double pull = b.Stiffness * (dx * nx + dy * ny), bend = b.Stiffness * Math.Abs(turn) * b.Length / 2;
                    b.Tension = pull + bend;
                    if (!CanBreak) continue;
                    double shear = Math.Abs(b.Stiffness * (dy * nx - dx * ny)), stands = Strength * b.Strength;
                    if (b.Tension > stands || shear > 2 * stands + Friction * Math.Max(0, -pull)) Break(ref b);
                }
            }

            void Break(ref Bond b)
            {
                b.Broken = true;
                b.BrokenAt = Time;
                b.Tension = 0;
                Totals->BrokenCount++;
                Totals->CrackLength += b.Length;
                Totals->LastBreak = Time;
                Totals->PiecesStale = true;
            }

            void Move()
            {
                double dt = Dt, heldX = 0, heldY = 0, pullForce = 0;
                for (int i = 0; i < Count; i++)
                {
                    if (Held[i])
                    {
                        heldX += Fx[i];
                        heldY += Fy[i] - Mass[i] * GravityY;
                        if (HeldVY[i] > 0) pullForce -= Fy[i];
                        VX[i] = HeldVX[i];
                        VY[i] = HeldVY[i];
                        Spin[i] = 0;
                    }
                    else
                    {
                        VX[i] += Fx[i] / Mass[i] * dt;
                        VY[i] += Fy[i] / Mass[i] * dt;
                        Spin[i] += Torque[i] / Inertia[i] * dt;
                    }
                    X[i] += VX[i] * dt;
                    Y[i] += VY[i] * dt;
                    double a = Spin[i] * dt;
                    Angle[i] += a;
                    // Turned step by step instead of calling sine and cosine for every grain, and kept at length 1
                    double c = Cos[i] - Sin[i] * a, s = Sin[i] + Cos[i] * a, fix = 1.5 - 0.5 * (c * c + s * s);
                    Cos[i] = c * fix;
                    Sin[i] = s * fix;
                }
                Totals->HeldForceX = heldX;
                Totals->HeldForceY = heldY;
                Totals->PullForce = pullForce;
                for (int n = 0; n < BallCount; n++)
                {
                    BallState* ball = Balls + n;
                    ball->VY += GravityY * dt;
                    ball->X += ball->VX * dt;
                    ball->Y += ball->VY * dt;
                    ball->Angle += ball->Spin * dt;
                }
            }

            /// <summary>
            ///     Contacts push back like a stiff spring at each corner that has gone into something. They are looked at
            ///     once every few steps and count for all of them, so they are softer than the glue by as much.
            /// </summary>
            void Contacts(double dt)
            {
                double spring = Stiffness / 10;
                for (int p = 0; p < PairCount; p++)
                {
                    int i = Pairs[2 * p], j = Pairs[2 * p + 1];
                    double dx = X[j] - X[i], dy = Y[j] - Y[i], reach = Radius[i] + Radius[j];
                    if (dx * dx + dy * dy > reach * reach) continue;
                    Corners(i, j, spring, dt);
                    Corners(j, i, spring, dt);
                }
                for (int i = 0; i < Count; i++)
                {
                    if (Y[i] > Radius[i] || Held[i]) continue;
                    for (int k = First[i]; k < First[i + 1]; k++)
                    {
                        double rx = Cos[i] * CornerX[k] - Sin[i] * CornerY[k], ry = Sin[i] * CornerX[k] + Cos[i] * CornerY[k];
                        if (Y[i] + ry >= 0) continue;
                        double vx = VX[i] - Spin[i] * ry, vy = VY[i] + Spin[i] * rx;
                        Push(0, 1, -(Y[i] + ry), vx, vy, spring, Mass[i], dt, out double ix, out double iy);
                        Hit(i, rx, ry, ix, iy);
                    }
                }
                for (int n = 0; n < BallCount; n++)
                {
                    BallState* ball = Balls + n;
                    for (int i = 0; i < Count; i++)
                    {
                        double dx = ball->X - X[i], dy = ball->Y - Y[i], reach = Radius[i] + ball->Radius;
                        if (dx * dx + dy * dy < reach * reach) Touch(ball, i, spring, dt);
                    }
                    if (ball->Y >= ball->Radius) continue;
                    Push(0, 1, ball->Radius - ball->Y, ball->VX + ball->Spin * ball->Radius, ball->VY, spring * 4, ball->Mass, dt, out double ix, out double iy);
                    Hit(ball, 0, -ball->Radius, ix, iy);
                }
            }

            /// <summary> Impulse along a normal for a depth and a speed: spring, damping that never pulls, and friction </summary>
            void Push(double nx, double ny, double depth, double vx, double vy, double spring, double mass, double dt, out double ix, out double iy)
            {
                double closing = vx * nx + vy * ny;
                double normal = Math.Max(0, spring * depth - 0.5 * Math.Sqrt(spring * mass) * closing) * dt;
                double slideX = vx - closing * nx, slideY = vy - closing * ny, slide = Math.Sqrt(slideX * slideX + slideY * slideY);
                if (slide < 1e-9)
                {
                    ix = nx * normal;
                    iy = ny * normal;
                    return;
                }
                // Friction may stop the sliding, never turn it round
                double friction = Math.Min(Friction * normal, 0.25 * mass * slide) / slide;
                ix = nx * normal - slideX * friction;
                iy = ny * normal - slideY * friction;
            }

            void Hit(int i, double rx, double ry, double ix, double iy)
            {
                if (Held[i]) return;
                VX[i] += ix / Mass[i];
                VY[i] += iy / Mass[i];
                Spin[i] += (rx * iy - ry * ix) / Inertia[i];
            }

            static void Hit(BallState* ball, double rx, double ry, double ix, double iy)
            {
                ball->VX += ix / ball->Mass;
                ball->VY += iy / ball->Mass;
                ball->Spin += (rx * iy - ry * ix) / (0.5 * ball->Mass * ball->Radius * ball->Radius);
            }

            double Shared(int i, int j) => Held[i] ? Mass[j] : Held[j] ? Mass[i] : Mass[i] * Mass[j] / (Mass[i] + Mass[j]);

            /// <summary> Corners of i inside j, each pushed out through the nearest side </summary>
            void Corners(int i, int j, double spring, double dt)
            {
                int from = First[j], to = First[j + 1];
                double ci = Cos[i], si = Sin[i], cj = Cos[j], sj = Sin[j], ox = X[i] - X[j], oy = Y[i] - Y[j], limit = Radius[j] * Radius[j];
                for (int k = First[i]; k < First[i + 1]; k++)
                {
                    double rx = ci * CornerX[k] - si * CornerY[k], ry = si * CornerX[k] + ci * CornerY[k];
                    double wx = ox + rx, wy = oy + ry;
                    if (wx * wx + wy * wy > limit) continue;
                    double lx = cj * wx + sj * wy, ly = cj * wy - sj * wx, most = double.MinValue;
                    int side = -1;
                    for (int q = from; q < to; q++)
                    {
                        double gap = NormalX[q] * lx + NormalY[q] * ly - Offset[q];
                        if (gap >= 0 && Offset[q] > 0)
                        {
                            side = -1;
                            break;
                        }
                        if (gap <= most || Offset[q] <= 0) continue;
                        most = gap;
                        side = q;
                    }
                    if (side < 0) continue;
                    double gx = cj * NormalX[side] - sj * NormalY[side], gy = sj * NormalX[side] + cj * NormalY[side];
                    double vx = VX[i] - Spin[i] * ry - VX[j] + Spin[j] * wy, vy = VY[i] + Spin[i] * rx - VY[j] - Spin[j] * wx;
                    Push(gx, gy, -most, vx, vy, spring, Shared(i, j), dt, out double ix, out double iy);
                    Hit(i, rx, ry, ix, iy);
                    Hit(j, wx, wy, -ix, -iy);
                }
            }

            void Touch(BallState* ball, int i, double spring, double dt)
            {
                double wx = ball->X - X[i], wy = ball->Y - Y[i], lx = Cos[i] * wx + Sin[i] * wy, ly = Cos[i] * wy - Sin[i] * wx;
                int from = First[i], to = First[i + 1];
                // Closest point of the outline to the centre of the ball
                double best = double.MaxValue, cx = 0, cy = 0;
                bool inside = true;
                for (int k = from; k < to; k++)
                {
                    int q = k + 1 == to ? from : k + 1;
                    double ex = CornerX[q] - CornerX[k], ey = CornerY[q] - CornerY[k], length = ex * ex + ey * ey;
                    if (length < 1e-18) continue;
                    if (NormalX[k] * lx + NormalY[k] * ly > Offset[k]) inside = false;
                    double t = Math.Min(Math.Max(((lx - CornerX[k]) * ex + (ly - CornerY[k]) * ey) / length, 0), 1);
                    double qx = CornerX[k] + ex * t, qy = CornerY[k] + ey * t, d = (lx - qx) * (lx - qx) + (ly - qy) * (ly - qy);
                    if (d >= best) continue;
                    best = d;
                    cx = qx;
                    cy = qy;
                }
                double distance = Math.Sqrt(best);
                if (!inside && distance >= ball->Radius || distance < 1e-9) return;
                double sign = inside ? -1 : 1, nx = (lx - cx) / distance * sign, ny = (ly - cy) / distance * sign;
                double depth = ball->Radius - sign * distance;
                double gx = Cos[i] * nx - Sin[i] * ny, gy = Sin[i] * nx + Cos[i] * ny;
                double rx = Cos[i] * cx - Sin[i] * cy, ry = Sin[i] * cx + Cos[i] * cy;
                double bx = X[i] + rx - ball->X, by = Y[i] + ry - ball->Y;
                double vx = ball->VX - ball->Spin * by - VX[i] + Spin[i] * ry, vy = ball->VY + ball->Spin * bx - VY[i] - Spin[i] * rx;
                double mass = Held[i] ? ball->Mass : ball->Mass * Mass[i] / (ball->Mass + Mass[i]);
                Push(gx, gy, Math.Min(depth, Size * 0.5), vx, vy, spring * 2, mass, dt, out double ix, out double iy);
                Hit(ball, bx, by, ix, iy);
                Hit(i, rx, ry, -ix, -iy);
            }
        }
    }
}
