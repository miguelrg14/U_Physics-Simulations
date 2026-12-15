// Miguel Rodríguez Gallego
using System;
using UnityEngine;

namespace PhysicsSim.Fluid3D
{
    /// <summary>
    ///     Owns the GPU buffers and dispatches the kernels of PhysicsSim-Fluid3D.compute. The model and its settings are
    ///     the ones of <see cref="Sph3DReference"/>; the grid covers the largest box the demo allows, so the box can
    ///     move without reallocating.
    /// </summary>
    public sealed class GpuFluid3D : IDisposable
    {
        const int Threads = 256, ScanSize = 1024;

        public readonly Sph3DSettings Settings;
        public readonly int Capacity;
        public int Count { get; private set; }

        /// <summary> Largest box, which sizes the grid </summary>
        public readonly Vector3 MaxBox;

        /// <summary> Mouse force, in world space </summary>
        public Vector3 InteractionPoint;
        public float InteractionStrength, InteractionRadius = 1f;

        public ComputeBuffer Positions => positions;
        public ComputeBuffer Velocities => velocities;
        public ComputeBuffer Densities => densities;

        readonly ComputeShader shader;
        ComputeBuffer positions, velocities, sortedPositions, sortedVelocities;
        readonly ComputeBuffer newVelocities, densities, cellOf, rank, blockSums;
        ComputeBuffer cellCount, cellStart;
        int numCells, numBlocks;
        float gridH;
        Vector3Int gridDims;

        readonly int kClear, kCount, kScanBlocks, kScanSums, kAddOffsets, kScatter, kDensity, kForces, kIntegrate;

        /// <summary> Compute shaders and a real graphics device (batch mode with -nographics has neither kernels nor GPU) </summary>
        public static bool Supported
        {
            get
            {
                if (!SystemInfo.supportsComputeShaders || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return false;
                var shader = Resources.Load<ComputeShader>("PhysicsSim-Fluid3D");
                return shader != null && shader.HasKernel("ClearCounts");
            }
        }

        public GpuFluid3D(Sph3DSettings settings, int capacity, Vector3 maxBox)
        {
            Settings = settings;
            Capacity = capacity;
            MaxBox = maxBox;
            shader = Resources.Load<ComputeShader>("PhysicsSim-Fluid3D");
            if (shader == null) throw new InvalidOperationException("PhysicsSim-Fluid3D.compute not found in Resources");

            positions = new ComputeBuffer(capacity, 12);
            velocities = new ComputeBuffer(capacity, 12);
            sortedPositions = new ComputeBuffer(capacity, 12);
            sortedVelocities = new ComputeBuffer(capacity, 12);
            newVelocities = new ComputeBuffer(capacity, 12);
            densities = new ComputeBuffer(capacity, 8);
            cellOf = new ComputeBuffer(capacity, 4);
            rank = new ComputeBuffer(capacity, 4);
            blockSums = new ComputeBuffer(ScanSize, 4);

            kClear = shader.FindKernel("ClearCounts");
            kCount = shader.FindKernel("CountCells");
            kScanBlocks = shader.FindKernel("ScanBlocks");
            kScanSums = shader.FindKernel("ScanBlockSums");
            kAddOffsets = shader.FindKernel("AddBlockOffsets");
            kScatter = shader.FindKernel("Scatter");
            kDensity = shader.FindKernel("ComputeDensity");
            kForces = shader.FindKernel("ComputeForces");
            kIntegrate = shader.FindKernel("Integrate");
        }

        public void Dispose()
        {
            foreach (var b in new[] { positions, velocities, sortedPositions, sortedVelocities, newVelocities, densities, cellOf, rank, blockSums, cellCount, cellStart })
                b?.Release();
        }

        /// <summary> Uploads particles (positions and velocities as xyz triples) </summary>
        public void Load(Vector3[] p, Vector3[] v, int count)
        {
            Count = Math.Min(count, Capacity);
            positions.SetData(p, 0, 0, Count);
            velocities.SetData(v, 0, 0, Count);
        }

        void ConfigureGrid()
        {
            float h = Settings.SmoothingRadius;
            var dims = new Vector3Int(Mathf.Max(1, Mathf.CeilToInt(MaxBox.x / h)), Mathf.Max(1, Mathf.CeilToInt(MaxBox.y / h)), Mathf.Max(1, Mathf.CeilToInt(MaxBox.z / h)));
            if (cellCount != null && dims == gridDims && Mathf.Approximately(h, gridH)) return;
            gridDims = dims;
            gridH = h;
            numCells = dims.x * dims.y * dims.z;
            numBlocks = (numCells + ScanSize - 1) / ScanSize;
            if (numBlocks > ScanSize) throw new InvalidOperationException($"Grid of {numCells} cells is too large for a two-level scan");
            cellCount?.Release();
            cellStart?.Release();
            cellCount = new ComputeBuffer(numCells, 4);
            cellStart = new ComputeBuffer(numCells + 1, 4);
        }

        public int CellCount => numCells;

        void SetUniforms(float dt)
        {
            var s = Settings;
            float h = s.SmoothingRadius, pi = Mathf.PI;
            shader.SetInt("ParticleCount", Count);
            shader.SetInt("NumCells", numCells);
            shader.SetInt("NumBlocks", numBlocks);
            shader.SetInts("GridDims", gridDims.x, gridDims.y, gridDims.z);
            shader.SetVector("GridOrigin", new Vector3(-0.5f * MaxBox.x, s.BoxBottom, -0.5f * MaxBox.z));
            shader.SetFloat("H", h);
            shader.SetFloat("K2", 15f / (2f * pi * Mathf.Pow(h, 5)));
            shader.SetFloat("K2D", 15f / (pi * Mathf.Pow(h, 5)));
            shader.SetFloat("K3", 15f / (pi * Mathf.Pow(h, 6)));
            shader.SetFloat("K3D", 45f / (pi * Mathf.Pow(h, 6)));
            shader.SetFloat("K6", 315f / (64f * pi * Mathf.Pow(h, 9)));
            shader.SetFloat("RestDensity", s.RestDensity);
            shader.SetFloat("Stiffness", s.Stiffness);
            shader.SetFloat("NearStiffness", s.NearStiffness);
            shader.SetFloat("Viscosity", s.Viscosity);
            shader.SetFloat("Gravity", s.Gravity);
            shader.SetFloat("WallBounce", s.WallBounce);
            shader.SetFloat("DeltaTime", dt);
            shader.SetVector("BoxMin", new Vector3(-0.5f * s.BoxX, s.BoxBottom, -0.5f * s.BoxZ));
            shader.SetVector("BoxMax", new Vector3(0.5f * s.BoxX, s.BoxBottom + s.BoxY, 0.5f * s.BoxZ));
            shader.SetInt("RadialGravity", s.RadialGravity ? 1 : 0);
            shader.SetInt("PlanetEnabled", s.Planet != null ? 1 : 0);
            shader.SetFloat("PlanetRadius", s.Planet?.Radius ?? 1f);
            shader.SetFloat("PlanetAmplitude", s.Planet?.Amplitude ?? 0f);
            shader.SetVector("InteractionPoint", InteractionPoint);
            shader.SetFloat("InteractionStrength", InteractionStrength);
            shader.SetFloat("InteractionRadius", InteractionRadius);
        }

        void Bind(int kernel)
        {
            shader.SetBuffer(kernel, "Positions", positions);
            shader.SetBuffer(kernel, "Velocities", velocities);
            shader.SetBuffer(kernel, "SortedPositions", sortedPositions);
            shader.SetBuffer(kernel, "SortedVelocities", sortedVelocities);
            shader.SetBuffer(kernel, "NewVelocities", newVelocities);
            shader.SetBuffer(kernel, "Densities", densities);
            shader.SetBuffer(kernel, "CellCount", cellCount);
            shader.SetBuffer(kernel, "CellStart", cellStart);
            shader.SetBuffer(kernel, "CellOf", cellOf);
            shader.SetBuffer(kernel, "Rank", rank);
            shader.SetBuffer(kernel, "BlockSums", blockSums);
        }

        void Dispatch(int kernel, int items, int groupSize = Threads)
        {
            Bind(kernel);
            shader.Dispatch(kernel, Mathf.Max(1, (items + groupSize - 1) / groupSize), 1, 1);
        }

        /// <summary> Counting sort by cell; afterwards the sorted copies become the particle arrays </summary>
        void Sort()
        {
            Dispatch(kClear, numCells);
            Dispatch(kCount, Count);
            Dispatch(kScanBlocks, numCells, ScanSize);
            Bind(kScanSums);
            shader.Dispatch(kScanSums, 1, 1, 1);
            Dispatch(kAddOffsets, numCells);
            Dispatch(kScatter, Count);
            (positions, sortedPositions) = (sortedPositions, positions);
            (velocities, sortedVelocities) = (sortedVelocities, velocities);
        }

        public void Step(float dt)
        {
            if (Count == 0) return;
            ConfigureGrid();
            int substeps = Mathf.Max(1, Settings.Substeps);
            float h = dt / substeps;
            SetUniforms(h);
            for (int s = 0; s < substeps; s++)
            {
                Sort();
                Dispatch(kDensity, Count);
                Dispatch(kForces, Count);
                Dispatch(kIntegrate, Count);
            }
        }

        /// <summary> Sort and measure densities only, for tests </summary>
        public void ComputeDensities()
        {
            ConfigureGrid();
            SetUniforms(0f);
            Sort();
            Dispatch(kDensity, Count);
        }

        /// <summary> Reads the cell starts back, for tests </summary>
        public uint[] ReadCellStart()
        {
            var data = new uint[numCells + 1];
            cellStart.GetData(data);
            return data;
        }
    }
}
