# 04 · Visualizador de audio

Escena `AV_AudioVisualiser` · código en `Project/Assets/04_AudioVisualiser`.

## Idea

*Audio-Experiments* de Lague explora la DFT, la FFT y la STFT sobre audio. Tomo eso desde cero y añado un
detector de beats medido. Para poder medirlo sin música con derechos, la pista se sintetiza en código: así
se sabe el instante exacto de cada bombo.

## FFT

Cooley–Tukey radix-2 iterativa:

- Primero se reordena por inversión de bits.
- Después vienen log₂ n pasadas de mariposas con los factores de giro precalculados.
- Trabaja en el sitio y no reserva memoria en cada llamada.

Con 1024 puntos tarda 83 µs, unas 1000 veces menos que la definición O(n²), contra la que se comprueba.

Las magnitudes se escalan por `2 / Σ w`, así un seno de amplitud A marca A en su bin, también con ventana.

**Ventana de Hann.** Con un tono que cae entre dos bins, la energía a más de 4 bins es el 5 % sin ventana y el
0,003 % con Hann.

## Pista sintetizada

Bucle de 4 compases, con semilla:

- **Bombo**: seno que baja de 150 a 50 Hz.
- **Caja**: ruido más un tono de 190 Hz.
- **Charles**: ruido derivado, que se queda solo con los agudos.
- **Bajo**: dientes de sierra suavizados, en los contratiempos.
- **Acordes**: La menor, Fa, Do, Sol.

## Detección de beats

1. **Flujo de la banda del bombo (30–160 Hz)**: suma de lo que crece la magnitud respecto al bloque anterior,
   solo las subidas. Bloques de 2048 muestras con salto de 512 (11,6 ms).
2. **Umbral adaptativo**: media más 2,5 desviaciones típicas de los últimos 64 bloques, con un suelo para el
   silencio.
3. **Pico local**, con un bloque de anticipación, y al menos 0,28 s desde el beat anterior.
4. **Interpolación parabólica** del pico con sus vecinos, para situarlo entre bloques.
5. **Tempo**: media de los intervalos cercanos a la mediana de los últimos 16 beats, plegada a 70–180 BPM.

### Dos errores medidos y corregidos

- **Flujo en escala logarítmica**: el log iguala un bajo flojo con un bombo fuerte. Las notas de bajo en Fa2
  (87 Hz) del contratiempo contaban como beats: 19 falsos a 96 BPM. Con magnitud lineal, 0.
- **Banda hasta 75 Hz**: el bombo baja de 150 Hz y tarda 46 ms en entrar en esa banda, así que cada beat salía
  tarde. Con la banda hasta 160 Hz, el centro de la ventana coincide con el golpe.

### Resultado (tests)

| Tempo | Bombos encontrados | Falsos | Error medio | Tempo detectado |
|-------|--------------------|--------|-------------|-----------------|
| 96 | 31 de 32 | 0 | 0,9 ms | 96,0 |
| 120 | 39 de 40 | 0 | 0,8 ms | 120,0 |
| 138 | 45 de 46 | 0 | 1,0 ms | 138,0 |

El primer bombo se pierde siempre, porque el umbral necesita 8 bloques de historia.

## Demo

- Pista sintetizada o micrófono.
- Espectrograma, espectro en dB con eje de frecuencia logarítmico y flujo con su umbral y los beats.
- Un anillo que salta con cada beat.
- En la pista se muestra a cuántos ms del bombo real cayó el último beat.
- Tamaño de la FFT y ventana configurables.
- Si no hay dispositivo de audio, el reloj pasa al tiempo de juego.

## Tests (`DevTools.AudioVisualiser.Tests`)

- La FFT coincide con la definición y cumple Parseval.
- Amplitud correcta en su bin con y sin ventana; fuga más de 100 veces menor con Hann.
- Más de 50 veces más rápida que la definición.
- Recall ≥ 90 %, falsos ≤ 10 %, error < 8 ms y tempo ±0,5 BPM a tres tempos.
- Silencio y tono fijo: sin beats.
- Misma semilla, misma pista.

## Idea tomada

Sebastian Lague, *Audio-Experiments* (`R02`).
