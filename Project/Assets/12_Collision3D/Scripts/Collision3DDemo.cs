// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PhysicsSim.Shared;

namespace PhysicsSim.Collision3D
{
    /// <summary> Convex solids that collide in 3D, and a look inside the algorithm that finds where they touch </summary>
    [DemoScene("CO_Collision3D")]
    public class Collision3DDemo : MonoBehaviour
    {
        enum Colors { Solid, Island, Speed }

        const float Dt = 1f / 60f;
        const int Inside = 5; // after the five settings
        static readonly Color Back = new Color(0.075f, 0.085f, 0.115f);
        static readonly Color[] Paint =
        {
            new Color(0.93f, 0.42f, 0.27f), new Color(0.27f, 0.62f, 0.87f), new Color(0.96f, 0.75f, 0.3f), new Color(0.4f, 0.75f, 0.5f), new Color(0.68f, 0.5f, 0.86f), new Color(0.9f, 0.88f, 0.83f), new Color(0.2f, 0.22f, 0.26f),
        };
        static readonly int[] Most = { 400, 220, 260, 31, 3 }, Usual = { 192, 132, 150, 15, 3 };

        int mode;
        readonly int[] counts = (int[])Usual.Clone();
        int seed = 3, substeps = 4;
        float friction = 0.6f, bounce, ballSpeed = 18f, slow = 1f;
        bool paused, warm = true, sleeping = true, showContacts, showTree;
        Colors colors;
        World world;
        float accumulator, time, ms;
        bool thrown;
        Shape ball;

        readonly Dictionary<Shape, Mesh> meshes = new Dictionary<Shape, Mesh>();
        Material material;
        MaterialPropertyBlock block;
        ShapeBatch shapes;
        Light sun;
        Camera cam;
        OrbitCamera orbit;
        UniversalRenderPipelineAsset pipeline;
        float shadowDistance;
        readonly ChartSeries[] tumble = { new ChartSeries(new Color32(237, 107, 69, 255), 500), new ChartSeries(new Color32(80, 160, 225, 255), 500), new ChartSeries(new Color32(245, 191, 77, 255), 500) };
        readonly List<Vector3>[] trails = { new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };

        // The two solids to look inside
        static readonly string[] Kinds = { "Box", "Tetra", "Octa", "Dodeca", "Icosa", "Rock" };
        int first, second = 3, step;
        Placed a, b;
        readonly Gjk gjk = new Gjk { Trace = new List<Gjk.Vertex[]>() };
        Shape difference;
        Vector3 differenceAt;
        bool turning = true, stepping = true, dragging;
        float stepClock;

        void Awake()
        {
            material = new Material(Shader.Find("Hidden/PhysicsSim/Solid")) { hideFlags = HideFlags.HideAndDontSave };
            material.SetColor("_Haze", Back);
            block = new MaterialPropertyBlock();
            shapes = new ShapeBatch();
            ball = Shape.Ball(0.38f);
            sun = FindFirstObjectByType<Light>();
            if (sun == null) sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(52f, -40f, 0f);
            pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null) { shadowDistance = pipeline.shadowDistance; pipeline.shadowDistance = 45f; }
            cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false;
                cam.fieldOfView = 38f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 150f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Back;
                if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
                orbit.MinDistance = 2f;
                orbit.MaxDistance = 60f;
            }
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-coMode");
            if (at >= 0 && at + 1 < args.Length) int.TryParse(args[at + 1], out mode);
            showContacts = Array.IndexOf(args, "-coContacts") >= 0;
            showTree = Array.IndexOf(args, "-coTree") >= 0;
            if (Array.IndexOf(args, "-coIslands") >= 0) colors = Colors.Island;
            Use(mode);
        }

        void OnDestroy()
        {
            if (pipeline != null) pipeline.shadowDistance = shadowDistance;
            foreach (var m in meshes.Values) Destroy(m);
            Destroy(material);
            shapes?.Dispose();
        }

        void Use(int to)
        {
            mode = to;
            Restart();
            if (orbit == null) return;
            switch (mode)
            {
                case (int)Setting.Pile: Look(new Vector3(0f, 1.1f, 0f), 17f, 30f, 24f); break;
                case (int)Setting.Wall: Look(new Vector3(0f, 1.8f, 0f), 15f, 28f, 10f); break;
                case (int)Setting.Dominoes: Look(new Vector3(0f, 0f, 0f), 20f, 20f, 38f); break;
                case (int)Setting.Arch: Look(new Vector3(0f, 1.7f, 0f), 12.5f, 22f, 8f); break;
                case (int)Setting.Spin: Look(new Vector3(0f, 2.5f, 0f), 12f, 20f, 14f); break;
                default: Look(new Vector3(0.3f, 1.9f, 0f), 12.5f, 8f, 12f); break;
            }
        }

        void Look(Vector3 target, float distance, float yaw, float pitch)
        {
            orbit.Target = target; orbit.Distance = distance; orbit.Yaw = yaw; orbit.Pitch = pitch;
        }

        void Restart()
        {
            foreach (var m in meshes.Values) Destroy(m);
            meshes.Clear();
            time = accumulator = 0f;
            thrown = false;
            foreach (var s in tumble) s.Clear();
            foreach (var t in trails) t.Clear();
            if (mode == Inside) { Choose(); return; }
            world = Solids.Make((Setting)mode, counts[mode], seed, friction, bounce);
            world.For = Threads.For;
        }

        // ───────────────────────────── Update ─────────────────────────────

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Restart();
            for (int i = 0; i < 6; i++) if (LabInput.KeyDown(Key.Digit1 + i)) Use(i);
            if (LabInput.KeyDown(Key.C)) showContacts = !showContacts;
            if (LabInput.KeyDown(Key.T)) showTree = !showTree;
            material.SetVector("_SunDirection", -sun.transform.forward);
            shapes.Clear();
            if (mode == Inside) UpdateInside(); else UpdateWorld();
            shapes.Render();
        }

        void UpdateWorld()
        {
            world.Substeps = substeps; world.WarmStart = warm;
            world.Sleeping = sleeping && mode != (int)Setting.Spin;
            if (LabInput.LeftDown && !LabInput.MouseOverPanel && cam != null)
            {
                var ray = cam.ScreenPointToRay(LabInput.MousePosition);
                Throw(ray.GetPoint(3f), ray.direction);
            }
            // The wall does not wait for ever
            if (mode == (int)Setting.Wall && !thrown && time > 2.5f) Throw(new Vector3(1.2f, 2.6f, -12f), new Vector3(-0.1f, 0.04f, 1f).normalized);
            if (!paused) accumulator = Mathf.Min(accumulator + Time.deltaTime * slow, Dt * 2f);
            while (!paused && accumulator >= Dt)
            {
                accumulator -= Dt;
                time += Dt;
                long start = Stopwatch.GetTimestamp();
                world.Step(Dt);
                ms = Mathf.Lerp(ms, (Stopwatch.GetTimestamp() - start) * 1000f / Stopwatch.Frequency, 0.08f);
                if (mode == (int)Setting.Spin) Follow();
            }
            DrawWorld();
        }

        void Throw(Vector3 from, Vector3 way)
        {
            thrown = true;
            var body = world.Add(ball, from, Quaternion.identity, 4000f);
            body.Velocity = way * ballSpeed;
            body.Look = 6; body.Friction = friction; body.Drag = 0.8f; body.Bounce = bounce;
        }

        static readonly Vector3[] Axis = { Vector3.right, Vector3.forward, Vector3.up };

        void Follow()
        {
            for (int k = 0; k < 3; k++)
            {
                var body = world.Bodies[k];
                Vector3 tip = body.Rotation * Axis[k];
                tumble[k].Add(time, Vector3.Dot(tip, Axis[k]));
                trails[k].Add(body.Position + tip * (k == 0 ? 1f : k == 1 ? 0.8f : 0.6f));
                if (trails[k].Count > 700) trails[k].RemoveAt(0);
            }
        }

        // ───────────────────────────── Drawing ─────────────────────────────

        void Draw(Shape shape, Vector3 at, Quaternion turn, Color color, bool ground = false)
        {
            if (!meshes.TryGetValue(shape, out var mesh)) meshes[shape] = mesh = ShapeMesh.Make(shape);
            block.SetColor("_Color", color);
            block.SetFloat("_Ground", ground ? 1f : 0f);
            // There is nothing under the ground to put in the shade
            Graphics.DrawMesh(mesh, Matrix4x4.TRS(at, turn, Vector3.one), material, 0, null, 0, block, ground ? ShadowCastingMode.Off : ShadowCastingMode.On, true);
        }

        void DrawWorld()
        {
            foreach (var body in world.Bodies)
            {
                if (body.Look == -2) { Wire(body.Shape, body.Position, body.Rotation, new Color(0.6f, 0.7f, 0.85f, 0.25f)); continue; }
                if (body.Look == -1) { Draw(body.Shape, body.Position, body.Rotation, new Color(0.27f, 0.29f, 0.34f), true); continue; }
                Color c;
                if (colors == Colors.Island) c = body.Asleep ? new Color(0.3f, 0.32f, 0.36f) : Color.HSVToRGB(body.Island * 0.618f % 1f, 0.65f, 0.9f);
                else if (colors == Colors.Speed) c = Color.Lerp(Paint[1], Paint[0], Mathf.Clamp01(body.Velocity.magnitude / 6f));
                else c = Paint[body.Look];
                Draw(body.Shape, body.Position, body.Rotation, c);
            }
            if (mode == (int)Setting.Spin)
                for (int k = 0; k < 3; k++)
                {
                    var body = world.Bodies[k];
                    shapes.Trail(trails[k], Paint[k]);
                    var l = body.AngularMomentum.normalized;
                    shapes.Line(body.Position - l * 1.3f, body.Position + l * 1.3f, new Color(1f, 1f, 1f, 0.5f));
                }
            if (showContacts)
                foreach (var c in world.Contacts)
                    for (int i = 0; i < c.Count; i++)
                    {
                        Vector3 p = c.A.Position + c.Points[i].ArmA;
                        // As long as the push it takes, and drawn over everything else
                        float force = c.Points[i].Push / (Dt / world.Substeps);
                        Cross(p, 0.05f, c.A.Asleep && !c.B.Fixed || c.B.Asleep ? new Color(0.5f, 0.55f, 0.6f) : new Color(1f, 0.9f, 0.3f));
                        shapes.Line(p, p + c.Normal * Mathf.Min(1.2f, force * 0.0002f), new Color(1f, 0.35f, 0.25f));
                    }
            if (showTree)
                for (int i = 0; i < world.Tree.Count; i++)
                {
                    var node = world.Tree.Nodes[i];
                    if (node.Max.x - node.Min.x > 30f) continue; // the ones with the ground in them
                    var c = Color.HSVToRGB(node.Depth * 0.09f % 1f, 0.7f, 1f);
                    c.a = node.Child < 0 ? 0.25f : 0.6f;
                    Frame(node.Min, node.Max, c);
                }
        }

        void Cross(Vector3 p, float s, Color c)
        {
            shapes.Line(p - Vector3.right * s, p + Vector3.right * s, c);
            shapes.Line(p - Vector3.up * s, p + Vector3.up * s, c);
            shapes.Line(p - Vector3.forward * s, p + Vector3.forward * s, c);
        }

        void Frame(Vector3 lo, Vector3 hi, Color c)
        {
            for (int k = 0; k < 4; k++)
            {
                float x = (k & 1) == 0 ? lo.x : hi.x, y = (k & 2) == 0 ? lo.y : hi.y, z = (k & 2) == 0 ? lo.z : hi.z, y2 = (k & 1) == 0 ? lo.y : hi.y;
                shapes.Line(new Vector3(x, y, lo.z), new Vector3(x, y, hi.z), c);
                shapes.Line(new Vector3(x, lo.y, z), new Vector3(x, hi.y, z), c);
                shapes.Line(new Vector3(lo.x, y2, z), new Vector3(hi.x, y2, z), c);
            }
        }

        void Wire(Shape shape, Vector3 at, Quaternion turn, Color c)
        {
            foreach (var face in shape.Faces)
                for (int i = 0; i < face.Length; i++)
                {
                    int p = face[i], q = face[(i + 1) % face.Length];
                    if (p < q) shapes.Line(at + turn * shape.Points[p], at + turn * shape.Points[q], c);
                }
        }

        // ───────────────────────────── Inside GJK ─────────────────────────────

        static readonly Vector3 Left = new Vector3(-2.3f, 2f, 0f), Right = new Vector3(2.9f, 2f, 0f);

        Shape Kind(int k, int salt)
        {
            switch (k)
            {
                case 0: return Shape.Box(new Vector3(1.4f, 1f, 1.2f));
                case 1: return Solids.Tetrahedron(0.7f);
                case 2: return Solids.Octahedron(0.95f);
                case 3: return Solids.Dodecahedron(0.85f);
                case 4: return Solids.Icosahedron(0.85f);
                default: return Solids.Rock(new System.Random(seed + salt), 0.95f);
            }
        }

        void Choose()
        {
            a.Shape = Kind(first, 1); b.Shape = Kind(second, 2);
            var random = new System.Random(seed);
            a.Rotation = Solids.AnyTurn(random); b.Rotation = Solids.AnyTurn(random);
            a.Position = Vector3.zero;
            if (b.Position == Vector3.zero) b.Position = new Vector3(1.15f, 0.75f, 0.1f);
            Solve();
        }

        void Solve()
        {
            gjk.Run(a, b, Vector3.left);
            var points = new List<Vector3>();
            for (int i = 0; i < a.Shape.Points.Length; i++) for (int j = 0; j < b.Shape.Points.Length; j++) points.Add(a.Point(i) - b.Point(j));
            if (difference != null && meshes.TryGetValue(difference, out var old)) { Destroy(old); meshes.Remove(difference); }
            difference = Shape.Hull(points, out differenceAt, out differenceTurn);
        }

        Quaternion differenceTurn;

        void UpdateInside()
        {
            if (turning && !paused)
            {
                b.Rotation = Turn.Spin(b.Rotation, new Vector3(0.1f, 0.25f, 0.05f), Time.deltaTime);
                a.Rotation = Turn.Spin(a.Rotation, new Vector3(-0.06f, 0.12f, 0f), Time.deltaTime);
            }
            if (LabInput.LeftDown && !LabInput.MouseOverPanel) dragging = true;
            if (!LabInput.LeftHeld) dragging = false;
            if (dragging && cam != null)
            {
                var ray = cam.ScreenPointToRay(LabInput.MousePosition);
                if (new Plane(-cam.transform.forward, Left + b.Position).Raycast(ray, out float d)) b.Position = Vector3.ClampMagnitude(ray.GetPoint(d) - Left, 2.6f);
            }
            Solve();
            int steps = gjk.Trace.Count;
            if (stepping)
            {
                stepClock += Time.deltaTime;
                if (stepClock > 0.8f) { stepClock = 0f; step++; }
                if (step >= steps + 2) step = 0; // the last one stays a little longer
            }
            int shown = Mathf.Min(step, steps - 1);

            // On the left, the two solids
            Color touch = gjk.Overlap ? new Color(1f, 0.35f, 0.3f) : new Color(0.45f, 0.95f, 0.6f);
            Draw(a.Shape, Left, a.Rotation, Paint[1] * 0.9f);
            Draw(b.Shape, Left + b.Position, b.Rotation, Paint[2] * 0.9f);
            Wire(a.Shape, Left, a.Rotation, new Color(1f, 1f, 1f, 0.35f));
            Wire(b.Shape, Left + b.Position, b.Rotation, new Color(1f, 1f, 1f, 0.35f));
            Cross(Left + gjk.OnA, 0.09f, touch); Cross(Left + gjk.OnB, 0.09f, touch);
            Bar(Left + gjk.OnA, Left + gjk.OnB, 0.035f, touch);

            // On the right, all the points of one minus all those of the other, and the origin
            Wire(difference, Right + differenceAt, differenceTurn, new Color(0.65f, 0.72f, 0.85f, 0.55f));
            Cross(Right, 0.3f, Color.white);
            shapes.Disc(Right, 0.05f, Color.white);
            Bar(Right, Right - gjk.Normal * gjk.Distance, 0.035f, touch);
            var simplex = gjk.Trace[Mathf.Clamp(shown, 0, steps - 1)];
            var line = new Color(1f, 0.72f, 0.25f);
            for (int i = 0; i < simplex.Length; i++)
            {
                Cube(Right + simplex[i].W, 0.055f, line);
                for (int k = 0; k < i; k++) Bar(Right + simplex[i].W, Right + simplex[k].W, 0.03f, line);
            }
            for (int i = 0; i < simplex.Length; i++)
            {
                // Where each corner of the simplex comes from
                Cube(Left + simplex[i].A, 0.04f, line); Cube(Left + simplex[i].B, 0.04f, line);
            }
            Draw(floor, new Vector3(0f, -0.9f, 0f), Quaternion.identity, new Color(0.27f, 0.29f, 0.34f), true);
        }

        readonly Shape floor = Shape.Box(new Vector3(60f, 1f, 60f)), unit = Shape.Box(Vector3.one);

        void Cube(Vector3 at, float half, Color c) => Bar(at - Vector3.up * half, at + Vector3.up * half, half * 2f, c);

        void Bar(Vector3 p, Vector3 q, float wide, Color c)
        {
            float length = Vector3.Distance(p, q);
            if (length < 1e-4f) return;
            if (!meshes.TryGetValue(unit, out var mesh)) meshes[unit] = mesh = ShapeMesh.Make(unit);
            block.SetColor("_Color", c * 1.3f);
            block.SetFloat("_Ground", 0f);
            Graphics.DrawMesh(mesh, Matrix4x4.TRS((p + q) / 2f, Quaternion.FromToRotation(Vector3.up, q - p), new Vector3(wide, length, wide)), material, 0, null, 0, block, ShadowCastingMode.Off, false);
        }

        void LateUpdate()
        {
            if (cam == null) return;
            // The middle of the picture goes to the middle of what the panels leave free
            cam.ResetProjectionMatrix();
            var projection = cam.projectionMatrix;
            projection.m02 = (PanelGUI.ScreenWidth - PanelGUI.LeftInset) / Mathf.Max(1, Screen.width);
            cam.projectionMatrix = projection;
        }

        // ───────────────────────────── Panel ─────────────────────────────

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Collision 3D", "GJK, EPA and a solver of our own");
            int row = PanelGUI.Toolbar(mode < 3 ? mode : -1, new[] { "Pile (1)", "Wall (2)", "Dominoes (3)" });
            if (row >= 0 && row != mode) Use(row);
            row = PanelGUI.Toolbar(mode >= 3 ? mode - 3 : -1, new[] { "Arch (4)", "Spin (5)", "Inside GJK (6)" });
            if (row >= 0 && row + 3 != mode) Use(row + 3);
            if (mode == Inside) InsidePanel(); else WorldPanel();
            if (PanelGUI.Button(paused ? "Resume (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Restart();
            PanelGUI.End();
        }

        void WorldPanel()
        {
            PanelGUI.Header("Scene");
            if (mode != (int)Setting.Spin)
            {
                string[] names = { "Solids", "Bricks", "Dominoes", "Stones" };
                int count = PanelGUI.IntSlider(names[mode], counts[mode], 7, Most[mode]);
                if (count != counts[mode]) { counts[mode] = count; Restart(); }
                float f = PanelGUI.Slider("Friction", friction, 0f, 1f);
                float r = PanelGUI.Slider("Bounce", bounce, 0f, 0.9f);
                if (f != friction || r != bounce)
                {
                    friction = f; bounce = r;
                    foreach (var body in world.Bodies) { body.Friction = f; body.Bounce = r; }
                    world.WakeAll();
                }
                ballSpeed = PanelGUI.Slider("Speed of the ball (click)", ballSpeed, 3f, 40f, "0 m/s");
                if (mode == (int)Setting.Arch) PanelGUI.Muted("Nothing holds the stones but their weight and friction. Lower it little by little and see where it gives way.");
            }
            else PanelGUI.Muted("Three equal books in empty space. Each turns about one of its axes, all three with the same tiny nudge.");
            slow = PanelGUI.Slider("Time", slow, 0.05f, 1f, "×0.00");

            PanelGUI.Header("Solver");
            substeps = PanelGUI.IntSlider("Substeps", substeps, 1, 12);
            warm = PanelGUI.Toggle("Start from the last pushes", warm);
            if (mode != (int)Setting.Spin)
            {
                bool s = PanelGUI.Toggle("Let what is still go to sleep", sleeping);
                if (s != sleeping) { sleeping = s; world.WakeAll(); }
            }

            PanelGUI.Header("View");
            colors = PanelGUI.Toolbar(colors, new[] { "Solids", "Islands", "Speed" });
            showContacts = PanelGUI.Toggle("Contacts and their push (C)", showContacts);
            showTree = PanelGUI.Toggle("Tree of boxes (T)", showTree);

            PanelGUI.Header("Measured");
            if (mode == (int)Setting.Spin)
            {
                LineChart.Draw(PanelGUI.Reserve(120), tumble, format: "0.0", caption: "1: its axis points where it began; −1: the other way round");
                PanelGUI.Muted("The longest and the shortest axis hold. The middle one (blue) turns over again and again, though nothing touches it.");
                for (int k = 0; k < 3; k++) PanelGUI.Value(k == 0 ? "Energy, long axis" : k == 1 ? "Energy, middle axis" : "Energy, short axis", $"{world.Bodies[k].Energy:0.0} J", Paint[k]);
            }
            else
            {
                PanelGUI.Value("Awake", $"{world.Awake} of {Solid}");
                PanelGUI.Value("Pairs of boxes · contacts", $"{world.Pairs} · {world.Contacts.Count}");
                PanelGUI.Value("Steps of GJK per pair", $"{world.GjkSteps:0.0}");
                PanelGUI.Value("Groups", $"{world.Islands}");
            }
            PanelGUI.Value("Each step", $"{ms:0.0} ms");
        }

        int Solid { get { int n = 0; foreach (var body in world.Bodies) if (!body.Fixed) n++; return n; } }

        void InsidePanel()
        {
            PanelGUI.Header("Solids");
            int x = first, y = second;
            for (int r = 0; r < 2; r++)
            {
                var names = new[] { Kinds[r * 3], Kinds[r * 3 + 1], Kinds[r * 3 + 2] };
                int k = PanelGUI.Toolbar(x / 3 == r ? x % 3 : -1, names);
                if (k >= 0) x = r * 3 + k;
            }
            PanelGUI.Muted("Blue, and yellow:");
            for (int r = 0; r < 2; r++)
            {
                var names = new[] { Kinds[r * 3], Kinds[r * 3 + 1], Kinds[r * 3 + 2] };
                int k = PanelGUI.Toolbar(y / 3 == r ? y % 3 : -1, names);
                if (k >= 0) y = r * 3 + k;
            }
            if (x != first || y != second) { first = x; second = y; Choose(); }
            PanelGUI.Muted("Left drag moves the yellow one.");
            turning = PanelGUI.Toggle("Turn them slowly", turning);

            PanelGUI.Header("Steps");
            stepping = PanelGUI.Toggle("Go through them", stepping);
            int steps = gjk.Trace.Count, shown = Mathf.Min(step, steps - 1) + 1;
            int chosen = PanelGUI.IntSlider("Simplex", shown, 1, Mathf.Max(2, steps));
            if (chosen != shown) { step = chosen - 1; stepping = false; }

            PanelGUI.Header("Measured");
            PanelGUI.Value(gjk.Overlap ? "How deep" : "Distance", $"{Mathf.Abs(gjk.Distance) * 100f:0.0} cm", gjk.Overlap ? new Color(1f, 0.45f, 0.4f) : new Color(0.45f, 0.95f, 0.6f));
            PanelGUI.Value("Steps of GJK · EPA", $"{gjk.Steps} · {gjk.EpaSteps}");
            PanelGUI.Value("Corners of the difference", $"{difference.Points.Length} of {a.Shape.Points.Length * b.Shape.Points.Length}");
            PanelGUI.Muted("On the right, every point of the blue one minus every point of the yellow one. The solids overlap exactly when the origin (the white cross) is inside. " +
                           "GJK never builds that shape: it asks for its farthest corner in a direction and walks towards the origin with four corners at most, in orange.");
        }
    }
}
