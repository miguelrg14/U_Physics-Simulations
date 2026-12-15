// Miguel Rodríguez Gallego
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace PhysicsSim.Shared
{
    /// <summary>
    ///     A CPU-filled texture shown on a rectangle in world space: for grid simulations drawn as images.
    ///     Fill <see cref="Pixels"/> (row-major, bottom row first), call <see cref="Upload"/>, then <see cref="Render"/>
    ///     every frame.
    /// </summary>
    public sealed class TextureQuad : IDisposable
    {
        static Shader shader;

        public readonly Texture2D Texture;
        public readonly Color32[] Pixels;
        public Rect WorldRect;

        readonly Mesh mesh;
        readonly Material material;

        public int Width => Texture.width;
        public int Height => Texture.height;

        public TextureQuad(int width, int height, Rect worldRect, FilterMode filter = FilterMode.Bilinear)
        {
            Texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = filter, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            Pixels = new Color32[width * height];
            WorldRect = worldRect;

            if (shader == null) shader = Resources.Load<Shader>("PhysicsSim-Texture");
            if (shader != null)
            {
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                material.SetTexture("_MainTex", Texture);
            }

            mesh = new Mesh { name = "TextureQuad", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(new[] { new Vector3(0, 0), new Vector3(1, 0), new Vector3(1, 1), new Vector3(0, 1) });
            mesh.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            mesh.bounds = new Bounds(new Vector3(0.5f, 0.5f), new Vector3(1, 1, 1));
        }

        public void Upload()
        {
            Texture.SetPixelData(Pixels, 0);
            Texture.Apply(false);
        }

        public void Render(int layer = 0)
        {
            if (material == null) return;
            var matrix = Matrix4x4.TRS(new Vector3(WorldRect.xMin, WorldRect.yMin, 0.01f), Quaternion.identity,
                                       new Vector3(WorldRect.width, WorldRect.height, 1f));
            var parameters = new RenderParams(material)
            {
                layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
                worldBounds = new Bounds(WorldRect.center, new Vector3(WorldRect.width, WorldRect.height, 1f)),
            };
            Graphics.RenderMesh(parameters, mesh, 0, matrix);
        }

        public void Dispose()
        {
            if (Texture != null) UnityEngine.Object.Destroy(Texture);
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (material != null) UnityEngine.Object.Destroy(material);
        }
    }
}
