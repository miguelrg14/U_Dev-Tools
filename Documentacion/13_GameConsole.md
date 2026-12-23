# 13 · Consola de juego

Escena `GC_GameConsole` · código en `Project/Assets/13_GameConsole`.

## Idea

Una consola como la de los juegos de PC, con un patio de cajas, barriles, dominós y patos para probarla. El patio no sabe
que existe la consola: solo marca lo que se le puede pedir.

```csharp
[Variable("gravity", "How hard things fall, in m/s²", -20f, 40f)] public float Gravity = 9.81f;
[Command("spawn", "Drops things in the yard")] string Spawn(Shape kind, int count = 1, Vector3 at = default, float size = 1f)
```

De ahí salen el comando, sus argumentos, lo que se puede dejar sin poner, la ayuda y los deslizadores del panel.

## De texto a comandos

- `Reader` parte el texto en comandos y palabras. Una palabra puede llevar dentro un `$nombre` o un `(comando)`.
- Lo que va entre llaves se guarda como texto y se lee cuando se ejecuta. Conserva su posición en la línea original para que
  un error de dentro señale las letras correctas.
- `Kinds` convierte palabras en valores y al revés. Los números se escriben con las menos cifras que devuelven el mismo valor.
- Dos comandos pueden llamarse igual si toman cosas distintas. Si ninguno encaja, se cuenta el error del que llegó más lejos.

## Sugerencias

Las letras se buscan en orden dentro de cada nombre, con programación dinámica. Valen más al principio, detrás de un `_` y
seguidas. Para las palabras mal escritas se usa la distancia de Damerau: cambiar, añadir, quitar o intercambiar letras.

## Comprobar sin ejecutar

`Check` recorre la línea igual que al ejecutarla, pero no llama a nada. Lo que depende de un `$nombre` o de un paréntesis se
da por bueno hasta que se ejecute. Mientras se escribe la última palabra no se marca como error si aún puede acabar bien.

## Guiones

Cada línea es una tarea que avanza con un iterador. Un fotograma ejecuta 500 comandos como mucho entre todas; si se acaban,
la primera pasa al final para no dejar sin turno a las demás. Las esperas se cuentan desde cuando tocaba despertar y no desde
el fotograma en que se despierta, así que veinte esperas de 0,05 s suman 1 s con cualquier frecuencia.

Un comando propio que se llama a sí mismo se corta a los 50 niveles.

## Medidas

| Qué | Resultado |
|---|---|
| 20.000 líneas al azar | ninguna excepción inesperada |
| 5.000 búsquedas frente a probar todas las formas | misma puntuación |
| 300 configuraciones guardadas y vueltas a leer | iguales |
| Sugerir y comprobar una línea, la primera vez | de 1 a 4 ms |

## Qué queda por hacer

- Las tareas no guardan estado: al recargar la escena se pierden.
- No hay permisos: en un juego publicado harían falta para separar trucos y opciones.
