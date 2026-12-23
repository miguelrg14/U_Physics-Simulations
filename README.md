# Physics Simulations

[![CI](https://github.com/miguelrg14/U_Physics-Simulations/actions/workflows/ci.yml/badge.svg)](https://github.com/miguelrg14/U_Physics-Simulations/actions/workflows/ci.yml)
[![Unity 6000.7.0f1](https://img.shields.io/badge/Unity-6000.7.0f1-black?logo=unity)](https://unity.com/releases/editor/archive)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

Interactive physics simulations written from scratch in Unity (C#, URP): numerical integration, gravity, rigid bodies, cloth, soft bodies and fluids. They are all in one project and all start from one menu.

Every demo starts from an idea I studied elsewhere, often one of Sebastian Lague's Coding Adventures. I then write it again from zero with my own architecture, tests and measurements, and add something the original does not have.

![The main menu: demos grouped by category, with a preview of the one under the mouse](docs/media/menu.png)

## Demos

| # | Technique | Demo |
|---|-----------|------|
| 01 | Explicit Euler · Semi-implicit Euler · Velocity Verlet · RK4 | Integrators: spring, pendulum and orbit |
| 02 | N-body gravity · Velocity Verlet · Barnes-Hut quadtree | Orbits: solar system, figure eight, binary star, galaxy |
| 03 | SAT · contact clipping · sequential impulses · warm starting | Rigid bodies: own 2D solver next to Unity Physics 2D |
| 04 | Verlet · PBD · XPBD · substeps | Cloth and ropes, three solvers side by side |
| 05 | Shape matching · XPBD area constraint · point-in-ring collisions | Soft bodies: jelly, balloons, blobs |
| 06 | SPH · double density relaxation · uniform grid · Parallel.For | Particle fluid 2D |
| 07 | SPH in compute shaders · GPU counting sort · sphere impostors | Particle fluid 3D |
| 08 | Stable Fluids · MAC grid · red-black Gauss-Seidel / SOR · vorticity confinement | Smoke on a grid |
| 09 | GPU SPH · radial gravity · SDF terrain | Fluid planet |
| 10 | XPBD sheet · adhesive bonds that fail by force · peeling | Sticky membrane |
| 11 | Voronoi grains · rigid-body-spring network · crack growth | Fracture |
| 12 | GJK · EPA · contact manifolds · soft substeps · sleeping islands | Collision 3D |
| 13 | Pacejka tyres · suspension · ABS · racing line and autopilot | Vehicle |
| 14 | Joints with limits and muscles · balance · walking · falling | Ragdoll |
| 15 | Buoyancy from the shape of the hull · stability · sailing · flooding | Afloat |

Every demo has a help panel (**H**), a settings panel on the right, and **Esc** to return to the menu.

| 01 · Integrators | 02 · N-Body |
|---|---|
| ![Four springs stepped by four integrators; Explicit Euler has gained 135% energy while RK4 is still exact](docs/media/01_integrators.png) | ![Planets with their predicted orbits; the moon of the third planet draws a wiggle around the sun](docs/media/02_nbody.png) |
| **03 · Rigid Bodies** | **04 · Cloth & Ropes** |
| ![The same pyramid of 78 boxes in this solver (left) and in Unity Physics 2D (right)](docs/media/03_rigidbodies.png) | ![The same cloth under Verlet, PBD and XPBD, coloured by stretch](docs/media/04_cloth.png) |
| **05 · Soft Bodies** | **06 · Particle Fluid 2D** |
| ![Jelly blocks, balloons and blobs resting in a box after sliding down two ramps](docs/media/05_softbodies.png) | ![A dam break of 2,484 SPH particles a few seconds in, coloured by speed](docs/media/06_fluid2d.png) |
| **07 · Particle Fluid 3D** | **08 · Smoke** |
| ![36,000 SPH particles on the GPU, one second into a dam break, the wave climbing the far wall](docs/media/07_fluid3d.png) | ![A hot smoke plume curling around a round obstacle on a 160 × 90 grid](docs/media/08_smoke.png) |
| **09 · Fluid Planet** | **10 · Sticky Membrane** |
| ![An ocean of 11,000 particles resting in the basins of a planet whose terrain is a signed distance function](docs/media/09_fluidplanet.png) | ![A ball pulled away from a stretchy sheet, which follows it as a cone until the glue lets go](docs/media/10_stickymembrane.png) |
| **11 · Fracture: bridge** | **11 · Fracture: notched plate** |
| ![A steel ball breaks an arch bridge into 20 pieces, coloured as between polarised filters](docs/media/11_fracture_bridge.png) | ![A notched plate pulled up and down: the crack has just crossed it and the tension it let go runs back through both halves](docs/media/11_fracture_plate.png) |
| **12 · Collision 3D: arch** | **12 · Collision 3D: inside GJK** |
| ![A stone arch that stands with nothing between its stones](docs/media/12_collision_arch.png) | ![Two solids on the left; on the right their difference, the origin and the simplex of GJK](docs/media/12_collision_gjk.png) |
| **12 · Collision 3D: pile** | **12 · Collision 3D: dominoes** |
| ![192 convex solids of nine kinds in a tray](docs/media/12_collision_pile.png) | ![A spiral of 150 dominoes falling from the middle outwards](docs/media/12_collision_dominoes.png) |
| **13 · Vehicle: on the limit** | **13 · Vehicle: the line of least bend** |
| ![A red car leaning into a bend of a circuit, with the force of each tyre and the circle it cannot leave](docs/media/13_vehicle.png) | ![The circuit from above with the best line, red where the car brakes and green where it speeds up](docs/media/13_vehicle_circuit.png) |
| **13 · Vehicle: brakes** | **13 · Vehicle: bumps** |
| ![Cars braking from 100 km/h on dry and wet tarmac, with ABS and with locked wheels, and their skid marks](docs/media/13_vehicle_brakes.png) | ![Three cars with little, enough and too much damping over a washboard and a crest](docs/media/13_vehicle_bumps.png) |
| **14 · Ragdoll: a step to stay up** | **14 · Ragdoll: walking** |
| ![A crash test dummy leaning on one leg after a ball hits it, with the point where it would stop and the place where its foot will go](docs/media/14_ragdoll.png) | ![The dummy walking around by itself, with the next foothold drawn on the floor](docs/media/14_ragdoll_walk.png) |
| **14 · Ragdoll: on a train** | **14 · Ragdoll: down the stairs** |
| ![Two dummies on an open wagon: one takes steps to stay up and a crane is picking up the other](docs/media/14_ragdoll_train.png) | ![A limp dummy and one that covers itself falling down a staircase](docs/media/14_ragdoll_stairs.png) |
| **15 · Afloat** | **15 · Afloat: how far it can lean** |
| ![A blue fishing boat with a red cabin sailing past an island with a lighthouse](docs/media/15_afloat.png) | ![The fishing boat held at 25 degrees, with its weight, the push of the water and the curve of its righting arm](docs/media/15_afloat_stability.png) |
| **15 · Afloat: a hole in the side** | **15 · Afloat: one crate too many** |
| ![A coaster cut open, with water in one of its four holds](docs/media/15_afloat_flood.png) | ![A barge floating upside down beside the crates it carried](docs/media/15_afloat_capsize.png) |

## Highlights

- **Integrators (01).** The same spring, pendulum and orbit run side by side under four integrators with the same time step, and the panel plots the energy each one gains or loses. Explicit Euler gains energy every step: on the spring each step multiplies the energy by exactly 1 + (ω·dt)². Semi-implicit Euler costs the same, but it is symplectic, so its energy only oscillates around the true value. Velocity Verlet keeps the cached acceleration and needs one force evaluation per step, like Euler, while being second order. RK4 is fourth order but slowly loses energy. An "equal cost" switch gives RK4 one step of 4·dt every four ticks, so all four methods do the same work. Tests measure the order of each method (halving dt divides the error by 2, 2, 4 and 16), check that the symplectic methods keep the energy bounded for a thousand periods, and check that Verlet keeps the orbit closed while Euler lets the planet escape.
- **N-Body (02).** Every body pulls on every other with softened Newtonian gravity, stepped with Velocity Verlet. Brute force visits each pair once and applies Newton's third law, so momentum is conserved to rounding error. Barnes-Hut builds a quadtree in flat, reused arrays and lets a far group of bodies pull as one mass at its centre of mass: with 4000 stars it computes a fraction of the 8 million pair interactions, and the panel shows the force error against the direct sum as the opening angle θ grows. Orbits are predicted by stepping a copy of the system ahead, and right clicking a body redraws everything relative to it, so a moon's wiggle around the sun becomes a closed loop around its planet. Left drag slings new bodies in. Tests check that a circular orbit stays circular for 100 periods, that the figure-eight choreography returns to its start after one period, that Barnes-Hut with θ = 0 equals the direct sum and its error shrinks with θ, and that the prediction matches what the simulation then does.
- **Rigid bodies (03).** A 2D rigid body solver written from scratch, running next to Unity Physics 2D (Box2D) with the same bodies, masses and iteration count. Sweep and prune on x finds candidate pairs; the separating axis test and edge clipping give up to two contact points with feature ids; sequential impulses solve them with Coulomb friction, restitution and Baumgarte position correction. Contact impulses carry over between steps (warm starting), matched by feature id and, when equal-width boxes make the id flicker between a clipped and an unclipped corner, by position. With warm starting a tower of 16 boxes stands with 10 iterations; without it the same tower sinks and falls. Tests check the contact geometry, momentum conservation, that the pyramid stands, that balls bounce back to e² of their drop, that only boxes with friction below tan 25° slide down the ramp, and that runs are deterministic.
- **Cloth and ropes (04).** The same cloth three times, solved on positions by Verlet with Jakobsen relaxation, PBD and XPBD, coloured by strain. PBD's stiffness k is the share of the error fixed per iteration, so the cloth gets stiffer with more iterations (5 iterations stretch it 13 %, 40 iterations 2.7 %). XPBD adds a Lagrange multiplier and a compliance α per link, so the stretch stays at 2.45 % whatever the iteration count: a link is a spring of stiffness 1/α. A heavy rope shows Macklin's small steps: 10 substeps of one iteration stretch it 10 times less than 10 iterations of one step, for the same cost. Wind, a knife (right drag) and tearing act on the three columns at once. Tests check the spring law Δ = m·g·α exactly, both iteration behaviours, that XPBD with α = 0 equals Verlet, substeps against iterations, tearing, the knife and the ball collision.
- **Soft bodies (05).** Bodies are closed rings of particles stepped with XPBD in 12 substeps of one iteration. Jelly uses shape matching (Müller 2005): the rotation that best fits the rest shape to the particles has a closed form in 2D, θ = atan2(Σ q × p, Σ q · p), and each particle is pulled toward its rotated rest position (drawn as a faint outline). Balloons keep an area instead, A = pressure · A₀, whose gradient pushes each particle along the perpendicular of the chord between its neighbours; an elastic skin lets them inflate. A particle that ends up inside another ring is pushed out through the nearest edge, and the edge's two particles move the other way, so momentum is conserved. Solving the ring always in the same order made a lone balloon roll away by itself; alternating the direction every substep fixed it (test). Tests also check the shoelace area, the recovered rotation, that full shape matching is rigid motion, momentum conservation, the pressure law, and that bodies barely overlap and come to rest in a pit of 18.
- **Particle fluid 2D (06).** Smoothed particle hydrodynamics on the CPU. A dense grid with cells of the smoothing radius is rebuilt every substep by counting sort, so each neighbour search reads 3 × 3 contiguous runs (a test checks it finds exactly the brute force neighbours). Pressure comes from two densities (Clavet 2005): the usual one, against a rest density measured from the starting lattice so the water starts in balance, and a sharper "near" density that keeps particles from pairing up. Forces use the symmetric form −Σ (Pᵢ/ρᵢ² + Pⱼ/ρⱼ²) ∇W, so momentum is conserved. Density and force passes run with Parallel.For, deterministic because each particle writes only its own entries. 2,500 particles take about 7 ms per frame in the Mono player. Tests check that every kernel integrates to 1, the kernel derivatives, the grid, the balanced lattice, momentum conservation, that a dam break settles within 5 % of rest density, and that parallel and serial runs match bit for bit.
- **Particle fluid 3D (07).** The model of demo 06 in 3D, in compute shaders. Every substep the particles are sorted by grid cell on the GPU: an atomic count per cell (whose return value is each particle's slot in its cell), a two-level Hillis-Steele scan in group shared memory, and a scatter that reorders positions and velocities, so a row of three neighbour cells is one contiguous run of memory. Then density, forces and integration, one thread per particle. Nothing comes back to the CPU except a few statistics through AsyncGPUReadback: the particles are drawn straight from the simulation buffers as camera-facing quads shaded as spheres, with depth corrected to the sphere surface. 36,000 particles run at about 4 ms per frame. The same model is written in plain C# (`Sph3DReference`), where it was tuned and where the tests run; with a graphics device, three more tests check the GPU against it: identical cell ranges, densities within 0.01 %, and the same centre of mass after half a second.
- **Fluid planet (09).** The GPU fluid of demo 07 wrapped around a planet. Gravity points to the centre and falls with the square of the distance; the ground is a signed distance function (a sphere whose radius changes with direction, from three products of sines), written once in C# and once in HLSL. Colliding is a sign check and a gradient by central differences: a particle below the surface is moved out along the normal and loses its inward speed. The planet mesh is a cube-sphere displaced by the same function and coloured by height. Scenarios: a shallow ocean that leaves the continents dry, a deep one, a comet that splashes around the planet, and rain from a high cloud. Tests check the SDF, the inverse square law, that an ocean falls, settles and never enters the ground on the CPU, and that GPU and CPU agree.
- **Smoke (08).** An Eulerian fluid after Stam's Stable Fluids on a staggered (MAC) grid: u on vertical faces, v on horizontal faces, smoke and heat at cell centres. Each step adds buoyancy and vorticity confinement, projects, then advects everything semi-Lagrangian with a second-order backtrace, which stays stable at any time step (a test runs 60 cells per step). The projection solves the pressure Poisson equation with Jacobi, Gauss-Seidel or SOR, warm-started from the last frame. Gauss-Seidel and SOR sweep in red-black order, so each half sweep runs in parallel with no races. Measured on the same field: with 200 iterations SOR removes about 7× more divergence than Gauss-Seidel, but with few iterations its overshoot makes things worse, so Gauss-Seidel is the default. The panel shows divergence before and after, and the projection time.
- **Sticky membrane (10).** The idea of my bachelor's thesis, [Sticky Fabric](https://github.com/miguelrg14/U_TFG_Sticky-Fabric), done again as a physics simulation. A 41 × 41 sheet in a frame is solved with XPBD in 16 substeps, with its stiffness in N/m. Where it touches the ball, a point is bound to the spot it touched by a zero-length XPBD constraint, so each bond carries a force in newtons. The glue cures from 15 % to full strength while it touches, and only tension, the part of the force that lifts the sheet off the ball, can break it; pulled along the ball, a bond creeps instead. A peel test presses, holds and pulls back while it plots force against distance: the sheet pushes, then holds, then lets go in a rush. Tests show it peels from the rim inwards (the first fifth of breaks 0.22 m from the axis, the last 0.07 m), while the thesis rule, a fixed stretch, lets go from the middle; that a slow glue held for 2 s holds 58 N against 42 N for a tap; and that the peak force converges with substeps (99, 81 and 75 N for 8, 16 and 32).
- **Fracture (11).** A brittle solid cut into Voronoi grains (built from scratch; mirroring the seeds in the border makes the cells end exactly on it, arch included). The grains are rigid and the sides they share are elastic, so each side carries a force and a moment and has a stress that can be compared with what the material stands. When it is more, the side breaks, its load passes to its neighbours, and the crack runs on without anyone drawing its path. The elastic part is checked against beam theory: a cantilever under its own weight sags within 5 % of the prediction, and the tension at its root averages within 15 % of 3ρgL²/h, so it is known in advance what length falls. A plate that stands 0.62 MPa whole breaks at 0.40 with a 20 cm cut and at 0.24 with 80 cm, far less than the width lost explains. Stress is drawn as photoelastic fringes, the colours of a transparent model between polarised filters, and time slows to a fiftieth while something is breaking. Its limits: the material is about 400 times softer than concrete to allow steps of 0.1–0.2 ms, grains do not break inside, and cracks can only follow their sides.
- **Collision 3D (12).** A 3D rigid body engine from the hull up. Any set of points becomes a convex hull with its real faces, volume and inertia. GJK finds the distance between two of them and EPA the depth, asking each only for its farthest point in a direction; the faces are then clipped into at most four contact points. Checking against brute force (every face and every pair of edges) found two bugs that no scene showed: slivers that broke the EPA polytope, and distances that near contact were all rounding. Now the normal and the distance agree in all 400,000 random pairs tried. Contacts are solved in four short substeps as soft springs, then once more without them, so pushing bodies apart adds no speed. Groups at rest go to sleep. An arch of 15 loose stones stands with a friction of 0.4 and falls with 0.3. What free bodies keep is their angular momentum and not their spin, so a book thrown about its middle axis keeps turning over, with less than 1 % of energy lost or gained in a minute.
- **Vehicle (13).** A body on four springs, four wheels that spin on their own, an engine with gears and a differential, at 960 steps per second. Tyres follow Pacejka's magic formula with a relaxation length, so force builds up with the distance rolled and the car also stands still on a slope. Nothing says that it dives, understeers or spins: with 60 % of the weight in front the circle opens, with 40 % the car goes round. The ABS stops from 100 km/h in 36 m where locked wheels need 45. The racing line is the one of least bending inside the road; the speed along it comes from the grip left by each bend, and an autopilot drives it with front, rear or four-wheel drive, dry or wet, six seconds a lap faster than the same car down the middle.
- **Ragdoll (14).** Thirteen bodies on the solver of demo 12, tied by ball joints with exact limits on the rotation vector and muscles worked out implicitly, so they never blow up however stiff. Nothing holds the doll from outside: it computes the point where its weight would come to rest, moves the pressure under its feet to send it back, and when that is not enough puts a foot where the point will be on landing. The same rule walks: asked for 0.4 m/s it goes at 0.40, and asked for 0.8 at 0.78. It takes shoves of 80 kg·m/s from behind, but only 40 or 50 from the side. On a wagon that speeds up and brakes at 1.2 m/s² it falls 2 times a minute, against 10 with its feet planted. When it does fall it puts its arms out and tucks its chin in: backwards, its head hits at 2.7 m/s instead of 5.7. To get up it needs a crane, the only force from outside.
- **Afloat (15).** Each hull is a closed mesh. The waves cut it at every step and the pressure is added up exactly over what is wet, so floating, trim, rolling, capsizing and sinking come out of the shape and nothing is told to float. It agrees with the books: a box leans back with the arm that cutting it by hand gives, within a millimetre, and a square log lies flat, on a corner or at 19.5 degrees depending on how heavy its wood is. A dinghy sails with a sail and a keel that work as wings, and as it cannot point into the wind, its pilot gets there in zigzags. A coaster with a hole takes 31 tonnes of water and floats if its holds are apart; as one hold it takes 142 and goes down.
- **Modular project.** Each demo is its own assembly (`.asmdef`) and namespace. Demos depend on `PhysicsSim.Shared` and not on each other, with one deliberate exception: the fluid planet (09) is built on the GPU fluid of demo 07. The simulation core of each demo is plain C# with no Unity objects, so the EditMode tests run it directly.
- **Scenes built from code.** A demo is a MonoBehaviour marked `[DemoScene("Name")]`. **Lab → Rebuild scenes and build settings** creates its scene and adds it to the build profile, so no scene is edited by hand.
- **Tested and built automatically.** EditMode tests run on every push with GitHub Actions ([GameCI](https://game.ci)). Pushes to `main` build the WebGL player and publish it to GitHub Pages. WebGL has no compute shaders, so there demos 07 and 09 only show a notice; the GPU tests are skipped when there is no graphics device, as in CI.

## How to run

1. Open the `Project/` folder with Unity Hub (Unity 6000.7.0f1).
2. Open `Assets/_Menu/Scenes/MainMenu.unity` and press Play.

A Windows build for local checks: `Unity -batchmode -quit -projectPath Project -executeMethod PhysicsSim.Editor.ProjectSetup.BuildWindows` (output in `Project/Builds/Windows`). The player accepts `-captureScene <scene> -captureOut <file.png>` to save a screenshot and quit.

> The GPU demos (06–09) use compute shaders, which WebGL does not support. They will need Unity's WebGPU backend (Chrome and Edge) or run only in the desktop build.

## Tests

Window → General → Test Runner → EditMode → Run All.

| Assembly | Covers |
|----------|--------|
| `PhysicsSim.Shared.Tests` | Chart series keep the whole run within their capacity and skip invalid values; the shape shader loads from Resources; shape batches render; overlay font sizes |
| `PhysicsSim.Integrators.Tests` | Every method follows the exact spring with a small step; the order of convergence of each method; Explicit Euler gains energy every step; semi-implicit Euler and Verlet keep it bounded for 1000 periods; RK4 loses it slowly; Verlet keeps the orbit between periapsis and apoapsis while Euler lets it escape; the wide pendulum swing keeps its energy; force evaluations per step; determinism |
| `PhysicsSim.NBody.Tests` | A circular orbit stays circular for 100 periods; brute force conserves momentum to rounding error; the solar system keeps its energy; the figure eight returns to its start after one period; Barnes-Hut with θ = 0 is the direct sum, its error shrinks with θ, and it needs far fewer interactions; the tree root holds the total mass at the centre of mass; overlapping bodies do not break the tree; the prediction matches the simulation; the moon stays with its planet |
| `PhysicsSim.RigidBodies.Tests` | Polygon inertia matches the box formula; box-on-box gives two contact points with the right normal and depth; separated shapes do not collide; a circle on a corner is pushed away from the corner; the normal always points from A to B; a free collision conserves momentum; a box comes to rest flat; the pyramid stands; without warm starting the tower falls; balls bounce back to e² of their height; only boxes with μ < tan θ slide; a random pile settles; determinism; the grab spring |
| `PhysicsSim.Cloth.Tests` | An XPBD link is a spring of stiffness 1/α (Δ = m·g·α); PBD gets stiffer with more iterations; XPBD stretch does not depend on them; XPBD with α = 0 equals Verlet with relaxation; substeps beat iterations on a heavy rope; pinned particles never move; pulling too far tears; the knife cuts exactly the links it crosses; the cloth never enters the ball; a big time step does not explode |
| `PhysicsSim.SoftBodies.Tests` | Shoelace area; shape matching recovers a rigid rotation exactly; full shape matching is rigid motion; shape matching conserves momentum; balloons keep their area under load; pressure inflates and deflates; a lone balloon does not roll away; nothing falls through the ground or leaves the box; bodies barely overlap and the pit comes to rest |
| `PhysicsSim.Fluid2D.Tests` | Every kernel integrates to 1; kernel derivatives match finite differences; the grid finds exactly the brute force neighbours; a resting lattice is in balance; pair forces conserve momentum; a dam break settles within 5 % of rest density; no particle leaves the box or enters the obstacle; parallel and serial runs are identical |
| `PhysicsSim.Fluid3D.Tests` | Every 3D kernel integrates to 1; kernel derivatives; the counting sort groups particles by cell; grid densities match brute force; a resting lattice measures the rest density; momentum is conserved; a dam break settles below 1.15× rest density; two particles on the same spot separate. With a GPU: the GPU sort builds the same cell ranges, GPU densities match the CPU, and both runs agree after half a second |
| `PhysicsSim.FluidPlanet.Tests` | Without terrain the SDF is the sphere distance, with its normal; the SDF is zero on the terrain and signed around it; gravity points to the centre with the inverse square law; the starting shell is above the ground; an ocean falls, settles and never enters the ground; with a GPU, GPU and CPU oceans agree |
| `PhysicsSim.StickyMembrane.Tests` | The sheet settles under its weight; it sticks and lets go; it peels from the rim inwards, and from the middle under the stretch rule; a longer press holds more; the peak converges with substeps; a let-go point does not stick again in the same touch; runs are repeatable |
| `PhysicsSim.Fracture.Tests` | The grains fill the shape exactly and neighbours agree on the side they share; a cantilever bends as beam theory predicts and has the tension it predicts at its root; a short one holds and a long one breaks, first at the top by the wall; a blow travels at √(E/ρ); a free piece that breaks up keeps its momentum to rounding error and gains no energy; the stress in a pulled plate is the pull over its width; a cut weakens it far more than the width it takes; a hit slab breaks into pieces that stay on the ground |
| `PhysicsSim.Collision3D.Tests` | Regular solids have their faces, volume and inertia, and every hull is closed (Euler); overlap and depth are those of brute force; normal and distance agree in 20,000 random pairs; last step's normal makes GJK shorter; a box rests on four points and a capsule on two; a wall stands and falls asleep; an arch stands with friction and not without; all the dominoes fall; nothing goes through the tray; only the middle axis turns over; a ball bounces to e² of its height; a collision keeps both momenta; the tree finds the same pairs as asking everybody; same scene, same result |
| `PhysicsSim.Vehicle.Tests` | A tyre gives the most at some 13 % of slip and shares its grip between along and across; at rest the wheels carry the weight, and the brakes hold it on a 20 % slope; it bounces at the frequency asked for; braking moves the weight that statics say; the ABS stops within 10 % of v²/2µg and still steers; a heavy nose runs wide and a heavy tail spins; the best line stays on the road; the autopilot laps without leaving it with every drive, dry and wet; the same lap is the same |
| `PhysicsSim.Ragdoll.Tests` | It stands still and the floor carries its weight; small pushes take no steps, and bigger ones from eight sides do; a shove it survives by stepping knocks it over with its feet planted; it walks within 5 % of the pace asked for, turns and stops; on a train, too; the crane sets it up again; covering itself spares the head; down the stairs no joint opens 5 cm nor goes far past its end; in the air its muscles cannot move its centre of mass; the same fall is the same |
| `PhysicsSim.Afloat.Tests` | A box, a ball and a turned box are pushed up by the weight of the water they move; draught, metacentric height, righting arm from 5 to 85 degrees and roll period match theory; a square log floats at the angle its density asks for; the height of a wave is found within 0.02 mm; energy never rises by itself; a tank fills in the time the orifice law gives; bulkheads save a holed ship; the dinghy goes backwards straight upwind and gets there by tacking; top speed is where thrust meets drag; the storm pilot keeps her head to the sea |
| `PhysicsSim.Smoke.Tests` | Enough SOR iterations remove the divergence; on smooth fields SOR beats Gauss-Seidel, which beats Jacobi; on noise with few iterations overrelaxation hurts; advection creates no new extremes even with huge steps; with no velocity advection changes nothing; hot smoke rises; nothing flows through a solid; bilinear sampling hits stored values |

## Project structure

```
Project/                        Unity project
  Assets/
    _Menu/                      Main menu, demo catalog, help panel, navigation and editor setup
    _Shared/                    Code reused by every demo
      Scripts/UI/               Skin, settings panel helpers, line chart, resolution-independent scale
      Scripts/Rendering/        ShapeBatch: lines, circles and discs drawn as one mesh per frame
      Scripts/Camera/           2D camera that frames the scene beside the panels, 3D orbit camera
      Scripts/Input/            Input System wrapper
    01_Integrators/             One folder per demo: Scripts/Core (plain C#), Scripts, Scenes, Tests
    02_NBody/
    03_RigidBodies/
    04_Cloth/
    05_SoftBodies/
    06_Fluid2D/
    07_Fluid3D/
    08_Smoke/
    09_FluidPlanet/
    10_StickyMembrane/
    11_Fracture/
    12_Collision3D/
    13_Vehicle/
    14_Ragdoll/
    15_Afloat/
Documentacion/                  Study notes for each demo (Spanish)
docs/media/                     Screenshots for this README
```

## References

- Glenn Fiedler, [Integration Basics](https://gafferongames.com/post/integration_basics/) (Gaffer On Games): demo 01.
- Hairer, Lubich and Wanner, *Geometric Numerical Integration* (Springer, 2006): why symplectic methods keep the energy bounded, demo 01.
- Thomas Jakobsen, "Advanced Character Physics" (GDC 2001); Müller et al., "Position Based Dynamics" (2007); Macklin, Müller and Chentanez, "XPBD" (2016); Macklin et al., "Small Steps in Physics Simulation" (2019): demo 04.
- Müller, Heidelberger, Teschner and Gross, "Meshless Deformations Based on Shape Matching" (SIGGRAPH 2005): demo 05.
- Müller, Charypar and Gross, "Particle-Based Fluid Simulation for Interactive Applications" (SCA 2003); Clavet, Beaudoin and Poulin, "Particle-based Viscoelastic Fluid Simulation" (SCA 2005): demo 06.
- Jos Stam, "Stable Fluids" (SIGGRAPH 1999); Fedkiw, Stam and Jensen, "Visual Simulation of Smoke" (SIGGRAPH 2001); Robert Bridson, *Fluid Simulation for Computer Graphics*: demo 08.
- Erin Catto, "Fast and Simple Physics using Sequential Impulses" (GDC 2006) and Box2D Lite: demo 03.
- Kendall, "Thin-film peeling: the elastic term", *J. Phys. D* 8 (1975): why peeling runs in from the rim, demo 10.
- Kawai, "New discrete models and their application to seismic response analysis of structures" (1978), and Bolander & Saito, "Fracture analyses using spring networks with random geometry" (1998): demo 11.
- Gilbert, Johnson and Keerthi, "A fast procedure for computing the distance between complex objects in three-dimensional space" (1988); Gino van den Bergen, "Proximity Queries and Penetration Depth Computation on 3D Game Objects" (GDC 2001); Erin Catto, "Solver2D" (2024): demo 12.
- Hans Pacejka, *Tyre and Vehicle Dynamics* (2012); Bernard and Clover, "Tire Modeling for Low-Speed and High-Speed Calculations" (SAE, 1995): demo 13.
- Jerry Pratt et al., "Capture Point: A Step toward Humanoid Push Recovery" (2006); KangKang Yin, Kevin Loken and Michiel van de Panne, "SIMBICON" (SIGGRAPH, 2007); Stelian Coros, Philippe Beaudoin and Michiel van de Panne, "Generalized Biped Walking Control" (SIGGRAPH, 2010): demo 14.
- Pierre Bouguer, *Traité du navire* (1746), for the metacentre; Franz Josef von Gerstner (1802), for the waves; the ITTC-1957 friction line; Jacques Kerner, "Water interaction model for boats in video games" (2015): demo 15.
- Barnes and Hut, "A hierarchical O(N log N) force-calculation algorithm", *Nature* 324 (1986): demo 02.
- Chenciner and Montgomery, "A remarkable periodic solution of the three-body problem in the case of equal masses", *Annals of Mathematics* 152 (2000): the figure-eight orbit of demo 02.
- Sebastian Lague, [Coding Adventures](https://www.youtube.com/@SebastianLague) and [his repositories](https://github.com/SebLague): the starting ideas of demos 02, 03, 04, 06, 07, 08 and 09. No code from them is used.

All code and assets: Miguel Rodríguez Gallego, [MIT License](LICENSE).
