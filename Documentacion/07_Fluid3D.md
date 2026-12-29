# 07 · Fluido SPH 3D

Escena `FL_Fluid3D` · código en `Project/Assets/07_Fluid3D`.

## Idea

El mismo modelo que la demo 06 (doble densidad, fuerza simétrica, viscosidad Poly6), en 3D y en compute
shaders. Con 36.000 partículas la CPU no llega; la GPU hace un hilo por partícula.

## Kernels 3D (normalizados sobre la bola de radio h)

| Kernel | Fórmula |
|--------|---------|
| Spiky² | `(h − r)² · 15 / (2π h⁵)` |
| Spiky³ | `(h − r)³ · 15 / (π h⁶)` |
| Poly6 | `(h² − r²)³ · 315 / (64π h⁹)` |

Las constantes se precalculan en C# y se pasan al shader (`K2`, `K2D`, `K3`, `K3D`, `K6`).

## Ordenación por celda en GPU (counting sort)

Cada subpaso:

1. **ClearCounts**: contadores de celda a 0.
2. **CountCells**: `InterlockedAdd(CellCount[celda], 1, rank)`. El valor previo que devuelve el atómico es el
   **hueco de la partícula dentro de su celda**, así no hace falta un segundo atómico.
3. **ScanBlocks**: suma prefija (Hillis-Steele) de bloques de 1024 celdas en memoria compartida; cada bloque
   guarda su total.
4. **ScanBlockSums**: un solo grupo hace la suma prefija de los totales (hasta 1024 bloques, 1 M de celdas).
5. **AddBlockOffsets**: suma a cada celda el desplazamiento de su bloque.
6. **Scatter**: copia posición y velocidad a `inicio[celda] + rank`. Después se intercambian los buffers.

Tras ordenar, las tres celdas contiguas en x de cada fila son **un único tramo de memoria**: 9 bucles por
partícula en lugar de 27, y lecturas coherentes entre hilos vecinos.

Rejilla densa en lugar de hash: la caja es acotada y así no hay colisiones de hash (que contarían vecinos dos
veces). La rejilla cubre la caja más grande permitida, de modo que mover las paredes no obliga a reasignar.

## Render

El agua se dibuja en espacio de pantalla, explicado paso a paso en [Agua con shaders](Agua_con_shaders.md). La
vista **Particles** conserva las esferas: `DrawProcedural` con 6 vértices × N instancias leyendo el mismo buffer
que la simulación.

La CPU solo lee estadísticas (densidad media y máxima) con `AsyncGPUReadback` cada 0,2 s, sin bloquear.

## Coste del agua

Intel UHD (CML, D3D11), player de Windows a 1280×720, calidad ligera automática. Media de 4 s.

| Demo | Motor | Vista | ms por frame | fps |
|---|---|---|---|---|
| 07 | CPU (el de la web y el inicial en Intel) | Water | 14 | 72 |
| 07 | CPU | Particles | 15 | 67 |
| 07 | CPU | Normals | 16 | 64 |
| 07 | compute (36.000) | Water | 26 | 38 |
| 07 | compute (36.000) | Particles | 22 | 46 |
| 09 | CPU | Water | 18 | 56 |
| 09 | CPU | Particles | 19 | 52 |
| 09 | compute | Water | 16 | 61 |
| 09 | compute | Particles | 14 | 71 |
| 06 | CPU | Water | 11 | 88 |
| 06 | CPU | Particles | 8 | 130 |

Había otros editores de Unity abiertos mientras se medía: en reposo saldrá igual o mejor. En gráficas Intel la
demo 07 arranca en el motor de CPU; `-fluidEngine compute` o el panel eligen el de compute.

## Motor en CPU (sin compute shaders)

WebGL 2 no tiene compute shaders. Ahí corre `CpuFluid3D`: un job de Burst en un hilo, con el mismo modelo y
los mismos parámetros.

- Los mismos escenarios en un depósito de 0,57 veces el lado: la presa son ~6.600 partículas (36.000 en GPU).
- Cada subpaso: counting sort por celda; cada pareja se visita **una sola vez**; las parejas a menos de `h` se
  guardan en una lista, sin saltos en el bucle de búsqueda; las fuerzas salen de esa lista, iguales y opuestas.
- Las partículas llegan a la GPU como una malla de 4 vértices por partícula que la CPU reescribe cada frame.
- Un paso fijo por frame como máximo: si va lento, se ve a cámara lenta.

En escritorio el panel deja elegir motor. `-fluidEngine cpu` fuerza este, `-fluidScenario Waves` elige escenario.

Se comparó con hacer la simulación en fragment shaders. Una pasada de vecinos para 8.192 partículas tarda
1,45 ms en una Intel UHD, sin contar la rejilla. La versión CPU es mucho más simple y se puede testear aquí.

## Referencia en CPU y tests

`Sph3DReference` es el mismo algoritmo en C# (rejilla, counting sort, densidad, fuerzas). Sirvió para ajustar
los parámetros en un proyecto .NET fuera de Unity:

| k | k_near | μ | subpasos | ρ medio / ρ₀ | ρ máx / ρ₀ |
|---|--------|---|----------|--------------|------------|
| 20 | 1 | 0,005 | 3 | 1,18 | 1,53 |
| 100 | 5 | 0,02 | 3 | 1,00 | 1,11 |
| **150** | **8** | **0,02** | **4** | **0,98** | **1,07** |
| 300 | 10 | 0,03 | 5 | 0,98 | 1,02 |

Tests de GPU (se ignoran sin dispositivo gráfico, p. ej. con `-nographics`):

- la ordenación en GPU produce exactamente los mismos rangos de celda que la CPU;
- las densidades coinciden (±0,01 %), emparejando partículas por posición porque el orden dentro de una celda
  depende de los atómicos;
- tras medio segundo de simulación, el centro de masas coincide (±1 cm).

Tests del motor en CPU contra `Sph3DReference`:

- tras un paso, densidades (±0,01 %), velocidades (±0,002 m/s) y posiciones (±0,05 mm);
- conserva el momento;
- tras 4 s reposa a la misma altura que la referencia (±10 %), cerca de `ρ₀` y sin salir de la caja;
- la escena funciona con este motor en los cuatro escenarios (necesita dispositivo gráfico).

## Bug encontrado

Dos partículas en el **mismo punto** (las paredes las fijan a la misma esquina) usaban la dirección fija
`(0, 1, 0)`: las dos recibían el mismo empujón hacia arriba y se quedaban pegadas al techo. Ahora se empujan en
sentidos opuestos según su índice (test).

## Pendiente

- Impostores anisótropos, para que las láminas finas no se vean granuladas.
- Ordenar solo cada N subpasos.
- Obstáculos móviles.
