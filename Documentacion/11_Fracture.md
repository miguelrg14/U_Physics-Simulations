# 11 · Fractura

Escena `FR_Fracture` · código en `Project/Assets/11_Fracture`.

## Idea

Un sólido frágil se divide en granos rígidos. Los lados que comparten dos granos son elásticos: es una red de
cuerpos rígidos y muelles (*rigid-body-spring network*, Kawai 1978). Cada lado soporta una fuerza y un momento, así
que tiene una tensión en pascales que se puede comparar con la que aguanta el material.

Nadie dibuja la grieta. Cuando un lado rompe, su carga pasa a los vecinos, que pueden pasar entonces de su límite.

## Los granos

Son celdas de Voronoi. Cada semilla cercana al borde se refleja al otro lado. La mediatriz entre un punto y su reflejo
es el propio espejo, así que las celdas acaban justo en el borde y no hace falta recortarlas. Con el arco del puente
se refleja en la circunferencia; ahí el borde es aproximado, porque el lado de una celda es recto.

## Un lado

Con `k = E / h` (`h`, distancia entre centros), `L` el largo del lado, `d` la separación en su centro y `θ` el giro
relativo:

- fuerza: `F = k L d`
- momento: `M = k L³/12 · θ`
- tensión en el extremo peor: `σ = k d·n + k |θ| L / 2`

Rompe si `σ` pasa de la resistencia, o si el cortante pasa del doble de ella más el rozamiento por compresión.
Cada lado tiene su propia resistencia (± 40 %). Sin esa variación, las grietas salen demasiado limpias.

## Comprobaciones

| Qué | Teoría | Medido |
|---|---|---|
| Flecha de una viga de 2 m por su peso | 17,5 mm | 17,0-17,6 mm |
| Flecha de una de 3 m | 85,4 mm | 80,9-83,1 mm |
| Tensión en la raíz, 3 m | 0,88 MPa | 0,70-0,93 MPa según los granos |
| Velocidad de un golpe | √(E/ρ) = 200 m/s | a menos de un 10 % |

Placa con un corte, resistencia 1 MPa ± 40 %, media de 3 semillas:

| Corte | 0 | 0,2 m | 0,4 m | 0,8 m | 1,2 m |
|---|---|---|---|---|---|
| Rompe a | 0,62 MPa | 0,40 | 0,34 | 0,24 | 0,23 |

El corte de 0,2 m quita un 7 % del ancho y un 35 % de la resistencia: la tensión se junta en la punta.

## El paso de tiempo

La integración es explícita, así que el grano más rígido para su masa marca el paso. Unos pocos granos diminutos
frenaban a todos. Se hacen algo más pesados hasta igualar el ritmo de los normales: suma alrededor de un 0,1 % de masa
y el paso crece cerca de un 35-50 %.

Aun así el material es unas 400 veces más blando que el hormigón. Con la rigidez real harían falta pasos 20 veces
menores.

## Contactos

Solo se miran granos de piezas distintas (las piezas salen de un *union-find* sobre los lados que quedan). Cada esquina
que entra en otro grano se empuja hacia fuera por el lado más cercano, con un muelle, amortiguación que nunca tira y
rozamiento. Se evalúan cada 4 pasos y cuentan por los 4.

## Los colores

Un modelo transparente entre filtros polarizados se ve oscuro cuando la diferencia de tensiones principales retrasa
la luz un número entero de ondas. Cada color tiene su longitud de onda, y de ahí las bandas. La tensión media de cada
grano sale de sus fuerzas: `σ = Σ r ⊗ f / A`.

## Qué queda por hacer

- Que los granos se puedan partir.
- Energía de fractura: ahora un lado pasa de aguantar todo a nada.
- Llevarlo a 3D.
