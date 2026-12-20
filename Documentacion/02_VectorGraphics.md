# 02 · Gráficos vectoriales

Escena `VG_VectorGraphics` · código en `Project/Assets/02_VectorGraphics`.

## Idea

En *Coding Adventure: Rendering Text*, Lague lee un archivo TrueType a mano y dibuja sus curvas. Hago lo mismo
desde cero: un lector propio del formato y texto con campo de distancias con signo (SDF), nítido con cualquier zoom.
Lo comparo, con números, con el mismo atlas guardado como cobertura normal.

La fuente es Inter (licencia SIL OFL 1.1, texto en `Fonts/Inter-LICENSE.txt`), guardada como `.bytes` en
`Resources` para leer sus bytes en crudo.

## Lector TrueType

Todo en big-endian. Tablas que leo:

| Tabla | Para qué |
|-------|----------|
| directorio | dónde empieza cada tabla |
| `head` | unidades por em (2816 en Inter) y si `loca` usa offsets cortos o largos |
| `maxp` | número de glifos (2532) |
| `hhea` / `hmtx` | ascendente, descendente, interlineado y avance de cada glifo |
| `cmap` | carácter a glifo: formato 12 (Unicode completo) o 4 (segmentos del plano básico) |
| `loca` / `glyf` | contornos |

Glifos **simples**: final de cada contorno, se saltan las instrucciones de *hinting*, flags con repetición y
coordenadas en deltas de 1 o 2 bytes. Dos puntos de control seguidos llevan un punto sobre la curva implícito en
medio. Cada contorno queda como lista de segmentos: rectas o Bézier cuadráticas.

Glifos **compuestos** (las letras acentuadas de Inter lo son todas): piezas de otros glifos con desplazamiento y
escala o matriz 2 × 2 en F2Dot14.

No leo el kerning: Inter lo guarda en `GPOS`, que es bastante más complejo. El texto usa solo avances.

## Distancia exacta a una cuadrática

`B(t) = P0 + 2t·a + t²·b`. El punto más cercano cumple `(B − p)·B′ = 0`, una cúbica en t. Sus raíces reales
(Cardano o forma trigonométrica, más dos pasos de Newton) y los extremos son los candidatos. Test: nunca más
lejos que 20 000 muestras sobre la curva y como mucho 2,4·10⁻⁷ más cerca.

## Signo y área

- **Signo**: barrido por filas sobre el contorno aplanado. Los cruces se ordenan por x y se aplica la regla de
  winding distinto de cero. Una arista cuenta si `y0 ≤ y < y1`, así ningún vértice cuenta dos veces.
- **Área exacta**: término del cordón (shoelace) más 2/3 del triángulo `P0 P1 P2` por curva, que es el área entre
  una parábola y su cuerda. Test: coincide al 0,2 % con el relleno por barrido en 7 glifos, y el agujero de la
  «o» resta.

## Atlas

- 112 caracteres a 48 px/em, con 6 px de margen de distancia, empaquetados por estantes en 512 × 512.
- Dos canales: SDF (128 = borde) y cobertura con 4 × 4 muestras por píxel.
- Se construye en unos 0,6 s al abrir la demo.
- Para acelerar, se descarta un segmento si la caja de su triángulo de control ya está más lejos que el mejor
  candidato.

## Shader

`fwidth(d)` da cuánto cambia la distancia en un píxel de pantalla, y el `smoothstep` corta con ese ancho. El borde
mide siempre un píxel, se haga el zoom que se haga. Peso y contorno solo mueven el umbral. En modo cobertura, el
alfa es la cobertura interpolada: al ampliar se ve borrosa y a bloques.

Medido (test): con zoom ×8 a 24 px/em, comparando con el contorno real, el SDF falla 864 muestras y la cobertura
1548. El SDF redondea algo las esquinas muy agudas; la cobertura emborrona todos los bordes.

## Tests (`DevTools.VectorGraphics.Tests`)

- Métricas y `cmap` con sentido: ASCII imprimible completo, la «o» con 2 contornos, la «B» con 3.
- 101 glifos (también compuestos): contornos cerrados y límites iguales a los de la cabecera.
- Distancia a curva contra muestreo denso.
- Área exacta contra relleno por barrido.
- SDF coherente con la cobertura salvo en bordes, y variación de como mucho un píxel por píxel.
- SDF mejor que cobertura con zoom ×8.
- Avance de texto por glifo y por línea.

## Idea tomada

Sebastian Lague, *Coding Adventure: Rendering Text*.
