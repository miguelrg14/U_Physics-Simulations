# 07 · Fluido SPH 3D en GPU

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

`Graphics.RenderPrimitives` con 6 vértices × N instancias, sin malla. El vertex shader lee la posición del
mismo buffer que la simulación y monta un quad orientado a cámara. El fragment shader:

- descarta fuera del círculo;
- reconstruye la normal de la esfera `(u, v, √(1 − u² − v²))`;
- **escribe `SV_Depth`** en la superficie de la esfera, así las partículas se intersectan bien;
- difusa, especular y un poco de rim.

La CPU solo lee estadísticas (densidad media y máxima) con `AsyncGPUReadback` cada 0,2 s, sin bloquear.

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

## Bug encontrado

Dos partículas en el **mismo punto** (las paredes las fijan a la misma esquina) usaban la dirección fija
`(0, 1, 0)`: las dos recibían el mismo empujón hacia arriba y se quedaban pegadas al techo. Ahora se empujan en
sentidos opuestos según su índice (test).

## Pendiente

- Render de superficie en espacio de pantalla (profundidad suavizada con filtro bilateral, normales, refracción).
- Ordenar solo cada N subpasos.
- Obstáculos móviles.
