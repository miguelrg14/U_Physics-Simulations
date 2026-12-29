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
                "A 2D rigid body solver written from scratch (collision detection, impulses, friction), side by side with Unity's own 2D physics.",
                "RB_Impulses",
                new[] { "Right panel: scenario, iterations, warm starting, impulse clamping and position correction",
                        "Left drag: pull a body (on either side)  ·  Right click: drop a box, circle or hexagon",
                        "Space: pause  ·  R: restart",
                        "Wheel: zoom  ·  Middle drag: pan  ·  Shift + R: reset the view" },
                "Left is this solver, right is Unity Physics 2D (Box2D) with the same bodies, masses and iteration count. " +
                "Turn off warm starting on the tower: without last step's impulses as a starting point, 10 iterations are " +
                "not enough and it sinks and sways. Turn off clamping of the accumulated impulse and stacks jitter. On the " +
                "ramp only the boxes whose friction is below tan 25° ≈ 0.47 slide; the balls bounce back to e² of their height.",
                "Erin Catto, \"Fast and Simple Physics using Sequential Impulses\" (GDC 2006) and Box2D Lite; " +
                "Sebastian Lague, \"Object Placement with Physics\""),

            new DemoInfo("04", "Cloth & Ropes", "Verlet · PBD · XPBD", Deformables,
                "The same cloth solved three ways, Verlet with relaxation, PBD and XPBD, with wind, a knife and tearing.",
                "CL_ClothRopes",
                new[] { "Right panel: scenario, iterations, substeps, PBD stiffness, XPBD compliance, wind and tearing",
                        "Left drag: pull the cloth or move the ball  ·  Right drag: cut",
                        "Every action happens in all three columns at once  ·  Space: pause  ·  R: restart",
                        "Wheel: zoom  ·  Middle drag: pan  ·  Shift + R: reset the view" },
                "Move the iteration slider: the PBD cloth sags more or less, because its k is the share of the error fixed " +
                "per iteration. The XPBD cloth keeps its stretch: its compliance is a material property, 1 / stiffness in " +
                "m/N. On the heavy rope, 10 iterations of one step stretch it far more than 10 substeps of one iteration " +
                "each, for the same cost.",
                "Jakobsen, \"Advanced Character Physics\" (2001); Müller et al., \"Position Based Dynamics\" (2007); " +
                "Macklin et al., \"XPBD\" (2016) and \"Small Steps in Physics Simulation\" (2019); Sebastian Lague, \"Cloth and IK Test\""),

            new DemoInfo("05", "Soft Bodies", "XPBD · Shape Matching", Deformables,
                "Jelly, balloons and blobs made of particle rings: shape matching, area and pressure, colliding with each other.",
                "SB_SoftBodies",
                new[] { "Right panel: scenario, substeps, friction, jelly stiffness, balloon pressure, blob softness",
                        "Left drag: pull a body by a particle  ·  Right click: drop a jelly, balloon or blob",
                        "Space: pause  ·  R: restart",
                        "Wheel: zoom  ·  Middle drag: pan  ·  Shift + R: reset the view" },
                "The faint outline on each jelly is the rest shape, rotated and moved to fit the particles best: shape " +
                "matching pulls every particle toward it. Balloons have no rest shape, only an area: raise the pressure " +
                "and they inflate and lift the blocks on top of them. Pull a body apart and let go: it jiggles back.",
                "Müller et al., \"Meshless Deformations Based on Shape Matching\" (2005); Macklin, Müller & Chentanez, " +
                "\"XPBD\" (2016); Macklin et al., \"Small Steps in Physics Simulation\" (2019)"),

            new DemoInfo("06", "Particle Fluid 2D", "SPH", Fluids,
                "Smoothed particle hydrodynamics in 2D on the CPU: a uniform grid for neighbours, double density relaxation and Burst jobs.",
                "FL_Fluid2D",
                new[] { "Right panel: scenario, stiffness, near stiffness, viscosity, gravity and substeps",
                        "V: show each step of the water",
                        "Left drag: pull the fluid  ·  Right drag: push it",
                        "Space: pause  ·  R: restart",
                        "Wheel: zoom  ·  Middle drag: pan  ·  Shift + R: reset the view" },
                "Each particle measures its density from its neighbours; above the rest density it pushes them away. " +
                "Lower the pressure stiffness and the water compresses (watch the density chart); lower the near " +
                "stiffness and particles clump into pairs. In the Particles view (V), switch the colours to density: the surface is dark because " +
                "half of its neighbourhood is empty. On a desktop, turn the jobs on all cores off to see what the cores buy.",
                "Müller, Charypar & Gross, \"Particle-Based Fluid Simulation for Interactive Applications\" (2003); " +
                "Clavet, Beaudoin & Poulin, \"Particle-based Viscoelastic Fluid Simulation\" (2005); " +
                "Sebastian Lague, \"Coding Adventure: Simulating Fluids\""),

            new DemoInfo("07", "Particle Fluid 3D", "SPH in 3D", Fluids,
                "The SPH model of demo 06 in 3D, in compute shaders: a counting sort by grid cell every substep, and the particles drawn as water in screen space. Without compute shaders, as on the web, Burst jobs run a smaller tank on the CPU.",
                "FL_Fluid3D",
                new[] { "Right panel: scenario, stiffness, viscosity, gravity and substeps",
                        "V: show each step of the water, from particles to the finished surface",
                        "Left drag: pull the fluid  ·  Shift + left drag: push it",
                        "Right drag: orbit  ·  Middle drag: pan  ·  Wheel: zoom",
                        "Space: pause  ·  R: restart" },
                "With compute shaders, tens of thousands of particles that the CPU never touches after the first upload: the sort, the " +
                "density, the forces and the drawing all read the same GPU buffers. On the web, several thousand on one thread. Try the waves scenario, where the " +
                "walls move in and out, and in the Particles view colour by density to see where the fluid is compressed. The tests run the " +
                "same model in C# and check both engines against it.",
                "Müller, Charypar & Gross (2003); Clavet, Beaudoin & Poulin (2005); " +
                "Sebastian Lague, \"Coding Adventure: Simulating Fluids\" and \"Rendering Fluids\""),

            new DemoInfo("08", "Smoke · Grid Fluid", "Stable Fluids", Fluids,
                "An Eulerian fluid on a staggered grid: semi-Lagrangian advection, buoyancy, vorticity confinement and a pressure projection solved with Jacobi, Gauss-Seidel or SOR.",
                "SM_Smoke",
                new[] { "Right panel: scenario, pressure solver and iterations, forces and view",
                        "Left drag: stir and add smoke  ·  Right drag: move the obstacle (plume and wind tunnel)",
                        "Space: pause  ·  R: restart",
                        "Wheel: zoom  ·  Middle drag: pan  ·  Shift + R: reset the view" },
                "The projection is what makes it a fluid: it removes the divergence so nothing is created or lost. " +
                "Compare the solvers with the same iterations on the chart of divergence removed per step: Gauss-Seidel " +
                "beats Jacobi, and SOR only pays off with many iterations (try 150 or more); with few, its overshoot hurts. Turn vorticity confinement off and the curls fade into blur. " +
                "In the wind tunnel, the cylinder sheds alternating vortices behind it.",
                "Jos Stam, \"Stable Fluids\" (SIGGRAPH 1999); Fedkiw, Stam & Jensen, \"Visual Simulation of Smoke\" (2001); " +
                "Robert Bridson, \"Fluid Simulation for Computer Graphics\"; Sebastian Lague, \"Smoke Simulation\""),

            new DemoInfo("09", "Fluid Planet", "SPH · SDF", Fluids,
                "The fluid of demo 07 around a planet: gravity toward the centre with the inverse square law, and terrain given by a signed distance function that the particles collide with.",
                "FL_FluidPlanet",
                new[] { "Right panel: scenario, surface gravity, terrain height and the fluid settings",
                        "V: show each step of the water",
                        "Left drag: pull the water  ·  Shift + left drag: push it",
                        "Right drag: orbit  ·  Middle drag: pan  ·  Wheel: zoom",
                        "Space: pause  ·  R: restart" },
                "The water has no notion of up: every particle is pulled toward the centre, so it falls into the basins " +
                "and leaves the mountains dry. Raise the terrain and new islands appear; fire the comet and watch the " +
                "splash wrap around the planet. The ground is one formula (an SDF), so colliding is a sign check and a " +
                "gradient, the same on both engines.",
                "Inigo Quilez, \"Distance functions\"; Sebastian Lague, \"Coding Adventure: Simulating Fluids\" (fluid planet)"),

            new DemoInfo("10", "Sticky Membrane", "XPBD · Adhesion · Peeling", Deformables,
                "A ball pressed into a stretchy sheet that sticks to it. Every glue bond is an XPBD constraint, so it carries a force in newtons, and it lets go when that force passes what the glue has cured to. The sheet peels from the rim inwards, and the force on the ball is drawn as it is pulled away.",
                "SM_StickyMembrane",
                new[] { "Right panel: what the ball does, the glue, the sheet and the measured force",
                        "1, 2, 3: peel test, smear, free  ·  Free: left drag moves the ball, Q and E in and out, X lets go",
                        "Right drag: orbit  ·  Middle drag: pan  ·  Wheel: zoom",
                        "Space: pause  ·  R: restart" },
                "Watch the colour of the bonds as the ball comes back: the red ones are at the rim, where the sheet bends away, and they go " +
                "first; then the rest follow in a rush. Shorten the hold and the peak force drops, because the glue has had less time to " +
                "cure. Switch to breaking by stretch and the middle lets go first instead.",
                "My bachelor's thesis, \"Sticky Fabric\" (UDIT, 2025); Macklin, Müller & Chentanez, \"XPBD\" (2016); Kendall, \"Thin-film peeling\" (1975)"),

            new DemoInfo("11", "Fracture", "Voronoi Grains · Crack Growth", Deformables,
                "A brittle solid made of Voronoi grains glued by elastic sides. Every side knows its stress; when it is more than the material stands it breaks, its load goes to its neighbours, and the crack runs on its own.",
                "FR_Fracture",
                new[] { "Left click: throw a steel ball at that point",
                        "1-4: slab, beam, plate, bridge  ·  R: start again with other grains",
                        "Right panel: strength, grains, how uneven the glue is, what the colours show",
                        "Space: pause  ·  Wheel: zoom  ·  Middle drag: pan" },
                "Turn on slow motion in the panel to see a crack running: it crosses the slab in a few milliseconds. The colours are the ones a transparent model " +
                "shows between polarised filters: close bands mean stress changing quickly, and they gather at the tip of a cut. In Beam, compare the " +
                "tension at the root with the one beam theory gives, and make it longer until it falls under its own weight.",
                "Tadahiko Kawai, \"New discrete models\" (1978); Bolander & Saito, \"Fracture analyses using spring networks\" (1998)"),

            new DemoInfo("12", "Collision 3D", "GJK · EPA · Contact Manifolds · Soft Substeps", Foundations,
                "Convex solids in 3D from the hull up: GJK and EPA find where they touch, faces are clipped into up to four contact points, and a solver in short soft substeps makes them stand, slide and roll. A second view shows GJK at work, step by step.",
                "CO_Collision3D",
                new[] { "Left click: throw a steel ball  ·  In Inside GJK: drag the yellow solid",
                        "1-6: pile, wall, dominoes, arch, spin, inside GJK  ·  R: restart",
                        "C: contacts  ·  T: tree of boxes  ·  Space: pause",
                        "Right drag: orbit  ·  Wheel: zoom" },
                "The arch stands with nothing between its stones; lower the friction and find where it stops. In Spin, three equal books turn about their three axes, " +
                "and only the one about the middle axis keeps turning over. In Inside GJK, the two solids overlap when the origin gets inside their difference.",
                "Gilbert, Johnson & Keerthi (1988); van den Bergen, \"Proximity Queries and Penetration Depth Computation\" (2001); Catto, \"Solver2D\" (2024)"),

            new DemoInfo("13", "Vehicle", "Pacejka Tyres · Suspension · Racing Line", Foundations,
                "A car on four springs whose tyres always slip a little to push. Diving, understeer, spins and the point of ABS all come out of the forces at four contacts. An autopilot finds the line of least bend around a circuit and drives it.",
                "VE_Vehicle",
                new[] { "WASD or arrows: drive  ·  Space: handbrake  ·  P: autopilot",
                        "1-4: circuit, circle, brakes, bumps  ·  R: restart",
                        "C: camera  ·  F: forces on each tyre",
                        "Right drag: orbit  ·  Wheel: zoom" },
                "The grey rival has the same car and the same driver, but keeps to the middle of the road. In Circle, three cars with the wheels at the same angle go faster and faster: " +
                "where they carry the weight decides whether they run wide or spin. Show the forces and see the front tyres load up under braking.",
                "Pacejka, \"Tyre and Vehicle Dynamics\" (2012); Bernard & Clover, \"Tire Modeling for Low-Speed and High-Speed Calculations\" (1995)"),
            new DemoInfo("14", "Ragdoll", "Joints · Balance · Falling", Foundations,
                "Thirteen pieces and twelve joints that stay up with nothing but their own torque. The doll looks at the point where it would come to rest: it moves the pressure under its feet, takes a step when that is not enough, and covers itself when it falls.",
                "RD_Ragdoll",
                new[] { "1-5: pushes, walk, train, falls, stairs  ·  R: restart",
                        "Left drag: pull the doll  ·  Click: throw a ball",
                        "WASD or arrows: lead it  ·  L: go limp",
                        "B: what it thinks  ·  M: effort of each joint" },
                "The red cross is where it would stop, the green ring where it presses and the yellow one where the foot will go. Forbid it to take steps and see how little it takes to knock it over. " +
                "In Train, two dolls ride the same wagon: one steps and the other keeps its feet planted.",
                "Pratt et al., \"Capture Point\" (2006); Yin, Loken & van de Panne, \"SIMBICON\" (2007); Coros et al., \"Generalized Biped Walking Control\" (2010)"),
            new DemoInfo("15", "Afloat", "Buoyancy · Stability · Sailing · Flooding", Fluids,
                "Boats on a sea of trochoidal waves. Each hull is a closed mesh: the waves cut it and the pressure is added up over what is wet, so floating, trim, righting, rolling and sinking all come out of the shape.",
                "AF_Afloat",
                new[] { "1-5: harbour, stability, load, flood, storm  ·  R: restart",
                        "WASD: drive  ·  Tab: take the dinghy  ·  P: pilot",
                        "Stability: A D heel, Enter let go  ·  Load: click or Enter",
                        "Flood: Z X C V holes, B bulkheads, K cut open",
                        "F: forces  ·  Right drag: orbit  ·  Wheel: zoom" },
                "Show the forces and watch the arrows follow the waves. Heel a boat and see the centre of buoyancy run to the low side; stack crates on the barge until nothing brings it back. " +
                "Open two holes with and without bulkheads. The dinghy cannot point where the wind comes from, so it gets there in zigzags.",
                "Gerstner (1802); ITTC-1957 friction line; Kerner, \"Water interaction model for boats in video games\" (2015); Bouguer's metacentre (1746)"),
            new DemoInfo("16", "Sand, Snow and Jelly", "Material Point Method · MLS-MPM · APIC", Deformables,
                "Thousands of particles that carry their own deformation, and one grid that solves the forces between them. Jelly, snow, sand, water and clay share it, and only the law of each material differs.",
                "MP_Matter",
                new[] { "1-5: hourglass, snow, jelly, beach, sandbox  ·  R: restart",
                        "Left drag: use the tool  ·  Right: its opposite  ·  Wheel: size",
                        "T: ball, shovel, pull, paint, dig, wall  ·  Q: material",
                        "V: view  ·  F: turn the hourglass  ·  Enter: snowball  ·  Space: pause" },
                "Snow keeps every dent, jelly takes the blow and comes back, sand settles at its own slope: raise the friction angle and pour again. " +
                "In Sandbox, paint any material, build walls and dig. The Stress view shows the load running through the grains.",
                "Stomakhin et al., \"A material point method for snow simulation\" (2013); Klar et al. (2016); Jiang et al., \"APIC\" (2015); Hu et al., \"MLS-MPM\" (2018)"),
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
