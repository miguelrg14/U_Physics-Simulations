// Miguel Rodríguez Gallego
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsSim.Shared;

namespace PhysicsSim.Smoke
{
    /// <summary> Smoke on a grid (Stable Fluids): a plume, a wind tunnel, colliding jets and free painting </summary>
    [DemoScene("SM_Smoke")]
    public class SmokeDemo : MonoBehaviour
    {
        const int GridWidth = 160, GridHeight = 90;
        const float Cell = 0.1f;
        const float TimeStep = 1f / 60f;

        enum Scenario { Plume, WindTunnel, Jets, Paint }
        enum View { Smoke, Pressure, Speed }

        SmokeGrid grid;
        TextureQuad image;
        Scenario scenario = Scenario.Plume;
        View view = View.Smoke;
        bool showVelocity;
        bool paused;
        float obstacleX = 40f, obstacleY = 45f, obstacleRadius = 8f;
        Vector2 lastMouseCell;
        bool painting;

        double projectionMs, totalMs;
        readonly ChartSeries reduction = new ChartSeries(new Color32(96, 190, 235, 255), 300);

        ShapeBatch shapes;
        Camera2D camera2D;
        Camera cam;

        void Awake()
        {
            shapes = new ShapeBatch();
            grid = new SmokeGrid(GridWidth, GridHeight, Cell);
            image = new TextureQuad(GridWidth, GridHeight, new Rect(0, 0, GridWidth * Cell, GridHeight * Cell));
            cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                cam.backgroundColor = new Color32(8, 9, 13, 255);
                camera2D.View = new Rect(-0.3f, -0.3f, GridWidth * Cell + 0.6f, GridHeight * Cell + 0.6f);
            }
            Load(scenario);
        }

        void OnDestroy()
        {
            shapes?.Dispose();
            image?.Dispose();
        }

        void Load(Scenario value)
        {
            scenario = value;
            grid.Clear();
            grid.Inflow = value == Scenario.WindTunnel ? 1.5f : 0f;
            grid.Buoyancy = value == Scenario.WindTunnel ? 0f : 4f;
            obstacleX = value == Scenario.WindTunnel ? 35f : 80f;
            obstacleY = value == Scenario.WindTunnel ? 45f : 60f;
            if (value == Scenario.WindTunnel || value == Scenario.Plume) grid.SetSolidDisc(obstacleX, obstacleY, obstacleRadius);
            reduction.Clear();
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Load(scenario);
            HandleMouse();
            if (paused) return;

            switch (scenario)
            {
                case Scenario.Plume:
                    grid.Splat(80f, 6f, 5f, 0.25f, 1.2f, 0f, 0f);
                    break;
                case Scenario.WindTunnel:
                    // Streaks of dye in the inflow show the vortex street behind the cylinder
                    for (int k = 0; k < 9; k++) grid.Splat(2f, 9f + k * 9f, 1.5f, 0.5f, 0f, 0f, 0f);
                    break;
                case Scenario.Jets:
                    grid.Splat(6f, 40f, 3f, 0.3f, 0.6f, 6f, 0.4f);
                    grid.Splat(GridWidth - 6f, 50f, 3f, 0.3f, 0.6f, -6f, -0.4f);
                    break;
            }

            var watch = Stopwatch.StartNew();
            grid.Step(TimeStep);
            totalMs = Smooth(totalMs, watch.Elapsed.TotalMilliseconds);
            projectionMs = Smooth(projectionMs, grid.ProjectionMilliseconds);

            float before = grid.DivergenceBeforeProjection, after = grid.ResidualDivergence;
            if (after > 0) reduction.Add(Time.time, before / after);
        }

        static double Smooth(double average, double sample) => average <= 0 ? sample : average + (sample - average) * 0.05;

        Vector2 MouseCell()
        {
            Vector3 p = cam.ScreenToWorldPoint(LabInput.MousePosition);
            return new Vector2(p.x / Cell, p.y / Cell);
        }

        void HandleMouse()
        {
            if (cam == null) return;
            Vector2 cell = MouseCell();
            if (!LabInput.LeftHeld && !LabInput.RightHeld) painting = false;
            if (LabInput.MouseOverPanel && !painting) return;

            if (LabInput.LeftHeld)
            {
                // Drag to stir: smoke plus a push in the drag direction
                Vector2 delta = painting ? cell - lastMouseCell : Vector2.zero;
                Vector2 push = delta * Cell / TimeStep;
                grid.Splat(cell.x, cell.y, 4f, 0.4f, 0.3f, push.x, push.y);
                painting = true;
            }
            else if (LabInput.RightHeld && (scenario == Scenario.WindTunnel || scenario == Scenario.Plume))
            {
                obstacleX = Mathf.Clamp(cell.x, obstacleRadius + 1, GridWidth - obstacleRadius - 1);
                obstacleY = Mathf.Clamp(cell.y, obstacleRadius + 1, GridHeight - obstacleRadius - 1);
                grid.SetSolidDisc(obstacleX, obstacleY, obstacleRadius);
                painting = true;
            }
            lastMouseCell = cell;
        }

        // ------------------------------------------------------------------ drawing

        void LateUpdate()
        {
            FillImage();
            image.Upload();
            image.Render();

            shapes.Clear();
            shapes.Rect(image.WorldRect, new Color32(70, 80, 100, 255));
            if (showVelocity)
            {
                var arrow = new Color(1f, 1f, 1f, 0.5f);
                for (int j = 2; j < GridHeight; j += 5)
                for (int i = 2; i < GridWidth; i += 5)
                {
                    float x = i + 0.5f, y = j + 0.5f;
                    float u = grid.SampleU(x, y), v = grid.SampleV(x, y);
                    var from = new Vector3(x * Cell, y * Cell);
                    shapes.Line(from, from + new Vector3(u, v) * 0.12f, arrow);
                }
            }
            shapes.Render();
        }

        void FillImage()
        {
            var pixels = image.Pixels;
            float pressureScale = 0;
            if (view == View.Pressure)
                foreach (float p in grid.Pressure) pressureScale = Mathf.Max(pressureScale, Mathf.Abs(p));
            pressureScale = pressureScale > 0 ? 1f / pressureScale : 0f;

            for (int j = 0; j < GridHeight; j++)
            for (int i = 0; i < GridWidth; i++)
            {
                int c = grid.Index(i, j);
                if (grid.Solid[c])
                {
                    pixels[c] = new Color32(60, 66, 80, 255);
                    continue;
                }
                switch (view)
                {
                    case View.Smoke:
                    {
                        // Smoke as pale blue-white, heat as orange glow
                        float s = Mathf.Clamp01(grid.Smoke[c]);
                        float t = Mathf.Clamp01(grid.Temperature[c] * 0.4f);
                        float r = 14 + 200 * s + 220 * t * (1 - s * 0.5f);
                        float g = 16 + 210 * s + 110 * t * (1 - s * 0.5f);
                        float b = 22 + 230 * s + 30 * t;
                        pixels[c] = new Color32((byte)Mathf.Min(255, r), (byte)Mathf.Min(255, g), (byte)Mathf.Min(255, b), 255);
                        break;
                    }
                    case View.Pressure:
                    {
                        float p = grid.Pressure[c] * pressureScale;
                        pixels[c] = p >= 0
                            ? (Color32)Color.Lerp(new Color32(14, 16, 22, 255), new Color32(240, 120, 90, 255), p)
                            : (Color32)Color.Lerp(new Color32(14, 16, 22, 255), new Color32(90, 160, 240, 255), -p);
                        break;
                    }
                    default:
                    {
                        float x = i + 0.5f, y = j + 0.5f;
                        float u = grid.SampleU(x, y), v = grid.SampleV(x, y);
                        float speed = Mathf.Clamp01(Mathf.Sqrt(u * u + v * v) / 4f);
                        pixels[c] = Color.Lerp(new Color32(14, 16, 22, 255), new Color32(110, 205, 165, 255), speed);
                        break;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Smoke", "Stable Fluids on a staggered grid");

            PanelGUI.Header("Scenario");
            var s = (Scenario)PanelGUI.Toolbar((int)scenario, new[] { "Plume", "Wind", "Jets", "Paint" });
            if (s != scenario) Load(s);

            PanelGUI.Header("Pressure projection");
            grid.Solver = PanelGUI.Toolbar(grid.Solver, new[] { "Jacobi", "Gauss-Seidel", "SOR" });
            grid.PressureIterations = PanelGUI.IntSlider("Iterations", grid.PressureIterations, 1, 200);
            if (grid.Solver == PressureSolver.SOR) grid.Overrelaxation = PanelGUI.Slider("Overrelaxation ω", grid.Overrelaxation, 1f, 1.99f, "0.00");
            PanelGUI.Value("Divergence", $"{grid.DivergenceBeforeProjection:0.000} → {grid.ResidualDivergence:0.0000}");
            LineChart.Draw(PanelGUI.Reserve(90), new[] { reduction }, yMin: 0f, format: "0'×'", caption: "divergence removed per step");

            PanelGUI.Header("Forces");
            grid.VorticityStrength = PanelGUI.Slider("Vorticity confinement", grid.VorticityStrength, 0f, 20f, "0.0");
            grid.Buoyancy = PanelGUI.Slider("Buoyancy", grid.Buoyancy, 0f, 10f, "0.0");
            grid.Dissipation = PanelGUI.Slider("Dissipation", grid.Dissipation, 0f, 1f, "0.00");
            if (scenario == Scenario.WindTunnel) grid.Inflow = PanelGUI.Slider("Wind speed (m/s)", grid.Inflow, 0.2f, 4f, "0.0");

            PanelGUI.Header("View");
            view = PanelGUI.Toolbar(view, new[] { "Smoke", "Pressure", "Speed" });
            showVelocity = PanelGUI.Toggle("Velocity arrows", showVelocity);

            PanelGUI.Header("Statistics");
            PanelGUI.Value("Grid", $"{GridWidth} × {GridHeight} cells");
            PanelGUI.Value("Step · projection", $"{totalMs:0.0} ms · {projectionMs:0.0} ms");

            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Load(scenario);
            GUILayout.EndHorizontal();

            PanelGUI.End();
        }
    }
}
