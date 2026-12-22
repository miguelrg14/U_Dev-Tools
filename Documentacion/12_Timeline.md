# 12 · Timeline

Escena `TL_Timeline` · código en `Project/Assets/12_Timeline`.

## Idea

Un editor de cinemáticas con una película de medio minuto ya dentro: anochece, un barco llega tarde y el farero sube a
encender la lámpara. Se puede cambiar todo mientras se ve.

## La imagen depende solo del tiempo

`Film` son datos y se le pregunta por un momento: dónde está la cámara, cuánto tapa el fundido, qué título hay, cuánto vale
una curva. No se guarda nada entre fotogramas. Por eso saltar a un segundo y llegar reproduciendo dan la misma imagen, y se
puede arrastrar hacia atrás. Hasta los pasos del farero salen de la distancia recorrida, no de un contador.

Lo único que sí depende de reproducir son las **señales**: `Fired(desde, hasta)` devuelve las del intervalo, abierto por la
izquierda y cerrado por la derecha. Así cada una salta una vez, dure lo que dure el fotograma, también al dar la vuelta.

## Planos

- Dos planos que se tocan son un corte. Dos que se solapan se mezclan durante el solape.
- Nunca puede haber tres a la vez: `Room` calcula hasta dónde puede llegar cada borde y mover, recortar e insertar lo usan.
- El plano puede apuntar al mundo o seguir a alguien; entonces la mira se mide desde esa persona.
- **Cortar** no cambia la película: cada mitad guarda qué parte del movimiento le toca (`From`, `To`) y la curva de
  aceleración se aplica a todo el recorrido, no a cada mitad.

## Curvas

Hermite cúbico con las pendientes de Fritsch y Carlson: media armónica de las dos secantes y cero en los picos. La curva
nunca sale del intervalo entre dos claves, así que una puerta que se abre a 90° no pasa por 93°. Cada clave puede salir
suave, recta o mantenerse.

## Deshacer

Se guarda la película entera como texto antes de cada cambio, unos pocos kilobytes. No hay operaciones inversas que puedan
estar mal. Es el mismo texto que se copia y se pega: una cosa por línea, para poder comparar dos versiones.

## Medidas

| Qué | Resultado |
|---|---|
| 10.000 ediciones al azar | ningún solape indebido ni claves desordenadas |
| 300 curvas al azar | ninguna sale de sus claves |
| Cortar planos y fundidos en ocho momentos | diferencia menor que 0,002 en toda la película |
| Señales con fotogramas de 4 a 900 ms, tres vueltas | una vez por vuelta |

Las ediciones al azar encontraron un fallo: mover una clave entre dos vecinas casi pegadas la dejaba encima de la
siguiente. Ahora ahí solo sube y baja.

## Qué queda por hacer

- Sonido, con la forma de onda dibujada en su pista.
- Editar la pendiente de cada clave a mano.
- Elegir varios clips a la vez.

## Referencias

- F. N. Fritsch y R. E. Carlson, "Monotone Piecewise Cubic Interpolation" (1980).
- Unity Timeline y Cinemachine, como modelo de uso. No se usa código suyo.
