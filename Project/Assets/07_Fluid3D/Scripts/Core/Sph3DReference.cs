// Miguel Rodríguez Gallego
using System;
using System.Threading.Tasks;

namespace PhysicsSim.Fluid3D
{
    /// <summary> SPH kernels in 3D, each normalised so it integrates to 1 over the ball of radius h </summary>
    public static class Kernels3D
    {
        /// <summary> (h − r)² · 15 / (2π h⁵): density </summary>
        public static float Spiky2(float r, float h) => r >= h ? 0f : (h - r) * (h - r) * 15f / (2f * MathF.PI * Pow(h, 5));
        public static float Spiky2Derivative(float r, float h) => r >= h ? 0f : -(h - r) * 15f / (MathF.PI * Pow(h, 5));

        /// <summary> (h − r)³ · 15 / (π h⁶): near density, sharper at short range </summary>
        public static float Spiky3(float r, float h) => r >= h ? 0f : (h - r) * (h - r) * (h - r) * 15f / (MathF.PI * Pow(h, 6));
        public static float Spiky3Derivative(float r, float h) => r >= h ? 0f : -(h - r) * (h - r) * 45f / (MathF.PI * Pow(h, 6));

        /// <summary> (h² − r²)³ · 315 / (64π h⁹): viscosity, smooth at the centre </summary>
        public static float Poly6(float r, float h)
        {
            if (r >= h) return 0f;
            float v = h * h - r * r;
            return v * v * v * 315f / (64f * MathF.PI * Pow(h, 9));
        }

        static float Pow(float x, int n)
        {
            float p = 1;
            for (int i = 0; i < n; i++) p *= x;
            return p;
        }
    }

    /// <summary> Settings shared by the CPU reference and the GPU fluid, so both run the same model </summary>
    public sealed class Sph3DSettings
    {
        public float SmoothingRadius = 0.2f;
        public float RestDensity = LatticeDensity(0.1f, 0.2f);
        public float Stiffness = 150f;
        public float NearStiffness = 8f;
        public float Viscosity = 0.02f;
        public float Gravity = -10f;
        public int Substeps = 4;
        public float WallBounce = 0.2f;
        /// <summary> Box: x and z centred on 0, y from 0 up </summary>
        public float BoxX = 6f, BoxY = 4f, BoxZ = 3f;
        /// <summary> Height of the box floor: 0 for a tank, −BoxY / 2 for a cube centred on the origin </summary>
        public float BoxBottom = 0f;

        /// <summary> Gravity toward the origin, Gravity · (PlanetRadius / r)², instead of along −y </summary>
        public bool RadialGravity;
        /// <summary> Solid planet at the origin; null for none </summary>
        public PlanetSdf Planet;

        /// <summary> Density an interior particle of a cubic lattice measures: the rest density that keeps it in balance </summary>
        public static float LatticeDensity(float spacing, float h)
        {
            int n = (int)MathF.Ceiling(h / spacing);
            float d = 0;
            for (int k = -n; k <= n; k++)
            for (int j = -n; j <= n; j++)
            for (int i = -n; i <= n; i++)
                d += Kernels3D.Spiky2(MathF.Sqrt(i * i + j * j + k * k) * spacing, h);
            return d;
        }
    }

    /// <summary>
    ///     The 3D fluid on the CPU, step for step what the compute shader does: particles sorted by grid cell every
    ///     substep (counting sort), then density, then forces, then integration. Slow, but plain C#: it is the
    ///     reference the GPU version is tested against, and where the parameters were tuned.
    /// </summary>
    public sealed class Sph3DReference
    {
        public readonly Sph3DSettings Settings;
        public int Count { get; private set; }
        public float[] Px, Py, Pz, Vx, Vy, Vz;
        public float[] Density, NearDensity;
        float[] pressure, nearPressure, nvx, nvy, nvz;
        float[] tx, ty, tz, tvx, tvy, tvz;

        // Dense grid over the box, cells of side h
        int nx, ny, nz;
        int[] cellStart, cellCount, cellOf;
        public bool Parallel = true;

        public Sph3DReference(Sph3DSettings settings, int capacity)
        {
            Settings = settings;
            Px = new float[capacity]; Py = new float[capacity]; Pz = new float[capacity];
            Vx = new float[capacity]; Vy = new float[capacity]; Vz = new float[capacity];
            Density = new float[capacity]; NearDensity = new float[capacity];
            pressure = new float[capacity]; nearPressure = new float[capacity];
            nvx = new float[capacity]; nvy = new float[capacity]; nvz = new float[capacity];
            tx = new float[capacity]; ty = new float[capacity]; tz = new float[capacity];
            tvx = new float[capacity]; tvy = new float[capacity]; tvz = new float[capacity];
            cellOf = new int[capacity];
        }

        public void Add(float x, float y, float z, float vx = 0, float vy = 0, float vz = 0)
        {
            int i = Count++;
            Px[i] = x; Py[i] = y; Pz[i] = z;
            Vx[i] = vx; Vy[i] = vy; Vz[i] = vz;
        }

        public void Clear() => Count = 0;

        // ------------------------------------------------------------------ grid

        public int CellsX => nx;
        public int CellsY => ny;
        public int CellsZ => nz;

        void ConfigureGrid()
        {
            var s = Settings;
            float h = s.SmoothingRadius;
            int cx = Math.Max(1, (int)MathF.Ceiling(s.BoxX / h)), cy = Math.Max(1, (int)MathF.Ceiling(s.BoxY / h)), cz = Math.Max(1, (int)MathF.Ceiling(s.BoxZ / h));
            if (cx == nx && cy == ny && cz == nz && cellStart != null) return;
            nx = cx; ny = cy; nz = cz;
            cellStart = new int[nx * ny * nz + 1];
            cellCount = new int[nx * ny * nz];
        }

        public int CellCoord(float p, float min, int n) => Math.Clamp((int)((p - min) / Settings.SmoothingRadius), 0, n - 1);

        int Cell(int i)
        {
            var s = Settings;
            int cx = CellCoord(Px[i], -0.5f * s.BoxX, nx), cy = CellCoord(Py[i], s.BoxBottom, ny), cz = CellCoord(Pz[i], -0.5f * s.BoxZ, nz);
            return (cz * ny + cy) * nx + cx;
        }

        /// <summary> Counting sort: count per cell, exclusive prefix sum, then move every particle to its slot </summary>
        public void SortByCell()
        {
            ConfigureGrid();
            Array.Clear(cellCount, 0, cellCount.Length);
            for (int i = 0; i < Count; i++)
            {
                cellOf[i] = Cell(i);
                cellCount[cellOf[i]]++;
            }
            int sum = 0;
            for (int c = 0; c < cellCount.Length; c++)
            {
                cellStart[c] = sum;
                sum += cellCount[c];
            }
            cellStart[cellCount.Length] = sum;
            Array.Clear(cellCount, 0, cellCount.Length);
            for (int i = 0; i < Count; i++)
            {
                int c = cellOf[i];
                int slot = cellStart[c] + cellCount[c]++;
                tx[slot] = Px[i]; ty[slot] = Py[i]; tz[slot] = Pz[i];
                tvx[slot] = Vx[i]; tvy[slot] = Vy[i]; tvz[slot] = Vz[i];
            }
            (Px, tx) = (tx, Px); (Py, ty) = (ty, Py); (Pz, tz) = (tz, Pz);
            (Vx, tvx) = (tvx, Vx); (Vy, tvy) = (tvy, Vy); (Vz, tvz) = (tvz, Vz);
        }

        public int CellStart(int cell) => cellStart[cell];

        // ------------------------------------------------------------------ step

        public void Step(float dt)
        {
            int substeps = Math.Max(1, Settings.Substeps);
            for (int s = 0; s < substeps; s++) Substep(dt / substeps);
        }

        public void Substep(float dt)
        {
            if (Count == 0) return;
            SortByCell();
            Run(ComputeDensity);
            Run(i => ComputeVelocity(i, dt));
            for (int i = 0; i < Count; i++)
            {
                Vx[i] = nvx[i]; Vy[i] = nvy[i]; Vz[i] = nvz[i];
                Px[i] += Vx[i] * dt; Py[i] += Vy[i] * dt; Pz[i] += Vz[i] * dt;
                Collide(i);
            }
        }

        /// <summary> Sort and measure densities only, for tests </summary>
        public void ComputeDensities()
        {
            SortByCell();
            Run(ComputeDensity);
        }

        void Run(Action<int> body)
        {
            if (Parallel) System.Threading.Tasks.Parallel.For(0, Count, body);
            else for (int i = 0; i < Count; i++) body(i);
        }

        void ComputeDensity(int i)
        {
            float h = Settings.SmoothingRadius, h2 = h * h;
            float d = 0, nd = 0;
            float xi = Px[i], yi = Py[i], zi = Pz[i];
            ForNeighbourCells(xi, yi, zi, (from, to) =>
            {
                for (int j = from; j < to; j++)
                {
                    float dx = Px[j] - xi, dy = Py[j] - yi, dz = Pz[j] - zi, r2 = dx * dx + dy * dy + dz * dz;
                    if (r2 >= h2) continue;
                    float r = MathF.Sqrt(r2);
                    d += Kernels3D.Spiky2(r, h);
                    nd += Kernels3D.Spiky3(r, h);
                }
            });
            Density[i] = d;
            NearDensity[i] = nd;
            pressure[i] = Settings.Stiffness * (d - Settings.RestDensity);
            nearPressure[i] = Settings.NearStiffness * nd;
        }

        void ComputeVelocity(int i, float dt)
        {
            float h = Settings.SmoothingRadius, h2 = h * h;
            float ax = 0, ay = 0, az = 0;
            float xi = Px[i], yi = Py[i], zi = Pz[i];
            float pi = pressure[i] / (Density[i] * Density[i]);
            float npi = nearPressure[i] / (NearDensity[i] * NearDensity[i]);
            ForNeighbourCells(xi, yi, zi, (from, to) =>
            {
                for (int j = from; j < to; j++)
                {
                    if (j == i) continue;
                    float dx = xi - Px[j], dy = yi - Py[j], dz = zi - Pz[j], r2 = dx * dx + dy * dy + dz * dz;
                    if (r2 >= h2) continue;
                    float r = MathF.Sqrt(r2);
                    // Same spot: opposite directions for the two, so they separate (see the compute shader)
                    float ux = i < j ? 1 : -1, uy = 0, uz = 0;
                    if (r > 1e-6f) { ux = dx / r; uy = dy / r; uz = dz / r; }
                    float shared = (pi + pressure[j] / (Density[j] * Density[j])) * Kernels3D.Spiky2Derivative(r, h)
                                 + (npi + nearPressure[j] / (NearDensity[j] * NearDensity[j])) * Kernels3D.Spiky3Derivative(r, h);
                    ax -= shared * ux; ay -= shared * uy; az -= shared * uz;
                    float v = Settings.Viscosity * Kernels3D.Poly6(r, h);
                    ax += (Vx[j] - Vx[i]) * v; ay += (Vy[j] - Vy[i]) * v; az += (Vz[j] - Vz[i]) * v;
                }
            });
            var (gx, gy, gz) = GravityAt(xi, yi, zi);
            nvx[i] = Vx[i] + (ax + gx) * dt;
            nvy[i] = Vy[i] + (ay + gy) * dt;
            nvz[i] = Vz[i] + (az + gz) * dt;
        }

        /// <summary> Calls back with the slot range of each of the 3 × 3 × 3 cells around a point; x-rows are contiguous </summary>
        void ForNeighbourCells(float x, float y, float z, Action<int, int> range)
        {
            var s = Settings;
            int cx = CellCoord(x, -0.5f * s.BoxX, nx), cy = CellCoord(y, s.BoxBottom, ny), cz = CellCoord(z, -0.5f * s.BoxZ, nz);
            int x0 = Math.Max(0, cx - 1), x1 = Math.Min(nx - 1, cx + 1);
            for (int gz = Math.Max(0, cz - 1); gz <= Math.Min(nz - 1, cz + 1); gz++)
            for (int gy = Math.Max(0, cy - 1); gy <= Math.Min(ny - 1, cy + 1); gy++)
            {
                int row = (gz * ny + gy) * nx;
                range(cellStart[row + x0], cellStart[row + x1 + 1]);
            }
        }

        void Collide(int i)
        {
            var s = Settings;
            float hx = 0.5f * s.BoxX, hz = 0.5f * s.BoxZ, b = s.WallBounce;
            if (Px[i] < -hx) { Px[i] = -hx; if (Vx[i] < 0) Vx[i] *= -b; }
            if (Px[i] > hx) { Px[i] = hx; if (Vx[i] > 0) Vx[i] *= -b; }
            float bottom = s.BoxBottom, top = s.BoxBottom + s.BoxY;
            if (Py[i] < bottom) { Py[i] = bottom; if (Vy[i] < 0) Vy[i] *= -b; }
            if (Py[i] > top) { Py[i] = top; if (Vy[i] > 0) Vy[i] *= -b; }
            if (s.Planet != null) CollidePlanet(i, s.Planet, b);
            if (Pz[i] < -hz) { Pz[i] = -hz; if (Vz[i] < 0) Vz[i] *= -b; }
            if (Pz[i] > hz) { Pz[i] = hz; if (Vz[i] > 0) Vz[i] *= -b; }
        }

        /// <summary> Uniform gravity along y, or radial toward the origin with the inverse square law outside the planet </summary>
        public (float x, float y, float z) GravityAt(float x, float y, float z)
        {
            var s = Settings;
            if (!s.RadialGravity) return (0f, s.Gravity, 0f);
            float r = MathF.Sqrt(x * x + y * y + z * z);
            if (r < 1e-4f) return (0f, 0f, 0f);
            float surface = s.Planet != null ? s.Planet.Radius : 1f;
            // Gravity is negative (pointing down), so this points toward the centre
            float g = s.Gravity * MathF.Min(1f, (surface / r) * (surface / r)) / r;
            return (x * g, y * g, z * g);
        }

        /// <summary> Pushes a particle that went into the ground back out along the SDF gradient and removes its inward speed </summary>
        void CollidePlanet(int i, PlanetSdf planet, float bounce)
        {
            float d = planet.Distance(Px[i], Py[i], Pz[i]);
            if (d >= 0f) return;
            var (nx, ny, nz) = planet.Normal(Px[i], Py[i], Pz[i]);
            Px[i] -= nx * d; Py[i] -= ny * d; Pz[i] -= nz * d;
            float vn = Vx[i] * nx + Vy[i] * ny + Vz[i] * nz;
            if (vn < 0) { Vx[i] -= (1f + bounce) * vn * nx; Vy[i] -= (1f + bounce) * vn * ny; Vz[i] -= (1f + bounce) * vn * nz; }
        }

        // ------------------------------------------------------------------ queries

        public float KineticEnergy()
        {
            float e = 0;
            for (int i = 0; i < Count; i++) e += 0.5f * (Vx[i] * Vx[i] + Vy[i] * Vy[i] + Vz[i] * Vz[i]);
            return e;
        }

        public (float x, float y, float z) Momentum()
        {
            float x = 0, y = 0, z = 0;
            for (int i = 0; i < Count; i++) { x += Vx[i]; y += Vy[i]; z += Vz[i]; }
            return (x, y, z);
        }

        /// <summary> Fills a block with particles on a cubic lattice (a little jitter breaks the symmetry) </summary>
        public void AddBlock(float x0, float y0, float z0, float sx, float sy, float sz, float spacing, int seed = 1)
        {
            var random = new Random(seed);
            for (float z = z0 + 0.5f * spacing; z < z0 + sz; z += spacing)
            for (float y = y0 + 0.5f * spacing; y < y0 + sy; y += spacing)
            for (float x = x0 + 0.5f * spacing; x < x0 + sx; x += spacing)
            {
                if (Count >= Px.Length) return;
                float j = spacing * 0.01f;
                Add(x + ((float)random.NextDouble() - 0.5f) * j, y + ((float)random.NextDouble() - 0.5f) * j, z + ((float)random.NextDouble() - 0.5f) * j);
            }
        }

        /// <summary> Fills a spherical shell around the origin on a cubic lattice, skipping points inside the planet </summary>
        public void AddShell(float innerRadius, float outerRadius, float spacing, int seed = 1)
        {
            var random = new Random(seed);
            float jitter = spacing * 0.01f;
            for (float z = -outerRadius; z <= outerRadius; z += spacing)
            for (float y = -outerRadius; y <= outerRadius; y += spacing)
            for (float x = -outerRadius; x <= outerRadius; x += spacing)
            {
                float r = MathF.Sqrt(x * x + y * y + z * z);
                if (r < innerRadius || r > outerRadius) continue;
                if (Settings.Planet != null && Settings.Planet.Distance(x, y, z) < 0.5f * spacing) continue;
                if (Count >= Px.Length) return;
                Add(x + ((float)random.NextDouble() - 0.5f) * jitter, y + ((float)random.NextDouble() - 0.5f) * jitter, z + ((float)random.NextDouble() - 0.5f) * jitter);
            }
        }
    }
}
