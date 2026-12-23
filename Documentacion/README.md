# Documentación · Dev Tools

Apuntes de estudio de cada demo: qué técnica es, de dónde sale, qué he hecho distinto y qué queda por hacer.

## Método de trabajo

1. Ver el vídeo o leer el artículo de referencia.
2. Leer el código original **solo como referencia** (los repos de Sebastian Lague están en
   <https://github.com/SebLague>).
3. Cerrar el original y escribir la demo desde cero en este repo: núcleo en C# puro (`Scripts/Core`), un
   MonoBehaviour con `[DemoScene("Nombre")]` y tests EditMode que **midan** algo.
4. Añadir algo que el original no tenga y contarlo en el README.
5. Registrar la demo en `_Menu/Scripts/DemoCatalog.cs` y ejecutar **Lab → Rebuild scenes and build settings**.

## Hoja de ruta

| # | Demo | Referencia | Qué aporto yo |
|---|------|------------|---------------|
| 01 | Visual Debug | Lague, *Visual-Debug* (`R46`), su librería de dibujo en *Smoke-Simulation* (`R35`) | API de una línea que funciona en builds, sin basura por frame, grabación por pasos guardable |
| 02 | Gráficos vectoriales | Lague, *Rendering Text* | Lector TrueType propio, atlas SDF con distancia exacta a cuádricas, comparado con cobertura |
| 03 | C# en runtime | Lague, *Runtime-CSharp-Test* (`R33`) | Subconjunto de C# a árboles de expresiones, recompilado al teclear, consola y variables vivas |
| 04 | Visualizador de audio | Lague, *Audio-Experiments* (`R02`) | FFT propia y detección de beats medida contra una pista sintetizada con los bombos conocidos |
| 05 | Herramientas de captura | Lague, *VidTools* (`R45`) | Codificador GIF propio, reloj fijo por frame, easings y órbita por keyframes: la demo graba el GIF de su README |
| 06 | Calendario | Lague, *Calendar* (`R04`) | Widget reutilizable en UI Toolkit con aritmética de fechas propia y eventos recurrentes |
| 07 | Perfilador de fotogramas | Profiler de Unity; Tracy (Taudul); Muratori, *Handmade Hero* | Secciones anidadas sin asignar memoria, presupuesto por fotograma, picos retenidos con su árbol, un pueblo con una forma barata y una cara de cada sistema |
| 08 | Validador de assets | `AssetPostprocessor` y Project Auditor de Unity; convenciones de nombres de estudio | Reglas con arreglo sobre datos, un proyecto de ejemplo con fallos apuntados, la misma herramienta en el editor y una prueba sobre este repo |
| 09 | Editor de grafos | Shader Graph de Unity; nodos de Blender; Quilez (ruido) | Tipos con nodos genéricos comprobados en todo el grafo, sin ciclos, deshacer, compilado a un programa plano |
| 10 | Pincel de nivel | Bridson 2007 (Poisson); herramientas de scatter de Unity y Unreal | Reglas por tipo con el porqué de cada rechazo, terreno en rojo donde no se puede, trazos con deshacer |
| 11 | Entity component system | Unity Entities; flecs; Acton (2014) | Escrito desde cero, mismo resultado con uno o varios núcleos, memoria a la vista, carrera contra objetos |
| 12 | Timeline | Unity Timeline y Cinemachine; Fritsch y Carlson (1980) | Escrito desde cero, la imagen depende solo del tiempo, cortes que no cambian nada, deshacer como texto |
| 13 | Consola de juego | Consola de Quake y sus variables; Damerau (1964) | Escrita desde cero, tipos leídos del código, errores señalados antes de Enter, guiones repartidos entre fotogramas |
| 14 | Depurador que rebobina | Repeticiones de Quake y StarCraft; `rr`; Rewind Debugger de Unreal | Escrito desde cero: graba solo los cambios, sabe quién escribió cada campo, responde preguntas sobre toda la grabación y encuentra el primer tic en que dos ejecuciones se separan |

## Demos

- [01 · Visual Debug](01_VisualDebug.md)
- [02 · Gráficos vectoriales](02_VectorGraphics.md)
- [03 · C# en runtime](03_RuntimeCSharp.md)
- [04 · Visualizador de audio](04_AudioVisualiser.md)
- [05 · Herramientas de captura](05_CaptureTools.md)
- [06 · Calendario](06_CalendarWidget.md)
- [07 · Perfilador de fotogramas](07_FrameProfiler.md)
- [08 · Validador de assets](08_AssetValidator.md)
- [09 · Editor de grafos](09_GraphEditor.md)
- [10 · Pincel de nivel](10_LevelBrush.md)
- [11 · Entity component system](11_Ecs.md)
- [12 · Timeline](12_Timeline.md)
- [13 · Consola de juego](13_GameConsole.md)
- [14 · Rewind](14_Rewind.md)
