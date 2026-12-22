# 12 · Colisión 3D

Escena `CO_Collision3D` · código en `Project/Assets/12_Collision3D`.

La demo 03 resuelve cuerpos rígidos en 2D con SAT. Esta es la versión 3D, con otro algoritmo para encontrar el contacto.

## Los sólidos (`Shape`)

Todo es la envolvente convexa de unos puntos, hinchada con un radio. Una bola es un punto y una cápsula son dos.

- **Envolvente**: los puntos entran uno a uno. Las caras que ve el nuevo se quitan y se cambian por un cono hasta su borde.
- **Caras de verdad**: los triángulos del mismo plano se juntan. Un dodecaedro acaba con 12 pentágonos, no con 36 triángulos.
- **Masa**: volumen, centro e inercia salen de sumar tetraedros. Luego se gira el sólido hasta sus ejes principales (Jacobi),
  y así la inercia son tres números.

## GJK

Dos convexos se tocan si su diferencia (todos los puntos de uno menos todos los del otro) contiene el origen. GJK nunca
construye esa figura: le pide su punto más lejano en una dirección y avanza hacia el origen con cuatro puntos como mucho.
La vista *Inside GJK* lo enseña paso a paso.

La normal del paso anterior es un buen comienzo, y ahorra pasos.

## EPA

Si el origen está dentro, falta saber por dónde se sale antes. EPA parte del tetraedro de GJK y lo hace crecer hacia fuera
por su cara más cercana, hasta que ya no crece.

## Lo que encontró la fuerza bruta

Las escenas parecían ir bien. Al comparar con todas las caras y todos los pares de aristas, 152 de 400.000 pares salían mal:

1. **Caras degeneradas.** Si el punto nuevo está en la recta de una arista, la cara nueva no tiene área ni normal, y ya nadie
   la quitaba: el politopo quedaba abierto. Ahora el agujero crece de vecina en vecina e incluye las que están en el mismo plano.
2. **Casi en contacto.** La normal salía de restar los dos puntos más cercanos, y a 0,1 mm esa resta es todo redondeo. Ahora
   sale del punto más cercano al origen, calculado con el plano de la cara y con productos en `double`.

Ahora salen bien los 400.000.

## El contacto (`Manifold`)

Con la normal se busca la cara de cada sólido que mejor la sigue. La del otro se recorta contra los lados de la primera y se
quedan cuatro puntos: el más hondo, el más lejano a él y los más alejados a cada lado. Si ninguna cara sigue la normal, es
arista contra arista y basta un punto.

## El solver (`World`)

- El contacto se busca una vez por paso, y se resuelve en 4 subpasos.
- En cada uno, primero como un muelle blando y muy amortiguado, y luego otra vez sin él: separar cuerpos no da velocidad.
- Cada punto empieza con el empuje del paso anterior.
- El rozamiento tiene un solo límite para sus dos direcciones.
- **Islas**: los cuerpos que se tocan forman un grupo, que se duerme si está quieto medio segundo.
- **Árbol de cajas** nuevo en cada paso para no preguntar a todos.

## El libro que se da la vuelta

Sin fuerzas se conserva el momento angular, no el giro. Por eso el paso de tiempo guarda el primero y saca de él el segundo.
Los ejes de mayor y menor inercia son estables y el del medio no: el libro azul se da la vuelta una y otra vez (Dzhanibekov).

## Medidas

| | |
|---|---|
| Pasos de GJK por par | unos 4 |
| Pasos de EPA | 6,3 de media |
| Profundidad contra fuerza bruta | error menor de 0,02 mm en sólidos de 1 m |
| Arco de 15 piedras | aguanta con rozamiento 0,4 y cae con 0,3 |
| Bote con e = 0,8 | vuelve al 63 % de la altura (e² = 64 %) |
| Energía del libro azul en 60 s | +0,6 % |
| Montón de 192 sólidos, despierto | unos 11 ms por paso en el player de Windows |

## Qué queda por hacer

- Articulaciones y motores.
- Detección continua: una bola a más de 40 m/s puede atravesar un ladrillo.
- Sólidos hechos de varias piezas convexas.

## Referencias

- E. Gilbert, D. Johnson, S. Keerthi, *A fast procedure for computing the distance between complex objects in three-dimensional space*, 1988.
- G. van den Bergen, *Proximity Queries and Penetration Depth Computation on 3D Game Objects*, GDC 2001.
- E. Catto, *Solver2D*, 2024.
