# 14 · Muñeco articulado

Escena `RD_Ragdoll` · código en `Project/Assets/14_Ragdoll`.

Trece piezas y doce articulaciones que se tienen en pie **solo con el par de sus articulaciones**. Los contactos los resuelve el
motor de la demo 12; aquí se le añaden las uniones (`IJoint`, en `World`).

## La articulación (`Joint`)

- **Rótula**: tres ecuaciones resueltas a la vez, como un muelle muy duro y amortiguado.
- **Topes** sobre el vector de rotación, uno por eje. Una rodilla es una rótula con dos ejes bloqueados. La relación entre el
  giro y ese vector es la exacta (la inversa del jacobiano), porque con ángulos grandes la aproximada se pasa del tope.
- **Músculo**: un muelle hacia una postura, con un par máximo. Se calcula con la velocidad del final del paso, así que no
  explota por rígido que sea.

## El equilibrio (`Doll.Balance`)

1. **Punto de captura**: `ξ = c + v/ω`, con `ω = √(g/h)`. Es donde acabaría parado el peso.
2. **Dentro de los pies**: la presión se pone más allá del punto, para devolverlo. La fuerza que hace falta sale del péndulo
   invertido, `F = mω²(c − p)`, y cada articulación de la pierna hace el par `(p − j) × F`.
3. **Fuera de los pies**: ninguna presión sirve. El punto se aleja como `e^{ωt}`, así que se sabe dónde estará cuando el pie
   llegue, y ahí se pone.
4. **Andar** es lo mismo dejando el punto un poco por delante a propósito. Al acabar cada paso corrige lo que le faltó de velocidad.

En el tren, abajo no está justo abajo: el muñeco lo nota con 0,15 s de retraso y se inclina.

## Caer y levantarse

Cuando ya está perdido estira los brazos, mete la barbilla y dobla las rodillas. **Levantarse solo no sabe**: lo coge una grúa por
la espalda. Es la única fuerza que viene de fuera, y se dibuja.

## Medidas

| | |
|---|---|
| Empujón que aguanta por detrás, sin fallar ninguno menor | 80 kg·m/s (unos 1,1 m/s) |
| Empujón que aguanta de lado | 40 o 50 kg·m/s, según el lado |
| Paso pedido de 0,4 · 0,8 · 1,0 m/s | 0,40 · 0,78 · 0,97 m/s |
| Un minuto en círculo a 0,8 m/s | 0 caídas; a 1,0 m/s, 6 |
| Vagón a 1,2 m/s², un minuto | 2 caídas dando pasos, 10 con los pies quietos |
| Golpe en la cabeza, hacia atrás | 5,7 m/s sin fuerzas y 2,7 m/s cubriéndose |
| Golpe en la cabeza, hacia delante | 6,4 m/s y 4,8 m/s |
| Un paso de simulación | unos 0,5 ms en .NET; 120 por segundo |

De lado, cubrirse no ayuda: sin fuerzas se dobla sobre sí mismo y la cabeza llega más despacio.

## Qué queda por hacer

- Levantarse sin ayuda.
- Correr y subir escalones: el suelo que conoce es plano.
- Cruzar las piernas en los empujones de lado.

## Referencias

- J. Pratt et al., *Capture Point: A Step toward Humanoid Push Recovery*, 2006.
- K. Yin, K. Loken, M. van de Panne, *SIMBICON: Simple Biped Locomotion Control*, SIGGRAPH, 2007.
- S. Coros, P. Beaudoin, M. van de Panne, *Generalized Biped Walking Control*, SIGGRAPH, 2010.
