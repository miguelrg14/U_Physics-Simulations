# 05 · Cuerpos blandos: shape matching, área y presión

Escena `SB_SoftBodies` · código en `Project/Assets/05_SoftBodies`.

## Modelo

Cada cuerpo es un **anillo cerrado de partículas** (antihorario). Todo con XPBD en 12 subpasos de una iteración
(lo que la demo 04 midió que converge mejor). Restricciones por cuerpo:

| Tipo | Restricciones |
|------|---------------|
| **Gelatina** | longitud de aristas + **shape matching** |
| **Globo** | aristas elásticas + **área** `A = presión · A₀` |
| **Blob** | las tres, con área blanda |

## Shape matching (Müller 2005)

1. Centro de masas actual `c` (partículas iguales → media).
2. Rotación que mejor lleva la forma de reposo `q` (relativa a su centro) a las posiciones actuales `p − c`.
   En 3D hace falta una descomposición polar; en 2D es un ángulo cerrado:

       θ = atan2( Σ q × p ,  Σ q · p )

3. Objetivo de cada partícula: `g = c + R(θ)·q`. Se mueve una fracción `s` del camino: `x += s·(g − x)`.

- La suma de correcciones es cero (el objetivo tiene el mismo centro de masas): **conserva el momento** (test).
- Con `s = 1` el cuerpo es rígido: solo se traslada y gira (test).
- `s` es "por subpaso", como la `k` de PBD: depende del número de subpasos. Es la parte no-XPBD de la demo.
- La demo dibuja `g` como contorno tenue: se ve hacia dónde tira.

## Área y presión

Área con la fórmula del cordón (*shoelace*): `A = ½ Σ (xᵢ yᵢ₊₁ − xᵢ₊₁ yᵢ)`.
Gradiente en la partícula i: `½ (yᵢ₊₁ − yᵢ₋₁, xᵢ₋₁ − xᵢ₊₁)`, la perpendicular de la cuerda entre sus vecinos:
el área crece más rápido empujando cada partícula hacia fuera. Restricción XPBD `C = A − p·A₀`.

**Un círculo ya tiene el área máxima para su perímetro.** Con aristas rígidas y presión > 1 las dos
restricciones se pelean y el sistema explota (energía cinética de 500 en la primera prueba). La piel del globo
tiene que ser elástica (compliance 2·10⁻³), y una sobrepresión de 1,15 la mantiene tensa.

## Colisiones

- **Estáticas**: polígonos convexos; la partícula sale por la cara menos profunda. Fricción sobre posiciones:
  se anula el deslizamiento tangencial de este subpaso, como mucho `μ · profundidad`.
- **Entre cuerpos**: si una partícula queda dentro de otro anillo (test de cruces de rayo), se busca la arista
  más cercana y se resuelve `C = n·(p − q(t)) ≥ 0` con pesos `1` para la partícula y `(1−t)`, `t` para los
  extremos de la arista. Los extremos se mueven al revés: conserva el momento.

## Lo que me encontré

- **Un globo solo, en reposo, se iba rodando** (2,9 m en 10 s). Gauss-Seidel recorriendo el anillo siempre en
  el mismo sentido empuja el error hacia un lado. Alternar el sentido en cada subpaso lo dejó en 0,15 m (test).
- Sin paredes, los cuerpos rodaban fuera del suelo.

## Pendiente / ideas

- Cuerpos con interior (malla de triángulos) y restricción de área por triángulo.
- Shape matching por clusters (deformaciones grandes, plasticidad).
- Spatial hash para la colisión entre cuerpos cuando haya cientos.
