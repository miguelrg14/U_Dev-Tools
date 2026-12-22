# 07 · Perfilador de fotogramas

Escena `FP_FrameProfiler` · código en `Project/Assets/07_FrameProfiler`.

## Qué es

Un perfilador dentro del juego, como el Profiler de Unity o Tracy pero pequeño y escrito desde cero. Mide secciones con
nombre, anidadas, en cada fotograma, y lo enseña mientras se juega: también en una build de WebGL, donde el Profiler de
Unity no llega.

Para tener algo que medir, la demo trae un pueblo de caminantes con los sistemas típicos de un juego. Cada uno tiene una
forma barata y una cara:

| Sistema | Barato | Caro |
|---|---|---|
| Vecinos (separarse) | Rejilla por counting sort, 3 × 3 celdas | Probar todas las parejas, n² |
| Caminos | A* en arrays reutilizados, unos pocos por fotograma | (deslizador: más búsquedas por fotograma) |
| Etiquetas | Escritas a mano en un `char[]` de cada caminante | `"#" + i + " " + n + " steps"`, una cadena nueva por caminante y fotograma |
| Autoguardado | Un `StringBuilder` reutilizado | Sumar cadenas: cada suma copia todo lo anterior |

## Cómo mide (`Recorder.cs`)

- `Begin(nombre)` / `End()`, o `using (recorder.Measure("Física"))`. Cada muestra guarda marcador, padre, profundidad,
  `Stopwatch.GetTimestamp()` al entrar y salir y el crecimiento del montón.
- Todo va a arrays que se reutilizan: **medir no asigna memoria** una vez caliente (prueba: 10 000 secciones, 0 bytes).
- `EndFrame(ms)` cierra el fotograma: lo que se quedó abierto se cierra y se cuenta como desequilibrado; el fotograma va a
  un anillo de 300 con su duración total, el reparto por sistema de primer nivel, la memoria y si hubo una recolección.
- **Árbol**: las llamadas al mismo marcador bajo el mismo padre se funden en un nodo con número de llamadas, tiempo total
  y tiempo propio (el total menos el de sus hijos).
- **Percentiles** interpolados, **1 % low** (fps del 1 % de fotogramas más lentos, lo que se nota como tirón) y
  **picos**: un fotograma que dura más del doble de la mediana de los 120 anteriores. El pico se guarda para leer su árbol
  después.

### Memoria

`GC.GetAllocatedBytesForCurrentThread` siempre da 0 en Mono (lo comprobé), así que la memoria se mide como crecimiento
del montón con `GC.GetTotalMemory(false)`. El montón crece por bloques: unos pocos bytes aparecen de vez en cuando como
unos kilobytes. Por eso las pruebas de "cero bytes" miden muchos fotogramas seguidos y comprueban que no hubo ninguna
recolección por medio (la ocultaría).

## Lo que encontró

- **Un fallo de verdad en la rejilla.** La prueba que compara la rejilla con todas las parejas falló por 0,009 tras un solo
  paso: el counting sort colocaba cada caminante en el hueco de la celda siguiente. Ahora coinciden hasta 1e-5. (Primero
  falló también porque el alcance era 1,2 celdas y solo se miran las vecinas: tiene que ser ≤ 1.)
- **El autoguardado de 29 s.** La primera versión sumaba cada número a la cadena: con 800 caminantes un fotograma tardó
  29 segundos. Ahora la versión cara suma una cadena por caminante: con 1 500 caminantes (350 000 caracteres), **886 ms**
  frente a **15 ms** del `StringBuilder`.
- Con 800 caminantes y todo barato: mediana 6,2 ms, 1 % low 43 fps, la separación 0,5 ms. Los picos que quedan son la
  recolección (marca amarilla) y el propio panel IMGUI, que asigna fuera de las secciones medidas.

## Controles

| Tecla | Acción |
|---|---|
| 1 / 2 / 3 / 4 | Vecinos por rejilla o parejas / etiquetas / autoguardado / guardado con builder |
| Espacio | Congelar la gráfica |
| Panel | Caminantes, caminos por fotograma, árbol del último fotograma o del pico |

## Pendiente

- Varios hilos (un anillo por hilo, como Tracy).
- Exportar al formato de Chrome Tracing para abrirlo en `about:tracing` o Perfetto.
