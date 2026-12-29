// Miguel Rodríguez Gallego
using System;
using UnityEngine;
using UnityEngine.Rendering;
using PhysicsSim.Shared;

namespace PhysicsSim.Fluid3D
{
    /// <summary>
    ///     Draws the particles of a 3D fluid as water, in screen space: a picture of the room behind, the particles'
    ///     depth and thickness, the depth smoothed, normals from it, and the shading (Documentacion/Agua_con_shaders.md).
    ///     Records a command buffer when its camera is about to render and shows the result with <see cref="ScreenImage"/>
    /// </summary>
    public sealed class WaterRenderer : IDisposable
    {
        enum Pass { Background, Smooth, Cleanup, Normals, Blur, Composite }
        enum Splat { Depth, Thickness, Column }

        public WaterView View = WaterView.Water;
        /// <summary> Radius of the smoothing, in world units </summary>
        public float Smoothing = 0.16f;
        public float Absorption = 1f;
        /// <summary> Fewer pixels and filter passes, for integrated graphics and browsers </summary>
        public bool Light = ScreenImage.WeakChip;

        /// <summary> Distance between the particles at rest: sizes their splats and normalises the thickness </summary>
        public float Spacing = 0.1f;
        /// <summary> The tank, or the whole space around the planet </summary>
        public Vector3 BoxMin, BoxMax;
        /// <summary> With a planet, its mesh is the scene behind; without, a tank on a tiled floor </summary>
        public Mesh Planet;
        public Material PlanetMaterial;
        public float PlanetRadius = 2.5f;
        public Vector3 Sun = new Vector3(0.35f, 0.75f, -0.55f);

        public Fluid3DEngine Fluid;
        readonly ParticleRenderer3D particles;
        readonly Camera camera;
        readonly ScreenImage screen = new ScreenImage();
        readonly CommandBuffer commands = new CommandBuffer { name = "Water" };
        readonly Material water, splatBuffers, splatMesh;
        RenderTexture scene, depthA, depthB, normals, thickA, thickB, column;

        public RenderTexture Picture { get; private set; }
        /// <summary> For tests: the depth as the composite reads it, and the thickness </summary>
        public RenderTexture SmoothedDepth { get; private set; }
        public RenderTexture RawDepth => depthA;
        public RenderTexture Normals => normals;
        public RenderTexture Thickness => thickA;
        /// <summary> What was subtracted from the distances in the depth textures </summary>
        public float DepthReference { get; private set; }
        public bool Supported => water != null && splatMesh != null;

        public WaterRenderer(Camera camera, ParticleRenderer3D particles)
        {
            this.camera = camera;
            this.particles = particles;
            water = Load("PhysicsSim-Water");
            splatMesh = Load("PhysicsSim-WaterSplatMesh");
            splatBuffers = Load("PhysicsSim-WaterSplatBuffers");
            if (Application.isPlaying) RenderPipelineManager.beginCameraRendering += OnCamera;
        }

        static Material Load(string name)
        {
            var shader = Resources.Load<Shader>(name);
            return shader != null && shader.isSupported ? new Material(shader) { hideFlags = HideFlags.HideAndDontSave } : null;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= OnCamera;
            commands.Release();
            screen.Dispose();
            foreach (var o in new UnityEngine.Object[] { water, splatBuffers, splatMesh, scene, depthA, depthB, normals, thickA, thickB, column })
                ScreenImage.Release(o);
            ScreenImage.Release(Picture);
        }

        public void ReadArguments() => WaterPanel.ReadArguments(ref View, ref Light);
        public void NextView() => View = WaterPanel.Next(View);
        public void Panel() => View = WaterPanel.Draw(View, ref Smoothing, 0f, 0.35f, ref Absorption, ref Light);

        void OnCamera(ScriptableRenderContext context, Camera rendering)
        {
            if (rendering == camera) Render();
        }

        /// <summary> Once per frame: puts <see cref="Picture"/> on the camera </summary>
        public void Show()
        {
            if (Supported && camera != null) screen.Show(Fit(), camera);
        }

        RenderTexture Fit() => Picture = ScreenImage.Fit(Picture, camera.pixelWidth, camera.pixelHeight, RenderTextureFormat.ARGB32,
            FilterMode.Bilinear, readWrite: RenderTextureReadWrite.sRGB);

        /// <summary> Draws the whole picture now </summary>
        public void Render()
        {
            if (!Supported || camera == null) return;
            Fit();
            int w = camera.pixelWidth, h = camera.pixelHeight;
            float scale = Light ? 0.6f : 1f;
            int dw = Mathf.Max(1, (int)(w * scale)), dh = Mathf.Max(1, (int)(h * scale));

            var colour = ScreenImage.Format(RenderTextureFormat.ARGBHalf);
            var single = ScreenImage.Format(RenderTextureFormat.RFloat, RenderTextureFormat.RHalf, RenderTextureFormat.ARGBHalf);
            // Additive blending: half floats, which every WebGL 2 with float targets can blend (32-bit ones need an extension)
            var pair = ScreenImage.Format(RenderTextureFormat.ARGBHalf);

            scene = ScreenImage.Fit(scene, w, h, colour, FilterMode.Point, 24, Planet != null ? (Light ? 2 : 4) : 1);
            depthA = ScreenImage.Fit(depthA, dw, dh, single, FilterMode.Point, 24);
            depthB = ScreenImage.Fit(depthB, dw, dh, single, FilterMode.Point, 24);
            normals = ScreenImage.Fit(normals, dw, dh, RenderTextureFormat.ARGB32);
            thickA = ScreenImage.Fit(thickA, dw / 2, dh / 2, pair);
            thickB = ScreenImage.Fit(thickB, dw / 2, dh / 2, pair);
            column = ScreenImage.Fit(column, 128, 64, pair);

            var view = camera.worldToCameraMatrix;
            var projection = camera.projectionMatrix;
            float tanY = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad), tanX = tanY * camera.aspect;
            // Distances are stored relative to the middle of the scene, where half floats are fine enough
            DepthReference = Planet != null ? camera.transform.position.magnitude : Vector3.Distance(camera.transform.position, (BoxMin + BoxMax) * 0.5f);

            commands.Clear();
            commands.SetGlobalVector("_Tan", new Vector4(tanX, tanY));
            commands.SetGlobalMatrix("_ViewToWorld", camera.cameraToWorldMatrix);
            commands.SetGlobalVector("_BoxMin", BoxMin);
            commands.SetGlobalVector("_BoxMax", BoxMax);
            commands.SetGlobalVector("_Sun", Sun.normalized);
            commands.SetGlobalFloat("_DepthRef", DepthReference);
            commands.SetGlobalFloat("_DepthSpan", Planet != null ? PlanetRadius * 1.3f : (BoxMax - BoxMin).magnitude * 0.45f);
            commands.SetGlobalFloat("_Planet", Planet != null ? 1f : 0f);
            commands.SetGlobalFloat("_PlanetRadius", PlanetRadius);
            commands.SetGlobalFloat("_Time2", Time.time);
            commands.SetGlobalFloat("_Tile", Spacing * 4.5f);
            commands.SetGlobalFloat("_Absorption", Absorption);
            commands.SetGlobalFloat("_View", (int)View);
            commands.SetGlobalFloat("_Radius", Spacing * 0.95f);
            commands.SetGlobalFloat("_ThickRadius", Spacing * 1.1f);
            // Over the planet lone particles keep nearly their size, or streams turn into strings of beads
            commands.SetGlobalFloat("_MinSize", Planet != null ? 0.95f : 0f);
            // The splats overlap: scale their chords so that a particle adds the volume of water it stands for
            commands.SetGlobalFloat("_ThickNorm", Mathf.Pow(1f / 1.1f, 3f) * 3f / (4f * Mathf.PI));

            var splat = Fluid is GpuFluid3D ? splatBuffers : splatMesh;

            // The water over the floor, seen from above: shade and caustics for the tank
            commands.SetRenderTarget(column);
            commands.ClearRenderTarget(false, true, Color.clear);
            if (Planet == null)
            {
                var size = BoxMax - BoxMin;
                var above = Matrix4x4.Scale(new Vector3(1, 1, -1)) *
                    Matrix4x4.TRS(new Vector3((BoxMin.x + BoxMax.x) * 0.5f, BoxMax.y + 1f, (BoxMin.z + BoxMax.z) * 0.5f),
                        Quaternion.Euler(90f, 0f, 0f), Vector3.one).inverse;
                commands.SetViewProjectionMatrices(above,
                    Matrix4x4.Ortho(-size.x * 0.5f, size.x * 0.5f, -size.z * 0.5f, size.z * 0.5f, 0.1f, size.y + 2f));
                particles.Record(commands, Fluid, splat, (int)Splat.Column);
            }

            // What is behind the water
            commands.SetGlobalVector("_Texel", new Vector4(1f / w, 1f / h));
            commands.SetRenderTarget(scene);
            commands.ClearRenderTarget(true, true, Color.black);
            commands.SetGlobalTexture("_ColumnTex", column);
            commands.Blit(null, scene, water, (int)Pass.Background);
            commands.SetRenderTarget(scene);
            commands.SetViewProjectionMatrices(view, projection);
            if (Planet != null) commands.DrawMesh(Planet, Matrix4x4.identity, PlanetMaterial);
            if (View == WaterView.Particles) particles.Record(commands, Fluid);
            else
            {
                commands.SetGlobalTexture("_SceneTex", scene);

                // Depth of the nearest sphere at every pixel
                commands.SetRenderTarget(depthA);
                commands.ClearRenderTarget(true, true, new Color(1e4f, 0, 0, 0));
                commands.SetViewProjectionMatrices(view, projection);
                particles.Record(commands, Fluid, splat, (int)Splat.Depth);

                // Thickness, added up, at half the size; then blurred
                commands.SetRenderTarget(thickA);
                commands.ClearRenderTarget(false, true, Color.clear);
                commands.SetViewProjectionMatrices(view, projection);
                particles.Record(commands, Fluid, splat, (int)Splat.Thickness);
                commands.SetGlobalVector("_Texel", new Vector4(1f / thickA.width, 1f / thickA.height));
                Filter(thickA, thickB, Pass.Blur, 1, 0);
                Filter(thickB, thickA, Pass.Blur, 0, 1);
                // Thin streams over the planet are smoothed harder, and their thickness once more
                if (Planet != null)
                {
                    Filter(thickA, thickB, Pass.Blur, 1, 0);
                    Filter(thickB, thickA, Pass.Blur, 0, 1);
                }
                commands.SetGlobalTexture("_ThickTex", thickA);
                commands.SetGlobalFloat("_ThinBoost", Planet != null ? 1.5f : 0f);

                SmoothedDepth = View == WaterView.Depth ? depthA : Smooth(depthA, depthB, tanY);

                commands.SetGlobalVector("_Texel", new Vector4(1f / dw, 1f / dh));
                commands.SetGlobalTexture("_DepthTex", SmoothedDepth);
                commands.Blit(null, normals, water, (int)Pass.Normals);
            }

            commands.SetGlobalTexture("_SceneTex", scene);
            commands.SetGlobalVector("_Texel", new Vector4(1f / w, 1f / h));
            commands.SetGlobalVector("_DepthTexel", new Vector4(1f / dw, 1f / dh));
            if (View == WaterView.Particles)
            {
                // Only the scene, with the tank's glass: no water textures
                commands.SetRenderTarget(depthA);
                commands.ClearRenderTarget(true, true, new Color(1e4f, 0, 0, 0));
                commands.SetGlobalTexture("_DepthTex", depthA);
                commands.SetRenderTarget(thickA);
                commands.ClearRenderTarget(false, true, Color.clear);
            }
            commands.SetGlobalTexture("_NormalTex", normals);
            commands.SetGlobalTexture("_ThickTex", thickA);
            commands.Blit(null, Picture, water, (int)Pass.Composite);
            Graphics.ExecuteCommandBuffer(commands);
        }

        void Filter(RenderTexture from, RenderTexture to, Pass pass, float x, float y)
        {
            commands.SetGlobalVector("_Axis", new Vector4(x, y));
            commands.SetGlobalTexture(pass == Pass.Blur ? "_MainTex" : "_DepthTex", from);
            commands.Blit(from, to, water, (int)pass);
        }

        /// <summary> The narrow-range filter in two directions, then the small round pass; returns where it ended </summary>
        RenderTexture Smooth(RenderTexture from, RenderTexture spare, float tanY)
        {
            SetFilter(from.width, from.height, tanY);
            var a = from;
            var b = spare;
            for (int i = 0; i < (Light ? 1 : 2); i++)
            {
                Filter(a, b, Pass.Smooth, 1, 0);
                Filter(b, a, Pass.Smooth, 0, 1);
            }
            Filter(a, b, Pass.Cleanup, 0, 0);
            return b;
        }

        void SetFilter(int width, int height, float tanY)
        {
            commands.SetGlobalVector("_Texel", new Vector4(1f / width, 1f / height));
            commands.SetGlobalFloat("_PixelsPerUnit", height / (2f * tanY));
            commands.SetGlobalFloat("_FilterRadius", Smoothing);
            commands.SetGlobalFloat("_Delta", Spacing * (Planet != null ? 2.6f : 1.6f));
            commands.SetGlobalFloat("_Mu", Spacing * 0.6f);
            commands.SetGlobalInt("_Taps", Light ? 7 : 10);
        }

        /// <summary> Runs only the smoothing on a depth texture, for tests. The result is in one of the two </summary>
        public RenderTexture SmoothNow(RenderTexture from, RenderTexture spare, float tanY, float reference)
        {
            commands.Clear();
            commands.SetGlobalFloat("_DepthRef", reference);
            commands.SetGlobalFloat("_ThinBoost", 0f);
            var result = Smooth(from, spare, tanY);
            Graphics.ExecuteCommandBuffer(commands);
            return result;
        }
    }
}
