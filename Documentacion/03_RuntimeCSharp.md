# 03 · C# en runtime

Escena `RC_RuntimeCSharp` · código en `Project/Assets/03_RuntimeCSharp`.

## Idea

*Runtime-CSharp-Test* de Lague compila C# mientras el juego corre, con `System.Reflection.Emit`. Esa API no
existe en el perfil .NET de Unity 6. Mi versión, desde cero:

1. Un subconjunto de C# se analiza con un parser propio.
2. Se comprueban los tipos y se construye un árbol de `System.Linq.Expressions`.
3. `Compile()` lo convierte en un delegado, que el JIT trata como cualquier otro método.

La demo es una fuente de partículas cuya regla se escribe en el panel. Se recompila con cada tecla.

## Lenguaje

- Variables con `var` o con tipo (`int`, `float`, `bool`, `string`, `Vector2`…).
- `if`/`else`, `while`, `for`, `break`, `continue`, `return`.
- Aritmética, comparaciones, `&&` y `||` con cortocircuito, `!`, compuestos (`+=`…), `++`/`--`, ternario.
- Miembros, llamadas con resolución de sobrecargas (la de menos conversiones gana), `new`, estáticos de
  `Mathf`, `Random`, `Color`, `Vector2`, `Vector3`.
- Conversiones implícitas de C#: `int → float → double`, `op_Implicit`. En asignaciones compuestas se permite
  estrechar, como en C#.
- `Vector2 * 2` no tiene operador con `int`: se reintenta pasando el `int` a `float`.

Los nombres se buscan en este orden: variables locales, parámetros, miembros del primer parámetro (un `this`
implícito, el `World`) y tipos conocidos. Por eso basta con escribir `Gravity` y no `world.Gravity`.

## Detalles que importan

- **Structs dentro de campos**: `p.Velocity.y *= -1` escribe en el sitio, porque el árbol de expresiones toma la
  dirección del campo. Escribir en una copia devuelta por una propiedad (`Gravity.magnitude = 3`) se rechaza.
  C# también lo haría.
- **Errores** con línea y columna. Mientras el texto no compile, sigue corriendo la última regla válida.
- **Excepciones en ejecución**: la regla se detiene hasta el siguiente cambio y las partículas siguen moviéndose.
- **Bucles infinitos**: cada vuelta de un bucle gasta de un presupuesto de un millón por llamada. `while (true)
  {}` lanza `ScriptTimeout` en vez de colgar el juego.
- **Consola**: una línea suelta; si la última sentencia es una expresión, se devuelve su valor y se imprime.
- **Variables vivas**: los campos públicos de `World`, leídos por reflexión cada frame.

## Rendimiento

200 000 llamadas a la misma regla de vórtice:

| Versión | Tiempo |
|---------|--------|
| Script compilado | 17,6 ms |
| La misma regla escrita en C# | 17,0 ms |

La diferencia es de 1,04×. El test exige menos de 2× y que ambos den el mismo resultado. La primera compilación
tarda unos 80 ms (carga y JIT del compilador de expresiones); las siguientes, alrededor de 1 ms.

Con IL2CPP no hay JIT: `Expression.Compile` pasa a interpretar el árbol, más lento pero funcional. Esta build
usa Mono.

## Tests (`DevTools.RuntimeCSharp.Tests`)

- Precedencia y tipos de C#.
- Locales, bucles y saltos.
- Campos, métodos, constructores y operadores de Unity; escritura en el sitio frente a copias.
- Ocho tipos de error, cada uno con su línea.
- Presupuesto de bucles; las partículas siguen sin la regla.
- Cortocircuito.
- Cada preset compila, mantiene las partículas en pantalla y cabe en el editor.
- Mismo resultado que C# y menos de 2× su tiempo.

## Idea tomada

Sebastian Lague, *Runtime-CSharp-Test* (`R33`).
