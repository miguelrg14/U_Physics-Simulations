# 10 · Tela adhesiva: XPBD, adhesión y despegue

Escena `SM_StickyMembrane` · código en `Project/Assets/10_StickyMembrane`.

## De dónde sale

Es la idea de mi TFG, [*Sticky Fabric*](https://github.com/miguelrg14/U_TFG_Sticky-Fabric) (UDIT, 2025), planteada otra vez como
simulación física. En el TFG cada vértice es independiente: se pega a lo que toca y se suelta al alejarse una distancia fija
de su sitio. Aquí la tela es una sola pieza y la cola se rompe por fuerza.

| | TFG | Esta demo |
|---|---|---|
| Tela | Vértices sueltos, cada uno atado a su posición original | Malla XPBD: enlaces a lo largo, en diagonal y de dos en dos contra el doblado |
| Unión | El vértice salta al punto más cercano del objeto | Restricción XPBD de longitud cero a un punto fijo de la bola |
| Rotura | A una distancia fija de su sitio | Cuando la tensión que soporta pasa de su resistencia |
| Resultado | Todos se sueltan casi a la vez | Se despega desde el borde hacia dentro |

## Modelo (`StickyMembrane.cs`)

- **Tela**: 41 × 41 puntos en un marco fijo, 16 subpasos de una iteración. Rigidez en N/m y densidad en kg/m², así que la
  compliancia de cada enlace es física.
- **Contacto**: nada atraviesa la bola. Lo que empuja la tela cuenta en la fuerza sobre la bola.
- **Unión**: al tocar, el punto queda unido a **donde tocó** (no a la superficie: si no, nace ya cargada). Es una
  restricción con compliancia, así que su fuerza es λ / h² en newtons.
- **Resistencia**: tack × área del punto, y crece con el tiempo de contacto: empieza en un 15 % y se acerca al total con
  una constante de cura.
- **Qué rompe**: solo la tensión, la parte de la fuerza que separa la tela de la bola. Si la parte lateral supera la
  resistencia, el anclaje resbala por la bola en vez de romperse. Así, al apretar, la tela se desliza sin despegarse.
- Un punto que se ha soltado no vuelve a pegarse hasta que se aleja (regla del TFG, para que no parpadee).

## La prueba de despegue

La bola aprieta, espera y se retira en línea recta mientras se dibuja la fuerza contra lo que se ha retirado: primero empuja
(negativa), pasa por cero y sube hasta que el borde cede; entonces el resto se suelta en cascada y la fuerza cae de golpe.

## Lo que se midió (pruebas)

| Medida | Resultado |
|---|---|
| Orden de rotura por fuerza | El primer quinto a 0,22 m del eje, el último a 0,07 m: del borde hacia dentro |
| Orden de rotura por estiramiento (TFG) | Al revés: el centro primero (0,08 m) y el borde al final (0,27 m) |
| Cola lenta (3 s): toque frente a apretón de 2 s | 42 N frente a 58 N |
| Fuerza máxima con 8, 16 y 32 subpasos | 99, 81 y 75 N: converge; 16 por defecto |

Dos ideas que tenía antes de medir y que resultaron falsas: que la regla de estiramiento soltaba todo a la vez (en realidad
reparte más en el tiempo, porque la fuerza hace caer el resto en cascada), y que la fuerza no dependería de los subpasos (con
una sola pasada por subpaso, la tela es algo más blanda de lo pedido hasta que hay bastantes).

## Controles

| Tecla | Acción |
|---|---|
| 1 / 2 / 3 | Prueba de despegue / arrastrar / libre |
| Arrastrar izquierdo, Q, E | En libre: mover la bola, meterla y sacarla |
| X | Soltar todas las uniones |
| Derecho / central / rueda | Girar, desplazar, acercar |
| Espacio / R | Pausa / reiniciar |

## Referencias

- Miguel Rodríguez Gallego, *Telas elásticas dinámicas con propiedades adhesivas* (TFG, UDIT, 2025).
- Macklin, Müller y Chentanez, "XPBD" (2016).
- Kendall, "Thin-film peeling: the elastic term", *J. Phys. D* 8 (1975): por qué el despegue avanza desde el borde.
