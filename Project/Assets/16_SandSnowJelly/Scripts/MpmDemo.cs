// Miguel Rodríguez Gallego
using System;
using System.Diagnostics;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsSim.Shared;

namespace PhysicsSim.Mpm
{
    /// <summary> Sand, snow, jelly, water and clay on one grid: the material point method, seen through a shop window </summary>
    [DemoScene("MP_Matter")]
    public class MpmDemo : MonoBehaviour
    {
        enum View { Looks, Particles, Grid, Speed, Stress }
        enum Tool { Ball, Shovel, Pull, Paint, Dig, Wall }

        static readonly Color32[] Palette =
        {
            new Color32(232, 74, 114, 255), new Color32(142, 205, 84, 255), new Color32(250, 162, 62, 255), new Color32(150, 110, 214, 255),
            new Color32(237, 242, 252, 255), new Color32(58, 62, 82, 255), new Color32(246, 138, 50, 255), new Color32(255, 255, 255, 255),
            new Color32(232, 188, 112, 255), new Color32(220, 170, 96, 255), new Color32(242, 204, 134, 255), new Color32(204, 152, 86, 255), new Color32(236, 196, 120, 255), new Color32(184, 130, 78, 255),
            new Color32(70, 186, 205, 255), new Color32(60, 168, 196, 255),
            new Color32(190, 104, 82, 255), new Color32(172, 90, 74, 255), new Color32(204, 120, 92, 255),
        };

        static readonly string[] MatterNames = { "Jelly", "Snow", "Sand", "Water", "Clay" };

        Mpm sim;
        Splat splat;
        Scenario scenario = Scenario.Jelly;
        View view = View.Looks;
        Tool tool = Tool.Ball;
        Matter brush = Matter.Sand;
        byte jellyTint;
        float brushSize = 0.5f;
        float stiffness = 1f, friction = 35f, hardening = 9f, gravity = 10f;
        bool paused, wheelOn = true;

        // Mouse
        float2 mouse, previousMouse, drag;
        bool held, erasing;

        // Statistics
        double simMs, drawMs, speed = 1;
        float dt;
        int steps;
        float nextSample, energy, momentum;
        readonly Stopwatch watch = new Stopwatch();
        /// <summary> Most time per frame spent stepping. Past it, the scene runs slower than the clock </summary>
        float budgetMs = 9f;
        /// <summary> Share of the clock asked of the scene: below one only while the budget cannot pay for all of it </summary>
        float pace = 1f;

        Camera cam;
        Camera2D camera2D;
        Material window;
        Mesh quad;
        ShapeBatch shapes;
        readonly Vector4[] solidEnds = new Vector4[Mpm.MostSolids];
        readonly Vector4[] solidRadii = new Vector4[4];
        bool[] taken;

        bool bench;
        int benchFrames;
        double benchSim, benchDraw, benchSteps, benchTime;
        float benchClock;

        static string Argument(string name) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        static float Number(string name, float otherwise) => float.TryParse(Argument(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : otherwise;

        void Awake()
        {
            sim = new Mpm();
            splat = new Splat(sim.Layout, Palette);
            shapes = new ShapeBatch();
            window = new Material(Resources.Load<Shader>("PhysicsSim-Matter")) { hideFlags = HideFlags.HideAndDontSave };
            window.SetTexture("_Colour", splat.Colour); window.SetTexture("_Cover", splat.Cover); window.SetTexture("_Extra", splat.Extra); window.SetTexture("_Walls", splat.Walls);
            var layout = sim.Layout;
            window.SetVector("_Box", new Vector4(layout.Size.x, layout.Size.y));
            // Node (i, j) sits at the centre of texel (i, j)
            window.SetVector("_WallMap", new Vector4(layout.InvDx / layout.Width, layout.InvDx / layout.Height, (Layout.Pad + 0.5f) / layout.Width, (Layout.Pad + 0.5f) / layout.Height));
            quad = new Mesh { name = "Window", hideFlags = HideFlags.HideAndDontSave };
            float m = 30f, w = layout.Size.x, h = layout.Size.y;
            quad.SetVertices(new[] { new Vector3(-m, -m, 0.5f), new Vector3(w + m, -m, 0.5f), new Vector3(w + m, h + m, 0.5f), new Vector3(-m, h + m, 0.5f) });
            quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);

            cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                camera2D.View = new Rect(-0.28f, -0.28f, w + 0.56f, h + 0.56f);
                camera2D.AllowPan = false;
                cam.backgroundColor = new Color32(19, 17, 23, 255);
            }
            // The web has one thread and is slower: give it more of the frame and let time stretch
            if (!Threads.Available) budgetMs = 12f;

            bench = Array.IndexOf(Environment.GetCommandLineArgs(), "-mpBench") >= 0;
            view = (View)math.clamp((int)Number("-mpView", 0f), 0, 4);
            Load((Scenario)math.clamp((int)Number("-mpScene", (int)scenario), 0, 4));
            tool = (Tool)math.clamp((int)Number("-mpTool", (int)tool), 0, 5);
            paused = Array.IndexOf(Environment.GetCommandLineArgs(), "-mpPause") >= 0;
            float ahead = Number("-mpTime", 0f);
            for (float t = 0f; t < ahead; t += 1f / 60f)
            {
                Scenarios.Animate(sim, scenario, sim.Time);
                watch.Restart();
                steps = sim.Run(1f / 60f);
                simMs = watch.Elapsed.TotalMilliseconds;
                dt = sim.LastDt;
            }
            Measure();
        }

        void Measure()
        {
            energy = sim.Energy();
            momentum = math.length(sim.Momentum());
        }

        void OnDestroy()
        {
            sim?.Dispose(); splat?.Dispose(); shapes?.Dispose();
            if (window != null) Destroy(window);
            if (quad != null) Destroy(quad);
        }

        void Load(Scenario value)
        {
            scenario = value;
            tool = value == Scenario.Sandbox ? Tool.Paint : Tool.Ball;
            brushSize = value == Scenario.Hourglass ? 0.3f : 0.45f;
            friction = 35f;
            ApplyLaws();
            Scenarios.Load(sim, value);
            Measure();
        }

        int thrown;

        /// <summary> Another snowball from the left, each at a different height </summary>
        void Throw()
        {
            float y = 2.2f + 1.1f * (thrown++ % 3);
            Scenarios.Snowball(sim, new float2(0.8f, y), new float2(12.5f, 1.5f));
        }

        void ApplyLaws()
        {
            sim.SetLaw(Law.Jelly(stiffness));
            sim.SetLaw(Law.Snow(stiffness, hardening));
            sim.SetLaw(Law.Sand(stiffness, friction));
            sim.SetLaw(Law.Water(stiffness));
            sim.SetLaw(Law.Clay(stiffness));
            sim.Gravity = new float2(0f, -gravity);
        }

        // ───────────────────────────── Mouse ─────────────────────────────

        void Keys()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Load(scenario);
            for (int i = 0; i < 5; i++)
                if (LabInput.KeyDown(Key.Digit1 + i)) Load((Scenario)i);
            if (LabInput.KeyDown(Key.V)) view = (View)(((int)view + 1) % 5);
            if (LabInput.KeyDown(Key.Q)) brush = (Matter)(((int)brush + 1) % Mpm.Materials);
            if (LabInput.KeyDown(Key.F) && scenario == Scenario.Hourglass) Scenarios.Flip(sim);
            if (LabInput.KeyDown(Key.Enter) && scenario == Scenario.Snow) Throw();
            if (LabInput.KeyDown(Key.T)) tool = (Tool)(((int)tool + 1) % 6);

            if (cam == null) return;
            bool over = LabInput.MouseOverPanel || LabInput.MousePosition.x < PanelGUI.LeftInset;
            Vector3 world = cam.ScreenToWorldPoint(LabInput.MousePosition);
            mouse = new float2(world.x, world.y);
            if (!over) brushSize = math.clamp(brushSize * math.pow(1.1f, LabInput.Scroll), 0.15f, 1.5f);
            if (LabInput.LeftDown || LabInput.RightDown)
            {
                held = !over && math.all(mouse > -0.3f) && math.all(mouse < sim.Layout.Size + 0.3f);
                erasing = LabInput.RightDown;
                previousMouse = mouse;
                drag = 0f;
                if (held && tool == Tool.Paint && brush == Matter.Jelly) jellyTint = (byte)((jellyTint + 1) % 4);
            }
            if (!LabInput.LeftHeld && !LabInput.RightHeld) held = false;
        }

        /// <summary> What the mouse does during one frame </summary>
        void Act(float frame)
        {
            sim.Pull = 0f;
            if (!held) { drag = 0f; return; }
            var velocity = (mouse - previousMouse) / math.max(frame, 1e-3f);
            float len = math.length(velocity);
            if (len > 14f) velocity *= 14f / len;
            drag = math.lerp(drag, velocity, 0.4f);

            if (tool == Tool.Wall)
            {
                sim.Wall(previousMouse, mouse, math.max(0.14f, brushSize * 0.3f), !erasing);
                // Whatever is under fresh wall goes
                if (!erasing)
                    for (float t = 0f; t <= 1f; t += 0.25f) sim.Remove(math.lerp(previousMouse, mouse, t), math.max(0.14f, brushSize * 0.3f));
            }
            else if (tool == Tool.Dig || (tool == Tool.Paint && erasing)) sim.Remove(mouse, brushSize);
            else if (tool == Tool.Paint) Paint();
            else if (tool == Tool.Pull)
            {
                sim.PullAt = mouse;
                sim.PullRadius = brushSize * 2f;
                sim.Pull = erasing ? -30f : 60f;
            }
        }

        void Paint()
        {
            float s = sim.Spacing;
            int n = (int)math.round(sim.Layout.Size.x / s);
            if (taken == null) taken = new bool[n * n];
            Array.Clear(taken, 0, taken.Length);
            for (int i = 0; i < sim.Count; i++)
            {
                var c = math.clamp((int2)(sim[i].X / s), 0, n - 1);
                taken[c.y * n + c.x] = true;
            }
            var low = math.clamp((int2)((mouse - brushSize) / s), 0, n - 1);
            var high = math.clamp((int2)((mouse + brushSize) / s), 0, n - 1);
            for (int j = low.y; j <= high.y; j++)
            for (int i = low.x; i <= high.x; i++)
            {
                var x = (new float2(i, j) + 0.5f) * s;
                if (taken[j * n + i] || math.distance(x, mouse) > brushSize || sim.WallDistance(x) < 0.05f) continue;
                sim.Add(brush, x, new float2(0f, -1f), Scenarios.TintOf(brush, x, jellyTint));
            }
        }

        /// <summary> Moving things where they are now: the wheel, and the ball or shovel held by the mouse </summary>
        void Solids(float2 at, float2 velocity)
        {
            sim.ClearSolids();
            if (wheelOn && (scenario == Scenario.Beach || scenario == Scenario.Sandbox)) Scenarios.Wheel(sim, sim.Time);
            if (!held || erasing && tool != Tool.Ball) return;
            if (tool == Tool.Ball)
                sim.AddSolid(new Capsule { A = at, B = at, Radius = brushSize * 0.8f, Velocity = velocity, Friction = 0.3f });
            else if (tool == Tool.Shovel)
            {
                float w = brushSize * 1.4f;
                float2 a = at + new float2(-w, w * 0.5f), b = at + new float2(-w * 0.6f, -w * 0.2f), c = at + new float2(w * 0.6f, -w * 0.2f), d = at + new float2(w, w * 0.5f);
                sim.AddSolid(new Capsule { A = a, B = b, Radius = 0.09f, Velocity = velocity, Friction = 0.6f });
                sim.AddSolid(new Capsule { A = b, B = c, Radius = 0.09f, Velocity = velocity, Friction = 0.6f });
                sim.AddSolid(new Capsule { A = c, B = d, Radius = 0.09f, Velocity = velocity, Friction = 0.6f });
            }
        }

        // ───────────────────────────── Update ─────────────────────────────

        void Update()
        {
            Keys();
            // A frame down to 30 fps is caught up in full
            float frame = math.min(Time.deltaTime, 1f / 30f);
            Act(frame);
            var from = previousMouse;
            previousMouse = mouse;
            if (paused) { Solids(mouse, 0f); return; }

            watch.Restart();
            sim.Sort();
            // Behind: ask for a little less every frame, so that time slows evenly and not where the budget runs out
            float target = frame * pace, done = 0f;
            // Frames made long by something else (drawing, say) leave the processor room for more steps
            double budget = math.clamp(500f * Time.deltaTime, budgetMs, 1.6f * budgetMs);
            steps = 0;
            while (done < target - 1e-6f && watch.Elapsed.TotalMilliseconds < 1.25 * budget && steps < 60)
            {
                Solids(math.lerp(from, mouse, done / target), drag);
                dt = sim.StepStable(target - done);
                done += dt;
                steps++;
            }
            double ms = watch.Elapsed.TotalMilliseconds;
            if (frame > 0f)
            {
                float affordable = (float)(done / frame * budget / math.max(ms, 0.01));
                pace = math.clamp(pace + (affordable - pace) * 0.1f, 0.05f, 1f);
            }
            simMs = simMs <= 0 ? ms : simMs + (ms - simMs) * 0.05;
            // Time the scene moved over time that passed
            if (Time.deltaTime > 0f) speed += (math.min(1.0, done / Time.deltaTime) - speed) * 0.05;

            if (Time.unscaledTime >= nextSample)
            {
                nextSample = Time.unscaledTime + 0.1f;
                Measure();
            }

            if (!bench) return;
            benchFrames++; benchSim += ms; benchDraw += drawMs; benchSteps += steps; benchTime += done;
            if (Time.unscaledTime - benchClock < 2f) return;
            double seconds = Time.unscaledTime - benchClock;
            UnityEngine.Debug.Log($"MPMBENCH scene {scenario} particles {sim.Count} fps {benchFrames / seconds:0.0} sim {benchSim / benchFrames:0.00} ms draw {benchDraw / benchFrames:0.00} ms steps {benchSteps / benchFrames:0.0} speed {benchTime / seconds:0.00} {Screen.width}x{Screen.height} {SystemInfo.graphicsDeviceName}");
            benchClock = Time.unscaledTime; benchFrames = 0; benchSim = benchDraw = benchSteps = benchTime = 0;
        }

        // ───────────────────────────── Drawing ─────────────────────────────

        void LateUpdate()
        {
            long start = Stopwatch.GetTimestamp();
            splat.Draw(sim);
            for (int i = 0; i < sim.SolidCount; i++)
            {
                var s = sim.Solid(i);
                solidEnds[i] = new Vector4(s.A.x, s.A.y, s.B.x, s.B.y);
                solidRadii[i / 4][i % 4] = s.Radius;
            }
            window.SetVectorArray("_Solids", solidEnds);
            window.SetVectorArray("_SolidRadii", solidRadii);
            window.SetInt("_SolidCount", sim.SolidCount);
            window.SetFloat("_Clock", Time.time);
            window.SetFloat("_Flat", view == View.Looks ? 0f : 1f);
            Graphics.RenderMesh(new RenderParams(window) { worldBounds = new Bounds(Vector3.zero, Vector3.one * 1000f) }, quad, 0, Matrix4x4.identity);

            shapes.Clear();
            if (view == View.Particles || view == View.Speed || view == View.Stress) Dots();
            else if (view == View.Grid) GridView();
            if (scenario == Scenario.Beach || scenario == Scenario.Sandbox)
                if (wheelOn) shapes.Disc(new Vector3(Scenarios.WheelAt.x, Scenarios.WheelAt.y), 0.24f, new Color32(120, 80, 60, 255), 20);
            Brush();
            shapes.Render();
            double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            drawMs = drawMs <= 0 ? ms : drawMs + (ms - drawMs) * 0.05;
        }

        static Color Ramp(float t)
        {
            t = math.saturate(t) * 3f;
            Color a = new Color32(58, 86, 170, 255), b = new Color32(70, 200, 190, 255), c = new Color32(250, 200, 90, 255), d = new Color32(255, 245, 235, 255);
            return t < 1f ? Color.Lerp(a, b, t) : t < 2f ? Color.Lerp(b, c, t - 1f) : Color.Lerp(c, d, t - 2f);
        }

        void Dots()
        {
            var particles = sim.Particles;
            float r = sim.Spacing * 0.55f;
            for (int i = 0; i < sim.Count; i++)
            {
                var p = particles[i];
                Color color;
                if (view == View.Particles) color = Palette[p.Tint];
                else if (view == View.Speed) color = Ramp(math.length(p.V) / 8f);
                else
                {
                    // Von Mises and pressure together, on a root scale so that small loads show too
                    float mean = 0.5f * (p.Stress.x + p.Stress.z), dev = 0.5f * (p.Stress.x - p.Stress.z);
                    color = Ramp(math.sqrt(math.sqrt(mean * mean + 3f * (dev * dev + p.Stress.y * p.Stress.y)) / 90f));
                }
                shapes.Disc(new Vector3(p.X.x, p.X.y), r, color, 6);
            }
        }

        void GridView()
        {
            var layout = sim.Layout;
            var line = new Color32(160, 175, 215, 40);
            for (float x = 0f; x <= layout.Size.x + 1e-3f; x += layout.Dx) shapes.Line(new Vector3(x, 0f), new Vector3(x, layout.Size.y), line);
            for (float y = 0f; y <= layout.Size.y + 1e-3f; y += layout.Dx) shapes.Line(new Vector3(0f, y), new Vector3(layout.Size.x, y), line);
            float full = 4f * sim.Spacing * sim.Spacing;
            for (int j = Layout.Pad; j < layout.Height - Layout.Pad; j++)
            for (int i = Layout.Pad; i < layout.Width - Layout.Pad; i++)
            {
                var node = sim.Node(i, j);
                if (node.z <= 0f) continue;
                var x = layout.Node(i, j);
                var at = new Vector3(x.x, x.y);
                float filled = math.saturate(node.z / full);
                var color = Ramp(math.length(node.xy) / 8f);
                shapes.Disc(at, layout.Dx * (0.12f + 0.2f * filled), color, 6);
                shapes.Line(at, at + new Vector3(node.x, node.y) * 0.06f, color);
            }
        }

        void Brush()
        {
            if (cam == null || LabInput.MouseOverPanel || LabInput.MousePosition.x < PanelGUI.LeftInset) return;
            if (math.any(mouse < 0f) || math.any(mouse > sim.Layout.Size)) return;
            var at = new Vector3(mouse.x, mouse.y);
            Color color = tool == Tool.Paint ? (Color)Palette[Scenarios.TintOf(brush, mouse, jellyTint)] : Color.white;
            color.a = 0.75f;
            float r = tool == Tool.Wall ? math.max(0.14f, brushSize * 0.3f) : tool == Tool.Pull ? brushSize * 2f : tool == Tool.Ball ? brushSize * 0.8f : brushSize;
            if (tool != Tool.Shovel) shapes.Circle(at, r, color);
            else if (!held) shapes.Circle(at, 0.1f, color);
        }

        // ───────────────────────────── Panel ─────────────────────────────

        /// <summary> A slider on one line: name, bar, value. The panel has to fit a 720 line window </summary>
        static float Row(string label, float current, float min, float max, string format)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(132f * PanelGUI.Scale));
            current = GUILayout.HorizontalSlider(current, min, max, GUILayout.ExpandWidth(true));
            GUILayout.Label(current.ToString(format), GUILayout.Width(48f * PanelGUI.Scale));
            GUILayout.EndHorizontal();
            return current;
        }

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Sand, Snow and Jelly", "Material point method · one grid for all");

            int s = GUILayout.SelectionGrid((int)scenario, new[] { "Hourglass", "Snow", "Jelly", "Beach", "Sandbox" }, 3);
            if (s != (int)scenario) Load((Scenario)s);

            if (scenario == Scenario.Hourglass && PanelGUI.Button("Turn it over (F)")) Scenarios.Flip(sim);

            if (scenario == Scenario.Snow && PanelGUI.Button("Throw a snowball (Enter)")) Throw();

            PanelGUI.Header("Mouse (T)");
            tool = (Tool)GUILayout.SelectionGrid((int)tool, new[] { "Ball", "Shovel", "Pull", "Paint", "Dig", "Wall" }, 3);
            if (tool == Tool.Paint) brush = (Matter)GUILayout.SelectionGrid((int)brush, MatterNames, 3);
            brushSize = Row("Size (wheel)", brushSize, 0.15f, 1.5f, "0.00");

            PanelGUI.Header("Materials");
            float k = Row("Stiffness", stiffness, 0.3f, 2.5f, "0.00'x'");
            float f = Row("Friction angle", friction, 15f, 45f, "0°");
            float h = Row("Snow hardening", hardening, 0f, 15f, "0.0");
            float g = Row("Gravity", gravity, 0f, 20f, "0.0");
            if (!Mathf.Approximately(k, stiffness) || !Mathf.Approximately(f, friction) || !Mathf.Approximately(h, hardening) || !Mathf.Approximately(g, gravity))
            {
                stiffness = k; friction = f; hardening = h; gravity = g;
                ApplyLaws();
            }

            PanelGUI.Header("View (V)");
            view = (View)GUILayout.SelectionGrid((int)view, new[] { "Looks", "Particles", "Grid", "Speed", "Stress" }, 3);
            if (scenario == Scenario.Beach || scenario == Scenario.Sandbox) wheelOn = PanelGUI.Toggle("Paddle wheel", wheelOn);

            PanelGUI.Header("Statistics");
            PanelGUI.Value("Particles", sim.Count.ToString("N0"));
            PanelGUI.Value("Step × per frame", $"{dt * 1000f:0.00} ms × {steps}");
            PanelGUI.Value("Physics · picture", $"{simMs:0.0} · {drawMs:0.0} ms");
            PanelGUI.Value("Time runs at", $"{speed:0.00}x", speed < 0.95 ? new Color(1f, 0.75f, 0.35f) : Color.white);
            PanelGUI.Value("Energy · momentum", $"{energy:0} · {momentum:0.0}");
            if (Threads.Available) sim.Parallel = PanelGUI.Toggle("Jobs on all cores", sim.Parallel);

            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Load(scenario);
            GUILayout.EndHorizontal();
            PanelGUI.End();
        }
    }
}
