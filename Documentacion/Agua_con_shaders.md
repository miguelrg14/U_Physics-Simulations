# Agua con shaders: de las bolitas a la superficie

Demos `FL_Fluid3D` (07), `FL_FluidPlanet` (09) y `FL_Fluid2D` (06). En el panel, **View** (tecla **V**) enseña
cada paso por separado. Código: [`WaterRenderer.cs`](../Project/Assets/07_Fluid3D/Scripts/WaterRenderer.cs),
[`PhysicsSim-WaterSplat.hlsl`](../Project/Assets/07_Fluid3D/Resources/PhysicsSim-WaterSplat.hlsl) y
[`PhysicsSim-Water.shader`](../Project/Assets/07_Fluid3D/Resources/PhysicsSim-Water.shader).

## Por qué se ven bolitas

La simulación solo sabe de puntos. Si cada punto se dibuja como una esfera con su propia luz, cada una tiene
su lado claro, su lado oscuro y su brillo. El ojo lee la forma por la luz, así que ve miles de bolas.

El agua es una sola superficie: la luz cambia suavemente de un punto a otro, se ve lo que hay detrás (doblado y
teñido) y refleja el cielo.

Se podría construir una malla alrededor de las partículas cada frame (*marching cubes*), pero cuesta mucho. La
alternativa es **renderizado de fluidos en espacio de pantalla** (van der Laan, Green y Sainz, 2009): no se
reconstruye el agua en 3D, solo **la parte que ve la cámara**, trabajando con imágenes.

El plan:

1. Dibujar lo que hay detrás del agua (suelo, planeta, cielo) en una textura.
2. Dibujar las partículas guardando solo **a qué distancia están** (profundidad).
3. **Suavizar** esa imagen de distancias.
4. Sacar **normales** de ella.
5. Sumar **cuánta agua atraviesa cada rayo** (grosor).
6. Juntar todo y **sombrear**.

En Unity: un `CommandBuffer` que se ejecuta en `RenderPipelineManager.beginCameraRendering` dibuja en
`RenderTexture` propias, y al final un triángulo que tapa la pantalla pone el resultado en la cámara. No hace
falta tocar el renderer de URP, así que funciona igual en PC y en web.

## Paso 0: las partículas

![Partículas como esferas](../docs/media/water_step_1_particles.png)

Cada partícula es un cuadrado que mira a la cámara (*billboard*). El fragment shader recorta un círculo y
finge la esfera. Eso se llama **impostor**: 4 vértices en lugar de una malla.

## Paso 1: profundidad

![Profundidad](../docs/media/water_step_2_depth.png)

Se dibujan los mismos cuadrados, pero el color es la distancia al punto de la esfera que ve el píxel. Más claro
es más cerca, y las líneas de nivel dejan ver los bultos. El test de profundidad de la GPU deja el más cercano.

```hlsl
dir = normalize(i.viewPos);                      // el rayo del píxel, en espacio de cámara
float b = dot(dir, i.center);
float h = b * b - dot(i.center, i.center) + r * r;
clip(h);                                         // h < 0: el rayo no toca la esfera
float tIn = b - sqrt(h), tOut = b + sqrt(h);     // entra y sale
```

En palabras: es la ecuación de "¿a qué distancia `t` el punto `t·dir` está a distancia `r` del centro?". Es de
segundo grado; `tIn` es la primera solución (la cara que se ve) y `tOut` la segunda.

Con el rayo en la mano sale gratis el **contacto con el recipiente**: se recorta `[tIn, tOut]` contra las
paredes del tanque y contra la distancia de la escena. Así el agua queda plana contra el cristal y no asoma por
debajo del suelo ni del planeta.

Además se escribe `SV_Depth` para que el test de profundidad compare la superficie de la esfera y no el
cuadrado.

Dos trucos para que la superficie cierre:

- el radio es `0,95 × separación`, bastante mayor que el de las bolitas (`0,6`);
- una partícula con poca densidad alrededor (una gota suelta) se dibuja **más pequeña**, para que las gotas
  parezcan gotas y no canicas. Sobre el planeta se encoge menos, y la que va rápida y suelta se dibuja
  **estirada en la dirección de su velocidad** (un elipsoide): así un chorro fino no parece un collar de cuentas.

La textura es de un canal en coma flotante (`RFloat`, o `RHalf` si no la hay). Se guarda la distancia **menos
la distancia al centro de la escena**: los números quedan pequeños y en media precisión sobran decimales.

## Paso 2: suavizar sin romper los bordes

![Profundidad suavizada](../docs/media/water_step_3_smoothed.png)

Un desenfoque normal mezclaría una gota con la pared del fondo y redondearía todo. El **filtro de rango
estrecho** (Truong y Yuksel, 2018) solo mezcla distancias parecidas:

```hlsl
if (a < z - _Delta || b < z - _Delta) continue;  // una está mucho más cerca: es otra superficie
if (a > z + _Delta) a = z + _Mu;                 // mucho más lejos: cuenta como "un poco más lejos"
if (b > z + _Delta) b = z + _Mu;
float x = j * stride / pixels, w = exp(-x * x * 2.5);
sum += (a + b) * w;
```

En palabras: se miran los vecinos **de dos en dos**, uno a cada lado (`a` y `b`), con un peso gaussiano
(más peso cuanto más cerca). Ir por parejas hace que un plano inclinado siga siendo exactamente el mismo
plano (hay un test). Lo que está fuera del rango `_Delta` se descarta o se acerca a `_Mu`, así un escalón sigue
siendo un escalón (otro test).

El radio se da **en unidades del mundo** y se convierte a píxeles según la distancia, para que el agua lejana y
la cercana se vean igual:

```hlsl
float pixels = min(_FilterRadius * _PixelsPerUnit / z, 2.0 * _Taps);   // _PixelsPerUnit = alto / (2 tan(fov/2))
```

Un filtro 2D de radio 10 cuesta 441 lecturas por píxel. Se hace **separable**: primero en horizontal y luego en
vertical (42 lecturas). No es exacto en un filtro con bordes y deja rayas finas, que quita una pasada final
pequeña de 5×5. Nunca se salta más de un píxel de cada dos (saltar más deja arañazos verticales).

## Paso 3: normales

![Normales](../docs/media/water_step_4_normals.png)

Para iluminar hace falta saber hacia dónde mira la superficie. Con la distancia y el píxel se reconstruye el
punto 3D; con el punto del vecino de la derecha y del de arriba salen dos vectores sobre la superficie, y su
producto vectorial es la normal. El color es la dirección (rojo: derecha, verde: arriba, azul: hacia ti).

```hlsl
float3 dx = abs(right - z) < abs(z - left) ? ViewPoint(uv + tx, right) - here : here - ViewPoint(uv - tx, left);
float3 dy = abs(up - z)    < abs(z - down) ? ViewPoint(uv + ty, up)    - here : here - ViewPoint(uv - ty, down);
return float4(normalize(cross(dx, dy)) * 0.5 + 0.5, 1);
```

El detalle importante: en cada eje se elige **el vecino que difiere menos**. En el borde de una ola, uno de los
dos vecinos pertenece a lo que hay detrás y daría una normal tumbada.

## Paso 4: grosor

![Grosor](../docs/media/water_step_5_thickness.png)

Otra pasada con las mismas partículas, sin test de profundidad y con mezcla aditiva (`Blend One One`): cada
esfera suma el trozo de rayo que tiene dentro (`tOut − tIn`).

Como las esferas se solapan, la suma cuenta agua de más. Se corrige para que cada partícula aporte el volumen
que representa (`separación³`):

```
factor = separación³ / (4/3 π r³)
```

Hay un test: la suma del grosor de una esfera por el área de cada píxel da ese volumen. Se calcula a un cuarto
de la resolución y se desenfoca, porque es una magnitud suave. En el canal verde va el grosor multiplicado por
la **espuma** de cada partícula, que solo sale donde el agua se rompe: en el motor de CPU, donde las vecinas se
mueven **distinto** unas de otras (un chorro que cae se mueve a una y sigue transparente); en compute, donde la
partícula va rápida y a medio rodear.

En el azul va la rapidez, que aviva los rizos. La media precisión es a propósito: mezclar sumando en texturas de 32 bits necesita en WebGL 2 una
extensión (`EXT_float_blend`) que no todos tienen.

## Paso 5: sombrear

![Agua](../docs/media/water_step_6_water.png)

**Refracción.** Se lee la escena de detrás en un píxel desplazado según la normal, más cuanta más agua hay.
Si el píxel leído está **delante** del agua, no vale y se usa el original.

```hlsl
float2 moved = uv - slope.xy * min(thick.r, 0.8) * 0.035;   // slope: la normal promediada entre varios píxeles, para que las líneas no tiemblen
```

**Absorción (Beer-Lambert).** La luz que sobrevive cae exponencialmente con el camino recorrido, y el rojo cae
antes. Por eso poca agua es casi transparente y mucha es azul verdosa.

```hlsl
float3 through = exp(-thick.r * _Absorption * float3(2.4, 0.65, 0.42));   // rojo, verde, azul
float3 water = behind * through + body * (1 - through.g);
```

Lo que no llega desde detrás se sustituye por el color propio del agua (luz dispersada dentro).

**Fresnel (aproximación de Schlick).** Mirando de frente el agua real refleja un 2 %; en ángulo rasante, casi
todo. Es lo que más "vende" que es agua. En el tanque se exagera un poco (6 % y exponente 3), porque un agua
quieta vista desde arriba casi no reflejaría nada.

```hlsl
float fresnel = 0.06 + 0.94 * pow(1 - saturate(dot(rizada, v)), 3);
water = lerp(water, Sky(reflect(-v, rizada), up), fresnel);
```

**Algo que reflejar.** Un cielo liso reflejado no se nota: el cielo que ve el agua tiene una banda clara sobre
el horizonte y ventanas altas. **Rizos:** a la normal (solo para reflejar) se le suman tres trenes de ondas
cruzados, torcidos con ruido, más fuertes donde el agua corre.

**Sol.** `pow(dot(r, sol), 250)`: el reflejo del rayo apunta casi al sol. El exponente alto hace el punto
pequeño y duro, como en el agua.

**Espuma.** `verde / rojo` del grosor da qué parte del agua del rayo está rompiendo. Se multiplica por un ruido
fijo al mundo para que sea granulada y se mezcla con blanco. Los chorros finos nunca salen blancos.

**Bordes.** El borde fino se desvanece con el grosor (`saturate(thick.r / 0.03)`) y el contorno se suaviza con
la **cobertura**: cuántas de las cuatro distancias que rodean al píxel son agua. Así no se ven escalones aunque
la profundidad vaya a menor resolución. Donde una capa de agua tapa a otra, se rebaja el Fresnel para que el
escalón entre las dos no brille como un espejo.

**Contra el cristal.** Donde el agua toca una pared del tanque no hay aire: no se refleja el cielo (el reflejo
del cristal se pinta aparte) y la refracción no desplaza la lectura, que si no saltaría al otro lado de la pared.

El **tanque** no es geometría: en la misma pasada se cruza el rayo con la caja y se pintan las aristas y el
reflejo del cristal. El suelo de azulejos también se calcula por píxel; las cáusticas son un truco (dos ruidos
animados donde hay agua encima, con una textura de 128×64 que mira desde arriba), no un cálculo de luz.

## En 2D (demo 06)

En 2D no hay profundidad, pero la idea es la misma con un **campo** (recortado al tanque): cada partícula suma una mancha suave
`(1 − r²)³`, se desenfoca, y donde la suma pasa de `0,3` hay agua. La pendiente del campo hace de normal, y un
desenfoque mucho más ancho dice cuánto "dentro" está un punto (hace de grosor y, por su pendiente suave, dobla
las líneas del fondo sin temblor). La espuma nace donde las vecinas **chocan** (deslizar junto a una pared o el suelo no cuenta), dura un segundo y
medio y se pinta como vetas y burbujas que dejan ver el agua.

## Qué hace cada control

| Control | Efecto |
|---|---|
| Smoothing | Radio del suavizado en el mundo. A 0 se ven los bultos; muy alto se pierden olas y gotas |
| Absorption | Cuánto tiñe el agua. A 0 es cristal; a 3, tinta |
| Light quality | 60 % de resolución interna, una iteración del filtro en lugar de dos, MSAA del planeta a 2× en lugar de 4×. Activo solo en gráficas Intel integradas y en web |

Por línea de comandos: `-waterView Normals`, `-waterQuality light|full`, `-fluidEngine cpu`.

## Fallos típicos y cómo verlos

| Se ve | Vista donde mirar | Causa |
|---|---|---|
| Gelatina o plástico | Smoothed | Suavizado excesivo, o falta de reflejo y de Fresnel |
| Sigue granulado, como arena | Normals | Poco suavizado o radio de partícula demasiado pequeño |
| Halos en los bordes | Smoothed | `_Delta` demasiado grande: mezcla superficies distintas |
| Escalones o bandas | Normals | Profundidad con poca precisión, o filtro leído con interpolación lineal |
| Todo del revés | cualquiera | El eje `y` de las texturas cambia entre Direct3D y OpenGL (`_ProjectionParams.x`) |
| El agua atraviesa el suelo | Depth | No se recorta el rayo contra la escena |
| Agua negra o blanca lisa | Thickness | La mezcla aditiva no funciona con ese formato |

## Cuánto cuesta

Depende de los **píxeles**, casi nada del número de partículas. Las pasadas, por píxel cubierto de agua:
suavizado 30 a 80 lecturas, normales 5, sombreado 6. Por eso la calidad ligera baja la resolución del suavizado
antes que ninguna otra cosa. Las medidas de cada motor y vista en una Intel UHD están en la tabla del
[documento de la demo 07](07_Fluid3D.md#coste-del-agua).

## Para practicar

1. Pon `_Delta` enorme en `WaterRenderer.SetFilter` y mira la vista Smoothed: acabas de hacer un desenfoque
   normal.
2. Cambia los tres números de la absorción para hacer lava, leche o un refresco.
3. Sube el `0.02` del Fresnel a `0.5` y mira por qué parece mercurio.
4. Quita el "vecino que difiere menos" en las normales (usa siempre el de la derecha) y busca los bordes.
5. Añade aberración cromática: lee la refracción con un desplazamiento distinto para rojo, verde y azul.
6. Difícil: estira cada impostor según la velocidad de su partícula, o mejor según sus vecinas (kernels
   anisótropos de Yu y Turk, 2013).

## Fuentes

- W. van der Laan, S. Green, M. Sainz, *Screen Space Fluid Rendering with Curvature Flow*, I3D 2009.
- S. Green, *Screen Space Fluid Rendering for Games*, GDC 2010.
- N. Truong, C. Yuksel, *A Narrow-Range Filter for Screen-Space Fluid Rendering*, I3D 2018.
- J. Yu, G. Turk, *Reconstructing Surfaces of Particle-Based Fluids Using Anisotropic Kernels*, 2013.
- C. Schlick, *An Inexpensive BRDF Model for Physically-based Rendering*, 1994.
