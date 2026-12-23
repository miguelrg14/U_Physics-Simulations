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
        }

        readonly Material bufferMaterial, meshMaterial;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        Mesh mesh;
        NativeArray<Vertex> vertices;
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
            Destroy(bufferMaterial);
            Destroy(meshMaterial);
            Destroy(mesh);
            if (vertices.IsCreated) vertices.Dispose();
        }

        static void Destroy(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        public void Draw(Fluid3DEngine fluid, Bounds bounds)
        {
            if (fluid == null || fluid.Count == 0) return;
            if (fluid is GpuFluid3D gpu) DrawBuffers(gpu, bounds);
            else DrawMesh((CpuFluid3D)fluid, bounds);
        }

        void SetLook()
        {
            properties.SetFloat("Radius", Radius);
            properties.SetColor("ColorSlow", Slow);
            properties.SetColor("ColorMid", Mid);
            properties.SetColor("ColorFast", Fast);
        }

        RenderParams Parameters(Material material, Bounds bounds) => new RenderParams(material)
        {
            worldBounds = bounds,
            matProps = properties,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
        };

        void DrawBuffers(GpuFluid3D fluid, Bounds bounds)
        {
            if (bufferMaterial == null) return;
            properties.SetBuffer("Positions", fluid.Positions);
            properties.SetBuffer("Velocities", fluid.Velocities);
            properties.SetBuffer("Densities", fluid.Densities);
            properties.SetFloat("MaxSpeed", MaxSpeed);
            properties.SetFloat("RestDensity", fluid.Settings.RestDensity);
            properties.SetInt("ColorMode", (int)Mode);
            SetLook();
            Graphics.RenderPrimitives(Parameters(bufferMaterial, bounds), MeshTopology.Triangles, 6, fluid.Count);
        }

        void DrawMesh(CpuFluid3D fluid, Bounds bounds)
        {
            if (meshMaterial == null) return;
            int count = fluid.Count;
            if (mesh == null || vertices.Length < count * 4) CreateMesh(fluid.Capacity);

            new QuadsJob
            {
                Count = count, ByDensity = Mode == ColorMode.Density, MaxSpeed = MaxSpeed, RestDensity = fluid.Settings.RestDensity,
                Positions = fluid.Positions, Velocities = fluid.Velocities, Densities = fluid.Densities, Vertices = vertices,
            }.Run();

            const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            mesh.SetVertexBufferData(vertices, 0, 0, count * 4, 0, flags);
            if (meshCount != count)
            {
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, count * 6), flags);
                meshCount = count;
            }
            mesh.bounds = bounds;
            SetLook();
            Graphics.RenderMesh(Parameters(meshMaterial, bounds), mesh, 0, Matrix4x4.identity);
        }

        void CreateMesh(int capacity)
        {
            Destroy(mesh);
            if (vertices.IsCreated) vertices.Dispose();
            vertices = new NativeArray<Vertex>(capacity * 4, Allocator.Persistent);
            mesh = new Mesh { name = "Particles", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(capacity * 4,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 3));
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

            public void Execute()
            {
                for (int i = 0; i < Count; i++)
                {
                    float t = ByDensity
                        ? math.saturate((Densities[i].x / RestDensity - 0.8f) / 0.4f)
                        : math.saturate(math.length(Velocities[i]) / MaxSpeed);
                    float3 p = Positions[i];
                    Vertices[i * 4] = new Vertex { Center = p, CornerAndColour = new float3(-1, -1, t) };
                    Vertices[i * 4 + 1] = new Vertex { Center = p, CornerAndColour = new float3(1, -1, t) };
                    Vertices[i * 4 + 2] = new Vertex { Center = p, CornerAndColour = new float3(1, 1, t) };
                    Vertices[i * 4 + 3] = new Vertex { Center = p, CornerAndColour = new float3(-1, 1, t) };
                }
            }
        }
    }
}
