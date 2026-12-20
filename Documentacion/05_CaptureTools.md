# 05 · Herramientas de captura

Escena `CT_CaptureTools` · código en `Project/Assets/05_CaptureTools`.

## Idea

*VidTools* de Lague reúne utilidades para grabar vídeos: cámaras, easings y animación. Tomo la parte que sirve
a un portfolio, que es grabar un bucle que se vea bien en un README, y la planteo desde cero. El resultado es
un grabador de GIF con codificador propio. La propia demo graba el GIF que aparece en el README.

## Reloj fijo por frame

Mientras graba, la animación no avanza con `Time.deltaTime`. El frame *i* muestra el instante
`i · periodo / frames`, tarde lo que tarde en renderizarse. El GIF sale fluido aunque el juego vaya a
tirones, y el último frame enlaza con el primero.

## Del GPU al archivo

1. **Cámara de captura.** Es hija de la principal y renderiza a un RenderTexture sRGB al doble de tamaño. Solo
   se activa en los frames que se graban.
2. **`AsyncGPUReadback`.** Pide los píxeles al terminar ese render, sin bloquear la GPU. La respuesta llega
   unos frames después, con el índice del frame.
3. **Reducción 2×2.** Se promedia cada bloque de 2×2 píxeles, lo que da antialiasing gratis, y se invierten
   las filas: la GPU da la de abajo primero y el GIF quiere la de arriba.
4. **Codificación en un hilo** (`Task.Run`), con progreso y cancelación.
5. **Relectura.** El archivo se vuelve a leer con el decodificador propio y se reproduce en el panel.

## Codificador GIF89a

- **Paleta.** Si la imagen tiene 256 colores o menos, la paleta son esos colores y no se pierde nada. Si
  tiene más:
  - Median cut: se parte la caja con mayor error cuadrático, por su eje de mayor varianza y en la media
    ponderada.
  - Después, 6 rondas de k-means.
  - Una sola paleta para todo el GIF, así los colores no parpadean de un frame a otro.
- **Mapeo.** Los colores de la paleta se mapean a sí mismos de forma exacta. El resto va al más cercano,
  calculado una vez por celda de 6 bits por canal.
- **Dithering Floyd–Steinberg.** El error de cada píxel se reparte entre sus vecinos aún no visitados: 7/16,
  3/16, 5/16 y 1/16.
- **LZW.** Códigos de 9 a 12 bits. Hay un código de limpieza al llegar a 4096 entradas. Los bits se empaquetan
  del menos al más significativo, en sub-bloques de 255 bytes.
- **Extensión NETSCAPE2.0** para el bucle, y una Graphic Control Extension por frame con su retardo.

### Un detalle de LZW

El decodificador añade cada entrada al diccionario un código más tarde que el codificador. Por eso el
codificador ensancha los códigos cuando `next > 2^ancho`, no cuando `next == 2^ancho`. El código de fin puede
necesitar ya el ancho nuevo. Los tests lo cubren con ruido, que llena y limpia el diccionario muchas veces.
Además, el decodificador GDI+ de Windows lee los GIF de los tests con los mismos píxeles.

## Movimiento

- **Easings**: Linear, InOutSine, InOutCubic, OutBack (sobrepasa un 10 %), OutElastic y OutBounce. Se aplican
  en ida y vuelta dentro del periodo, así que cada bloque vuelve a su sitio.
- **Órbita por keyframes**: guiñada, cabeceo y distancia, con 4 claves y Catmull-Rom. Pasa por cada clave con
  velocidad continua. Al dar la vuelta, la guiñada suma 360°, así que el final enlaza con el principio sin
  frenar.

## Resultados (tests y demo)

- 80 frames de 400×250 con 256 colores: 1,2 MB (5,2 % del tamaño en bruto), codificados en un 1,3 s y con un
  error medio de 0,8 sobre 441.
- 30 frames sintéticos de 400×250: unos 0,6 s.
- Error medio de un degradado: 41 con 8 colores, 20 con 32, 10 con 128 y 7 con 256.
- Dithering con 8 colores: el error de las medias de bloques de 8×8 baja de 7,7 a 1,9.

## Tests (`DevTools.CaptureTools.Tests`)

- LZW de ida y vuelta con datos de 2, 4 y 8 bits, con muchos reinicios del diccionario. Las rachas se comprimen
  más de 10 veces.
- Un GIF de 5 colores vuelve exacto, con su retardo y su bucle; la tabla queda en 8 entradas.
- El error de la paleta baja al crecer; con 256 colores queda por debajo de 8.
- El dithering mantiene las medias locales 3 veces más cerca.
- Easings: extremos fijos, simetría de los in-out, rebasamiento del 10 % y el rebote nunca pasa del suelo.
- La órbita pasa por sus claves, tiene velocidad continua y cierra el bucle con una vuelta más.
- La reducción 2×2 promedia e invierte las filas.
- 30 frames de 400×250 se codifican en menos de 3 s.

## Idea tomada

Sebastian Lague, *VidTools* (`R45`).
