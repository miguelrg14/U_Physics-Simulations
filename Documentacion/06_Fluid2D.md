# 06 · Fluido SPH 2D

Escena `FL_Fluid2D` · código en `Project/Assets/06_Fluid2D`.

## Cómo se dibuja

Por defecto se ve como agua: un campo de manchas desenfocado, con umbral, normal, fondo refractado y espuma donde
las vecinas se mueven distinto. **V** enseña cada paso. Explicado en [Agua con shaders](Agua_con_shaders.md).

## Idea

Cada partícula es un trocito de agua. Su **densidad** es la suma de los kernels de sus vecinas:

    ρᵢ = Σⱼ W(|xᵢ − xⱼ|, h)

Si está por encima de la densidad de reposo, la **presión** `P = k (ρ − ρ₀)` empuja a las vecinas fuera.

## Kernels (2D, normalizados a 1 sobre el disco de radio h)

| Kernel | Fórmula | Uso |
|--------|---------|-----|
| Spiky² | `(h − r)² · 6 / (π h⁴)` | densidad |
| Spiky³ | `(h − r)³ · 10 / (π h⁵)` | densidad cercana |
| Poly6 | `(h² − r²)³ · 4 / (π h⁸)` | viscosidad |

Test: se integran numéricamente en una rejilla de 400×400 y dan 1 (±0,2 %).

## Doble densidad (Clavet 2005)

Con una sola presión, las partículas tienden a juntarse por parejas: si `ρ < ρ₀` la presión es negativa y atrae.
La **densidad cercana** usa un kernel más afilado y su presión `P_near = k_near · ρ_near` siempre es positiva:
solo repele, y mucho más a distancias cortas.

## Fuerza simétrica

    aᵢ = −Σⱼ (Pᵢ/ρᵢ² + Pⱼ/ρⱼ²) ∇W(rᵢⱼ)  (+ lo mismo con las densidades cercanas)

El término entre paréntesis es el mismo para i y para j, y `∇W` cambia de signo: cada pareja se empuja igual
en los dos sentidos y el **momento se conserva** (test). La viscosidad `μ Σ (vⱼ − vᵢ) W_poly6` también es
simétrica.

## Densidad de reposo medida

`ρ₀` no se elige a mano: es la densidad que mide una partícula interior de la rejilla inicial
(`LatticeDensity`). Así el agua empieza en equilibrio en vez de explotar (test: las partículas interiores
miden ρ₀ ±1 %).

## Vecinos: rejilla densa + counting sort

La caja es acotada, así que en vez de un hash espacial uso una **rejilla densa** de celdas de lado h: sin
colisiones de hash que haya que filtrar (si dos celdas vecinas compartieran clave se contarían partículas
dos veces). Cada subpaso:

1. contar partículas por celda;
2. suma prefija → inicio de cada celda;
3. colocar los índices: las de una celda quedan contiguas.

Búsqueda: 3×3 celdas. Test: encuentra exactamente los mismos vecinos que la fuerza bruta.

## Burst y paralelo

Densidad y fuerzas son jobs de Burst. Cada partícula escribe solo sus propias casillas, así que no hay
carreras y el resultado en paralelo es **idéntico bit a bit** al serie (test). La integración y la rejilla son serie.
En la web hay un solo hilo y los jobs corren en él.

En un hilo, medido en el editor: 51 ms por paso antes, 5,7 ms ahora (2.484 partículas, 3 subpasos).
Un test compara con los números que daban los bucles en C#.

## Ajuste

| k | k_near | μ | ρ medio / ρ₀ | ρ máx / ρ₀ |
|---|--------|---|--------------|------------|
| 80 | 6 | 0,08 | 1,19 | 2,4 |
| **300** | **20** | **0,1** | **0,99** | **1,10** |
| 600 | 60 | 0,2 | 0,94 | 1,01 |

## Pendiente

- La versión GPU (compute shaders) va en la demo 07, en 3D.
- Contorno de la superficie con marching squares sobre un campo de densidad.
- Tensión superficial y viscoelasticidad (muelles entre partículas de Clavet).
