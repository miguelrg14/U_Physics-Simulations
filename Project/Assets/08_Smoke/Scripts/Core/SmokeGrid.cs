// Miguel Rodríguez Gallego
using System;
using System.Threading.Tasks;

namespace PhysicsSim.Smoke
{
    public enum PressureSolver
    {
        /// <summary> Every cell from last iteration's neighbours: simple and parallel, slow to converge </summary>
        Jacobi,
        /// <summary> Uses neighbours already updated this iteration (red-black order, so it runs in parallel): about twice as fast to converge </summary>
        GaussSeidel,
        /// <summary>
        ///     Gauss-Seidel that overshoots by ω: far faster on smooth, large-scale errors, but with few iterations
        ///     it amplifies cell-to-cell noise
        /// </summary>
        SOR,
    }

    /// <summary>
    ///     Incompressible 2D fluid on a staggered (MAC) grid, after Stam's "Stable Fluids": semi-Lagrangian advection,
    ///     buoyancy and vorticity confinement, then a pressure projection that removes the divergence.
    ///     Horizontal velocity u lives on vertical faces, vertical velocity v on horizontal faces, scalars at centres.
    /// </summary>
    public sealed class SmokeGrid
    {
        public readonly int Width, Height;
        public readonly float CellSize;

        // u: (Width + 1) × Height, v: Width × (Height + 1), scalars: Width × Height
        public float[] U, V, Smoke, Temperature, Pressure, Divergence;
        float[] u2, v2, smoke2, temperature2, pressureOld;
        /// <summary> Solid cells (walls, obstacles); their faces carry the solid's velocity, here 0 </summary>
        public bool[] Solid;

        public PressureSolver Solver = PressureSolver.GaussSeidel;
        public int PressureIterations = 40;
        public float Overrelaxation = 1.9f;
        public float Buoyancy = 4f;
        public float Weight = 0.5f;
        public float VorticityStrength = 6f;
        /// <summary> Fraction of smoke and heat lost per second </summary>
        public float Dissipation = 0.15f;
        /// <summary> Inflow speed from the left edge (wind tunnel); 0 for a closed box </summary>
        public float Inflow;

        /// <summary> Mean absolute divergence measured after the last projection (lower is better) </summary>
        public float ResidualDivergence { get; private set; }
        public float DivergenceBeforeProjection { get; private set; }
        /// <summary> Wall time of the last projection, for the panel </summary>
        public double ProjectionMilliseconds { get; private set; }

        public SmokeGrid(int width, int height, float cellSize)
        {
            Width = width;
            Height = height;
            CellSize = cellSize;
            U = new float[(width + 1) * height];
            V = new float[width * (height + 1)];
            u2 = new float[U.Length];
            v2 = new float[V.Length];
            Smoke = new float[width * height];
            Temperature = new float[width * height];
            smoke2 = new float[Smoke.Length];
            temperature2 = new float[Smoke.Length];
            Pressure = new float[Smoke.Length];
            pressureOld = new float[Smoke.Length];
            Divergence = new float[Smoke.Length];
            Solid = new bool[Smoke.Length];
        }

        public int Index(int i, int j) => j * Width + i;
        public int IndexU(int i, int j) => j * (Width + 1) + i;
        public int IndexV(int i, int j) => j * Width + i;

        public bool IsSolid(int i, int j) => i < 0 || j < 0 || i >= Width || j >= Height || Solid[Index(i, j)];

        public void Clear()
        {
            Array.Clear(U, 0, U.Length);
            Array.Clear(V, 0, V.Length);
            Array.Clear(Smoke, 0, Smoke.Length);
            Array.Clear(Temperature, 0, Temperature.Length);
            Array.Clear(Pressure, 0, Pressure.Length);
            Array.Clear(Solid, 0, Solid.Length);
        }

        // ------------------------------------------------------------------ sampling

        /// <summary> Bilinear sample of a field stored at (i + ox, j + oy) · cell, with a grid of nx × ny samples </summary>
        static float Sample(float[] field, int nx, int ny, float ox, float oy, float x, float y)
        {
            float fx = Math.Clamp(x - ox, 0f, nx - 1.001f), fy = Math.Clamp(y - oy, 0f, ny - 1.001f);
            int i = (int)fx, j = (int)fy;
            float tx = fx - i, ty = fy - j;
            int k = j * nx + i;
            float a = field[k] + (field[k + 1] - field[k]) * tx;
            float b = field[k + nx] + (field[k + nx + 1] - field[k + nx]) * tx;
            return a + (b - a) * ty;
        }

        /// <summary> Positions in cell units: cell (i, j) spans [i, i + 1] × [j, j + 1] </summary>
        public float SampleU(float x, float y) => Sample(U, Width + 1, Height, 0f, 0.5f, x, y);
        public float SampleV(float x, float y) => Sample(V, Width, Height + 1, 0.5f, 0f, x, y);
        public float SampleScalar(float[] field, float x, float y) => Sample(field, Width, Height, 0.5f, 0.5f, x, y);

        // ------------------------------------------------------------------ step

        public void Step(float dt)
        {
            ApplyForces(dt);
            Project(dt);
            Advect(dt);
            ApplyBoundaries();
        }

        void ApplyForces(float dt)
        {
            // Buoyancy on v faces: hot smoke rises, dense smoke sinks (averaged from the two cells sharing the face)
            Parallel.For(1, Height, j =>
            {
                for (int i = 0; i < Width; i++)
                {
                    int below = Index(i, j - 1), above = Index(i, j);
                    float t = 0.5f * (Temperature[below] + Temperature[above]);
                    float s = 0.5f * (Smoke[below] + Smoke[above]);
                    V[IndexV(i, j)] += (Buoyancy * t - Weight * s) * dt;
                }
            });
            if (VorticityStrength > 0) VorticityConfinement(dt);
        }

        /// <summary>
        ///     Semi-Lagrangian advection smooths small swirls away. Vorticity confinement finds where the curl is
        ///     concentrated and pushes around it, giving the lost detail back (Fedkiw, Stam &amp; Jensen 2001)
        /// </summary>
        void VorticityConfinement(float dt)
        {
            var curl = pressureOld; // scratch: the projection overwrites it anyway
            float h = CellSize;
            Parallel.For(0, Height, j =>
            {
                for (int i = 0; i < Width; i++)
                {
                    float x = i + 0.5f, y = j + 0.5f;
                    float dvdx = (SampleV(x + 1, y) - SampleV(x - 1, y)) / (2 * h);
                    float dudy = (SampleU(x, y + 1) - SampleU(x, y - 1)) / (2 * h);
                    curl[Index(i, j)] = dvdx - dudy;
                }
            });
            Parallel.For(1, Height - 1, j =>
            {
                for (int i = 1; i < Width - 1; i++)
                {
                    float gx = (MathF.Abs(curl[Index(i + 1, j)]) - MathF.Abs(curl[Index(i - 1, j)])) / (2 * h);
                    float gy = (MathF.Abs(curl[Index(i, j + 1)]) - MathF.Abs(curl[Index(i, j - 1)])) / (2 * h);
                    float length = MathF.Sqrt(gx * gx + gy * gy) + 1e-5f;
                    gx /= length; gy /= length;
                    float w = curl[Index(i, j)];
                    // f = ε h (N × ω), with ω along z
                    float fx = VorticityStrength * h * gy * w, fy = -VorticityStrength * h * gx * w;
                    // Spread the cell force to its faces
                    U[IndexU(i, j)] += 0.5f * fx * dt;
                    U[IndexU(i + 1, j)] += 0.5f * fx * dt;
                    V[IndexV(i, j)] += 0.5f * fy * dt;
                    V[IndexV(i, j + 1)] += 0.5f * fy * dt;
                }
            });
        }

        /// <summary> Velocity divergence per cell, in 1/s </summary>
        public void ComputeDivergence()
        {
            float inv = 1f / CellSize;
            for (int j = 0; j < Height; j++)
            for (int i = 0; i < Width; i++)
            {
                int c = Index(i, j);
                Divergence[c] = Solid[c] ? 0f
                    : (U[IndexU(i + 1, j)] - U[IndexU(i, j)] + V[IndexV(i, j + 1)] - V[IndexV(i, j)]) * inv;
            }
        }

        float MeanAbsDivergence()
        {
            ComputeDivergence();
            float sum = 0;
            int n = 0;
            for (int c = 0; c < Divergence.Length; c++)
            {
                if (Solid[c]) continue;
                sum += MathF.Abs(Divergence[c]);
                n++;
            }
            return n > 0 ? sum / n : 0f;
        }

        /// <summary>
        ///     Make the velocity divergence-free: solve ∇²q = ∇·u for q = p·dt/ρ, then u −= ∇q.
        ///     Faces next to solids are fixed (zero flow through walls), which the solve respects by only counting
        ///     fluid neighbours.
        /// </summary>
        public void Project(float dt)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            ApplyBoundaries();
            DivergenceBeforeProjection = MeanAbsDivergence();
            float h = CellSize, h2 = h * h;

            // Warm start from last step's pressure: it changes little from frame to frame
            switch (Solver)
            {
                case PressureSolver.Jacobi:
                    for (int it = 0; it < PressureIterations; it++)
                    {
                        Array.Copy(Pressure, pressureOld, Pressure.Length);
                        Parallel.For(0, Height, j =>
                        {
                            for (int i = 0; i < Width; i++) Relax(i, j, pressureOld, Pressure, h2, 1f);
                        });
                    }
                    break;
                default:
                    float omega = Solver == PressureSolver.SOR ? Overrelaxation : 1f;
                    // Red-black ordering: a cell's four neighbours all have the other colour, so each half sweep
                    // updates in place with no races and can run in parallel, deterministically
                    for (int it = 0; it < PressureIterations; it++)
                    for (int colour = 0; colour < 2; colour++)
                    {
                        int parity = colour;
                        Parallel.For(0, Height, j =>
                        {
                            for (int i = (j + parity) & 1; i < Width; i += 2) Relax(i, j, Pressure, Pressure, h2, omega);
                        });
                    }
                    break;
            }

            // Subtract the gradient on faces between two fluid cells
            float inv = 1f / h;
            for (int j = 0; j < Height; j++)
            for (int i = 1; i < Width; i++)
                if (!Solid[Index(i - 1, j)] && !Solid[Index(i, j)])
                    U[IndexU(i, j)] -= (Pressure[Index(i, j)] - Pressure[Index(i - 1, j)]) * inv;
            for (int j = 1; j < Height; j++)
            for (int i = 0; i < Width; i++)
                if (!Solid[Index(i, j - 1)] && !Solid[Index(i, j)])
                    V[IndexV(i, j)] -= (Pressure[Index(i, j)] - Pressure[Index(i, j - 1)]) * inv;

            ProjectionMilliseconds = watch.Elapsed.TotalMilliseconds;
            ResidualDivergence = MeanAbsDivergence();
        }

        /// <summary> One update of q at a cell: the average of its fluid neighbours minus the divergence term </summary>
        void Relax(int i, int j, float[] from, float[] to, float h2, float omega)
        {
            int c = Index(i, j);
            if (Solid[c]) { to[c] = 0; return; }
            float sum = 0;
            int n = 0;
            if (!IsSolid(i - 1, j)) { sum += from[c - 1]; n++; }
            if (!IsSolid(i + 1, j)) { sum += from[c + 1]; n++; }
            if (!IsSolid(i, j - 1)) { sum += from[c - Width]; n++; }
            if (!IsSolid(i, j + 1)) { sum += from[c + Width]; n++; }
            if (n == 0) { to[c] = 0; return; }
            float target = (sum - Divergence[c] * h2) / n;
            to[c] = from[c] + omega * (target - from[c]);
        }

        void Advect(float dt)
        {
            float steps = dt / CellSize; // velocity in cells per second times dt
            Parallel.For(0, Height, j =>
            {
                for (int i = 0; i <= Width; i++)
                {
                    float x = i, y = j + 0.5f;
                    var (bx, by) = Backtrace(x, y, steps);
                    u2[IndexU(i, j)] = SampleU(bx, by);
                }
            });
            Parallel.For(0, Height + 1, j =>
            {
                for (int i = 0; i < Width; i++)
                {
                    float x = i + 0.5f, y = j;
                    var (bx, by) = Backtrace(x, y, steps);
                    v2[IndexV(i, j)] = SampleV(bx, by);
                }
            });
            float keep = MathF.Max(0f, 1f - Dissipation * dt);
            Parallel.For(0, Height, j =>
            {
                for (int i = 0; i < Width; i++)
                {
                    int c = Index(i, j);
                    if (Solid[c]) { smoke2[c] = 0; temperature2[c] = 0; continue; }
                    var (bx, by) = Backtrace(i + 0.5f, j + 0.5f, steps);
                    smoke2[c] = SampleScalar(Smoke, bx, by) * keep;
                    temperature2[c] = SampleScalar(Temperature, bx, by) * keep;
                }
            });
            (U, u2) = (u2, U);
            (V, v2) = (v2, V);
            (Smoke, smoke2) = (smoke2, Smoke);
            (Temperature, temperature2) = (temperature2, Temperature);
        }

        /// <summary> Where the fluid now at (x, y) came from, one step ago (second-order Runge-Kutta trace) </summary>
        (float x, float y) Backtrace(float x, float y, float steps)
        {
            float ux = SampleU(x, y), vy = SampleV(x, y);
            float mx = x - 0.5f * steps * ux, my = y - 0.5f * steps * vy;
            return (x - steps * SampleU(mx, my), y - steps * SampleV(mx, my));
        }

        public void ApplyBoundaries()
        {
            // Closed box (or inflow on the left, open on the right) and zero flow through solid cells
            for (int j = 0; j < Height; j++)
            {
                U[IndexU(0, j)] = Inflow;
                U[IndexU(Width, j)] = Inflow > 0 ? U[IndexU(Width - 1, j)] : 0f;
            }
            for (int i = 0; i < Width; i++)
            {
                V[IndexV(i, 0)] = 0;
                V[IndexV(i, Height)] = 0;
            }
            for (int j = 0; j < Height; j++)
            for (int i = 0; i < Width; i++)
            {
                if (!Solid[Index(i, j)]) continue;
                U[IndexU(i, j)] = 0; U[IndexU(i + 1, j)] = 0;
                V[IndexV(i, j)] = 0; V[IndexV(i, j + 1)] = 0;
            }
        }

        // ------------------------------------------------------------------ sources

        /// <summary> Adds smoke, heat and velocity in a disc (positions in cell units) </summary>
        public void Splat(float x, float y, float radius, float smoke, float heat, float velocityX, float velocityY)
        {
            int i0 = Math.Max(0, (int)(x - radius)), i1 = Math.Min(Width - 1, (int)(x + radius));
            int j0 = Math.Max(0, (int)(y - radius)), j1 = Math.Min(Height - 1, (int)(y + radius));
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                float dx = i + 0.5f - x, dy = j + 0.5f - y;
                float w = 1f - MathF.Sqrt(dx * dx + dy * dy) / radius;
                if (w <= 0 || Solid[Index(i, j)]) continue;
                int c = Index(i, j);
                Smoke[c] = MathF.Min(1f, Smoke[c] + smoke * w);
                Temperature[c] += heat * w;
                U[IndexU(i, j)] += velocityX * w;
                U[IndexU(i + 1, j)] += velocityX * w;
                V[IndexV(i, j)] += velocityY * w;
                V[IndexV(i, j + 1)] += velocityY * w;
            }
        }

        public void SetSolidDisc(float x, float y, float radius)
        {
            for (int j = 0; j < Height; j++)
            for (int i = 0; i < Width; i++)
            {
                float dx = i + 0.5f - x, dy = j + 0.5f - y;
                Solid[Index(i, j)] = dx * dx + dy * dy <= radius * radius;
            }
        }

        public float TotalSmoke()
        {
            float s = 0;
            foreach (float v in Smoke) s += v;
            return s;
        }

        /// <summary> Height of the smoke's centre of mass, in cells </summary>
        public float SmokeCenterY()
        {
            float s = 0, sy = 0;
            for (int j = 0; j < Height; j++)
            for (int i = 0; i < Width; i++)
            {
                float d = Smoke[Index(i, j)];
                s += d;
                sy += d * (j + 0.5f);
            }
            return s > 0 ? sy / s : 0f;
        }
    }
}
