# 04 · Tela y cuerdas: Verlet, PBD y XPBD

Escena `CL_ClothRopes` · código en `Project/Assets/04_Cloth`.

## Modelo

Partículas unidas por **restricciones de distancia** `C = |xb − xa| − L`. La tela es una rejilla con enlaces
estructurales (derecha, abajo) y de cizalla (las dos diagonales). Todo se resuelve **sobre posiciones**:

1. predecir: `x* = x + v·h + g·h²` (Verlet lo hace con la posición anterior en vez de con `v`);
2. corregir: para cada enlace, mover los dos extremos a lo largo del enlace, en proporción a su masa inversa;
3. velocidad = lo que se han movido / h (PBD y XPBD).

## Los tres solvers

| | Corrección `Δλ` por enlace | Rigidez |
|---|---|---|
| **Verlet + relajación** (Jakobsen 2001) | `−C / (wa + wb)` | Enlaces rígidos; se acercan a su longitud con más iteraciones |
| **PBD** (Müller 2007) | `−k·C / (wa + wb)` | `k` es la fracción del error que se corrige **por iteración**: la rigidez real es `1 − (1−k)^n`, depende de `n` |
| **XPBD** (Macklin 2016) | `(−C − α̃·λ) / (wa + wb + α̃)`, `α̃ = α/h²`, `λ += Δλ` | `α` es la *compliance* (m/N): el enlace es un muelle de rigidez `1/α`, sin importar `n` |

Con `α = 0`, XPBD es exactamente Verlet con relajación (test).

## Medidas (tela 21×21, 0,05 kg por partícula)

| Iteraciones | PBD k = 0,05 | XPBD α = 5·10⁻³ |
|---|---|---|
| 3 | 41,8 % | 2,52 % |
| 5 | 13,5 % | 2,46 % |
| 10 | 7,2 % | 2,44 % |
| 40 | 2,7 % | 2,45 % |

**Muelle exacto**: una masa de 0,5 kg colgando con α = 0,01 baja `m·g·α = 0,0491 m` (test a 1e-4).

## Small steps (Macklin 2019)

Cuerda de 16 enlaces ligeros con un peso 40 veces más pesado al final (relación de masas difícil para
Gauss-Seidel), mismo coste:

| | Estiramiento |
|---|---|
| 10 iteraciones × 1 paso | 3,3 % |
| 1 iteración × 10 subpasos | 0,36 % |

Los subpasos más cortos hacen que la predicción `x*` ya esté cerca de la solución, y cada corrección es más
pequeña. Además el error de la integración también baja.

## Lo que me encontré

- **El muelle salía un 3,5 % corto.** El amortiguamiento multiplicaba `(v + g·h)`, así que también frenaba la
  gravedad: el peso efectivo era `m·g·(1 − d·h)`. Hay que amortiguar solo la velocidad vieja: `v·keep + g·h`.
- En Verlet la velocidad está implícita en la posición anterior; para mostrar la energía cinética se
  calcula `(x − x_prev)/h` pero no se usa en la integración.

## Interacción

Cada acción (agarrar, mover la bola, cortar) se aplica en las tres columnas a la vez, en la misma posición
relativa, para que la comparación siga siendo justa. El cuchillo rompe los enlaces que cruzan el trazo del
ratón (test de intersección de segmentos).

## Pendiente / ideas

- Tela 3D con flexión (restricciones de ángulo diedro) y colisión consigo misma.
- Solver Jacobi en GPU (compute shader) contra Gauss-Seidel en CPU.
- Restricciones de volumen → demo 05 (cuerpos blandos).
