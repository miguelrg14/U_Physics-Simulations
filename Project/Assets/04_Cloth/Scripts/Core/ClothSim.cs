// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.Cloth
{
    public enum ClothMethod
    {
        /// <summary> Verlet integration plus Jakobsen's relaxation: every link snapped back to its length (k = 1) </summary>
        Verlet,
        /// <summary> Position Based Dynamics (Müller et al. 2007): each correction scaled by a stiffness k in [0, 1] </summary>
        PBD,
        /// <summary> Extended PBD (Macklin et al. 2016): a compliance α (inverse stiffness, m/N) and a Lagrange multiplier per link </summary>
        XPBD,
    }

    /// <summary>
    ///     Particles joined by distance constraints, solved on positions. Three solvers share the same data so they
    ///     can be compared on the same cloth: Verlet with relaxation, PBD and XPBD. Plain C#, structure of arrays.
    /// </summary>
    public sealed class ClothSim
    {
        public ClothMethod Method = ClothMethod.XPBD;
        public int Iterations = 10;
        /// <summary> Steps per frame step; with XPBD many substeps of one iteration beat many iterations (Macklin 2019) </summary>
        public int Substeps = 1;
        /// <summary> PBD stiffness, the fraction of each error fixed per iteration </summary>
        public float Stiffness = 1f;
        /// <summary> XPBD compliance in m/N: 0 is rigid, 1e-3 is a spring of 1000 N/m per link </summary>
        public float Compliance;
        public float GravityX, GravityY = -9.81f;
        public float WindX, WindY;
        /// <summary> Fraction of velocity lost per second </summary>
        public float Damping = 0.1f;
        public bool Tearing;
        /// <summary> A link breaks when stretched beyond this ratio of its rest length </summary>
        public float TearRatio = 1.5f;

        public int Count { get; private set; }
        public int LinkCount { get; private set; }
        public float Time { get; private set; }

        float[] x = new float[64], y = new float[64], px = new float[64], py = new float[64];
        float[] vx = new float[64], vy = new float[64], invMass = new float[64], mass = new float[64];
        int[] linkA = new int[64], linkB = new int[64];
        float[] rest = new float[64], lambda = new float[64];
        bool[] broken = new bool[64];

        // One circular obstacle
        public bool ObstacleEnabled;
        public float ObstacleX, ObstacleY, ObstacleRadius = 1f;

        // Mouse grab: the particle follows the target and counts as pinned while held
        public int Grabbed = -1;
        public float GrabX, GrabY;

        public float X(int i) => x[i];
        public float Y(int i) => y[i];
        public float VelocityX(int i) => vx[i];
        public float VelocityY(int i) => vy[i];
        public bool IsPinned(int i) => invMass[i] == 0;
        public float Mass(int i) => mass[i];
        public int LinkA(int l) => linkA[l];
        public int LinkB(int l) => linkB[l];
        public float RestLength(int l) => rest[l];
        public bool IsBroken(int l) => broken[l];

        public float LinkLength(int l)
        {
            float dx = x[linkB[l]] - x[linkA[l]], dy = y[linkB[l]] - y[linkA[l]];
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        /// <param name="m">Mass in kg; 0 pins the particle in place</param>
        public int AddParticle(float px0, float py0, float m)
        {
            if (Count == x.Length)
            {
                int n = Count * 2;
                Array.Resize(ref x, n); Array.Resize(ref y, n); Array.Resize(ref px, n); Array.Resize(ref py, n);
                Array.Resize(ref vx, n); Array.Resize(ref vy, n); Array.Resize(ref invMass, n); Array.Resize(ref mass, n);
            }
            int i = Count++;
            x[i] = px[i] = px0;
            y[i] = py[i] = py0;
            vx[i] = vy[i] = 0;
            mass[i] = m;
            invMass[i] = m > 0 ? 1f / m : 0f;
            return i;
        }

        /// <summary> Distance constraint whose rest length is the current distance </summary>
        public int AddLink(int a, int b)
        {
            if (LinkCount == linkA.Length)
            {
                int n = LinkCount * 2;
                Array.Resize(ref linkA, n); Array.Resize(ref linkB, n);
                Array.Resize(ref rest, n); Array.Resize(ref lambda, n); Array.Resize(ref broken, n);
            }
            int l = LinkCount++;
            linkA[l] = a;
            linkB[l] = b;
            float dx = x[b] - x[a], dy = y[b] - y[a];
            rest[l] = MathF.Sqrt(dx * dx + dy * dy);
            broken[l] = false;
            return l;
        }

        public void Clear()
        {
            Count = 0;
            LinkCount = 0;
            Time = 0;
            Grabbed = -1;
        }

        public void Pin(int i, bool pinned) => invMass[i] = pinned || mass[i] <= 0 ? 0f : 1f / mass[i];

        public void Break(int l) => broken[l] = true;

        // ------------------------------------------------------------------ stepping

        public void Step(float dt)
        {
            int substeps = Math.Max(1, Substeps);
            float h = dt / substeps;
            for (int s = 0; s < substeps; s++) Substep(h);
            Time += dt;
        }

        void Substep(float h)
        {
            float keep = MathF.Max(0f, 1f - Damping * h);
            for (int i = 0; i < Count; i++)
            {
                if (invMass[i] == 0 || i == Grabbed)
                {
                    px[i] = x[i];
                    py[i] = y[i];
                    continue;
                }
                // Wind gusts: a slow wave across the cloth, so it ripples instead of leaning as one sheet
                float gust = 0.6f + 0.4f * MathF.Sin(Time * 1.7f + y[i] * 0.9f + x[i] * 0.4f);
                float ax = GravityX + WindX * gust, ay = GravityY + WindY * gust;

                if (Method == ClothMethod.Verlet)
                {
                    // The velocity is implicit: the last displacement
                    float nx = x[i] + (x[i] - px[i]) * keep + ax * h * h;
                    float ny = y[i] + (y[i] - py[i]) * keep + ay * h * h;
                    px[i] = x[i]; py[i] = y[i];
                    x[i] = nx; y[i] = ny;
                }
                else
                {
                    // Damp the old velocity only: damping the new acceleration too would weaken gravity
                    vx[i] = vx[i] * keep + ax * h;
                    vy[i] = vy[i] * keep + ay * h;
                    px[i] = x[i]; py[i] = y[i];
                    x[i] += vx[i] * h;
                    y[i] += vy[i] * h;
                }
            }

            if (Grabbed >= 0 && Grabbed < Count)
            {
                x[Grabbed] = GrabX;
                y[Grabbed] = GrabY;
            }

            if (Method == ClothMethod.XPBD) Array.Clear(lambda, 0, LinkCount);
            float alphaTilde = Compliance / (h * h);
            for (int it = 0; it < Iterations; it++)
            {
                SolveLinks(alphaTilde);
                SolveObstacle();
            }

            {
                // Velocity from the corrected positions: the constraint forces end up in the velocity too.
                // (Verlet keeps its velocity implicit in the previous position; this copy is only for display)
                float inv = 1f / h;
                for (int i = 0; i < Count; i++)
                {
                    vx[i] = (x[i] - px[i]) * inv;
                    vy[i] = (y[i] - py[i]) * inv;
                }
            }

            if (Tearing) Tear();
        }

        void SolveLinks(float alphaTilde)
        {
            for (int l = 0; l < LinkCount; l++)
            {
                if (broken[l]) continue;
                int a = linkA[l], b = linkB[l];
                float wa = a == Grabbed ? 0f : invMass[a], wb = b == Grabbed ? 0f : invMass[b];
                float w = wa + wb;
                if (w == 0) continue;
                float dx = x[b] - x[a], dy = y[b] - y[a];
                float length = MathF.Sqrt(dx * dx + dy * dy);
                if (length < 1e-9f) continue;
                float c = length - rest[l];
                float nx = dx / length, ny = dy / length;

                float dl;
                switch (Method)
                {
                    case ClothMethod.Verlet: dl = -c / w; break;
                    case ClothMethod.PBD: dl = -Stiffness * c / w; break;
                    default:
                        // XPBD: the compliance term makes the link a spring of stiffness 1/α whatever the iteration count
                        dl = (-c - alphaTilde * lambda[l]) / (w + alphaTilde);
                        lambda[l] += dl;
                        break;
                }
                x[a] -= wa * dl * nx; y[a] -= wa * dl * ny;
                x[b] += wb * dl * nx; y[b] += wb * dl * ny;
            }
        }

        void SolveObstacle()
        {
            if (!ObstacleEnabled) return;
            float r = ObstacleRadius + 0.02f;
            for (int i = 0; i < Count; i++)
            {
                if (invMass[i] == 0 || i == Grabbed) continue;
                float dx = x[i] - ObstacleX, dy = y[i] - ObstacleY;
                float d2 = dx * dx + dy * dy;
                if (d2 >= r * r || d2 < 1e-12f) continue;
                float d = MathF.Sqrt(d2);
                x[i] = ObstacleX + dx / d * r;
                y[i] = ObstacleY + dy / d * r;
            }
        }

        void Tear()
        {
            for (int l = 0; l < LinkCount; l++)
                if (!broken[l] && LinkLength(l) > TearRatio * rest[l]) broken[l] = true;
        }

        // ------------------------------------------------------------------ queries

        /// <summary> Total length of the intact links over their rest length, minus one: 0.05 is 5 % stretched </summary>
        public float Stretch()
        {
            float length = 0, restTotal = 0;
            for (int l = 0; l < LinkCount; l++)
            {
                if (broken[l]) continue;
                length += LinkLength(l);
                restTotal += rest[l];
            }
            return restTotal > 0 ? length / restTotal - 1f : 0f;
        }

        public int BrokenCount()
        {
            int n = 0;
            for (int l = 0; l < LinkCount; l++) if (broken[l]) n++;
            return n;
        }

        public int Nearest(float qx, float qy, float maxDistance)
        {
            int best = -1;
            float bestD2 = maxDistance * maxDistance;
            for (int i = 0; i < Count; i++)
            {
                float dx = x[i] - qx, dy = y[i] - qy, d2 = dx * dx + dy * dy;
                if (d2 < bestD2) { bestD2 = d2; best = i; }
            }
            return best;
        }

        /// <summary> Breaks every link that crosses the segment (ax, ay)-(bx, by). Returns how many were cut </summary>
        public int Cut(float ax, float ay, float bx, float by)
        {
            int cut = 0;
            for (int l = 0; l < LinkCount; l++)
            {
                if (broken[l]) continue;
                if (!SegmentsCross(ax, ay, bx, by, x[linkA[l]], y[linkA[l]], x[linkB[l]], y[linkB[l]])) continue;
                broken[l] = true;
                cut++;
            }
            return cut;
        }

        static bool SegmentsCross(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy)
        {
            static float Side(float ox, float oy, float px, float py, float qx, float qy) => (px - ox) * (qy - oy) - (py - oy) * (qx - ox);
            float d1 = Side(ax, ay, bx, by, cx, cy), d2 = Side(ax, ay, bx, by, dx, dy);
            float d3 = Side(cx, cy, dx, dy, ax, ay), d4 = Side(cx, cy, dx, dy, bx, by);
            return d1 * d2 < 0 && d3 * d4 < 0;
        }

        public float KineticEnergy()
        {
            float e = 0;
            for (int i = 0; i < Count; i++) e += 0.5f * mass[i] * (vx[i] * vx[i] + vy[i] * vy[i]);
            return e;
        }
    }
}
