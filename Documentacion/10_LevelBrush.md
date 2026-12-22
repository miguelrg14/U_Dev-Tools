# 10 · Pincel de nivel

Escena `LB_LevelBrush` · código en `Project/Assets/10_LevelBrush`.

## Qué es

La herramienta con la que se viste un nivel: pintar árboles, rocas y arbustos sobre un terreno con un pincel, en vez de
colocarlos uno a uno. Cada tipo tiene sus reglas: separación, pendiente máxima, rango de alturas, escala y si se inclina con
el suelo. Es lo que hacen las herramientas de *scatter* de Unity o Unreal.

## Cómo coloca (`Placement.cs`)

Cada pincelada lanza dardos al azar dentro del círculo (con raíz cuadrada en el radio para que el centro no reciba más) y
se queda con los que pasan las reglas y están lo bastante lejos de todo lo que ya hay: **muestreo de Poisson por rechazo**.
La distancia mínima entre dos cosas es la media de sus separaciones, así un arbusto puede estar más cerca de una roca que
de un árbol. Las búsquedas de vecinos van por una **rejilla hash** del plano, y el alcance se calcula en cada consulta
porque las separaciones se pueden cambiar mientras se pinta.

Pintar varias veces el mismo sitio rellena huecos y luego se para. Medido con arbustos de 1,1 m en un círculo de 6 m:
46, 55, 60, 62, 64… y 69 después de 30 pinceladas, por debajo del límite del empaquetado hexagonal.

El panel dice **por qué** se rechazaron los dardos de la última pincelada (fuera, pendiente, altura, separación) y el suelo se
tiñe de rojo donde el tipo elegido no puede ir, siguiendo los deslizadores.

Cada trazo (de pulsar a soltar) guarda lo que añadió y lo que quitó: deshacer y rehacer reconstruyen la lista y la rejilla.
Borrar quita lo que cae dentro del pincel, de todos los tipos o (con Alt) solo del elegido.

## Terreno (`Terrain.cs`)

Alturas en una rejilla de 129 × 129 sobre 64 m, leídas con interpolación bilineal, normales por diferencias centrales y
pendiente en grados. El pincel sigue al ratón con un rayo que avanza por el terreno y afina con bisección.

## Lo que encontraron las pruebas

- **El rayo atravesaba crestas.** Avanzando medio lado de celda por paso, un rayo podía pasar por encima de una cresta
  fina entre dos pasos y "chocar" más allá. La prueba comprueba que ningún punto del camino queda bajo el suelo; ahora el
  paso es una vigésima de celda.
- Una prueba mía mal planteada: comparaba el signo de la normal con la pendiente medida a ±1 cm, pero en las esquinas de la
  interpolación bilineal la pendiente local y la de la celda pueden tener signos distintos. Ahora mide con la misma base.
- **Nada se veía.** Las instancias se dibujaban con `RenderMeshInstanced`, pero la build quitaba la variante del shader con
  instanciado (ningún material del proyecto la usa). En vez de depender de eso, cada tipo se junta en una sola malla
  cuando cambia: un draw por tipo, también en WebGL.

Otras: con 300 trazos al azar (más de 500 cosas) ningún par está más cerca de lo permitido, comprobado contra todos los
pares; todo cumple sus reglas y está apoyado en el suelo; borrar quita exactamente lo que hay dentro; 25 trazos se
deshacen y rehacen pasando por los mismos estados; las mismas pinceladas dan el mismo nivel; la rejilla encuentra lo mismo
que buscar en todos; con 1 500 cosas una pincelada de 8 m tarda **0,7 ms**.

## Controles

| Acción | Cómo |
|---|---|
| Pintar / borrar | Arrastrar con el botón izquierdo / con Mayúsculas o en modo borrar (E) |
| Tipo | 1, 2, 3 |
| Tamaño del pincel | [ y ] |
| Deshacer / rehacer | Ctrl+Z / Ctrl+Y |
| Cámara | Derecho: girar · central: desplazar · rueda: acercar |

## Pendiente

- Capas: que los arbustos prefieran el borde de los bosques (densidad según la distancia a otro tipo).
- Guardar el resultado como prefabs en una escena desde el editor.
