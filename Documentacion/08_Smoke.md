# 08 · Humo en rejilla (Stable Fluids)

Escena `SM_Smoke` · código en `Project/Assets/08_Smoke`.

## Idea

En vez de seguir partículas (SPH, demo 06), se mira el fluido desde puntos fijos: una rejilla guarda la
velocidad, el humo y la temperatura. Cada paso:

1. **Fuerzas**: flotación (`b·T − w·humo` hacia arriba) y confinamiento de vorticidad.
2. **Proyección**: quitar la divergencia para que el fluido sea incompresible.
3. **Advección**: mover velocidad, humo y calor con la propia velocidad.

## Rejilla escalonada (MAC)

- `u` (horizontal) en las caras verticales: `(W + 1) × H` valores.
- `v` (vertical) en las caras horizontales: `W × (H + 1)`.
- Humo, temperatura y presión en los centros.

Así la divergencia de una celda es una resta exacta de sus cuatro caras, y el gradiente de presión cae justo en
las caras. Las paredes y obstáculos son celdas sólidas con caras a velocidad 0.

## Advección semi-lagrangiana

Para cada punto: «¿de dónde viene lo que ahora está aquí?». Se traza hacia atrás (RK2, punto medio) y se
interpola bilinealmente. Nunca crea valores fuera del rango de los vecinos, así que es **estable con cualquier
paso** (test: pasos de 60 celdas, sin NaN ni extremos nuevos). A cambio difumina, y por eso se añade
vorticidad.

## Proyección de presión

Se resuelve `∇²q = ∇·u` con `q = p·dt/ρ` y después `u −= ∇q`. Por celda, solo cuentan los vecinos fluidos:

    q_c = (Σ q_vecinos − div_c · h²) / n_vecinos_fluidos

| Método | Idea | Medido (campo suave, 200 iteraciones) |
|--------|------|---------------------------------------|
| Jacobi | todas las celdas con los valores de la iteración anterior | 3,3× menos divergencia |
| Gauss-Seidel | usa los vecinos ya actualizados | 4,1× |
| SOR (ω = 1,9) | Gauss-Seidel que se pasa de largo un factor ω | 28× (y 5.000× con 400 iteraciones) |

**Ojo**: con pocas iteraciones SOR **empeora** el resultado. El sobrepaso amplifica el error de alta
frecuencia (test con ruido). En la demo, con arranque en caliente y 40 iteraciones, Gauss-Seidel y SOR
quedan igual (~21×), así que el valor por defecto es Gauss-Seidel.

### Rojo-negro

Gauss-Seidel normal es secuencial. Coloreando las celdas como un tablero de ajedrez, cada celda solo tiene
vecinos del otro color: se actualizan todas las rojas en paralelo y luego todas las negras. Sin carreras y con
un resultado determinista.

Todos los bucles son jobs de Burst. En un hilo, medido en el editor: 44 ms por paso antes, 6,7 ms ahora
(160 × 90, 40 iteraciones). Un test compara con los números que daban los bucles en C#.

## Confinamiento de vorticidad (Fedkiw 2001)

1. Curl por celda: `ω = ∂v/∂x − ∂u/∂y`.
2. `N = ∇|ω| / |∇|ω||` apunta hacia los centros de los remolinos.
3. Fuerza `f = ε h (N × ω)`: empuja alrededor de los remolinos y devuelve el detalle que la advección borró.

## Escenarios

- **Pluma**: fuente caliente abajo y un disco que el humo rodea.
- **Túnel de viento**: entrada a velocidad fija por la izquierda, salida libre y vórtices alternos tras el
  cilindro (calle de von Kármán).
- **Chorros**: dos chorros enfrentados.
- **Pintar**: solo el ratón.

## Pendiente

- Multigrid o gradiente conjugado precondicionado para la presión.
- Advección MacCormack (menos difusión).
- Versión en compute shaders.
