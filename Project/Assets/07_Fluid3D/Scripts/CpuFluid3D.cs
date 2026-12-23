// Miguel Rodríguez Gallego
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace PhysicsSim.Fluid3D
{
    /// <summary>
    ///     The engine for devices without compute shaders (WebGL): the model of <see cref="Sph3DReference"/> in one Burst
    ///     job on the calling thread. Each substep sorts the particles by cell (counting sort), visits every pair once
    ///     while it measures densities, keeps the pairs within reach in a list, and applies the forces from that list,
    ///     equal and opposite. Correct without Burst too, only slower.
    /// </summary>
    public sealed class CpuFluid3D : Fluid3DEngine
    {
        struct Pair
        {
            public int J;
            public float R;
        }

        NativeArray<float3> positions, velocities, sortedPositions, sortedVelocities, accelerations;
        NativeArray<float2> densities, terms;
        NativeArray<int> cellOf, pairEnd;
        NativeArray<int> cellStart;
        NativeList<Pair> pairs;
        int3 gridDims;

        public override int CellCount => gridDims.x * gridDims.y * gridDims.z;

        public CpuFluid3D(Sph3DSettings settings, int capacity, Vector3 maxBox)
        {
            Settings = settings;
            Capacity = capacity;
            positions = new NativeArray<float3>(capacity, Allocator.Persistent);
            velocities = new NativeArray<float3>(capacity, Allocator.Persistent);
            sortedPositions = new NativeArray<float3>(capacity, Allocator.Persistent);
            sortedVelocities = new NativeArray<float3>(capacity, Allocator.Persistent);
            accelerations = new NativeArray<float3>(capacity, Allocator.Persistent);
            densities = new NativeArray<float2>(capacity, Allocator.Persistent);
            terms = new NativeArray<float2>(capacity, Allocator.Persistent);
            cellOf = new NativeArray<int>(capacity, Allocator.Persistent);
            pairEnd = new NativeArray<int>(capacity, Allocator.Persistent);
            pairs = new NativeList<Pair>(capacity * 40, Allocator.Persistent);
            pairs.ResizeUninitialized(capacity * 40);
            float h = settings.SmoothingRadius;
            gridDims = math.max(1, (int3)math.ceil((float3)maxBox / h));
            cellStart = new NativeArray<int>(CellCount + 1, Allocator.Persistent);
        }

        public override void Dispose()
        {
            if (!positions.IsCreated) return;
            positions.Dispose(); velocities.Dispose(); sortedPositions.Dispose(); sortedVelocities.Dispose();
            accelerations.Dispose(); densities.Dispose(); terms.Dispose(); cellOf.Dispose(); pairEnd.Dispose();
            cellStart.Dispose(); pairs.Dispose();
        }

        public override void Load(Vector3[] p, Vector3[] v, int count)
        {
            Count = math.min(count, Capacity);
            for (int i = 0; i < Count; i++)
            {
                positions[i] = p[i];
                velocities[i] = v[i];
                densities[i] = new float2(Settings.RestDensity, 0f);
            }
        }

        public float3 Position(int i) => positions[i];
        public float3 Velocity(int i) => velocities[i];
        /// <summary> Density and near density measured in the last substep </summary>
        public float2 Density(int i) => densities[i];

        public NativeArray<float3> Positions => positions;
        public NativeArray<float3> Velocities => velocities;
        public NativeArray<float2> Densities => densities;

        public override void Step(float dt)
        {
            if (Count == 0) return;
            var s = Settings;
            float h = s.SmoothingRadius;
            int substeps = math.max(1, s.Substeps);
            float pi = math.PI;
            var job = new StepJob
            {
                Count = Count,
                Substeps = substeps,
                DeltaTime = dt / substeps,
                H = h,
                K2 = 15f / (2f * pi * math.pow(h, 5)),
                K2D = 15f / (pi * math.pow(h, 5)),
                K3 = 15f / (pi * math.pow(h, 6)),
                K3D = 45f / (pi * math.pow(h, 6)),
                K6 = 315f / (64f * pi * math.pow(h, 9)),
                RestDensity = s.RestDensity,
                Stiffness = s.Stiffness,
                NearStiffness = s.NearStiffness,
                Viscosity = s.Viscosity,
                Gravity = s.Gravity,
                WallBounce = s.WallBounce,
                // The grid starts at the box's corner and was sized for the largest box, as in the compute shader
                Origin = new float3(-0.5f * gridDims.x * h, s.BoxBottom, -0.5f * gridDims.z * h),
                Dims = gridDims,
                BoxMin = new float3(-0.5f * s.BoxX, s.BoxBottom, -0.5f * s.BoxZ),
                BoxMax = new float3(0.5f * s.BoxX, s.BoxBottom + s.BoxY, 0.5f * s.BoxZ),
                Radial = s.RadialGravity,
                HasPlanet = s.Planet != null,
                PlanetRadius = s.Planet?.Radius ?? 1f,
                PlanetAmplitude = s.Planet?.Amplitude ?? 0f,
                InteractionPoint = InteractionPoint,
                InteractionStrength = InteractionStrength,
                InteractionRadius = InteractionRadius,
                Positions = positions,
                Velocities = velocities,
                SortedPositions = sortedPositions,
                SortedVelocities = sortedVelocities,
                Accelerations = accelerations,
                Densities = densities,
                Terms = terms,
                CellOf = cellOf,
                PairEnd = pairEnd,
                CellStart = cellStart,
                Pairs = pairs,
            };
            job.Run();
        }

        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Fast)]
        unsafe struct StepJob : IJob
        {
            public int Count, Substeps;
            public float DeltaTime, H, K2, K2D, K3, K3D, K6;
            public float RestDensity, Stiffness, NearStiffness, Viscosity, Gravity, WallBounce;
            public float3 Origin, BoxMin, BoxMax, InteractionPoint;
            public int3 Dims;
            public bool Radial, HasPlanet;
            public float PlanetRadius, PlanetAmplitude, InteractionStrength, InteractionRadius;

            public NativeArray<float3> Positions, Velocities, SortedPositions, SortedVelocities, Accelerations;
            public NativeArray<float2> Densities, Terms;
            public NativeArray<int> CellOf, PairEnd, CellStart;
            public NativeList<Pair> Pairs;

            public void Execute()
            {
                for (int s = 0; s < Substeps; s++)
                {
                    Sort();
                    MeasureDensities();
                    ApplyForces();
                    Integrate();
                }
            }

            int3 Coord(float3 p) => math.clamp((int3)math.floor((p - Origin) / H), 0, Dims - 1);

            /// <summary> Counting sort by cell: count, exclusive prefix sum, then move every particle to its slot </summary>
            void Sort()
            {
                int cells = Dims.x * Dims.y * Dims.z;
                for (int c = 0; c <= cells; c++) CellStart[c] = 0;
                for (int i = 0; i < Count; i++)
                {
                    int3 c = Coord(Positions[i]);
                    int cell = (c.z * Dims.y + c.y) * Dims.x + c.x;
                    CellOf[i] = cell;
                    CellStart[cell]++;
                }
                int sum = 0;
                for (int c = 0; c <= cells; c++)
                {
                    int n = CellStart[c];
                    CellStart[c] = sum;
                    sum += n;
                }
                // Each start doubles as the next free slot of its cell, and is shifted back afterwards
                for (int i = 0; i < Count; i++)
                {
                    int slot = CellStart[CellOf[i]]++;
                    SortedPositions[slot] = Positions[i];
                    SortedVelocities[slot] = Velocities[i];
                }
                for (int c = cells; c > 0; c--) CellStart[c] = CellStart[c - 1];
                CellStart[0] = 0;
            }

            /// <summary>
            ///     Each pair once: the particles after i in its own run of cells, then the four rows ahead of it. The
            ///     candidates within reach are first packed into the list without a branch (most are out of reach, at
            ///     random, which a branch predictor cannot follow), then summed
            /// </summary>
            void MeasureDensities()
            {
                float h2 = H * H;
                var self = new float2(K2 * h2, K3 * h2 * H);
                float3* sorted = (float3*)SortedPositions.GetUnsafeReadOnlyPtr();
                float2* densities = (float2*)Densities.GetUnsafePtr();
                int* start = (int*)CellStart.GetUnsafeReadOnlyPtr();
                int* end = (int*)PairEnd.GetUnsafePtr();
                for (int i = 0; i < Count; i++) densities[i] = self;
                int n = 0;
                Pair* list = Pairs.GetUnsafePtr();
                // The runs of one particle's neighbour cells: from, to
                int2* runs = stackalloc int2[5];
                for (int i = 0; i < Count; i++)
                {
                    float3 p = sorted[i];
                    int3 c = Coord(p);
                    int x0 = math.max(0, c.x - 1), x1 = math.min(Dims.x - 1, c.x + 1);
                    int row = (c.z * Dims.y + c.y) * Dims.x;
                    int count = 0;
                    runs[count++] = new int2(i + 1, start[row + x1 + 1]);
                    if (c.y + 1 < Dims.y) runs[count++] = new int2(start[row + Dims.x + x0], start[row + Dims.x + x1 + 1]);
                    if (c.z + 1 < Dims.z)
                    {
                        for (int y = math.max(0, c.y - 1); y <= math.min(Dims.y - 1, c.y + 1); y++)
                        {
                            int ahead = ((c.z + 1) * Dims.y + y) * Dims.x;
                            runs[count++] = new int2(start[ahead + x0], start[ahead + x1 + 1]);
                        }
                    }

                    int first = n;
                    for (int k = 0; k < count; k++)
                    {
                        int from = runs[k].x, to = runs[k].y;
                        if (n + (to - from) > Pairs.Length)
                        {
                            Pairs.ResizeUninitialized(2 * (n + (to - from)));
                            list = Pairs.GetUnsafePtr();
                        }
                        for (int j = from; j < to; j++)
                        {
                            float3 d = sorted[j] - p;
                            float r2 = math.dot(d, d);
                            list[n] = new Pair { J = j, R = r2 };
                            n += r2 < h2 ? 1 : 0;
                        }
                    }

                    float2 di = densities[i];
                    for (int k = first; k < n; k++)
                    {
                        float r = math.sqrt(list[k].R), q = H - r;
                        list[k].R = r;
                        var w = new float2(K2 * q * q, K3 * q * q * q);
                        di += w;
                        densities[list[k].J] += w;
                    }
                    densities[i] = di;
                    end[i] = n;
                }
                // P / ρ² of both pressures, which is all a neighbour needs to know
                float2* terms = (float2*)Terms.GetUnsafePtr();
                for (int i = 0; i < Count; i++)
                {
                    float2 d = densities[i];
                    terms[i] = new float2(Stiffness * (d.x - RestDensity) / (d.x * d.x), NearStiffness * d.y / (d.y * d.y));
                }
            }

            void ApplyForces()
            {
                float3* positions = (float3*)SortedPositions.GetUnsafeReadOnlyPtr();
                float3* velocities = (float3*)SortedVelocities.GetUnsafeReadOnlyPtr();
                float3* accelerations = (float3*)Accelerations.GetUnsafePtr();
                float2* terms = (float2*)Terms.GetUnsafeReadOnlyPtr();
                int* end = (int*)PairEnd.GetUnsafeReadOnlyPtr();
                Pair* list = Pairs.GetUnsafePtr();
                for (int i = 0; i < Count; i++) accelerations[i] = 0;
                int from = 0;
                float viscosity = Viscosity * K6;
                for (int i = 0; i < Count; i++)
                {
                    float3 p = positions[i], v = velocities[i], a = accelerations[i];
                    float2 ti = terms[i];
                    int to = end[i];
                    for (int k = from; k < to; k++)
                    {
                        Pair pair = list[k];
                        int j = pair.J;
                        float r = pair.R, q = H - r;
                        // Two particles on the same spot: i is the lower index of the two, so it goes to +x
                        float3 dir = r > 1e-6f ? (p - positions[j]) / r : new float3(1, 0, 0);
                        float2 t = ti + terms[j];
                        float shared = t.x * (-K2D * q) + t.y * (-K3D * q * q);
                        float w = H * H - r * r;
                        float3 force = (velocities[j] - v) * (viscosity * w * w * w) - shared * dir;
                        a += force;
                        accelerations[j] -= force;
                    }
                    from = to;
                    accelerations[i] = a;
                }
            }

            void Integrate()
            {
                for (int i = 0; i < Count; i++)
                {
                    float3 p = SortedPositions[i], v = SortedVelocities[i], a = Accelerations[i];
                    float3 gravity = GravityAt(p);
                    a += gravity;
                    if (InteractionStrength != 0)
                    {
                        float3 d = InteractionPoint - p;
                        float dist = math.length(d);
                        if (dist < InteractionRadius)
                        {
                            float falloff = 1 - dist / InteractionRadius;
                            if (dist > 1e-6f) a += d / dist * InteractionStrength * falloff;
                            a -= v * falloff * 2;
                            if (InteractionStrength > 0) a -= gravity * falloff;
                        }
                    }
                    v += a * DeltaTime;
                    p += v * DeltaTime;
                    Collide(ref p, ref v);
                    Positions[i] = p;
                    Velocities[i] = v;
                }
            }

            float3 GravityAt(float3 p)
            {
                if (!Radial) return new float3(0, Gravity, 0);
                float r = math.length(p);
                if (r < 1e-4f) return 0;
                float s = (HasPlanet ? PlanetRadius : 1f) / r;
                return p * (Gravity * math.min(1f, s * s) / r);
            }

            void Collide(ref float3 p, ref float3 v)
            {
                for (int k = 0; k < 3; k++)
                {
                    // The planet goes before z, as in the reference
                    if (k == 2 && HasPlanet) CollidePlanet(ref p, ref v);
                    if (p[k] < BoxMin[k]) { p[k] = BoxMin[k]; if (v[k] < 0) v[k] *= -WallBounce; }
                    if (p[k] > BoxMax[k]) { p[k] = BoxMax[k]; if (v[k] > 0) v[k] *= -WallBounce; }
                }
            }

            void CollidePlanet(ref float3 p, ref float3 v)
            {
                // Most particles are far above the highest mountain: no need to evaluate the terrain
                float top = PlanetRadius + 1.2f * PlanetAmplitude;
                if (math.lengthsq(p) > top * top) return;
                float d = PlanetDistance(p);
                if (d >= 0f) return;
                const float e = 1e-3f;
                var g = new float3(PlanetDistance(p + new float3(e, 0, 0)) - PlanetDistance(p - new float3(e, 0, 0)),
                                   PlanetDistance(p + new float3(0, e, 0)) - PlanetDistance(p - new float3(0, e, 0)),
                                   PlanetDistance(p + new float3(0, 0, e)) - PlanetDistance(p - new float3(0, 0, e)));
                float length = math.length(g);
                float3 n = length > 1e-12f ? g / length : new float3(0, 1, 0);
                p -= n * d;
                float vn = math.dot(v, n);
                if (vn < 0) v -= (1f + WallBounce) * vn * n;
            }

            // Same formulas as PlanetSdf.cs and PhysicsSim-Fluid3D.compute
            float PlanetDistance(float3 p)
            {
                float r = math.length(p);
                if (r < 1e-5f) return -PlanetRadius;
                float3 d = p / r;
                float continents = math.sin(2.6f * d.x + 1.3f) * math.sin(2.2f * d.y + 0.4f) * math.sin(2.8f * d.z + 2.1f);
                float ranges = math.sin(5.3f * d.x + 4.1f * d.z + 0.7f) * math.cos(4.6f * d.y - 1.1f);
                float hills = math.sin(9.1f * d.y + 7.3f * d.x + 2.2f) * math.sin(8.7f * d.z - 1.9f);
                return r - (PlanetRadius + PlanetAmplitude * (0.9f * continents + 0.2f * ranges + 0.075f * hills));
            }
        }
    }
}
