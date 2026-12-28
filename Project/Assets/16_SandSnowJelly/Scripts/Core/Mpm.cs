// Miguel Rodríguez Gallego
using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using PhysicsSim.Shared;

namespace PhysicsSim.Mpm
{
    /// <summary>
    ///     Material point method in 2D. Particles carry mass, velocity and deformation; a grid, thrown away and rebuilt at
    ///     every step, solves the forces between them. MLS-MPM transfers (Hu et al. 2018) with quadratic weights and the
    ///     affine velocities of APIC (Jiang et al. 2015). The materials differ only in <see cref="MatterMath.Update"/>.
    ///     The step is chosen from the fastest wave and the fastest particle.
    /// </summary>
    public sealed class Mpm : IDisposable
    {
        public const int Materials = 5, MostSolids = 16;

        public readonly Layout Layout;
        public readonly int Capacity;
        /// <summary> Distance between particles when a shape is filled: four of them to a cell </summary>
        public float Spacing => Layout.Dx * 0.5f;

        public int Count { get; private set; }
        public float Time { get; private set; }
        public float LastDt { get; private set; }

        public float2 Gravity = new float2(0f, -10f);
        public float Courant = 0.5f, LongestStep = 1f / 240f;
        public float BoxFriction = 0.6f, WallFriction = 0.35f;
        /// <summary> Fraction of the grid velocity lost per second. Zero in the demo; tests use it to settle </summary>
        public float Damping;
        public bool Apic = true, Parallel = true;

        public float2 PullAt;
        public float PullRadius = 1f, Pull;

        NativeArray<Particle> particles, spare;
        NativeArray<float4> grid;
        NativeArray<float> walls, fastest;
        NativeArray<Law> laws;
        NativeArray<Capsule> solids;
        NativeArray<int> starts;
        public int SolidCount { get; private set; }

        /// <summary> Raised whenever the walls change, so that they are drawn again </summary>
        public int WallVersion { get; private set; }

        public Mpm(int cellsX = 80, int cellsY = 80, float dx = 0.125f, int capacity = 14000)
        {
            Layout = new Layout
            {
                Width = cellsX + 2 * Layout.Pad + 1, Height = cellsY + 2 * Layout.Pad + 1, Dx = dx, InvDx = 1f / dx,
                Size = new float2(cellsX, cellsY) * dx,
            };
            Capacity = capacity;
            particles = new NativeArray<Particle>(capacity, Allocator.Persistent);
            spare = new NativeArray<Particle>(capacity, Allocator.Persistent);
            grid = new NativeArray<float4>(Layout.Width * Layout.Height, Allocator.Persistent);
            walls = new NativeArray<float>(Layout.Width * Layout.Height, Allocator.Persistent);
            starts = new NativeArray<int>(Layout.Width * Layout.Height, Allocator.Persistent);
            fastest = new NativeArray<float>(2, Allocator.Persistent);
            laws = new NativeArray<Law>(Materials, Allocator.Persistent);
            solids = new NativeArray<Capsule>(MostSolids, Allocator.Persistent);
            SetLaw(Law.Jelly()); SetLaw(Law.Snow()); SetLaw(Law.Sand()); SetLaw(Law.Water()); SetLaw(Law.Clay());
            Clear();
        }

        public void Dispose()
        {
            if (!particles.IsCreated) return;
            particles.Dispose(); spare.Dispose(); grid.Dispose(); walls.Dispose(); starts.Dispose();
            fastest.Dispose(); laws.Dispose(); solids.Dispose();
        }

        public Particle this[int i]
        {
            get => particles[i];
            set => particles[i] = value;
        }

        /// <summary> The particles, for drawing </summary>
        public NativeArray<Particle> Particles => particles;
        public NativeArray<float> Walls => walls;
        /// <summary> Velocity (xy) and mass (z) of a node after the last step </summary>
        public float3 Node(int i, int j) => grid[j * Layout.Width + i].xyz;

        public Law LawOf(Matter m) => laws[(int)m];
        public void SetLaw(Law law) => laws[(int)law.Kind] = law;

        public void Clear()
        {
            Count = 0;
            Time = 0f;
            SolidCount = 0;
            Pull = 0f;
            ClearWalls();
        }

        // ------------------------------------------------------------------ particles

        public bool Add(Matter matter, float2 x, float2 v = default, byte tint = 0)
        {
            if (Count >= Capacity) return false;
            float volume = Spacing * Spacing;
            particles[Count++] = new Particle
            {
                X = math.clamp(x, 0.25f * Layout.Dx, Layout.Size - 0.25f * Layout.Dx), V = v, F = float2x2.identity,
                Memory = matter == Matter.Sand ? 0f : 1f, Matter = matter, Tint = tint,
                Volume = volume, Mass = volume * laws[(int)matter].Density,
            };
            return true;
        }

        /// <summary> Removes the particles inside a circle and returns how many </summary>
        public int Remove(float2 at, float radius)
        {
            int removed = 0;
            for (int i = Count - 1; i >= 0; i--)
            {
                if (math.distancesq(particles[i].X, at) > radius * radius) continue;
                particles[i] = particles[--Count];
                removed++;
            }
            return removed;
        }

        // ------------------------------------------------------------------ walls and solids

        public void ClearWalls()
        {
            for (int i = 0; i < walls.Length; i++) walls[i] = 1f;
            WallVersion++;
        }

        /// <summary> Adds (or takes away) a thick line of fixed wall. The field holds the distance to the nearest wall </summary>
        public void Wall(float2 a, float2 b, float radius, bool add = true)
        {
            var shape = new Capsule { A = a, B = b, Radius = radius };
            for (int j = 0; j < Layout.Height; j++)
            for (int i = 0; i < Layout.Width; i++)
            {
                int at = j * Layout.Width + i;
                float d = math.clamp(shape.Distance(Layout.Node(i, j), out _), -1f, 1f);
                walls[at] = add ? math.min(walls[at], d) : math.max(walls[at], -d);
            }
            WallVersion++;
        }

        public float WallDistance(float2 x) => Layout.Sample(walls, x, out _);

        public void ClearSolids() => SolidCount = 0;

        public void AddSolid(in Capsule c)
        {
            if (SolidCount < MostSolids) solids[SolidCount++] = c;
        }

        public Capsule Solid(int i) => solids[i];

        // ------------------------------------------------------------------ stepping

        /// <summary>
        ///     Longest step that stays stable: no particle, with its own wave and speed, crosses more than a part of a cell.
        ///     Each particle counts with its own sum: a fast soft one does not shorten the step of a stiff one at rest
        /// </summary>
        public float StableDt()
        {
            float wave = 0f, reach = 0f, solid = 0f;
            for (int i = 0; i < Count; i++)
            {
                var p = particles[i];
                var law = laws[(int)p.Matter];
                float c = math.sqrt(law.WaveSpeed2(p.Matter == Matter.Snow ? MatterMath.Hardness(law, p.Memory) : 1f));
                wave = math.max(wave, c);
                reach = math.max(reach, c + math.length(p.V));
            }
            for (int i = 0; i < SolidCount; i++)
            {
                var s = solids[i];
                solid = math.max(solid, math.max(math.length(s.VelocityAt(s.A)), math.length(s.VelocityAt(s.B))));
            }
            return StableDt(math.max(reach, wave + solid));
        }

        float StableDt(float reach) => math.min(LongestStep, Courant * Layout.Dx / math.max(1e-6f, reach));

        public void Sort()
        {
            if (Count == 0) return;
            new SortJob { From = particles, To = spare, Starts = starts, Layout = Layout, Count = Count }.Run();
            (particles, spare) = (spare, particles);
        }

        public void Step(float dt)
        {
            LastDt = dt;
            Time += dt;
            if (Count == 0) return;
            new ScatterJob { Particles = particles, Laws = laws, Grid = grid, Fastest = fastest, Layout = Layout, Count = Count, Dt = dt, Apic = Apic }.Run();
            new GridJob
            {
                Grid = grid, Walls = walls, Solids = solids, SolidCount = SolidCount, Layout = Layout, Dt = dt, Damping = Damping,
                BoxFriction = BoxFriction, WallFriction = WallFriction, Gravity = Gravity, PullAt = PullAt, PullRadius = PullRadius, Pull = Pull,
            }.Run();
            var gather = new GatherJob
            {
                Particles = particles, Grid = grid, Laws = laws, Walls = walls, Solids = solids, SolidCount = SolidCount,
                Layout = Layout, Dt = dt, Fastest = 0.5f * Layout.Dx / dt,
            };
            if (Parallel && Threads.Available) gather.ScheduleParallel(Count, 128, default).Complete();
            else gather.Run(Count);
        }

        /// <summary> One step of the longest stable length, never beyond the time left </summary>
        public float StepStable(float left)
        {
            // The particles of the previous step, except at the start
            float dt = Time <= 0f ? StableDt() : StableDt(fastest[0]);
            dt = math.min(dt, left);
            Step(dt);
            return dt;
        }

        /// <summary> Simulates this long in stable steps </summary>
        public int Run(float seconds)
        {
            int steps = 0;
            Sort();
            for (float left = seconds; left > 1e-6f; steps++)
            {
                left -= StepStable(left);
                if ((steps & 31) == 31) Sort();
            }
            return steps;
        }

        // ------------------------------------------------------------------ totals

        public float Mass()
        {
            double m = 0;
            for (int i = 0; i < Count; i++) m += particles[i].Mass;
            return (float)m;
        }

        public float GridMass()
        {
            double m = 0;
            for (int i = 0; i < grid.Length; i++) m += grid[i].z;
            return (float)m;
        }

        public float2 Momentum()
        {
            double2 m = 0;
            for (int i = 0; i < Count; i++) m += (double2)(particles[i].V * particles[i].Mass);
            return (float2)m;
        }

        /// <summary> Angular momentum about a point, the spin inside each particle (its affine velocity) included </summary>
        public float AngularMomentum(float2 about)
        {
            double l = 0;
            float inner = 0.25f * Layout.Dx * Layout.Dx;
            for (int i = 0; i < Count; i++)
            {
                var p = particles[i];
                var r = p.X - about;
                float own = Apic ? inner * (p.C.c0.y - p.C.c1.x) : 0f;
                l += p.Mass * (r.x * p.V.y - r.y * p.V.x + own);
            }
            return (float)l;
        }

        /// <summary> Energy of motion plus energy of height </summary>
        public float Energy()
        {
            double e = 0;
            for (int i = 0; i < Count; i++) e += particles[i].Mass * (0.5f * math.lengthsq(particles[i].V) - math.dot(Gravity, particles[i].X));
            return (float)e;
        }
    }
}
