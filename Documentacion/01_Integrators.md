# 01 · Integradores numéricos

Toda simulación física es lo mismo: conocemos la aceleración `a(x)` y hay que avanzar posición `x` y velocidad `v`
un paso `dt`. **Cómo** se avanza decide si la simulación es estable, precisa y barata.

## Los cuatro métodos

| Método | Paso | Orden | Evaluaciones de fuerza | Energía |
|--------|------|-------|-----------------------|---------|
| Euler explícito | `x += v·dt; v += a(x₀)·dt` | 1 | 1 | **Crece** siempre |
| Euler semi-implícito | `v += a(x)·dt; x += v·dt` | 1 | 1 | Oscila acotada (simpléctico) |
| Velocity Verlet | `x += v·dt + ½a·dt²; v += ½(a₀+a₁)·dt` | 2 | 1 (reutiliza `a`) | Oscila acotada, error mucho menor |
| RK4 | 4 pendientes con pesos 1-2-2-1 | 4 | 4 | Deriva lenta (pierde) |

- **Orden p**: el error global va como `dt^p`. Si divido `dt` entre 2, el error se divide entre `2^p`.
  Está medido en `HalvingTheStepDividesTheErrorBy2ToTheOrder`.
- **Simpléctico**: conserva el volumen en el espacio de fases. En la práctica conserva exactamente una energía
  "modificada" muy próxima a la real, así que la energía real oscila pero no deriva aunque pasen miles de
  periodos. Por eso los motores de juego usan Euler semi-implícito o Verlet y no RK4.
- **Euler explícito en el muelle**: cada paso multiplica la energía por `1 + (ω·dt)²` exactamente.
  Siempre explota, solo es cuestión de tiempo.

## Qué mirar en la demo

- **Muelle**: el anillo blanco es la solución exacta `x(t) = A·cos(ωt)`. La distancia al anillo es el error.
- **Péndulo** a 115°: no lineal (`sin θ`), así que no hay una solución exacta sencilla con la que comparar. La energía es lo que delata el error.
- **Órbita** con e = 0.5: la elipse tenue es la órbita exacta. Euler hace que el planeta escape en espiral;
  Verlet la mantiene cerrada (con precesión).
- **Mismo coste**: RK4 hace 4 evaluaciones por paso; con el interruptor da un paso de `4·dt` cada 4 ticks. Con
  pasos grandes deja de ser el mejor.

## Tests

`Assets/01_Integrators/Tests/EditMode/IntegratorTests.cs`: orden de convergencia, crecimiento de energía en
Euler, energía acotada en 1000 periodos (semi-implícito < 3 %, Verlet < 0,1 % con dt = 0,02), RK4 pierde
energía, órbita cerrada con Verlet, coste por paso, determinismo.

## Ideas para seguir

- Añadir Leapfrog/Störmer como variante, RK2 (punto medio) y Euler implícito (resolviendo un sistema lineal en el muelle).
- Paso adaptativo (RK45 / Dormand-Prince) y comparar el número de evaluaciones para el mismo error.
- Retrato de fases (x frente a v) en el panel.

## Referencias

- Glenn Fiedler, *Integration Basics*, Gaffer On Games.
- Hairer, Lubich, Wanner, *Geometric Numerical Integration*, cap. I y VI.
- Witkin & Baraff, *Physically Based Modeling* (SIGGRAPH course notes), "Differential Equation Basics".
