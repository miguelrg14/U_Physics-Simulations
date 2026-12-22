# 13 · Vehículo

Escena `VE_Vehicle` · código en `Project/Assets/13_Vehicle`.

Un coche con cuatro ruedas de verdad: ninguna regla dice que cabecee, que subvire o que haga un trompo. Todo sale de la
fuerza en los cuatro contactos.

## El neumático (`Tyre`)

- La goma **siempre desliza un poco para empujar**. Lo que da depende del deslizamiento: sube hasta un 13 % y luego baja.
  Es la fórmula mágica de Pacejka: `sin(C·atan(Bx − E(Bx − atan(Bx))))`.
- **A lo largo y a lo ancho comparten el mismo agarre.** Si frena a tope no le queda para girar. Es el círculo blanco de la vista *Forces*.
- **El doble de carga no da el doble de agarre.** Por eso un coche que se apoya en dos ruedas agarra menos en total.
- **Longitud de relajación**: la fuerza no llega de golpe, sino al rodar unos 25 cm. Además resuelve el problema de siempre a
  velocidad cero (dividir entre la velocidad): parado, la misma ecuación es un muelle y lo sujeta en cuesta.

## El coche (`Car`)

- **Muelles** definidos por su frecuencia (Hz), no por su rigidez, y barras estabilizadoras que reparten el balanceo.
- **Rueda**: gira con lo que queda entre el motor, el freno y el suelo. Por eso puede patinar o bloquearse.
- **Diferencial** abierto, limitado o bloqueado. **Ackermann** en las delanteras.
- **ABS**: mira la velocidad de la rueda, no la fuerza. Mirando el deslizamiento ya relajado llegaba tarde y oscilaba (46 m en lugar de 36).
- 960 pasos por segundo. Un coche cuesta unos 0,02 ms por fotograma en .NET.

## La trazada (`Circuit`)

1. Cada punto se mueve a lo ancho de la pista hasta que la línea se dobla lo menos posible. Primero a zancadas de 20 m, y al final de 2,5 m.
2. La velocidad sale de la curva: `v = √(µg/κ)`.
3. Una pasada hacia atrás para poder frenar y otra hacia delante para poder acelerar. El agarre que gasta la curva no está para eso.

## El piloto (`Driver`)

Mira un punto de la línea más adelante y toma el círculo que pasa por él. Con tracción trasera se salía. Lo arregló una regla:
**no girar las ruedas más de lo que más agarra**, contado desde hacia donde va el coche. Esa misma regla hace el contravolante.

## Medidas

| | |
|---|---|
| Suspensión pedida a 1,8 Hz | rebota a 1,800 Hz |
| Peso que pasa delante al frenar | 1751 N; la estática dice 1812 N |
| De 100 a 0, seco | 36,2 m con ABS y 45,1 m sin él (v²/2µg: 37,5 m; las alas ayudan) |
| De 100 a 0, mojado | 80,1 m con ABS y 103,7 m sin él |
| De 0 a 100 | 7,6 s delantera, 5,8 s trasera, 5,5 s total |
| Vuelta por la trazada | 55,4 s (el ideal calculado es 56,2 s, algo prudente) |
| Vuelta por el centro | 61,9 s |

## Qué queda por hacer

- Temperatura y desgaste de la goma.
- Choques entre coches y con los árboles.
- Caída y convergencia de las ruedas.

## Referencias

- H. Pacejka, *Tyre and Vehicle Dynamics*, 2012.
- J. Bernard, C. Clover, *Tire Modeling for Low-Speed and High-Speed Calculations*, SAE, 1995.
