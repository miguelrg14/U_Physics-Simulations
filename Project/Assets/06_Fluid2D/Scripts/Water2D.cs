// Miguel Rodríguez Gallego
using System;
using UnityEngine;
using UnityEngine.Rendering;
using PhysicsSim.Shared;

namespace PhysicsSim.Fluid2D
{
    /// <summary>
    ///     Draws the 2D fluid as water: blobs added into a field, blurred, thresholded and lit
    ///     (Documentacion/Agua_con_shaders.md)
    /// </summary>
    public sealed class Water2D : IDisposable
    {
        enum Pass { Splat, Blur, Composite }

        static readonly string[] Names = { "Particles", "Field", "Smoothed", "Normals", "Thickness", "Water" };

        static readonly string[] About =
        {
            "The simulation as it is: one disc per particle. The eye sees balls, not a surface.",
            "Each particle adds a soft blob, bright in the middle. Where they overlap the sum is high.",
            "The sum, blurred: the bumps between neighbours go away.",
            "The field read as a height: its slope says which way the surface faces at the edge.",
            "Cut at a threshold to get the water; a wider blur says how deep inside each point is.",
            "All together: the wall bent by the normal, absorbed by depth, plus light, the surface line and foam.",
        };

        public WaterView View = WaterView.Water;
        public float Smoothing = 0.07f;
        public float Absorption = 1f;
        public bool Light = ScreenImage.WeakChip;

        public Rect Tank;

        readonly Camera camera;
        readonly ScreenImage screen = new ScreenImage();
        readonly CommandBuffer commands = new CommandBuffer { name = "Water2D" };
        readonly Material material;
        readonly Mesh mesh = new Mesh { name = "Blobs", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
        Vector3[] vertices = new Vector3[0];
        Vector2[] corners, foam;
        float norm, lastTime;
        float[] churned = new float[0];
        int count;
        RenderTexture field, smooth, spare, wide, wideSpare;

        public RenderTexture Picture { get; private set; }
        public bool Supported => material != null;

        public Water2D(Camera camera)
        {
            this.camera = camera;
            var shader = Resources.Load<Shader>("PhysicsSim-Water2D");
            if (shader != null && shader.isSupported) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            WaterPanel.ReadArguments(ref View, ref Light);
            if (Application.isPlaying) RenderPipelineManager.beginCameraRendering += OnCamera;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= OnCamera;
            commands.Release();
            screen.Dispose();
            foreach (var o in new UnityEngine.Object[] { material, mesh, field, smooth, spare, wide, wideSpare }) ScreenImage.Release(o);
            ScreenImage.Release(Picture);
        }

        public void NextView() => View = WaterPanel.Next(View);

        public void Panel() => View = WaterPanel.Draw(View, ref Smoothing, 0f, 0.2f, ref Absorption, ref Light, Names, About);

        /// <summary> Once per frame: one quad per particle </summary>
        public void Prepare(SphFluid fluid, float spacing)
        {
            count = fluid.Count;
            if (vertices.Length != count * 4)
            {
                vertices = new Vector3[count * 4];
                corners = new Vector2[count * 4];
                foam = new Vector2[count * 4];
                var triangles = new int[count * 6];
                for (int i = 0; i < count; i++)
                {
                    int v = i * 4, t = i * 6;
                    corners[v] = new Vector2(-1, -1); corners[v + 1] = new Vector2(1, -1);
                    corners[v + 2] = new Vector2(1, 1); corners[v + 3] = new Vector2(-1, 1);
                    triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                    triangles[t + 3] = v; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
                }
                mesh.Clear();
                mesh.vertices = vertices;
                mesh.uv = corners;
                mesh.triangles = triangles;
            }
            float radius = spacing * 1.5f;
            // The blob (1 - r²)³ covers π R² / 4: scaled so that particles at rest add up to 1
            norm = 4f * spacing * spacing / (Mathf.PI * radius * radius);
            // Foam is born where neighbours move differently and lasts about a second and a half
            if (churned.Length != count || fluid.Time < lastTime) churned = new float[count];
            float fade = (fluid.Time - lastTime) / 1.5f;
            lastTime = fluid.Time;
            for (int i = 0; i < count; i++)
            {
                float x = fluid.X(i), y = fluid.Y(i);
                churned[i] = Mathf.Max(churned[i] - fade, Churn(fluid, i));
                var f = new Vector2(churned[i], 0f);
                for (int k = 0; k < 4; k++)
                {
                    vertices[i * 4 + k] = new Vector3(x + corners[k].x * radius, y + corners[k].y * radius);
                    foam[i * 4 + k] = f;
                }
            }
            mesh.vertices = vertices;
            mesh.uv2 = foam;
            mesh.bounds = new Bounds(Tank.center, Tank.size + Vector2.one);
        }

        /// <summary> 0 to 1: how fast the neighbours of a particle run into it. Sliding past (walls, floor) does not count </summary>
        static float Churn(SphFluid fluid, int i)
        {
            var grid = fluid.Grid;
            if (grid.CellStart.Length == 0) return 0f;
            float x = fluid.X(i), y = fluid.Y(i), vx = fluid.VelocityX(i), vy = fluid.VelocityY(i), h = fluid.SmoothingRadius;
            float sum = 0f;
            int near = 0, cx = grid.CellX(x), cy = grid.CellY(y);
            for (int row = Mathf.Max(0, cy - 1); row <= Mathf.Min(grid.Rows - 1, cy + 1); row++)
            for (int column = Mathf.Max(0, cx - 1); column <= Mathf.Min(grid.Columns - 1, cx + 1); column++)
            {
                int cell = row * grid.Columns + column;
                for (int k = grid.CellStart[cell]; k < grid.CellStart[cell + 1]; k++)
                {
                    int j = grid.Sorted[k];
                    float dx = fluid.X(j) - x, dy = fluid.Y(j) - y;
                    if (j == i || j >= fluid.Count || dx * dx + dy * dy > h * h) continue;
                    float du = fluid.VelocityX(j) - vx, dv = fluid.VelocityY(j) - vy;
                    sum += Mathf.Max(0f, -(du * dx + dv * dy) / Mathf.Sqrt(dx * dx + dy * dy + 1e-8f));
                    near++;
                }
            }
            // Water resting on a wall or the floor jostles there: ask more of it
            var box = new Vector4(x - fluid.MinX, fluid.MaxX - x, y - fluid.MinY, fluid.MaxY - y);
            float wall = Mathf.Min(box.x, Mathf.Min(box.y, Mathf.Min(box.z, box.w)));
            float start = wall < h ? 1.1f : 0.35f;
            return near == 0 ? 0f : Mathf.Clamp01((sum / near - start) / 0.8f);
        }

        void OnCamera(ScriptableRenderContext context, Camera rendering)
        {
            if (rendering == camera && View != WaterView.Particles) Render();
        }

        /// <summary> Once per frame: puts <see cref="Picture"/> on the camera </summary>
        public void Show()
        {
            if (Supported && camera != null && View != WaterView.Particles) screen.Show(Fit(), camera);
        }

        RenderTexture Fit() => Picture = ScreenImage.Fit(Picture, camera.pixelWidth, camera.pixelHeight, RenderTextureFormat.ARGB32,
            FilterMode.Bilinear, readWrite: RenderTextureReadWrite.sRGB);

        /// <summary> Draws the whole picture now </summary>
        public void Render()
        {
            if (!Supported || camera == null || count == 0) return;
            Fit();
            int divide = Light ? 3 : 2, w = camera.pixelWidth / divide, h = camera.pixelHeight / divide;
            var format = ScreenImage.Format(RenderTextureFormat.RGHalf, RenderTextureFormat.ARGBHalf);
            field = ScreenImage.Fit(field, w, h, format);
            smooth = ScreenImage.Fit(smooth, w, h, format);
            spare = ScreenImage.Fit(spare, w, h, format);
            wide = ScreenImage.Fit(wide, w / 4, h / 4, format);
            wideSpare = ScreenImage.Fit(wideSpare, w / 4, h / 4, format);

            float half = camera.orthographicSize;
            var centre = camera.transform.position;
            // Texels per world unit, to give the blur one size in the world whatever the zoom
            float texels = h / (2f * half);

            commands.Clear();
            commands.SetGlobalFloat("_Norm", norm);
            commands.SetRenderTarget(field);
            commands.ClearRenderTarget(false, true, Color.clear);
            commands.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
            commands.DrawMesh(mesh, Matrix4x4.identity, material, 0, (int)Pass.Splat);

            float step = Smoothing * texels / 4f;
            Blur(field, spare, 1, 0, step);
            Blur(spare, smooth, 0, 1, step);
            float far = 0.6f * texels / 16f;
            Blur(smooth, wideSpare, 1, 0, far);
            Blur(wideSpare, wide, 0, 1, far);
            Blur(wide, wideSpare, 1, 0, far * 0.5f);
            Blur(wideSpare, wide, 0, 1, far * 0.5f);

            commands.SetGlobalVector("_Texel", new Vector4(1f / w, 1f / h));
            commands.SetGlobalVector("_View2", new Vector4(centre.x, centre.y, half * camera.aspect, half));
            commands.SetGlobalVector("_Tank", new Vector4(Tank.xMin, Tank.yMin, Tank.xMax, Tank.yMax));
            commands.SetGlobalFloat("_Tile", 0.8f);
            commands.SetGlobalFloat("_Absorption", Absorption);
            commands.SetGlobalInt("_Look", (int)View);
            commands.SetGlobalTexture("_FieldTex", field);
            commands.SetGlobalTexture("_SmoothTex", smooth);
            commands.SetGlobalTexture("_WideTex", wide);
            commands.Blit(null, Picture, material, (int)Pass.Composite);
            Graphics.ExecuteCommandBuffer(commands);
        }

        void Blur(RenderTexture from, RenderTexture to, float x, float y, float step)
        {
            commands.SetGlobalVector("_Texel", new Vector4(1f / to.width, 1f / to.height));
            commands.SetGlobalVector("_Axis", new Vector4(x, y));
            commands.SetGlobalFloat("_Step", step);
            commands.SetGlobalTexture("_MainTex", from);
            commands.Blit(from, to, material, (int)Pass.Blur);
        }
    }
}
