// Miguel Rodríguez Gallego
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsSim.Shared;

namespace PhysicsSim.RigidBodies
{
    /// <summary>
    ///     A rigid body solver written from scratch, optionally next to Unity's 2D physics running the same scene.
    ///     Turn off warm starting or impulse accumulation and watch the stacks sink and jitter.
    /// </summary>
    [DemoScene("RB_Impulses")]
    public class RigidBodiesDemo : MonoBehaviour
    {
        const float TimeStep = 1f / 60f;
        /// <summary> Horizontal distance between the two worlds' origins when they are side by side </summary>
        const float Separation = 24f;

        static readonly Color[] Palette =
        {
            new Color32(96, 190, 235, 255), new Color32(110, 205, 165, 255), new Color32(240, 186, 90, 255),
            new Color32(235, 100, 90, 255), new Color32(184, 146, 236, 255), new Color32(220, 225, 235, 255),
        };
        static readonly Color StaticColor = new Color32(70, 76, 90, 255);

        readonly World world = new World();
        UnityMirror mirror;
        RigidScenario scenario = RigidScenario.Pyramid;
        bool compare = true;
        bool paused;
        bool showContacts;
        float accumulator;
        int spawnShape;

        double ourMs, unityMs;
        readonly ChartSeries ourEnergy = new ChartSeries(new Color32(96, 190, 235, 255), 600);
        readonly ChartSeries unityEnergy = new ChartSeries(new Color32(240, 186, 90, 255), 600);
        float nextSample;

        // Mouse grab
        bool grabbingUnity;
        Rigidbody2D grabbedUnity;

        ShapeBatch shapes;
        Camera2D camera2D;
        Camera cam;
        readonly List<Vector3> points = new List<Vector3>();

        float OurOffset => compare ? -Separation * 0.5f : 0f;
        float UnityOffset => Separation * 0.5f;

        void Awake()
        {
            shapes = new ShapeBatch();
            cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                cam.backgroundColor = new Color32(14, 16, 22, 255);
            }
            mirror = new UnityMirror();
            Load(scenario);
        }

        void OnDestroy()
        {
            shapes?.Dispose();
            mirror?.Dispose();
        }

        void Load(RigidScenario value)
        {
            scenario = value;
            RigidScenarios.Load(world, value);
            for (int i = 0; i < world.Bodies.Count; i++) world.Bodies[i].Tag = i;
            mirror.Clear();
            foreach (var b in world.Bodies) mirror.Add(b);
            accumulator = 0;
            ourEnergy.Clear();
            unityEnergy.Clear();
            FrameView();
        }

        void FrameView()
        {
            if (camera2D == null) return;
            float width = compare ? Separation + 24f : 24f;
            camera2D.View = new Rect(-width * 0.5f, -2f, width, 16f);
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Load(scenario);
            HandleMouse();

            if (!paused)
            {
                // Fixed 60 Hz steps for both solvers, like Unity's own default
                accumulator += Mathf.Min(Time.deltaTime, 0.1f);
                while (accumulator >= TimeStep)
                {
                    accumulator -= TimeStep;
                    var watch = Stopwatch.StartNew();
                    world.Step(TimeStep);
                    ourMs = Smooth(ourMs, watch.Elapsed.TotalMilliseconds);
                    if (compare)
                    {
                        watch.Restart();
                        mirror.Step(TimeStep, world.Gravity, world.Settings.Iterations);
                        unityMs = Smooth(unityMs, watch.Elapsed.TotalMilliseconds);
                    }
                }
            }

            if (Time.unscaledTime >= nextSample)
            {
                nextSample = Time.unscaledTime + 0.1f;
                ourEnergy.Add(Time.time, world.KineticEnergy());
                if (compare) unityEnergy.Add(Time.time, mirror.KineticEnergy());
            }
        }

        static double Smooth(double average, double sample) => average <= 0 ? sample : average + (sample - average) * 0.05;

        Vector2 MouseWorld()
        {
            Vector3 p = cam.ScreenToWorldPoint(LabInput.MousePosition);
            return new Vector2(p.x, p.y);
        }

        void HandleMouse()
        {
            if (cam == null) return;
            Vector2 mouse = MouseWorld();
            bool overUnity = compare && mouse.x > 0f;
            Vector2 local = mouse - new Vector2(overUnity ? UnityOffset : OurOffset, 0f);

            if (world.Grabbed != null) world.GrabTarget = new Vec2(local.x, local.y);
            if (grabbedUnity != null) mirror.MoveGrab(local);

            if (LabInput.LeftUp)
            {
                world.Grabbed = null;
                mirror.Release();
                grabbedUnity = null;
            }
            if (LabInput.MouseOverPanel) return;

            if (LabInput.LeftDown)
            {
                // Left drag: pull a body with a spring (each side with its own engine's tools)
                grabbingUnity = overUnity;
                if (grabbingUnity)
                {
                    grabbedUnity = mirror.BodyAt(local);
                    if (grabbedUnity != null) mirror.Grab(grabbedUnity, local);
                }
                else
                {
                    var p = new Vec2(local.x, local.y);
                    var body = world.BodyAt(p);
                    if (body != null)
                    {
                        world.Grabbed = body;
                        world.GrabLocalPoint = body.ToLocal(p);
                        world.GrabTarget = p;
                    }
                }
            }

            if (LabInput.RightDown) Spawn(new Vec2(local.x, local.y));
        }

        void Spawn(Vec2 p)
        {
            Shape shape = spawnShape switch
            {
                0 => Polygon.Box(0.5f, 0.5f),
                1 => new Circle(0.5f),
                _ => Polygon.Regular(6, 0.55f),
            };
            var body = world.Add(new Body(shape, p, 1f));
            body.Tag = world.Bodies.Count;
            mirror.Add(body);
        }

        // ------------------------------------------------------------------ drawing

        void LateUpdate()
        {
            shapes.Clear();
            float pixel = cam != null ? cam.orthographicSize * 2f / Mathf.Max(1, Screen.height) : 0.02f;

            foreach (var b in world.Bodies)
                DrawBody(b.Shape, new Vector2(b.Position.X + OurOffset, b.Position.Y), b.Angle, b.IsStatic, b.Tag, false);

            if (compare)
            {
                foreach (var (source, rb, shape) in mirror.Bodies)
                {
                    if (rb == null) continue;
                    DrawBody(shape, rb.position + new Vector2(UnityOffset, 0f), rb.rotation * Mathf.Deg2Rad, source.IsStatic, source.Tag, true);
                }
                shapes.Line(new Vector3(0, -2f), new Vector3(0, 40f), new Color(1, 1, 1, 0.08f));
            }

            if (showContacts)
            {
                var red = new Color32(255, 90, 80, 255);
                foreach (var arbiter in world.Arbiters)
                {
                    for (int i = 0; i < arbiter.Count; i++)
                    {
                        var c = arbiter.Contacts[i];
                        var p = new Vector3(c.Position.X + OurOffset, c.Position.Y);
                        shapes.Disc(p, pixel * 3f, red);
                        // Normal impulse as a line: longer is a harder push
                        float length = Mathf.Min(1.5f, c.NormalImpulse * 0.15f);
                        shapes.Line(p, p + new Vector3(arbiter.Normal.X, arbiter.Normal.Y) * length, red);
                    }
                }
            }

            if (world.Grabbed != null)
            {
                Vec2 anchor = world.Grabbed.ToWorld(world.GrabLocalPoint);
                shapes.Line(new Vector3(anchor.X + OurOffset, anchor.Y), new Vector3(world.GrabTarget.X + OurOffset, world.GrabTarget.Y), Color.white);
            }

            shapes.Render();
        }

        void DrawBody(Shape shape, Vector2 position, float angle, bool isStatic, int tag, bool unity)
        {
            Color fill = isStatic ? StaticColor : Palette[tag % Palette.Length];
            if (unity && !isStatic) fill = Color.Lerp(fill, new Color32(240, 186, 90, 255), 0.35f);
            Color body = new Color(fill.r * 0.55f, fill.g * 0.55f, fill.b * 0.55f, 1f);
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);

            if (shape is Circle circle)
            {
                var center = new Vector3(position.x, position.y);
                shapes.Disc(center, circle.Radius, body);
                shapes.Circle(center, circle.Radius, fill);
                // A spoke shows the rotation
                shapes.Line(center, center + new Vector3(c, s) * circle.Radius, fill);
                return;
            }

            var poly = (Polygon)shape;
            points.Clear();
            foreach (var v in poly.Vertices)
                points.Add(new Vector3(position.x + c * v.X - s * v.Y, position.y + s * v.X + c * v.Y));
            shapes.ConvexPolygon(points, body);
            shapes.Polyline(points, fill, closed: true);
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Rigid Bodies", "Sequential impulses, written from scratch");

            PanelGUI.Header("Scenario");
            // Two rows: five buttons in one would widen the panel
            int current = (int)scenario;
            int first = PanelGUI.Toolbar(current < 3 ? current : -1, new[] { "Pyramid", "Tower", "Bounce" });
            if (first >= 0 && first != current) Load((RigidScenario)first);
            int second = PanelGUI.Toolbar(current >= 3 ? current - 3 : -1, new[] { "Ramp", "Pile" });
            if (second >= 0 && second + 3 != current) Load((RigidScenario)(second + 3));
            bool c = PanelGUI.Toggle("Side by side with Unity Physics 2D", compare);
            if (c != compare)
            {
                compare = c;
                Load(scenario);
            }

            PanelGUI.Header("Solver");
            var settings = world.Settings;
            settings.Iterations = PanelGUI.IntSlider("Iterations", settings.Iterations, 1, 40);
            settings.WarmStarting = PanelGUI.Toggle("Warm starting", settings.WarmStarting);
            settings.AccumulateImpulses = PanelGUI.Toggle("Clamp accumulated impulse", settings.AccumulateImpulses);
            settings.Baumgarte = PanelGUI.Slider("Position correction (β)", settings.Baumgarte, 0f, 0.8f);
            world.Settings = settings;
            showContacts = PanelGUI.Toggle("Show contacts and impulses", showContacts);
            PanelGUI.Muted("Unity uses the same iteration count. Its other settings are Unity's defaults.");

            PanelGUI.Header("Spawn (right click)");
            spawnShape = PanelGUI.Toolbar(spawnShape, new[] { "Box", "Circle", "Hexagon" });

            PanelGUI.Header("Statistics");
            PanelGUI.Value("Bodies", world.Bodies.Count.ToString());
            PanelGUI.Value("Pairs after broad phase", world.BroadPhasePairs.ToString());
            PanelGUI.Value("Contact points", world.ContactCount.ToString());
            PanelGUI.Value("Deepest overlap", $"{world.MaxPenetration() * 100f:0.0} cm");
            PanelGUI.Value("Step time (this solver)", $"{ourMs:0.000} ms");
            if (compare) PanelGUI.Value("Step time (Unity)", $"{unityMs:0.000} ms");
            if (compare) PanelGUI.Muted("Unity steps in native C++; this solver is C# running on Mono.");
            var series = compare ? new[] { ourEnergy, unityEnergy } : new[] { ourEnergy };
            LineChart.Draw(PanelGUI.Reserve(110), series, caption: compare ? "kinetic energy · blue: this solver · orange: Unity" : "kinetic energy");

            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Load(scenario);
            GUILayout.EndHorizontal();

            PanelGUI.End();
        }
    }
}
