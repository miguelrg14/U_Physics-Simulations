// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PhysicsSim.Collision3D;
using PhysicsSim.Shared;

namespace PhysicsSim.Ragdoll
{
    /// <summary> Dolls that keep their feet with the torque of their joints, get pushed, walk, ride a train and fall </summary>
    [DemoScene("RD_Ragdoll")]
    public class RagdollDemo : MonoBehaviour
    {
        enum Scene { Pushes, Walk, Train, Falls, Stairs }

        const float Dt = 1f / 120f;
        static readonly Color Back = new Color(0.075f, 0.085f, 0.115f);
        static readonly Color[] Skins = { new Color(1f, 0.78f, 0.3f), new Color(0.4f, 0.78f, 1f), new Color(1f, 0.48f, 0.42f) };
        static readonly Color CaptureInk = new Color(1f, 0.3f, 0.3f), PressureInk = new Color(0.35f, 0.95f, 0.6f), FeetInk = new Color(0.55f, 0.8f, 1f), StepInk = new Color(1f, 0.85f, 0.3f);

        Scene scene;
        World world;
        readonly List<Doll> dolls = new List<Doll>();
        readonly List<string> names = new List<string>();
        readonly List<Body> balls = new List<Body>();
        float accumulator, time, ms, nextThrow, sideways;
        float ballPush = 36f, pace = 0.8f, brake = 1.2f, slow = 1f;
        bool paused, brain = true, muscles, alone = true, canStep = true, crane = true, covers = true;
        float turned, trainSpeed, trainPull, rails;
        Body held; Vector3 heldAt, heldTo; float heldFar;
        int nextBall, fallen;
        bool wasDown;

        Mesh[] meshes;
        readonly Dictionary<Shape, Mesh> solids = new Dictionary<Shape, Mesh>();
        Material material; MaterialPropertyBlock block; ShapeBatch shapes;
        Light sun; Camera cam; OrbitCamera orbit;
        UniversalRenderPipelineAsset pipeline; float shadowDistance;
        readonly Shape floor = Shape.Box(new Vector3(80f, 1f, 80f)), unit = Shape.Box(Vector3.one), ball = Shape.Ball(0.13f);
        readonly ChartSeries point = new ChartSeries(new Color32(255, 85, 85, 255), 360), foot = new ChartSeries(new Color32(90, 240, 155, 255), 360);

        void Awake()
        {
            material = new Material(Shader.Find("Hidden/PhysicsSim/Solid")) { hideFlags = HideFlags.HideAndDontSave };
            material.SetColor("_Haze", Back);
            block = new MaterialPropertyBlock(); shapes = new ShapeBatch(); meshes = DollMesh.Make();
            sun = FindFirstObjectByType<Light>();
            if (sun == null) sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.transform.rotation = Quaternion.Euler(48f, -165f, 0f);
            pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null) { shadowDistance = pipeline.shadowDistance; pipeline.shadowDistance = 16f; }
            cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false; cam.fieldOfView = 36f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 120f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Back;
                if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
                orbit.MinDistance = 1.2f; orbit.MaxDistance = 25f;
            }
            var args = Environment.GetCommandLineArgs(); int at = Array.IndexOf(args, "-rdScene"), first = 0;
            if (at >= 0 && at + 1 < args.Length) int.TryParse(args[at + 1], out first);
            muscles = Array.IndexOf(args, "-rdMuscles") >= 0;
            Use((Scene)first);
        }

        void OnDestroy()
        {
            if (pipeline != null) pipeline.shadowDistance = shadowDistance;
            foreach (var m in meshes) Destroy(m);
            foreach (var m in solids.Values) Destroy(m);
            Destroy(material); shapes?.Dispose();
        }

        // ───────────────────────────── Scenes ─────────────────────────────

        void Use(Scene to)
        {
            scene = to; Restart();
            if (orbit == null) return;
            switch (scene)
            {
                case Scene.Pushes: View(new Vector3(0f, 0.85f, 0f), 4.4f, 160f, 16f); break;
                case Scene.Walk: View(new Vector3(0f, 0.85f, 0f), 5f, 130f, 16f); break;
                case Scene.Train: View(new Vector3(0f, 0.9f, 0f), 7f, 118f, 13f); break;
                case Scene.Falls: View(new Vector3(0f, 0.7f, 0.4f), 6.4f, 125f, 16f); break;
                default: View(new Vector3(0f, 1.1f, 1.9f), 9f, 125f, 15f); break;
            }
        }

        void View(Vector3 target, float far, float yaw, float pitch) { orbit.Target = target; orbit.Distance = far; orbit.Yaw = yaw; orbit.Pitch = pitch; }

        Doll Add(string name, Vector3 at, float heading = 0f) { var d = new Doll(world, at, heading) { Crane = crane, Covers = covers, Steps = canStep }; dolls.Add(d); names.Add(name); return d; }

        void Restart()
        {
            world = new World { Sleeping = false }; dolls.Clear(); names.Clear(); balls.Clear(); held = null; nextBall = 0;
            time = accumulator = 0f; nextThrow = 2.2f; turned = trainSpeed = trainPull = rails = 0f; fallen = 0; wasDown = false; point.Clear(); foot.Clear();
            if (scene == Scene.Stairs)
            {
                const int steps = 12; const float rise = 0.18f, tread = 0.3f;
                for (int i = 0; i < steps; i++)
                {
                    float top = rise * (steps - 1 - i), deep = i == 0 ? 2.4f : i == steps - 1 ? 14f : tread, high = top + 1f;
                    float z = i == 0 ? -0.9f : i == steps - 1 ? tread * (i - 0.5f) + deep / 2f : tread * i;
                    var b = world.Add(Shape.Box(new Vector3(i == steps - 1 ? 30f : 4.6f, high, deep)), new Vector3(0f, top - high / 2f, z), Quaternion.identity, 0f); b.Friction = 0.7f; b.Look = i == steps - 1 ? -1 : -2;
                }
                float up = rise * (steps - 1);
                Add("Limp", new Vector3(-1.2f, up, -0.2f)); Add("Covers itself", new Vector3(1.2f, up, -0.2f));
                foreach (var d in dolls) d.Crane = false;
                dolls[1].Covers = true; dolls[1].Steps = false;
                return;
            }
            var ground = world.Add(floor, new Vector3(0f, -0.5f, 0f), Quaternion.identity, 0f); ground.Friction = 0.9f; ground.Look = -1;
            switch (scene)
            {
                case Scene.Pushes: Add("Doll", Vector3.zero); break;
                case Scene.Walk: Add("Doll", new Vector3(3f, 0f, 0f)); break;
                case Scene.Train: Add("Takes steps", new Vector3(0f, 0f, -0.9f)); Add("Feet planted", new Vector3(0f, 0f, 0.9f)).Steps = false; break;
                case Scene.Falls:
                    Add("Limp", new Vector3(-1.3f, 0f, 0f)); Add("Lets go", Vector3.zero).Covers = false; Add("Covers itself", new Vector3(1.3f, 0f, 0f)).Covers = true;
                    foreach (var d in dolls) d.Crane = false;
                    break;
            }
        }

        // ───────────────────────────── Update ─────────────────────────────

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R)) Restart();
            for (int i = 0; i < 5; i++) if (LabInput.KeyDown(Key.Digit1 + i)) Use((Scene)i);
            if (LabInput.KeyDown(Key.B)) brain = !brain;
            if (LabInput.KeyDown(Key.M)) muscles = !muscles;
            if (LabInput.KeyDown(Key.L)) { bool limp = !dolls[0].Limp; foreach (var d in dolls) d.Limp = limp; }
            Mouse();
            if (!paused) accumulator = Mathf.Min(accumulator + Time.deltaTime * slow, Dt * 4f);
            while (!paused && accumulator >= Dt)
            {
                accumulator -= Dt; time += Dt;
                long start = Stopwatch.GetTimestamp();
                Direct();
                foreach (var d in dolls) d.Think(Dt);
                Pull();
                world.Step(Dt);
                ms = Mathf.Lerp(ms, (Stopwatch.GetTimestamp() - start) * 1000f / Stopwatch.Frequency, 0.05f);
                var one = dolls[0]; var middle = (one[Part.FootL].Position + one[Part.FootR].Position) / 2f; var ahead = new Vector3(Mathf.Sin(one.Heading), 0f, Mathf.Cos(one.Heading));
                point.Add(time, Mathf.Clamp(Vector3.Dot(one.Capture - middle, ahead) * 100f, -60f, 60f)); foot.Add(time, Mathf.Clamp(Vector3.Dot(one.Pressure - middle, ahead) * 100f, -60f, 60f));
            }
            Draw();
        }

        /// <summary> What happens in each scene without anybody touching anything </summary>
        void Direct()
        {
            var one = dolls[0];
            bool down = one.Mood == Mood.Falling || one.Mood == Mood.Lying || one.Mood == Mood.Lifted;
            if (down && !wasDown) fallen++;
            wasDown = down;
            switch (scene)
            {
                case Scene.Pushes:
                    one.Steps = canStep; one.Crane = crane; one.Covers = covers;
                    if (alone && time > nextThrow)
                    {
                        nextThrow = time + 2.6f; if (down) break;
                        // From all around, each time from another side
                        sideways += 2.4f; float push = ballPush;
                        Throw(one[Part.Chest].Position, new Vector3(Mathf.Sin(sideways), 0f, Mathf.Cos(sideways)), push);
                    }
                    break;
                case Scene.Walk:
                    one.Steps = true; one.Crane = crane; one.Covers = covers;
                    bool keys = LabInput.KeyHeld(Key.W) || LabInput.KeyHeld(Key.S) || LabInput.KeyHeld(Key.A) || LabInput.KeyHeld(Key.D) || LabInput.KeyHeld(Key.UpArrow) || LabInput.KeyHeld(Key.LeftArrow) || LabInput.KeyHeld(Key.RightArrow) || LabInput.KeyHeld(Key.DownArrow);
                    if (keys) alone = false;
                    if (down || time < 0.6f) { one.Wish = Vector3.zero; if (!down) break; turned = one.Heading; break; }
                    float go = 0f;
                    if (alone)
                    {
                        // Around a circle of three metres
                        Vector3 c = one.Centre; float a = Mathf.Atan2(c.x, c.z) - 0.45f; Vector3 to = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 3f - c;
                        turned = Mathf.MoveTowardsAngle(turned * Mathf.Rad2Deg, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 70f * Dt) * Mathf.Deg2Rad; go = 1f;
                    }
                    else
                    {
                        if (LabInput.KeyHeld(Key.A) || LabInput.KeyHeld(Key.LeftArrow)) turned -= 1.1f * Dt;
                        if (LabInput.KeyHeld(Key.D) || LabInput.KeyHeld(Key.RightArrow)) turned += 1.1f * Dt;
                        if (LabInput.KeyHeld(Key.W) || LabInput.KeyHeld(Key.UpArrow)) go = 1f;
                        if (LabInput.KeyHeld(Key.S) || LabInput.KeyHeld(Key.DownArrow)) go = -0.5f;
                    }
                    one.Heading = turned; one.Wish = new Vector3(Mathf.Sin(turned), 0f, Mathf.Cos(turned)) * (go * pace);
                    break;
                case Scene.Train:
                    // Off, on its way, brakes, station
                    float t = Mathf.Repeat(time - 1.5f, 14f); float want = time < 1.5f ? 0f : t < 4f ? brake : t < 7f ? 0f : t < 11f ? -brake : 0f;
                    trainPull = Mathf.MoveTowards(trainPull, want, brake * 2.5f * Dt); trainSpeed = Mathf.Max(0f, trainSpeed + trainPull * Dt); rails += trainSpeed * Dt;
                    // Seen from inside, a train that speeds up is one where down is a little backwards
                    world.Gravity = new Vector3(0f, -9.81f, -trainPull);
                    dolls[0].Crane = dolls[1].Crane = crane; dolls[0].Covers = dolls[1].Covers = covers;
                    break;
                default:
                    if (time > 1f && time - Dt <= 1f)
                    {
                        float push = scene == Scene.Stairs ? 165f : 150f;
                        foreach (var d in dolls) d.Blow(Part.Chest, new Vector3(0f, 0f, push));
                        dolls[0].Limp = true;
                    }
                    if (alone && time > (scene == Scene.Stairs ? 8f : 6f)) { Restart(); }
                    break;
            }
        }

        void Throw(Vector3 to, Vector3 way, float push)
        {
            const float mass = 4f; float speed = push / mass * 0.75f, far = 2.6f, late = far / speed;
            Body b;
            if (balls.Count < 10) { b = world.Add(ball, Vector3.zero, Quaternion.identity, mass / ball.Volume); balls.Add(b); b.Look = -3; b.Friction = 0.5f; b.Drag = 1.5f; b.Bounce = 0.3f; }
            else { b = balls[nextBall]; nextBall = (nextBall + 1) % balls.Count; }
            b.Position = to - way * far; b.Velocity = way * speed + Vector3.up * (9.81f * late / 2f); b.Spin = Vector3.zero; b.Place();
        }

        void Mouse()
        {
            if (cam == null) return;
            var ray = cam.ScreenPointToRay(LabInput.MousePosition);
            if (LabInput.LeftDown && !LabInput.MouseOverPanel)
            {
                var body = world.Hit(ray.origin, ray.direction, out float far);
                if (body != null && body.Look >= 0) { held = body; heldFar = far; heldAt = Turn.Back(body.Rotation) * (ray.GetPoint(far) - body.Position); }
                else
                {
                    // Towards whoever is nearest to the line of the mouse
                    Doll near = dolls[0]; float best = float.MaxValue;
                    foreach (var d in dolls) { float off = Vector3.Cross(ray.direction, d.Centre - ray.origin).magnitude; if (off < best) { best = off; near = d; } }
                    Vector3 way = ray.direction; way.y = 0f; Throw(near[Part.Chest].Position, way.normalized, ballPush);
                }
            }
            if (!LabInput.LeftHeld) held = null;
            if (held != null) heldTo = ray.GetPoint(heldFar);
        }

        void Pull()
        {
            if (held == null) return;
            Vector3 arm = held.Rotation * heldAt, at = held.Position + arm, v = held.Velocity + Vector3.Cross(held.Spin, arm);
            Vector3 f = Vector3.ClampMagnitude((heldTo - at) * 900f - v * 60f, 450f);
            held.Velocity += f * (held.InvMass * Dt); held.Spin += held.Turned(Vector3.Cross(arm, f)) * Dt;
        }

        // ───────────────────────────── Drawing ─────────────────────────────

        void Solid(Mesh mesh, Matrix4x4 at, Color color, bool ground = false, bool shade = true)
        {
            block.SetColor("_Color", color); block.SetFloat("_Ground", ground ? 1f : 0f);
            Graphics.DrawMesh(mesh, at, material, 0, null, 0, block, shade && !ground ? ShadowCastingMode.On : ShadowCastingMode.Off, true);
        }

        Mesh Of(Shape s) { if (!solids.TryGetValue(s, out var m)) solids[s] = m = ShapeMesh.Make(s); return m; }
        void Block(Vector3 at, Vector3 size, Color c, bool shade = true) => Solid(Of(unit), Matrix4x4.TRS(at, Quaternion.identity, size), c, false, shade);
        void Rod(Vector3 p, Vector3 q, float wide, Color c) { float l = (q - p).magnitude; if (l > 1e-4f) Solid(Of(unit), Matrix4x4.TRS((p + q) / 2f, Quaternion.FromToRotation(Vector3.up, q - p), new Vector3(wide, l, wide)), c); }

        void Draw()
        {
            material.SetVector("_SunDirection", -sun.transform.forward);
            shapes.Clear();
            foreach (var b in world.Bodies)
            {
                if (b.Look >= 0) continue;
                var at = Matrix4x4.TRS(b.Position, b.Rotation, Vector3.one);
                if (b.Look == -3) Solid(Of(b.Shape), at, new Color(0.85f, 0.32f, 0.36f));
                else if (b.Look == -2) Solid(Of(b.Shape), at, (world.Bodies.IndexOf(b) & 1) == 0 ? new Color(0.36f, 0.4f, 0.48f) : new Color(0.42f, 0.46f, 0.54f));
                else if (scene == Scene.Train) Wagon();
                else Solid(Of(b.Shape), at, new Color(0.27f, 0.29f, 0.34f), true);
            }
            for (int k = 0; k < dolls.Count; k++)
            {
                var d = dolls[k]; var skin = Skins[k % Skins.Length];
                for (int i = 0; i < 13; i++)
                {
                    var c = skin;
                    if (muscles) c = i == 0 ? new Color(0.45f, 0.45f, 0.48f) : Color.Lerp(new Color(0.36f, 0.4f, 0.5f), new Color(1f, 0.25f, 0.12f), Mathf.Clamp01(d.Joints[i].Effort / 160f));
                    Solid(meshes[i], Matrix4x4.TRS(d.Parts[i].Position, d.Parts[i].Rotation, Vector3.one), c);
                }
                if (d.Hooked) Winch(d);
                if (brain) Thoughts(d);
            }
            if (held != null) { Vector3 p = held.Position + held.Rotation * heldAt; Rod(p, heldTo, 0.012f, new Color(1f, 1f, 1f)); }
            shapes.Render();
        }

        void Winch(Doll d)
        {
            Vector3 strap = d[Part.Chest].Position + d[Part.Chest].Rotation * new Vector3(0f, 0.2f, -0.06f), top = new Vector3(d.Hook.x, d.Ground + 3.1f, d.Hook.z);
            Rod(strap, top, 0.014f, new Color(0.75f, 0.77f, 0.8f)); Rod(strap - Vector3.up * 0.03f, strap + Vector3.up * 0.05f, 0.04f, new Color(0.9f, 0.75f, 0.2f));
            Block(top, new Vector3(0.3f, 0.16f, 0.22f), new Color(0.9f, 0.7f, 0.18f)); Block(top + Vector3.up * 0.13f, new Vector3(9f, 0.1f, 0.12f), new Color(0.35f, 0.37f, 0.42f));
        }

        void Wagon()
        {
            Color boards = new Color(0.46f, 0.36f, 0.28f), steel = new Color(0.62f, 0.65f, 0.7f), paint = new Color(0.2f, 0.42f, 0.5f);
            for (int i = -5; i <= 5; i++) Block(new Vector3(i * 0.22f, -0.05f, 0f), new Vector3(0.21f, 0.1f, 7f), i % 2 == 0 ? boards : boards * 1.12f);
            Block(new Vector3(0f, -0.2f, 0f), new Vector3(2.5f, 0.2f, 7.1f), paint);
            foreach (float x in new[] { -1.15f, 1.15f }) { for (int i = -3; i <= 3; i++) Rod(new Vector3(x, 0f, i * 1.1f), new Vector3(x, x < 0f ? 0.95f : 0.35f, i * 1.1f), 0.04f, steel); Rod(new Vector3(x, x < 0f ? 0.95f : 0.35f, -3.4f), new Vector3(x, x < 0f ? 0.95f : 0.35f, 3.4f), 0.05f, steel); }
            foreach (float z in new[] { -2.6f, -1.8f, 1.8f, 2.6f })
                foreach (float x in new[] { -0.72f, 0.72f })
                    Solid(Wheel, Matrix4x4.TRS(new Vector3(x, -0.52f, z), Quaternion.Euler(rails / 0.3f * Mathf.Rad2Deg, 0f, 90f), Vector3.one), new Color(0.3f, 0.32f, 0.36f));
            Solid(Of(floor), Matrix4x4.Translate(new Vector3(0f, -1.42f, 0f)), new Color(0.3f, 0.31f, 0.3f), true);
            for (int i = 0; i < 44; i++) { float z = Mathf.Repeat(i * 0.75f - rails, 33f) - 16.5f; Block(new Vector3(0f, -0.9f, z), new Vector3(2.2f, 0.08f, 0.24f), new Color(0.36f, 0.27f, 0.2f)); }
            foreach (float x in new[] { -0.72f, 0.72f }) Block(new Vector3(x, -0.835f, 0f), new Vector3(0.07f, 0.09f, 33f), steel);
            for (int i = 0; i < 5; i++)
            {
                float z = Mathf.Repeat(i * 7f - rails, 35f) - 17.5f; Color post = new Color(0.45f, 0.36f, 0.28f);
                Rod(new Vector3(3.4f, -0.92f, z), new Vector3(3.4f, 3.2f, z), 0.13f, post); Rod(new Vector3(3.8f, 2.9f, z), new Vector3(3f, 2.9f, z), 0.09f, post);
            }
        }

        Mesh wheel; Mesh Wheel { get { if (wheel == null) { var s = Solids.Prism(28, 0.3f, 0.3f, 0.12f); wheel = Of(s); } return wheel; } }

        /// <summary> Lines are one pixel wide: several side by side </summary>
        void Thick(Vector3 a, Vector3 b, Color c)
        {
            Vector3 way = b - a, side = Mathf.Abs(way.y) > 0.5f * way.magnitude ? cam.transform.right : Vector3.Cross(way, Vector3.up).normalized;
            for (int i = -2; i <= 2; i++) shapes.Line(a + side * (i * 0.0018f), b + side * (i * 0.0018f), c);
        }

        void Flat(Vector3 at, float r, Color c) { for (int i = 0; i < 3; i++) Ring(at, r - i * 0.006f, c); }
        void Ring(Vector3 at, float r, Color c)
        {
            const int n = 28; Vector3 before = at + new Vector3(r, 0f, 0f);
            for (int i = 1; i <= n; i++) { float a = i * Mathf.PI * 2f / n; Vector3 p = at + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r); Thick(before, p, c); before = p; }
        }

        /// <summary> What it is thinking about: the point where it would come to rest, the pressure and the place for the foot </summary>
        void Thoughts(Doll d)
        {
            if (d.Mood != Mood.Standing && d.Mood != Mood.Stepping || d.Limp) return;
            float y = d.Ground + 0.008f; Vector3 Low(Vector3 v) => new Vector3(v.x, y, v.z);
            var corners = new List<Vector3>();
            for (int s = 0; s < 2; s++)
            {
                if (d.Mood == Mood.Stepping && s == d.Swing) continue;
                var f = d[s == 0 ? Part.FootL : Part.FootR];
                foreach (var c in new[] { new Vector3(-0.05f, 0f, -0.125f), new Vector3(0.05f, 0f, -0.125f), new Vector3(0.05f, 0f, 0.125f), new Vector3(-0.05f, 0f, 0.125f) }) corners.Add(Low(f.Position + f.Rotation * c));
            }
            var hull = Around(corners);
            for (int i = 0; i < hull.Count; i++) Thick(hull[i], hull[(i + 1) % hull.Count], FeetInk);
            Vector3 p = Low(d.Pressure), xi = Low(d.Capture), com = Low(d.Centre);
            Flat(p, 0.03f, PressureInk); Flat(xi, 0.045f, CaptureInk);
            Thick(xi - Vector3.right * 0.07f, xi + Vector3.right * 0.07f, CaptureInk); Thick(xi - Vector3.forward * 0.07f, xi + Vector3.forward * 0.07f, CaptureInk);
            Thick(com, xi, CaptureInk); Thick(p, d.Centre, new Color(PressureInk.r, PressureInk.g, PressureInk.b, 0.7f));
            Thick(com, d.Centre, new Color(1f, 1f, 1f, 0.25f));
            if (d.Mood == Mood.Stepping)
            {
                Vector3 to = Low(d.Foothold); float h = d.Heading; Vector3 r = new Vector3(Mathf.Cos(h), 0f, -Mathf.Sin(h)) * 0.05f, f = new Vector3(Mathf.Sin(h), 0f, Mathf.Cos(h)) * 0.125f;
                Thick(to - r - f, to + r - f, StepInk); Thick(to + r - f, to + r + f, StepInk); Thick(to + r + f, to - r + f, StepInk); Thick(to - r + f, to - r - f, StepInk);
            }
        }

        static List<Vector3> Around(List<Vector3> p)
        {
            p.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z)); var h = new List<Vector3>();
            for (int pass = 0; pass < 2; pass++)
            {
                int first = h.Count;
                foreach (var q in p) { while (h.Count >= first + 2 && (h[h.Count - 1].x - h[h.Count - 2].x) * (q.z - h[h.Count - 2].z) - (h[h.Count - 1].z - h[h.Count - 2].z) * (q.x - h[h.Count - 2].x) <= 0f) h.RemoveAt(h.Count - 1); h.Add(q); }
                h.RemoveAt(h.Count - 1); p.Reverse();
            }
            return h;
        }

        void LateUpdate()
        {
            if (cam == null) return;
            if (orbit != null && (scene == Scene.Walk || scene == Scene.Pushes) && !paused)
            {
                Vector3 to = dolls[0].Centre; to.y = 0.85f; orbit.Target = Vector3.Lerp(orbit.Target, to, 1f - Mathf.Exp(-Time.deltaTime * 2.5f));
            }
            cam.ResetProjectionMatrix();
            var projection = cam.projectionMatrix;
            projection.m02 = (PanelGUI.ScreenWidth - PanelGUI.LeftInset) / Mathf.Max(1, Screen.width);
            cam.projectionMatrix = projection;
        }

        // ───────────────────────────── Panel ─────────────────────────────

        static string Doing(Doll d)
        {
            if (d.Limp) return "limp";
            switch (d.Mood) { case Mood.Standing: return "standing"; case Mood.Stepping: return "taking a step"; case Mood.Falling: return "falling"; case Mood.Lying: return "lying"; default: return "on the hook"; }
        }

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Ragdoll", "It stays up by the torque of its joints");
            int row = PanelGUI.Toolbar((int)scene < 3 ? (int)scene : -1, new[] { "Pushes (1)", "Walk (2)", "Train (3)" });
            if (row >= 0 && row != (int)scene) Use((Scene)row);
            row = PanelGUI.Toolbar((int)scene >= 3 ? (int)scene - 3 : -1, new[] { "Falls (4)", "Stairs (5)" });
            if (row >= 0 && row + 3 != (int)scene) Use((Scene)(row + 3));

            PanelGUI.Header("Scene");
            switch (scene)
            {
                case Scene.Pushes:
                    PanelGUI.Muted("Drag the doll to pull it. Click anywhere else to throw a ball at it.");
                    alone = PanelGUI.Toggle("Balls by themselves", alone);
                    ballPush = PanelGUI.Slider("Ball", ballPush, 8f, 90f, "0 kg·m/s"); canStep = PanelGUI.Toggle("It may take steps", canStep); break;
                case Scene.Walk:
                    PanelGUI.Muted("WASD or arrows to lead it.");
                    alone = PanelGUI.Toggle("Around by itself", alone);
                    pace = PanelGUI.Slider("Pace", pace, 0.2f, 0.9f, "0.0 m/s"); break;
                case Scene.Train:
                    brake = PanelGUI.Slider("Speeds up and brakes at", brake, 0.3f, 2.5f, "0.0 m/s²");
                    PanelGUI.Value("Train", $"{trainSpeed * 3.6f:0} km/h"); break;
                default: alone = PanelGUI.Toggle("Again and again", alone); break;
            }
            if (scene < Scene.Falls) { crane = PanelGUI.Toggle("A crane picks it up", crane); covers = PanelGUI.Toggle("It covers itself when falling", covers); }
            slow = PanelGUI.Slider("Time", slow, 0.05f, 1f, "×0.00");

            PanelGUI.Header("View");
            brain = PanelGUI.Toggle("What it thinks (B)", brain);
            muscles = PanelGUI.Toggle("Effort of each joint (M)", muscles);

            PanelGUI.Header("Measured");
            for (int i = 0; i < dolls.Count; i++) PanelGUI.Value(names[i], Doing(dolls[i]), Skins[i % 3]);
            if (scene >= Scene.Falls)
            {
                for (int i = 0; i < dolls.Count; i++) PanelGUI.Value("Head hits at", $"{dolls[i].HeadHit:0.0} m/s", Skins[i % 3]);
                PanelGUI.Muted(scene == Scene.Falls ? "All three get the same shove. The first goes limp there and then, the second when it is already lost, and the third puts its arms out and tucks its chin in." : "The same shove at the top. One goes limp and the other keeps its arms and legs between itself and the steps.");
            }
            else
            {
                PanelGUI.Value("Steps · falls", $"{dolls[0].Taken} · {fallen}");
                if (scene == Scene.Walk) { Vector3 v = dolls[0].Speed; v.y = 0f; PanelGUI.Value("Speed", $"{v.magnitude:0.00} m/s"); }
                LineChart.Draw(PanelGUI.Reserve(110), new[] { point, foot }, format: "0", caption: "Ahead of the feet, cm. Red: where it would stop. Green: pressure");
                PanelGUI.Muted("Pressure is always further out than the red point, to send it back. When the point leaves the blue outline, there is no pressure that can, and a foot has to go there.");
            }
            PanelGUI.Value("Each step, 120 a second", $"{ms:0.00} ms");
            if (PanelGUI.Button(dolls[0].Limp && scene < Scene.Falls ? "Wake it up (L)" : "Go limp (L)")) { bool limp = !dolls[0].Limp; foreach (var d in dolls) d.Limp = limp; }
            if (PanelGUI.Button(paused ? "Resume (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Restart();
            PanelGUI.End();
        }
    }
}
