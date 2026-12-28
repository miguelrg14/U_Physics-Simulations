// Miguel Rodríguez Gallego
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace PhysicsSim.Mpm
{
    public struct Particle
    {
        public float2 X, V;
        /// <summary> Affine velocity around the particle (APIC) and elastic deformation </summary>
        public float2x2 C, F;
        /// <summary> Kirchhoff stress (xx, xy, yy) </summary>
        public float3 Stress;
        /// <summary> Water: volume ratio J. Snow: plastic volume Jp. Sand: volume correction </summary>
        public float Memory;
        public float Mass, Volume;
        public Matter Matter;
        public byte Tint;
    }

    /// <summary> A round-ended rod that moves as told: balls, paddles and shovels </summary>
    public struct Capsule
    {
        public float2 A, B, Velocity, Pivot;
        public float Radius, Spin, Friction;

        /// <summary> Distance to its surface and the direction away from it </summary>
        public float Distance(float2 p, out float2 normal)
        {
            var ab = B - A;
            float len2 = math.lengthsq(ab), t = len2 > 0f ? math.saturate(math.dot(p - A, ab) / len2) : 0f;
            var d = p - (A + t * ab);
            float len = math.length(d);
            normal = len > 1e-6f ? d / len : new float2(0f, 1f);
            return len - Radius;
        }

        public float2 VelocityAt(float2 p) => Velocity + Spin * new float2(-(p.y - Pivot.y), p.x - Pivot.x);
    }

    /// <summary> Shape of the grid: nodes are Pad cells outside the box on every side </summary>
    public struct Layout
    {
        public const int Pad = 2;
        public int Width, Height;
        public float Dx, InvDx;
        public float2 Size;

        public float2 Node(int i, int j) => new float2(i - Pad, j - Pad) * Dx;

        /// <summary> First of the 3x3 nodes a point touches and the quadratic weights along both axes </summary>
        public void Stencil(float2 x, out int2 node, out float2 fx, out float2 w0, out float2 w1, out float2 w2)
        {
            var g = x * InvDx + Pad;
            node = (int2)(g - 0.5f);
            fx = g - (float2)node;
            w0 = 0.5f * (1.5f - fx) * (1.5f - fx);
            w1 = 0.75f - (fx - 1f) * (fx - 1f);
            w2 = 0.5f * (fx - 0.5f) * (fx - 0.5f);
        }

        /// <summary> Value of a node field at any point, and its gradient </summary>
        public float Sample(in NativeArray<float> field, float2 x, out float2 gradient)
        {
            var g = math.clamp(x * InvDx + Pad, 0f, new float2(Width - 1.001f, Height - 1.001f));
            var i = (int2)g;
            var f = g - (float2)i;
            int k = i.y * Width + i.x;
            float a = field[k], b = field[k + 1], c = field[k + Width], d = field[k + Width + 1];
            gradient = new float2(math.lerp(b - a, d - c, f.y), math.lerp(c - a, d - b, f.x)) * InvDx;
            return math.lerp(math.lerp(a, b, f.x), math.lerp(c, d, f.x), f.y);
        }
    }

    /// <summary> Particles to grid: mass, momentum and the push of the stress (MLS-MPM, Hu et al. 2018) </summary>
    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Fast)]
    struct ScatterJob : IJob
    {
        [ReadOnly] public NativeArray<Particle> Particles;
        [ReadOnly] public NativeArray<Law> Laws;
        /// <summary> Momentum (xy) and mass (z) of each node. Four wide, so that a node is one SIMD register </summary>
        public NativeArray<float4> Grid;
        /// <summary> Largest wave plus speed of a single particle, and largest wave </summary>
        public NativeArray<float> Fastest;
        public Layout Layout;
        public int Count;
        public float Dt;
        public bool Apic;

        public unsafe void Execute()
        {
            for (int i = 0; i < Grid.Length; i++) Grid[i] = 0f;
            float reach = 0f, wave = 0f, dx = Layout.Dx, k = 4f * Layout.InvDx * Layout.InvDx;
            float2* wx = stackalloc float2[3];
            for (int i = 0; i < Count; i++)
            {
                var p = Particles[i];
                var law = Laws[(int)p.Matter];
                float c = math.sqrt(law.WaveSpeed2(p.Matter == Matter.Snow ? MatterMath.Hardness(law, p.Memory) : 1f));
                wave = math.max(wave, c);
                reach = math.max(reach, c + math.length(p.V));

                Layout.Stencil(p.X, out var node, out var fx, out wx[0], out wx[1], out wx[2]);
                float s = -Dt * p.Volume * k;
                float m = p.Mass;
                var affine = new float2x2(s * p.Stress.x, s * p.Stress.y, s * p.Stress.y, s * p.Stress.z);
                if (Apic) affine += m * p.C;
                // What a node receives grows by one column per node: momentum + affine (node - x)
                float2 col0 = affine.c0 * dx, col1 = affine.c1 * dx;
                var first = new float4(m * p.V - col0 * fx.x - col1 * fx.y, m, 0f);
                float4 right = new float4(col0, 0f, 0f), up = new float4(col1, 0f, 0f);
                int at = node.y * Layout.Width + node.x;
                for (int b = 0; b < 3; b++, at += Layout.Width, first += up)
                {
                    float wy = wx[b].y;
                    var middle = first + right;
                    Grid[at] += wx[0].x * wy * first;
                    Grid[at + 1] += wx[1].x * wy * middle;
                    Grid[at + 2] += wx[2].x * wy * (middle + right);
                }
            }
            Fastest[0] = reach;
            Fastest[1] = wave;
        }
    }

    /// <summary> Grid: momentum to velocity, gravity, walls, moving solids and the pull of the mouse </summary>
    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Fast)]
    struct GridJob : IJob
    {
        public NativeArray<float4> Grid;
        [ReadOnly] public NativeArray<float> Walls;
        [ReadOnly] public NativeArray<Capsule> Solids;
        public int SolidCount;
        public Layout Layout;
        public float Dt, Damping, BoxFriction, WallFriction;
        public float2 Gravity;
        public float2 PullAt;
        public float PullRadius, Pull;

        public void Execute()
        {
            for (int j = 0; j < Layout.Height; j++)
            for (int i = 0; i < Layout.Width; i++)
            {
                int at = j * Layout.Width + i;
                var cell = Grid[at];
                if (cell.z <= 0f) { Grid[at] = 0f; continue; }
                var v = cell.xy / cell.z + Gravity * Dt;
                v *= math.max(0f, 1f - Damping * Dt);
                var x = Layout.Node(i, j);

                if (Pull > 0f)
                {
                    var to = PullAt - x;
                    float d = math.length(to);
                    if (d < PullRadius)
                    {
                        float fall = 1f - d / PullRadius;
                        // A spring towards the cursor, damped so that it holds, which also carries the weight
                        v += (to * Pull - v * 9f) * (Dt * math.min(1f, fall * 2f)) - Gravity * (Dt * fall);
                    }
                }

                for (int s = 0; s < SolidCount; s++)
                {
                    var solid = Solids[s];
                    if (solid.Distance(x, out var n) >= 0f) continue;
                    var wall = solid.VelocityAt(x);
                    v = wall + Slide(v - wall, n, solid.Friction);
                }

                if (Walls[at] < 0f)
                {
                    Layout.Sample(Walls, x, out var gradient);
                    float len = math.length(gradient);
                    v = len > 0.2f ? Slide(v, gradient / len, WallFriction) : 0f;
                }

                if (x.x <= 0f) v = Slide(v, new float2(1f, 0f), BoxFriction * 0.3f);
                if (x.x >= Layout.Size.x) v = Slide(v, new float2(-1f, 0f), BoxFriction * 0.3f);
                if (x.y <= 0f) v = Slide(v, new float2(0f, 1f), BoxFriction);
                if (x.y >= Layout.Size.y) v = Slide(v, new float2(0f, -1f), 0f);
                Grid[at] = new float4(v, cell.z, 0f);
            }
        }

        /// <summary> Removes the speed into a surface with normal n, and Coulomb friction along it </summary>
        public static float2 Slide(float2 v, float2 n, float friction)
        {
            float into = math.dot(v, n);
            if (into >= 0f) return v;
            var along = v - into * n;
            float len = math.length(along);
            return len <= -friction * into ? float2.zero : along * (1f + friction * into / len);
        }
    }

    /// <summary> Grid to particles, then the law of each material. Each particle writes only itself </summary>
    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Fast)]
    struct GatherJob : IJobFor
    {
        public NativeArray<Particle> Particles;
        [ReadOnly] public NativeArray<float4> Grid;
        [ReadOnly] public NativeArray<Law> Laws;
        [ReadOnly] public NativeArray<float> Walls;
        [ReadOnly] public NativeArray<Capsule> Solids;
        public int SolidCount;
        public Layout Layout;
        public float Dt, Fastest;

        public unsafe void Execute(int i)
        {
            var p = Particles[i];
            float2* wx = stackalloc float2[3];
            Layout.Stencil(p.X, out var node, out var fx, out wx[0], out wx[1], out wx[2]);
            float4 sum = 0f, alongX = 0f, alongY = 0f;
            float dx = Layout.Dx;
            int at = node.y * Layout.Width + node.x;
            for (int b = 0; b < 3; b++, at += Layout.Width)
            {
                float4 middle = wx[1].x * Grid[at + 1], last = wx[2].x * Grid[at + 2];
                var row = wx[0].x * Grid[at] + middle + last;
                sum += wx[b].y * row;
                alongX += wx[b].y * (middle + 2f * last);
                alongY += wx[b].y * b * row;
            }
            var v = sum.xy;
            float k = 4f * Layout.InvDx * Layout.InvDx;
            var c = new float2x2((alongX.xy - fx.x * v) * (dx * k), (alongY.xy - fx.y * v) * (dx * k));

            float speed = math.length(v);
            if (speed > Fastest) v *= Fastest / speed;
            var x = p.X + Dt * v;

            for (int s = 0; s < SolidCount; s++)
            {
                var solid = Solids[s];
                float d = solid.Distance(x, out var n);
                if (d >= 0f) continue;
                x -= d * n;
                var wall = solid.VelocityAt(x);
                v = wall + GridJob.Slide(v - wall, n, 0f);
            }
            float depth = Layout.Sample(Walls, x, out var gradient);
            if (depth < 0f)
            {
                float len = math.length(gradient);
                if (len > 0.2f)
                {
                    var n = gradient / len;
                    x -= math.max(depth, -dx) * n;
                    v = GridJob.Slide(v, n, 0f);
                }
            }
            float2 low = 0.25f * dx, high = Layout.Size - 0.25f * dx;
            x = math.clamp(x, low, high);

            p.X = x;
            p.V = v;
            p.C = c;
            p.Stress = MatterMath.Update(Laws[(int)p.Matter], c, Dt, ref p.F, ref p.Memory);
            Particles[i] = p;
        }
    }

    /// <summary> Particles in the order of their cells, so that neighbours in space are neighbours in memory </summary>
    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Fast)]
    struct SortJob : IJob
    {
        [ReadOnly] public NativeArray<Particle> From;
        public NativeArray<Particle> To;
        public NativeArray<int> Starts;
        public Layout Layout;
        public int Count;

        int Cell(float2 x)
        {
            var g = (int2)(x * Layout.InvDx + Layout.Pad);
            return g.y * Layout.Width + g.x;
        }

        public void Execute()
        {
            for (int i = 0; i < Starts.Length; i++) Starts[i] = 0;
            for (int i = 0; i < Count; i++) Starts[Cell(From[i].X)]++;
            int sum = 0;
            for (int i = 0; i < Starts.Length; i++) { int n = Starts[i]; Starts[i] = sum; sum += n; }
            for (int i = 0; i < Count; i++)
            {
                var p = From[i];
                int c = Cell(p.X);
                To[Starts[c]] = p;
                Starts[c]++;
            }
        }
    }
}
