// Miguel Rodríguez Gallego
using System;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using PhysicsSim.Shared;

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

        static unsafe float Sample(float[] field, int nx, int ny, float ox, float oy, float x, float y)
        {
            fixed (float* f = field) return Sample(f, nx, ny, ox, oy, x, y);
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

        /// <summary> The loops that take the time, as Burst jobs over the rows of the grid </summary>
        enum Work { Buoyancy, Curl, Confinement, Relax, AdvectU, AdvectV, AdvectScalars }

        [BurstCompile(CompileSynchronously = true)]
        unsafe struct RowJob : IJobFor
        {
            [NativeDisableUnsafePtrRestriction] public float* U, V, Smoke, Temperature, Divergence, From, To, U2, V2, Smoke2, Temperature2;
            [NativeDisableUnsafePtrRestriction] public byte* Solid;
            public Work Work;
            public int Width, Height, Parity;
            public float Dt, CellSize, Buoyancy, Weight, Strength, Omega, Steps, Keep;

            public void Execute(int j)
            {
                switch (Work)
                {
                    case Work.Buoyancy: Buoy(j); break;
                    case Work.Curl: Curl(j); break;
                    case Work.Confinement: Confine(j); break;
                    case Work.Relax: Relax(j); break;
                    case Work.AdvectU: AdvectU(j); break;
                    case Work.AdvectV: AdvectV(j); break;
                    default: AdvectScalars(j); break;
                }
            }

            // Buoyancy on v faces: hot smoke rises, dense smoke sinks (averaged from the two cells sharing the face)
            void Buoy(int j)
            {
                if (j == 0) return;
                for (int i = 0; i < Width; i++)
                {
                    int below = (j - 1) * Width + i, above = j * Width + i;
                    float t = 0.5f * (Temperature[below] + Temperature[above]);
                    float s = 0.5f * (Smoke[below] + Smoke[above]);
                    V[above] += (Buoyancy * t - Weight * s) * Dt;
                }
            }

            void Curl(int j)
            {
                for (int i = 0; i < Width; i++)
                {
                    float x = i + 0.5f, y = j + 0.5f;
                    float dvdx = (SampleV(x + 1, y) - SampleV(x - 1, y)) / (2 * CellSize);
                    float dudy = (SampleU(x, y + 1) - SampleU(x, y - 1)) / (2 * CellSize);
                    To[j * Width + i] = dvdx - dudy;
                }
            }

            // The curl is in From
            void Confine(int j)
            {
                if (j == 0 || j == Height - 1) return;
                float h = CellSize;
                for (int i = 1; i < Width - 1; i++)
                {
                    int c = j * Width + i;
                    float gx = (math.abs(From[c + 1]) - math.abs(From[c - 1])) / (2 * h);
                    float gy = (math.abs(From[c + Width]) - math.abs(From[c - Width])) / (2 * h);
                    float length = math.sqrt(gx * gx + gy * gy) + 1e-5f;
                    gx /= length; gy /= length;
                    float w = From[c];
                    // f = ε h (N × ω), with ω along z
                    float fx = Strength * h * gy * w, fy = -Strength * h * gx * w;
                    // Spread the cell force to its faces
                    int u = j * (Width + 1) + i;
                    U[u] += 0.5f * fx * Dt;
                    U[u + 1] += 0.5f * fx * Dt;
                    V[c] += 0.5f * fy * Dt;
                    V[c + Width] += 0.5f * fy * Dt;
                }
            }

            /// <summary> One update of q: the average of the fluid neighbours minus the divergence term </summary>
            void Relax(int j)
            {
                // Jacobi takes every cell from the old values; red-black takes one colour, in place
                bool all = Parity < 0;
                int start = all ? 0 : (j + Parity) & 1, step = all ? 1 : 2;
                float h2 = CellSize * CellSize;
                for (int i = start; i < Width; i += step)
                {
                    int c = j * Width + i;
                    if (Solid[c] != 0) { To[c] = 0; continue; }
                    float sum = 0;
                    int n = 0;
                    if (i > 0 && Solid[c - 1] == 0) { sum += From[c - 1]; n++; }
                    if (i < Width - 1 && Solid[c + 1] == 0) { sum += From[c + 1]; n++; }
                    if (j > 0 && Solid[c - Width] == 0) { sum += From[c - Width]; n++; }
                    if (j < Height - 1 && Solid[c + Width] == 0) { sum += From[c + Width]; n++; }
                    if (n == 0) { To[c] = 0; continue; }
                    float target = (sum - Divergence[c] * h2) / n;
                    To[c] = From[c] + Omega * (target - From[c]);
                }
            }

            void AdvectU(int j)
            {
                for (int i = 0; i <= Width; i++)
                {
                    var b = Backtrace(i, j + 0.5f);
                    U2[j * (Width + 1) + i] = SampleU(b.x, b.y);
                }
            }

            void AdvectV(int j)
            {
                for (int i = 0; i < Width; i++)
                {
                    var b = Backtrace(i + 0.5f, j);
                    V2[j * Width + i] = SampleV(b.x, b.y);
                }
            }

            void AdvectScalars(int j)
            {
                for (int i = 0; i < Width; i++)
                {
                    int c = j * Width + i;
                    if (Solid[c] != 0) { Smoke2[c] = 0; Temperature2[c] = 0; continue; }
                    var b = Backtrace(i + 0.5f, j + 0.5f);
                    Smoke2[c] = Sample(Smoke, Width, Height, 0.5f, 0.5f, b.x, b.y) * Keep;
                    Temperature2[c] = Sample(Temperature, Width, Height, 0.5f, 0.5f, b.x, b.y) * Keep;
                }
            }

            float SampleU(float x, float y) => Sample(U, Width + 1, Height, 0f, 0.5f, x, y);
            float SampleV(float x, float y) => Sample(V, Width, Height + 1, 0.5f, 0f, x, y);

            /// <summary> Where the fluid now at (x, y) came from, one step ago (second-order Runge-Kutta trace) </summary>
            float2 Backtrace(float x, float y)
            {
                float ux = SampleU(x, y), vy = SampleV(x, y);
                float mx = x - 0.5f * Steps * ux, my = y - 0.5f * Steps * vy;
                return new float2(x - Steps * SampleU(mx, my), y - Steps * SampleV(mx, my));
            }
        }

        /// <summary> Bilinear sample of a field stored at (i + ox, j + oy) · cell, with a grid of nx × ny samples </summary>
        static unsafe float Sample(float* field, int nx, int ny, float ox, float oy, float x, float y)
        {
            float fx = math.clamp(x - ox, 0f, nx - 1.001f), fy = math.clamp(y - oy, 0f, ny - 1.001f);
            int i = (int)fx, j = (int)fy;
            float tx = fx - i, ty = fy - j;
            int k = j * nx + i;
            float a = field[k] + (field[k + 1] - field[k]) * tx;
            float b = field[k + nx] + (field[k + nx + 1] - field[k + nx]) * tx;
            return a + (b - a) * ty;
        }

        /// <summary> Runs a job over its rows: on all cores where there are any </summary>
        static void Rows(RowJob job, int rows)
        {
            if (Threads.Available) job.ScheduleParallel(rows, 4, default).Complete();
            else job.Run(rows);
        }

        unsafe void ApplyForces(float dt)
        {
            fixed (float* u = U, v = V, smoke = Smoke, temperature = Temperature, curl = pressureOld) // curl is scratch: the projection overwrites it anyway
            {
                var job = new RowJob
                {
                    Work = Work.Buoyancy, U = u, V = v, Smoke = smoke, Temperature = temperature, From = curl, To = curl,
                    Width = Width, Height = Height, Dt = dt, CellSize = CellSize, Buoyancy = Buoyancy, Weight = Weight,
                    Strength = VorticityStrength,
                };
                Rows(job, Height);
                if (VorticityStrength <= 0) return;
                // Semi-Lagrangian advection smooths small swirls away. Vorticity confinement finds where the curl is
                // concentrated and pushes around it, giving the lost detail back (Fedkiw, Stam & Jensen 2001)
                job.Work = Work.Curl;
                Rows(job, Height);
                // One row writes the faces it shares with the next, so this pass stays on one thread
                job.Work = Work.Confinement;
                job.Run(Height);
            }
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

            Solve();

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

        /// <summary> The iterations of the chosen solver on the pressure, warm started from last step's </summary>
        unsafe void Solve()
        {
            fixed (float* pressure = Pressure, old = pressureOld, divergence = Divergence)
            fixed (bool* solid = Solid)
            {
                var job = new RowJob
                {
                    Work = Work.Relax, Divergence = divergence, From = pressure, To = pressure, Solid = (byte*)solid,
                    Width = Width, Height = Height, CellSize = CellSize, Omega = Solver == PressureSolver.SOR ? Overrelaxation : 1f,
                };
                if (Solver == PressureSolver.Jacobi)
                {
                    job.From = old;
                    job.Parity = -1;
                    for (int it = 0; it < PressureIterations; it++)
                    {
                        Array.Copy(Pressure, pressureOld, Pressure.Length);
                        Rows(job, Height);
                    }
                    return;
                }
                // Red-black ordering: a cell's four neighbours all have the other colour, so each half sweep
                // updates in place with no races and can run in parallel, deterministically
                for (int it = 0; it < PressureIterations; it++)
                for (int colour = 0; colour < 2; colour++)
                {
                    job.Parity = colour;
                    Rows(job, Height);
                }
            }
        }

        unsafe void Advect(float dt)
        {
            fixed (float* u = U, v = V, smoke = Smoke, temperature = Temperature, nu = u2, nv = v2, ns = smoke2, nt = temperature2)
            fixed (bool* solid = Solid)
            {
                var job = new RowJob
                {
                    Work = Work.AdvectU, U = u, V = v, Smoke = smoke, Temperature = temperature, U2 = nu, V2 = nv,
                    Smoke2 = ns, Temperature2 = nt, Solid = (byte*)solid, Width = Width, Height = Height,
                    Steps = dt / CellSize, // velocity in cells per second times dt
                    Keep = MathF.Max(0f, 1f - Dissipation * dt),
                };
                Rows(job, Height);
                job.Work = Work.AdvectV;
                Rows(job, Height + 1);
                job.Work = Work.AdvectScalars;
                Rows(job, Height);
            }
            (U, u2) = (u2, U);
            (V, v2) = (v2, V);
            (Smoke, smoke2) = (smoke2, Smoke);
            (Temperature, temperature2) = (temperature2, Temperature);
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
