// Miguel Rodríguez Gallego
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsSim.Shared;

namespace PhysicsSim.SoftBodies
{
    /// <summary>
    ///     Soft bodies made of particle rings: jelly (shape matching), balloons (area and pressure) and blobs (both).
    /// </summary>
    [DemoScene("SB_SoftBodies")]
    public class SoftBodiesDemo : MonoBehaviour
    {
        const float TimeStep = 1f / 60f;

        static readonly Color[] KindColors =
        {
            new Color32(110, 205, 165, 255), new Color32(240, 186, 90, 255), new Color32(184, 146, 236, 255),
        };
        static readonly string[] KindLabels = { "Jelly", "Balloon", "Blob" };

        readonly SoftWorld world = new SoftWorld();
        readonly Dictionary<SoftBody, float> basePressure = new Dictionary<SoftBody, float>();
        SoftScenario scenario = SoftScenario.Playground;

        float jellyStiffness = 0.05f;
        float jellyEdgeCompliance = 1e-4f;
        float pressure = 1f;
        float blobAreaCompliance = 1e-4f;
        int spawnKind;
        bool showGoals = true;
        bool paused;
        float accumulator;
        double stepMs;

        ShapeBatch shapes;
        Camera2D camera2D;
        Camera cam;
        readonly List<Vector3> points = new List<Vector3>();

        void Awake()
        {
            shapes = new ShapeBatch();
            cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                cam.backgroundColor = new Color32(12, 14, 20, 255);
                camera2D.View = new Rect(-10f, -1f, 20f, 11f);
            }
            Load(scenario);
        }

        void OnDestroy() => shapes?.Dispose();

        void Load(SoftScenario value)
        {
            scenario = value;
            SoftScenarios.Load(world, value);
            basePressure.Clear();
            foreach (var b in world.Bodies) basePressure[b] = b.Pressure;
            accumulator = 0;
        }

        void ApplySettings()
        {
            foreach (var b in world.Bodies)
            {
                switch ((SoftKind)b.Tag)
                {
                    case SoftKind.Jelly:
                        b.ShapeStiffness = jellyStiffness;
                        b.EdgeCompliance = jellyEdgeCompliance;
                        break;
                    case SoftKind.Balloon:
                        b.Pressure = (basePressure.TryGetValue(b, out float p) ? p : 1f) * pressure;
                        break;
                    default:
                        b.AreaCompliance = blobAreaCompliance;
                        break;
                }
            }
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Load(scenario);
            ApplySettings();
            HandleMouse();

            if (paused) return;
            accumulator += Mathf.Min(Time.deltaTime, 0.1f);
            while (accumulator >= TimeStep)
            {
                accumulator -= TimeStep;
                var watch = Stopwatch.StartNew();
                world.Step(TimeStep);
                double ms = watch.Elapsed.TotalMilliseconds;
                stepMs = stepMs <= 0 ? ms : stepMs + (ms - stepMs) * 0.05;
            }
        }

        Vector2 MouseWorld()
        {
            Vector3 p = cam.ScreenToWorldPoint(LabInput.MousePosition);
            return new Vector2(p.x, p.y);
        }

        Vector2 grabOffset;

        void HandleMouse()
        {
            if (cam == null) return;
            Vector2 mouse = MouseWorld();
            if (LabInput.LeftUp) world.Grabbed = -1;
            if (world.Grabbed >= 0)
            {
                world.GrabX = mouse.x + grabOffset.x;
                world.GrabY = mouse.y + grabOffset.y;
            }
            if (LabInput.MouseOverPanel) return;

            if (LabInput.LeftDown)
            {
                // Grab the particle nearest the mouse, or the nearest particle of the body under the mouse
                int nearest = world.Nearest(mouse.x, mouse.y, 0.5f);
                if (nearest < 0)
                    foreach (var b in world.Bodies)
                        if (world.Contains(b, mouse.x, mouse.y)) nearest = world.Nearest(mouse.x, mouse.y, 3f);
                if (nearest >= 0)
                {
                    world.Grabbed = nearest;
                    grabOffset = new Vector2(world.X(nearest), world.Y(nearest)) - mouse;
                    world.GrabX = world.X(nearest);
                    world.GrabY = world.Y(nearest);
                }
            }
            if (LabInput.RightDown)
            {
                var b = SoftScenarios.Add(world, (SoftKind)spawnKind, mouse.x, mouse.y, 1.5f, Random.value);
                basePressure[b] = b.Pressure;
            }
        }

        // ------------------------------------------------------------------ drawing

        void LateUpdate()
        {
            shapes.Clear();
            float pixel = cam != null ? cam.orthographicSize * 2f / Mathf.Max(1, Screen.height) : 0.02f;

            foreach (var s in world.Statics)
            {
                points.Clear();
                for (int i = 0; i < s.X.Length; i++) points.Add(new Vector3(s.X[i], s.Y[i]));
                shapes.ConvexPolygon(points, new Color32(46, 52, 66, 255));
                shapes.Polyline(points, new Color32(80, 90, 110, 255), closed: true);
            }

            foreach (var b in world.Bodies)
            {
                var color = KindColors[b.Tag];
                var (cx, cy) = world.Center(b);

                if (showGoals && b.UseShapeMatching)
                {
                    // The rigid shape the body is being pulled back to
                    float angle = world.BestRotation(b, cx, cy);
                    points.Clear();
                    for (int k = 0; k < b.Count; k++)
                    {
                        var (gx, gy) = world.Goal(b, k, cx, cy, angle);
                        points.Add(new Vector3(gx, gy));
                    }
                    shapes.Polyline(points, new Color(1f, 1f, 1f, 0.25f), closed: true);
                }

                points.Clear();
                for (int k = 0; k < b.Count; k++) points.Add(new Vector3(world.X(b.First + k), world.Y(b.First + k)));
                shapes.StarPolygon(new Vector3(cx, cy), points, new Color(color.r * 0.45f, color.g * 0.45f, color.b * 0.45f, 0.95f));
                shapes.ThickPolyline(points, pixel * 2.5f, color);
                shapes.ThickLine(points[points.Count - 1], points[0], pixel * 2.5f, color);
            }

            if (world.Grabbed >= 0)
            {
                var p = new Vector3(world.X(world.Grabbed), world.Y(world.Grabbed));
                shapes.Disc(p, pixel * 5f, Color.white);
            }
            shapes.Render();
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Soft Bodies", "Rings of particles, XPBD in small steps");

            PanelGUI.Header("Scenario");
            var s = (SoftScenario)PanelGUI.Toolbar((int)scenario, new[] { "Playground", "Pressure", "Pit" });
            if (s != scenario) Load(s);
            world.Substeps = PanelGUI.IntSlider("Substeps (1 iteration each)", world.Substeps, 1, 40);
            world.Friction = PanelGUI.Slider("Friction", world.Friction, 0f, 1f);

            PanelGUI.Header("Jelly · shape matching");
            jellyStiffness = PanelGUI.LogSlider("Pull to rest shape per substep", jellyStiffness, 0.001f, 1f, "0.000");
            jellyEdgeCompliance = PanelGUI.LogSlider("Edge compliance (m/N)", jellyEdgeCompliance, 1e-6f, 1e-2f, "0.000000");
            showGoals = PanelGUI.Toggle("Show the matched rest shape", showGoals);

            PanelGUI.Header("Balloon · area constraint");
            pressure = PanelGUI.Slider("Pressure (× rest area)", pressure, 0.3f, 1.6f, "0.00");

            PanelGUI.Header("Blob · both, soft area");
            blobAreaCompliance = PanelGUI.LogSlider("Area compliance", blobAreaCompliance, 1e-6f, 1e-1f, "0.000000");

            PanelGUI.Header("Spawn (right click)");
            spawnKind = PanelGUI.Toolbar(spawnKind, KindLabels);

            PanelGUI.Header("Statistics");
            PanelGUI.Value("Bodies · particles", $"{world.Bodies.Count} · {world.Count}");
            PanelGUI.Value("Particle contacts", world.LastCollisionCount.ToString());
            PanelGUI.Value("Step time", $"{stepMs:0.00} ms");
            for (int kind = 0; kind < 3; kind++)
            {
                float sum = 0;
                int n = 0;
                foreach (var b in world.Bodies)
                {
                    if (b.Tag != kind) continue;
                    sum += world.Area(b) / b.RestArea;
                    n++;
                }
                if (n > 0) PanelGUI.Value($"{KindLabels[kind]} area / rest area", $"{sum / n:0.000}", KindColors[kind]);
            }

            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Load(scenario);
            GUILayout.EndHorizontal();

            PanelGUI.End();
        }
    }
}
