# Dev Tools

[![CI](https://github.com/miguelrg14/U_Dev-Tools/actions/workflows/ci.yml/badge.svg)](https://github.com/miguelrg14/U_Dev-Tools/actions/workflows/ci.yml)
[![Unity 6000.7.0f1](https://img.shields.io/badge/Unity-6000.7.0f1-black?logo=unity)](https://unity.com/releases/editor/archive)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

Tools for building, debugging and presenting Unity projects, written from scratch (C#, URP): immediate-mode debug drawing, vector graphics, runtime C#, an audio visualiser, capture tools and UI widgets. All in one project, all started from one menu.

Each demo starts from an idea I studied elsewhere, often one of Sebastian Lague's Coding Adventures. I write it again from zero with my own architecture, tests and measurements, and add something the original does not have.

## Demos

| # | Technique | Demo | Status |
|---|-----------|------|--------|
| 01 | Immediate-mode drawing · recorded steps | Visual debug | ✅ |
| 02 | TrueType parsing · distance-field text | Vector graphics | ✅ |
| 03 | C# subset compiled to expression trees · console | Runtime C# | ✅ |
| 04 | FFT · spectrum | Audio visualiser | Planned |
| 05 | Frame capture · GIF | Capture tools | Planned |
| 06 | UI Toolkit | Calendar widget | Planned |

Every demo has a help panel (**H**), a settings panel on the right, and **Esc** to return to the menu.

## Screenshots

| **01 · Visual debug: live** | **01 · Visual debug: recorded** |
|---|---|
| ![Agents in a box with velocity arrows, fading trails, and the selected one with its perception circle, lines to its neighbours and a label](docs/media/01_visual_debug.png) | ![A convex hull half built: points, the finished lower chain faded green, the upper chain in blue and a popped turn in red](docs/media/01_visual_debug_replay.png) |
| **02 · Vector graphics** | **02 · The same atlas zoomed: distance field, then coverage** |
| ![The outline of a large g with its on-curve and control points, next to a paragraph at three sizes and a big Aa](docs/media/02_vector_graphics.png) | ![Small text zoomed many times: sharp edges from the distance field](docs/media/02_vector_graphics_sdf_zoom.png) ![The same text from plain coverage: soft, blocky edges](docs/media/02_vector_graphics_coverage_zoom.png) |
| **03 · Runtime C#** | |
| ![A swirl of particles from a script typed in the panel, with the console and the live variables beside it](docs/media/03_runtime_csharp.png) | |

## Highlights

- **Visual debug (01).** `Draw.Line`, `Arrow`, `Point`, `Circle`, `Rect` and `Text`, callable in one line from any script, drawn in the game and in builds rather than only in the Scene view. A shape lasts one frame or a given number of seconds. One-frame shapes expire by frame number, so they still clear while the game is paused, and timed ones by unscaled time. Commands are structs in a list compacted in place: 60 frames of 10 000 lines allocate 0 bytes (measured in a test). A renderer creates itself when a scene loads, clears expired shapes before any other Update, and builds one mesh after every LateUpdate. The same calls can record instead: an algorithm marks its steps with `Draw.Step`, and shapes marked to persist stay, faded, in later steps. The demo records a monotone-chain convex hull: 28 points give 102 steps. Recordings save to a small binary file and load back exactly. The hull is checked against a brute-force hull on 100 random sets.
- **Vector graphics (02).** A TrueType reader written from the format: the table directory, `head`, `maxp`, `hhea`, `hmtx`, `loca`, the character map (formats 4 and 12) and `glyf` outlines, both simple (flags, delta-coded coordinates, implied on-curve points between two control points) and composite (offsets and 2 × 2 transforms). Every glyph is baked into an atlas twice: as a signed distance field, with the exact distance to each quadratic from the real roots of a cubic and the sign from scanline winding, and as 4 × 4 supersampled coverage. The shader cuts the field with a smoothstep one screen pixel wide, so text stays sharp however far you zoom; weight and outline just move the cut. Zoomed eight times at 24 px/em, the field gets 864 samples wrong against the true outline and coverage 1548. The exact area of an outline (shoelace plus two thirds of each curve's control triangle) matches its scanline fill to 0.2 %. The font is Inter, under the SIL Open Font License.
- **Runtime C# (03).** A C# subset typed while the game runs: locals with `var` or a type, `if`, `while`, `for`, `break`, `continue`, `return`, every arithmetic, comparison, logical and compound operator, `++` and `--`, the ternary operator, member access, method calls with overload resolution, and `new`. It is parsed by recursive descent and type-checked into a System.Linq.Expressions tree (with C#'s implicit conversions and Unity's operators), then compiled into a delegate. The rule of 2000 particles runs 200 000 times in 17.6 ms where the same rule written in C# takes 17.0 ms. Names resolve to locals, parameters, then the fields and methods of an implicit `this`, so a script can say `p.Velocity += Gravity * dt`. Writing a field of a struct that lives in a field (`p.Velocity.y *= -1`) works in place; writing into a copy returned by a property is refused. Errors carry their line and the last rule that compiled keeps running. Every loop spends from a budget of a million turns, so `while (true) {}` throws instead of freezing the game. A console runs single lines and prints their value, and the world's fields are shown live.
- **Modular project.** Each demo is its own assembly (`.asmdef`) and namespace, depends only on `DevTools.Shared`, and keeps its logic under `Scripts/Core` so the EditMode tests run it without a scene.

## Tests

| Assembly | What it checks |
|----------|----------------|
| `DevTools.VisualDebug.Tests` | A one-frame shape survives a second pass in its frame and goes the next frame even with time stopped; a timed shape lasts its duration; 60 frames of 10 000 lines allocate nothing; a recording keeps each step, goes live again once stopped, and shows persisted shapes faded in later steps only; a recording saves and loads back equal, and a wrong file is refused; the hull equals a brute-force hull on 100 random sets, runs counter-clockwise without collinear points, and pops at most once per point and chain; arrow heads scale with short arrows and stop growing on long ones |
| `DevTools.VectorGraphics.Tests` | The font's metrics and character map read sensibly (all printable ASCII mapped, an o has two contours, a B three); every contour of 101 glyphs, accented composites included, closes and matches the bounds stored in its header; distance to a curve is never more than to 20 000 samples on it and at most 1e-3 less; the scanline-filled area of seven glyphs matches the exact area to 0.2 % and a hole counts against it; the distance field agrees with coverage except on edge pixels and changes by at most one pixel per pixel; zoomed ×8 the field misses fewer samples of the true outline than coverage; text advances glyph by glyph and line by line |
| `DevTools.RuntimeCSharp.Tests` | Arithmetic follows C#'s precedence and types (int division, float promotion, string concatenation, the ternary operator); locals, loops, `break`, `continue` and compound operators give the right sums; scripts reach fields, methods, statics, constructors and Unity operators, write struct fields in place and leave local copies alone; eight kinds of mistake are reported with their line; an endless loop throws within the budget, a long one under it finishes, and the particles go on without a failed rule; `&&` and `\|\|` skip their right side; every preset compiles, keeps its particles on screen and fits the editor; a compiled rule gives the same result as C# and runs under twice its time |

## How to run

1. Open the `Project/` folder with Unity Hub (Unity 6000.7.0f1).
2. Open `Assets/_Menu/Scenes/MainMenu.unity` and press Play.

## Adding a demo

1. Create `Assets/NN_Name/` with its own `.asmdef` that references `DevTools.Shared`.
2. Put the logic in plain C# under `Scripts/Core`, so EditMode tests can run it without a scene.
3. Mark the MonoBehaviour that runs the demo with `[DemoScene("SceneName")]`.
4. Fill in its entry in `Assets/_Menu/Scripts/DemoCatalog.cs` with the scene name.
5. Run **Lab → Rebuild scenes and build settings**: it creates the scene and adds it to the build profile.

## Project structure

```
Project/                        Unity project
  Assets/
    _Menu/                      Main menu, demo catalog, help panel, navigation and editor setup
    01_VisualDebug/             One-line debug drawing for builds, and recordings of algorithms to step through
    02_VectorGraphics/          TrueType reader, distance-field atlas and text shader
    03_RuntimeCSharp/           C# subset to expression trees, a particle rule edited live, console
    _Shared/                    Code reused by every demo: skin, settings panel, charts, shape drawing, cameras, input
Documentacion/                  Study notes for each demo (Spanish)
docs/media/                     Screenshots for this README
```

## References

- Sebastian Lague, [Coding Adventures](https://www.youtube.com/@SebastianLague) and [his repositories](https://github.com/SebLague): the starting ideas of several demos. No code from them is used.
- [Inter](https://github.com/rsms/inter) by Rasmus Andersson, the font read by demo 02, under the SIL Open Font License 1.1 (`Project/Assets/02_VectorGraphics/Fonts/Inter-LICENSE.txt`).

All code and assets except the Inter font: Miguel Rodríguez Gallego, [MIT License](LICENSE).
