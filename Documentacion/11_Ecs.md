# 11 · Entity Component System

Escena `EC_Ecs` · código en `Project/Assets/11_Ecs`.

## Idea

Un procesador lee memoria seguida muy deprisa y a saltos muy despacio. Con un objeto por cada cosa, recorrerlos es saltar.
Un ECS guarda los datos como se leen: una entidad es solo un número y sus componentes viven en arrays.

## Arquetipos y chunks

- **Arquetipo**: todas las entidades con exactamente los mismos tipos de componente. El conjunto es un `ulong`, un bit por tipo.
- **Chunk**: unos 16 KB de un arquetipo, con un array por tipo. Solo el último de cada arquetipo puede tener hueco.
- **Entidad**: índice y versión. La versión distingue a una muerta de la que ocupa su sitio.
- Dar o quitar un componente **mueve** la entidad de arquetipo. La última rellena el hueco. El destino se busca una vez
  por arquetipo y tipo, y se recuerda.

## Consultas

`World.Query(all, none)` decide una vez por arquetipo, nunca por entidad. Los chunks no comparten nada, así que se
reparten entre núcleos sin bloqueos.

Mientras se recorren no se pueden mover entidades (lanza excepción). Los cambios se anotan en `Commands`, uno por chunk,
y se aplican después en el orden de los chunks. El resultado es el mismo con un núcleo que con todos: el azar sale de un
hash de la entidad y el fotograma, no de un generador compartido.

## La demo

Chispas que se prenden unas a otras. Arder no es un booleano, sino tener el componente `Burning`. Debajo se ve la memoria:
una barra por chunk, con el color de su arquetipo.

## Medidas

Mover el mismo número de cosas con la misma cuenta (player de Windows con Mono, mediana de nueve):

| | 100.000 | 1.000.000 |
|---|---|---|
| Objetos, barajados | 5,15 ms | 77,6 ms |
| Objetos, en orden | 1,70 ms | 16,7 ms |
| Componentes | 0,81 ms | 9,2 ms |
| Componentes, todos los núcleos | 0,61 ms | 1,67 ms |

Los objetos llevan campos que no hacen falta para moverse, como los de un juego real. "Barajados" imita la memoria tras
un rato de partida. Parte de la ventaja es el orden y parte no cargar lo que no se usa.

Moverse entre arquetipos no es gratis: con un millón, unos 14.000 cambios cuestan 11 ms en ese fotograma. Un componente que
cambia a menudo sale mejor como dato que como componente.

## Qué queda por hacer

- Copiar los cambios por lotes, chunk a chunk.
- Saltarse chunks que no han cambiado desde la última vez.

## Referencias

- Documentación de Unity Entities; flecs (S. Mertens); Bevy.
- Mike Acton, *Data-Oriented Design and C++*, CppCon 2014.
