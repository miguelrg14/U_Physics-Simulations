// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PhysicsSim.Shared;

namespace PhysicsSim.Vehicle
{
    /// <summary> A car whose behaviour comes out of its four tyres: on a circuit, in a circle, braking and over bumps </summary>
    [DemoScene("VE_Vehicle")]
    public class VehicleDemo : MonoBehaviour
    {
        enum Mode { Circuit, Circle, Brakes, Bumps }
        enum View { Chase, Free, Above }

        sealed class Entry
        {
            public Car Car = new Car();
            public Driver Driver;
            public Color Color;
            public string Name;
            public ChartSeries Series;
            public Vector3 Start;
            public readonly Vector3[] Last = new Vector3[4];
            public readonly float[] Dark = new float[4];
            public bool Over;
            public float Result;
        }

        struct Puff { public Vector3 At, Speed; public float Age, Size; }

        const float Dt = 1f / 60f;
        static readonly Color Haze = new Color(0.62f, 0.72f, 0.82f);
        static readonly Color[] Paint = { new Color(0.86f, 0.2f, 0.12f), new Color(0.16f, 0.45f, 0.82f), new Color(0.95f, 0.68f, 0.14f), new Color(0.3f, 0.68f, 0.42f) };
        static readonly Color[] Ink = { new Color32(240, 98, 76, 255), new Color32(92, 164, 240, 255), new Color32(245, 191, 77, 255), new Color32(104, 205, 134, 255) };
        static readonly Rect Land = new Rect(-230f, -190f, 470f, 390f);

        Mode mode;
        View view;
        readonly List<Entry> cars = new List<Entry>();
        Circuit road, middle;
        IGround ground;
        readonly Plain plain = new Plain();
        bool pilot = true, rival = true, forces, line = true;
        float grip = Circuit.Asphalt, brakeSpeed = 100f, slow = 1f, turnRadius = 30f;
        float accumulator, time, ms, keySteer, still;
        readonly Car setup = new Car();

        Mesh body, wheel, land, tarmac, lineMesh, trees, floor;
        Material solid, roadMaterial;
        MaterialPropertyBlock block;
        ShapeBatch shapes;
        SkidMarks skid;
        readonly List<Puff> puffs = new List<Puff>();
        readonly List<Vector3> ring = new List<Vector3>();
        readonly System.Random random = new System.Random(1);
        readonly Vector2[] pulls = new Vector2[240];
        int pull;
        Light sun;
        Camera cam;
        OrbitCamera orbit;
        UniversalRenderPipelineAsset pipeline;
        float shadowDistance;
        readonly ChartSeries pace = new ChartSeries(new Color(0.55f, 0.6f, 0.7f, 0.8f), 700), real = new ChartSeries(Ink[0], 700);

        void Awake()
        {
            var shader = Shader.Find("Hidden/PhysicsSim/Vehicle");
            solid = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            roadMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            roadMaterial.SetFloat("_Bias", -1f);
            block = new MaterialPropertyBlock();
            shapes = new ShapeBatch();
            skid = new SkidMarks();
            body = CarMesh.Body(); wheel = CarMesh.Wheel();
            road = new Circuit(); middle = new Circuit(false);
            sun = FindFirstObjectByType<Light>();
            if (sun == null) sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(38f, -50f, 0f);
            pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null) { shadowDistance = pipeline.shadowDistance; pipeline.shadowDistance = 70f; }
            cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false;
                cam.fieldOfView = 50f;
                cam.nearClipPlane = 0.2f;
                cam.farClipPlane = 900f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Haze;
                if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
                orbit.MinDistance = 2.5f;
                orbit.MaxDistance = 260f;
            }
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-veMode");
            int first = 0;
            if (at >= 0 && at + 1 < args.Length) int.TryParse(args[at + 1], out first);
            forces = Array.IndexOf(args, "-veForces") >= 0;
            if (Array.IndexOf(args, "-veWet") >= 0) SetGrip(0.6f);
            Use((Mode)first);
            if (Array.IndexOf(args, "-veAbove") >= 0) Look(View.Above);
            // To take the picture at the same moment on any machine
            at = Array.IndexOf(args, "-veAhead");
            if (at >= 0 && at + 1 < args.Length && float.TryParse(args[at + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float ahead))
                for (int i = 0; i < ahead / Dt; i++) StepAll();
        }

        void OnDestroy()
        {
            if (pipeline != null) pipeline.shadowDistance = shadowDistance;
            foreach (var m in new[] { body, wheel, land, tarmac, lineMesh, trees, floor, skid?.Mesh }) if (m != null) Destroy(m);
            Destroy(solid); Destroy(roadMaterial);
            shapes?.Dispose();
        }

        // ───────────────────────────── Setting up ─────────────────────────────

        void Use(Mode to)
        {
            mode = to;
            if (floor != null) { Destroy(floor); floor = null; }
            plain.Friction = (x, z) => Circuit.Asphalt;
            plain.Shape = (x, z) => 0f;
            ground = mode == Mode.Circuit ? road : (IGround)plain;
            switch (mode)
            {
                case Mode.Circuit:
                    if (land == null)
                    {
                        land = Scenery.Ground(road, Land, 2f, 2f, (x, z) => Color.white);
                        tarmac = Scenery.Road(road);
                        trees = Scenery.Trees(road, Land, 5);
                        }
                    break;
                case Mode.Circle: floor = Floor(new Rect(-240f, -240f, 480f, 480f), 8f, 8f); break;
                case Mode.Brakes:
                    plain.Friction = (x, z) => x > 0f ? 0.45f : Circuit.Asphalt;
                    floor = Floor(new Rect(-150f, -150f, 300f, 460f), 1.5f, 6f);
                    break;
                case Mode.Bumps: plain.Shape = Bump; floor = Floor(new Rect(-150f, -60f, 300f, 340f), 10f, 0.4f); break;
            }
            Look(mode == Mode.Circuit ? View.Chase : View.Free);
            Restart();
        }

        Mesh Floor(Rect area, float x, float z) => Scenery.Ground(plain, area, x, z, (x, z) => mode == Mode.Brakes && x > 0f ? new Color(0.45f, 0.62f, 0.85f) : Color.white);

        /// <summary> A washboard, and then a crest to fly over </summary>
        static float Bump(float x, float z)
        {
            float h = 0f;
            if (z > 10f && z < 40f) h = 0.035f * (1f - Mathf.Cos((z - 10f) * Mathf.PI * 2f / 3f)) * Mathf.Clamp01((40f - z) * 0.3f);
            if (z > 62f && z < 80f) h = 0.5f * Smooth((z - 62f) / 12f) * (1f - Smooth((z - 75f) / 5f));
            return h;
        }

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        void Look(View to)
        {
            view = to;
            if (orbit == null) return;
            switch (mode)
            {
                case Mode.Circuit:
                    DrawLine();
                    if (view == View.Above) { orbit.Target = new Vector3(5f, 0f, 0f); orbit.Distance = 250f; orbit.Yaw = 0f; orbit.Pitch = 72f; }
                    else { orbit.Distance = view == View.Chase ? 6.6f : 9f; orbit.Pitch = 13f; }
                    break;
                case Mode.Circle: orbit.Target = Vector3.zero; orbit.Distance = 76f; orbit.Yaw = 20f; orbit.Pitch = 40f; break;
                case Mode.Brakes: orbit.Target = new Vector3(0f, 0f, 45f); orbit.Distance = 36f; orbit.Yaw = -58f; orbit.Pitch = 22f; break;
                default: orbit.Target = new Vector3(0f, 0.5f, 22f); orbit.Distance = 19f; orbit.Yaw = -66f; orbit.Pitch = 14f; break;
            }
        }

        void Copy(Car to)
        {
            to.Drive = setup.Drive; to.Differential = setup.Differential; to.Abs = setup.Abs; to.TractionControl = setup.TractionControl;
            to.SpringHz = setup.SpringHz; to.Damping = setup.Damping; to.Power = setup.Power;
            if (mode != Mode.Circle) { to.FrontWeight = setup.FrontWeight; to.FrontRoll = Mathf.Lerp(0.5f, setup.FrontWeight, 1f); }
        }

        Entry Add(string name, Vector3 at, float speed)
        {
            var e = new Entry { Color = Paint[cars.Count], Name = name, Series = new ChartSeries(Ink[cars.Count], 500), Start = at };
            Copy(e.Car);
            e.Car.Build();
            e.Car.Place(at, 0f, speed);
            cars.Add(e);
            return e;
        }

        void Restart()
        {
            cars.Clear();
            puffs.Clear();
            skid.Clear();
            time = accumulator = still = keySteer = 0f;
            pull = 0; Array.Clear(pulls, 0, pulls.Length);
            real.Clear(); pace.Clear();
            switch (mode)
            {
                case Mode.Circuit:
                    var own = Add("You", Vector3.zero, 0f);
                    own.Driver = new Driver(); own.Driver.Start(road, own.Car, 0);
                    if (rival)
                    {
                        var other = Add("Down the middle", Vector3.zero, 0f);
                        other.Color = new Color(0.55f, 0.58f, 0.62f);
                        other.Driver = new Driver(); other.Driver.Start(middle, other.Car, 0);
                    }
                    for (int i = 0; i < road.Count; i++) pace.Add(i * road.Spacing, road.Pace[i] * 3.6f);
                    if (orbit != null && view != View.Above) orbit.Yaw = Heading(own.Car);
                    break;
                case Mode.Circle:
                    for (int k = 0; k < 3; k++)
                    {
                        float front = 0.6f - 0.1f * k;
                        var e = Add($"{front * 100f:0} % in front", Vector3.zero, 0f);
                        e.Car.FrontWeight = e.Car.FrontRoll = front; e.Car.Drive = Drive.Rear;
                        e.Car.Build();
                        float a = k * Mathf.PI * 2f / 3f;
                        e.Car.Place(new Vector3(-Mathf.Cos(a), 0f, Mathf.Sin(a)) * turnRadius, a, 6f);
                    }
                    break;
                case Mode.Brakes:
                    for (int k = 0; k < 4; k++)
                    {
                        var e = Add((k < 2 ? "Dry, " : "Wet, ") + (k % 2 == 0 ? "with ABS" : "wheels locked"), new Vector3(k < 2 ? -9f + 4f * k : -3f + 4f * k, 0f, -brakeSpeed / 3.6f * 1f), brakeSpeed / 3.6f);
                        e.Car.Abs = k % 2 == 0;
                    }
                    break;
                case Mode.Bumps:
                    for (int k = 0; k < 3; k++)
                    {
                        var e = Add(k == 0 ? "Hardly any damping" : k == 1 ? "Well damped" : "Far too much", new Vector3(-5f + 5f * k, 0f, -12f), 15f);
                        e.Car.Damping = k == 0 ? 0.06f : k == 1 ? 0.45f : 1.6f;
                    }
                    break;
            }
            foreach (var e in cars) for (int i = 0; i < 4; i++) e.Dark[i] = 0f;
        }

        void SetGrip(float to)
        {
            grip = to;
            road.SetGrip(to); middle.SetGrip(to);
            DrawLine();
            pace.Clear();
            for (int i = 0; i < road.Count; i++) pace.Add(i * road.Spacing, road.Pace[i] * 3.6f);
        }

        void DrawLine()
        {
            if (lineMesh != null) Destroy(lineMesh);
            lineMesh = Scenery.Line(road, view == View.Above ? 0.8f : 0.16f);
        }

        static float Heading(Car car) { var f = car.Forward; return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg; }

        // ───────────────────────────── Update ─────────────────────────────

        void Update()
        {
            for (int i = 0; i < 4; i++) if (LabInput.KeyDown(Key.Digit1 + i)) Use((Mode)i);
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Restart();
            if (LabInput.KeyDown(Key.C)) Look((View)(((int)view + 1) % (mode == Mode.Circuit ? 3 : 1)));
            if (LabInput.KeyDown(Key.F)) forces = !forces;
            if (LabInput.KeyDown(Key.P)) SetPilot(!pilot);
            if (mode == Mode.Circuit && pilot && (Held(Key.W, Key.UpArrow) || Held(Key.S, Key.DownArrow) || Held(Key.A, Key.LeftArrow) || Held(Key.D, Key.RightArrow))) SetPilot(false);

            accumulator = Mathf.Min(accumulator + Time.deltaTime * slow, Dt * 3f);
            while (accumulator >= Dt)
            {
                accumulator -= Dt;
                long start = Stopwatch.GetTimestamp();
                StepAll();
                ms = Mathf.Lerp(ms, (Stopwatch.GetTimestamp() - start) * 1000f / Stopwatch.Frequency, 0.05f);
            }
            MoveCamera();
            Draw();
        }

        static bool Held(Key a, Key b) => LabInput.KeyHeld(a) || LabInput.KeyHeld(b);

        void SetPilot(bool on)
        {
            pilot = on;
            if (on && mode == Mode.Circuit && cars.Count > 0) road.Across(cars[0].Car.Position.x, cars[0].Car.Position.z, out cars[0].Driver.Near);
        }

        void StepAll()
        {
            time += Dt;
            for (int k = 0; k < cars.Count; k++)
            {
                var e = cars[k];
                var car = e.Car;
                switch (mode)
                {
                    case Mode.Circuit:
                        e.Driver.Take(car, k == 0 ? road : middle, Dt);
                        if (k == 0 && !pilot) Keys(car);
                        if (car.Position.y < Circuit.Hills(car.Position.x, car.Position.z) - 3f || car.Up.y < 0.2f || !Land.Contains(new Vector2(car.Position.x, car.Position.z)))
                            e.Driver.Start(k == 0 ? road : middle, car, e.Driver.Near);
                        break;
                    case Mode.Circle: Circle(e); break;
                    case Mode.Brakes:
                        car.Throttle = 0f;
                        car.Brake = car.Position.z >= e.Start.z + brakeSpeed / 3.6f - 1f ? 1f : 0f;
                        if (!e.Over && car.Speed < 0.1f) { e.Over = true; e.Result = car.Position.z; }
                        if (!e.Over && car.Position.z > 0f) e.Series.Add(car.Position.z, car.Speed * 3.6f);
                        break;
                    case Mode.Bumps:
                        car.Steer = Mathf.Clamp(-(car.Position.x - e.Start.x) * 0.1f - car.Velocity.x * 0.15f, -0.2f, 0.2f);
                        car.Throttle = car.Position.z > 125f ? 0f : Mathf.Clamp01(0.15f + (15f - car.Speed) * 0.5f);
                        car.Brake = car.Position.z > 125f ? 0.6f : 0f;
                        if (car.Position.z < 125f)
                        {
                            e.Series.Add(car.Position.z, (car.Position.y - car.CentreHeight) * 100f);
                            foreach (var w in car.Wheels) e.Result += w.Load < 100f ? Dt * 0.25f : 0f;
                        }
                        break;
                }
                car.Advance(Dt, ground);
                Marks(e);
            }
            if (mode == Mode.Circuit)
            {
                var car = cars[0].Car;
                pulls[pull++ % pulls.Length] = new Vector2(car.Acceleration.x, car.Acceleration.z) / Car.Gravity;
                int near = cars[0].Driver.Near;
                if (near < 2) real.Clear();
                if (pull % 4 == 0) real.Add(near * road.Spacing, car.Speed * 3.6f);
            }
            else
            {
                bool done = true;
                foreach (var e in cars) if (mode == Mode.Circle ? !e.Over : e.Car.Speed > 0.15f) done = false;
                if (done && (still += Dt) > 4f) Restart();
            }
            for (int i = puffs.Count - 1; i >= 0; i--)
            {
                var p = puffs[i];
                p.Age += Dt; p.At += p.Speed * Dt; p.Speed *= 0.97f; p.Size += Dt * 1.1f;
                if (p.Age > 1.1f) puffs.RemoveAt(i); else puffs[i] = p;
            }
        }

        /// <summary> The wheels are held at the angle for that radius, and the speed goes up little by little </summary>
        void Circle(Entry e)
        {
            var car = e.Car;
            car.Steer = Mathf.Atan(car.WheelBase / turnRadius) / Car.MostSteer;
            float want = 6f + time * 0.45f, side = Vector3.Dot(car.Velocity, car.Rotation * Vector3.right);
            if (e.Over) { car.Throttle = 0f; car.Brake = 0.5f; return; }
            car.Throttle = Mathf.Clamp01(0.12f + want - car.Speed);
            if (Mathf.Abs(Mathf.Atan2(side, car.Speed)) > 0.6f || time > 42f) { e.Over = true; return; }
            float pull = car.Speed * car.Turning.y / Car.Gravity;
            if (time < 3f || pull < 0.05f) return;
            e.Result = Mathf.Max(e.Result, car.Speed * car.Speed / Mathf.Max(5f, car.Speed / car.Turning.y) / Car.Gravity);
            e.Series.Add(car.Speed * 3.6f, Mathf.Min(120f, car.Speed / car.Turning.y));
        }

        void Keys(Car car)
        {
            float way = (Held(Key.D, Key.RightArrow) ? 1f : 0f) - (Held(Key.A, Key.LeftArrow) ? 1f : 0f), v = Mathf.Max(0f, car.Speed);
            float side = Vector3.Dot(car.Velocity, car.Rotation * Vector3.right);
            // A key is all or nothing, so all means as much as grips at this speed; and with the tail out, it counts from where the car goes
            float most = Mathf.Min(Car.MostSteer, Mathf.Atan(car.WheelBase * grip * Car.Gravity / Mathf.Max(20f, v * v)) + Tyre.Peak * 0.8f);
            float want = way * most + (v > 5f ? Mathf.Atan2(side, v) * 0.6f : 0f);
            keySteer = Mathf.MoveTowards(keySteer, Mathf.Clamp(want / Car.MostSteer, -1f, 1f), Dt * (way == 0f ? 4f : 2.6f));
            car.Steer = keySteer;
            bool go = Held(Key.W, Key.UpArrow), stop = Held(Key.S, Key.DownArrow);
            if (stop && car.Speed < 0.5f && !go) car.Reverse = true;
            if (go && car.Speed > -0.5f) car.Reverse = false;
            bool back = car.Reverse;
            car.Throttle = (back ? stop : go) ? (back && car.Speed < -8f ? 0f : 1f) : 0f;
            car.Brake = (back ? go : stop) ? 1f : 0f;
            car.HandBrake = LabInput.KeyHeld(Key.Space) ? 1f : 0f;
        }

        void Marks(Entry e)
        {
            for (int i = 0; i < 4; i++)
            {
                var w = e.Car.Wheels[i];
                float much = w.Load > 0f && w.Friction > 0.4f ? Mathf.Clamp01((w.Slip.magnitude - 0.13f) * 5f) * Mathf.Clamp01(w.Sliding * 0.4f) * Mathf.Clamp01(w.Load / 2500f) : 0f;
                Vector3 at = w.Contact + w.Normal * 0.022f;
                float dark = much * 0.62f;
                if ((dark > 0.01f || e.Dark[i] > 0.01f) && (at - e.Last[i]).sqrMagnitude is > 0.0025f and < 9f)
                {
                    Vector3 side = Vector3.Cross(w.Normal, (at - e.Last[i]).normalized) * 0.1f;
                    skid.Add(e.Last[i], at, side, e.Dark[i], dark);
                }
                e.Last[i] = at; e.Dark[i] = dark;
                if (much > 0.45f && w.Sliding > 2.5f && puffs.Count < 260 && random.NextDouble() < 0.5)
                    puffs.Add(new Puff { At = w.Contact + Vector3.up * 0.15f, Speed = e.Car.Velocity * 0.12f + new Vector3((float)random.NextDouble() - 0.5f, 0.7f, (float)random.NextDouble() - 0.5f), Size = 0.25f });
            }
        }

        void MoveCamera()
        {
            if (orbit == null) return;
            if (mode == Mode.Bumps) { orbit.Target = new Vector3(0f, 0.6f, cars[1].Car.Position.z + 1f); return; }
            if (mode == Mode.Brakes) { orbit.Target.z = Mathf.Min(38f, cars[0].Car.Position.z); return; }
            if (mode != Mode.Circuit || view == View.Above) return;
            var car = cars[0].Car;
            orbit.Target = car.Position + Vector3.up * 0.75f;
            if (view == View.Chase && !LabInput.RightHeld)
            {
                Vector3 v = car.Velocity;
                float to = v.magnitude > 3f && car.Speed > 0f ? Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg : Heading(car);
                orbit.Yaw = Mathf.LerpAngle(orbit.Yaw, to, 1f - Mathf.Exp(-Time.deltaTime * 5f));
                orbit.Pitch = Mathf.Lerp(orbit.Pitch, 12f, Time.deltaTime * 2f);
            }
        }

        // ───────────────────────────── Drawing ─────────────────────────────

        void LateUpdate()
        {
            if (cam == null) return;
            cam.ResetProjectionMatrix();
            var m = cam.projectionMatrix;
            m.m02 -= (PanelGUI.LeftInset - PanelGUI.ScreenWidth) / Screen.width;
            cam.projectionMatrix = m;
        }

        void Put(Mesh mesh, Matrix4x4 at, Material material, float kind, Color color, float glow = 0f, bool shadow = true)
        {
            block.SetFloat("_Kind", kind); block.SetColor("_Color", color); block.SetFloat("_Glow", glow);
            Graphics.DrawMesh(mesh, at, material, 0, null, 0, block, shadow ? ShadowCastingMode.On : ShadowCastingMode.Off, true);
        }

        void Draw()
        {
            float wet = mode == Mode.Circuit ? Mathf.InverseLerp(0.95f, 0.6f, grip) : 0f;
            foreach (var m in new[] { solid, roadMaterial }) { m.SetVector("_SunDirection", -sun.transform.forward); m.SetColor("_Haze", Haze); m.SetFloat("_Wet", wet); m.SetFloat("_Clear", view == View.Above ? 0.25f : 1f); }
            shapes.Clear();
            if (mode == Mode.Circuit)
            {
                Put(land, Matrix4x4.identity, solid, 1f, Color.white, 0f, false);
                Put(tarmac, Matrix4x4.identity, roadMaterial, 2f, Color.white, 0f, false);
                Put(trees, Matrix4x4.identity, solid, 0f, Color.white);
                if (line) Graphics.DrawMesh(lineMesh, Matrix4x4.identity, ShapeBatch.Material, 0, null, 0, null, ShadowCastingMode.Off, false);
            }
            else Put(floor, Matrix4x4.identity, solid, 3f, Color.white, 0f, false);
            skid.Upload();
            Graphics.DrawMesh(skid.Mesh, Matrix4x4.identity, ShapeBatch.Material, 0, null, 0, null, ShadowCastingMode.Off, false);
            foreach (var e in cars) DrawCar(e);
            if (mode == Mode.Brakes) foreach (var e in cars) if (e.Over) Post(new Vector3(e.Start.x, 0f, e.Result), Ink[cars.IndexOf(e)]);
            if (view == View.Above)
                foreach (var e in cars)
                    for (int k = 0; k < 4; k++)
                    {
                        ring.Clear();
                        for (int i = 0; i < 40; i++) { float a = i * Mathf.PI / 20f; ring.Add(e.Car.Position + new Vector3(Mathf.Cos(a), 0.1f, Mathf.Sin(a)) * (4.4f + 0.2f * k)); }
                        shapes.Polyline(ring, Color.white, true);
                    }
            DrawPuffs();
            shapes.Render();
        }

        void Post(Vector3 at, Color c)
        {
            for (int k = 0; k < 6; k++) shapes.Line(at + new Vector3(-1.2f, 0.03f, k * 0.03f), at + new Vector3(1.2f, 0.03f, k * 0.03f), c);
        }

        void DrawCar(Entry e)
        {
            var car = e.Car;
            // The axles move when the weight does: the body goes with them
            float shift = car.Wheels[0].Mount.z - car.WheelBase * 0.5f;
            var at = Matrix4x4.TRS(car.Position + car.Forward * shift, car.Rotation, Vector3.one);
            Put(body, at, solid, 0f, e.Color, car.Brake > 0.05f ? 1f : 0.12f);
            foreach (var w in car.Wheels)
            {
                float drop = car.CentreHeight + car.Rest - w.Squeeze - Car.Radius;
                var turn = car.Rotation * Quaternion.Euler(0f, w.Turn * Mathf.Rad2Deg, 0f) * Quaternion.Euler(w.Angle * Mathf.Rad2Deg, 0f, 0f);
                Vector3 hub = car.Position + car.Rotation * (w.Mount + Vector3.down * Mathf.Min(drop, car.CentreHeight - Car.Radius + 0.09f));
                Put(wheel, Matrix4x4.TRS(hub, turn, new Vector3(w.Left ? -1f : 1f, 1f, 1f)), solid, 0f, Color.white);
                if (!forces || w.Load <= 0f) continue;
                Vector3 p = w.Contact + w.Normal * 0.05f;
                float limit = Tyre.Grip(w.Friction, w.Load) * w.Load, used = w.Force.magnitude / limit;
                Color c = Color.Lerp(new Color(0.3f, 0.95f, 0.45f), new Color(1f, 0.25f, 0.15f), Mathf.InverseLerp(0.6f, 1f, used));
                const float scale = 1f / 3000f;
                Arrow(p, w.Forward * (w.Force.x * scale) + w.Side * (w.Force.y * scale), c);
                Arrow(p, w.Normal * (w.Load * scale * 0.6f), new Color(0.35f, 0.75f, 1f));
                ring.Clear();
                for (int i = 0; i < 32; i++) { float a = i * Mathf.PI / 16f; ring.Add(p + (w.Forward * Mathf.Cos(a) + w.Side * Mathf.Sin(a)) * (limit * scale)); }
                shapes.Polyline(ring, new Color(1f, 1f, 1f, 0.55f), true);
            }
        }

        /// <summary> A flat arrow that looks at the camera </summary>
        void Arrow(Vector3 from, Vector3 by, Color c)
        {
            if (by.sqrMagnitude < 0.0025f || cam == null) return;
            Vector3 to = from + by, side = Vector3.Cross(by, cam.transform.position - from).normalized * 0.028f, neck = to - by.normalized * 0.16f;
            ring.Clear();
            ring.Add(from - side); ring.Add(from + side); ring.Add(neck + side); ring.Add(neck - side);
            shapes.ConvexPolygon(ring, c);
            ring.Clear();
            ring.Add(neck - side * 3f); ring.Add(neck + side * 3f); ring.Add(to);
            shapes.ConvexPolygon(ring, c);
        }

        void DrawPuffs()
        {
            if (cam == null) return;
            Vector3 right = cam.transform.right, up = cam.transform.up;
            foreach (var p in puffs)
                for (int k = 0; k < 5; k++)
                {
                    ring.Clear();
                    for (int i = 0; i < 20; i++) { float a = i * Mathf.PI / 10f; ring.Add(p.At + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * (p.Size * (0.25f + 0.2f * k))); }
                    shapes.ConvexPolygon(ring, new Color(0.9f, 0.92f, 0.95f, 0.02f * (1.1f - p.Age)));
                }
        }

        // ───────────────────────────── Panel ─────────────────────────────

        void OnGUI()
        {
            if (mode == Mode.Circuit) Dash();
            PanelGUI.Begin();
            PanelGUI.Title("Vehicle", "Four tyres and what comes out of them");
            int row = PanelGUI.Toolbar((int)mode, new[] { "Circuit", "Circle", "Brakes", "Bumps" });
            if (row != (int)mode) Use((Mode)row);
            switch (mode)
            {
                case Mode.Circuit: CircuitPanel(); break;
                case Mode.Circle: CirclePanel(); break;
                case Mode.Brakes: BrakesPanel(); break;
                default: BumpsPanel(); break;
            }
            forces = PanelGUI.Toggle("Forces on each tyre, and their limit (F)", forces);
            slow = PanelGUI.Slider("Time", slow, 0.05f, 1f, "×0.00");
            PanelGUI.Value("Each step", $"{ms:0.00} ms");
            if (PanelGUI.Button("Restart (R)")) Restart();
            PanelGUI.End();
        }

        static string Clock(double t) => t <= 0 ? "–" : $"{(int)(t / 60)}:{t % 60:00.00}";

        void CircuitPanel()
        {
            PanelGUI.Header("Driving");
            bool p = PanelGUI.Toggle("Autopilot (P)", pilot);
            if (p != pilot) SetPilot(p);
            bool r = PanelGUI.Toggle("Rival: down the middle of the road", rival);
            if (r != rival) { rival = r; Restart(); }
            line = PanelGUI.Toggle("The best line: red brakes, green goes", line);
            float g = PanelGUI.Slider("Grip (rain: 0.6)", grip, 0.5f, 1.2f);
            if (Mathf.Abs(g - grip) > 0.004f) SetGrip(g);

            PanelGUI.Header("The car");
            setup.Drive = PanelGUI.Toolbar(setup.Drive, new[] { "Front", "Rear", "All wheels" });
            setup.Differential = PanelGUI.Toolbar(setup.Differential, new[] { "Open", "Limited", "Locked" });
            setup.Abs = PanelGUI.Toggle("ABS", setup.Abs);
            setup.TractionControl = PanelGUI.Toggle("Traction control", setup.TractionControl);
            float w = PanelGUI.Slider("Weight in front", setup.FrontWeight * 100f, 38f, 64f, "0' %'") / 100f;
            setup.SpringHz = PanelGUI.Slider("Springs", setup.SpringHz, 1.1f, 4f, "0.0 Hz");
            bool moved = Mathf.Abs(w - setup.FrontWeight) > 0.002f;
            setup.FrontWeight = w;
            foreach (var e in cars) { Copy(e.Car); if (moved) e.Car.Build(); }

            PanelGUI.Header("Measured");
            LineChart.Draw(PanelGUI.Reserve(110), new[] { pace, real }, 0f, format: "0", caption: "km/h along the lap: what can be done, and what it does");
            var d = cars[0].Driver;
            PanelGUI.Value("This lap · last · best", $"{Clock(d.LapTime)} · {Clock(d.LastLap)} · {Clock(d.BestLap)}");
            if (rival) PanelGUI.Value("Rival, last lap", Clock(cars[1].Driver.LastLap));
        }

        void CirclePanel()
        {
            PanelGUI.Muted("Three cars with the wheels held at the same angle go faster little by little. They only differ in where they carry the weight.");
            float r = PanelGUI.Slider("Circle", turnRadius, 20f, 50f, "0 m");
            if (Mathf.Abs(r - turnRadius) > 0.5f) { turnRadius = Mathf.Round(r); Restart(); }
            PanelGUI.Header("Measured");
            LineChart.Draw(PanelGUI.Reserve(150), Series(), 0f, 90f, format: "0", caption: "radius of the turn in metres, against km/h");
            for (int i = 0; i < cars.Count; i++) PanelGUI.Value(cars[i].Name, cars[i].Over && time < 41f ? $"{cars[i].Result:0.00} g, and spins" : $"{cars[i].Result:0.00} g", Ink[i]);
            PanelGUI.Muted("The end that carries more gives up first. With the weight in front the circle opens: the car says so, and lifting the foot is enough. With it behind the circle closes, and then it goes round.");
        }

        void BrakesPanel()
        {
            float v = PanelGUI.Slider("From", brakeSpeed, 40f, 130f, "0 km/h");
            if (Mathf.Abs(v - brakeSpeed) > 0.5f) { brakeSpeed = Mathf.Round(v); Restart(); }
            PanelGUI.Header("Measured");
            LineChart.Draw(PanelGUI.Reserve(150), Series(), 0f, format: "0", caption: "km/h against metres");
            for (int i = 0; i < cars.Count; i++) PanelGUI.Value(cars[i].Name, cars[i].Over ? $"{cars[i].Result:0.0} m" : "…", Ink[i]);
            float s = brakeSpeed / 3.6f;
            PanelGUI.Value("v² / 2µg, dry · wet", $"{s * s / (2f * Circuit.Asphalt * Car.Gravity):0.0} · {s * s / (2f * 0.45f * Car.Gravity):0.0} m");
            PanelGUI.Muted("A tyre holds most when it slips some 13 %. A locked one slides whole and holds less, and it does not steer either. The ABS lets go and grips again to stay near the best.");
        }

        void BumpsPanel()
        {
            PanelGUI.Muted("The same bumps at 54 km/h with three dampers.");
            PanelGUI.Header("Measured");
            LineChart.Draw(PanelGUI.Reserve(150), Series(), format: "0", caption: "centimetres that the body moves, against metres");
            for (int i = 0; i < cars.Count; i++) PanelGUI.Value(cars[i].Name, $"{cars[i].Result:0.00} s in the air", Ink[i]);
            PanelGUI.Muted("Seconds per wheel without touching the ground. Without damping the body goes on bouncing; with too much the wheel cannot follow the ground. In between, it lands once.");
        }

        ChartSeries[] Series() { var s = new ChartSeries[cars.Count]; for (int i = 0; i < s.Length; i++) s[i] = cars[i].Series; return s; }

        /// <summary> Speed, gear and the pull on whoever drives, at the foot of the scene </summary>
        void Dash()
        {
            if (cars.Count == 0) return;
            float k = OverlayScale.Current, size = 150f * k, x = PanelGUI.LeftInset + 20f * k, y = Screen.height - size - 20f * k;
            var car = cars[0].Car;
            var box = new Rect(x, y, size + 190f * k, size);
            LabSkin.DrawRounded(box, 10f * k, LabSkin.PanelColor);
            Vector2 c = new Vector2(x + size * 0.5f, y + size * 0.5f);
            float unit = size * 0.36f; // one g
            LabSkin.DrawRounded(new Rect(c.x - unit, c.y - unit, unit * 2f, unit * 2f), unit, new Color(1f, 1f, 1f, 0.07f));
            LabSkin.DrawRounded(new Rect(c.x - unit * 0.5f, c.y - unit * 0.5f, unit, unit), unit * 0.5f, new Color(1f, 1f, 1f, 0.06f));
            int n = Mathf.Min(pull, pulls.Length);
            for (int i = n; i >= 1; i -= 2)
            {
                Vector2 g = pulls[(pull - i + pulls.Length) % pulls.Length];
                float r = (i <= 2 ? 5f : 2.2f) * k;
                // It is pushed the other way: braking, the dot goes up
                LabSkin.DrawRounded(new Rect(c.x - g.x * unit - r, c.y + g.y * unit - r, r * 2f, r * 2f), r, i <= 2 ? LabSkin.Accent : new Color(0.38f, 0.75f, 0.92f, 0.45f * (1f - i / (float)pulls.Length)));
            }
            GUI.Label(new Rect(x + 8f * k, y + 4f * k, size, 20f * k), "1 g", LabSkin.Label(11, k, FontStyle.Normal, LabSkin.MutedText));
            float tx = x + size + 4f * k;
            GUI.Label(new Rect(tx, y + 8f * k, 120f * k, 58f * k), $"{Mathf.Abs(car.Speed) * 3.6f:0}", LabSkin.Label(46, k, FontStyle.Bold, LabSkin.Text));
            GUI.Label(new Rect(tx + 92f * k, y + 38f * k, 60f * k, 20f * k), "km/h", LabSkin.Label(13, k, FontStyle.Normal, LabSkin.MutedText));
            GUI.Label(new Rect(tx, y + 66f * k, 170f * k, 24f * k), $"{(car.Reverse ? "R" : (car.Gear + 1).ToString())}   {car.Rpm:0} rpm", LabSkin.Label(16, k, FontStyle.Normal, LabSkin.Text));
            Bar(new Rect(tx, y + 98f * k, 165f * k, 8f * k), car.Throttle, new Color(0.35f, 0.85f, 0.45f));
            Bar(new Rect(tx, y + 112f * k, 165f * k, 8f * k), car.Brake, new Color(0.95f, 0.3f, 0.22f));
            Bar(new Rect(tx, y + 126f * k, 165f * k, 8f * k), car.Rpm / 7000f, new Color(0.95f, 0.72f, 0.25f));
        }

        static void Bar(Rect r, float share, Color c)
        {
            LabSkin.DrawRounded(r, r.height * 0.5f, new Color(1f, 1f, 1f, 0.09f));
            r.width *= Mathf.Clamp01(share);
            if (r.width > r.height) LabSkin.DrawRounded(r, r.height * 0.5f, c);
        }
    }
}
