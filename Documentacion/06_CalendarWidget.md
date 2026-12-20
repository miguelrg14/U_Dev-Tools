# 06 · Calendario

Escena `CW_CalendarWidget` · código en `Project/Assets/06_CalendarWidget`.

## Idea

*Calendar* de Lague generaba imágenes de cada mes con TextMesh. Aquí la idea se convierte en un widget
reutilizable de UI Toolkit (`CalendarView : VisualElement`). Funciona igual en el juego y en una ventana de
editor (`Window > Dev Tools > Calendar`).

## Fechas desde cero

- **Número de día.** Cada fecha es un número de días desde el 1-1-1970. La conversión pasa por eras de 400
  años (146 097 días) con marzo como primer mes, así el 29 de febrero cae al final del año.
- **Día de la semana.** El 1-1-1970 fue jueves.
- **Semana ISO.** Es la del jueves de su semana.
- **Pascua.** Algoritmo anónimo gregoriano (1876).
- **N-ésimo día de la semana del mes**, contando desde el principio o desde el final.

Se comprueba contra `System.DateTime` en 292 560 días (1600–2400).

## Repetición (al estilo de RRULE de iCalendar)

- Diaria, semanal (con días concretos), mensual (por día del mes o por "n-ésimo día de la semana") y anual.
- Intervalo, número de veces, fecha final y días cancelados. El número de veces incluye los cancelados.
- Un evento el día 31 salta los meses que no lo tienen. El 29 de febrero solo vuelve en años bisiestos.
- `Occurrences` salta de una ocurrencia a la siguiente. `PatternMatches` comprueba un día suelto. Los tests
  comparan ambos en 400 reglas aleatorias.

## Widget

- Siempre 6 semanas, para que la altura no cambie entre meses.
- Números de semana ISO, hoy, festivos y puntos de eventos.
- Selección de rango con clic, mayúsculas+clic y teclado.
- Agenda del rango seleccionado.
- Nombres y primer día de la semana según la cultura (EN-US empieza en domingo).
- Estilo en USS, con transiciones.

### Un error real

Con la fuente compartida por defecto, a veces faltaban letras en las capturas: el panel IMGUI añadía glyphs
al atlas y el texto ya generado apuntaba al atlas viejo. El widget usa su propia `FontAsset`, con el atlas
lleno desde el principio. Con eso, 5 capturas seguidas salen idénticas.

## Tests (`DevTools.CalendarWidget.Tests`)

Fechas contra el sistema, bisiestos y meses, n-ésimos días, Pascua, reglas aleatorias, descripción de reglas,
selección, cuadrícula de 6 semanas y días laborables.

## Idea tomada

Sebastian Lague, *Calendar* (`R04`).
