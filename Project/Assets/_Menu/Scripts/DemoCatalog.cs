// Miguel Rodríguez Gallego
using UnityEngine;

namespace PhysicsSim.Menu
{
    /// <summary>
    ///     Single place to register the demos. Scene names must match the scenes in the build profile
    ///     (menu <c>Lab/Rebuild scenes and build settings</c> adds them).
    /// </summary>
    public static class DemoCatalog
    {
        public const string MenuScene = "MainMenu";
        public const string AppTitle = "Physics Simulations";
        public const string AppSubtitle = "Interactive physics simulations built from scratch in Unity";
        public const string Author = "Miguel Rodríguez Gallego";

        public const string Foundations = "Foundations";
        public const string Deformables = "Deformables";
        public const string Fluids = "Fluids";

        /// <summary> Groups shown in the menu, in order </summary>
        public static readonly string[] Categories = { Foundations, Deformables, Fluids };

        /// <summary> One line under each group name in the menu </summary>
        public static string CategoryBlurb(string category) => category switch
        {
            Foundations => "How a simulation moves forward in time, and why the method matters",
            Deformables => "Things that bend, stretch and tear",
            _ => "Liquids and gases, from particles and from grids",
        };

        public static Color CategoryColor(string category) => category switch
        {
            Foundations => new Color32(96, 190, 235, 255),
            Deformables => new Color32(240, 186, 90, 255),
            _ => new Color32(110, 205, 165, 255),
        };

        public static readonly DemoInfo[] Demos =
        {
            new DemoInfo("01", "Integrators · Euler to RK4", "Numerical Integration", Foundations,
                "The same spring, pendulum and orbit stepped by four integrators side by side, with the energy each one gains or loses.",
                "INT_Integrators",
                new[] { "Right panel: system, time step, speed and which integrators run",
                        "Space: pause  ·  Right arrow: one step  ·  R: restart",
                        "Wheel: zoom  ·  Middle drag: pan  ·  Shift + R: reset the view" },
                "Explicit Euler adds energy every step: the spring swings wider and the planet spirals out. Semi-implicit Euler " +
                "costs the same but its energy only wobbles around the true value, so it stays stable for ever. Velocity Verlet " +
                "is as cheap and more accurate; RK4 is the most accurate per step but slowly drifts. Raise the time step and " +
                "watch which one breaks first.",
                "Gaffer On Games, \"Integration Basics\"; Hairer, Lubich & Wanner, \"Geometric Numerical Integration\""),

            new DemoInfo("02", "N-Body Gravity · Orbits", "Gravitation", Foundations,
                "Planets, moons, a three-body choreography and a galaxy of thousands of stars pulling on each other.",
                "NB_Orbits",
                new[] { "Right panel: scenario, brute force or Barnes-Hut, θ, time step and orbit prediction",
                        "Left drag: slingshot a new body (pull back and release)",
                        "Right click a body: watch everything from it  ·  Space: pause  ·  R: restart",
                        "Wheel: zoom  ·  Middle drag: pan  ·  Shift + R: reset the view" },
                "Right click the third planet: its moon's path, a wiggle around the sun, becomes a closed loop. The faint lines " +
                "are the predicted orbits, computed by running a copy of the system ahead. In the galaxy, Barnes-Hut lets far " +
                "groups of stars pull as one mass: compare its interactions per step with what brute force would need, then " +
                "raise θ and watch the force error grow.",
                "Sebastian Lague, \"Solar System\"; Barnes & Hut, \"A hierarchical O(N log N) force-calculation algorithm\" (1986); " +
                "Chenciner & Montgomery (2000), the figure-eight orbit"),

            new DemoInfo("03", "Rigid Bodies · Impulses", "Rigid Body Dynamics", Foundations,
                "A 2D rigid body solver written from scratch (collision detection, impulses, friction), next to PhysX.",
                null, null, null, "Sebastian Lague, \"Object Placement with Physics\"; Erin Catto, Box2D talks"),

            new DemoInfo("04", "Cloth & Ropes", "Verlet · PBD · XPBD", Deformables,
                "Cloth and ropes built from particles and distance constraints, with wind and tearing.",
                null, null, null, "Sebastian Lague, \"Cloth and IK Test\"; Müller et al., \"Position Based Dynamics\""),

            new DemoInfo("05", "Soft Bodies", "XPBD · Shape Matching", Deformables,
                "Squishy bodies that keep their shape, with stiffness that does not depend on the time step.",
                null, null, null, "Macklin, Müller & Chentanez, \"XPBD\""),

            new DemoInfo("06", "Particle Fluid 2D", "SPH", Fluids,
                "Smoothed particle hydrodynamics in 2D, first on the CPU and then on the GPU, with a spatial hash.",
                null, null, null, "Sebastian Lague, \"Coding Adventure: Simulating Fluids\""),

            new DemoInfo("07", "Particle Fluid 3D", "SPH on the GPU", Fluids,
                "A 3D SPH fluid in compute shaders with GPU sorting, rendered as a surface.",
                null, null, null, "Sebastian Lague, \"Coding Adventure: Rendering Fluids\""),

            new DemoInfo("08", "Smoke · Grid Fluid", "Stable Fluids", Fluids,
                "An Eulerian fluid on a grid: advection, pressure projection and vorticity.",
                null, null, null, "Sebastian Lague, \"Smoke Simulation\"; Jos Stam, \"Stable Fluids\""),

            new DemoInfo("09", "Fluid Planet", "SPH · SDF", Fluids,
                "An ocean of particles held by the radial gravity of a planet with terrain.",
                null, null, null, "Sebastian Lague, \"Fluid Planet\""),
        };

        /// <summary> Demo registered for <paramref name="scene"/>, if any </summary>
        public static bool TryGet(string scene, out DemoInfo demo)
        {
            foreach (var d in Demos)
            {
                if (d.Playable && d.Scene == scene)
                {
                    demo = d;
                    return true;
                }
            }
            demo = default;
            return false;
        }
    }
}
