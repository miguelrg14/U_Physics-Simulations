// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;
using PhysicsSim.Shared;
using UnityEngine;
using UnityEngine.Rendering;

namespace PhysicsSim.Fluid3D.Tests
{
    /// <summary> The passes of the screen-space water, on a real graphics device (ignored under -nographics) </summary>
    public class WaterTests
    {
        static void NeedsGraphics()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device");
        }

        static Color[] Read(RenderTexture source)
        {
            var texture = new Texture2D(source.width, source.height, TextureFormat.RGBAFloat, false, true);
            var before = RenderTexture.active;
            RenderTexture.active = source;
            texture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            RenderTexture.active = before;
            var pixels = texture.GetPixels();
            UnityEngine.Object.DestroyImmediate(texture);
            return pixels;
        }

        /// <summary> One particle at the origin, seen from straight ahead </summary>
        static void OneSphere(float spacing, float fov, float distance, Action<Camera, WaterRenderer> check)
        {
            var go = new GameObject("Water test camera", typeof(Camera));
            var camera = go.GetComponent<Camera>();
            var target = new RenderTexture(256, 256, 24);
            camera.targetTexture = target;
            camera.fieldOfView = fov;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 200f;
            camera.transform.position = new Vector3(0f, 0f, -distance);
            var settings = new Sph3DSettings { BoxX = 100f, BoxY = 100f, BoxZ = 100f, BoxBottom = -50f };
            var fluid = new CpuFluid3D(settings, 1, Vector3.one);
            var particles = new ParticleRenderer3D();
            var water = new WaterRenderer(camera, particles)
            {
                Spacing = spacing, Light = false, Smoothing = 0f,
                BoxMin = Vector3.one * -50f, BoxMax = Vector3.one * 50f, Fluid = fluid,
            };
            try
            {
                fluid.Load(new[] { Vector3.zero }, new[] { Vector3.zero }, 1);
                particles.Prepare(fluid);
                water.Render();
                check(camera, water);
            }
            finally
            {
                water.Dispose();
                particles.Dispose();
                fluid.Dispose();
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void TheThicknessOfOneParticleAddsUpToTheWaterItStandsFor()
        {
            NeedsGraphics();
            OneSphere(1f, 15f, 20f, (camera, water) =>
            {
                float sum = 0;
                foreach (var c in Read(water.Thickness)) sum += c.r;
                float pixel = 2f * 20f * Mathf.Tan(7.5f * Mathf.Deg2Rad) / water.Thickness.height;
                // Spacing 1: a particle stands for a cube of side 1
                Assert.AreEqual(1f, sum * pixel * pixel, 0.03f);
            });
        }

        [Test]
        public void TheNormalsOfASphereAreThoseOfASphere()
        {
            NeedsGraphics();
            const float fov = 30f, distance = 8f;
            OneSphere(1f, fov, distance, (camera, water) =>
            {
                var normals = Read(water.Normals);
                int w = water.Normals.width, h = water.Normals.height;
                Vector3 At(float u) { var c = normals[h / 2 * w + (int)(u * w)]; return new Vector3(c.r, c.g, c.b) * 2f - Vector3.one; }
                Assert.Less(Vector3.Angle(At(0.5f), Vector3.forward), 3f, "middle");
                // Where the sphere's normal is turned 45 degrees to the right
                float side = 0.95f * Mathf.Sqrt(0.5f);
                float u = 0.5f + 0.5f * side / (distance - side) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
                Assert.Less(Vector3.Angle(At(u), new Vector3(1f, 0f, 1f)), 5f, "half way to the rim");
            });
        }

        [Test]
        public void TheSmoothingKeepsAFlatSurfaceFlatAndAStepSharp()
        {
            NeedsGraphics();
            OneSphere(0.1f, 45f, 10f, (camera, water) =>
            {
                water.Smoothing = 0.2f;
                const int size = 128;
                float tan = Mathf.Tan(22.5f * Mathf.Deg2Rad);
                float Smoothed(Func<int, float> depth, int x)
                {
                    var source = new Texture2D(size, size, TextureFormat.RFloat, false, true);
                    for (int i = 0; i < size; i++)
                    for (int j = 0; j < size; j++)
                        source.SetPixel(i, j, new Color(depth(i), 0, 0, 0));
                    source.Apply(false);
                    var a = new RenderTexture(size, size, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Point };
                    var b = new RenderTexture(a.descriptor) { filterMode = FilterMode.Point };
                    Graphics.Blit(source, a);
                    float value = Read(water.SmoothNow(a, b, tan, 10f))[size / 2 * size + x].r;
                    UnityEngine.Object.DestroyImmediate(source);
                    UnityEngine.Object.DestroyImmediate(a);
                    UnityEngine.Object.DestroyImmediate(b);
                    return value;
                }

                Assert.AreEqual(0.5f, Smoothed(_ => 0.5f, size / 2), 1e-4f, "flat");
                Assert.AreEqual(0.64f, Smoothed(i => i * 0.01f, size / 2), 1e-3f, "tilted");
                float Step(int i) => i < size / 2 ? 0f : 1f;
                Assert.AreEqual(0f, Smoothed(Step, size / 2 - 1), 0.05f, "the near side of the step");
                Assert.AreEqual(1f, Smoothed(Step, size / 2), 0.05f, "the far side of the step");
            });
        }

        /// <summary> The web runs GLES 3: every pass it uses must compile for it, though this machine draws with D3D </summary>
        [TestCase("PhysicsSim-Water")]
        [TestCase("PhysicsSim-WaterSplatMesh")]
        [TestCase("PhysicsSim-Water2D")]
        [TestCase("PhysicsSim-Present")]
        [TestCase("PhysicsSim-Planet")]
        [TestCase("PhysicsSim-Particles3DMesh")]
        public void TheShaderCompilesForTheWeb(string name)
        {
            var shader = Resources.Load<Shader>(name);
            Assert.IsNotNull(shader, name);
            var subshader = UnityEditor.ShaderUtil.GetShaderData(shader).GetSubshader(0);
            for (int i = 0; i < subshader.PassCount; i++)
            foreach (var type in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
            {
                var result = subshader.GetPass(i).CompileVariant(type, Array.Empty<string>(),
                    UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x, UnityEditor.BuildTarget.StandaloneWindows64);
                string messages = "";
                foreach (var m in result.Messages) messages += m.message + "\n";
                Assert.IsTrue(result.Success, $"{name} pass {i} {type}: {messages}");
            }
        }

        [Test]
        public void EveryViewOfTheTankRendersWithBothEngines()
        {
            NeedsGraphics();
            foreach (bool cpu in new[] { true, false })
            {
                if (!cpu && !GpuFluid3D.Supported) continue;
                Fluid3DEngine.ForceCpu = cpu;
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/07_Fluid3D/Scenes/FL_Fluid3D.unity");
                var demo = UnityEngine.Object.FindAnyObjectByType<Fluid3DDemo>();
                const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                void Call(string name) => typeof(Fluid3DDemo).GetMethod(name, hidden).Invoke(demo, null);
                try
                {
                    Call("Awake");
                    for (int i = 0; i < 3; i++) Call("Update");
                    var water = (WaterRenderer)typeof(Fluid3DDemo).GetField("water", hidden).GetValue(demo);
                    foreach (WaterView view in Enum.GetValues(typeof(WaterView)))
                    {
                        water.View = view;
                        Call("LateUpdate");
                        water.Render();
                        var pixels = Read(water.Picture);
                        int different = 0;
                        foreach (var p in pixels) if (Mathf.Abs(p.g - pixels[0].g) > 0.05f) different++;
                        Assert.Greater(different, pixels.Length / 100, $"{view}, cpu {cpu}: something to see");
                    }
                }
                finally
                {
                    Fluid3DEngine.ForceCpu = false;
                    UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
                    Call("OnDestroy");
                    UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
                }
            }
        }
    }
}
