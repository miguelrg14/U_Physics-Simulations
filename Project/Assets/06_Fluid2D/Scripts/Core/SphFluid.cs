// Miguel Rodríguez Gallego
using System;
using System.Threading.Tasks;

namespace PhysicsSim.Fluid2D
{
    /// <summary>
    ///     2D smoothed particle hydrodynamics. Each particle carries a density measured from its neighbours; the
    ///     difference to the rest density gives a pressure that pushes particles apart, and a second, "near" density
    ///     with a sharper kernel (Clavet et al. 2005) stops them from clumping. Viscosity blends nearby velocities.
    ///     Forces are written in the symmetric form, so every pair pushes equally both ways and momentum is conserved.
    ///     Density and force passes run in parallel: each particle only writes its own entries.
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

            if (Parallel) System.Threading.Tasks.Parallel.For(0, Count, ComputeDensity);
            else for (int i = 0; i < Count; i++) ComputeDensity(i);

            if (Parallel) System.Threading.Tasks.Parallel.For(0, Count, ComputeAcceleration);
            else for (int i = 0; i < Count; i++) ComputeAcceleration(i);

            for (int i = 0; i < Count; i++)
            {
                vx[i] += ax[i] * dt;
                vy[i] += (ay[i] + GravityY) * dt;
                x[i] += vx[i] * dt;
                y[i] += vy[i] * dt;
                Collide(i);
            }
        }

        void ComputeDensity(int i)
        {
            float h = SmoothingRadius, h2 = h * h;
            float d = 0, nd = 0;
            float xi = x[i], yi = y[i];
            int cx = grid.CellX(xi), cy = grid.CellY(yi);
            for (int gy = Math.Max(0, cy - 1); gy <= Math.Min(grid.Rows - 1, cy + 1); gy++)
            for (int gx = Math.Max(0, cx - 1); gx <= Math.Min(grid.Columns - 1, cx + 1); gx++)
            {
                int cell = gy * grid.Columns + gx;
                for (int s = grid.CellStart[cell]; s < grid.CellStart[cell + 1]; s++)
                {
                    int j = grid.Sorted[s];
                    float dx = x[j] - xi, dy = y[j] - yi, r2 = dx * dx + dy * dy;
                    if (r2 >= h2) continue;
                    float r = MathF.Sqrt(r2);
                    // The particle itself counts too (r = 0): density is never zero
                    d += Kernels.Spiky2(r, h);
                    nd += Kernels.Spiky3(r, h);
                }
            }
            density[i] = d;
            nearDensity[i] = nd;
            pressure[i] = Stiffness * (d - RestDensity);
            nearPressure[i] = NearStiffness * nd;
        }

        void ComputeAcceleration(int i)
        {
            float h = SmoothingRadius, h2 = h * h;
            float axi = 0, ayi = 0;
            float xi = x[i], yi = y[i];
            float pi = pressure[i] / (density[i] * density[i]);
            float npi = nearPressure[i] / (nearDensity[i] * nearDensity[i]);
            int cx = grid.CellX(xi), cy = grid.CellY(yi);
            for (int gy = Math.Max(0, cy - 1); gy <= Math.Min(grid.Rows - 1, cy + 1); gy++)
            for (int gx = Math.Max(0, cx - 1); gx <= Math.Min(grid.Columns - 1, cx + 1); gx++)
            {
                int cell = gy * grid.Columns + gx;
                for (int s = grid.CellStart[cell]; s < grid.CellStart[cell + 1]; s++)
                {
                    int j = grid.Sorted[s];
                    if (j == i) continue;
                    float dx = xi - x[j], dy = yi - y[j], r2 = dx * dx + dy * dy;
                    if (r2 >= h2) continue;
                    float r = MathF.Sqrt(r2);
                    float nx, ny;
                    if (r > 1e-6f) { nx = dx / r; ny = dy / r; }
                    else
                    {
                        // Two particles on the same spot: separate them in an arbitrary but repeatable direction
                        nx = (i < j ? 1f : -1f);
                        ny = 0f;
                    }

                    // a_i = −Σ (P_i/ρ_i² + P_j/ρ_j²) ∇W: the same magnitude for the pair, opposite directions
                    float shared = (pi + pressure[j] / (density[j] * density[j])) * Kernels.Spiky2Derivative(r, h)
                                 + (npi + nearPressure[j] / (nearDensity[j] * nearDensity[j])) * Kernels.Spiky3Derivative(r, h);
                    axi -= shared * nx;
                    ayi -= shared * ny;

                    // Viscosity: pull toward the neighbours' velocity
                    float v = Viscosity * Kernels.Poly6(r, h);
                    axi += (vx[j] - vx[i]) * v;
                    ayi += (vy[j] - vy[i]) * v;
                }
            }

            if (InteractionStrength != 0)
            {
                float dx = InteractionX - xi, dy = InteractionY - yi, d2 = dx * dx + dy * dy;
                float R = InteractionRadius;
                if (d2 < R * R)
                {
                    // Toward the cursor (or away), strongest at the centre, and damp the motion a little so it holds
                    float d = MathF.Sqrt(d2), falloff = 1f - d / R;
                    if (d > 1e-6f)
                    {
                        axi += dx / d * InteractionStrength * falloff;
                        ayi += dy / d * InteractionStrength * falloff;
                    }
                    axi -= vx[i] * falloff * 2f;
                    ayi -= vy[i] * falloff * 2f;
                    // Cancel gravity under the cursor so a pulled blob can float
                    ayi -= GravityY * falloff * (InteractionStrength > 0 ? 1f : 0f);
                }
            }
            ax[i] = axi;
            ay[i] = ayi;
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
            for (int i = 0; i < Count; i++) ComputeDensity(i);
            for (int i = 0; i < Count; i++) ComputeAcceleration(i);
        }
    }
}
