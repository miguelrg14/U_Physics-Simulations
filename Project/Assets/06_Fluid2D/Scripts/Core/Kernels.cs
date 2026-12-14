// Miguel Rodríguez Gallego
using System;

namespace PhysicsSim.Fluid2D
{
    /// <summary>
    ///     SPH smoothing kernels in 2D, each normalised so it integrates to 1 over the disc of radius h.
    ///     A particle's density is the sum of its neighbours' kernels, so the normalisation sets the units.
    /// </summary>
    public static class Kernels
    {
        /// <summary> (h − r)² · 6 / (π h⁴): the density kernel </summary>
        public static float Spiky2(float r, float h) => r >= h ? 0f : (h - r) * (h - r) * 6f / (MathF.PI * h * h * h * h);

        public static float Spiky2Derivative(float r, float h) => r >= h ? 0f : -12f * (h - r) / (MathF.PI * h * h * h * h);

        /// <summary> (h − r)³ · 10 / (π h⁵): sharper, for the near density that keeps particles from clumping </summary>
        public static float Spiky3(float r, float h) => r >= h ? 0f : (h - r) * (h - r) * (h - r) * 10f / (MathF.PI * MathF.Pow(h, 5));

        public static float Spiky3Derivative(float r, float h) => r >= h ? 0f : -30f * (h - r) * (h - r) / (MathF.PI * MathF.Pow(h, 5));

        /// <summary> (h² − r²)³ · 4 / (π h⁸): smooth at the centre, used to blend velocities (viscosity) </summary>
        public static float Poly6(float r, float h)
        {
            if (r >= h) return 0f;
            float v = h * h - r * r;
            return v * v * v * 4f / (MathF.PI * MathF.Pow(h, 8));
        }
    }
}
