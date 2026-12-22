# Dev Tools

[![CI](https://github.com/miguelrg14/U_Dev-Tools/actions/workflows/ci.yml/badge.svg)](https://github.com/miguelrg14/U_Dev-Tools/actions/workflows/ci.yml)
[![Unity 6000.7.0f1](https://img.shields.io/badge/Unity-6000.7.0f1-black?logo=unity)](https://unity.com/releases/editor/archive)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

Tools for building, debugging and presenting Unity projects, written from scratch (C#, URP): immediate-mode debug drawing, vector graphics, runtime C#, an audio visualiser, capture tools, UI widgets, an in-game profiler, an asset validator, a node graph editor and a level placement brush. All in one project, all started from one menu.

Each demo starts from an idea I studied elsewhere, often one of Sebastian Lague's Coding Adventures. I write it again from zero with my own architecture, tests and measurements, and add something the original does not have.

## Demos

| # | Technique | Demo |
|---|-----------|------|
| 01 | Immediate-mode drawing · recorded steps | Visual debug |
| 02 | TrueType parsing · distance-field text | Vector graphics |
| 03 | C# subset compiled to expression trees · console | Runtime C# |
| 04 | Own FFT · spectrum · onset and tempo detection | Audio visualiser |
| 05 | Frame-locked capture · own GIF encoder · easing and keyframed orbits | Capture tools |
| 06 | UI Toolkit element · own date maths · recurring events | Calendar widget |
| 07 | Nested timing without allocation · frame budget · spikes | Frame profiler |
| 08 | Content rules with fixes · reachability · GUID references | Asset validator |
| 09 | Typed node graph · compiled evaluation · undo | Graph editor |
| 10 | Poisson disc placement · rules per kind · undoable strokes | Level brush |

Every demo has a help panel (**H**), a settings panel on the right, and **Esc** to return to the menu.

## Screenshots

| **01 · Visual debug: live** | **01 · Visual debug: recorded** |
|---|---|
| ![Agents in a box with velocity arrows, fading trails, and the selected one with its perception circle, lines to its neighbours and a label](docs/media/01_visual_debug.png) | ![A convex hull half built: points, the finished lower chain faded green, the upper chain in blue and a popped turn in red](docs/media/01_visual_debug_replay.png) |
| **02 · Vector graphics** | **02 · The same atlas zoomed: distance field, then coverage** |
| ![The outline of a large g with its on-curve and control points, next to a paragraph at three sizes and a big Aa](docs/media/02_vector_graphics.png) | ![Small text zoomed many times: sharp edges from the distance field](docs/media/02_vector_graphics_sdf_zoom.png) ![The same text from plain coverage: soft, blocky edges](docs/media/02_vector_graphics_coverage_zoom.png) |
| **03 · Runtime C#** | **04 · Audio visualiser** |
| ![A swirl of particles from a script typed in the panel, with the console and the live variables beside it](docs/media/03_runtime_csharp.png) | ![A spectrogram of a drum loop, the spectrum as bars with the kick band in orange, and the kick-band flux with a dot on every detected beat](docs/media/04_audio_visualiser.png) |
| **05 · Capture tools** | **05 · The GIF it wrote** |
| ![The turntable scene with the record panel, and the GIF it wrote read back and playing inside the panel, its palette below](docs/media/05_capture_tools.png) | ![A looping turntable GIF: blocks bobbing with six different eases while the camera circles a small sculpture](docs/media/05_turntable.gif) |
| **06 · Calendar widget** | **07 · Frame profiler** |
| ![March 2027 with the Easter holidays marked, event dots from recurring rules, a selected range and the agenda below](docs/media/06_calendar_widget.png) | ![A town of walkers next to a graph of 300 frames split by system, with the 60 and 30 fps lines, spikes marked, and the tree of the last frame in the panel](docs/media/07_frame_profiler.png) |
| **08 · Asset validator** | **09 · Graph editor** |
| ![A made-up project laid out by folder with its references, assets marked by the rules they break, and the list of issues in the panel](docs/media/08_asset_validator.png) | ![A node graph making a marble texture: coordinates, noise, mix, sine, two colours and a gradient, each node with its preview, and the output in the panel](docs/media/09_graph_editor.png) |
| **10 · Level brush** | |
| ![A terrain dressed with trees, rocks and bushes, the slopes and heights where trees may not go tinted red, and the brush rules in the panel](docs/media/10_level_brush.png) | |

## Highlights

- **Visual debug (01).** `Draw.Line`, `Arrow`, `Point`, `Circle`, `Rect` and `Text`, callable in one line from any script, drawn in the game and in builds rather than only in the Scene view. A shape lasts one frame or a given number of seconds. One-frame shapes expire by frame number, so they still clear while the game is paused, and timed ones by unscaled time. Commands are structs in a list compacted in place: 60 frames of 10 000 lines allocate 0 bytes (measured in a test). A renderer creates itself when a scene loads, clears expired shapes before any other Update, and builds one mesh after every LateUpdate. The same calls can record instead: an algorithm marks its steps with `Draw.Step`, and shapes marked to persist stay, faded, in later steps. The demo records a monotone-chain convex hull: 28 points give 102 steps. Recordings save to a small binary file and load back exactly. The hull is checked against a brute-force hull on 100 random sets.
- **Vector graphics (02).** A TrueType reader written from the format: the table directory, `head`, `maxp`, `hhea`, `hmtx`, `loca`, the character map (formats 4 and 12) and `glyf` outlines, both simple (flags, delta-coded coordinates, implied on-curve points between two control points) and composite (offsets and 2 × 2 transforms). Every glyph is baked into an atlas twice: as a signed distance field, with the exact distance to each quadratic from the real roots of a cubic and the sign from scanline winding, and as 4 × 4 supersampled coverage. The shader cuts the field with a smoothstep one screen pixel wide, so text stays sharp however far you zoom; weight and outline just move the cut. Zoomed eight times at 24 px/em, the field gets 864 samples wrong against the true outline and coverage 1548. The exact area of an outline (shoelace plus two thirds of each curve's control triangle) matches its scanline fill to 0.2 %. The font is Inter, under the SIL Open Font License.
- **Runtime C# (03).** A C# subset typed while the game runs: locals with `var` or a type, `if`, `while`, `for`, `break`, `continue`, `return`, every arithmetic, comparison, logical and compound operator, `++` and `--`, the ternary operator, member access, method calls with overload resolution, and `new`. It is parsed by recursive descent and type-checked into a System.Linq.Expressions tree (with C#'s implicit conversions and Unity's operators), then compiled into a delegate. The rule of 2000 particles runs 200 000 times in 17.6 ms where the same rule written in C# takes 17.0 ms. Names resolve to locals, parameters, then the fields and methods of an implicit `this`, so a script can say `p.Velocity += Gravity * dt`. Writing a field of a struct that lives in a field (`p.Velocity.y *= -1`) works in place; writing into a copy returned by a property is refused. Errors carry their line and the last rule that compiled keeps running. Every loop spends from a budget of a million turns, so `while (true) {}` throws instead of freezing the game. A console runs single lines and prints their value, and the world's fields are shown live.
- **Audio visualiser (04).** An iterative radix-2 FFT (bit reversal, precomputed twiddles, in place, no allocation): 83 µs for 1024 points, about 1000 times faster than the definition it is tested against. Magnitudes are scaled so a sine of amplitude A reads A, window included. A Hann window cuts the energy an off-bin tone leaks beyond four bins from 5 % to 0.003 %. Music is synthesised in code (a pitch-swept kick, a noise snare, hats, bass on the off-beats, chords), so the time of every kick is known. Beats are picked from the rise in magnitude across 30–160 Hz, above the recent mean plus 2.5 standard deviations, at a local peak, and placed between blocks with a parabola. At 96, 120 and 138 BPM the detector finds every kick but the very first, with no false beats, about 1 ms from the true time, and the exact tempo. Two wrong turns were measured and fixed. A log-compressed flux made quiet off-beat bass notes count as beats. A band stopping at 75 Hz saw each kick 46 ms late, because the kick only falls into that range as its pitch drops.
- **Capture tools (05).** The demo records a seamlessly looping GIF of itself (the one above). While recording, the animation runs on a frame-locked clock: however long a frame takes, the scene moves exactly one frame interval. A second camera renders each frame at twice the size; `AsyncGPUReadback` returns the pixels without stalling the GPU, and 2×2 blocks are averaged for antialiasing. A thread then encodes them with a GIF89a writer written from scratch. The palette comes from a median cut that splits the box with the largest squared error at its mean, refined by six rounds of k-means; pictures with 256 colours or fewer keep them exactly. Floyd–Steinberg dithering cuts the error of 8×8 block averages from 7.7 to 1.9 with 8 colours. LZW codes grow from 9 to 12 bits and clear at 4096 entries. Every motion closes the loop: eases go out and back, and a Catmull-Rom orbit through four keys ends a full turn later with the same speed it started with. The file is read back with the project's own decoder and played in the panel; Windows' own GIF decoder reads the test files with the same pixels.
- **Calendar widget (06).** A month calendar built as a UI Toolkit `VisualElement`, so the same widget runs in game UI and in an editor window. The date maths is written from scratch: days counted from 1970 through 400-year eras, checked against `System.DateTime` for 292,560 days (1600–2400), with ISO week numbers and Easter by the computus. Events repeat by iCalendar-style rules (interval, weekdays, nth or last weekday of the month, count, end date, cancelled days); 400 random rules match a day-by-day check. Range selection works by click, shift-click and keyboard; names and the first day of the week follow the culture. The widget brings its own font asset with its atlas filled up front: with the shared default font, glyphs added later by other UI made some captures lose letters.
- **Modular project.** Each demo is its own assembly (`.asmdef`) and namespace, depends only on `DevTools.Shared`, and keeps its logic under `Scripts/Core` so the EditMode tests run it without a scene.

- **Frame profiler (07).** An in-game profiler written from scratch, so it also works in a WebGL build. Named, nested sections are timed with `Stopwatch` timestamps into reused arrays, so measuring allocates nothing (10,000 sections, 0 bytes). Each frame becomes a bar split by system against the 60 and 30 fps lines; percentiles, the 1 % low and spikes (over twice the median of the frames before) are computed from a ring of 300 frames, and a spike is held so its tree can be read later: calls, total and self time, and memory. Mono's per-thread allocation counter always reads 0, so allocation is measured as heap growth. A town of walkers gives it something to measure, each system with a cheap and a costly way. Its tests found a real bug: the grid counting sort put each walker into the next cell's slot, and only comparing it against every pair showed it. Saving 1,500 walkers by adding strings takes 886 ms against 15 ms with one reused builder.

- **Asset validator (08).** Rules that keep content in shape, each able to fix what it finds: missing references, duplicates (references moved to the original, the copy deleted), naming (renamed without taking another path), powers of two, texture budgets by folder, Read/Write, audio streaming, triangle budgets, and assets no scene in the build reaches. The core works on plain data with references by GUID, filled from the AssetDatabase in the editor (Window > Dev Tools > Asset Validator) or from a made-up project in the demo. That project is generated clean, then given known problems, and the tests check the validator finds exactly those for 20 seeds, no more and no fewer. Fixing everything cuts texture memory from 190 to 86 MB and leaves only what needs a person; 5,150 assets are checked in 17 ms. Run on this repository by an editor test, it found 11 dead references in the assets the URP template created, scripts and shaders URP no longer ships, which Unity skips silently. Scenes, prefabs and materials are read as YAML for every GUID, because the AssetDatabase only lists dependencies that exist.

- **Graph editor (09).** A node editor that makes textures, written from scratch. Ports are typed: a colour never flows into a number, and Add, Multiply and Mix give a colour only when one comes in, so a connection is checked by trying it and checking the whole graph, since one colour can reach a number two nodes on. A wire that would close a loop is refused, with the reason shown. Every change can be undone: the graph is saved as text before each edit, and a slider drag counts as one. After each change the graph is compiled for each node into a flat program of register steps, in depth-first order and without the nodes that do not feed it; it fills a 256 × 256 texture 15 to 27 times faster than walking the graph, enough to redraw every node's preview each frame while a slider moves. A test that checked the evaluation order found my own preset had a refused connection, which is where the generic nodes came from.

- **Level brush (10).** A brush for dressing levels: paint trees, rocks and bushes on a terrain, each kind with its spacing, steepest slope, height range, scale and whether it leans with the ground. Each dab throws darts in the brush and keeps those that pass the rules and stand far enough from everything (Poisson disc sampling by rejection, neighbours through a spatial hash), so painting one spot again fills the gaps and then stops: 46, 55, 60… 69 bushes after 30 dabs, under the hexagonal packing limit. The panel says why the last dab's darts were turned down, and the ground turns red where the chosen kind may not go. Strokes undo and redo. The brush follows the mouse with a ray marched over the heightfield and refined by bisection; a test caught it passing through thin ridges between steps. Instancing showed nothing in the build, because no material kept the instanced shader variant, so each kind is merged into one mesh when it changes. With 1,500 things placed, a dab takes 0.7 ms.

## Tests

| Assembly | What it checks |
|----------|----------------|
| `DevTools.VisualDebug.Tests` | A one-frame shape survives a second pass in its frame and goes the next frame even with time stopped; a timed shape lasts its duration; 60 frames of 10 000 lines allocate nothing; a recording keeps each step, goes live again once stopped, and shows persisted shapes faded in later steps only; a recording saves and loads back equal, and a wrong file is refused; the hull equals a brute-force hull on 100 random sets, runs counter-clockwise without collinear points, and pops at most once per point and chain; arrow heads scale with short arrows and stop growing on long ones |
| `DevTools.VectorGraphics.Tests` | The font's metrics and character map read sensibly (all printable ASCII mapped, an o has two contours, a B three); every contour of 101 glyphs, accented composites included, closes and matches the bounds stored in its header; distance to a curve is never more than to 20 000 samples on it and at most 1e-3 less; the scanline-filled area of seven glyphs matches the exact area to 0.2 % and a hole counts against it; the distance field agrees with coverage except on edge pixels and changes by at most one pixel per pixel; zoomed ×8 the field misses fewer samples of the true outline than coverage; text advances glyph by glyph and line by line |
| `DevTools.RuntimeCSharp.Tests` | Arithmetic follows C#'s precedence and types (int division, float promotion, string concatenation, the ternary operator); locals, loops, `break`, `continue` and compound operators give the right sums; scripts reach fields, methods, statics, constructors and Unity operators, write struct fields in place and leave local copies alone; eight kinds of mistake are reported with their line; an endless loop throws within the budget, a long one under it finishes, and the particles go on without a failed rule; `&&` and `\|\|` skip their right side; every preset compiles, keeps its particles on screen and fits the editor; a compiled rule gives the same result as C# and runs under twice its time |
| `DevTools.AudioVisualiser.Tests` | The FFT matches the definition and keeps the signal's energy (Parseval); a sine reads its amplitude in its bin with or without the window, and the window cuts leakage over a hundredfold; the FFT is over 50 times faster than the definition; at three tempos the detector finds over 90 % of the kicks, adds under 10 % extra beats, lands within 8 ms on average and gets the tempo within 0.5 BPM; silence and a steady tone give no beats; the same seed gives the same track |
| `DevTools.CaptureTools.Tests` | LZW round-trips 2-, 4- and 8-bit data through many dictionary resets and packs runs tenfold; a five-colour animation comes back pixel for pixel with its delays and loop count; palette error falls from 8 to 256 colours; dithering keeps local averages three times closer; eases start and end in place, in-out ones are symmetric, out-back overshoots by 10 %; the orbit passes through its keys with continuous speed and loops a full turn on; downsampling averages blocks and flips rows; 30 frames of 400×250 encode in under 3 s |
| `DevTools.CalendarWidget.Tests` | Day numbers, weekdays and ISO weeks match the system calendar for eight centuries; leap years and month arithmetic; nth weekdays; Easter matches published dates and is always a Sunday from 22 March to 25 April; 400 random recurrence rules match a day-by-day check; rules described in words; range selection; month grids of six weeks; working days skip weekends and holidays |
| `DevTools.FrameProfiler.Tests` | Nested sections make a tree with calls, total and self times; an unclosed section is closed and counted; the history keeps the last frames in order; percentiles and the 1 % low; a spike stands out from the frames before it and only that frame; measuring allocates nothing once warm, and sees who allocates; the real clock measures 3 ms; the town's cheap ways allocate nothing and its costly ones do; the grid pushes walkers exactly as testing every pair; both saves write the same text and the builder is over twice as fast; paths go around walls in unit steps |
| `DevTools.AssetValidator.Tests` | The clean project passes every rule; the validator finds exactly the seeded problems for 20 seeds; fixing all leaves only what needs a person and a second pass fixes nothing; fixes keep everything in use and break no reference; duplicates are merged into the original; names are suggested and a rename never takes another path; texture memory follows the import settings; reachability matches a fixed point; 5,000 assets are checked in under a second. In the editor: this project's content has no missing references, every build scene is found, and a material's textures are its references |
| `DevTools.GraphEditor.Tests` | Connections are refused for the same node, a loop, a wrong type or a missing port, also when a colour would reach a number through a generic node; an input takes one edge; 400 random connections never make a loop and stay well typed; the order puts each node after its inputs and leaves dead nodes out; the compiled program matches walking the graph on every node of every preset; nodes compute what they say; noise stays in range and has no jumps; saving and loading gives the same graph; 40 random edits undo and redo through the same states; the compiled preview is over 3 times faster |
| `DevTools.LevelBrush.Tests` | The ground is read between samples and its normals lean the right way; a ray stops on the ground and never passes under it; after 300 random strokes no two things stand closer than allowed (checked against every pair); everything follows its kind's rules and stands on the ground; painting one spot fills and then stops, under the packing limit; erasing takes exactly what is inside the brush, of all kinds or one; 25 strokes undo and redo through the same states; the same strokes give the same level; the spatial hash finds what a brute force search finds; a dab is under 30 ms on a crowded level |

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
    04_AudioVisualiser/         FFT, synthesised track, spectrum, spectrogram, beat and tempo detection
    05_CaptureTools/            GIF encoder and decoder, palette, dithering, easing, keyframed orbit, recorder
    06_CalendarWidget/          Date maths, recurrence rules, range selection, UI Toolkit calendar, editor window
    07_FrameProfiler/            Recorder (nested timing, history, percentiles, spikes, trees), a town to measure, graph and tree
    08_AssetValidator/           Rules and fixes over plain data, a made-up project with known problems, project scanner and editor window
    09_GraphEditor/             Typed graph without loops, undo, compiled programs, value noise, the node editor
    10_LevelBrush/              Heightfield and raycast, Poisson disc placement with rules, undoable strokes, merged meshes
    _Shared/                    Code reused by every demo: skin, settings panel, charts, shape drawing, cameras, input
Documentacion/                  Study notes for each demo (Spanish)
docs/media/                     Screenshots for this README
```

## References

- Sebastian Lague, [Coding Adventures](https://www.youtube.com/@SebastianLague) and [his repositories](https://github.com/SebLague): the starting ideas of several demos. No code from them is used.
- Robert Bridson, "Fast Poisson Disk Sampling in Arbitrary Dimensions" (SIGGRAPH 2007): the spacing rule of demo 10.
- Bartosz Taudul, [Tracy](https://github.com/wolfpld/tracy), and Unity's Profiler and `ProfilerMarker`: the model for the nested sections of demo 07.
- [Inter](https://github.com/rsms/inter) by Rasmus Andersson, the font read by demo 02, under the SIL Open Font License 1.1 (`Project/Assets/02_VectorGraphics/Fonts/Inter-LICENSE.txt`).

All code and assets except the Inter font: Miguel Rodríguez Gallego, [MIT License](LICENSE).
