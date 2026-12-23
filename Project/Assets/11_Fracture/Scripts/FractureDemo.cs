// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsSim.Shared;

namespace PhysicsSim.Fracture
{
    /// <summary> Brittle solids that crack: a slab, a beam, a notched plate and a bridge </summary>
    [DemoScene("FR_Fracture")]
    public class FractureDemo : MonoBehaviour
    {
        enum Look { Light, Tension, Pieces }

        static readonly string[] Names = { "Slab", "Beam", "Plate", "Bridge" };
        static readonly Rect[] Views =
        {
            new Rect(-4.2f, -0.5f, 8.4f, 5.6f), new Rect(-1.6f, -0.4f, 7.6f, 5f), new Rect(-3f, 0f, 6f, 4.6f), new Rect(-4.8f, -0.6f, 9.6f, 6.6f),
        };
        static readonly Color Steel = new Color(0.45f, 0.5f, 0.58f).linear, Fresh = new Color(1f, 0.62f, 0.2f);

        Scenario scenario = Scenario.Slab;
        Look look = Look.Light;
        int grains = 600, regularity = 1, seed = 1;
        float strength = 1f, unevenness = 0.4f, beamLength = 2.6f, notch = 0.8f, ballSpeed = 28f, ballRadius = 0.32f, speed = 1f;
        bool slowMotion, paused;

        Solid solid;
        double[] xx, yy, xy;
        float pace = 1f, launchIn, shownPace;
        double load, owed;
        double peakPull;
        readonly ChartSeries curve = new ChartSeries(new Color32(240, 170, 80, 255), 600);
        float nextPoint;

        ShapeBatch shapes;
        Camera2D camera2D;
        Camera cam;
        readonly List<Vector3> outline = new List<Vector3>();

        void Awake()
        {
            shapes = new ShapeBatch();
            cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                cam.backgroundColor = new Color32(12, 14, 20, 255);
            }
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-frScenario");
            if (at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out int chosen)) scenario = (Scenario)chosen;
            if (scenario == Scenario.Beam && at >= 0) beamLength = 3.6f;
            Load();
        }

        void OnDestroy() => shapes?.Dispose();

        void Load()
        {
            solid = Scenarios.Make(scenario, grains, regularity, unevenness, strength * 1e6, scenario == Scenario.Beam ? beamLength : notch, seed);
            xx = new double[solid.Count];
            yy = new double[solid.Count];
            xy = new double[solid.Count];
            if (camera2D != null) camera2D.View = Views[(int)scenario];
            launchIn = 1f;
            owed = peakPull = 0;
            nextPoint = 0f;
            curve.Clear();
            curve.Add(0f, 0f);
        }

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            for (int i = 0; i < 4; i++)
                if (LabInput.KeyDown(Key.Digit1 + i))
                {
                    scenario = (Scenario)i;
                    Load();
                }
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift)
            {
                seed++;
                Load();
            }
            solid.Strength = strength * 1e6;
            if (LabInput.LeftDown && !LabInput.MouseOverPanel && cam != null)
            {
                Vector2 mouse = cam.ScreenToWorldPoint(LabInput.MousePosition);
                Throw(mouse);
            }
            if (paused) return;

            if (launchIn > 0f && (launchIn -= Time.deltaTime) <= 0f)
            {
                if (scenario == Scenario.Slab) Throw(new Vector2(-1.6f, 2.3f));
                else if (scenario == Scenario.Bridge) solid.Balls.Add(Scenarios.Ball(0.25, 5.2, 0, -5, ballRadius * 1.4));
            }

            // On request, time slows down to a tenth while something is breaking: a crack crosses the slab in a few milliseconds
            bool breaking = slowMotion && solid.Time - solid.LastBreak < 0.004;
            pace = breaking ? Mathf.Min(speed, 0.1f) : Mathf.MoveTowards(pace, speed, Time.deltaTime * 2f);
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            owed += dt * pace;
            var watch = Stopwatch.StartNew();
            double before = solid.Time;
            while (owed > 0)
            {
                solid.Step();
                owed -= solid.TimeStep;
                if (watch.Elapsed.TotalMilliseconds < 12) continue;
                owed = 0; // no time for more in this frame: it goes slower rather than stutter
            }
            double ms = watch.Elapsed.TotalMilliseconds;
            load += (ms - load) * 0.05;
            shownPace = Mathf.Lerp(shownPace, (float)(solid.Time - before) / Mathf.Max(1e-4f, Time.deltaTime), 0.1f);
            Record();
            solid.Balls.RemoveAll(b => Math.Abs(b.X) > 30);
        }

        void Throw(Vector2 target)
        {
            // From the left edge of the view, aimed so that it passes through the point in spite of gravity
            float x = Views[(int)scenario].xMin - 0.6f;
            float time = Mathf.Max(0.02f, (target.x - x) / ballSpeed), rise = 0.5f * (float)-solid.GravityY * time;
            if (solid.Balls.Count > 7) solid.Balls.RemoveAt(0);
            solid.Balls.Add(Scenarios.Ball(x, Mathf.Max(ballRadius, target.y), ballSpeed, rise, ballRadius));
        }

        double Pull => solid.PullForce / Scenarios.PlateWidth;

        void Record()
        {
            if (scenario == Scenario.Plate)
            {
                peakPull = Math.Max(peakPull, Pull);
                float stretch = (float)(2 * Scenarios.PullSpeed * solid.Time * 1000);
                if (stretch < nextPoint) return;
                nextPoint = stretch + 0.15f;
                curve.Add(stretch, Mathf.Max(0f, (float)Pull / 1e6f));
            }
            else if (solid.Time >= nextPoint)
            {
                nextPoint = (float)solid.Time + (solid.Time - solid.LastBreak < 0.01 ? 0.0005f : 0.01f);
                curve.Add((float)solid.Time, (float)solid.CrackLength);
            }
        }

        // ------------------------------------------------------------------ drawing

        /// <summary>
        ///     What a transparent model shows between crossed polarisers: each colour of the light goes dark whenever
        ///     the difference of the main stresses delays it by a whole wave.
        /// </summary>
        static Color Fringes(float order)
        {
            float Wave(float ratio)
            {
                float s = Mathf.Sin(Mathf.PI * order * ratio);
                return s * s;
            }
            // High orders of white light overlap into pale pinks and greens
            float fade = Mathf.Exp(-order * 0.25f);
            Color c = new Color(Wave(0.85f), Wave(1f), Wave(1.22f));
            return (Color.Lerp(new Color(0.5f, 0.5f, 0.52f), c, fade) * 0.82f + new Color(0.09f, 0.1f, 0.13f)).linear;
        }

        static Color Heat(float t) => t < 0f
            ? Color.Lerp(new Color(0.09f, 0.1f, 0.13f), new Color(0.08f, 0.3f, 0.75f), Mathf.Clamp01(-t))
            : Color.Lerp(Color.Lerp(new Color(0.09f, 0.1f, 0.13f), new Color(0.85f, 0.25f, 0.08f), Mathf.Clamp01(t * 1.6f)), new Color(1f, 0.85f, 0.35f), Mathf.Clamp01(t * 1.6f - 0.8f));

        Color ColorOf(int i)
        {
            if (look == Look.Pieces)
            {
                var c = Color.HSVToRGB(Mathf.Repeat(solid.Piece[i] * 0.381966f + 0.55f, 1f), 0.5f, 0.8f).linear;
                return c;
            }
            float mean = (float)(xx[i] + yy[i]) / 2f, half = Mathf.Sqrt((float)((xx[i] - yy[i]) * (xx[i] - yy[i]) / 4 + xy[i] * xy[i]));
            float limit = strength * 1e6f;
            if (look == Look.Light) return Fringes(2f * half / limit * (scenario == Scenario.Plate ? 5f : 2.2f));
            float most = (mean + half) / limit, least = (mean - half) / limit;
            return Heat(most > 0.02f ? most : least * 0.5f).linear;
        }

        void LateUpdate()
        {
            shapes.Clear();
            solid.Stress(xx, yy, xy);
            if (scenario != Scenario.Plate)
            {
                shapes.FillRect(new Rect(-40f, -8f, 80f, 8f), new Color(0.075f, 0.085f, 0.11f).linear);
                shapes.ThickLine(new Vector2(-40f, 0f), new Vector2(40f, 0f), 0.02f, new Color(0.3f, 0.34f, 0.42f).linear);
            }
            for (int i = 0; i < solid.Count; i++)
            {
                outline.Clear();
                for (int k = 0; k < solid.Outline[i].X.Length; k++)
                {
                    var (x, y) = solid.Corner(i, k);
                    outline.Add(new Vector3((float)x, (float)y));
                }
                var color = ColorOf(i);
                if (solid.Held[i]) color = Color.Lerp(color, Steel, 0.65f);
                shapes.ConvexPolygon(outline, color);
            }

            foreach (var bond in solid.Bonds)
            {
                if (!bond.Broken) continue;
                float age = (float)(solid.Time - bond.BrokenAt);
                var g = solid.Outline[bond.A];
                var (ax, ay) = solid.Corner(bond.A, bond.Side);
                var (bx, by) = solid.Corner(bond.A, (bond.Side + 1) % g.X.Length);
                float glow = Mathf.Exp(-age / 0.004f);
                var color = Color.Lerp(new Color(0.01f, 0.01f, 0.015f), Fresh, glow);
                shapes.ThickLine(new Vector2((float)ax, (float)ay), new Vector2((float)bx, (float)by), 0.014f + 0.03f * glow, color);
            }

            foreach (var ball in solid.Balls)
            {
                var at = new Vector2((float)ball.X, (float)ball.Y);
                float r = (float)ball.Radius;
                shapes.Disc(at, r, Steel * 0.7f, 48);
                shapes.Disc(at + new Vector2(-0.06f, 0.08f) * r * 2f, r * 0.8f, Steel, 48);
                shapes.Disc(at + new Vector2(-0.16f, 0.2f) * r * 2f, r * 0.22f, Color.Lerp(Steel, Color.white, 0.6f), 24);
                float a = (float)ball.Angle;
                shapes.Disc(at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 0.7f, r * 0.08f, Steel * 0.3f, 16);
            }
            if (scenario == Scenario.Plate)
            {
                Arrow(new Vector2(0f, 4.12f), Vector2.up);
                Arrow(new Vector2(0f, 0.48f), Vector2.down);
            }
            shapes.Render();
        }

        void Arrow(Vector2 from, Vector2 way)
        {
            var side = new Vector2(-way.y, way.x);
            var tip = from + way * 0.3f;
            var color = new Color(0.9f, 0.6f, 0.2f).linear;
            shapes.ThickLine(from, tip, 0.05f, color);
            shapes.ThickLine(tip, tip - way * 0.13f + side * 0.12f, 0.05f, color);
            shapes.ThickLine(tip, tip - way * 0.13f - side * 0.12f, 0.05f, color);
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Fracture", "Grains, the glue between them, and how a crack finds its way");
            int chosen = PanelGUI.Toolbar((int)scenario, Names);
            bool again = chosen != (int)scenario;
            scenario = (Scenario)chosen;

            PanelGUI.Header("Material");
            strength = PanelGUI.LogSlider("Strength", strength, 0.2f, 5f, "0.00 MPa");
            float uneven = PanelGUI.Slider("Uneven glue", unevenness, 0f, 0.9f, "± 0 %");
            int count = Mathf.RoundToInt(PanelGUI.IntSlider("Grains", grains, 150, 1200) / 50f) * 50;
            int regular = PanelGUI.IntSlider("Regular grains", regularity, 0, 5);
            float length = beamLength, cut = notch;
            if (scenario == Scenario.Beam) length = PanelGUI.Slider("Length", beamLength, 1f, 4.5f, "0.00 m");
            if (scenario == Scenario.Plate) cut = PanelGUI.Slider("Cut", notch, 0f, 1.5f, "0.00 m");
            again |= uneven != unevenness || count != grains || regular != regularity || length != beamLength || cut != notch;
            (unevenness, grains, regularity, beamLength, notch) = (uneven, count, regular, length, cut);

            PanelGUI.Header("Ball (click to throw)");
            ballSpeed = PanelGUI.Slider("Speed", ballSpeed, 5f, 60f, "0 m/s");
            ballRadius = PanelGUI.Slider("Radius", ballRadius, 0.1f, 0.5f, "0.00 m");

            PanelGUI.Header("Look");
            look = PanelGUI.Toolbar(look, new[] { "Polarised", "Tension", "Pieces" });
            speed = PanelGUI.Slider("Time", speed, 0.05f, 1f, "0 %");
            slowMotion = PanelGUI.Toggle("Slow motion while it cracks", slowMotion);

            PanelGUI.Header("Results");
            PanelGUI.Value("Time now runs at", $"{shownPace * 100f:0.0} %");
            PanelGUI.Value("Pieces · crack length", $"{solid.Pieces} · {solid.CrackLength:0.0} m");
            PanelGUI.Value("Sound · step", $"{solid.WaveSpeed:0} m/s · {solid.TimeStep * 1e6:0} µs");
            PanelGUI.Value("Computing", $"{load:0.0} ms per frame");
            if (scenario == Scenario.Beam)
            {
                double worst = 0;
                foreach (var b in solid.Bonds)
                    if (!b.Broken && solid.Outline[b.A].CenterX > -0.15) worst = Math.Max(worst, b.Tension);
                double theory = Scenarios.BeamTension(beamLength, Scenarios.BeamHeight, solid.Density, 9.81);
                PanelGUI.Value("Tension at the root", $"{worst / 1e6:0.00} MPa");
                PanelGUI.Value("Beam theory: 3ρgL²/h", $"{theory / 1e6:0.00} MPa");
            }
            if (scenario == Scenario.Plate)
            {
                PanelGUI.Value("Pulling now · at most", $"{Pull / 1e6:0.00} · {peakPull / 1e6:0.00} MPa");
                LineChart.Draw(PanelGUI.Reserve(90), new[] { curve }, 0f, float.NaN, "0.00", caption: "pull (MPa) against stretch (mm)");
            }
            else LineChart.Draw(PanelGUI.Reserve(90), new[] { curve }, 0f, float.NaN, "0", caption: "crack length (m) against time (s)");
            if (PanelGUI.Button("Start again (R)"))
            {
                seed++;
                again = true;
            }
            PanelGUI.End();
            if (again) Load();
        }
    }
}
