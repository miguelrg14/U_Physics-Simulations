// Miguel Rodríguez Gallego
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsSim.Shared;

namespace PhysicsSim.Cloth
{
    /// <summary>
    ///     The same cloth (or rope) three times, solved by Verlet with relaxation, PBD and XPBD. Change the iteration
    ///     count and only PBD's cloth changes how stretchy it is: XPBD's stiffness is a material property.
    /// </summary>
    [DemoScene("CL_ClothRopes")]
    public class ClothDemo : MonoBehaviour
    {
        const float TimeStep = 1f / 60f;
        const float ColumnSpacing = 7f;
        const float ColumnTop = 4f;
        const float ColumnBottom = -4.5f;

        static readonly ClothMethod[] Methods = { ClothMethod.Verlet, ClothMethod.PBD, ClothMethod.XPBD };
        static readonly Color[] MethodColors =
        {
            new Color32(220, 225, 235, 255), new Color32(240, 186, 90, 255), new Color32(96, 190, 235, 255),
        };
        static readonly string[] MethodLabels = { "Verlet + relaxation", "PBD", "XPBD" };

        readonly ClothSim[] sims = new ClothSim[3];
        readonly ChartSeries[] stretchSeries = new ChartSeries[3];
        readonly double[] stepMs = new double[3];
        ClothScenario scenario = ClothScenario.Cloth;

        int iterations = 10;
        int substeps = 1;
        float stiffness = 0.1f;
        float compliance = 0.005f;
        float wind;
        bool tearing;
        float tearRatio = 1.5f;
        bool paused;
        float accumulator;
        float nextSample;

        // Mouse
        int grabbed = -1;
        Vector2 grabOffset;
        bool draggingObstacle;
        Vector2 lastCut;
        bool cutting;

        ShapeBatch shapes;
        Camera2D camera2D;
        Camera cam;
        GUIStyle columnLabel, columnSub;
        float labelScale;

        static float ColumnX(int i) => (i - 1) * ColumnSpacing;

        void Awake()
        {
            shapes = new ShapeBatch();
            cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                cam.backgroundColor = new Color32(12, 14, 20, 255);
                camera2D.View = new Rect(-3 * ColumnSpacing * 0.5f, ColumnBottom - 0.5f, 3 * ColumnSpacing, ColumnTop - ColumnBottom + 2f);
            }
            for (int i = 0; i < 3; i++)
            {
                sims[i] = new ClothSim { Method = Methods[i] };
                stretchSeries[i] = new ChartSeries(MethodColors[i], 600);
            }
            Load(scenario);
        }

        void OnDestroy() => shapes?.Dispose();

        void Load(ClothScenario value)
        {
            scenario = value;
            for (int i = 0; i < 3; i++)
            {
                ClothScenarios.Load(sims[i], value, ColumnX(i));
                stretchSeries[i].Clear();
            }
            wind = sims[0].WindX;
            tearing = sims[0].Tearing;
            grabbed = -1;
            accumulator = 0;
        }

        void ApplySettings()
        {
            foreach (var sim in sims)
            {
                sim.Iterations = iterations;
                sim.Substeps = substeps;
                sim.Stiffness = stiffness;
                sim.Compliance = compliance;
                sim.WindX = wind;
                sim.Tearing = tearing;
                sim.TearRatio = tearRatio;
            }
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Load(scenario);
            ApplySettings();
            HandleMouse();

            if (!paused)
            {
                accumulator += Mathf.Min(Time.deltaTime, 0.1f);
                while (accumulator >= TimeStep)
                {
                    accumulator -= TimeStep;
                    for (int i = 0; i < 3; i++)
                    {
                        var watch = Stopwatch.StartNew();
                        sims[i].Step(TimeStep);
                        double ms = watch.Elapsed.TotalMilliseconds;
                        stepMs[i] = stepMs[i] <= 0 ? ms : stepMs[i] + (ms - stepMs[i]) * 0.05;
                    }
                }
            }

            if (Time.unscaledTime >= nextSample)
            {
                nextSample = Time.unscaledTime + 0.1f;
                for (int i = 0; i < 3; i++) stretchSeries[i].Add(sims[i].Time, sims[i].Stretch() * 100f);
            }
        }

        Vector2 MouseWorld()
        {
            Vector3 p = cam.ScreenToWorldPoint(LabInput.MousePosition);
            return new Vector2(p.x, p.y);
        }

        /// <summary> Column under a world x, and the position relative to that column's centre </summary>
        static int ColumnAt(float x) => Mathf.Clamp(Mathf.RoundToInt(x / ColumnSpacing) + 1, 0, 2);

        void HandleMouse()
        {
            if (cam == null) return;
            Vector2 mouse = MouseWorld();
            int column = ColumnAt(mouse.x);
            Vector2 local = mouse - new Vector2(ColumnX(column), 0f);

            if (LabInput.LeftUp)
            {
                grabbed = -1;
                draggingObstacle = false;
                foreach (var sim in sims) sim.Grabbed = -1;
            }
            if (!LabInput.RightHeld) cutting = false;

            // Every action is applied to all three columns at the same relative place, so they stay comparable
            if (grabbed >= 0)
            {
                for (int i = 0; i < 3; i++)
                {
                    sims[i].GrabX = local.x + grabOffset.x + ColumnX(i);
                    sims[i].GrabY = local.y + grabOffset.y;
                }
            }
            if (draggingObstacle)
                for (int i = 0; i < 3; i++)
                {
                    sims[i].ObstacleX = local.x + ColumnX(i);
                    sims[i].ObstacleY = local.y;
                }

            if (LabInput.MouseOverPanel) return;

            if (LabInput.LeftDown)
            {
                var sim = sims[column];
                float dx = mouse.x - sim.ObstacleX, dy = mouse.y - sim.ObstacleY;
                if (sim.ObstacleEnabled && dx * dx + dy * dy < sim.ObstacleRadius * sim.ObstacleRadius)
                {
                    draggingObstacle = true;
                }
                else
                {
                    grabbed = sim.Nearest(mouse.x, mouse.y, 0.6f);
                    if (grabbed >= 0)
                    {
                        // Grab at the particle, not at the mouse, so it does not jump
                        grabOffset = new Vector2(sim.X(grabbed), sim.Y(grabbed)) - mouse;
                        for (int i = 0; i < 3; i++)
                        {
                            sims[i].Grabbed = grabbed;
                            sims[i].GrabX = local.x + grabOffset.x + ColumnX(i);
                            sims[i].GrabY = local.y + grabOffset.y;
                        }
                    }
                }
            }

            // Right drag: a knife. Cuts every link the mouse path crosses
            if (LabInput.RightHeld)
            {
                if (cutting)
                    for (int i = 0; i < 3; i++)
                        sims[i].Cut(lastCut.x + ColumnX(i), lastCut.y, local.x + ColumnX(i), local.y);
                lastCut = local;
                cutting = true;
            }
        }

        // ------------------------------------------------------------------ drawing

        void LateUpdate()
        {
            shapes.Clear();
            float pixel = cam != null ? cam.orthographicSize * 2f / Mathf.Max(1, Screen.height) : 0.02f;
            var strained = new Color32(255, 80, 70, 255);

            for (int c = 0; c < 3; c++)
            {
                var sim = sims[c];
                if (sim.ObstacleEnabled)
                {
                    var center = new Vector3(sim.ObstacleX, sim.ObstacleY);
                    shapes.Disc(center, sim.ObstacleRadius, new Color32(40, 46, 60, 255));
                    shapes.Circle(center, sim.ObstacleRadius, new Color32(90, 100, 120, 255));
                }

                bool rope = scenario == ClothScenario.Rope;
                for (int l = 0; l < sim.LinkCount; l++)
                {
                    if (sim.IsBroken(l)) continue;
                    int a = sim.LinkA(l), b = sim.LinkB(l);
                    // Colour by strain: the method colour at rest, red at 20 % stretch
                    float strain = sim.LinkLength(l) / sim.RestLength(l) - 1f;
                    var color = Color.Lerp(MethodColors[c], strained, Mathf.Clamp01(strain / 0.2f));
                    color.a = rope ? 1f : 0.75f;
                    var pa = new Vector3(sim.X(a), sim.Y(a));
                    var pb = new Vector3(sim.X(b), sim.Y(b));
                    if (rope) shapes.ThickLine(pa, pb, pixel * 3f, color);
                    else shapes.Line(pa, pb, color);
                }

                for (int i = 0; i < sim.Count; i++)
                {
                    if (sim.IsPinned(i)) shapes.Disc(new Vector3(sim.X(i), sim.Y(i)), pixel * 5f, Color.white);
                    else if (rope && sim.Mass(i) > ClothScenarios.ParticleMass * 2f)
                        shapes.Disc(new Vector3(sim.X(i), sim.Y(i)), 0.25f, MethodColors[c]);
                }
                if (sim.Grabbed >= 0)
                    shapes.Circle(new Vector3(sim.X(sim.Grabbed), sim.Y(sim.Grabbed)), pixel * 8f, Color.white);
            }
            shapes.Render();
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            DrawColumnLabels();

            PanelGUI.Begin();
            PanelGUI.Title("Cloth & Ropes", "Constraints solved on positions");

            PanelGUI.Header("Scenario");
            var s = (ClothScenario)PanelGUI.Toolbar((int)scenario, new[] { "Cloth", "Heavy rope", "Curtain" });
            if (s != scenario) Load(s);

            PanelGUI.Header("Solver (all three)");
            iterations = PanelGUI.IntSlider("Iterations", iterations, 1, 60);
            substeps = PanelGUI.IntSlider("Substeps", substeps, 1, 30);
            PanelGUI.Muted($"Cost per frame: {iterations * substeps} passes over the links.");

            PanelGUI.Header("Stiffness");
            stiffness = PanelGUI.LogSlider("PBD stiffness k", stiffness, 0.002f, 1f, "0.000");
            compliance = PanelGUI.LogSlider("XPBD compliance α (m/N)", compliance, 0.00001f, 0.05f, "0.00000");
            PanelGUI.Muted("PBD's k is per iteration: more iterations, stiffer cloth. XPBD's α is 1 / stiffness, whatever the iterations.");

            PanelGUI.Header("Forces");
            wind = PanelGUI.Slider("Wind", wind, 0f, 20f, "0.0");
            tearing = PanelGUI.Toggle("Tearing", tearing);
            if (tearing) tearRatio = PanelGUI.Slider("Tears at stretch", tearRatio, 1.1f, 3f, "0.00x");

            PanelGUI.Header("Stretch (% over rest length)");
            for (int i = 0; i < 3; i++)
                PanelGUI.Value(MethodLabels[i], $"{sims[i].Stretch() * 100f:0.00} %   ·   {stepMs[i]:0.00} ms", MethodColors[i]);
            LineChart.Draw(PanelGUI.Reserve(110), stretchSeries, yMin: 0f, format: "0.#'%'", caption: "stretch over time");

            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Load(scenario);
            GUILayout.EndHorizontal();

            PanelGUI.End();
        }

        void DrawColumnLabels()
        {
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
            for (int i = 0; i < 3; i++)
            {
                Vector3 top = cam.WorldToScreenPoint(new Vector3(ColumnX(i), ColumnTop + 1.1f));
                var rect = new Rect(top.x - 140 * scale, Screen.height - top.y - 26 * scale, 280 * scale, 24 * scale);
                columnLabel.normal.textColor = MethodColors[i];
                GUI.Label(rect, MethodLabels[i], columnLabel);
                string detail = Methods[i] switch
                {
                    ClothMethod.Verlet => "rigid links (k = 1)",
                    ClothMethod.PBD => $"k = {stiffness:0.000}",
                    _ => $"α = {compliance:0.00000} m/N",
                };
                columnSub.normal.textColor = LabSkin.MutedText;
                GUI.Label(new Rect(rect.x, rect.yMax, rect.width, 20 * scale), detail, columnSub);
            }
        }
    }
}
