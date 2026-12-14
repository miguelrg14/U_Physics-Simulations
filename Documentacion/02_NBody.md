# 02 · N-Body: gravedad, Barnes-Hut y predicción de órbitas

Escena `NB_Orbits` · código en `Project/Assets/02_NBody`.

## Idea

Cada cuerpo atrae a todos los demás con la gravedad de Newton:

    a_i = Σ_j G m_j (x_j − x_i) / (|x_j − x_i|² + ε²)^(3/2)

`ε` es el *softening*: evita que la aceleración se dispare cuando dos cuerpos casi se tocan. Con `ε = 0`
(figura en ocho) la fórmula es la exacta.

Se integra con **Velocity Verlet** (kick-drift-kick), el método simpléctico de la demo 01: una evaluación de
fuerzas por paso y la energía oscila sin derivar. Las aceleraciones del final de un paso se guardan y sirven
para el principio del siguiente.

## Fuerza bruta

Cada par se visita una sola vez (`j > i`) y la fuerza se aplica a los dos con signo contrario (tercera ley).
Así el momento total se conserva hasta el error de redondeo (test: < 1e-9 tras 500 pasos con 60 cuerpos).
Coste: n(n−1)/2 interacciones por paso.

## Barnes-Hut

- Quadtree sobre todos los cuerpos. Cada nodo guarda masa total y centro de masas de lo que tiene debajo.
- Para calcular la fuerza sobre un cuerpo se recorre el árbol: si un nodo de lado `s` está a distancia `d` y
  `s / d < θ`, actúa como una sola masa; si no, se abre y se miran sus cuatro hijos.
- `θ = 0` abre siempre todo: es la suma directa (test lo comprueba hasta 1e-9).
- `θ = 0.5`: error medio < 3 % en una nube aleatoria; 4000 cuerpos necesitan menos de un cuarto de las 8 M
  interacciones de fuerza bruta.
- Detalles de implementación:
  - nodos en arrays planos que se reutilizan cada paso: construir el árbol no reserva memoria;
  - límite de profundidad (40) para cuerpos en el mismo punto, que si no subdividirían para siempre;
  - recorrido iterativo con pila propia, sin recursión;
  - la comparación `s/d < θ` se hace al cuadrado para evitar la raíz.
- Sin la tercera ley: la fuerza de A sobre B y la de B sobre A salen de nodos distintos, así que el momento
  ya no se conserva exacto. El panel muestra el error de fuerza contra la suma directa con una muestra de 64
  cuerpos.

## Predicción de órbitas

`OrbitPredictor` clona el sistema (arrays copiados, sin compartir nada) y lo avanza N pasos con fuerza bruta.
Las trayectorias se pueden expresar **relativas a un cuerpo**: a cada muestra se le resta lo que se ha movido
ese cuerpo desde ahora. Clic derecho sobre el tercer planeta: la órbita de la luna, que vista desde el sol es
una ondulación, pasa a ser un círculo cerrado.

Test: la predicción coincide con lo que luego hace la simulación hasta 1e-12 (mismo integrador, mismo dt).

## Escenarios

| Escenario | Qué enseña |
|-----------|------------|
| Sistema solar | Órbitas circulares (v = √(GM/r)), luna dentro de la esfera de Hill del planeta |
| Figura en ocho | Coreografía de tres cuerpos iguales (Chenciner y Montgomery, 2000). Periodo 6.3259; vuelve al inicio (test < 1e-3) |
| Estrella binaria | Planeta circumbinario y planeta alrededor de una sola estrella |
| Galaxia | 200–5000 estrellas + núcleo; Barnes-Hut por defecto, color por velocidad |

## Lo que me encontré

- **Primera versión del sistema solar inestable.** Los planetas estaban a menos de ~3.5 radios de Hill mutuos.
  Hacia t ≈ 25 dos se cruzaban de cerca y la luna salía despedida: el test de energía daba −137 %, que no es
  error de integración sino un sistema que se ha roto. Lo depuré fuera de Unity con un proyecto `dotnet` que
  compila los mismos `.cs` del núcleo (por eso el núcleo es C# puro). Solución: órbitas más separadas
  (8, 15, 26, 44), masas más pequeñas y la luna a ~1/6 del radio de Hill.
- **La figura en ocho no admite softening.** Con `ε > 0` la coreografía se deshace en pocas vueltas.

## Diferencias con el original de Lague (`R36`)

- Lo suyo es 3D con cuerpos de Unity y `Rigidbody`; aquí es 2D en doubles, sin objetos de Unity, testeable.
- Él integra con Euler semiimplícito; aquí Velocity Verlet con aceleración cacheada.
- Añadido: Barnes-Hut con θ ajustable y medida del error, marco de referencia por clic, tirachinas, galaxia.

## Pendiente / ideas

- Barnes-Hut en compute shader (árbol construido en GPU) para 100 k estrellas.
- Paso de tiempo adaptativo por cuerpo (block time steps) para encuentros cercanos.
- Fusión de cuerpos al chocar (conservando momento).
