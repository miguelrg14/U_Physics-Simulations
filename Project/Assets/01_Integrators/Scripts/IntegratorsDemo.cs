// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsSim.Shared;

namespace PhysicsSim.Integrators
{
    /// <summary>
    ///     Four integrators step the same system side by side, one per column, with the same time step.
    ///     The panel shows how much energy each one has gained or lost, which is the clearest sign of its error.
    /// </summary>
    [DemoScene("INT_Integrators")]
    public class IntegratorsDemo : MonoBehaviour
    {
        public enum Scenario { Spring, Pendulum, Orbit }

        static readonly IntegratorKind[] Kinds = (IntegratorKind[])Enum.GetValues(typeof(IntegratorKind));

        public static Color ColorOf(IntegratorKind kind) => kind switch
        {
            IntegratorKind.ExplicitEuler => new Color32(235, 100, 90, 255),
            IntegratorKind.SemiImplicitEuler => new Color32(240, 186, 90, 255),
            IntegratorKind.VelocityVerlet => new Color32(110, 205, 165, 255),
            _ => new Color32(96, 190, 235, 255),
        };

        const float ColumnWidth = 4.4f;
        const float ColumnHeight = 6f;
        const int MaxStepsPerFrame = 4000;
        const int TrailLength = 1500;

        class Lane
        {
            public IntegratorKind Kind;
            public Integrator Integrator;
            public SimulationState State;
            public double InitialEnergy;
            public bool Enabled = true;
            public bool Diverged;
            public readonly List<Vector3> Trail = new List<Vector3>();
            public ChartSeries Energy;

            /// <summary> Energy gained (+) or lost (-) since the start, as a percentage </summary>
            public double EnergyError(IDynamicalSystem system) =>
                (State.Energy(system) - InitialEnergy) / Math.Abs(InitialEnergy) * 100.0;
        }

        Scenario scenario = Scenario.Spring;
        IDynamicalSystem system;
        readonly Lane[] lanes = new Lane[Kinds.Length];
        float timeStep = 0.05f;
        float speed = 1f;
        bool paused;
        bool equalCost;
        double accumulator;
        long ticks;

        ShapeBatch shapes;
        Camera2D camera2D;
        GUIStyle columnLabel, columnSub;
        float labelScale = -1f;

        void Awake()
        {
            shapes = new ShapeBatch();
            var cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                // Room above and below the columns for their labels
                camera2D.View = new Rect(-ColumnWidth * 2f, -ColumnHeight * 0.5f - 0.8f, ColumnWidth * 4f, ColumnHeight + 1.6f);
                cam.backgroundColor = new Color32(18, 20, 28, 255);
            }
            for (int i = 0; i < Kinds.Length; i++)
                lanes[i] = new Lane { Kind = Kinds[i], Energy = new ChartSeries(ColorOf(Kinds[i]), 600) };
            SetScenario(Scenario.Spring);
        }

        void OnDestroy() => shapes?.Dispose();

        // ------------------------------------------------------------------ simulation

        void SetScenario(Scenario value)
        {
            scenario = value;
            system = value switch
            {
                Scenario.Spring => new SpringSystem(),
                Scenario.Pendulum => new PendulumSystem(),
                _ => new OrbitSystem(),
            };
            speed = value == Scenario.Orbit ? 4f : 1f;
            Restart();
        }

        void Restart()
        {
            foreach (var lane in lanes)
            {
                lane.Integrator = new Integrator(lane.Kind, system);
                lane.State = SimulationState.Initial(system);
                lane.InitialEnergy = lane.State.Energy(system);
                lane.Diverged = false;
                lane.Trail.Clear();
                lane.Energy.Clear();
            }
            accumulator = 0;
            ticks = 0;
        }

        /// <summary> One tick of the shared clock: every lane advances by dt (RK4 by 4·dt every 4 ticks in equal-cost mode) </summary>
        void Tick()
        {
            ticks++;
            foreach (var lane in lanes)
            {
                if (!lane.Enabled || lane.Diverged) continue;
                bool rk4 = lane.Kind == IntegratorKind.RungeKutta4;
                if (equalCost && rk4 && ticks % 4 != 0) continue;
                double dt = equalCost && rk4 ? timeStep * 4.0 : timeStep;

                lane.Integrator.Step(lane.State, dt);
                if (!lane.State.IsFinite || Math.Abs(lane.EnergyError(system)) > 1e6)
                {
                    lane.Diverged = true;
                    continue;
                }
                lane.Energy.Add((float)lane.State.Time, (float)lane.EnergyError(system));
                AddTrailPoint(lane);
            }
        }

        void AddTrailPoint(Lane lane)
        {
            Vector3 p = BodyPosition(lane);
            var trail = lane.Trail;
            if (trail.Count > 0 && (trail[trail.Count - 1] - p).sqrMagnitude < 0.0004f) return;
            trail.Add(p);
            if (trail.Count > TrailLength) trail.RemoveRange(0, trail.Count - TrailLength);
        }

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Restart();
            if (LabInput.KeyDown(Key.RightArrow)) Tick();

            if (!paused)
            {
                accumulator += Time.deltaTime * speed;
                int steps = 0;
                while (accumulator >= timeStep && steps < MaxStepsPerFrame)
                {
                    Tick();
                    accumulator -= timeStep;
                    steps++;
                }
                // Too slow to keep up: drop the backlog instead of spiralling
                if (steps == MaxStepsPerFrame) accumulator = 0;
            }
        }

        // ------------------------------------------------------------------ drawing

        static Vector3 ColumnOrigin(int index) => new Vector3((index - 1.5f) * ColumnWidth, 0f, 0f);

        /// <summary> Where the moving body of a lane is drawn, in world units </summary>
        Vector3 BodyPosition(Lane lane)
        {
            Vector3 origin = ColumnOrigin(Array.IndexOf(lanes, lane));
            var x = lane.State.Position;
            switch (scenario)
            {
                case Scenario.Spring:
                    return origin + new Vector3(0f, SpringRest + (float)x[0] * SpringScale, 0f);
                case Scenario.Pendulum:
                    return origin + PendulumPivot + new Vector3(Mathf.Sin((float)x[0]), -Mathf.Cos((float)x[0])) * PendulumScale;
                default:
                    return origin + OrbitStar + new Vector3((float)x[0], (float)x[1]) * OrbitScale;
            }
        }

        const float SpringTop = 2.6f, SpringRest = -0.2f, SpringScale = 1.4f;
        static readonly Vector3 PendulumPivot = new Vector3(0f, 0.4f, 0f);
        const float PendulumScale = 1.8f;
        static readonly Vector3 OrbitStar = new Vector3(0.9f, 0f, 0f);
        const float OrbitScale = 0.6f;

        void LateUpdate()
        {
            shapes.Clear();
            var frame = new Color(1f, 1f, 1f, 0.08f);

            for (int i = 0; i < lanes.Length; i++)
            {
                var lane = lanes[i];
                Vector3 origin = ColumnOrigin(i);
                var box = new Rect(origin.x - ColumnWidth * 0.5f + 0.1f, -ColumnHeight * 0.5f, ColumnWidth - 0.2f, ColumnHeight);
                shapes.Rect(box, frame);
                if (!lane.Enabled) continue;

                Color color = ColorOf(lane.Kind);
                Color body = lane.Diverged ? new Color(color.r, color.g, color.b, 0.25f) : color;
                Vector3 p = BodyPosition(lane);
                // A body that has flown out of its column is drawn at the edge
                p.x = Mathf.Clamp(p.x, box.xMin + 0.2f, box.xMax - 0.2f);
                p.y = Mathf.Clamp(p.y, box.yMin + 0.2f, box.yMax - 0.2f);

                switch (scenario)
                {
                    case Scenario.Spring: DrawSpring(origin, p, lane, color, body); break;
                    case Scenario.Pendulum: DrawPendulum(origin, p, lane, color, body); break;
                    default: DrawOrbit(origin, p, lane, color, body); break;
                }
            }
            shapes.Render();
        }

        void DrawSpring(Vector3 origin, Vector3 mass, Lane lane, Color color, Color body)
        {
            var spring = (SpringSystem)system;
            Vector3 top = origin + new Vector3(0f, SpringTop, 0f);
            shapes.ThickLine(top + Vector3.left * 0.6f, top + Vector3.right * 0.6f, 0.06f, new Color(1f, 1f, 1f, 0.5f));

            // Zigzag coil from the ceiling to the mass
            var coil = new List<Vector3>();
            const int turns = 14;
            for (int k = 0; k <= turns * 2; k++)
            {
                float t = k / (float)(turns * 2);
                float side = k == 0 || k == turns * 2 ? 0f : (k % 2 == 0 ? -0.22f : 0.22f);
                coil.Add(Vector3.Lerp(top, mass, t) + Vector3.right * side);
            }
            shapes.ThickPolyline(coil, 0.025f, new Color(1f, 1f, 1f, 0.55f));

            // Ghost at the exact position: the gap is the error of the method
            Vector3 exact = origin + new Vector3(0f, SpringRest + (float)spring.ExactPosition(lane.State.Time) * SpringScale, 0f);
            shapes.Circle(exact, 0.32f, new Color(1f, 1f, 1f, 0.35f));
            shapes.Line(origin + new Vector3(-1.2f, SpringRest, 0f), origin + new Vector3(1.2f, SpringRest, 0f), new Color(1f, 1f, 1f, 0.12f));
            shapes.Disc(mass, 0.28f, body);
        }

        void DrawPendulum(Vector3 origin, Vector3 bob, Lane lane, Color color, Color body)
        {
            Vector3 pivot = origin + PendulumPivot;
            shapes.Circle(pivot, PendulumScale, new Color(1f, 1f, 1f, 0.06f), 64);
            shapes.Trail(lane.Trail, new Color(color.r, color.g, color.b, 0.6f));
            shapes.ThickLine(pivot, bob, 0.04f, new Color(1f, 1f, 1f, 0.6f));
            shapes.Disc(pivot, 0.07f, Color.white);
            shapes.Disc(bob, 0.22f, body);
        }

        void DrawOrbit(Vector3 origin, Vector3 planet, Lane lane, Color color, Color body)
        {
            var orbit = (OrbitSystem)system;
            Vector3 star = origin + OrbitStar;

            // Exact ellipse: periapsis on +x, centre at -c from the focus
            float a = (float)orbit.SemiMajorAxis * OrbitScale;
            float c = a * (float)orbit.Eccentricity;
            float b = Mathf.Sqrt(a * a - c * c);
            var ellipse = new List<Vector3>();
            for (int k = 0; k < 96; k++)
            {
                float angle = k * Mathf.PI * 2f / 96;
                ellipse.Add(star + new Vector3(-c + a * Mathf.Cos(angle), b * Mathf.Sin(angle), 0f));
            }
            shapes.Polyline(ellipse, new Color(1f, 1f, 1f, 0.12f), closed: true);

            shapes.Trail(lane.Trail, new Color(color.r, color.g, color.b, 0.7f));
            shapes.Disc(star, 0.16f, new Color32(255, 214, 120, 255));
            shapes.Disc(planet, 0.11f, body);
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            DrawColumnLabels();

            PanelGUI.Begin();
            PanelGUI.Title("Integrators", "Same system, same time step, four methods");

            PanelGUI.Header("System");
            var next = PanelGUI.Toolbar(scenario, new[] { "Spring", "Pendulum", "Orbit" });
            if (next != scenario) SetScenario(next);
            PanelGUI.Muted(ScenarioBlurb());

            PanelGUI.Header("Time");
            float newStep = PanelGUI.LogSlider("Time step (dt)", timeStep, 0.002f, 0.5f, "0.000 s");
            if (!Mathf.Approximately(newStep, timeStep)) { timeStep = newStep; Restart(); }
            speed = PanelGUI.LogSlider("Speed", speed, 0.1f, 20f, "0.0x");
            PanelGUI.Value("Simulated time", $"{lanes[0].State.Time:0.0} s");
            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Step (→)")) Tick();
            if (PanelGUI.Button("Restart (R)")) Restart();
            GUILayout.EndHorizontal();
            bool newEqual = PanelGUI.Toggle("Equal cost: RK4 takes one step of 4·dt every 4 ticks", equalCost);
            if (newEqual != equalCost) { equalCost = newEqual; Restart(); }

            PanelGUI.Header("Energy gained or lost");
            foreach (var lane in lanes)
            {
                GUILayout.BeginHorizontal();
                lane.Enabled = GUILayout.Toggle(lane.Enabled, Integrator.Label(lane.Kind));
                lane.Energy.Visible = lane.Enabled;
                string shown = !lane.Enabled ? "off" : lane.Diverged ? "diverged" : $"{lane.EnergyError(system):+0.000;-0.000;0.000} %";
                GUILayout.FlexibleSpace();
                GUILayout.Label(shown, new GUIStyle(GUI.skin.label) { normal = { textColor = ColorOf(lane.Kind) }, wordWrap = false });
                GUILayout.EndHorizontal();
            }
            var chart = PanelGUI.Reserve(150);
            LineChart.Draw(chart, Series(), format: "0.###'%'", caption: "energy error over time");

            PanelGUI.Header("Cost");
            foreach (var lane in lanes)
                PanelGUI.Value(Integrator.Label(lane.Kind), $"{Integrator.EvaluationsPerStep(lane.Kind)} force eval/step · {lane.State.Evaluations:N0} total");

            PanelGUI.End();
        }

        List<ChartSeries> seriesCache;

        IReadOnlyList<ChartSeries> Series()
        {
            seriesCache ??= new List<ChartSeries>();
            seriesCache.Clear();
            foreach (var lane in lanes) seriesCache.Add(lane.Energy);
            return seriesCache;
        }

        string ScenarioBlurb() => scenario switch
        {
            Scenario.Spring => "A mass on a spring. The white ring is the exact solution: the gap to it is each method's error.",
            Scenario.Pendulum => "A rigid pendulum released at 115°. The swing is non-linear, so there is no simple exact answer to compare with.",
            _ => "A planet around a star on an ellipse of eccentricity 0.5. The faint ellipse is the exact orbit.",
        };

        void DrawColumnLabels()
        {
            var cam = Camera.main;
            if (cam == null) return;
            float scale = OverlayScale.Current;
            if (columnLabel == null || !Mathf.Approximately(scale, labelScale))
            {
                labelScale = scale;
                columnLabel = new GUIStyle(GUI.skin.label)
                {
                    fontSize = OverlayScale.Font(17, scale), fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.LowerCenter, wordWrap = false,
                };
                columnSub = new GUIStyle(columnLabel) { fontSize = OverlayScale.Font(13, scale), fontStyle = FontStyle.Normal, alignment = TextAnchor.UpperCenter };
            }
            for (int i = 0; i < lanes.Length; i++)
            {
                Vector3 top = cam.WorldToScreenPoint(ColumnOrigin(i) + new Vector3(0f, ColumnHeight * 0.5f, 0f));
                var rect = new Rect(top.x - 120 * scale, Screen.height - top.y - 30 * scale, 240 * scale, 26 * scale);
                columnLabel.normal.textColor = ColorOf(lanes[i].Kind);
                GUI.Label(rect, Integrator.Label(lanes[i].Kind), columnLabel);

                Vector3 bottom = cam.WorldToScreenPoint(ColumnOrigin(i) - new Vector3(0f, ColumnHeight * 0.5f, 0f));
                var sub = new Rect(bottom.x - 120 * scale, Screen.height - bottom.y + 4 * scale, 240 * scale, 22 * scale);
                columnSub.normal.textColor = LabSkin.MutedText;
                GUI.Label(sub, lanes[i].Diverged ? "diverged" : $"energy {lanes[i].EnergyError(system):+0.00;-0.00;0.00} %", columnSub);
            }
        }
    }
}
