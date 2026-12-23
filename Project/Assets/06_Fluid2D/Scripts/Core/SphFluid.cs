// Miguel Rodríguez Gallego
using System;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using PhysicsSim.Shared;

namespace PhysicsSim.Fluid2D
{
    /// <summary>
    ///     2D smoothed particle hydrodynamics. Each particle carries a density measured from its neighbours; the
    ///     difference to the rest density gives a pressure that pushes particles apart, and a second, "near" density
    ///     with a sharper kernel (Clavet et al. 2005) stops them from clumping. Viscosity blends nearby velocities.
    ///     Forces are written in the symmetric form, so every pair pushes equally both ways and momentum is conserved.
    ///     Density and force passes are Burst jobs, on all cores where there are any: each particle only writes its own
    ///     entries, so the result does not depend on how many threads ran.
    /// </summary>
    public sealed class SphFluid
    {
        public float SmoothingRadius = 0.35f;
        public float RestDensity = 20f;
        public float Stiffness = 300f;
        public float NearStiffness = 20f;
        public float Viscosity = 0.1f;
        public float GravityY = -10f;
        /// <summary> Fraction of the normal speed kept when bouncing off a wall </summary>
        public float WallBounce = 0.3f;
        public int Substeps = 3;
        public bool Parallel = true;

        public float MinX = -8f, MinY = 0f, MaxX = 8f, MaxY = 9f;

        // Optional circular obstacle
        public bool ObstacleEnabled;
        public float ObstacleX, ObstacleY, ObstacleRadius = 1f;

        // Mouse force: attract (positive) or repel (negative) within a radius
        public float InteractionStrength;
        public float InteractionX, InteractionY, InteractionRadius = 2f;

        public int Count { get; private set; }
        public float Time { get; private set; }

        float[] x = new float[0], y = new float[0], vx = new float[0], vy = new float[0];
        float[] ax = new float[0], ay = new float[0];
        float[] density = new float[0], nearDensity = new float[0], pressure = new float[0], nearPressure = new float[0];
        readonly SpatialGrid grid = new SpatialGrid();

        public float X(int i) => x[i];
        public float Y(int i) => y[i];
        public float VelocityX(int i) => vx[i];
        public float VelocityY(int i) => vy[i];
        public float Density(int i) => density[i];
        public SpatialGrid Grid => grid;

        public void Clear()
        {
            Count = 0;
            Time = 0;
        }

        public int Add(float px, float py, float velocityX = 0, float velocityY = 0)
        {
            if (Count == x.Length) Resize(Math.Max(256, Count * 2));
            int i = Count++;
            x[i] = px; y[i] = py; vx[i] = velocityX; vy[i] = velocityY;
            return i;
        }

        void Resize(int n)
        {
            Array.Resize(ref x, n); Array.Resize(ref y, n); Array.Resize(ref vx, n); Array.Resize(ref vy, n);
            Array.Resize(ref ax, n); Array.Resize(ref ay, n);
            Array.Resize(ref density, n); Array.Resize(ref nearDensity, n);
            Array.Resize(ref pressure, n); Array.Resize(ref nearPressure, n);
        }

        /// <summary> Fills a rectangle with particles on a square lattice </summary>
        public void AddBlock(float left, float bottom, float width, float height, float spacing)
        {
            for (float py = bottom + spacing * 0.5f; py < bottom + height; py += spacing)
            for (float px = left + spacing * 0.5f; px < left + width; px += spacing)
                Add(px, py);
        }

        /// <summary>
        ///     Rest density that makes a square lattice of this spacing exactly at rest: the density an interior
        ///     particle of such a lattice measures. Matching it to the starting layout avoids an initial explosion
        /// </summary>
        public static float LatticeDensity(float spacing, float h)
        {
            float sum = 0;
            int reach = (int)MathF.Ceiling(h / spacing);
            for (int j = -reach; j <= reach; j++)
            for (int i = -reach; i <= reach; i++)
                sum += Kernels.Spiky2(MathF.Sqrt(i * i + j * j) * spacing, h);
            return sum;
        }

        // ------------------------------------------------------------------ stepping

        public void Step(float dt)
        {
            int substeps = Math.Max(1, Substeps);
            float h = dt / substeps;
            for (int s = 0; s < substeps; s++) Substep(h);
            Time += dt;
        }

        void Substep(float dt)
        {
            if (Count == 0) return;
            grid.Configure(MinX, MinY, MaxX, MaxY, SmoothingRadius);
            grid.Build(x, y, Count);
            SolveForces(Parallel);

            for (int i = 0; i < Count; i++)
            {
                vx[i] += ax[i] * dt;
                vy[i] += (ay[i] + GravityY) * dt;
                x[i] += vx[i] * dt;
                y[i] += vy[i] * dt;
                Collide(i);
            }
        }

        /// <summary> Density and then acceleration of every particle, from the grid already built </summary>
        unsafe void SolveForces(bool parallel)
        {
            float h = SmoothingRadius, h4 = h * h * h * h, h5 = MathF.Pow(h, 5);
            fixed (float* px = x, py = y, pvx = vx, pvy = vy, pax = ax, pay = ay, pd = density, pnd = nearDensity, pp = pressure, pnp = nearPressure)
            fixed (int* sorted = grid.Sorted, cellStart = grid.CellStart)
            {
                var job = new ForceJob
                {
                    X = px, Y = py, Vx = pvx, Vy = pvy, Ax = pax, Ay = pay,
                    Density = pd, NearDensity = pnd, Pressure = pp, NearPressure = pnp,
                    Sorted = sorted, CellStart = cellStart, Columns = grid.Columns, Rows = grid.Rows,
                    OriginX = MinX, OriginY = MinY, CellSize = grid.CellSize, H = h,
                    Spiky2 = 6f / (MathF.PI * h4), Spiky2Slope = -12f / (MathF.PI * h4),
                    Spiky3 = 10f / (MathF.PI * h5), Spiky3Slope = -30f / (MathF.PI * h5),
                    Poly6 = 4f / (MathF.PI * MathF.Pow(h, 8)),
                    RestDensity = RestDensity, Stiffness = Stiffness, NearStiffness = NearStiffness, Viscosity = Viscosity,
                    GravityY = GravityY, InteractionStrength = InteractionStrength,
                    InteractionX = InteractionX, InteractionY = InteractionY, InteractionRadius = InteractionRadius,
                };
                // The second pass reads the densities of the neighbours, so the first has to be complete
                for (int pass = 0; pass < 2; pass++)
                {
                    job.Forces = pass == 1;
                    if (parallel && Threads.Available) job.ScheduleParallel(Count, 64, default).Complete();
                    else job.Run(Count);
                }
            }
        }

        [BurstCompile(CompileSynchronously = true)]
        unsafe struct ForceJob : IJobFor
        {
            [NativeDisableUnsafePtrRestriction] public float* X, Y, Vx, Vy, Ax, Ay, Density, NearDensity, Pressure, NearPressure;
            [NativeDisableUnsafePtrRestriction] public int* Sorted, CellStart;
            public int Columns, Rows;
            public float OriginX, OriginY, CellSize, H, Spiky2, Spiky2Slope, Spiky3, Spiky3Slope, Poly6;
            public float RestDensity, Stiffness, NearStiffness, Viscosity, GravityY;
            public float InteractionStrength, InteractionX, InteractionY, InteractionRadius;
            public bool Forces;

            public void Execute(int i)
            {
                if (Forces) Accelerate(i);
                else Measure(i);
            }

            void Measure(int i)
            {
                float h = H, h2 = h * h;
                float d = 0, nd = 0;
                float xi = X[i], yi = Y[i];
                int cx = math.clamp((int)((xi - OriginX) / CellSize), 0, Columns - 1);
                int cy = math.clamp((int)((yi - OriginY) / CellSize), 0, Rows - 1);
                int x0 = math.max(0, cx - 1), x1 = math.min(Columns - 1, cx + 1);
                for (int gy = math.max(0, cy - 1); gy <= math.min(Rows - 1, cy + 1); gy++)
                {
                    // The three cells of a row are one run of the sorted indices
                    int row = gy * Columns, end = CellStart[row + x1 + 1];
                    for (int s = CellStart[row + x0]; s < end; s++)
                    {
                        int j = Sorted[s];
                        float dx = X[j] - xi, dy = Y[j] - yi, r2 = dx * dx + dy * dy;
                        if (r2 >= h2) continue;
                        float q = h - math.sqrt(r2);
                        // The particle itself counts too (r = 0): density is never zero
                        d += q * q * Spiky2;
                        nd += q * q * q * Spiky3;
                    }
                }
                Density[i] = d;
                NearDensity[i] = nd;
                Pressure[i] = Stiffness * (d - RestDensity);
                NearPressure[i] = NearStiffness * nd;
            }

            void Accelerate(int i)
            {
                float h = H, h2 = h * h;
                float axi = 0, ayi = 0;
                float xi = X[i], yi = Y[i], vxi = Vx[i], vyi = Vy[i];
                float pi = Pressure[i] / (Density[i] * Density[i]);
                float npi = NearPressure[i] / (NearDensity[i] * NearDensity[i]);
                int cx = math.clamp((int)((xi - OriginX) / CellSize), 0, Columns - 1);
                int cy = math.clamp((int)((yi - OriginY) / CellSize), 0, Rows - 1);
                int x0 = math.max(0, cx - 1), x1 = math.min(Columns - 1, cx + 1);
                for (int gy = math.max(0, cy - 1); gy <= math.min(Rows - 1, cy + 1); gy++)
                {
                    int row = gy * Columns, end = CellStart[row + x1 + 1];
                    for (int s = CellStart[row + x0]; s < end; s++)
                    {
                        int j = Sorted[s];
                        if (j == i) continue;
                        float dx = xi - X[j], dy = yi - Y[j], r2 = dx * dx + dy * dy;
                        if (r2 >= h2) continue;
                        float r = math.sqrt(r2);
                        float nx, ny;
                        if (r > 1e-6f) { nx = dx / r; ny = dy / r; }
                        else
                        {
                            // Two particles on the same spot: separate them in an arbitrary but repeatable direction
                            nx = (i < j ? 1f : -1f);
                            ny = 0f;
                        }

                        // a_i = −Σ (P_i/ρ_i² + P_j/ρ_j²) ∇W: the same magnitude for the pair, opposite directions
                        float q = h - r;
                        float shared = (pi + Pressure[j] / (Density[j] * Density[j])) * (q * Spiky2Slope)
                                     + (npi + NearPressure[j] / (NearDensity[j] * NearDensity[j])) * (q * q * Spiky3Slope);
                        axi -= shared * nx;
                        ayi -= shared * ny;

                        // Viscosity: pull toward the neighbours' velocity
                        float w = h2 - r2;
                        float v = Viscosity * (w * w * w * Poly6);
                        axi += (Vx[j] - vxi) * v;
                        ayi += (Vy[j] - vyi) * v;
                    }
                }

                if (InteractionStrength != 0)
                {
                    float dx = InteractionX - xi, dy = InteractionY - yi, d2 = dx * dx + dy * dy;
                    float R = InteractionRadius;
                    if (d2 < R * R)
                    {
                        // Toward the cursor (or away), strongest at the centre, and damp the motion a little so it holds
                        float d = math.sqrt(d2), falloff = 1f - d / R;
                        if (d > 1e-6f)
                        {
                            axi += dx / d * InteractionStrength * falloff;
                            ayi += dy / d * InteractionStrength * falloff;
                        }
                        axi -= vxi * falloff * 2f;
                        ayi -= vyi * falloff * 2f;
                        // Cancel gravity under the cursor so a pulled blob can float
                        ayi -= GravityY * falloff * (InteractionStrength > 0 ? 1f : 0f);
                    }
                }
                Ax[i] = axi;
                Ay[i] = ayi;
            }
        }

        void Collide(int i)
        {
            if (x[i] < MinX) { x[i] = MinX; if (vx[i] < 0) vx[i] *= -WallBounce; }
            if (x[i] > MaxX) { x[i] = MaxX; if (vx[i] > 0) vx[i] *= -WallBounce; }
            if (y[i] < MinY) { y[i] = MinY; if (vy[i] < 0) vy[i] *= -WallBounce; }
            if (y[i] > MaxY) { y[i] = MaxY; if (vy[i] > 0) vy[i] *= -WallBounce; }

            if (!ObstacleEnabled) return;
            float dx = x[i] - ObstacleX, dy = y[i] - ObstacleY, d2 = dx * dx + dy * dy;
            float r = ObstacleRadius;
            if (d2 >= r * r || d2 < 1e-12f) return;
            float d = MathF.Sqrt(d2), nx = dx / d, ny = dy / d;
            x[i] = ObstacleX + nx * r;
            y[i] = ObstacleY + ny * r;
            float vn = vx[i] * nx + vy[i] * ny;
            if (vn < 0)
            {
                vx[i] -= (1f + WallBounce) * vn * nx;
                vy[i] -= (1f + WallBounce) * vn * ny;
            }
        }

        // ------------------------------------------------------------------ queries

        public float KineticEnergy()
        {
            float e = 0;
            for (int i = 0; i < Count; i++) e += 0.5f * (vx[i] * vx[i] + vy[i] * vy[i]);
            return e;
        }

        public (float x, float y) Momentum()
        {
            float mx = 0, my = 0;
            for (int i = 0; i < Count; i++) { mx += vx[i]; my += vy[i]; }
            return (mx, my);
        }

        /// <summary> Accelerations from particle interactions alone, for tests </summary>
        public (float x, float y) InteractionAcceleration(int i) => (ax[i], ay[i]);

        public void ComputeForcesOnly()
        {
            grid.Configure(MinX, MinY, MaxX, MaxY, SmoothingRadius);
            grid.Build(x, y, Count);
            SolveForces(false);
        }
    }
}
