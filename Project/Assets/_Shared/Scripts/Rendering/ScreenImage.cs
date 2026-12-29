// Miguel Rodríguez Gallego
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace PhysicsSim.Shared
{
    /// <summary> The steps of drawing particles as water, each of which can be shown on its own </summary>
    public enum WaterView { Particles, Depth, Smoothed, Normals, Thickness, Water }

    /// <summary>
    ///     A picture made with command buffers, put on one camera by a full-screen triangle that URP draws like any
    ///     object. No renderer feature, opaque texture or depth texture, so every renderer asset behaves the same
    /// </summary>
    public sealed class ScreenImage : IDisposable
    {
        readonly Material material;
        readonly Mesh triangle;

        public ScreenImage()
        {
            var shader = Resources.Load<Shader>("PhysicsSim-Present");
            if (shader != null) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            triangle = new Mesh { name = "FullScreen", hideFlags = HideFlags.HideAndDontSave };
            triangle.SetVertices(new[] { new Vector3(0, 0), new Vector3(2, 0), new Vector3(0, 2) });
            triangle.SetTriangles(new[] { 0, 1, 2 }, 0);
        }

        /// <summary> Shows the texture on this camera in this frame; call from Update or LateUpdate </summary>
        public void Show(Texture texture, Camera camera)
        {
            if (material == null || texture == null) return;
            material.SetTexture("_MainTex", texture);
            var parameters = new RenderParams(material)
            {
                camera = camera, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
                worldBounds = new Bounds(camera.transform.position, Vector3.one * 1000f),
            };
            Graphics.RenderMesh(parameters, triangle, 0, Matrix4x4.identity);
        }

        public void Dispose()
        {
            Release(material);
            Release(triangle);
        }

        public static void Release(UnityEngine.Object o)
        {
            if (o == null) return;
            if (o is RenderTexture t) t.Release();
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        /// <summary> The first of the formats this device can render to </summary>
        public static RenderTextureFormat Format(params RenderTextureFormat[] wanted)
        {
            foreach (var f in wanted)
                if (SystemInfo.SupportsRenderTextureFormat(f)) return f;
            return RenderTextureFormat.ARGB32;
        }

        /// <summary> (Re)creates a render texture when its size, format or samples change </summary>
        public static RenderTexture Fit(RenderTexture current, int width, int height, RenderTextureFormat format,
                                        FilterMode filter = FilterMode.Bilinear, int depth = 0, int samples = 1,
                                        RenderTextureReadWrite readWrite = RenderTextureReadWrite.Linear)
        {
            width = Mathf.Max(1, width);
            height = Mathf.Max(1, height);
            if (current != null && current.width == width && current.height == height && current.format == format &&
                current.antiAliasing == samples && current.IsCreated()) return current;
            Release(current);
            var texture = new RenderTexture(width, height, depth, format, readWrite)
            {
                antiAliasing = samples, filterMode = filter, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            texture.Create();
            return texture;
        }

        /// <summary> Integrated graphics and browsers get a lighter version: fewer pixels and filter passes </summary>
        public static bool WeakChip
        {
            get
            {
                if (Application.platform == RuntimePlatform.WebGLPlayer) return true;
                string name = SystemInfo.graphicsDeviceName;
                return name.Contains("Intel") && !name.Contains("Arc");
            }
        }
    }
}
