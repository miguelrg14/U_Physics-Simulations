// Miguel Rodríguez Gallego
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsSim.Shared;

namespace PhysicsSim.StickyMembrane
{
    /// <summary>
    ///     A ball pressed into a stretchy sheet that it sticks to, then pulled away. The glue lets go where it carries
    ///     most force, so the sheet peels from the rim inwards, and the force on the ball is drawn as it is pulled
    /// </summary>
    [DemoScene("SM_StickyMembrane")]
    public class StickyMembraneDemo : MonoBehaviour
    {
        const float Dt = 1f / 60f;
        static readonly Color Calm = new Color(0.46f, 0.6f, 0.68f), Taut = new Color(0.98f, 0.62f, 0.28f);
        static readonly Color Held = new Color(0.36f, 0.86f, 0.5f), Failing = new Color(0.96f, 0.22f, 0.2f);

        readonly StickySettings settings = new StickySettings();
        Membrane sheet;
        Script script;
        Probe probe = Probe.PeelTest;
        Material material;
        Mesh cloth, ball, frame;
        Vector3[] normals;
        Color[] colors;
        MaterialPropertyBlock tint;
        Camera cam;
        OrbitCamera orbit;
        ShapeBatch shapes;

        readonly ChartSeries now = new ChartSeries(new Color32(240, 186, 90, 255), 400), before = new ChartSeries(new Color32(96, 190, 235, 120), 400);
        float accumulator, peak, work, lastPulled, lastPeak, lastWork, depth = 0.45f;
        bool paused, dragging;
        int cycle = -1;
        Vector3 hand;

        void Awake()
        {
            material = new Material(Shader.Find("Hidden/PhysicsSim/Sticky")) { hideFlags = HideFlags.HideAndDontSave };
            tint = new MaterialPropertyBlock();
            shapes = new ShapeBatch();
            cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false;
                cam.fieldOfView = 45f;
                cam.nearClipPlane = 0.02f;
                cam.farClipPlane = 60f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.075f, 0.085f, 0.11f);
                if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
                orbit.Target = new Vector3(0f, -0.15f, -0.55f);
                orbit.Distance = 4.4f;
                orbit.Yaw = -76f;
                orbit.Pitch = 12f;
                orbit.MinDistance = 1f;
                orbit.MaxDistance = 15f;
            }
            ball = Sphere(1f, 40, 24);
            frame = Frame(settings.Width);
            Restart();
        }

        void OnDestroy()
        {
            Destroy(material);
            Destroy(cloth);
            Destroy(ball);
            Destroy(frame);
            shapes?.Dispose();
        }

        void Restart()
        {
            sheet = new Membrane(settings, new Vector3(0f, 0f, -1.2f));
            script = new Script(probe) { Depth = depth, Hold = script?.Hold ?? 0.6f };
            hand = sheet.Ball;
            now.Clear();
            before.Clear();
            peak = work = lastPulled = lastPeak = lastWork = 0f;
            cycle = -1;
            BuildCloth();
        }

        // ───────────────────────────── Meshes ─────────────────────────────

        void BuildCloth()
        {
            if (cloth != null) Destroy(cloth);
            int n = sheet.N;
            cloth = new Mesh { name = "Sheet" };
            cloth.MarkDynamic();
            cloth.vertices = sheet.X;
            var tris = new int[(n - 1) * (n - 1) * 6];
            int t = 0;
            for (int j = 0; j < n - 1; j++)
                for (int i = 0; i < n - 1; i++)
                {
                    int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            cloth.triangles = tris;
            colors = new Color[n * n];
            normals = new Vector3[n * n];
        }

        static Mesh Sphere(float r, int around, int up)
        {
            var v = new Vector3[(around + 1) * (up + 1)];
            var tris = new int[around * up * 6];
            for (int j = 0; j <= up; j++)
                for (int i = 0; i <= around; i++)
                {
                    float a = i * Mathf.PI * 2f / around, b = j * Mathf.PI / up;
                    v[j * (around + 1) + i] = new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a)) * r;
                }
            int t = 0;
            for (int j = 0; j < up; j++)
                for (int i = 0; i < around; i++)
                {
                    int a = j * (around + 1) + i, c = a + around + 1;
                    tris[t++] = a; tris[t++] = a + 1; tris[t++] = c;
                    tris[t++] = a + 1; tris[t++] = c + 1; tris[t++] = c;
                }
            var m = new Mesh { vertices = v, triangles = tris, normals = Array.ConvertAll(v, x => x.normalized) };
            var c32 = new Color[v.Length];
            for (int i = 0; i < c32.Length; i++) c32[i] = Color.white;
            m.colors = c32;
            return m;
        }

        /// <summary> Four bars round the edge of the sheet </summary>
        static Mesh Frame(float width)
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var norms = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            void Box(Vector3 c, Vector3 s)
            {
                var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
                for (int f = 0; f < 6; f++)
                {
                    var n = axes[f % 3] * (f < 3 ? 1f : -1f);
                    var u = axes[(f + 1) % 3];
                    var w = Vector3.Cross(n, u);
                    int start = verts.Count;
                    foreach (var (p, q) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                    {
                        verts.Add(c + Vector3.Scale(n + u * p + w * q, s * 0.5f));
                        norms.Add(n);
                    }
                    tris.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
                }
            }
            float h = width / 2f + 0.04f, t = 0.08f;
            Box(new Vector3(0f, h, 0f), new Vector3(2f * h + t, t, t));
            Box(new Vector3(0f, -h, 0f), new Vector3(2f * h + t, t, t));
            Box(new Vector3(h, 0f, 0f), new Vector3(t, 2f * h - t, t));
            Box(new Vector3(-h, 0f, 0f), new Vector3(t, 2f * h - t, t));
            var m = new Mesh();
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetTriangles(tris, 0);
            var c32 = new Color[verts.Count];
            for (int i = 0; i < c32.Length; i++) c32[i] = Color.white;
            m.colors = c32;
            return m;
        }

        // ───────────────────────────── Update ─────────────────────────────

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R)) Restart();
            if (LabInput.KeyDown(Key.Digit1)) Use(Probe.PeelTest);
            if (LabInput.KeyDown(Key.Digit2)) Use(Probe.Smear);
            if (LabInput.KeyDown(Key.Digit3)) Use(Probe.Free);
            if (LabInput.KeyDown(Key.X)) sheet.Release();
            Hand();
            if (paused) return;
            accumulator = Mathf.Min(accumulator + Time.deltaTime, Dt * 4f);
            while (accumulator >= Dt)
            {
                accumulator -= Dt;
                var to = probe == Probe.Free ? Vector3.MoveTowards(sheet.Ball, hand, 2.5f * Dt) : script.Next(sheet, Dt);
                sheet.Step(Dt, to);
                Measure();
            }
        }

        void Use(Probe p)
        {
            probe = p;
            script.Probe = p;
            script.Restart();
            now.Clear();
            before.Clear();
        }

        /// <summary> In free play the ball follows the mouse across a plane facing the camera, and Q and E move it in depth </summary>
        void Hand()
        {
            if (probe != Probe.Free || cam == null) return;
            if (LabInput.KeyHeld(Key.E)) hand.z += 0.8f * Time.deltaTime;
            if (LabInput.KeyHeld(Key.Q)) hand.z -= 0.8f * Time.deltaTime;
            hand.z = Mathf.Clamp(hand.z, -1.6f, 0.4f);
            if (LabInput.LeftDown && !LabInput.MouseOverPanel) dragging = true;
            if (!LabInput.LeftHeld) dragging = false;
            if (!dragging) return;
            var ray = cam.ScreenPointToRay(LabInput.MousePosition);
            var plane = new Plane(-cam.transform.forward, sheet.Ball);
            if (!plane.Raycast(ray, out float d)) return;
            var p = ray.GetPoint(d);
            float edge = settings.Width / 2f - settings.Radius;
            hand = new Vector3(Mathf.Clamp(p.x, -edge, edge), Mathf.Clamp(p.y, -edge, edge), Mathf.Clamp(p.z, -1.6f, 0.4f));
        }

        void Measure()
        {
            float f = sheet.Pull.z;
            if (probe == Probe.PeelTest)
            {
                if (script.Cycle != cycle)
                {
                    cycle = script.Cycle;
                    if (now.Points.Count > 0)
                    {
                        before.Clear();
                        foreach (var p in now.Points) before.Add(p.x, p.y);
                        lastPeak = peak;
                        lastWork = work;
                    }
                    now.Clear();
                    peak = work = lastPulled = 0f;
                }
                if (!script.Pulling) return;
                peak = Mathf.Max(peak, f);
                work += Mathf.Max(0f, f) * (script.Pulled - lastPulled);
                lastPulled = script.Pulled;
                now.Add(script.Pulled * 100f, f);
            }
            else now.Add(sheet.Time, f);
        }

        // ───────────────────────────── Drawing ─────────────────────────────

        void LateUpdate()
        {
            int n = sheet.N;
            for (int k = 0; k < colors.Length; k++)
            {
                var c = Color.Lerp(Calm, Taut, Mathf.Clamp01(sheet.Strain[k] / 0.3f));
                // Every fourth row and column darker, so the stretch can be read off the grid
                if (k % n % 4 == 0 || k / n % 4 == 0) c *= 0.8f;
                if (sheet.Bonded[k])
                {
                    float load = settings.Rule == BreakRule.Force ? sheet.Force[k] / Mathf.Max(1e-5f, sheet.Strength(sheet.Age[k])) : (sheet.X[k] - sheet.Rest[k]).magnitude / settings.StretchLimit;
                    c = Color.Lerp(Held, Failing, Mathf.Clamp01(load));
                }
                if (sheet.Flash[k] > 0f) c = Color.Lerp(c, Color.white, sheet.Flash[k] / 0.35f);
                colors[k] = c;
            }
            cloth.vertices = sheet.X;
            cloth.colors = colors;
            cloth.RecalculateNormals();
            cloth.RecalculateBounds();
            tint.SetColor("_Color", Color.white);
            tint.SetFloat("_Shine", 0.12f);
            Graphics.DrawMesh(cloth, Matrix4x4.identity, material, 0, null, 0, tint);
            var b = new MaterialPropertyBlock();
            b.SetColor("_Color", new Color(0.86f, 0.84f, 0.8f));
            b.SetFloat("_Shine", 0.6f);
            Graphics.DrawMesh(ball, Matrix4x4.TRS(sheet.Ball, Quaternion.identity, Vector3.one * settings.Radius * 0.995f), material, 0, null, 0, b);
            var f = new MaterialPropertyBlock();
            f.SetColor("_Color", new Color(0.3f, 0.32f, 0.36f));
            f.SetFloat("_Shine", 0.2f);
            Graphics.DrawMesh(frame, Matrix4x4.identity, material, 0, null, 0, f);

            // A thin line from each bond to its spot on the ball, so the creep of the glue shows
            shapes.Clear();
            for (int k = 0; k < sheet.X.Length; k++)
                if (sheet.Bonded[k]) shapes.Line(sheet.X[k], sheet.Ball + sheet.Anchor[k], new Color(1f, 1f, 1f, 0.35f));
            if (probe == Probe.Free) shapes.Circle(hand, 0.05f, new Color(1f, 1f, 1f, 0.5f));
            shapes.Render();
        }

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Sticky Membrane", "Glue that lets go where it is loaded");

            PanelGUI.Header("What the ball does");
            var p = (Probe)PanelGUI.Toolbar((int)probe, new[] { "Peel test (1)", "Smear (2)", "Free (3)" });
            if (p != probe) Use(p);
            if (probe == Probe.Free) PanelGUI.Muted("Left drag moves the ball, Q and E move it in and out. X lets go of everything.");
            else
            {
                depth = script.Depth = PanelGUI.Slider("Press depth (m)", depth, 0.05f, 0.5f, "0.00");
                if (probe == Probe.PeelTest) script.Hold = PanelGUI.Slider("Hold (s)", script.Hold, 0f, 2f, "0.00");
                PanelGUI.Value("Now", script.Phase);
            }

            PanelGUI.Header("Glue");
            var rule = (BreakRule)PanelGUI.Toolbar((int)settings.Rule, new[] { "Breaks by force", "Breaks by stretch" });
            if (rule != settings.Rule)
            {
                settings.Rule = rule;
                Restart();
            }
            if (settings.Rule == BreakRule.Force)
            {
                settings.Tack = PanelGUI.LogSlider("Tack (Pa)", settings.Tack, 200f, 20000f, "0");
                settings.Cure = PanelGUI.LogSlider("Cure time (s)", settings.Cure, 0.02f, 3f, "0.00");
                PanelGUI.Muted("A bond holds tack × its share of the sheet, reached as the glue cures. Only pulling away from the ball opens it; along the ball it creeps.");
            }
            else
            {
                settings.StretchLimit = PanelGUI.Slider("Lets go at (m)", settings.StretchLimit, 0.05f, 0.8f, "0.00");
                PanelGUI.Muted("The rule of the thesis this demo grew from: a point lets go once it is this far from home, whatever it carries.");
            }

            PanelGUI.Header("Sheet");
            settings.Stiffness = PanelGUI.LogSlider("Stiffness (N/m)", settings.Stiffness, 30f, 5000f, "0");
            settings.Substeps = PanelGUI.IntSlider("Substeps", settings.Substeps, 2, 32);
            bool g = PanelGUI.Toggle("Gravity", settings.Gravity > 0f);
            settings.Gravity = g ? 9.81f : 0f;

            PanelGUI.Header("Measured");
            PanelGUI.Value("Bonds holding", sheet.Bonds.ToString(), Held);
            PanelGUI.Value("Holding force", $"{sheet.Pull.z:0.0} N");
            if (probe == Probe.PeelTest)
            {
                PanelGUI.Value("This pull: peak · work", $"{peak:0.0} N · {work:0.00} J", now.Color);
                if (lastPeak > 0f) PanelGUI.Value("Last pull: peak · work", $"{lastPeak:0.0} N · {lastWork:0.00} J", before.Color);
                LineChart.Draw(PanelGUI.Reserve(110), new[] { before, now }, format: "0.0' N'", caption: "force while pulling (+ holds the ball), against cm pulled");
            }
            else LineChart.Draw(PanelGUI.Reserve(110), new[] { now }, format: "0.0' N'", caption: "force on the ball over time");
            PanelGUI.Muted("Green bonds are safe, red ones are about to go, white ones just went. The sheet warms where it stretches.");
            if (PanelGUI.Button(paused ? "Resume (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Restart();
            PanelGUI.End();
        }
    }
}
