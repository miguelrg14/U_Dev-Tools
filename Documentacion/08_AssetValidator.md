# 08 · Validador de assets

Escena `AV_AssetValidator` · código en `Project/Assets/08_AssetValidator` · en el editor: **Window > Dev Tools > Asset
Validator**.

## Qué es

Reglas que mantienen un proyecto en orden, cada una capaz de arreglar lo que encuentra. Es la herramienta que suele
tener cada estudio para que el contenido llegue limpio a la build (en Unity, con `AssetPostprocessor`, Project Auditor o
scripts propios).

Todo el núcleo trabaja sobre datos (`AssetSet`): rutas, tipo, ajustes de importación y referencias **por GUID**. En el
editor esos datos salen del proyecto real (`ProjectScanner`); en la demo, de un proyecto inventado con fallos puestos a
propósito (`SampleProject`). Las mismas reglas sirven para los dos.

## Reglas

| Regla | Gravedad | Arreglo automático |
|---|---|---|
| Referencia perdida (un GUID que no existe) | Error | No: hay que decidir a qué debía apuntar |
| Duplicado (mismo contenido) | Aviso | Mueve las referencias al original y borra la copia |
| Nombres (`T_`, `M_`, `SM_`, `A_`, `P_` y palabras en PascalCase) | Aviso | Renombra con la sugerencia, sin pisar otra ruta |
| Potencia de dos | Aviso | No: hay que reescalar la imagen |
| Presupuesto de textura por carpeta (UI y props 1024, el resto 2048) | Aviso | Baja el tamaño máximo de importación |
| Read/Write fuera de carpetas `Readable` | Aviso | Lo desactiva |
| Audio de más de 10 s sin streaming | Aviso | Lo pasa a streaming |
| Presupuesto de triángulos (props 5 000, personajes 20 000) | Aviso | No: vuelve al artista |
| Sin usar (no se llega desde ninguna escena de la build) | Nota | No |

"Sin usar" es una búsqueda en anchura por las referencias desde las escenas de la build. En el editor también cuentan como
raíz lo que hay en `Resources`, `Editor` y `Tests` y lo que no es contenido (scripts, shaders, ajustes).

## Cómo se comprueba

El proyecto de ejemplo se genera **limpio** (las pruebas comprueban que pasa todas las reglas con 20 semillas) y después
se le meten N fallos de cada tipo, cada uno en un asset distinto y apuntado. La prueba principal compara lo que encuentra
el validador con esa lista: **ni uno de más ni uno de menos**, con 20 semillas.

Al escribirla aparecieron fallos del generador, no del validador:
- Con 6 personajes, algunos sonidos no los usaba nadie: el proyecto "limpio" ya tenía assets sin usar.
- Un ancho "raro" de `1000 + 24k` daba 1024 con k = 1: una potencia de dos.
- `T_Backup_1` no pasaba la regla de nombres; ahora una palabra puede ser un número (`T_Grass_2`), que es también lo que
  usa el renombrado cuando el nombre sugerido ya existe.

Otras pruebas: después de "arreglar todo" solo quedan los fallos que necesitan a una persona, y un segundo pase no
arregla nada; renombrar y fusionar no rompe ninguna referencia; la memoria de texturas baja de **190 MB a 86 MB**; la
alcanzabilidad coincide con un punto fijo en 50 grafos aleatorios; 5 150 assets se revisan en **17 ms**.

## En este repositorio

Una prueba de editor pasa el escáner por este mismo proyecto en cada push. Encontró **11 referencias muertas** en los
assets que creó la plantilla de URP (`DefaultVolumeProfile.asset` y `PC_Renderer.asset`): scripts de componentes de volumen
y shaders de depuración que URP ya no trae. Unity las ignora sin avisar. La prueba exige que no haya ninguna fuera de esos
ajustes.

El escáner lee las escenas, prefabs y materiales como YAML buscando cada `guid:`, porque
`AssetDatabase.GetDependencies` solo devuelve las dependencias que existen y nunca vería una perdida.

## Controles de la demo

| Tecla | Acción |
|---|---|
| Clic en un asset | Sus referencias (blanco) y quién lo usa (azul), sus problemas y sus arreglos |
| F | Arreglar todo lo que se pueda |
| Z | Deshacer |
| N | Proyecto nuevo |

## Pendiente

- Reglas configurables desde un asset (presupuestos y prefijos por proyecto).
- Ejecutarlo como `AssetPostprocessor` al importar, no solo bajo demanda.
