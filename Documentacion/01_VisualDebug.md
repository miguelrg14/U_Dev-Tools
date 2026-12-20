# 01 · Visual Debug

Escena `VD_VisualDebug` · código en `Project/Assets/01_VisualDebug`.

## Idea

Lague tiene dos herramientas relacionadas:

- *Visual Debug*: graba los pasos de un algoritmo y los reproduce en el editor.
- La librería de dibujo de *Smoke Simulation*: dibuja formas en una línea.

Las junto en una sola API, escrita desde cero, que además funciona en builds y no genera basura.

## API

```csharp
Draw.Arrow(from, to, Color.red);                 // este frame
Draw.Point(p, Color.cyan, 0.05f, duration: 1.5f); // 1,5 s
Draw.Text(p, "hola", Color.white);
```

`Line`, `Arrow`, `Point`, `Circle`, `Rect` y `Text`. Cada llamada añade un `Command`, un struct, a una lista.

## Cuándo desaparece una forma

- **Sin duración**: dura su frame. Caduca por número de frame, no por tiempo; si no, con el juego en pausa
  (`timeScale = 0`) se acumularían sin fin.
- **Con duración**: caduca por tiempo sin escalar.

`BeginFrame` compacta la lista en el sitio, sin `RemoveAll` ni lambdas. Test: 60 frames de 10 000 líneas
reservan **0 bytes** (medido con `GC.GetAllocatedBytesForCurrentThread`).

## Renderer

`DrawRenderer` se crea solo al cargar una escena (`RuntimeInitializeOnLoadMethod`) y sobrevive entre escenas.

- Con orden de ejecución −10000, poda lo caducado antes de cualquier `Update`.
- Un segundo componente con orden +10000 construye una sola malla después de todos los `LateUpdate`, con
  `ShapeBatch` del proyecto. Así se ven también las formas dibujadas en `LateUpdate`.
- El texto va por `OnGUI`.
- Los colores se pasan a espacio lineal, porque el proyecto usa color lineal.

## Grabación

Con `Draw.Recorder` grabando, las mismas llamadas van a la grabación en vez de a la pantalla.

- `Draw.Step("…")` empieza un paso.
- Lo dibujado con `Draw.Persist = true` sigue visible, atenuado, en los pasos siguientes: es el fondo, como los
  puntos o la cadena inferior ya terminada.
- La grabación se guarda en un binario pequeño (`VDBG`) y se carga igual: el test compara cada comando.

La demo graba el casco convexo por *monotone chain* (Andrew): ordenar por x y construir la cadena inferior y
la superior, quitando el último punto mientras no haya giro a la izquierda. 28 puntos dan 102 pasos, unos 56 KB
con 40 puntos. Sin grabar, las mismas llamadas a `Draw` siguen en el código y el casco tarda unos 0,3 ms
(medido en la build, la mayor parte en formatear las etiquetas).

## Modo en vivo

24 agentes con separación: flechas de velocidad, líneas a los vecinos del seleccionado, su radio de percepción y
una etiqueta. Los rastros son puntos con 1,5 s de duración: se borran solos.

## Tests (`DevTools.VisualDebug.Tests`)

- Forma de un frame: sigue en una segunda pasada del mismo frame y desaparece en el siguiente aunque el tiempo
  esté parado.
- Forma con duración: dura lo pedido.
- 10 000 líneas por frame durante 60 frames: 0 bytes.
- Grabación: un paso por `Step`, vuelve a la pantalla al parar, lo persistente sale atenuado solo después.
- Guardar y cargar da lo mismo; un archivo ajeno se rechaza.
- Casco igual al de fuerza bruta (un punto no es esquina si cae en un triángulo cerrado de otros tres) en 100
  conjuntos, antihorario y sin colineales, con como mucho un *pop* por punto y cadena.
- Las puntas de flecha escalan en flechas cortas y se limitan en las largas.

## Ideas tomadas

Sebastian Lague, *Visual Debug* (`R46`) y la librería de dibujo de *Smoke Simulation* (`R35`).
