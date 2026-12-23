# 15 · Barcos

Escena `AF_Afloat` · código en `Project/Assets/15_Afloat`.

Cada casco es una malla cerrada. A nadie se le dice que flote: la presión del agua sobre los triángulos mojados da el empuje, el
asiento, el balance, el vuelco y el hundimiento.

## La presión (`Hydro`)

En cada paso, las olas cortan la malla y se integra la presión `p = ρ g h` de forma exacta en cada trozo mojado, con su momento. Se
suman el rozamiento (línea ITTC-1957), la resistencia de forma y el golpe de los paneles al caer al agua. La masa añadida es constante
y va en los ejes del barco.

| Comprobación | Medido | Teoría |
|---|---|---|
| Calado de una caja de densidad 0,6 | 0,6000 m | 0,6 m |
| Altura metacéntrica de la caja | 0,5168 m | 0,5167 m (I/V − BG) |
| Brazo adrizante, de 5° a 85° | error menor de 1 mm | corte exacto de la sección |
| Periodo de balance | 2,196 s | 2,198 s |
| Tronco cuadrado, densidad 0,15 · 0,23 · 0,5 | 0,00° · 19,49° · 45,00° | iguales |

El último caso es bonito: el mismo tronco flota plano, torcido o de canto según lo que pese su madera.

## Las olas (`Sea`)

Suma de olas trocoidales. El agua se mueve también de lado, así que para saber la altura en un punto hay que deshacer ese movimiento.
Sin hacerlo el error llega a 70 cm; haciéndolo se queda en 0,02 mm.

## Estabilidad

Al escorar, el centro del agua desplazada se va al lado bajo. Mientras quede más allá del peso, el barco vuelve. La curva verde es
el brazo calculado cortando el casco; la amarilla, la fórmula de libro `GM sen φ`, que solo vale con ángulos pequeños.

## La vela

Vela y quilla son alas: sustentación y resistencia según el ángulo con el viento aparente o con el agua. De cara al viento el bote
retrocede 19,8 m en 30 s. Dando bordos, el piloto gana 60 m a barlovento en ese tiempo.

## Inundación

El agua entra con la ley del orificio, `Q = 0,6 a √(2 g Δh)`. Un tanque de prueba tarda 24,96 s en llenarse, lo mismo que dice la
fórmula. El agua de dentro se queda a nivel y corre al lado bajo, y por eso quita estabilidad.

Con el mismo agujero, el carguero con cuatro bodegas separadas embarca 31 t y flota; con una sola bodega embarca 142 t y se hunde.

## Lo que no hace

- El amortiguamiento del balance está ajustado a mano, no calculado.
- La estela se dibuja, pero no empuja a los barcos.
- Las bodegas inundadas son cerradas: no hay aire atrapado ni agua que pase por encima de los mamparos.

## Para hacer imágenes

`-afScene 0-4 -afTime S -afForces -afHelm -afShape 0-4 -afHeel GRADOS -afRelease -afCrates N -afHoles MÁSCARA -afNoBulkheads -afClosed -afYaw -afPitch -afFar`
