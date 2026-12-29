# 09 · Planeta fluido

Escena `FL_FluidPlanet` · código en `Project/Assets/09_FluidPlanet` (usa el motor de `07_Fluid3D`).

## Cómo se dibuja

El océano se dibuja como una superficie de agua en espacio de pantalla, recortada contra el planeta: ver
[Agua con shaders](Agua_con_shaders.md). La espuma del motor en CPU aparece donde las vecinas se mueven distinto.

## Idea

El fluido de la demo 07 alrededor de un planeta. Solo cambian dos cosas del modelo:

1. **Gravedad radial**: `g(p) = g₀ · min(1, (R / r)²) · (−p̂)`. Ley del inverso del cuadrado fuera del planeta
   y constante dentro, para que no diverja en el centro.
2. **Suelo como SDF**: la colisión deja de ser una caja y pasa a ser una función de distancia con signo.

Ambas están en `Sph3DSettings` (`RadialGravity`, `Planet`), así la referencia en C# y el compute shader siguen
siendo el mismo modelo y se pueden testear uno contra otro.

## El planeta como SDF

    d(p) = |p| − (R + altura(p / |p|))
    altura(u) = A · (0,9 · continentes + 0,2 · cordilleras + 0,075 · colinas)

Cada término es un producto de senos de la dirección, con frecuencias crecientes. Medido sobre 50.000
direcciones al azar: mediana ≈ 0, 95 % por debajo de 0,42·A y picos de ~0,9·A.

Es la distancia **radial** a la superficie, no la euclídea exacta. Con pendientes suaves la diferencia es
pequeña, y la colisión solo necesita el signo y una buena normal:

- **normal** = gradiente de `d` por diferencias centrales (ε = 10⁻³);
- si `d < 0`: `p −= n·d` (sale a la superficie) y se quita la velocidad hacia dentro (`v −= (1 + b)(v·n) n`).

La misma fórmula está en `PlanetSdf.cs` y en `PhysicsSim-Fluid3D.compute`. Un test comprueba que `d = 0` justo
en la superficie y que tiene el signo correcto por encima y por debajo.

El motor en CPU no puede pagar esos senos con un solo hilo, así que usa la altura **precalculada** en las seis
caras de un cubo (`PlanetTable.cs`, 128×128 por cara, con sus pendientes): una lectura bilineal da distancia y normal. Un test la
compara con la fórmula exacta (error menor de 0,001 en distancia y de 1° en la normal). El paso de física de
5.300 partículas baja de ~9 a ~6 ms en el editor con Burst.

## Malla del planeta

Cube-sphere: seis rejillas de 96×96 normalizadas a la esfera y desplazadas por `altura`. Así los triángulos son
más uniformes que en una esfera UV y no hay polos. Colores por altura: fondo, arena, hierba, roca y nieve. Los
triángulos van en sentido horario vistos desde fuera (cara frontal en Unity).

## Escenarios

| Escenario | Qué pasa |
|-----------|----------|
| Océano | una capa fina cae y llena las cuencas: aparecen continentes e islas |
| Profundo | más agua: solo asoman las cumbres |
| Cometa | océano + una bola lanzada de lado que salpica alrededor del planeta |
| Lluvia | una nube alta que cae y se reúne en las cuencas |

El grid denso cubre un cubo de 10 m (125.000 celdas); la mayoría están vacías, pero contarlas y escanearlas en
GPU cuesta poco. ~11.000 partículas: 2,6 ms por frame.

Sin compute shaders (web) corre el motor en CPU de la demo 07, con el planeta a 0,68 veces el tamaño y entre
5.000 y 8.000 partículas según el escenario. En web (un solo hilo) usa además 3 subpasos en lugar de 4: el
océano se asienta igual.

## Tests

- Sin relieve, la SDF es la distancia a la esfera y su normal es radial.
- La SDF es 0 sobre el terreno y tiene signo alrededor.
- La gravedad apunta al centro y a doble distancia es ¼.
- La capa inicial empieza sobre el suelo.
- En CPU, un océano cae (el radio medio baja), se calma y **nunca** entra en el suelo.
- Con GPU: el radio medio del océano coincide con la CPU tras 20 pasos.
- El motor en CPU coincide con la referencia sobre el planeta, sus océanos no entran en el suelo y la escena
  funciona con él.

## Pendiente

- Rotación del planeta (Coriolis) y una luna con mareas.
- Atmósfera con dispersión (pertenece más a U_Shaders-and-VFX).
