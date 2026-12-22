// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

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
        public int ContactPairs => pairs.Count;

        /// <summary> Total force on the grains held, by what they are tied to (N per metre of depth) </summary>
        public double HeldForceX { get; private set; }
        public double HeldForceY { get; private set; }

        /// <summary> Force needed to go on moving the grains that are pulled upwards (N per metre of depth) </summary>
        public double PullForce { get; private set; }

        /// <summary> Speed of sound along a bar: how fast the news of a hit travels </summary>
        public double WaveSpeed => Math.Sqrt(Stiffness / Density);

        const int ContactEvery = 4, SearchEvery = 16;

        double[] cos, sin, fx, fy, torque, radius;
        double[][] localX, localY, sideX, sideY, sideD;
        double size, smallest;
        bool piecesStale;
        int steps;
        readonly List<(int a, int b)> pairs = new List<(int, int)>();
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
            localX = new double[n][]; localY = new double[n][]; sideX = new double[n][]; sideY = new double[n][]; sideD = new double[n][];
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
                localX[i] = new double[m]; localY[i] = new double[m]; sideX[i] = new double[m]; sideY[i] = new double[m]; sideD[i] = new double[m];
                double inertia = 0;
                for (int k = 0; k < m; k++)
                {
                    int q = (k + 1) % m;
                    double ax = g.X[k] - X[i], ay = g.Y[k] - Y[i], bx = g.X[q] - X[i], by = g.Y[q] - Y[i];
                    localX[i][k] = ax;
                    localY[i][k] = ay;
                    radius[i] = Math.Max(radius[i], Math.Sqrt(ax * ax + ay * ay));
                    inertia += (ax * by - bx * ay) * (ax * ax + ax * bx + bx * bx + ay * ay + ay * by + by * by) / 12;
                    double length = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
                    if (length < 1e-9) continue; // a corner cut to nothing: leaves a side that never decides a contact
                    sideX[i][k] = (by - ay) / length;
                    sideY[i][k] = (ax - bx) / length;
                    sideD[i][k] = sideX[i][k] * ax + sideY[i][k] * ay;
                    int j = g.Across[k];
                    if (j <= i) continue;
                    double mx = (g.X[k] + g.X[q]) / 2, my = (g.Y[k] + g.Y[q]) / 2;
                    double dx = grains[j].CenterX - X[i], dy = grains[j].CenterY - Y[i];
                    // Uneven glue: some sides are weaker than others, as in any real material
                    double strength = 1 + unevenness * (random.NextDouble() + random.NextDouble() - 1);
                    bonds.Add(new Bond
                    {
                        A = i, B = j, AX = mx - X[i], AY = my - Y[i], BX = mx - grains[j].CenterX, BY = my - grains[j].CenterY,
                        NormalX = sideX[i][k], NormalY = sideY[i][k], Length = length, Side = k, Strength = strength,
                        Stiffness = Stiffness / Math.Abs(dx * sideX[i][k] + dy * sideY[i][k]),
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

        public void Step()
        {
            double dt = TimeStep, calm = 2 * Damping * smallest;
            Array.Clear(torque, 0, Count);
            for (int i = 0; i < Count; i++)
            {
                fx[i] = 0;
                fy[i] = Mass[i] * GravityY;
            }

            var bonds = Bonds;
            for (int k = 0; k < bonds.Length; k++)
            {
                ref var b = ref bonds[k];
                if (b.Broken) continue;
                int i = b.A, j = b.B;
                double ci = cos[i], si = sin[i], cj = cos[j], sj = sin[j];
                double ax = ci * b.AX - si * b.AY, ay = si * b.AX + ci * b.AY, bx = cj * b.BX - sj * b.BY, by = sj * b.BX + cj * b.BY;
                // How far apart the two faces have moved at the middle of the side, and how fast
                double dx = X[j] + bx - X[i] - ax, dy = Y[j] + by - Y[i] - ay, turn = Angle[j] - Angle[i];
                double vx = VX[j] - Spin[j] * by - VX[i] + Spin[i] * ay, vy = VY[j] + Spin[j] * bx - VY[i] - Spin[i] * ax;
                double force = b.Stiffness * b.Length;
                double px = force * (dx + calm * vx), py = force * (dy + calm * vy);
                double moment = force * b.Length * b.Length / 12 * (turn + calm * (Spin[j] - Spin[i]));
                fx[i] += px;
                fy[i] += py;
                fx[j] -= px;
                fy[j] -= py;
                torque[i] += ax * py - ay * px + moment;
                torque[j] -= bx * py - by * px + moment;

                double nx = ci * b.NormalX - si * b.NormalY, ny = si * b.NormalX + ci * b.NormalY;
                double pull = b.Stiffness * (dx * nx + dy * ny), bend = b.Stiffness * Math.Abs(turn) * b.Length / 2;
                b.Tension = pull + bend;
                if (!CanBreak) continue;
                double shear = Math.Abs(b.Stiffness * (dy * nx - dx * ny)), stands = Strength * b.Strength;
                if (b.Tension > stands || shear > 2 * stands + Friction * Math.Max(0, -pull)) Break(ref b);
            }

            if (steps % SearchEvery == 0)
            {
                if (piecesStale) FindPieces();
                FindPairs();
            }
            if (steps % ContactEvery == 0) Contacts(dt * ContactEvery);
            steps++;

            HeldForceX = HeldForceY = PullForce = 0;
            for (int i = 0; i < Count; i++)
            {
                if (Held[i])
                {
                    HeldForceX += fx[i];
                    HeldForceY += fy[i] - Mass[i] * GravityY;
                    if (HeldVY[i] > 0) PullForce -= fy[i];
                    VX[i] = HeldVX[i];
                    VY[i] = HeldVY[i];
                    Spin[i] = 0;
                }
                else
                {
                    VX[i] += fx[i] / Mass[i] * dt;
                    VY[i] += fy[i] / Mass[i] * dt;
                    Spin[i] += torque[i] / Inertia[i] * dt;
                }
                X[i] += VX[i] * dt;
                Y[i] += VY[i] * dt;
                double a = Spin[i] * dt;
                Angle[i] += a;
                // Turned step by step instead of calling sine and cosine for every grain, and kept at length 1
                double c = cos[i] - sin[i] * a, s = sin[i] + cos[i] * a, fix = 1.5 - 0.5 * (c * c + s * s);
                cos[i] = c * fix;
                sin[i] = s * fix;
            }
            foreach (var ball in Balls)
            {
                ball.VY += GravityY * dt;
                ball.X += ball.VX * dt;
                ball.Y += ball.VY * dt;
                ball.Angle += ball.Spin * dt;
            }
            Time += dt;
        }

        void Break(ref Bond b)
        {
            b.Broken = true;
            b.BrokenAt = Time;
            b.Tension = 0;
            BrokenCount++;
            CrackLength += b.Length;
            LastBreak = Time;
            piecesStale = true;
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
            pairs.Clear();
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
                            if (dx * dx + dy * dy < reach * reach) pairs.Add((i, j));
                        }
                    }
            }
        }

        static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        /// <summary>
        ///     Contacts push back like a stiff spring at each corner that has gone into something. They are looked at
        ///     once every few steps and count for all of them, so they are softer than the glue by as much.
        /// </summary>
        void Contacts(double dt)
        {
            double spring = Stiffness / 10;
            foreach (var (i, j) in pairs)
            {
                double dx = X[j] - X[i], dy = Y[j] - Y[i], reach = radius[i] + radius[j];
                if (dx * dx + dy * dy > reach * reach) continue;
                Corners(i, j, spring, dt);
                Corners(j, i, spring, dt);
            }
            for (int i = 0; i < Count; i++)
            {
                if (Y[i] > radius[i] || Held[i]) continue;
                for (int k = 0; k < localX[i].Length; k++)
                {
                    double rx = cos[i] * localX[i][k] - sin[i] * localY[i][k], ry = sin[i] * localX[i][k] + cos[i] * localY[i][k];
                    if (Y[i] + ry >= 0) continue;
                    double vx = VX[i] - Spin[i] * ry, vy = VY[i] + Spin[i] * rx;
                    var (ix, iy) = Push(0, 1, -(Y[i] + ry), vx, vy, spring, Mass[i], dt);
                    Hit(i, rx, ry, ix, iy);
                }
            }
            foreach (var ball in Balls)
            {
                for (int i = 0; i < Count; i++)
                {
                    double dx = ball.X - X[i], dy = ball.Y - Y[i], reach = radius[i] + ball.Radius;
                    if (dx * dx + dy * dy < reach * reach) Touch(ball, i, spring, dt);
                }
                if (ball.Y >= ball.Radius) continue;
                var (ix, iy) = Push(0, 1, ball.Radius - ball.Y, ball.VX + ball.Spin * ball.Radius, ball.VY, spring * 4, ball.Mass, dt);
                Hit(ball, 0, -ball.Radius, ix, iy);
            }
        }

        /// <summary> Impulse along a normal for a depth and a speed: spring, damping that never pulls, and friction </summary>
        (double, double) Push(double nx, double ny, double depth, double vx, double vy, double spring, double mass, double dt)
        {
            double closing = vx * nx + vy * ny;
            double normal = Math.Max(0, spring * depth - 0.5 * Math.Sqrt(spring * mass) * closing) * dt;
            double slideX = vx - closing * nx, slideY = vy - closing * ny, slide = Math.Sqrt(slideX * slideX + slideY * slideY);
            if (slide < 1e-9) return (nx * normal, ny * normal);
            // Friction may stop the sliding, never turn it round
            double friction = Math.Min(Friction * normal, 0.25 * mass * slide) / slide;
            return (nx * normal - slideX * friction, ny * normal - slideY * friction);
        }

        void Hit(int i, double rx, double ry, double ix, double iy)
        {
            if (Held[i]) return;
            VX[i] += ix / Mass[i];
            VY[i] += iy / Mass[i];
            Spin[i] += (rx * iy - ry * ix) / Inertia[i];
        }

        static void Hit(Ball ball, double rx, double ry, double ix, double iy)
        {
            ball.VX += ix / ball.Mass;
            ball.VY += iy / ball.Mass;
            ball.Spin += (rx * iy - ry * ix) / (0.5 * ball.Mass * ball.Radius * ball.Radius);
        }

        double Shared(int i, int j) => Held[i] ? Mass[j] : Held[j] ? Mass[i] : Mass[i] * Mass[j] / (Mass[i] + Mass[j]);

        /// <summary> Corners of i inside j, each pushed out through the nearest side </summary>
        void Corners(int i, int j, double spring, double dt)
        {
            double[] px = localX[i], py = localY[i], nx = sideX[j], ny = sideY[j], nd = sideD[j];
            double ci = cos[i], si = sin[i], cj = cos[j], sj = sin[j], ox = X[i] - X[j], oy = Y[i] - Y[j], limit = radius[j] * radius[j];
            for (int k = 0; k < px.Length; k++)
            {
                double rx = ci * px[k] - si * py[k], ry = si * px[k] + ci * py[k];
                double wx = ox + rx, wy = oy + ry;
                if (wx * wx + wy * wy > limit) continue;
                double lx = cj * wx + sj * wy, ly = cj * wy - sj * wx, most = double.MinValue;
                int side = -1;
                for (int q = 0; q < nx.Length; q++)
                {
                    double gap = nx[q] * lx + ny[q] * ly - nd[q];
                    if (gap >= 0 && nd[q] > 0)
                    {
                        side = -1;
                        break;
                    }
                    if (gap <= most || nd[q] <= 0) continue;
                    most = gap;
                    side = q;
                }
                if (side < 0) continue;
                double gx = cj * nx[side] - sj * ny[side], gy = sj * nx[side] + cj * ny[side];
                double vx = VX[i] - Spin[i] * ry - VX[j] + Spin[j] * wy, vy = VY[i] + Spin[i] * rx - VY[j] - Spin[j] * wx;
                var (ix, iy) = Push(gx, gy, -most, vx, vy, spring, Shared(i, j), dt);
                Hit(i, rx, ry, ix, iy);
                Hit(j, wx, wy, -ix, -iy);
            }
        }

        void Touch(Ball ball, int i, double spring, double dt)
        {
            double wx = ball.X - X[i], wy = ball.Y - Y[i], lx = cos[i] * wx + sin[i] * wy, ly = cos[i] * wy - sin[i] * wx;
            double[] px = localX[i], py = localY[i];
            // Closest point of the outline to the centre of the ball
            double best = double.MaxValue, cx = 0, cy = 0;
            bool inside = true;
            for (int k = 0; k < px.Length; k++)
            {
                int q = (k + 1) % px.Length;
                double ex = px[q] - px[k], ey = py[q] - py[k], length = ex * ex + ey * ey;
                if (length < 1e-18) continue;
                if (sideX[i][k] * lx + sideY[i][k] * ly > sideD[i][k]) inside = false;
                double t = Math.Clamp(((lx - px[k]) * ex + (ly - py[k]) * ey) / length, 0, 1);
                double qx = px[k] + ex * t, qy = py[k] + ey * t, d = (lx - qx) * (lx - qx) + (ly - qy) * (ly - qy);
                if (d >= best) continue;
                best = d;
                cx = qx;
                cy = qy;
            }
            double distance = Math.Sqrt(best);
            if (!inside && distance >= ball.Radius || distance < 1e-9) return;
            double sign = inside ? -1 : 1, nx = (lx - cx) / distance * sign, ny = (ly - cy) / distance * sign;
            double depth = ball.Radius - sign * distance;
            double gx = cos[i] * nx - sin[i] * ny, gy = sin[i] * nx + cos[i] * ny;
            double rx = cos[i] * cx - sin[i] * cy, ry = sin[i] * cx + cos[i] * cy;
            double bx = X[i] + rx - ball.X, by = Y[i] + ry - ball.Y;
            double vx = ball.VX - ball.Spin * by - VX[i] + Spin[i] * ry, vy = ball.VY + ball.Spin * bx - VY[i] - Spin[i] * rx;
            double mass = Held[i] ? ball.Mass : ball.Mass * Mass[i] / (ball.Mass + Mass[i]);
            var (ix, iy) = Push(gx, gy, Math.Min(depth, size * 0.5), vx, vy, spring * 2, mass, dt);
            Hit(ball, bx, by, ix, iy);
            Hit(i, rx, ry, -ix, -iy);
        }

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
        public (double x, double y) Corner(int i, int k) =>
            (X[i] + cos[i] * localX[i][k] - sin[i] * localY[i][k], Y[i] + sin[i] * localX[i][k] + cos[i] * localY[i][k]);
    }
}
