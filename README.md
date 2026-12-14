# Physics Simulations

[![CI](https://github.com/miguelrg14/U_Physics-Simulations/actions/workflows/ci.yml/badge.svg)](https://github.com/miguelrg14/U_Physics-Simulations/actions/workflows/ci.yml)
[![Unity 6000.7.0f1](https://img.shields.io/badge/Unity-6000.7.0f1-black?logo=unity)](https://unity.com/releases/editor/archive)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

Interactive physics simulations written from scratch in Unity (C#, URP): numerical integration, gravity, rigid bodies, cloth, soft bodies and fluids. They are all in one project and all start from one menu.

Every demo starts from an idea I studied elsewhere, often one of Sebastian Lague's Coding Adventures. I then write it again from zero with my own architecture, tests and measurements, and add something the original does not have.

![The main menu: demos grouped by category, with a preview of the one under the mouse](docs/media/menu.png)

## Demos

| # | Technique | Demo | Status |
|---|-----------|------|--------|
| 01 | Explicit Euler · Semi-implicit Euler · Velocity Verlet · RK4 | Integrators: spring, pendulum and orbit | ✅ |
| 02 | N-body gravity · Barnes-Hut | Orbits | Planned |
| 03 | Rigid body dynamics · impulses | 2D solver next to PhysX | Planned |
| 04 | Verlet · PBD · XPBD | Cloth and ropes | Planned |
| 05 | XPBD · shape matching | Soft bodies | Planned |
| 06 | SPH (CPU and GPU) | Particle fluid 2D | Planned |
| 07 | SPH in compute shaders | Particle fluid 3D | Planned |
| 08 | Stable fluids | Smoke on a grid | Planned |
| 09 | SPH · SDF | Fluid planet | Planned |

Every demo has a help panel (**H**), a settings panel on the right, and **Esc** to return to the menu.

| 01 · Integrators |
|---|
| ![Four springs stepped by four integrators; Explicit Euler has gained 135% energy while RK4 is still exact](docs/media/01_integrators.png) |

## Highlights

- **Integrators (01).** The same spring, pendulum and orbit run side by side under four integrators with the same time step, and the panel plots the energy each one gains or loses. Explicit Euler gains energy every step: on the spring each step multiplies the energy by exactly 1 + (ω·dt)². Semi-implicit Euler costs the same, but it is symplectic, so its energy only oscillates around the true value. Velocity Verlet keeps the cached acceleration and needs one force evaluation per step, like Euler, while being second order. RK4 is fourth order but slowly loses energy. An "equal cost" switch gives RK4 one step of 4·dt every four ticks, so all four methods do the same work. Tests measure the order of each method (halving dt divides the error by 2, 2, 4 and 16), check that the symplectic methods keep the energy bounded for a thousand periods, and check that Verlet keeps the orbit closed while Euler lets the planet escape.
- **Modular project.** Each demo is its own assembly (`.asmdef`) and namespace. Demos only depend on `PhysicsSim.Shared`, never on each other. The simulation core of each demo is plain C# with no Unity objects, so the EditMode tests run it directly.
- **Scenes built from code.** A demo is a MonoBehaviour marked `[DemoScene("Name")]`. **Lab → Rebuild scenes and build settings** creates its scene and adds it to the build profile, so no scene is edited by hand.
- **Tested and built automatically.** EditMode tests run on every push with GitHub Actions ([GameCI](https://game.ci)). Pushes to `main` build the WebGL player and publish it to GitHub Pages.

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
Documentacion/                  Study notes for each demo (Spanish)
docs/media/                     Screenshots for this README
```

## References

- Glenn Fiedler, [Integration Basics](https://gafferongames.com/post/integration_basics/) (Gaffer On Games): demo 01.
- Hairer, Lubich and Wanner, *Geometric Numerical Integration* (Springer, 2006): why symplectic methods keep the energy bounded, demo 01.
- Sebastian Lague, [Coding Adventures](https://www.youtube.com/@SebastianLague) and [his repositories](https://github.com/SebLague): the starting ideas of demos 02, 03, 04, 06, 07, 08 and 09. No code from them is used.

All code and assets: Miguel Rodríguez Gallego, [MIT License](LICENSE).
