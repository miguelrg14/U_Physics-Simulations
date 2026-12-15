// Miguel Rodríguez Gallego
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace PhysicsSim.Fluid3D
{
    /// <summary> Draws a <see cref="GpuFluid3D"/> straight from its buffers, as shaded sphere impostors </summary>
    public sealed class ParticleRenderer3D : IDisposable
    {
        public enum ColorMode { Speed, Density }

        public float Radius = 0.06f;
        public float MaxSpeed = 4f;
        public ColorMode Mode = ColorMode.Speed;
        public Color Slow = new Color32(28, 80, 190, 255);
        public Color Mid = new Color32(60, 175, 225, 255);
        public Color Fast = new Color32(235, 248, 255, 255);

        readonly Material material;
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

        public ParticleRenderer3D()
        {
            var shader = Resources.Load<Shader>("PhysicsSim-Particles3D");
            if (shader != null) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        public void Dispose()
        {
            if (material != null) UnityEngine.Object.Destroy(material);
        }

        public void Draw(GpuFluid3D fluid, Bounds bounds)
        {
            if (material == null || fluid == null || fluid.Count == 0) return;
            properties.SetBuffer("Positions", fluid.Positions);
            properties.SetBuffer("Velocities", fluid.Velocities);
            properties.SetBuffer("Densities", fluid.Densities);
            properties.SetFloat("Radius", Radius);
            properties.SetFloat("MaxSpeed", MaxSpeed);
            properties.SetFloat("RestDensity", fluid.Settings.RestDensity);
            properties.SetInt("ColorMode", (int)Mode);
            properties.SetColor("ColorSlow", Slow);
            properties.SetColor("ColorMid", Mid);
            properties.SetColor("ColorFast", Fast);
            var parameters = new RenderParams(material)
            {
                worldBounds = bounds,
                matProps = properties,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderPrimitives(parameters, MeshTopology.Triangles, 6, fluid.Count);
        }
    }
}
