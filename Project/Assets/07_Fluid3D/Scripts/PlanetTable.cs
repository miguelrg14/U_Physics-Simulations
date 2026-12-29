// Miguel Rodríguez Gallego
using System;
using Unity.Collections;
using Unity.Mathematics;

namespace PhysicsSim.Fluid3D
{
    /// <summary>
    ///     <see cref="PlanetSdf"/> baked for the CPU engine, whose one thread cannot afford its sines for every particle:
    ///     the terrain height for amplitude 1 and its slopes, on the six faces of a cube around the centre. The distance
    ///     and the normal come from one bilinear reading, within 0.001 and 1 degree of the exact ones
    /// </summary>
    public struct PlanetTable : IDisposable
    {
        /// <summary> Cells along the side of a face </summary>
        const int N = 128;
        const int Row = N + 1;

        /// <summary> Height, and its slopes along the face </summary>
        NativeArray<float3> nodes;

        public PlanetTable(Allocator allocator)
        {
            nodes = new NativeArray<float3>(6 * Row * Row, allocator, NativeArrayOptions.UninitializedMemory);
            var unit = new PlanetSdf { Amplitude = 1f };
            for (int face = 0; face < 6; face++)
            for (int y = 0; y < Row; y++)
            for (int x = 0; x < Row; x++)
            {
                float u = 2f * x / N - 1, v = 2f * y / N - 1;
                const float e = 1e-3f;
                nodes[(face * Row + y) * Row + x] = new float3(Height(unit, face, u, v),
                    (Height(unit, face, u + e, v) - Height(unit, face, u - e, v)) / (2 * e),
                    (Height(unit, face, u, v + e) - Height(unit, face, u, v - e)) / (2 * e));
            }
        }

        static float Height(PlanetSdf planet, int face, float u, float v)
        {
            int k = face / 2;
            float3 d = 0;
            d[k] = face % 2 == 0 ? 1 : -1;
            d[(k + 1) % 3] = u;
            d[(k + 2) % 3] = v;
            d = math.normalize(d);
            return planet.Height(d.x, d.y, d.z);
        }

        public void Dispose()
        {
            if (nodes.IsCreated) nodes.Dispose();
        }

        /// <summary> Signed distance from p to the ground of a planet, and the outward normal there </summary>
        public float Distance(float3 p, float radius, float amplitude, out float3 normal)
        {
            normal = new float3(0, 1, 0);
            float r = math.length(p);
            if (r < 1e-5f) return -radius;
            // The face is that of the longest component; the other two, divided by it, are the place on it
            float3 a = math.abs(p);
            int k = a.x >= a.y && a.x >= a.z ? 0 : a.y >= a.z ? 1 : 2;
            int b = k == 2 ? 0 : k + 1, c = b == 2 ? 0 : b + 1;
            float inverse = 1f / a[k], u = p[b] * inverse, v = p[c] * inverse;
            float x = (u + 1) * (0.5f * N), y = (v + 1) * (0.5f * N);
            int i = math.clamp((int)x, 0, N - 1), j = math.clamp((int)y, 0, N - 1);
            x -= i;
            y -= j;
            int at = ((2 * k + (p[k] < 0 ? 1 : 0)) * Row + j) * Row + i;
            float3 node = math.lerp(math.lerp(nodes[at], nodes[at + 1], x), math.lerp(nodes[at + Row], nodes[at + Row + 1], x), y);

            // Gradient of the height in space: its slopes on the face, carried through u and v
            float hu = node.y * inverse, hv = node.z * inverse;
            float3 slope = 0;
            slope[b] = hu;
            slope[c] = hv;
            slope[k] = -(hu * u + hv * v) * math.sign(p[k]);
            normal = math.normalize(p / r - amplitude * slope);
            return r - (radius + amplitude * node.x);
        }
    }
}
