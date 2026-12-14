# 03 · Cuerpos rígidos: impulsos secuenciales

Escena `RB_Impulses` · código en `Project/Assets/03_RigidBodies`.

## Pipeline de un paso (1/60 s)

1. **Broad phase** · *sweep and prune* en x: se ordenan las cajas envolventes por su borde izquierdo y cada
   cuerpo solo se compara con los que empiezan antes de que él acabe. 78 cajas → ~275 pares en vez de 3000.
2. **Narrow phase** (`Collision.cs`):
   - círculo-círculo: distancia entre centros;
   - polígono-círculo: cara con mayor separación del centro; si el centro queda fuera del segmento, región de
     vértice;
   - polígono-polígono: **SAT** (teorema del eje separador). Se busca, para cada cara de A, el vértice de B
     más hundido; si en alguna cara la separación es positiva, no hay choque. La cara con menos solape es la
     **cara de referencia**; la cara más opuesta del otro polígono es la **incidente**. La incidente se
     **recorta** (Sutherland-Hodgman) contra los dos planos laterales de la de referencia y se quedan los
     puntos que están por debajo: hasta 2 puntos de contacto.
   - Cada punto lleva un **feature id** (qué cara de referencia, qué cara incidente, qué vértice o recorte):
     si el siguiente paso sale el mismo id, es el mismo contacto.
3. **Fuerzas → velocidades** (gravedad, muelle del ratón).
4. **Solver** (`Arbiter.cs`), N iteraciones sobre todos los contactos:
   - normal: impulso que anula la velocidad relativa de acercamiento, más un *bias*;
   - fricción: impulso tangencial acotado por el cono de Coulomb, `|Pt| ≤ μ Pn`.
5. **Velocidades → posiciones** (Euler semiimplícito).

## Las tres ideas de Catto que marcan la diferencia

| Idea | Qué pasa si la apagas (panel) |
|------|-------------------------------|
| **Clamp del impulso acumulado**, no del incremento: una iteración puede devolver parte de un empuje anterior | Las pilas tiemblan: cada iteración solo puede empujar más, nunca corregir un exceso |
| **Warm starting**: cada paso arranca con los impulsos del anterior | Con 10 iteraciones la torre de 16 se hunde y cae; con ellos, aguanta (test) |
| **Slop + Baumgarte**: se corrige solo el solape que pasa de 1 cm, un 20 % por paso | Con β = 0 los cuerpos se hunden poco a poco; con β alto rebotan solos |

Restitución: si los cuerpos chocan a más de 1 m/s, el bias es `−e·vn` (salen a e veces la velocidad de
llegada → altura e²·h). Por debajo no rebotan, si no los cuerpos en reposo vibrarían.

## Lo que me encontré

- **La torre se balanceaba aunque hubiera warm starting.** Midiendo, el 3 % de los contactos no encontraban
  su impulso del paso anterior: con cajas del mismo ancho, la esquina de la incidente cae justo en el plano
  lateral, y de un paso a otro unas veces se recorta (id "recortado") y otras no (id "vértice"). Solución:
  si no coincide el id, buscar el contacto antiguo a menos de 5 cm. La torre pasó de balancearse ±0,4 m a
  quedarse quieta (energía cinética de 0,02 a 1e-4).
- **Rendimiento.** En .NET 9, la pirámide (78 cajas, 312 contactos) tarda 0,22 ms por paso; en el player de
  Unity (Mono), 2,3 ms. Mono apenas hace *inline* de los operadores del struct `Vec2`. Primera optimización
  hecha: en el SAT, transformar los vértices de B al espacio de A una vez, no una por cara.
- La comparación con Unity usa las mismas masas e inercias (`useAutoMass = false`) y la misma combinación de
  materiales que Box2D: media geométrica de la fricción y máximo de la restitución. Los modos de combinación
  de `PhysicsMaterial2D` se leen por nombre (`Enum.TryParse`) porque no vienen documentados en esta versión.

## Pendiente / ideas

- Contactos especulativos (detectar antes de tocarse) para objetos rápidos.
- Islas y *sleeping*: no resolver los cuerpos en reposo.
- Joints (bisagra, distancia) con el mismo solver.
- Probar IL2CPP para ver cuánto se acerca a .NET 9.
