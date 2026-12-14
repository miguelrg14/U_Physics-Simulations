// Miguel Rodríguez Gallego
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsSim.Shared;

namespace PhysicsSim.NBody
{
    /// <summary>
    ///     Bodies pulling on each other. Switch between brute force and Barnes-Hut, predict orbits relative to any
    ///     body, and fling new bodies in with the mouse.
    /// </summary>
    [DemoScene("NB_Orbits")]
    public class NBodyDemo : MonoBehaviour
    {
        static readonly Color[] Palette =
        {
            new Color32(255, 214, 120, 255), new Color32(96, 190, 235, 255), new Color32(110, 205, 165, 255),
            new Color32(235, 100, 90, 255), new Color32(184, 146, 236, 255), new Color32(240, 186, 90, 255),
            new Color32(220, 225, 235, 255),
        };

        const int TrailLength = 600;
        const int MaxTrailBodies = 24;
        const int MaxStepsPerFrame = 400;

        readonly NBodySystem system = new NBodySystem();
        Scenario scenario = Scenario.SolarSystem;
        float timeStep = 0.005f;
        float speed = 2f;
        bool paused;
        int galaxyStars = 1500;
        double accumulator;

        bool predict = true;
        int predictSteps = 3000;
        int reference = -1;
        float newBodyMass = 1f;
        readonly List<List<(double x, double y)>> predicted = new List<List<(double x, double y)>>();
        readonly List<List<Vector3>> trails = new List<List<Vector3>>();

        // Statistics
        double initialEnergy;
        double energyError;
        double stepMilliseconds;
        double forceError = double.NaN;
        float nextMeasure;
        readonly ChartSeries energySeries = new ChartSeries(new Color32(96, 190, 235, 255), 600);

        // Slingshot
        bool dragging;
        Vector3 dragStart;

        ShapeBatch shapes;
        Camera2D camera2D;
        Camera cam;
        readonly List<Vector3> scratch = new List<Vector3>();

        void Awake()
        {
            shapes = new ShapeBatch();
            cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                cam.backgroundColor = new Color32(10, 12, 18, 255);
            }
            Load(Scenario.SolarSystem);
        }

        void OnDestroy() => shapes?.Dispose();

        void Load(Scenario value)
        {
            scenario = value;
            Scenarios.Load(system, value, galaxyStars);
            (timeStep, speed, predictSteps) = value switch
            {
                Scenario.SolarSystem => (0.005f, 2f, 3000),
                Scenario.FigureEight => (0.002f, 1f, 3200),
                Scenario.BinaryStar => (0.004f, 1.5f, 3000),
                _ => (0.02f, 1f, 0),
            };
            system.Method = value == Scenario.Galaxy ? ForceMethod.BarnesHut : ForceMethod.BruteForce;
            predict = value != Scenario.Galaxy;
            reference = -1;
            float size = value switch
            {
                Scenario.SolarSystem => 100f,
                Scenario.FigureEight => 3f,
                Scenario.BinaryStar => 52f,
                _ => 100f,
            };
            if (camera2D != null) camera2D.View = new Rect(-size * 0.5f, -size * 0.5f, size, size);
            ResetStatistics();
        }

        void ResetStatistics()
        {
            trails.Clear();
            energySeries.Clear();
            initialEnergy = system.TotalEnergy();
            energyError = 0;
            accumulator = 0;
            forceError = double.NaN;
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Load(scenario);
            HandleMouse();

            if (!paused)
            {
                accumulator += Time.deltaTime * speed;
                int steps = 0;
                var watch = Stopwatch.StartNew();
                while (accumulator >= timeStep && steps < MaxStepsPerFrame)
                {
                    system.Step(timeStep);
                    accumulator -= timeStep;
                    steps++;
                    // Long-running heavy scenes: stop stepping when the frame budget is spent
                    if (watch.Elapsed.TotalMilliseconds > 25) { accumulator = 0; break; }
                }
                if (steps > 0)
                {
                    stepMilliseconds = watch.Elapsed.TotalMilliseconds / steps;
                    RecordTrails();
                }
            }

            if (Time.unscaledTime >= nextMeasure)
            {
                // Energy needs every pair: measure a few times per second, not every step
                nextMeasure = Time.unscaledTime + (system.Count > 1000 ? 1f : 0.2f);
                energyError = (system.TotalEnergy() - initialEnergy) / System.Math.Abs(initialEnergy) * 100.0;
                energySeries.Add((float)system.Time, (float)energyError);
                if (system.Method == ForceMethod.BarnesHut) MeasureForceError();
            }
        }

        /// <summary> Mean relative error of Barnes-Hut against the direct sum, over a sample of bodies </summary>
        void MeasureForceError()
        {
            system.ComputeAccelerations();
            int samples = Mathf.Min(64, system.Count);
            double total = 0;
            for (int k = 0; k < samples; k++)
            {
                int i = (int)((long)k * system.Count / samples);
                var (ex, ey) = system.ExactAcceleration(i);
                double dx = system.AccelerationX(i) - ex, dy = system.AccelerationY(i) - ey;
                double exact = System.Math.Sqrt(ex * ex + ey * ey);
                if (exact > 0) total += System.Math.Sqrt(dx * dx + dy * dy) / exact;
            }
            forceError = total / samples * 100.0;
        }

        void RecordTrails()
        {
            if (system.Count > MaxTrailBodies) { trails.Clear(); return; }
            while (trails.Count < system.Count) trails.Add(new List<Vector3>());
            for (int i = 0; i < system.Count; i++)
            {
                var p = Relative(i);
                var trail = trails[i];
                if (trail.Count > 0 && (trail[trail.Count - 1] - p).sqrMagnitude < 0.0025f) continue;
                trail.Add(p);
                if (trail.Count > TrailLength) trail.RemoveAt(0);
            }
        }

        /// <summary> Position of body i, relative to the reference body when there is one </summary>
        Vector3 Relative(int i)
        {
            double x = system.PositionX(i), y = system.PositionY(i);
            if (reference >= 0)
            {
                x -= system.PositionX(reference);
                y -= system.PositionY(reference);
            }
            return new Vector3((float)x, (float)y, 0f);
        }

        Vector3 MouseWorld()
        {
            var p = cam.ScreenToWorldPoint(LabInput.MousePosition);
            p.z = 0;
            return p;
        }

        void HandleMouse()
        {
            if (cam == null) return;
            if (LabInput.MouseOverPanel && !dragging) return;
            Vector3 mouse = MouseWorld();

            // Right click: make the body under the mouse the reference frame
            if (LabInput.RightDown)
            {
                Vector3 offset = reference >= 0 ? new Vector3((float)system.PositionX(reference), (float)system.PositionY(reference)) : Vector3.zero;
                int hit = system.Nearest(mouse.x + offset.x, mouse.y + offset.y, cam.orthographicSize * 0.05f);
                SetReference(hit);
            }

            // Left drag: slingshot a new body (pull back, release)
            if (LabInput.LeftDown) { dragging = true; dragStart = mouse; }
            if (dragging && LabInput.LeftUp)
            {
                dragging = false;
                Vector3 velocity = (dragStart - mouse) * 0.5f;
                double ox = 0, oy = 0, ovx = 0, ovy = 0;
                if (reference >= 0)
                {
                    ox = system.PositionX(reference); oy = system.PositionY(reference);
                    ovx = system.VelocityX(reference); ovy = system.VelocityY(reference);
                }
                system.Add(dragStart.x + ox, dragStart.y + oy, velocity.x + ovx, velocity.y + ovy, newBodyMass);
                ResetStatistics();
            }
        }

        void SetReference(int body)
        {
            reference = body;
            trails.Clear();
        }

        // ------------------------------------------------------------------ drawing

        void LateUpdate()
        {
            shapes.Clear();
            bool many = system.Count > 200;

            if (predict && !many)
            {
                OrbitPredictor.Predict(system, timeStep, predictSteps, reference, predicted, sampleEvery: 4);
                for (int i = 0; i < system.Count && i < predicted.Count; i++)
                {
                    scratch.Clear();
                    foreach (var (x, y) in predicted[i]) scratch.Add(new Vector3((float)x, (float)y));
                    var c = ColorOf(i);
                    shapes.Polyline(scratch, new Color(c.r, c.g, c.b, 0.35f));
                }
            }

            for (int i = 0; i < trails.Count && i < system.Count; i++)
            {
                var c = ColorOf(i);
                shapes.Trail(trails[i], new Color(c.r, c.g, c.b, 0.8f));
            }

            float pixel = cam != null ? cam.orthographicSize * 2f / Mathf.Max(1, Screen.height) : 0.05f;
            for (int i = 0; i < system.Count; i++)
            {
                Vector3 p = Relative(i);
                if (many && i > 0)
                {
                    // Galaxy stars: tiny squares, coloured by speed
                    float v = Mathf.Sqrt((float)(system.VelocityX(i) * system.VelocityX(i) + system.VelocityY(i) * system.VelocityY(i)));
                    var color = Color.Lerp(new Color32(96, 150, 235, 200), new Color32(255, 230, 180, 220), Mathf.Clamp01(v / 18f));
                    float s = pixel * 1.5f;
                    shapes.FillRect(new Rect(p.x - s, p.y - s, s * 2, s * 2), color);
                    continue;
                }
                float radius = Mathf.Max(pixel * 3f, 0.08f * Mathf.Pow((float)system.Mass(i), 1f / 3f) * (scenario == Scenario.FigureEight ? 0.75f : 1f));
                shapes.Disc(p, radius, ColorOf(i));
                if (i == reference) shapes.Circle(p, radius + pixel * 6f, Color.white);
            }

            if (dragging && cam != null)
            {
                Vector3 mouse = MouseWorld();
                shapes.Disc(dragStart, pixel * 5f, Color.white);
                shapes.Line(dragStart, mouse, new Color(1f, 1f, 1f, 0.5f));
                shapes.Line(dragStart, dragStart + (dragStart - mouse), new Color(1f, 1f, 1f, 0.9f));
            }

            shapes.Render();
        }

        Color ColorOf(int i) => scenario == Scenario.FigureEight ? Palette[1 + i % 3] : Palette[i % Palette.Length];

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("N-Body Gravity", "Every body pulls on every other");

            PanelGUI.Header("Scenario");
            int s = PanelGUI.Toolbar((int)scenario, new[] { "Solar", "Figure 8", "Binary", "Galaxy" });
            if (s != (int)scenario) Load((Scenario)s);
            if (scenario == Scenario.Galaxy)
            {
                int stars = PanelGUI.IntSlider("Stars (on restart)", galaxyStars, 200, 5000);
                galaxyStars = stars / 100 * 100;
            }

            PanelGUI.Header("Forces");
            var method = (ForceMethod)PanelGUI.Toolbar((int)system.Method, new[] { "Brute force", "Barnes-Hut" });
            if (method != system.Method) { system.Method = method; system.InvalidateForces(); forceError = double.NaN; }
            if (system.Method == ForceMethod.BarnesHut)
            {
                float theta = PanelGUI.Slider("Opening angle θ", (float)system.Theta, 0f, 1.5f);
                if (!Mathf.Approximately(theta, (float)system.Theta)) { system.Theta = theta; system.InvalidateForces(); }
            }
            long brute = (long)system.Count * (system.Count - 1) / 2;
            PanelGUI.Value("Bodies", system.Count.ToString("N0"));
            PanelGUI.Value("Interactions per step", system.LastInteractions.ToString("N0"));
            PanelGUI.Value("Brute force would need", brute.ToString("N0"));
            PanelGUI.Value("Time per step", $"{stepMilliseconds:0.000} ms");
            if (system.Method == ForceMethod.BarnesHut)
                PanelGUI.Value("Force error vs. direct sum", double.IsNaN(forceError) ? "…" : $"{forceError:0.000} %");

            PanelGUI.Header("Time");
            timeStep = PanelGUI.LogSlider("Time step (dt)", timeStep, 0.0005f, 0.1f, "0.0000");
            speed = PanelGUI.LogSlider("Speed", speed, 0.1f, 20f, "0.0x");
            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Load(scenario);
            GUILayout.EndHorizontal();

            PanelGUI.Header("Orbits");
            if (system.Count <= 200)
            {
                predict = PanelGUI.Toggle("Predict orbits", predict);
                if (predict) predictSteps = PanelGUI.IntSlider("Steps ahead", predictSteps, 200, 10000);
            }
            PanelGUI.Value("Reference frame", reference < 0 ? "centre of mass" : $"body {reference}");
            if (reference >= 0 && PanelGUI.Button("Back to centre of mass")) SetReference(-1);
            PanelGUI.Muted("Right click a body to watch everything from it.");
            newBodyMass = PanelGUI.LogSlider("New body mass", newBodyMass, 0.01f, 500f, "0.00");

            PanelGUI.Header("Conservation");
            var (px, py) = system.Momentum();
            PanelGUI.Value("Energy error", $"{energyError:0.00e+0} %");
            PanelGUI.Value("Total momentum", $"{System.Math.Sqrt(px * px + py * py):0.0e+0}");
            LineChart.Draw(PanelGUI.Reserve(110), new[] { energySeries }, format: "0.0e+0'%'", caption: "energy error over time");

            PanelGUI.End();
        }
    }
}
