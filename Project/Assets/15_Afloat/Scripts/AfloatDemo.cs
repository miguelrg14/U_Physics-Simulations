// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using PhysicsSim.Shared;

namespace PhysicsSim.Afloat
{
    /// <summary> Boats that float, lean, sail and sink: the water pushes on the wet part of every triangle of their hulls </summary>
    [DemoScene("AF_Afloat")]
    public class AfloatDemo : MonoBehaviour
    {
        enum Scene { Harbour, Stability, Load, Flood, Storm }

        const float Dt = 1f / 90f, CrateSide = 1.6f, CrateMass = 4500f;
        static readonly Color WeightInk = new Color(1f, 0.28f, 0.22f), WaterInk = new Color(0.25f, 0.72f, 1f), MetaInk = new Color(1f, 0.85f, 0.2f), ArmInk = new Color(0.35f, 1f, 0.55f);
        static readonly string[] Shapes = { "Box", "Fishing", "Dinghy", "Barge", "Log" };

        Scene scene;
        Sea sea; Wake wake; SeaView view;
        readonly List<Body> bodies = new List<Body>();
        readonly Dictionary<Body, BoatArt> art = new Dictionary<Body, BoatArt>();
        readonly Dictionary<Body, Vector3> moorings = new Dictionary<Body, Vector3>();
        readonly List<(Vector3 at, Vector3 v, float life, float size)> spray = new List<(Vector3, Vector3, float, float)>();
        readonly System.Random random = new System.Random(5);
        float accumulator, time, ms;
        float windSpeed = 5f, windFrom, overcast, clear = 0.8f, capsized;
        Vector4 isle;

        // Harbour and storm
        Body fishing, dinghy, barge; Pilot sailor = new Pilot(); int mark; bool helm, auto = true; float sheet = 0.6f;
        static readonly Vector3[] Marks = { new Vector3(10f, 0f, 46f), new Vector3(34f, 0f, 8f), new Vector3(4f, 0f, -22f) };
        // Stability
        int shape = 1; float heel = 0.35f; bool held = true; Heeled heeled; float gm, bm, lastHeel, period, crossed;
        readonly ChartSeries measured = new ChartSeries(new Color32(90, 240, 155, 255), 100), linear = new ChartSeries(new Color32(255, 215, 60, 255), 100), sided = new ChartSeries(new Color32(150, 160, 190, 255), 100), here = new ChartSeries(new Color32(255, 255, 255, 255), 8);
        // Load
        Vector3 cursor = new Vector3(1.6f, 0f, 2f); float loadGm; int fallen;
        // Flood
        bool bulkheads = true, cutaway = true; float flooded;
        Mesh bulkheadMesh; readonly List<Mesh> waters = new List<Mesh>(); readonly Maker maker = new Maker();

        bool forces, paused;
        Camera cam; OrbitCamera orbit; Light sun;
        Material solid, cloth; MaterialPropertyBlock block;
        Strokes over, air;
        Mesh mainsail, jib, crate, island, scenery, cube;
        UniversalRenderPipelineAsset pipeline; float shadowDistance;

        static string Argument(string name) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
        static bool Flag(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;
        static float Number(string name, float otherwise) => float.TryParse(Argument(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : otherwise;

        void Awake()
        {
            solid = new Material(Shader.Find("Hidden/PhysicsSim/Afloat")) { hideFlags = HideFlags.HideAndDontSave };
            cloth = new Material(solid) { hideFlags = HideFlags.HideAndDontSave }; cloth.SetFloat("_Cloth", 1f);
            block = new MaterialPropertyBlock(); over = new Strokes(); air = new Strokes(); wake = new Wake(); view = new SeaView(wake);
            sun = FindFirstObjectByType<Light>();
            if (sun == null) sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.transform.rotation = Quaternion.Euler(31f, -100f, 0f);
            pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null) { shadowDistance = pipeline.shadowDistance; pipeline.shadowDistance = 60f; }
            cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false; cam.fieldOfView = 40f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 1500f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.47f, 0.62f, 0.76f).gamma;
                if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
                orbit.MinDistance = 4f; orbit.MaxDistance = 120f;
            }
            crate = BoatArt.CrateMesh(Vector3.one * CrateSide);
            island = Island(); scenery = Quay();
            var m = new Maker(); m.Box(Vector3.zero, Vector3.one, new Color(1f, 1f, 1f, 1f)); cube = m.Build();

            forces = Flag("-afForces"); shape = Mathf.Clamp((int)Number("-afShape", shape), 0, Shapes.Length - 1); heel = Number("-afHeel", heel * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            bulkheads = !Flag("-afNoBulkheads"); cutaway = !Flag("-afClosed"); if (Flag("-afRelease")) held = false;
            Use((Scene)Mathf.Clamp((int)Number("-afScene", 0f), 0, 4));
            for (int i = 0; i < (int)Number("-afCrates", 0f); i++) { cursor = new Vector3(i % 4 == 3 ? 0f : 1.7f, 0f, 2.6f - 1.8f * (i % 3)); Place(); }
            int holes = (int)Number("-afHoles", 0f);
            for (int i = 0; i < 4; i++) if ((holes >> i & 1) == 1) Hole(i);
            if (Flag("-afHelm") && scene == Scene.Harbour) { helm = true; sheet = 0.6f; }
            if (Flag("-afHelm")) { Look(dinghy.Position, 11f, 75f, 12f); }
            for (float t = Number("-afTime", 0f); t > 0f; t -= Dt) Advance();
            if (orbit != null)
            {
                orbit.Target = Focus() ?? orbit.Target;
                orbit.Yaw = Number("-afYaw", orbit.Yaw); orbit.Pitch = Number("-afPitch", orbit.Pitch); orbit.Distance = Number("-afFar", orbit.Distance);
            }
        }

        void OnDestroy()
        {
            if (pipeline != null) pipeline.shadowDistance = shadowDistance;
            Empty();
            foreach (var m in new UnityEngine.Object[] { crate, island, scenery, cube, mainsail, jib, bulkheadMesh, solid, cloth }) if (m != null) Destroy(m);
            foreach (var m in waters) Destroy(m);
            view?.Destroy(); over?.Destroy(); air?.Destroy();
        }

        // ───────────────────────────── Scenes ─────────────────────────────

        void Empty()
        {
            foreach (var a in art.Values) a.Destroy();
            art.Clear(); bodies.Clear(); moorings.Clear(); spray.Clear(); fishing = dinghy = barge = null;
        }

        Body Add(Body b, Kind kind, Vector3 at, float yaw = 0f, bool moored = false)
        {
            var look = BoatArt.Of(b, kind);
            if (kind != Kind.Buoy && !b.Shaped)
            {
                // Boxes get lines too, for the foam around them
                Vector3 size = b.Hull.High - b.Hull.Low;
                b.Lines = new Lines { Length = size.z, Beam = size.x, Depth = size.y, Stern = 1f, BowPower = 40f, SternPower = 40f, Round = 0.001f };
                b.Shaped = true;
            }
            b.Place(new Vector3(at.x, b.Origin.y + at.y, at.z), yaw);
            bodies.Add(b); art[b] = look;
            if (moored) moorings[b] = new Vector3(at.x, 0f, at.z);
            return b;
        }

        void Use(Scene to)
        {
            scene = to; Restart();
            if (orbit == null) return;
            switch (scene)
            {
                case Scene.Harbour: Look(new Vector3(2f, 1f, 3f), 21f, 32f, 13f); break;
                case Scene.Stability: Look(new Vector3(0f, shape == 0 || shape == 4 ? 0f : 0.8f, 0f), shape == 3 ? 24f : shape == 1 ? 14f : shape == 2 ? 11f : shape == 0 ? 9f : 4.5f, 0f, 7f); break;
                case Scene.Load: Look(new Vector3(0f, 2.2f, 0f), 30f, 24f, 17f); break;
                case Scene.Flood: Look(new Vector3(0f, 0.4f, 0f), 27f, 62f, 27f); break;
                default: Look(new Vector3(0f, 1.5f, 0f), 24f, 52f, 11f); break;
            }
        }

        void Look(Vector3 target, float far, float yaw, float pitch) { orbit.Target = target; orbit.Distance = far; orbit.Yaw = yaw; orbit.Pitch = pitch; }

        void Restart()
        {
            Empty(); wake.Clear(); time = accumulator = 0f; isle = Vector4.zero; overcast = 0f; clear = 0.82f; windFrom = 0f; mark = 0; sailor = new Pilot(); helm = false; auto = true; fallen = 0; flooded = 0f;
            switch (scene)
            {
                case Scene.Harbour:
                    windSpeed = 5f; isle = new Vector4(62f, 74f, 20f, 0f);
                    sea = Sea.Make(34f, 0.35f, 3.6f, 0.4f, Mathf.PI, 3);
                    fishing = Add(Fleet.NewFishing(), Kind.Fishing, Vector3.zero, 0.25f);
                    dinghy = Add(Fleet.NewDinghy(), Kind.Dinghy, new Vector3(9f, 0f, 6f), -0.85f);
                    barge = Add(Fleet.NewBarge(), Kind.Barge, new Vector3(-17f, 0f, 24f), 0.05f, true);
                    Add(Fleet.NewBox(new Vector3(0.6f, 0.6f, 4f), 0.5f, "Log"), Kind.Log, new Vector3(-7f, 0f, 7f), 1.2f);
                    Add(Fleet.NewBox(Vector3.one, 0.45f), Kind.Box, new Vector3(-5f, 0f, -3f), 0.4f);
                    foreach (var p in Marks) Add(Fleet.NewBall(0.6f, 0.3f), Kind.Buoy, p, 0f, true);
                    break;
                case Scene.Stability:
                    windSpeed = 1.2f; sea = new Sea(); clear = 0.42f; NewSubject();
                    break;
                case Scene.Load:
                    windSpeed = 2f; sea = Sea.Make(20f, 0.06f, 1f, 0.07f, 1.8f); clear = 0.62f;
                    barge = Add(Fleet.NewBarge(), Kind.Barge, Vector3.zero);
                    cursor = new Vector3(1.6f, 0f, 2f); Weighed();
                    break;
                case Scene.Flood:
                    windSpeed = 2f; sea = Sea.Make(22f, 0.08f, 1.3f, 0.08f, 2f); clear = 0.55f;
                    barge = Add(Fleet.NewCoaster(bulkheads ? 4 : 1), Kind.Barge, Vector3.zero);
                    barge.Name = "Coaster"; barge.Bed = -8f;
                    BuildBulkheads();
                    break;
                default:
                    windSpeed = 14f; overcast = 0.9f; clear = 0.95f; auto = true;
                    sea = Sea.Make(44f, 1.7f, Mathf.PI, 0.7f, Mathf.PI + 0.2f, 7);
                    fishing = Add(Fleet.NewFishing(), Kind.Fishing, Vector3.zero, 0f);
                    barge = Add(Fleet.NewBarge(), Kind.Barge, new Vector3(-24f, 0f, 30f), 0.9f, true);
                    Add(Fleet.NewBall(0.7f, 0.3f), Kind.Buoy, new Vector3(9f, 0f, 14f), 0f, true);
                    Add(Fleet.NewBox(new Vector3(0.6f, 0.6f, 4f), 0.5f, "Log"), Kind.Log, new Vector3(-9f, 0f, -4f), 1.2f);
                    break;
            }
            foreach (var b in bodies) b.Record = true;
        }

        void NewSubject()
        {
            Empty();
            Body b; Kind kind;
            switch (shape)
            {
                case 0: b = Fleet.NewBox(new Vector3(3f, 1.6f, 5f), 0.5f); kind = Kind.Box; break;
                case 1: b = Fleet.NewFishing(); kind = Kind.Fishing; break;
                case 2: b = Fleet.NewDinghy(); kind = Kind.Dinghy; b.CrewMass = 0f; break;
                case 3: b = Fleet.NewBarge(); kind = Kind.Barge; break;
                default: b = Fleet.NewBox(new Vector3(0.8f, 0.8f, 4f), 0.23f, "Log"); kind = Kind.Log; break;
            }
            Add(b, kind, Vector3.zero).Record = true;
            b.Sails.Clear();
            float volume = b.Mass / Sea.Density, draught = Fleet.DraughtFor(b.Hull, volume);
            var upright = Fleet.Upright(b.Hull, draught);
            bm = upright.InertiaRoll / upright.Volume; gm = bm - (b.Gravity.y - upright.Centre.y);
            measured.Clear(); linear.Clear(); sided.Clear();
            var points = new Vector3[b.Hull.Points.Length];
            for (int degrees = 0; degrees <= 90; degrees += 3)
            {
                float a = degrees * Mathf.Deg2Rad, t = Mathf.Tan(Mathf.Min(a, 1.2f));
                measured.Add(degrees, Heeled.At(b.Hull, b.Gravity, volume, a, points).Arm);
                if (degrees <= 45) { linear.Add(degrees, gm * Mathf.Sin(a)); sided.Add(degrees, (gm + bm * t * t / 2f) * Mathf.Sin(a)); }
            }
            period = 0f; crossed = -1f; lastHeel = 0f;
        }

        /// <summary> Holds it at the angle asked for, at the height where it displaces its own weight </summary>
        void Hold()
        {
            var b = bodies[0];
            heeled = Heeled.At(b.Hull, b.Gravity, b.Mass / Sea.Density, heel);
            b.Held = true; b.Turn = Quaternion.AngleAxis(-heel * Mathf.Rad2Deg, Vector3.forward);
            b.Position = new Vector3(0f, heeled.Rise, 0f); b.Velocity = b.Spin = Vector3.zero;
            period = 0f; crossed = -1f;
        }

        // ───────────────────────────── Load and flood ─────────────────────────────

        void Place()
        {
            if (barge == null || Mathf.Abs(barge.Heel) > 0.7f) return;
            int below = 0;
            foreach (var l in barge.Loads) if (Mathf.Abs(l.At.x - cursor.x) < CrateSide * 0.7f && Mathf.Abs(l.At.z - cursor.z) < CrateSide * 0.7f) below++;
            barge.Loads.Add(new Load { At = new Vector3(cursor.x, barge.Lines.Depth + 0.06f + CrateSide * (below + 0.5f), cursor.z), Size = Vector3.one * CrateSide, Mass = CrateMass });
            barge.Weigh(); Weighed();
        }

        void Weighed()
        {
            var upright = Fleet.Upright(barge.Hull, Fleet.DraughtFor(barge.Hull, barge.Mass / Sea.Density));
            loadGm = upright.InertiaRoll / upright.Volume - (barge.Gravity.y - upright.Centre.y);
        }

        /// <summary> Heeled too far, the crates go over the side and float on their own </summary>
        void Spill()
        {
            var lost = new List<Load>(barge.Loads); var was = new List<(Vector3, Vector3)>();
            foreach (var l in lost) { var at = barge.ToWorld(l.At); was.Add((at, barge.PointVelocity(at))); }
            barge.Loads.Clear(); barge.Weigh(); Weighed(); fallen += lost.Count;
            foreach (var (at, v) in was)
            {
                if (bodies.Count > 30) break;
                var c = Fleet.NewBox(Vector3.one * CrateSide, 0.42f);
                Add(c, Kind.Crate, Vector3.zero);
                c.Turn = barge.Turn; c.Position = at; c.Velocity = v; c.Shaped = false; c.Record = false;
            }
        }

        void Hole(int k)
        {
            if (scene != Scene.Flood) return;
            float s = -0.9f + 1.8f * (k + 0.5f) / 4f;
            var at = new Vector3(barge.Lines.Width(s, 0.3f), 0.3f, s * barge.Lines.Length / 2f);
            // With one hold all four holes let into it, so their areas add up
            var c = barge.Compartments[bulkheads ? k : 0];
            if (bulkheads)
            {
                c.Hole = at; c.HoleArea = c.HoleArea > 0f ? 0f : 0.14f;
            }
            else { c.Hole = at; c.HoleArea = c.HoleArea > 0.14f * k + 0.07f ? Mathf.Max(0f, c.HoleArea - 0.14f) : c.HoleArea + 0.14f; }
            holes[k] = !holes[k];
        }
        readonly bool[] holes = new bool[4];

        void BuildBulkheads()
        {
            Array.Clear(holes, 0, 4);
            maker.Clear();
            var l = barge.Lines; var colour = new Color(0.62f, 0.4f, 0.24f, 0.5f);
            for (int i = 0; i <= barge.Compartments.Count; i++)
            {
                float s = i == 0 ? -0.995f : i == barge.Compartments.Count ? 0.995f : -0.9f + 1.8f * i / barge.Compartments.Count;
                if (i == 0 || i == barge.Compartments.Count) continue;
                for (int j = 0; j < 10; j++)
                {
                    float a = j / 10f, b = (j + 1) / 10f;
                    maker.Quad(l.Skin(s, a, -1f), l.Skin(s, a, 1f), l.Skin(s, b, 1f), l.Skin(s, b, -1f), colour, new Vector2(-3f, a * 10f), new Vector2(3f, a * 10f), new Vector2(3f, b * 10f), new Vector2(-3f, b * 10f));
                }
            }
            // Frames on the floor
            for (float s = -0.8f; s <= 0.81f; s += 0.2f) maker.Box(new Vector3(0f, l.Keel(s) + 0.07f, s * l.Length / 2f), new Vector3(l.Half(s) * 1.7f, 0.09f, 0.12f), new Color(0.45f, 0.18f, 0.12f, 0.5f));
            bulkheadMesh = maker.Build(bulkheadMesh);
        }

        // ───────────────────────────── Update ─────────────────────────────

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R)) Restart();
            for (int i = 0; i < 5; i++) if (LabInput.KeyDown(Key.Digit1 + i)) Use((Scene)i);
            if (LabInput.KeyDown(Key.F)) forces = !forces;
            Keys();
            if (!paused) accumulator = Mathf.Min(accumulator + Time.deltaTime, Dt * 5f);
            while (!paused && accumulator >= Dt) { accumulator -= Dt; Advance(); }
            Draw();
        }

        void Keys()
        {
            switch (scene)
            {
                case Scene.Harbour:
                    if (LabInput.KeyDown(Key.Tab)) helm = !helm;
                    if (LabInput.KeyDown(Key.P)) auto = !auto;
                    break;
                case Scene.Storm:
                    if (LabInput.KeyDown(Key.P)) auto = !auto;
                    break;
                case Scene.Stability:
                    if (LabInput.KeyDown(Key.Enter)) Release();
                    float turn = (LabInput.KeyHeld(Key.D) || LabInput.KeyHeld(Key.RightArrow) ? 1f : 0f) - (LabInput.KeyHeld(Key.A) || LabInput.KeyHeld(Key.LeftArrow) ? 1f : 0f);
                    if (turn != 0f) { heel = Mathf.Clamp(heel + turn * 0.7f * Time.deltaTime, -1.57f, 1.57f); held = true; }
                    break;
                case Scene.Load:
                    float x = (LabInput.KeyHeld(Key.D) ? 1f : 0f) - (LabInput.KeyHeld(Key.A) ? 1f : 0f), z = (LabInput.KeyHeld(Key.W) ? 1f : 0f) - (LabInput.KeyHeld(Key.S) ? 1f : 0f);
                    cursor.x = Mathf.Clamp(cursor.x + x * 2.5f * Time.deltaTime, -2.1f, 2.1f); cursor.z = Mathf.Clamp(cursor.z + z * 4f * Time.deltaTime, -5f, 6f);
                    if (LabInput.KeyDown(Key.Enter)) Place();
                    if (LabInput.KeyDown(Key.Backspace) && barge.Loads.Count > 0) { barge.Loads.RemoveAt(barge.Loads.Count - 1); barge.Weigh(); Weighed(); }
                    if (cam != null && LabInput.LeftDown && !LabInput.MouseOverPanel)
                    {
                        var ray = cam.ScreenPointToRay(LabInput.MousePosition);
                        Vector3 up = barge.Turn * Vector3.up, on = barge.ToWorld(new Vector3(0f, barge.Lines.Depth, 0f));
                        float facing = Vector3.Dot(ray.direction, up);
                        if (facing < -0.02f)
                        {
                            var p = barge.ToLocal(ray.GetPoint(Vector3.Dot(on - ray.origin, up) / facing));
                            if (Mathf.Abs(p.x) < 2.9f && Mathf.Abs(p.z) < 7.5f) { cursor = new Vector3(Mathf.Clamp(p.x, -2.1f, 2.1f), 0f, Mathf.Clamp(p.z, -5f, 6f)); Place(); }
                        }
                    }
                    break;
                case Scene.Flood:
                    if (LabInput.KeyDown(Key.Z)) Hole(0);
                    if (LabInput.KeyDown(Key.X)) Hole(1);
                    if (LabInput.KeyDown(Key.C)) Hole(2);
                    if (LabInput.KeyDown(Key.V)) Hole(3);
                    if (LabInput.KeyDown(Key.K)) cutaway = !cutaway;
                    if (LabInput.KeyDown(Key.B)) { bulkheads = !bulkheads; Restart(); }
                    break;
            }
        }

        void Release()
        {
            held = !held;
            if (!held) { period = 0f; crossed = -1f; lastHeel = 0f; }
        }

        static float Keys(Key a, Key b, Key c, Key d) => (LabInput.KeyHeld(a) || LabInput.KeyHeld(b) ? 1f : 0f) - (LabInput.KeyHeld(c) || LabInput.KeyHeld(d) ? 1f : 0f);

        /// <summary> What the hands on board do before each step </summary>
        void Direct(Vector3 wind)
        {
            float ahead = Keys(Key.W, Key.UpArrow, Key.S, Key.DownArrow), turn = Keys(Key.D, Key.RightArrow, Key.A, Key.LeftArrow);
            if (scene == Scene.Harbour)
            {
                if (!helm && (ahead != 0f || turn != 0f)) auto = false;
                // The fishing boat
                if (!helm && !auto) { fishing.Throttle = Mathf.MoveTowards(fishing.Throttle, ahead < 0f ? -0.6f : ahead, Dt * 1.5f); fishing.Helm = Mathf.MoveTowards(fishing.Helm, turn, Dt * 2f); }
                else
                {
                    // On its own it goes round a wide circle at half speed
                    Vector3 p = fishing.Position - new Vector3(6f, 0f, 10f);
                    float course = Mathf.Atan2(p.x, p.z) + Mathf.PI / 2f + Mathf.Clamp((p.magnitude - 24f) * 0.05f, -0.8f, 0.8f);
                    Pilot.Steer(fishing, course); fishing.Throttle = 0.42f;
                }
                // The dinghy
                if (helm)
                {
                    dinghy.Helm = Mathf.MoveTowards(dinghy.Helm, turn, Dt * 2.5f);
                    if (Flag("-afHelm")) { Pilot.Steer(dinghy, -1.4f); sheet = 0.9f; }
                    // The crew still leans out by itself; the sheet is yours
                    Pilot.Trim(dinghy, wind); sheet = Mathf.Clamp(sheet - ahead * Dt * 0.8f, 0.1f, 1.5f);
                    foreach (var s in dinghy.Sails) s.Sheet = sheet;
                }
                else
                {
                    if (Vector3.ProjectOnPlane(Marks[mark] - dinghy.Position, Vector3.up).magnitude < 4f) mark = (mark + 1) % Marks.Length;
                    sailor.Sail(dinghy, Marks[mark], windFrom, wind, Dt); sheet = dinghy.Sails[0].Sheet;
                }
            }
            else if (scene == Scene.Storm)
            {
                if (ahead != 0f || turn != 0f) auto = false;
                if (auto) Pilot.HeadToSea(fishing, Mathf.PI, 3.3f);
                else { fishing.Throttle = Mathf.MoveTowards(fishing.Throttle, ahead < 0f ? -0.6f : ahead, Dt * 1.5f); fishing.Helm = Mathf.MoveTowards(fishing.Helm, turn, Dt * 2f); }
            }
        }

        void Advance()
        {
            long start = Stopwatch.GetTimestamp();
            time += Dt; sea.Time += Dt;
            var wind = Fleet.Wind(windSpeed, windFrom);
            if (scene == Scene.Stability && held) Hold(); else if (scene == Scene.Stability) bodies[0].Held = false;
            Direct(wind);
            foreach (var b in bodies)
            {
                float before = scene == Scene.Storm && b == fishing ? BowDepth(b) : 0f;
                b.Step(sea, Dt, wind);
                if (scene == Scene.Storm && b == fishing) Splash(b, (BowDepth(b) - before) / Dt);
                if (moorings.TryGetValue(b, out var home))
                {
                    Vector3 off = home - b.Position; off.y = 0f;
                    Vector3 v = b.Velocity; v.y = 0f;
                    b.Velocity += (off * 0.25f - v * 0.3f) * Dt;
                }
            }
            Bump();
            // A dinghy that goes over is set upright again after a while
            if (scene == Scene.Harbour && Mathf.Abs(dinghy.Heel) > 1.35f) { capsized += Dt; if (capsized > 4f) { dinghy.Place(new Vector3(dinghy.Position.x, -0.1f, dinghy.Position.z), dinghy.Yaw); capsized = 0f; } }
            else capsized = 0f;
            if (scene == Scene.Load && barge.Loads.Count > 0 && Mathf.Abs(barge.Heel) > 0.75f) Spill();
            if (scene == Scene.Flood) foreach (var c in barge.Compartments) if (c.HoleArea > 0f) { flooded += Dt; break; }
            if (scene == Scene.Stability && !held) Timing();
            for (int i = spray.Count - 1; i >= 0; i--)
            {
                var (at, v, life, size) = spray[i];
                v += new Vector3(0f, -9.81f, 0f) * Dt - v * (0.8f * Dt); v += wind * (0.12f * Dt);
                if (life - Dt <= 0f) spray.RemoveAt(i); else spray[i] = (at + v * Dt, v, life - Dt, size);
            }
            foreach (var b in bodies) if (b.Position.y > -2f) wake.Press(b);
            var focus = Focus() ?? Vector3.zero;
            wake.Follow(focus.x, focus.z);
            wake.Step(Dt);
            ms = Mathf.Lerp(ms, (Stopwatch.GetTimestamp() - start) * 1000f / Stopwatch.Frequency, 0.05f);
        }

        float BowDepth(Body b)
        {
            var at = b.ToWorld(new Vector3(0f, 0.9f, b.Lines.Length * 0.42f));
            return sea.Height(at.x, at.z) - at.y;
        }

        /// <summary> A bow that goes into a wave throws water in the air </summary>
        void Splash(Body b, float speed)
        {
            if (speed < 1.4f || BowDepth(b) < -0.25f || spray.Count > 500) return;
            float R() => (float)random.NextDouble() - 0.5f;
            for (int i = 0; i < 3; i++)
            {
                float side = random.Next(2) * 2 - 1, s = 0.62f + 0.3f * (float)random.NextDouble();
                var at = b.ToWorld(new Vector3(side * b.Lines.Half(s), 0.9f, s * b.Lines.Length / 2f));
                var v = b.Velocity * 0.5f + b.Turn * new Vector3(side * (1.2f + R()), 1.5f + speed * 0.8f + R() * 2f, R() * 2f);
                spray.Add((at, v, 0.7f + R() * 0.5f, 0.06f + 0.07f * (float)random.NextDouble()));
            }
        }

        /// <summary> Hulls do not go through each other, the quay or the island: taken as capsules along their keels </summary>
        void Bump()
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                var a = bodies[i];
                Vector3 fa = Flat(a.Forward) * Mathf.Max(0f, (a.Hull.High.z - a.Hull.High.x) * 0.9f); float ra = a.Hull.High.x * 0.95f;
                for (int j = i + 1; j < bodies.Count; j++)
                {
                    var b = bodies[j];
                    Vector3 fb = Flat(b.Forward) * Mathf.Max(0f, (b.Hull.High.z - b.Hull.High.x) * 0.9f); float rb = b.Hull.High.x * 0.95f;
                    if ((a.Position - b.Position).magnitude > a.Hull.High.z + b.Hull.High.z + 1f) continue;
                    Vector3 best = Vector3.zero; float near = float.MaxValue;
                    for (int k = -4; k <= 4; k++)
                    {
                        Vector3 p = a.Position + fa * (k / 4f);
                        float t = fb.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp(Vector3.Dot(Flat(p - b.Position), fb) / fb.sqrMagnitude, -1f, 1f);
                        Vector3 gap = Flat(p - (b.Position + fb * t));
                        if (gap.magnitude < near) { near = gap.magnitude; best = gap; }
                    }
                    float into = ra + rb - near;
                    if (into <= 0f || near < 1e-3f) continue;
                    Vector3 n = best / near;
                    float wa = b.Mass / (a.Mass + b.Mass), wb = 1f - wa;
                    a.Position += n * (into * wa * 0.2f); b.Position -= n * (into * wb * 0.2f);
                    float closing = Vector3.Dot(a.Velocity - b.Velocity, n);
                    if (closing < 0f) { a.Velocity -= n * (closing * wa * 1.2f); b.Velocity += n * (closing * wb * 1.2f); }
                }
                if (scene != Scene.Harbour) continue;
                Vector3 off = Flat(a.Position - new Vector3(isle.x, 0f, isle.y));
                float shore = isle.z + 3f + ra;
                if (off.magnitude < shore) Push(a, off.normalized, shore - off.magnitude);
                if (a.Position.x < -26f + ra && a.Position.z > -12f) Push(a, Vector3.right, -26f + ra - a.Position.x);
            }
        }

        static void Push(Body b, Vector3 n, float into)
        {
            b.Position += n * (into * 0.1f);
            float closing = Vector3.Dot(b.Velocity, n);
            if (closing < 0f) b.Velocity -= n * (closing * 1.1f);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Timing()
        {
            float now = bodies[0].Heel;
            if (lastHeel > 0.005f && now <= 0.005f && Mathf.Abs(bodies[0].Spin.z) > 0.01f)
            {
                if (crossed >= 0f) period = time - crossed;
                crossed = time;
            }
            lastHeel = now;
        }

        // ───────────────────────────── Drawing ─────────────────────────────

        Vector3? Focus()
        {
            if (scene == Scene.Harbour) return Flat((helm ? dinghy : fishing).Position) + Vector3.up;
            if (scene == Scene.Storm) return Flat(fishing.Position) + Vector3.up * 1.5f;
            return null;
        }

        void LateUpdate()
        {
            if (cam == null) return;
            var focus = Focus();
            if (orbit != null && focus.HasValue && !paused) orbit.Target = Vector3.Lerp(orbit.Target, focus.Value, 1f - Mathf.Exp(-Time.deltaTime * 3f));
            cam.ResetProjectionMatrix();
            var projection = cam.projectionMatrix;
            projection.m02 = (PanelGUI.ScreenWidth - PanelGUI.LeftInset) / Mathf.Max(1, Screen.width);
            cam.projectionMatrix = projection;
        }

        void Solid(Mesh mesh, Matrix4x4 at, Color tint, Material material = null)
        {
            if (mesh == null) return;
            block.SetColor("_Color", tint);
            Graphics.DrawMesh(mesh, at, material != null ? material : solid, 0, null, 0, block, ShadowCastingMode.On, true);
        }

        void Draw()
        {
            if (cam == null) return;
            Shader.SetGlobalVector("_SunDirection", -sun.transform.forward);
            view.Draw(cam, sea, wake, bodies, orbit != null ? orbit.Target : Vector3.zero, Mathf.Clamp01(windSpeed / 12f), windFrom + Mathf.PI, overcast, clear, isle, time);
            foreach (var b in bodies) Boat(b);
            if (scene == Scene.Harbour) { Solid(island, Matrix4x4.Translate(new Vector3(isle.x, 0f, isle.y)), Color.white); Solid(scenery, Matrix4x4.identity, Color.white); }
            if (scene == Scene.Load) foreach (var l in barge.Loads) Solid(crate, Matrix4x4.TRS(barge.ToWorld(l.At), barge.Turn, Vector3.one), Color.white);
            if (scene == Scene.Flood) Inside();

            air.Begin(cam); over.Begin(cam);
            foreach (var p in spray) air.Dot(p.at, p.size, new Color(0.85f, 0.9f, 0.95f, Mathf.Min(0.8f, p.life * 1.5f)));
            if (scene == Scene.Harbour)
            {
                // A thread to the next mark
                if (!helm) over.Dot(Marks[mark] + Vector3.up * 2.9f, 0.3f, MetaInk);
            }
            if (scene == Scene.Load && Mathf.Abs(barge.Heel) < 0.7f) Cursor();
            if (scene == Scene.Stability) Diagram();
            if (scene == Scene.Flood) Jets();
            if (forces) Overlay();
            air.Draw(false); over.Draw(true);
        }

        void Boat(Body b)
        {
            if (!art.TryGetValue(b, out var a)) return;
            var at = Matrix4x4.TRS(b.Origin, b.Turn, Vector3.one);
            bool open = scene == Scene.Flood && cutaway && b == barge;
            float side = open ? Mathf.Sign(Vector3.Dot(cam.transform.position - b.Position, b.Turn * Vector3.right)) : 0f;
            if (!open || side > 0f) Solid(a.Port, at, a.Tint);
            if (!open || side < 0f) Solid(a.Starboard, at, a.Tint);
            if (!open) { Solid(a.Deck, at, a.Tint); Solid(a.Fittings, at, a.Tint); }
            if (a.Rudder != null)
            {
                var fin = b.Fins.Find(f => f.Steers);
                if (fin != null) Solid(a.Rudder, at * Matrix4x4.TRS(new Vector3(0f, b.Lines.Depth > 1f ? 0f : -0.05f, -b.Lines.Length / 2f - 0.02f), Quaternion.Euler(0f, -b.Helm * b.HelmRange * Mathf.Rad2Deg, 0f), Vector3.one), a.Tint);
            }
            if (b.Sails.Count > 0) Rig(b, a, at);
        }

        void Rig(Body b, BoatArt a, Matrix4x4 at)
        {
            float d = b.Lines.Depth, z = 0.25f;
            var main = b.Sails[0]; var front = b.Sails[1];
            var turn = Quaternion.Euler(0f, -main.Boom * Mathf.Rad2Deg, 0f);
            var gooseneck = new Vector3(0f, d + 0.62f, z);
            Solid(a.Boom, at * Matrix4x4.TRS(gooseneck, turn, Vector3.one), Color.white);
            Solid(a.Board, at * Matrix4x4.Translate(new Vector3(0f, 0f, b.Fins[0].At.z)), Color.white);
            // The belly is to leeward, and flaps when the sail does not fill
            float fill = Mathf.Clamp(main.Attack * 2.5f, 0f, 1f), flap = (1f - fill) * Mathf.Sin(time * 23f) * 0.07f;
            float lee = main.Boom >= 0f ? 1f : -1f;
            Vector3 clew = gooseneck + turn * new Vector3(0f, 0.04f, -2.15f), belly = turn * Vector3.right * (lee * 0.3f * fill + flap);
            maker.Clear(); BoatArt.Sail(maker, gooseneck, new Vector3(0f, d + 5.25f, z), clew, belly, new Color(0.93f, 0.92f, 0.86f, 0.5f), new Color(0.85f, 0.2f, 0.12f, 0.5f));
            mainsail = maker.Build(mainsail); Solid(mainsail, at, Color.white, cloth);
            var tack = new Vector3(0f, d + 0.1f, b.Lines.Length / 2f - 0.1f);
            float boom = -front.Boom;
            Vector3 jibClew = new Vector3(Mathf.Sin(-boom) * 1.2f, d + 0.35f, tack.z - Mathf.Cos(boom) * 1.45f);
            maker.Clear(); BoatArt.Sail(maker, tack, new Vector3(0f, d + 4.4f, z + 0.12f), jibClew, Vector3.right * (lee * 0.24f * fill + flap), new Color(0.93f, 0.92f, 0.86f, 0.5f), new Color(0.93f, 0.92f, 0.86f, 0.5f));
            jib = maker.Build(jib); Solid(jib, at, Color.white, cloth);
            if (b.CrewMass <= 0f) return;
            for (int i = 0; i < 2; i++)
            {
                float out_ = b.Crew * (i == 0 ? 0.72f : 0.62f), where = i == 0 ? -0.95f : -0.25f;
                Solid(a.Crew, at * Matrix4x4.TRS(new Vector3(out_, d + 0.08f, where), Quaternion.Euler(0f, b.Crew >= 0f ? -55f : 55f, 0f) * Quaternion.Euler(-Mathf.Abs(b.Crew) * 28f, 0f, 0f), Vector3.one), Color.white);
            }
        }

        /// <summary> Water in the hold, lying level, and the walls between holds </summary>
        void Inside()
        {
            var at = Matrix4x4.TRS(barge.Origin, barge.Turn, Vector3.one);
            if (cutaway) Solid(bulkheadMesh, at, Color.white);
            while (waters.Count < barge.Compartments.Count) waters.Add(null);
            var top = new Color(0.16f, 0.55f, 0.68f, 0.5f); var wall = new Color(0.05f, 0.27f, 0.4f, 0.5f);
            var cut = new List<Vector3>();
            for (int k = 0; k < barge.Compartments.Count; k++)
            {
                var c = barge.Compartments[k];
                if (c.Water < 0.05f || c.World == null || !cutaway) continue;
                maker.Clear(); cut.Clear();
                var tri = c.Space.Triangles;
                for (int i = 0; i < tri.Length; i += 3)
                {
                    var poly = new Vector3[4]; int n = 0;
                    for (int e = 0; e < 3; e++)
                    {
                        Vector3 p = c.World[tri[i + e]], q = c.World[tri[i + (e + 1) % 3]];
                        if (p.y < c.Level) poly[n++] = p;
                        if (p.y < c.Level != q.y < c.Level) { var x = Vector3.Lerp(p, q, (c.Level - p.y) / (q.y - p.y)); poly[n++] = x; cut.Add(x); }
                    }
                    for (int j = 1; j + 1 < n; j++) maker.Three(poly[0], poly[j], poly[j + 1], wall);
                }
                if (cut.Count > 2)
                {
                    Vector3 mid = Vector3.zero; foreach (var p in cut) mid += p; mid /= cut.Count;
                    cut.Sort((p, q) => Mathf.Atan2(p.x - mid.x, p.z - mid.z).CompareTo(Mathf.Atan2(q.x - mid.x, q.z - mid.z)));
                    for (int i = 0; i < cut.Count; i++)
                    {
                        int first = maker.Point(mid, Vector3.up, top); maker.Point(cut[i], Vector3.up, top); maker.Point(cut[(i + 1) % cut.Count], Vector3.up, top);
                        maker.Triangle(first, first + 1, first + 2);
                    }
                }
                waters[k] = maker.Build(waters[k]); Solid(waters[k], Matrix4x4.identity, Color.white);
            }
        }

        void Jets()
        {
            foreach (var c in barge.Compartments)
            {
                if (c.HoleArea <= 0f) continue;
                Vector3 at = barge.ToWorld(c.Hole);
                over.Dot(at, 0.22f, WeightInk);
                if (c.Inflow > 0.02f) over.Arrow(at, at + barge.Turn * Vector3.left * (0.5f + c.Inflow * 2.5f), 0.08f, WaterInk);
            }
        }

        void Cursor()
        {
            int below = 0;
            foreach (var l in barge.Loads) if (Mathf.Abs(l.At.x - cursor.x) < CrateSide * 0.7f && Mathf.Abs(l.At.z - cursor.z) < CrateSide * 0.7f) below++;
            float h = CrateSide / 2f; var c = new Vector3(cursor.x, barge.Lines.Depth + 0.08f + below * CrateSide, cursor.z);
            var p = new[] { barge.ToWorld(c + new Vector3(-h, 0f, -h)), barge.ToWorld(c + new Vector3(h, 0f, -h)), barge.ToWorld(c + new Vector3(h, 0f, h)), barge.ToWorld(c + new Vector3(-h, 0f, h)) };
            for (int i = 0; i < 4; i++) over.Line(p[i], p[(i + 1) % 4], 0.07f, MetaInk);
        }

        /// <summary> Weight, buoyancy, the centres and the righting arm </summary>
        void Diagram()
        {
            var b = bodies[0];
            float size = orbit != null ? orbit.Distance / 12f : 1f, wide = 0.035f * size;
            Vector3 g = b.Position, up = b.Turn * Vector3.up;
            Vector3 centre = held ? new Vector3(heeled.Buoyancy.x, b.Position.y + heeled.Buoyancy.y, heeled.Buoyancy.z) : CentreOfBuoyancy(b);
            // Drawn a little in front so that the hull does not hide the lines
            Vector3 front = Vector3.back * (b.Hull.High.z * 0.02f);
            g += front; centre += front;
            float top = g.y + Mathf.Max(1.4f, b.Hull.High.y - b.Gravity.y) * 1.2f * Mathf.Max(1f, size * 0.8f);
            over.Line(g - up * size, g + up * Mathf.Max(2f * size, gm * 1.2f), wide * 0.35f, new Color(1f, 1f, 1f, 0.5f));
            over.Line(new Vector3(centre.x, centre.y, g.z), new Vector3(centre.x, top, g.z), wide * 0.35f, new Color(WaterInk.r, WaterInk.g, WaterInk.b, 0.7f));
            over.Arrow(g, g + Vector3.down * (1.6f * size), wide, WeightInk);
            over.Arrow(centre, centre + Vector3.up * (1.6f * size), wide, WaterInk);
            over.Line(g, new Vector3(centre.x, g.y, g.z), wide * 1.5f, ArmInk);
            over.Dot(g, 0.11f * size, WeightInk); over.Dot(centre, 0.11f * size, WaterInk);
            over.Dot(g + up * gm, 0.1f * size, MetaInk);
        }

        Vector3 CentreOfBuoyancy(Body b)
        {
            var points = new Vector3[b.Hull.Points.Length];
            for (int i = 0; i < points.Length; i++) points[i] = b.ToWorld(b.Hull.Points[i]);
            return Displaced.Under(points, b.Hull.Triangles, 0f).Centre;
        }

        void Overlay()
        {
            foreach (var b in bodies)
            {
                if (!b.Record) continue;
                float scale = 1.5f * b.Forces.Count / Mathf.Max(1f, b.Mass * Sea.G);
                for (int i = 0; i < b.Forces.Count; i++)
                {
                    var (at, f) = b.Forces[i];
                    Vector3 way = Vector3.ClampMagnitude(f * (scale * 0.45f), 1.4f);
                    // Drawn pushing against the hull from outside
                    over.Arrow(at - way, at, 0.018f, new Color(0.3f, 0.85f, 1f, 0.75f));
                }
                if (scene == Scene.Stability || b.Buoyancy.y < 1f) continue;
                Vector3 centre = CentreOfBuoyancy(b);
                over.Dot(b.Position, 0.18f, WeightInk); over.Dot(centre, 0.18f, WaterInk);
                over.Arrow(b.Position, b.Position + Vector3.down * 2f, 0.05f, WeightInk); over.Arrow(centre, centre + Vector3.up * 2f * (b.Buoyancy.y / (b.TotalMass * Sea.G)), 0.05f, WaterInk);
                var u = Fleet.Upright(b.Hull, Fleet.DraughtFor(b.Hull, Mathf.Min(b.Hull.Volume * 0.98f, b.TotalMass / Sea.Density)));
                over.Dot(b.ToWorld(new Vector3(0f, u.Centre.y + u.InertiaRoll / Mathf.Max(0.01f, u.Volume), b.Gravity.z)), 0.15f, MetaInk);
            }
        }

        // ───────────────────────────── Land ─────────────────────────────

        static float Ground(float d, float turn) => (20f - d) * 0.22f + (d < 19f ? (19f - d) * (0.06f + 0.05f * Mathf.Sin(turn * 3f) * Mathf.Sin(d * 0.4f)) : 0f);

        /// <summary> A sandy island with grass on top and a lighthouse </summary>
        static Mesh Island()
        {
            var m = new Maker();
            const int around = 48, out_ = 26;
            m.Grid(around, out_, (i, j) =>
            {
                float turn = i * Mathf.PI * 2f / around, d = 34f * j / out_;
                return new Vector3(Mathf.Sin(turn) * d, Mathf.Max(-4f, Ground(d, turn)), Mathf.Cos(turn) * d);
            }, (i, j) =>
            {
                float d = 34f * j / out_;
                return d < 14f ? new Color(0.3f, 0.45f, 0.2f, 0.5f) : d < 17f ? new Color(0.5f, 0.52f, 0.3f, 0.5f) : new Color(0.8f, 0.71f, 0.5f, 0.5f);
            });
            float top = 5f;
            for (int i = 0; i < 6; i++) m.Rod(new Vector3(0f, top + i * 2f, 0f), new Vector3(0f, top + i * 2f + 2f, 0f), 2f - i * 0.17f, i % 2 == 0 ? new Color(0.92f, 0.9f, 0.86f, 0.5f) : new Color(0.75f, 0.14f, 0.1f, 0.5f), 2f - (i + 1) * 0.17f, 16, false);
            m.Rod(new Vector3(0f, top + 12f, 0f), new Vector3(0f, top + 12.25f, 0f), 1.45f, new Color(0.15f, 0.16f, 0.18f, 0.5f), -1f, 16);
            m.Rod(new Vector3(0f, top + 12.25f, 0f), new Vector3(0f, top + 13.4f, 0f), 0.75f, new Color(1f, 0.93f, 0.55f, 0.5f), -1f, 12);
            m.Rod(new Vector3(0f, top + 13.4f, 0f), new Vector3(0f, top + 14.3f, 0f), 1f, new Color(0.75f, 0.14f, 0.1f, 0.5f), 0.05f, 16);
            var random = new System.Random(4);
            for (int i = 0; i < 40; i++)
            {
                float turn = (float)random.NextDouble() * 6.28f, d = 4f + 11f * (float)random.NextDouble(), y = Ground(d, turn);
                var p = new Vector3(Mathf.Sin(turn) * d, y, Mathf.Cos(turn) * d); float tall = 1.6f + 2f * (float)random.NextDouble();
                m.Rod(p, p + Vector3.up * tall * 0.35f, 0.14f, new Color(0.35f, 0.24f, 0.15f, 0.5f), -1f, 6, false);
                m.Rod(p + Vector3.up * tall * 0.3f, p + Vector3.up * (tall + 0.8f), tall * 0.33f, new Color(0.13f, 0.3f, 0.16f, 0.5f), 0.02f, 9);
            }
            return m.Build();
        }

        /// <summary> The stone quay along the west side, with sheds behind </summary>
        static Mesh Quay()
        {
            var m = new Maker();
            var stone = new Color(0.55f, 0.53f, 0.49f, 0.5f); var dark = new Color(0.25f, 0.17f, 0.11f, 0.5f);
            m.Box(new Vector3(-32f, -1.2f, 26f), new Vector3(9f, 4f, 76f), stone);
            var random = new System.Random(9);
            for (float z = -11f; z < 63f; z += 3.6f)
            {
                m.Rod(new Vector3(-27.3f, -2.5f, z), new Vector3(-27.3f, 1.35f, z), 0.22f, dark);
                m.Rod(new Vector3(-28.2f, 0.8f, z + 1.8f), new Vector3(-28.2f, 1.3f, z + 1.8f), 0.14f, new Color(0.1f, 0.1f, 0.11f, 0.5f));
                m.Box(new Vector3(-32f, 0.81f, z), new Vector3(8.9f, 0.02f, 0.06f), dark);
            }
            Color[] walls = { new Color(0.75f, 0.33f, 0.22f, 0.5f), new Color(0.86f, 0.78f, 0.58f, 0.5f), new Color(0.35f, 0.55f, 0.62f, 0.5f), new Color(0.9f, 0.9f, 0.86f, 0.5f) };
            for (int i = 0; i < 7; i++)
            {
                float z = -6f + i * 10f, tall = 2.6f + 2f * (float)random.NextDouble(); var c = walls[i % walls.Length];
                m.Box(new Vector3(-34f, 0.8f + tall / 2f, z), new Vector3(4f, tall, 6f), c);
                Vector3 a = new Vector3(-36.3f, 0.8f + tall, z - 3.2f), b = new Vector3(-31.7f, 0.8f + tall, z - 3.2f), t = new Vector3(-34f, 2.3f + tall, z - 3.2f), far = Vector3.forward * 6.4f;
                var roof = new Color(0.4f, 0.2f, 0.16f, 0.5f);
                m.Quad(b, b + far, t + far, t, roof); m.Quad(t, t + far, a + far, a, roof); m.Three(a, t, b, c); m.Three(a + far, b + far, t + far, c);
                for (int k = -1; k <= 1; k++) m.Box(new Vector3(-31.99f, 2f, z + k * 1.8f), new Vector3(0.04f, 0.9f, 0.8f), new Color(0.1f, 0.17f, 0.22f, 0.5f));
            }
            return m.Build();
        }

        // ───────────────────────────── Panel ─────────────────────────────

        static string Degrees(float radians) => $"{radians * Mathf.Rad2Deg:0.0}°";

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Afloat", "The water pushes on every wet triangle");
            int row = PanelGUI.Toolbar((int)scene < 3 ? (int)scene : -1, new[] { "Harbour (1)", "Stability (2)", "Load (3)" });
            if (row >= 0 && row != (int)scene) Use((Scene)row);
            row = PanelGUI.Toolbar((int)scene >= 3 ? (int)scene - 3 : -1, new[] { "Flood (4)", "Storm (5)" });
            if (row >= 0 && row + 3 != (int)scene) Use((Scene)(row + 3));

            switch (scene)
            {
                case Scene.Harbour: HarbourPanel(); break;
                case Scene.Stability: StabilityPanel(); break;
                case Scene.Load: LoadPanel(); break;
                case Scene.Flood: FloodPanel(); break;
                default: StormPanel(); break;
            }

            PanelGUI.Header("View");
            forces = PanelGUI.Toggle("Pressure and centres (F)", forces);
            PanelGUI.Value("Each step, 90 a second", $"{ms:0.00} ms");
            if (PanelGUI.Button(paused ? "Resume (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Restart();
            PanelGUI.End();
        }

        void Afloat(Body b)
        {
            PanelGUI.Value("Weight", $"{b.TotalMass * Sea.G / 1000f:0.0} kN", WeightInk);
            PanelGUI.Value("Push of the water", $"{b.Buoyancy.y / 1000f:0.0} kN", WaterInk);
            PanelGUI.Value("Heel · trim", $"{Degrees(b.Heel)} · {Degrees(b.Trim)}");
        }

        void HarbourPanel()
        {
            PanelGUI.Header("Harbour");
            PanelGUI.Muted(helm ? "You have the dinghy: A D the helm, W S haul in and let out the sheet. Tab: back to the fishing boat." : "WASD or arrows drive the fishing boat. Tab takes the dinghy's helm.");
            windSpeed = PanelGUI.Slider("Wind", windSpeed, 0f, 9f, "0.0 m/s");
            PanelGUI.Header("Fishing boat");
            PanelGUI.Value("Speed", $"{fishing.Speed * 1.944f:0.0} kn");
            PanelGUI.Value("Screw pushes", $"{fishing.Push / 1000f:0.0} kN");
            PanelGUI.Value("Water drags", $"{Mathf.Max(0f, -Vector3.Dot(fishing.Drag, fishing.Forward)) / 1000f:0.0} kN");
            PanelGUI.Value("Wet skin", $"{fishing.WetArea:0.0} m²");
            if (!helm) PanelGUI.Value("Helm", auto ? "going round on its own (P)" : "yours (P)");
            PanelGUI.Header("Dinghy");
            float angle = Mathf.Abs(Pilot.Around(dinghy.Yaw - windFrom));
            PanelGUI.Value("Speed", $"{dinghy.Speed * 1.944f:0.0} kn");
            PanelGUI.Value("Off the wind", Degrees(angle));
            PanelGUI.Value("Heel", Degrees(dinghy.Heel));
            if (!helm) PanelGUI.Value($"To mark {mark + 1} · tacks", $"{Vector3.ProjectOnPlane(Marks[mark] - dinghy.Position, Vector3.up).magnitude:0} m · {sailor.Tacks}");
        }

        void StabilityPanel()
        {
            var b = bodies[0];
            PanelGUI.Header("Stability");
            int pick = PanelGUI.Toolbar(shape, Shapes);
            if (pick != shape) { shape = pick; Use(Scene.Stability); return; }
            float degrees = PanelGUI.Slider("Heel (A D)", heel * Mathf.Rad2Deg, -90f, 90f, "0.0°");
            if (Mathf.Abs(degrees - heel * Mathf.Rad2Deg) > 0.01f) { heel = degrees * Mathf.Deg2Rad; held = true; }
            if (PanelGUI.Button(held ? "Let go (Enter)" : "Hold again (Enter)")) Release();
            float arm = held ? heeled.Arm : CentreOfBuoyancy(b).x - b.Position.x;
            PanelGUI.Value("Metacentric height I/V − BG", $"{gm:0.000} m", MetaInk);
            PanelGUI.Value("Righting arm GZ", $"{arm:0.000} m", ArmInk);
            PanelGUI.Value("Righting moment", $"{arm * b.Mass * Sea.G / 1000f:0.0} kN·m");
            if (!held)
            {
                PanelGUI.Value("Heel now", Degrees(b.Heel));
                float k = Mathf.Sqrt(b.Inertia.z * (1f + b.AddedSpin.z) / b.Mass);
                PanelGUI.Value("Roll period, measured", period > 0f ? $"{period:0.00} s" : "–");
                if (gm > 0f) PanelGUI.Value("2π k / √(g GM)", $"{2f * Mathf.PI * k / Mathf.Sqrt(Sea.G * gm):0.00} s");
            }
            here.Clear(); float at = Mathf.Abs(heel) * Mathf.Rad2Deg;
            float top = 0f, low = 0f; foreach (var p in measured.Points) { top = Mathf.Max(top, p.y); low = Mathf.Min(low, p.y); }
            here.Add(at, low); here.Add(at, top);
            LineChart.Draw(PanelGUI.Reserve(190), new[] { sided, linear, measured, here }, low * 1.1f, Mathf.Max(0.05f, top * 1.25f), "0.00", "GZ in metres, heel from 0° to 90°");
            PanelGUI.Muted("Green: cut from the hull. Yellow: GM sin φ. Grey: walls upright, (GM + BM tan²φ / 2) sin φ. Both drawn to 45°.");
            PanelGUI.Muted("Red G: weight. Blue B: the centre of what is under water. Yellow M: the metacentre. Green: the righting arm.");
        }

        void LoadPanel()
        {
            PanelGUI.Header("Load");
            PanelGUI.Muted("Click the deck, or move the frame with WASD and press Enter. Backspace takes one off.");
            if (PanelGUI.Button("Put a crate (Enter)")) Place();
            PanelGUI.Value("Crates on board", $"{barge.Loads.Count} of 4.5 t");
            if (fallen > 0) PanelGUI.Value("Gone over the side", $"{fallen}", WeightInk);
            Afloat(barge);
            var g = barge.Gravity;
            PanelGUI.Value("Weight above the keel", $"{g.y:0.00} m");
            PanelGUI.Value("Weight off the middle", $"{g.x:0.00} m");
            PanelGUI.Value("Metacentric height", $"{loadGm:0.00} m", MetaInk);
            PanelGUI.Value("List from atan(x / GM)", loadGm > 0.05f ? Degrees(Mathf.Atan(g.x / loadGm)) : "none holds");
            float free = Mathf.Min(barge.ToWorld(new Vector3(-3f, barge.Lines.Depth, 0f)).y, barge.ToWorld(new Vector3(3f, barge.Lines.Depth, 0f)).y);
            PanelGUI.Value("Lowest side above water", $"{free:0.00} m");
            PanelGUI.Muted("Stack them high and the weight climbs towards the metacentre; past it there is nothing to bring the barge back.");
        }

        void FloodPanel()
        {
            PanelGUI.Header("Flood");
            bool now = PanelGUI.Toggle("Bulkheads between the holds (B)", bulkheads);
            if (now != bulkheads) { bulkheads = now; Restart(); }
            cutaway = PanelGUI.Toggle("Cut open the near side (K)", cutaway);
            PanelGUI.Muted("Open a hole in the side, stern to bow:");
            GUILayout.BeginHorizontal();
            string[] names = { "Z", "X", "C", "V" };
            for (int i = 0; i < 4; i++) if (GUILayout.Button(holes[i] ? names[i] + " open" : names[i])) Hole(i);
            GUILayout.EndHorizontal();
            float inside = 0f;
            for (int k = 0; k < barge.Compartments.Count; k++)
            {
                var c = barge.Compartments[k]; inside += c.Water;
                PanelGUI.Value(barge.Compartments.Count > 1 ? $"Hold {k + 1}" : "The hold", $"{c.Water * Sea.Density / 1000f:0.0} t · {c.Inflow * 1000f:+0;-0;0} L/s", c.Water > 0.1f ? WaterInk : Color.white);
            }
            PanelGUI.Value("Water on board", $"{inside * Sea.Density / 1000f:0.0} t");
            PanelGUI.Value("Since the first hole", $"{flooded:0} s");
            Afloat(barge);
            float high = float.MinValue; for (int i = -4; i <= 4; i++) high = Mathf.Max(high, barge.ToWorld(new Vector3(0f, barge.Lines.Depth, i * 1.9f)).y);
            PanelGUI.Value("Deck", high > 0f ? $"{high:0.00} m above" : $"{-high:0.00} m under", high > 0f ? ArmInk : WeightInk);
            PanelGUI.Muted("Q = 0.6 a √(2g Δh). The water inside lies level however she leans, and runs to the low side.");
        }

        void StormPanel()
        {
            PanelGUI.Header("Storm");
            PanelGUI.Muted(auto ? "The pilot keeps her head to the sea. Steer with WASD to take over, and see what happens beam on." : "The helm is yours: WASD. P gives it back to the pilot.");
            auto = PanelGUI.Toggle("Pilot: head to the sea (P)", auto);
            PanelGUI.Value("Speed", $"{fishing.Speed * 1.944f:0.0} kn");
            PanelGUI.Value("Off the waves", Degrees(Mathf.Abs(Pilot.Around(fishing.Yaw))));
            Afloat(fishing);
            PanelGUI.Value("Wet skin", $"{fishing.WetArea:0.0} m²");
            PanelGUI.Value("Screw", fishing.Push > 0f ? "in the water" : fishing.Throttle != 0f ? "racing in the air" : "stopped");
        }
    }
}
