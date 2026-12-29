// Miguel Rodríguez Gallego
using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace PhysicsSim.Fluid3D
{
    /// <summary>
    ///     Draws the particles of either engine as shaded sphere impostors: straight from the buffers of
    ///     <see cref="GpuFluid3D"/>, or as a mesh of quads rewritten every frame from <see cref="CpuFluid3D"/>
    /// </summary>
    public sealed class ParticleRenderer3D : IDisposable
    {
        public enum ColorMode { Speed, Density }

        public float Radius = 0.06f;
        public float MaxSpeed = 4f;
        public ColorMode Mode = ColorMode.Speed;
        public Color Slow = new Color32(28, 80, 190, 255);
        public Color Mid = new Color32(60, 175, 225, 255);
        public Color Fast = new Color32(235, 248, 255, 255);

        struct Vertex
        {
            public float3 Center;
            public float3 CornerAndColour;
            /// <summary> Size, foam, speed and stretch of the particle when it is drawn as water, and where it goes </summary>
            public float4 Look;
            public float3 Along;
        }

        readonly Material bufferMaterial, meshMaterial;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        Mesh mesh;
        NativeArray<Vertex> vertices;
        /// <summary> Summed velocity (xyz) and count (w) of the particles round each point, hashed by cell </summary>
        NativeArray<float4> flow;
        int meshCount = -1;

        public ParticleRenderer3D()
        {
            bufferMaterial = Load("PhysicsSim-Particles3D");
            meshMaterial = Load("PhysicsSim-Particles3DMesh");
        }

        static Material Load(string name)
        {
            var shader = Resources.Load<Shader>(name);
            return shader != null && shader.isSupported ? new Material(shader) { hideFlags = HideFlags.HideAndDontSave } : null;
        }

        /// <summary> Whether this device can draw the particles of that engine </summary>
        public bool CanDraw(FluidEngineKind kind) => (kind == FluidEngineKind.Compute ? bufferMaterial : meshMaterial) != null;

        public void Dispose()
        {
            meshCount = -1;
            Destroy(bufferMaterial);
            Destroy(meshMaterial);
            Destroy(mesh);
            if (vertices.IsCreated) vertices.Dispose();
            if (flow.IsCreated) flow.Dispose();
        }

        static void Destroy(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        /// <summary> Once per frame before <see cref="Record"/>: the CPU engine's particles become a mesh </summary>
        public void Prepare(Fluid3DEngine fluid)
        {
            if (!(fluid is CpuFluid3D cpu) || cpu.Count == 0) return;
            int count = cpu.Count;
            if (mesh == null || vertices.Length < count * 4) CreateMesh(cpu.Capacity);
            if (!flow.IsCreated) flow = new NativeArray<float4>(8192, Allocator.Persistent);

            new QuadsJob
            {
                Count = count, ByDensity = Mode == ColorMode.Density, MaxSpeed = MaxSpeed, RestDensity = cpu.Settings.RestDensity,
                Positions = cpu.Positions, Velocities = cpu.Velocities, Densities = cpu.Densities, Vertices = vertices, Flow = flow,
            }.Run();

            const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            mesh.SetVertexBufferData(vertices, 0, 0, count * 4, 0, flags);
            if (meshCount != count)
            {
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, count * 6), flags);
                meshCount = count;
            }
        }

        void SetParticles(GpuFluid3D fluid)
        {
            properties.SetBuffer("Positions", fluid.Positions);
            properties.SetBuffer("Velocities", fluid.Velocities);
            properties.SetBuffer("Densities", fluid.Densities);
            properties.SetFloat("RestDensity", fluid.Settings.RestDensity);
        }

        /// <summary> The particles as shaded spheres, into whatever the command buffer is drawing </summary>
        public void Record(CommandBuffer commands, Fluid3DEngine fluid)
        {
            if (fluid == null || fluid.Count == 0) return;
            properties.SetFloat("Radius", Radius);
            properties.SetColor("ColorSlow", Slow);
            properties.SetColor("ColorMid", Mid);
            properties.SetColor("ColorFast", Fast);
            properties.SetFloat("MaxSpeed", MaxSpeed);
            properties.SetInt("ColorMode", (int)Mode);
            Record(commands, fluid, fluid is GpuFluid3D ? bufferMaterial : meshMaterial, 0);
        }

        /// <summary> The particles with another material: one for the buffers, one for the mesh </summary>
        public void Record(CommandBuffer commands, Fluid3DEngine fluid, Material material, int pass)
        {
            if (fluid == null || fluid.Count == 0 || material == null) return;
            if (fluid is GpuFluid3D gpu)
            {
                SetParticles(gpu);
                commands.DrawProcedural(Matrix4x4.identity, material, pass, MeshTopology.Triangles, 6, gpu.Count, properties);
            }
            else if (mesh != null && meshCount == fluid.Count)
                commands.DrawMesh(mesh, Matrix4x4.identity, material, 0, pass, properties);
        }

        void CreateMesh(int capacity)
        {
            Destroy(mesh);
            if (vertices.IsCreated) vertices.Dispose();
            vertices = new NativeArray<Vertex>(capacity * 4, Allocator.Persistent);
            mesh = new Mesh { name = "Particles", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
            mesh.SetVertexBufferParams(capacity * 4,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 3));
            // The indices never change: two triangles per quad
            var indices = new int[capacity * 6];
            for (int i = 0; i < capacity; i++)
            {
                int v = i * 4, t = i * 6;
                indices[t] = v; indices[t + 1] = v + 1; indices[t + 2] = v + 2;
                indices[t + 3] = v; indices[t + 4] = v + 2; indices[t + 5] = v + 3;
            }
            mesh.SetIndexBufferParams(capacity * 6, IndexFormat.UInt32);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length);
            meshCount = -1;
        }

        [BurstCompile(CompileSynchronously = true)]
        struct QuadsJob : IJob
        {
            public int Count;
            public bool ByDensity;
            public float MaxSpeed, RestDensity;
            [ReadOnly] public NativeArray<float3> Positions, Velocities;
            [ReadOnly] public NativeArray<float2> Densities;
            public NativeArray<Vertex> Vertices;

            public NativeArray<float4> Flow;

            static int Cell(float3 p) => (int)(math.hash((int3)math.floor(p / 0.25f)) & 8191);

            public void Execute()
            {
                // Water breaks where neighbours move differently: a falling stream moves as one and stays clear
                for (int c = 0; c < Flow.Length; c++) Flow[c] = 0;
                for (int i = 0; i < Count; i++) Flow[Cell(Positions[i])] += new float4(Velocities[i], 1f);
                for (int i = 0; i < Count; i++)
                {
                    float t = ByDensity
                        ? math.saturate((Densities[i].x / RestDensity - 0.8f) / 0.4f)
                        : math.saturate(math.length(Velocities[i]) / MaxSpeed);
                    float3 p = Positions[i];
                    // As Look in PhysicsSim-WaterSplat.hlsl; the foam is finer here
                    float crowd = Densities[i].x / RestDensity, speed = math.length(Velocities[i]);
                    var look = new float4(math.lerp(0.6f, 1f, math.saturate((crowd - 0.35f) / 0.45f)), 0f,
                        math.saturate((speed - 0.5f) / 3f), 1.6f * math.saturate((speed - 2f) / 3f) * math.saturate((0.9f - crowd) * 3f));
                    float4 around = Flow[Cell(p)];
                    float churn = math.length(Velocities[i] - around.xyz / around.w);
                    look.y = math.saturate((churn - 0.45f) / 0.9f) * math.saturate((speed - 1.2f) / 1.5f);
                    Vertices[i * 4] = new Vertex { Center = p, CornerAndColour = new float3(-1, -1, t), Look = look, Along = Velocities[i] };
                    Vertices[i * 4 + 1] = new Vertex { Center = p, CornerAndColour = new float3(1, -1, t), Look = look, Along = Velocities[i] };
                    Vertices[i * 4 + 2] = new Vertex { Center = p, CornerAndColour = new float3(1, 1, t), Look = look, Along = Velocities[i] };
                    Vertices[i * 4 + 3] = new Vertex { Center = p, CornerAndColour = new float3(-1, 1, t), Look = look, Along = Velocities[i] };
                }
            }
        }
    }
}
