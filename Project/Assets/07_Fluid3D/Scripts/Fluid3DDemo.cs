// Miguel Rodríguez Gallego
using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using PhysicsSim.Shared;

namespace PhysicsSim.Fluid3D
{
    /// <summary>
    ///     SPH particles in compute shaders, drawn straight from the GPU buffers, or in Burst jobs on the CPU where there
    ///     are no compute shaders (web builds). The CPU engine runs the same scenarios in a smaller tank
    /// </summary>
    [DemoScene("FL_Fluid3D")]
    public class Fluid3DDemo : MonoBehaviour
    {
        const float TimeStep = 1f / 60f;
        const float Spacing = 0.1f;
        const int Capacity = 1 << 16;
        static readonly Vector3 MaxBox = new Vector3(10f, 6f, 5f);
        /// <summary> Length of every side on the CPU engine, against the compute one: about a fifth of the particles </summary>
        const float CpuSize = 0.57f;

        enum Scenario { Dam, TwoDams, Drop, Waves }
        enum ColorMode { Speed, Density }

        readonly Sph3DSettings settings = new Sph3DSettings { BoxX = 8f, BoxY = 5f, BoxZ = 4f };
        Fluid3DEngine fluid;
        FluidEngineKind engine;
        float size = 1f;
        Scenario scenario = Scenario.Dam;
        ColorMode colorMode = ColorMode.Speed;
        bool paused;
        float interactionStrength = 30f;
        /// <summary> -fluidPause N stops after N steps, so captures of every view show the same instant </summary>
        int steps, pauseAfter;
        float baseBoxX = 8f;
        float waveAmplitude = 0.12f, wavePeriod = 2.5f, waveTime;
        string error;

        ParticleRenderer3D particles;
        WaterRenderer water;
        ShapeBatch shapes;
        OrbitCamera orbit;
        Camera cam;

        float meanDensity, maxDensity, nextReadback, frameMs;
        double simulationMs;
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
                orbit.Yaw = -25f;
                orbit.Pitch = 28f;
            }

            particles = new ParticleRenderer3D { Radius = Spacing * 0.6f };
            engine = Fluid3DEngine.Preferred;
            // Integrated graphics run 36,000 particles below 45 fps: they start on the CPU engine (the panel switches)
            if (ScreenImage.WeakChip && Fluid3DEngine.Argument("-fluidEngine") != "compute") engine = FluidEngineKind.Cpu;
            if (!particles.CanDraw(engine))
            {
                error = "This device can run neither of the two engines of this fluid: its graphics cannot draw the particles.";
                return;
            }
            water = new WaterRenderer(cam, particles) { Spacing = Spacing };
            water.ReadArguments();
            int.TryParse(Fluid3DEngine.Argument("-fluidPause"), out pauseAfter);
            // For captures and comparisons: -fluidScenario Dam|TwoDams|Drop|Waves
            if (Enum.TryParse(Fluid3DEngine.Argument("-fluidScenario"), true, out Scenario first)) scenario = first;
            CreateEngine();
        }

        /// <summary> The chosen engine, with the tank, the mouse and the camera in its size </summary>
        void CreateEngine()
        {
            float previous = fluid?.InteractionRadius / size ?? 1f;
            fluid?.Dispose();
            water.Fluid = null;
            size = engine == FluidEngineKind.Compute ? 1f : CpuSize;
            settings.BoxY = 5f * size;
            settings.BoxZ = 4f * size;
            baseBoxX = 8f * size;
            settings.BoxX = baseBoxX;
            fluid = engine == FluidEngineKind.Compute
                ? new GpuFluid3D(settings, Capacity, MaxBox)
                : new CpuFluid3D(settings, 16000, MaxBox * size);
            fluid.InteractionRadius = previous * size;
            if (orbit != null)
            {
                orbit.Target = new Vector3(0f, 1.6f * size, 0f);
                orbit.Distance = 11.5f * size * Fluid3DEngine.Zoom;
            }
            meanDensity = maxDensity = 0;
            readbackPending = false;
            Load(scenario);
        }

        void OnDestroy()
        {
            water?.Dispose();
            fluid?.Dispose();
            shapes?.Dispose();
            particles?.Dispose();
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
            float k = size;
            switch (value)
            {
                case Scenario.Dam:
                    cpu.AddBlock(-hx, 0f, -hz, 3f * k, 3f * k, settings.BoxZ, Spacing);
                    break;
                case Scenario.TwoDams:
                {
                    // Narrower columns on the CPU, which would otherwise carry a third more particles than in the dam
                    float width = engine == FluidEngineKind.Compute ? 2f : 1f;
                    cpu.AddBlock(-hx, 0f, -hz, width, 3f * k, settings.BoxZ, Spacing);
                    cpu.AddBlock(hx - width, 0f, -hz, width, 3f * k, settings.BoxZ, Spacing, 2);
                    break;
                }
                case Scenario.Drop:
                    cpu.AddBlock(-hx, 0f, -hz, settings.BoxX, 0.7f * k, settings.BoxZ, Spacing);
                    cpu.AddBlock(-0.9f * k, 2.6f * k, -0.9f * k, 1.8f * k, 1.8f * k, 1.8f * k, Spacing, 2);
                    break;
                default:
                    cpu.AddBlock(-hx, 0f, -hz, settings.BoxX, 1.1f * k, settings.BoxZ, Spacing);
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
            if (LabInput.KeyDown(Key.V)) water.NextView();
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Load(scenario);

            fluid.InteractionStrength = 0f;
            if (cam != null && LabInput.LeftHeld && !LabInput.MouseOverPanel)
            {
                // The cursor's ray meets a plane through the middle of the fluid, facing the camera
                var ray = cam.ScreenPointToRay(LabInput.MousePosition);
                var plane = new Plane(-cam.transform.forward, new Vector3(0f, 1.2f * size, 0f));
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
            // One fixed step per frame whatever the frame took: a slow machine sees it in slow motion, never a spiral
            var watch = System.Diagnostics.Stopwatch.StartNew();
            fluid.Step(TimeStep);
            if (++steps == pauseAfter) paused = true;
            double ms = watch.Elapsed.TotalMilliseconds;
            simulationMs = simulationMs <= 0 ? ms : simulationMs + (ms - simulationMs) * 0.05;
            RequestStatistics();
        }

        void RequestStatistics()
        {
            if (readbackPending || Time.unscaledTime < nextReadback) return;
            nextReadback = Time.unscaledTime + 0.2f;
            if (fluid is CpuFluid3D local)
            {
                Measure(local.Densities.GetSubArray(0, local.Count));
                return;
            }
            readbackPending = true;
            var source = (GpuFluid3D)fluid;
            AsyncGPUReadback.Request(source.Densities, source.Count * 8, 0, request =>
            {
                readbackPending = false;
                // The engine may have been changed while the values were on their way
                if (request.hasError || this == null || fluid != source) return;
                Measure(request.GetData<float2>());
            });
        }

        void Measure(NativeArray<float2> data)
        {
            float sum = 0, max = 0;
            for (int i = 0; i < data.Length; i++)
            {
                sum += data[i].x;
                max = Mathf.Max(max, data[i].x);
            }
            meanDensity = data.Length > 0 ? sum / data.Length / settings.RestDensity : 0;
            maxDensity = max / settings.RestDensity;
            densitySeries.Add(Time.time, meanDensity);
        }

        // ------------------------------------------------------------------ drawing

        void LateUpdate()
        {
            shapes.Clear();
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

            if (fluid == null) return;
            particles.Mode = colorMode == ColorMode.Speed ? ParticleRenderer3D.ColorMode.Speed : ParticleRenderer3D.ColorMode.Density;
            particles.Prepare(fluid);
            water.Fluid = fluid;
            water.BoxMin = new Vector3(-0.5f * settings.BoxX, 0f, -0.5f * settings.BoxZ);
            water.BoxMax = new Vector3(0.5f * settings.BoxX, settings.BoxY, 0.5f * settings.BoxZ);
            water.Show();
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Particle Fluid 3D", Fluid3DEngine.Describe(engine));
            if (error != null)
            {
                PanelGUI.Text(error);
                PanelGUI.End();
                return;
            }

            PanelGUI.Value("Particles", fluid.Count.ToString("N0"));
            // The compute engine only queues the work here, so its time says nothing
            if (engine == FluidEngineKind.Cpu) PanelGUI.Value("Simulation per frame", $"{simulationMs:0.0} ms");
            PanelGUI.Value("Frame", $"{frameMs:0.0} ms · {1000f / Mathf.Max(frameMs, 0.01f):0} fps");

            if (GpuFluid3D.Supported)
            {
                PanelGUI.Header("Engine");
                var e = PanelGUI.Toolbar(engine, new[] { "Compute (GPU)", "Burst (CPU)" });
                if (e != engine && particles.CanDraw(e))
                {
                    engine = e;
                    CreateEngine();
                }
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
            fluid.InteractionRadius = PanelGUI.Slider("Radius", fluid.InteractionRadius, 0.3f * size, 2.5f * size, "0.0");

            water.Panel();
            if (water.View == WaterView.Particles) colorMode = PanelGUI.Toolbar(colorMode, new[] { "Speed", "Density" });

            PanelGUI.Header("Statistics");
            PanelGUI.Value("Grid", $"{fluid.CellCount:N0} cells");
            PanelGUI.Value("Density mean · max", $"{meanDensity:0.00}× · {maxDensity:0.00}×");
            LineChart.Draw(PanelGUI.Reserve(90), new[] { densitySeries }, format: "0.00'x'", caption: "mean density / rest density");

            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Load(scenario);
            GUILayout.EndHorizontal();

            PanelGUI.End();
        }
    }
}
