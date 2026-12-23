# 14 · Rewind

Escena `RW_Rewind` · código en `Project/Assets/14_Rewind`.

## Idea

Un fallo que se ve una vez y no se repite es el más caro de arreglar. Esta herramienta graba todos los campos de todos los
objetos en cada tic, así que siempre se puede volver al momento exacto. El juego de prueba es un mercado con compradores, cinco
puestos, una ladrona y dos guardias, y lleva tres errores escondidos.

## Grabar

- `Recorder` recorre los campos registrados y `Tape` guarda solo los que cambian, respecto al tic anterior. Cada cierto
  tiempo hay un fotograma clave con todo.
- Los números se redondean a una unidad fija por campo: la posición a 1/128 de metro, por ejemplo. Los enteros son exactos.
- La cinta es un anillo con un máximo de memoria. Al llenarse olvida lo más antiguo, siempre hasta un fotograma clave.
- El juego avisa con `By("Stalls.serve")` de qué parte acaba de ejecutarse. Así cada cambio lleva su autor.
- No se usa reflexión para leer los campos, porque en la versión web daría problemas y basura.

## Preguntar

`Query` evalúa una expresión en cada tic: `wall(*)`, `changed(Florist.till)`, `sum(coins) > 40`. Las coincidencias aparecen en
la línea de tiempo y se recorren con N y P.

## Volver y ramificar

Hay dos formas de volver a un tic: restaurar lo escrito, o partir del fotograma clave y ejecutar de nuevo con las entradas
grabadas. La segunda es exacta. Para ramificar se usa siempre la segunda, y el futuro antiguo queda como fantasma.

## ¿Se repite?

Un juego en red o un sistema de repeticiones necesita que la misma entrada dé el mismo resultado. `Check` ejecuta otra vez la
grabación y busca por mitades el primer tic distinto. Supone que dos ejecuciones que se separan no vuelven a juntarse. Se
pueden plantar dos causas típicas: dados que no están en el estado y un orden que depende de una colección sin orden.

Los decimales no dan lo mismo en todas las plataformas. Por eso la grabación guarda dónde se hizo: si viene de otra, se
restaura pero no se acusa al juego. También guarda qué errores estaban activos.

## Medidas

| Qué | Resultado |
|---|---|
| 2.400 tics, 25 objetos, 221 campos | 207 KB; 10,3 veces menos que sin comprimir |
| Por objeto y segundo | 103 bytes |
| Grabar un tic | de 9 a 15 µs, sin basura |
| Encontrar el primer tic distinto | unas 13 ejecuciones, alrededor de 0,1 s |
| Errores escondidos en 50 semillas | al menos 19, 6 y 12 veces cada uno; 0 al arreglarlos |

## Qué queda por hacer

- Registrar un objeto nuevo reinicia la grabación.
- Un valor que cambia y vuelve dentro de la misma parte del tic no se ve.
- En el navegador, copiar y pegar puede no llegar al portapapeles del sistema.
