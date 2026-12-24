# Documentación · Physics Simulations

Apuntes de estudio de cada demo: qué técnica es, de dónde sale, qué he hecho distinto y qué queda por hacer.

## Método de trabajo

1. Ver el vídeo o leer el artículo de referencia.
2. Leer el código original **solo como referencia** (los repos de Sebastian Lague están en
   <https://github.com/SebLague>).
3. Cerrar el original y escribir la demo desde cero en este repo:
   - el núcleo de la simulación en C# puro (`Scripts/Core`), sin objetos de Unity, para poder testearlo;
   - un MonoBehaviour con `[DemoScene("Nombre")]` que lo dibuja y monta el panel;
   - tests EditMode que **midan** algo (orden de convergencia, conservación, coste…), no solo que "no pete".
4. Añadir algo que el original no tenga y contarlo en el README.
5. Registrar la demo en `_Menu/Scripts/DemoCatalog.cs` y ejecutar **Lab → Rebuild scenes and build settings**.
6. Captura para el README: en el editor, F12 dentro de la demo guarda la miniatura del menú.

## Hoja de ruta

| # | Demo | Referencia | Qué aporto yo |
|---|------|------------|---------------|
| 01 | Integradores | Gaffer On Games; Hairer et al. | 4 métodos en paralelo, energía, orden medido en tests, modo "mismo coste" |
| 02 | N-Body | Lague, *Solar System* (`R36`); Barnes & Hut | Predicción de órbitas, marco de referencia, Barnes-Hut contra O(n²), figura en ocho |
| 03 | Cuerpos rígidos | Catto (Box2D Lite, GDC 2006); Lague, *Object Placement with Physics* (`R25`) | Solver 2D propio de impulsos, lado a lado con Unity Physics 2D |
| 04 | Tela y cuerdas | Jakobsen; Müller (PBD); Macklin (XPBD, small steps); Lague, *Cloth and IK Test* (`R05`) | Los tres solvers lado a lado, rigidez medida en tests, substeps vs iteraciones, cuchillo y desgarro |
| 05 | Cuerpos blandos | Müller (shape matching); Macklin (XPBD) | Gelatina, globos con presión y blobs; colisión entre anillos |
| 06 | Fluido SPH 2D | Müller 2003; Clavet 2005; Lague, *Fluid-Sim* (`R16`) | CPU con rejilla densa por counting sort, Parallel.For, tests de kernels y densidad |
| 07 | Fluido SPH 3D | Lague, *Fluid-Sim* 3D (`R16`) | Compute shaders, counting sort en GPU, impostores de esfera, tests GPU contra CPU |
| 08 | Humo en rejilla | Stam 1999; Fedkiw 2001; Lague, *Smoke-Simulation* (`R35`) | Rejilla MAC, advección semi-lagrangiana RK2, Jacobi / Gauss-Seidel / SOR rojo-negro, vorticidad |
| 09 | Planeta fluido | Lague, *Fluid-Planet* (`R15`); Quilez (SDF) | SPH en GPU de la 07 + gravedad radial 1/r² + terreno SDF |
| 10 | Tela adhesiva | Mi TFG, *Sticky Fabric* (UDIT, 2025); Macklin (XPBD); Kendall 1975 | Uniones XPBD que se rompen por tensión y curan con el tiempo, despegue desde el borde, prueba de despegue con su curva |
| 11 | Fractura | Kawai 1978; Bolander y Saito 1998 | Granos de Voronoi con bordes exactos por reflexión, comprobado contra teoría de vigas, colores de fotoelasticidad, tiempo lento mientras rompe |
| 12 | Colisión 3D | Gilbert, Johnson y Keerthi 1988; van den Bergen 2001; Catto 2024 | GJK y EPA contrastados con fuerza bruta, visor paso a paso, arco de piedra sin mortero, efecto Dzhanibekov |
| 13 | Vehículo | Pacejka 2012; Bernard y Clover 1995 | Fórmula mágica con longitud de relajación, ABS, subviraje y trompo que salen solos, trazada óptima y piloto |
| 14 | Muñeco articulado | Pratt 2006; Yin 2007; Coros 2010 | Articulaciones con topes y músculos, equilibrio con el punto de captura, pasos, andar y caer cubriéndose |
| 15 | Barcos | Bouguer 1746; Gerstner 1802; ITTC 1957; Kerner 2015 | Presión integrada sobre el casco mojado, estabilidad, vela y quilla como alas, inundación por la ley del orificio |
| 16 | Arena, nieve y gelatina | Sulsky 1994; Stomakhin 2013; Jiang 2015; Klár 2016; Hu 2018 | Cinco leyes en una rejilla, comprobadas contra teoría; los campos dibujados como cuerpos; caja de arena con el ratón |

## Apuntes

- [01 · Integradores](01_Integrators.md)
- [02 · N-Body](02_NBody.md)
- [03 · Cuerpos rígidos](03_RigidBodies.md)
- [04 · Tela y cuerdas](04_Cloth.md)
- [05 · Cuerpos blandos](05_SoftBodies.md)
- [06 · Fluido SPH 2D](06_Fluid2D.md)
- [08 · Humo en rejilla](08_Smoke.md)
- [07 · Fluido SPH 3D en GPU](07_Fluid3D.md)
- [09 · Planeta fluido](09_FluidPlanet.md)
- [10 · Tela adhesiva](10_StickyMembrane.md)
- [11 · Fractura](11_Fracture.md)
- [12 · Colisión 3D](12_Collision3D.md)
- [13 · Vehículo](13_Vehicle.md)
- [14 · Muñeco articulado](14_Ragdoll.md)
- [15 · Barcos](15_Afloat.md)
- [16 · Arena, nieve y gelatina](16_SandSnowJelly.md)
