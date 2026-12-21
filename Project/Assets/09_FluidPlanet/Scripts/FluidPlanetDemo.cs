// Miguel Rodríguez Gallego
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using PhysicsSim.Fluid3D;
using PhysicsSim.Shared;

namespace PhysicsSim.FluidPlanet
{
    /// <summary> An ocean of SPH particles held by a planet's radial gravity, flowing over terrain given by an SDF </summary>
    [DemoScene("FL_FluidPlanet")]
    public class FluidPlanetDemo : MonoBehaviour
    {
        const float TimeStep = 1f / 60f;
        const float Spacing = 0.1f;
        const int Capacity = 1 << 16;
        const float Space = 10f;

        enum Scenario { Ocean, DeepOcean, Comet, Rain }

        readonly PlanetSdf planet = new PlanetSdf();
        Sph3DSettings settings;
        GpuFluid3D fluid;
        ParticleRenderer3D particles;
        Scenario scenario = Scenario.Ocean;
        bool paused;
        float interactionStrength = 30f;
        string error;

        Mesh planetMesh;
        Material planetMaterial;
        float meshAmplitude = -1f;
        ShapeBatch shapes;
        OrbitCamera orbit;
        Camera cam;

        float meanDensity, maxDensity, nextReadback, frameMs;
        bool readbackPending;

        void Awake()
        {
            shapes = new ShapeBatch();
            settings = new Sph3DSettings
            {
                BoxX = Space, BoxY = Space, BoxZ = Space, BoxBottom = -0.5f * Space,
                RadialGravity = true, Planet = planet,
            };
            cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false;
                cam.fieldOfView = 40f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 200f;
                cam.backgroundColor = new Color32(6, 8, 14, 255);
                if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
                orbit.Target = Vector3.zero;
                orbit.Distance = 12f;
                orbit.Yaw = 20f;
                orbit.Pitch = 20f;
            }

            var shader = Resources.Load<Shader>("PhysicsSim-Planet");
            if (shader != null) planetMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };

            if (!GpuFluid3D.Supported)
            {
                error = "This fluid runs in compute shaders, which web builds and some devices do not have. Open the project in Unity or make a desktop build to see it.";
                return;
            }
            particles = new ParticleRenderer3D
            {
                Radius = Spacing * 0.6f,
                Slow = new Color32(30, 92, 200, 255),
                Mid = new Color32(40, 140, 210, 255),
                Fast = new Color32(230, 245, 255, 255),
            };
            fluid = new GpuFluid3D(settings, Capacity, new Vector3(Space, Space, Space)) { InteractionRadius = 1.2f };
            Load(scenario);
        }

        void OnDestroy()
        {
            fluid?.Dispose();
            particles?.Dispose();
            shapes?.Dispose();
            if (planetMesh != null) Destroy(planetMesh);
            if (planetMaterial != null) Destroy(planetMaterial);
        }

        void Load(Scenario value)
        {
            scenario = value;
            settings.RestDensity = Sph3DSettings.LatticeDensity(Spacing, settings.SmoothingRadius);
            var cpu = new Sph3DReference(settings, Capacity);
            float top = planet.Radius + planet.Amplitude;
            switch (value)
            {
                case Scenario.Ocean:
                    cpu.AddShell(top, top + 0.1f, Spacing);
                    break;
                case Scenario.DeepOcean:
                    cpu.AddShell(top, top + 0.25f, Spacing);
                    break;
                case Scenario.Comet:
                    cpu.AddShell(top, top + 0.08f, Spacing);
                    AddBall(cpu, new Vector3(4.2f, 1.6f, -0.5f), 0.9f, new Vector3(-7f, -1f, 2.5f));
                    break;
                default:
                    // A cloud far above the ground: it falls as rain and gathers in the basins
                    cpu.AddShell(4.2f, 4.45f, Spacing);
                    break;
            }
            var p = new Vector3[cpu.Count];
            var v = new Vector3[cpu.Count];
            for (int i = 0; i < cpu.Count; i++)
            {
                p[i] = new Vector3(cpu.Px[i], cpu.Py[i], cpu.Pz[i]);
                v[i] = new Vector3(cpu.Vx[i], cpu.Vy[i], cpu.Vz[i]);
            }
            fluid.Load(p, v, cpu.Count);
        }

        static void AddBall(Sph3DReference cpu, Vector3 centre, float radius, Vector3 velocity)
        {
            for (float z = -radius; z <= radius; z += Spacing)
            for (float y = -radius; y <= radius; y += Spacing)
            for (float x = -radius; x <= radius; x += Spacing)
                if (x * x + y * y + z * z <= radius * radius)
                    cpu.Add(centre.x + x, centre.y + y, centre.z + z, velocity.x, velocity.y, velocity.z);
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            frameMs = frameMs <= 0 ? Time.unscaledDeltaTime * 1000f : Mathf.Lerp(frameMs, Time.unscaledDeltaTime * 1000f, 0.05f);
            if (fluid == null) return;
            if (LabInput.KeyDown(Key.Space)) paused = !paused;
            if (LabInput.KeyDown(Key.R) && !LabInput.Shift) Load(scenario);

            fluid.InteractionStrength = 0f;
            if (cam != null && LabInput.LeftHeld && !LabInput.MouseOverPanel)
            {
                // Grab where the cursor's ray first touches a sphere just above the ground, else the plane through the centre
                var ray = cam.ScreenPointToRay(LabInput.MousePosition);
                float grabRadius = planet.Radius + 0.4f;
                Vector3 point;
                float b = Vector3.Dot(ray.origin, ray.direction), c = ray.origin.sqrMagnitude - grabRadius * grabRadius;
                float disc = b * b - c;
                if (disc >= 0f) point = ray.GetPoint(-b - Mathf.Sqrt(disc));
                else
                {
                    new Plane(-cam.transform.forward, Vector3.zero).Raycast(ray, out float distance);
                    point = ray.GetPoint(distance);
                }
                fluid.InteractionPoint = point;
                fluid.InteractionStrength = LabInput.Shift ? -interactionStrength : interactionStrength;
            }

            if (paused) return;
            fluid.Step(TimeStep);
            RequestStatistics();
        }

        void RequestStatistics()
        {
            if (readbackPending || Time.unscaledTime < nextReadback) return;
            nextReadback = Time.unscaledTime + 0.25f;
            readbackPending = true;
            float rest = settings.RestDensity;
            AsyncGPUReadback.Request(fluid.Densities, fluid.Count * 8, 0, request =>
            {
                readbackPending = false;
                if (request.hasError || this == null) return;
                var data = request.GetData<Vector2>();
                float sum = 0, max = 0;
                for (int i = 0; i < data.Length; i++)
                {
                    sum += data[i].x;
                    max = Mathf.Max(max, data[i].x);
                }
                meanDensity = data.Length > 0 ? sum / data.Length / rest : 0;
                maxDensity = max / rest;
            });
        }

        // ------------------------------------------------------------------ drawing

        void LateUpdate()
        {
            if (!Mathf.Approximately(meshAmplitude, planet.Amplitude))
            {
                if (planetMesh != null) Destroy(planetMesh);
                planetMesh = PlanetMesh.Build(planet, 96);
                meshAmplitude = planet.Amplitude;
            }
            if (planetMaterial != null)
            {
                var parameters = new RenderParams(planetMaterial) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                Graphics.RenderMesh(parameters, planetMesh, 0, Matrix4x4.identity);
            }

            shapes.Clear();
            if (fluid != null && fluid.InteractionStrength != 0)
            {
                var c = fluid.InteractionPoint;
                var color = fluid.InteractionStrength > 0 ? new Color(1f, 1f, 1f, 0.7f) : new Color(1f, 0.5f, 0.4f, 0.8f);
                float r = fluid.InteractionRadius;
                shapes.Line(c - Vector3.right * r, c + Vector3.right * r, color);
                shapes.Line(c - Vector3.up * r, c + Vector3.up * r, color);
                shapes.Line(c - Vector3.forward * r, c + Vector3.forward * r, color);
            }
            shapes.Render();

            particles?.Draw(fluid, new Bounds(Vector3.zero, Vector3.one * Space * 1.2f));
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Fluid Planet", "SPH with radial gravity over an SDF");
            if (error != null)
            {
                PanelGUI.Text(error);
                PanelGUI.End();
                return;
            }

            PanelGUI.Header("Scenario");
            var s = (Scenario)PanelGUI.Toolbar((int)scenario, new[] { "Ocean", "Deep", "Comet", "Rain" });
            if (s != scenario) Load(s);

            PanelGUI.Header("Planet");
            settings.Gravity = -PanelGUI.Slider("Surface gravity", -settings.Gravity, 0f, 25f, "0.0");
            float amplitude = PanelGUI.Slider("Terrain height", planet.Amplitude, 0f, 0.6f, "0.00");
            if (!Mathf.Approximately(amplitude, planet.Amplitude)) planet.Amplitude = amplitude;

            PanelGUI.Header("Fluid");
            settings.Stiffness = PanelGUI.LogSlider("Pressure stiffness", settings.Stiffness, 10f, 1000f, "0");
            settings.NearStiffness = PanelGUI.LogSlider("Near pressure stiffness", settings.NearStiffness, 0.5f, 50f, "0.0");
            settings.Viscosity = PanelGUI.LogSlider("Viscosity", settings.Viscosity, 0.001f, 0.5f, "0.000");
            settings.Substeps = PanelGUI.IntSlider("Substeps", settings.Substeps, 1, 8);

            PanelGUI.Header("Mouse (left pulls, Shift + left pushes)");
            interactionStrength = PanelGUI.Slider("Strength", interactionStrength, 5f, 100f, "0");

            PanelGUI.Header("View");
            particles.Mode = PanelGUI.Toolbar(particles.Mode, new[] { "Speed", "Density" });

            PanelGUI.Header("Statistics");
            PanelGUI.Value("Particles", fluid.Count.ToString("N0"));
            PanelGUI.Value("Grid", $"{fluid.CellCount:N0} cells");
            PanelGUI.Value("Density mean · max", $"{meanDensity:0.00}× · {maxDensity:0.00}×");
            PanelGUI.Value("Frame", $"{frameMs:0.0} ms");

            GUILayout.BeginHorizontal();
            if (PanelGUI.Button(paused ? "Play (Space)" : "Pause (Space)")) paused = !paused;
            if (PanelGUI.Button("Restart (R)")) Load(scenario);
            GUILayout.EndHorizontal();

            PanelGUI.End();
        }
    }
}
