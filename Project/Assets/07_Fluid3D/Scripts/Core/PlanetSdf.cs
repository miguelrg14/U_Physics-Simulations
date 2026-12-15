// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.Fluid3D
{
    /// <summary>
    ///     A planet as a signed distance function: a sphere whose radius changes with direction (terrain). Negative
    ///     inside the ground. The same formula is written in PhysicsSim-Fluid3D.compute; keep the two in step.
    ///     Strictly it is the radial distance to the surface, which is close to the true distance while the terrain
    ///     slopes gently; the collision only needs its sign and a good normal.
    /// </summary>
    public sealed class PlanetSdf
    {
        public float Radius = 2.5f;
        /// <summary> Terrain height scale: mountains reach about this far above the base radius </summary>
        public float Amplitude = 0.45f;

        /// <summary> Terrain height for a unit direction, within about ±Amplitude </summary>
        public float Height(float dx, float dy, float dz)
        {
            // Three products of sines at rising frequencies: continents, ranges and hills. Scaled so that 95 % of the
            // surface lies below 0.42 · Amplitude and the highest peaks reach about 0.9 · Amplitude
            float continents = MathF.Sin(2.6f * dx + 1.3f) * MathF.Sin(2.2f * dy + 0.4f) * MathF.Sin(2.8f * dz + 2.1f);
            float ranges = MathF.Sin(5.3f * dx + 4.1f * dz + 0.7f) * MathF.Cos(4.6f * dy - 1.1f);
            float hills = MathF.Sin(9.1f * dy + 7.3f * dx + 2.2f) * MathF.Sin(8.7f * dz - 1.9f);
            return Amplitude * (0.9f * continents + 0.2f * ranges + 0.075f * hills);
        }

        public float Distance(float x, float y, float z)
        {
            float r = MathF.Sqrt(x * x + y * y + z * z);
            if (r < 1e-5f) return -Radius;
            return r - (Radius + Height(x / r, y / r, z / r));
        }

        /// <summary> Outward surface normal: the gradient of the distance, by central differences </summary>
        public (float x, float y, float z) Normal(float x, float y, float z)
        {
            const float e = 1e-3f;
            float gx = Distance(x + e, y, z) - Distance(x - e, y, z);
            float gy = Distance(x, y + e, z) - Distance(x, y - e, z);
            float gz = Distance(x, y, z + e) - Distance(x, y, z - e);
            float length = MathF.Sqrt(gx * gx + gy * gy + gz * gz);
            if (length < 1e-12f) return (0f, 1f, 0f);
            return (gx / length, gy / length, gz / length);
        }
    }
}
