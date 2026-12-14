# Dev Tools

[![CI](https://github.com/miguelrg14/U_Dev-Tools/actions/workflows/ci.yml/badge.svg)](https://github.com/miguelrg14/U_Dev-Tools/actions/workflows/ci.yml)
[![Unity 6000.7.0f1](https://img.shields.io/badge/Unity-6000.7.0f1-black?logo=unity)](https://unity.com/releases/editor/archive)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

Tools for building, debugging and presenting Unity projects, written from scratch (C#, URP): immediate-mode debug drawing, vector graphics, runtime C#, an audio visualiser, capture tools and UI widgets. All in one project, all started from one menu.

Each demo starts from an idea I studied elsewhere, often one of Sebastian Lague's Coding Adventures. I write it again from zero with my own architecture, tests and measurements, and add something the original does not have.

## Demos

| # | Technique | Demo | Status |
|---|-----------|------|--------|
| 01 | Immediate-mode drawing | Visual debug | Planned |
| 02 | SDF shapes and text | Vector graphics | Planned |
| 03 | Scripting at runtime | Runtime C# | Planned |
| 04 | FFT · spectrum | Audio visualiser | Planned |
| 05 | Frame capture · GIF | Capture tools | Planned |
| 06 | UI Toolkit | Calendar widget | Planned |

Every demo has a help panel (**H**), a settings panel on the right, and **Esc** to return to the menu.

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
    _Shared/                    Code reused by every demo: skin, settings panel, charts, shape drawing, cameras, input
Documentacion/                  Study notes for each demo (Spanish)
docs/media/                     Screenshots for this README
```

## References

- Sebastian Lague, [Coding Adventures](https://www.youtube.com/@SebastianLague) and [his repositories](https://github.com/SebLague): the starting ideas of several demos. No code from them is used.

All code and assets: Miguel Rodríguez Gallego, [MIT License](LICENSE).
