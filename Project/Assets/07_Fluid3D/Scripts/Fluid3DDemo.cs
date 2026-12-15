// Miguel Rodríguez Gallego
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using PhysicsSim.Shared;

namespace PhysicsSim.Fluid3D
{
    /// <summary> Tens of thousands of SPH particles in compute shaders, drawn straight from the GPU buffers </summary>
    [DemoScene("FL_Fluid3D")]
    public class Fluid3DDemo : MonoBehaviour
    {
        const float TimeStep = 1f / 60f;
        const float Spacing = 0.1f;
        const int Capacity = 1 << 16;
        static readonly Vector3 MaxBox = new Vector3(10f, 6f, 5f);

        enum Scenario { Dam, TwoDams, Drop, Waves }
        enum ColorMode { Speed, Density }

        readonly Sph3DSettings settings = new Sph3DSettings { BoxX = 8f, BoxY = 5f, BoxZ = 4f };
        GpuFluid3D fluid;
        Scenario scenario = Scenario.Dam;
        ColorMode colorMode = ColorMode.Speed;
        bool paused;
        float interactionStrength = 30f;
        float baseBoxX = 8f;
        float waveAmplitude = 0.12f, wavePeriod = 2.5f, waveTime;
        string error;

        Material particleMaterial;
        MaterialPropertyBlock properties;
        ShapeBatch shapes;
        OrbitCamera orbit;
        Camera cam;

        float meanDensity, maxDensity, nextReadback, frameMs;
        bool readbackPending;
        readonly ChartSeries densitySeries = new ChartSeries(new Color32(96, 190, 235, 255), 300);

        void Awake()
        {
            shapes = new ShapeBatch();
            cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false;
                cam.fieldOfView = 45f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 200f;
                cam.backgroundColor = new Color32(12, 14, 20, 255);
                if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
                orbit.Target = new Vector3(0f, 1.6f, 0f);
                orbit.Distance = 13f;
                orbit.Yaw = -25f;
                orbit.Pitch = 28f;
            }

            if (!GpuFluid3D.Supported)
            {
                error = "This device does not support compute shaders.";
                return;
            }
            var shader = Shader.Find("Hidden/PhysicsSim/Particles3D");
            if (shader == null) shader = Resources.Load<Shader>("PhysicsSim-Particles3D");
            particleMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            properties = new MaterialPropertyBlock();
            fluid = new GpuFluid3D(settings, Capacity, MaxBox);
            Load(scenario);
        }

        void OnDestroy()
        {
            fluid?.Dispose();
            shapes?.Dispose();
            if (particleMaterial != null) Destroy(particleMaterial);
        }

        void Load(Scenario value)
        {
            scenario = value;
            settings.RestDensity = Sph3DSettings.LatticeDensity(Spacing, settings.SmoothingRadius);
            settings.BoxX = baseBoxX;
            waveTime = 0;

            // Build the particles with the CPU reference's helpers, then upload them once
            var cpu = new Sph3DReference(settings, Capacity);
            float hx = 0.5f * settings.BoxX, hz = 0.5f * settings.BoxZ;
            switch (value)
            {
                case Scenario.Dam:
                    cpu.AddBlock(-hx, 0f, -hz, 3f, 3f, settings.BoxZ, Spacing);
                    break;
                case Scenario.TwoDams:
                    cpu.AddBlock(-hx, 0f, -hz, 2f, 3f, settings.BoxZ, Spacing);
                    cpu.AddBlock(hx - 2f, 0f, -hz, 2f, 3f, settings.BoxZ, Spacing, 2);
                    break;
                case Scenario.Drop:
                    cpu.AddBlock(-hx, 0f, -hz, settings.BoxX, 0.7f, settings.BoxZ, Spacing);
                    cpu.AddBlock(-0.9f, 2.6f, -0.9f, 1.8f, 1.8f, 1.8f, Spacing, 2);
                    break;
                default:
                    cpu.AddBlock(-hx, 0f, -hz, settings.BoxX, 1.1f, settings.BoxZ, Spacing);
                    break;
            }
            var p = new Vector3[cpu.Count];
            var v = new Vector3[cpu.Count];
            for (int i = 0; i < cpu.Count; i++) p[i] = new Vector3(cpu.Px[i], cpu.Py[i], cpu.Pz[i]);
            fluid.Load(p, v, cpu.Count);
            densitySeries.Clear();
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            frameMs = frameMs <= 0 ? Time.unscaledDeltaTime * 1000f : Mathf.Lerp(frameMs, Time.unscaledDeltaTime * 1000f, 0.05f);
            if (fluid == null) return;
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Load(scenario);

            fluid.InteractionStrength = 0f;
            if (cam != null && LabInput.LeftHeld && !LabInput.MouseOverPanel)
            {
                // The cursor's ray meets a plane through the middle of the fluid, facing the camera
                var ray = cam.ScreenPointToRay(LabInput.MousePosition);
                var plane = new Plane(-cam.transform.forward, new Vector3(0f, 1.2f, 0f));
                if (plane.Raycast(ray, out float distance))
                {
                    fluid.InteractionPoint = ray.GetPoint(distance);
                    fluid.InteractionStrength = LabInput.Shift ? -interactionStrength : interactionStrength;
                }
            }

            if (paused) return;
            if (scenario == Scenario.Waves)
            {
                waveTime += TimeStep;
                settings.BoxX = baseBoxX * (1f - waveAmplitude * (0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * waveTime / wavePeriod)));
            }
            fluid.Step(TimeStep);
            RequestStatistics();
        }

        void RequestStatistics()
        {
            if (readbackPending || Time.unscaledTime < nextReadback) return;
            nextReadback = Time.unscaledTime + 0.2f;
            readbackPending = true;
            int count = fluid.Count;
            float rest = settings.RestDensity;
            AsyncGPUReadback.Request(fluid.Densities, count * 8, 0, request =>
            {
                readbackPending = false;
                if (request.hasError || this == null) return;
                var data = request.GetData<Vector2>();
                float sum = 0, max = 0;
                for (int i = 0; i < data.Length; i++)
                {
                    sum += data[i].x;
                    max = Mathf.Max(max, data[i].x);
                }
                meanDensity = data.Length > 0 ? sum / data.Length / rest : 0;
                maxDensity = max / rest;
                densitySeries.Add(Time.time, meanDensity);
            });
        }

        // ------------------------------------------------------------------ drawing

        void LateUpdate()
        {
            shapes.Clear();
            DrawBox();
            if (fluid != null && fluid.InteractionStrength != 0)
            {
                var c = fluid.InteractionPoint;
                var color = fluid.InteractionStrength > 0 ? new Color(1f, 1f, 1f, 0.7f) : new Color(1f, 0.5f, 0.4f, 0.8f);
                float r = fluid.InteractionRadius;
                shapes.Line(c - Vector3.right * r, c + Vector3.right * r, color);
                shapes.Line(c - Vector3.up * r, c + Vector3.up * r, color);
                shapes.Line(c - Vector3.forward * r, c + Vector3.forward * r, color);
            }
            shapes.Render();

            if (fluid == null || fluid.Count == 0) return;
            properties.SetBuffer("Positions", fluid.Positions);
            properties.SetBuffer("Velocities", fluid.Velocities);
            properties.SetBuffer("Densities", fluid.Densities);
            properties.SetFloat("Radius", Spacing * 0.6f);
            properties.SetFloat("MaxSpeed", 4f);
            properties.SetFloat("RestDensity", settings.RestDensity);
            properties.SetInt("ColorMode", (int)colorMode);
            properties.SetColor("ColorSlow", new Color32(28, 80, 190, 255));
            properties.SetColor("ColorMid", new Color32(60, 175, 225, 255));
            properties.SetColor("ColorFast", new Color32(235, 248, 255, 255));
            var parameters = new RenderParams(particleMaterial)
            {
                worldBounds = new Bounds(new Vector3(0f, MaxBox.y * 0.5f, 0f), MaxBox * 1.2f),
                matProps = properties,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderPrimitives(parameters, MeshTopology.Triangles, 6, fluid.Count);
        }

        void DrawBox()
        {
            float hx = 0.5f * settings.BoxX, hz = 0.5f * settings.BoxZ, y = settings.BoxY;
            var color = new Color32(80, 92, 115, 255);
            var corners = new[]
            {
                new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz),
                new Vector3(-hx, y, -hz), new Vector3(hx, y, -hz), new Vector3(hx, y, hz), new Vector3(-hx, y, hz),
            };
            for (int i = 0; i < 4; i++)
            {
                shapes.Line(corners[i], corners[(i + 1) % 4], color);
                shapes.Line(corners[i + 4], corners[(i + 1) % 4 + 4], color);
                shapes.Line(corners[i], corners[i + 4], color);
            }
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Particle Fluid 3D", "SPH in compute shaders");
            if (error != null)
            {
                PanelGUI.Text(error);
                PanelGUI.End();
                return;
            }

            PanelGUI.Header("Scenario");
            var s = (Scenario)PanelGUI.Toolbar((int)scenario, new[] { "Dam", "Two dams", "Drop", "Waves" });
            if (s != scenario) Load(s);
            if (scenario == Scenario.Waves)
            {
                waveAmplitude = PanelGUI.Slider("Wall travel", waveAmplitude, 0f, 0.3f, "0%");
                wavePeriod = PanelGUI.Slider("Period (s)", wavePeriod, 0.8f, 5f, "0.0");
            }

            PanelGUI.Header("Fluid");
            settings.Stiffness = PanelGUI.LogSlider("Pressure stiffness", settings.Stiffness, 10f, 1000f, "0");
            settings.NearStiffness = PanelGUI.LogSlider("Near pressure stiffness", settings.NearStiffness, 0.5f, 50f, "0.0");
            settings.Viscosity = PanelGUI.LogSlider("Viscosity", settings.Viscosity, 0.001f, 0.5f, "0.000");
            settings.Gravity = -PanelGUI.Slider("Gravity", -settings.Gravity, 0f, 30f, "0.0");
            settings.Substeps = PanelGUI.IntSlider("Substeps", settings.Substeps, 1, 8);

            PanelGUI.Header("Mouse (left pulls, Shift + left pushes)");
            interactionStrength = PanelGUI.Slider("Strength", interactionStrength, 5f, 100f, "0");
            fluid.InteractionRadius = PanelGUI.Slider("Radius", fluid.InteractionRadius, 0.3f, 2.5f, "0.0");

            PanelGUI.Header("View");
            colorMode = PanelGUI.Toolbar(colorMode, new[] { "Speed", "Density" });

            PanelGUI.Header("Statistics");
            PanelGUI.Value("Particles", fluid.Count.ToString("N0"));
            PanelGUI.Value("Grid", $"{fluid.CellCount:N0} cells");
            PanelGUI.Value("Density mean · max", $"{meanDensity:0.00}× · {maxDensity:0.00}×");
            PanelGUI.Value("Frame", $"{frameMs:0.0} ms");
            LineChart.Draw(PanelGUI.Reserve(90), new[] { densitySeries }, format: "0.00'x'", caption: "mean density / rest density");

            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Load(scenario);
            GUILayout.EndHorizontal();

            PanelGUI.End();
        }
    }
}
