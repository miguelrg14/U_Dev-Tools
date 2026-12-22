# 09 · Editor de grafos

Escena `GE_GraphEditor` · código en `Project/Assets/09_GraphEditor`.

## Qué es

Un editor de nodos escrito desde cero, como Shader Graph o los nodos de Blender, que genera una textura: cada nodo es una
operación (coordenadas, ruido, seno, distancia, mezclas, degradados) y la salida es el color de cada píxel. Es el tipo de
herramienta que se le pide a un programador de herramientas para que diseño o arte monten lógica sin código.

## Modelo (`Graph.cs`)

- Nodos con entradas tipadas (número o color) y una salida; aristas de una salida a **una** entrada (conectar a una entrada
  ocupada sustituye la arista).
- **Nunca hay ciclos**: una arista de A a B se rechaza si ya se puede llegar de B a A.
- **Tipos**: un color no entra en un número. `Add`, `Multiply` y `Mix` son genéricos: dan un número mientras les entran
  números y un color en cuanto les entra uno. Por eso comprobar una conexión no basta con mirar los dos extremos: se prueba
  la arista y se revisa el grafo entero, porque volver de color un nodo genérico puede hacer llegar ese color a un número
  dos nodos más allá.
- **Deshacer y rehacer**: antes de cada cambio se guarda el grafo como texto (`JsonUtility`); deshacer es cargar el anterior.
  Arrastrar un deslizador cuenta como un solo cambio.

## Compilado (`Program.cs`)

Tras cada cambio, el grafo se compila para un nodo destino: un recorrido en profundidad deja cada nodo detrás de sus
entradas (los nodos que no llegan al destino ni se miran) y cada entrada se resuelve una vez a "registro n" o "constante".
Evaluar un píxel es recorrer un array plano. Medido con el mármol a 256 × 256: **17–40 ms** compilado frente a **440–630 ms**
recorriendo el grafo cada vez, de 15 a 27 veces más rápido según la ejecución. Con eso se rellenan la vista previa de
cada nodo y la grande en cada fotograma mientras se arrastra un deslizador.

## Lo que encontraron las pruebas

La prueba del orden de evaluación falló con el preset del mármol: solo se ordenaban 5 de sus 9 nodos. No era el orden, era
que el propio preset tenía una conexión rechazada: `Mix` daba siempre color y lo metía en un `Sine`. De ahí salieron los
nodos genéricos y la comprobación de tipos sobre todo el grafo.

Otras: conexiones rechazadas por motivo (mismo nodo, ciclo, tipo, puerto); 30 grafos con 400 conexiones al azar siguen
sin ciclos (Kahn ordena todos los nodos) y bien tipados; el programa da lo mismo que recorrer el grafo en todos los nodos
de los tres presets; el ruido está en [0, 1] y no salta; guardar y cargar da el mismo texto; 40 cambios al azar se deshacen
y rehacen pasando por exactamente los mismos estados.

## Controles

| Acción | Cómo |
|---|---|
| Conectar | Arrastrar de una salida a una entrada |
| Desconectar | Arrastrar el cable desde la entrada |
| Añadir nodo | Clic derecho en el lienzo |
| Borrar | Supr |
| Deshacer / rehacer | Ctrl+Z / Ctrl+Y |
| Presets | 1–4 |

## Pendiente

- Subgrafos (un grupo de nodos como nodo).
- Generar HLSL desde el mismo programa para evaluarlo en la GPU.
