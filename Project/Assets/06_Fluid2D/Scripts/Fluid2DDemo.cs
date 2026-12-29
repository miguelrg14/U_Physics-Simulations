// Miguel Rodríguez Gallego
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsSim.Shared;

namespace PhysicsSim.Fluid2D
{
    /// <summary> SPH particle fluid in a box: dam breaks, drops, an obstacle, and the mouse to stir it </summary>
    [DemoScene("FL_Fluid2D")]
    public class Fluid2DDemo : MonoBehaviour
    {
        const float TimeStep = 1f / 60f;

        enum ColorMode { Speed, Density }

        readonly SphFluid fluid = new SphFluid();
        FluidScenario scenario = FluidScenario.DamBreak;
        float spacing = 0.13f;
        ColorMode colorMode = ColorMode.Speed;
        float interactionStrength = 40f;
        bool paused;
        double frameMs;
        readonly ChartSeries densitySeries = new ChartSeries(new Color32(96, 190, 235, 255), 600);
        float nextSample;

        ShapeBatch shapes;
        Water2D water;
        float smoothedFrameMs;
        Camera2D camera2D;
        Camera cam;

        static readonly Color Slow = new Color32(32, 90, 200, 255);
        static readonly Color Mid = new Color32(70, 200, 220, 255);
        static readonly Color Fast = new Color32(240, 250, 255, 255);

        void Awake()
        {
            shapes = new ShapeBatch();
            cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                cam.backgroundColor = new Color32(10, 12, 18, 255);
                camera2D.View = new Rect(fluid.MinX - 0.5f, fluid.MinY - 0.5f, fluid.MaxX - fluid.MinX + 1f, fluid.MaxY - fluid.MinY + 1f);
            }
            water = new Water2D(cam) { Tank = new Rect(fluid.MinX, fluid.MinY, fluid.MaxX - fluid.MinX, fluid.MaxY - fluid.MinY) };
            Load(scenario);
        }

        void OnDestroy()
        {
            shapes?.Dispose();
            water?.Dispose();
        }

        void Load(FluidScenario value)
        {
            scenario = value;
            FluidScenarios.Load(fluid, value, spacing);
            densitySeries.Clear();
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            float passed = Time.unscaledDeltaTime * 1000f;
            smoothedFrameMs = smoothedFrameMs <= 0 ? passed : Mathf.Lerp(smoothedFrameMs, passed, 0.05f);
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.V)) water.NextView();
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Load(scenario);

            fluid.InteractionStrength = 0f;
            if (cam != null && !LabInput.MouseOverPanel && (LabInput.LeftHeld || LabInput.RightHeld))
            {
                Vector3 p = cam.ScreenToWorldPoint(LabInput.MousePosition);
                fluid.InteractionX = p.x;
                fluid.InteractionY = p.y;
                fluid.InteractionStrength = LabInput.LeftHeld ? interactionStrength : -interactionStrength;
            }

            if (paused) return;
            var watch = Stopwatch.StartNew();
            // One fixed step per frame (substeps inside): the fluid slows down rather than spiralling when frames are slow
            fluid.Step(TimeStep);
            double ms = watch.Elapsed.TotalMilliseconds;
            frameMs = frameMs <= 0 ? ms : frameMs + (ms - frameMs) * 0.05;

            if (Time.unscaledTime >= nextSample)
            {
                nextSample = Time.unscaledTime + 0.1f;
                float sum = 0;
                for (int i = 0; i < fluid.Count; i++) sum += fluid.Density(i);
                densitySeries.Add(fluid.Time, fluid.Count > 0 ? sum / fluid.Count / fluid.RestDensity : 0f);
            }
        }

        // ------------------------------------------------------------------ drawing

        void LateUpdate()
        {
            shapes.Clear();
            var frame = new Color32(70, 80, 100, 255);
            shapes.Rect(new Rect(fluid.MinX, fluid.MinY, fluid.MaxX - fluid.MinX, fluid.MaxY - fluid.MinY), frame);
            if (fluid.ObstacleEnabled)
            {
                shapes.Disc(new Vector3(fluid.ObstacleX, fluid.ObstacleY), fluid.ObstacleRadius, new Color32(40, 46, 60, 255));
                shapes.Circle(new Vector3(fluid.ObstacleX, fluid.ObstacleY), fluid.ObstacleRadius, frame);
            }

            bool discs = water.View == WaterView.Particles || !water.Supported;
            if (!discs)
            {
                water.Prepare(fluid, spacing);
                water.Show();
            }

            float radius = spacing * 0.75f;
            for (int i = 0; discs && i < fluid.Count; i++)
            {
                Color color;
                if (colorMode == ColorMode.Speed)
                {
                    float speed = Mathf.Sqrt(fluid.VelocityX(i) * fluid.VelocityX(i) + fluid.VelocityY(i) * fluid.VelocityY(i));
                    float t = Mathf.Clamp01(speed / 6f);
                    color = t < 0.5f ? Color.Lerp(Slow, Mid, t * 2f) : Color.Lerp(Mid, Fast, t * 2f - 1f);
                }
                else
                {
                    // Blue at rest density, white when compressed, dark when stretched (surface)
                    float d = fluid.Density(i) / fluid.RestDensity;
                    color = d < 1f ? Color.Lerp(new Color32(20, 40, 90, 255), Slow, Mathf.Clamp01(d)) : Color.Lerp(Slow, Fast, Mathf.Clamp01((d - 1f) * 4f));
                }
                shapes.Disc(new Vector3(fluid.X(i), fluid.Y(i)), radius, color, 6);
            }

            if (fluid.InteractionStrength != 0)
            {
                var c = fluid.InteractionStrength > 0 ? new Color(1f, 1f, 1f, 0.5f) : new Color(1f, 0.5f, 0.4f, 0.6f);
                shapes.Circle(new Vector3(fluid.InteractionX, fluid.InteractionY), fluid.InteractionRadius, c);
            }
            shapes.Render();
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Particle Fluid 2D", "Smoothed particle hydrodynamics");

            PanelGUI.Header("Scenario");
            var s = (FluidScenario)PanelGUI.Toolbar((int)scenario, new[] { "Dam", "Two dams", "Drop", "Obstacle" });
            if (s != scenario) Load(s);
            spacing = PanelGUI.Slider("Particle spacing (on restart)", spacing, 0.09f, 0.2f, "0.000");

            PanelGUI.Header("Fluid");
            fluid.Stiffness = PanelGUI.LogSlider("Pressure stiffness", fluid.Stiffness, 20f, 2000f, "0");
            fluid.NearStiffness = PanelGUI.LogSlider("Near pressure stiffness", fluid.NearStiffness, 1f, 200f, "0.0");
            fluid.Viscosity = PanelGUI.LogSlider("Viscosity", fluid.Viscosity, 0.001f, 2f, "0.000");
            fluid.GravityY = -PanelGUI.Slider("Gravity", -fluid.GravityY, 0f, 30f, "0.0");
            fluid.Substeps = PanelGUI.IntSlider("Substeps", fluid.Substeps, 1, 8);

            PanelGUI.Header("Mouse (left pulls, right pushes)");
            interactionStrength = PanelGUI.Slider("Strength", interactionStrength, 5f, 120f, "0");
            fluid.InteractionRadius = PanelGUI.Slider("Radius", fluid.InteractionRadius, 0.5f, 4f, "0.0");

            water.Panel();
            if (water.View == WaterView.Particles) colorMode = PanelGUI.Toolbar(colorMode, new[] { "Speed", "Density" });

            PanelGUI.Header("Statistics");
            PanelGUI.Value("Particles", fluid.Count.ToString("N0"));
            PanelGUI.Value("Grid", $"{fluid.Grid.Columns} × {fluid.Grid.Rows} cells");
            if (Threads.Available) fluid.Parallel = PanelGUI.Toggle("Jobs on all cores", fluid.Parallel);
            else PanelGUI.Muted("One thread on the web");
            PanelGUI.Value("Simulation per frame", $"{frameMs:0.0} ms");
            PanelGUI.Value("Frame", $"{smoothedFrameMs:0.0} ms · {1000f / Mathf.Max(smoothedFrameMs, 0.01f):0} fps");
            LineChart.Draw(PanelGUI.Reserve(100), new[] { densitySeries }, format: "0.00'x'", caption: "mean density / rest density");

            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Load(scenario);
            GUILayout.EndHorizontal();

            PanelGUI.End();
        }
    }
}
