# 16 · Arena, nieve y gelatina

Escena `MP_Matter` · código en `Project/Assets/16_SandSnowJelly`.

Un solo método para materiales muy distintos: el método del punto material (MPM). Las partículas llevan la masa, la velocidad y
cuánto están deformadas; una rejilla, que se vacía y se rellena en cada paso, resuelve las fuerzas. Lo único que cambia de un
material a otro es su ley (`Laws.cs`).

## Un paso

1. **Partículas a rejilla.** Cada partícula reparte masa, momento y el empuje de su tensión en 3 × 3 nodos con pesos cuadráticos.
   Es MLS-MPM (Hu 2018) con las velocidades afines de APIC (Jiang 2015).
2. **Rejilla.** Momento entre masa, gravedad, paredes, sólidos en movimiento y la mano del ratón.
3. **Rejilla a partículas.** Cada una recoge velocidad y gradiente, avanza, actualiza su deformación `F` y aplica su ley.

El paso 3 solo escribe en la propia partícula, así que en el escritorio va en paralelo y da **los mismos bits** que en serie. El
paso 1 es serie. En la web todo corre en un hilo.

El paso de tiempo sale de la rigidez y de la velocidad: `dt = 0,5 · dx / max(c + v)`, con la onda `c` y la velocidad `v` de
**cada** partícula: una rápida y blanda no acorta el paso de una rígida en reposo. Cada nodo de la rejilla son cuatro floats,
un registro SIMD.

Si el presupuesto de física del fotograma no basta, el tiempo de la escena se frena poco a poco, no a saltos.

## Las leyes

| Material | Ley | Qué recuerda |
|---|---|---|
| Gelatina | corotada fija, `2μ(F − R)Fᵀ + λJ(J − 1)I` | `F` |
| Nieve | la misma, con los estiramientos principales recortados y endurecimiento `e^(ξ(1 − Jp))` (Stomakhin 2013) | `F` elástica y `Jp` |
| Arena | Drucker-Prager con retorno sobre la deformación logarítmica (Klár 2016) y corrección de volumen (Tampubolon 2017) | `F` y el volumen ganado |
| Agua | débilmente compresible, `p = K(1 − J)`, algo de viscosidad | solo `J` |
| Arcilla | von Mises sobre la deformación logarítmica: guarda la forma en que la aprietan | `F` |

Las leyes son iguales en todas direcciones, así que les bastan los estiramientos principales y su dirección, que salen en
forma cerrada de `F Fᵀ`. La descomposición en valores singulares completa (rotación polar y un giro de Jacobi) queda para las
partículas aplastadas o dadas la vuelta.

## Medido en los tests

| Comprobación | Medido | Teoría o referencia |
|---|---|---|
| Masa en la rejilla y momento lineal y angular, 0,3 s libres | error del orden de 10⁻⁶ | se conservan |
| Giro que queda a los 1,5 s en un disco de gelatina | APIC 99,6 % · PIC 0,4 % | 100 % |
| Columna elástica sin movimiento lateral, cuánto baja su centro | 0,01134 | `ρgH² / 3(λ + 2μ)` = 0,01114 |
| La misma columna, periodo de oscilación | 0,2330 s | `4H / c` = 0,2313 s |
| Pendiente de un montón de arena vertida, ángulos 22°, 33° y 44° | 12°, 25° y 36° | crece con el ángulo |
| Agua en reposo: presión cerca del fondo | 18,2 | `ρgh` = 17,6 |
| Un paso de Burst contra C# en doble precisión | posición 2·10⁻⁷, velocidad 10⁻⁶ | iguales |

Además: un bloque que se mueve a velocidad constante no cambia, ninguna partícula sale de la caja ni deja de ser un número en
20 s de cada escena, la nieve lanzada contra una pared no recupera la forma y la gelatina sí, y un paso no crea basura.

La pendiente del montón queda por debajo del ángulo de rozamiento: la arena cae desde arriba con velocidad y se desparrama.

## El dibujo

Las partículas se reparten en una imagen de 256 × 256 (`Splat.cs`, un job de Burst): cuánto hay de cada material, su color y, para
el agua, a qué profundidad está. Un shader lee esos campos y da a cada material borde, relieve y carácter: la gelatina deja pasar
la luz, la nieve tiene sombra azul y destellos, la arena grano, el agua una línea en la superficie. Las paredes son una distancia
con signo en la rejilla; la bola, la pala y la rueda, cápsulas que dibuja el mismo shader.

## Lo que no hace

- Es 2D.
- Los materiales que se tocan comparten la velocidad de la rejilla: se pegan un poco y no se filtran unos en otros (el agua no
  empapa la arena).
- El agua MPM es más viscosa y ruidosa que la de SPH.
- La bola y la pala empujan, pero nada las empuja a ellas.
- La arena dentro de una pared muy fina y muy rápida podría atravesarla.

## Para hacer imágenes

`-mpScene 0-4 -mpView 0-4 -mpTool 0-5 -mpTime S -mpPause` · `-mpBench` escribe fps y milisegundos en el log.
