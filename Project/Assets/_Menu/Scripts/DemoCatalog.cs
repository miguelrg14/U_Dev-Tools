// Miguel Rodríguez Gallego
using UnityEngine;

namespace DevTools.Menu
{
    /// <summary>
    ///     Single place to register the demos. Scene names must match the scenes in the build profile
    ///     (menu <c>Lab/Rebuild scenes and build settings</c> adds them).
    /// </summary>
    public static class DemoCatalog
    {
        public const string MenuScene = "MainMenu";
        public const string AppTitle = "Dev Tools";
        public const string AppSubtitle = "Tools for building, debugging and presenting Unity projects";
        public const string Author = "Miguel Rodríguez Gallego";

        public const string Debugging = "Debugging";
        public const string Runtime = "Runtime";
        public const string Media = "Media";
        public const string Authoring = "Authoring";

        public static readonly string[] Categories = { Debugging, Runtime, Authoring, Media };

        public static string CategoryBlurb(string category) => category switch
        {
            Debugging => "Seeing what the code is doing",
            Runtime => "Changing a running game",
            Authoring => "Making and checking content",
            _ => "Sound, video and presentation",
        };

        public static Color CategoryColor(string category) => category switch
        {
            Debugging => new Color32(96, 190, 235, 255),
            Runtime => new Color32(184, 146, 236, 255),
            Authoring => new Color32(120, 210, 150, 255),
            _ => new Color32(240, 186, 90, 255),
        };

        public static readonly DemoInfo[] Demos =
        {
            new DemoInfo("01", "Visual Debug", "Immediate-Mode Drawing", Debugging,
                "Draw points, arrows, circles and text from any script in one line, in the game and in builds, for one frame or for a few seconds. The same calls can record an algorithm step by step to play back, scrub and save.",
                "VD_VisualDebug",
                new[] { "Tab: live gizmos / recorded algorithm  ·  click: select an agent",
                        "Left / Right: step  ·  Space: play" },
                "In Live, every arrow, line and label is one Draw call from the demo's Update; the trails are points with a " +
                "1.5 s duration and fade on their own. In Recorded, step through a convex hull: yellow is the candidate, red " +
                "the turn that gets popped, faded green the lower chain kept from earlier steps.",
                "Sebastian Lague, \"Visual Debug\" and his drawing library in \"Smoke Simulation\""),

            new DemoInfo("02", "Vector Graphics", "Anti-aliased Shapes · Text", Debugging,
                "A TrueType font read straight from its bytes: outlines of lines and quadratic curves, composite glyphs, the character map. Its glyphs are baked into a signed distance field atlas and drawn as text that stays sharp at any zoom, next to the same atlas read as plain coverage.",
                "VG_VectorGraphics",
                new[] { "Wheel: zoom  ·  middle drag: pan  ·  Shift+R: reset view",
                        "Type a character in the panel to see its outline" },
                "Zoom far into the small text: the distance field keeps a one-pixel edge, coverage turns into blurry blobs. " +
                "On the big glyph, white dots start segments and orange dots are curve control points. Weight and outline " +
                "only move the threshold the shader cuts the field at.",
                "Sebastian Lague, \"Coding Adventure: Rendering Text\""),

            new DemoInfo("03", "Runtime C#", "Scripting at Runtime", Runtime,
                "A particle fountain whose rule is C# typed while the game runs. A small C# subset is parsed, type-checked and turned into a System.Linq.Expressions tree, which compiles to a delegate as fast as the same rule written in C#. A console runs single lines and every setting is a live variable.",
                "RC_RuntimeCSharp",
                new[] { "Type in the rule box: it recompiles on every key",
                        "Console: type a line and press Enter  ·  presets on top" },
                "Break the rule on purpose: the error shows its line and the particles keep the last rule that compiled. " +
                "Write while (true) { } and the loop budget stops it instead of freezing the game. In the console try " +
                "Gravity = new Vector2(3, -6) or Count = 5000 and watch the live variables change.",
                "Sebastian Lague, \"Runtime C# Test\""),

            new DemoInfo("04", "Audio Visualiser", "FFT · Spectrum", Media,
                "A track synthesised in code, or the microphone, analysed with the project's own FFT: spectrum on a log frequency axis, scrolling spectrogram, and beats picked from the flux of the kick drum's band. Because the track is made here, every detected beat is checked against the kick that caused it.",
                "AV_AudioVisualiser",
                new[] { "Panel: source, track tempo, sensitivity, FFT size, window" },
                "Watch the bottom graph: the orange flux jumps at every kick and the dot marks a beat when it clears the " +
                "white threshold. The panel shows how far the last beat landed from its kick. Turn the window off and the " +
                "spectrum smears; pick 4096 and the low notes separate but the spectrogram blurs in time.",
                "Sebastian Lague, \"Audio Experiments\""),

            new DemoInfo("05", "Capture Tools", "Frame Capture · GIF", Media,
                "Records a seamless looping GIF of a turntable scene with the project's own encoder: median-cut palette refined by k-means, Floyd–Steinberg dithering and LZW. The animation runs on a frame-locked clock while recording, frames are rendered at twice the size and averaged, read back from the GPU without stalling, encoded off the main thread, then read back from the file and played here.",
                "CT_CaptureTools",
                new[] { "Right drag: orbit (with the keyframed orbit off)", "Middle drag: pan", "Wheel: zoom", "Panel: size, frame rate, colours, dithering, supersampling, record" },
                "Each block bobs with a different ease and comes back to rest within the loop, and the camera ends where it " +
                "started a full turn later, so the GIF loops without a seam. Try 16 colours with and without dithering: " +
                "bands become fine grain.",
                "Sebastian Lague, \"VidTools\""),

            new DemoInfo("06", "Calendar Widget", "UI Toolkit · Dates", Media,
                "A month calendar built as a UI Toolkit element, so the same widget works in game UI and in editor windows (Window > Dev Tools > Calendar). The date maths is written from scratch: days counted from 1970 through 400-year eras, ISO week numbers, Easter by the computus, events repeating by iCalendar-style rules, and range selection by mouse and keyboard.",
                "CW_CalendarWidget",
                new[] { "Click a day, then another: select a range", "Shift-click: move the nearer end", "Arrows, Page Up/Down, Home/End: move; Enter: pick; T: today; Esc: clear", "Panel: language, week numbers, agenda, add events" },
                "Switch the language: names change, and EN-US starts the week on Sunday. The 31st-of-the-month backup " +
                "skips short months, the board meets on the last Thursday, the leap-day birthday only shows in leap " +
                "years, and Easter moves the holidays every year. Working days leave out weekends and holidays.",
                "Sebastian Lague, \"Calendar\""),
            new DemoInfo("07", "Frame Profiler", "Instrumentation · Frame Budget", Debugging,
                "An in-game profiler written from scratch, measuring a small town of walkers. Named, nested sections are timed every frame without allocating; each frame is a bar split by system against the 60 and 30 fps budgets, spikes are caught and held, and the tree of a frame shows calls, total and self time, and memory allocated. Each system has a cheap way and a costly one to switch between.",
                "FP_FrameProfiler",
                new[] { "1: neighbours by grid / every pair  ·  2: labels pooled / new strings  ·  3: autosave  ·  4: save by builder / by adding strings", "Space: hold the graph  ·  panel: walkers, paths per frame, last frame or spike tree" },
                "Switch off the grid with 2,000 walkers and the blue steering bar climbs past the budget: testing every pair is " +
                "n². New strings for labels make the heap grow every frame, and every so often a yellow mark shows a garbage " +
                "collection. The autosave is a red spike every 3 s: the profiler holds that frame, so its tree can be read after.",
                "Unity's Profiler and ProfilerMarker; Tracy (Bartosz Taudul); Casey Muratori, Handmade Hero"),
            new DemoInfo("08", "Asset Validator", "Content Rules · Fixes", Authoring,
                "Rules that keep a project in shape: naming, texture sizes and Read/Write, audio streaming, mesh budgets, missing references, duplicates and assets nothing in the build uses. Each rule can fix what it finds. Here they run on a made-up project with known problems; in the editor the same rules scan the real one (Window > Dev Tools > Asset Validator).",
                "AV_AssetValidator",
                new[] { "Click an asset: its references and users, its issues and their fixes", "F: fix everything that can be fixed  ·  Z: undo  ·  N: new project", "Panel: rules on and off, problems of each kind" },
                "Fix everything and watch what is left: missing references, odd texture sizes, heavy meshes and unused " +
                "assets need a person. Renamed assets keep every reference, because references are by GUID; duplicates " +
                "are merged into the original, and texture memory drops as sizes and Read/Write are fixed.",
                "Unity's AssetPostprocessor and Project Auditor; studio naming conventions"),
            new DemoInfo("09", "Graph Editor", "Nodes · Compiled Graphs", Authoring,
                "A node editor that makes textures, written from scratch: typed ports, wires that refuse loops and colours flowing into numbers, a preview on every node, undo and redo, and saving as text. After each change the graph is compiled into a flat program of steps, which fills every preview over ten times faster than walking the graph.",
                "GE_GraphEditor",
                new[] { "Drag from an output to an input: connect  ·  drag a wire off an input: disconnect", "Right click: add a node  ·  Del: delete  ·  Ctrl+Z / Ctrl+Y: undo, redo", "1-4: marble, rings, clouds, empty  ·  wheel: zoom  ·  middle drag: pan" },
                "Try to wire the Output back into an early node: the loop is refused and the wire turns red. Mix gives a " +
                "number while numbers come in, so it can feed a Sine; wire a colour into it and the Sine stops accepting " +
                "it. Drag a slider and the previews follow every frame.",
                "Unity's Shader Graph; Blender's node editor; Inigo Quilez on value noise"),
            new DemoInfo("10", "Level Brush", "Placement · Poisson Discs", Authoring,
                "A brush for dressing levels: paint trees, rocks and bushes on a terrain, each kind with its own spacing, steepest slope and height range. Every dab throws darts and keeps those that pass the rules and stand far enough from everything else, so painting over the same spot fills the gaps and then stops. Strokes undo and redo, the ground turns red where the chosen kind may not go, and each kind is drawn as one merged mesh.",
                "LB_LevelBrush",
                new[] { "Left drag: paint  ·  Shift or E: erase  ·  Alt with erase: only this kind", "1, 2, 3: tree, rock, bush  ·  [ ]: brush size  ·  Ctrl+Z / Ctrl+Y: undo, redo", "Right drag: orbit  ·  middle drag: pan  ·  wheel: zoom" },
                "Paint trees over a steep slope: none go there, and the panel counts the darts turned down for slope. " +
                "Keep painting the same spot and the count stops growing once it is full. Raise a kind's spacing and new " +
                "paint keeps the wider gap; the red ground follows the rules as the sliders move.",
                "Bridson, \"Fast Poisson disk sampling\" (2007); level art scatter tools in Unity and Unreal"),
            new DemoInfo("11", "Entity Component System", "Archetypes · Data-Oriented Design", Runtime,
                "An entity component system written from scratch. Entities are numbers; their data lives in 16 KB chunks, one array for each kind of component, grouped by exactly which kinds they have. Up to a million sparks catch fire from each other, and being on fire is a component they gain and lose.",
                "EC_Ecs",
                new[] { "Left drag: set fire  ·  Right drag: protect", "Space: pause  ·  R: start again", "Panel: how many sparks, how fire spreads, and the race against plain objects" },
                "Watch the bars under the picture while fire spreads: each is a chunk of memory, and blue ones turn into orange and purple as sparks change archetype. " +
                "Only the last of each colour is ever part empty. Then press Move in four ways: the same sum over the same number of things, kept as objects or as components.",
                "Unity Entities, Bevy and flecs; Mike Acton, \"Data-Oriented Design and C++\" (CppCon 2014)"),
            new DemoInfo("12", "Timeline", "Cutscenes · Clips · Curves", Authoring,
                "An editor for cutscenes, written from scratch, with a short film already in it. Shots that mix when they overlap, titles, fades, signals and curves; clips that are moved, trimmed, cut and catch each other's edges. The picture depends only on the time, so jumping to a moment and playing up to it give the same.",
                "TL_Timeline",
                new[] { "Space: play  ·  drag on the seconds: go there  ·  arrows: one frame", "Drag a clip or its edges  ·  S: cut  ·  Del: delete  ·  K: new here  ·  double click a curve: key", "V: from outside, to place the cameras  ·  Ctrl+Z / Ctrl+Y  ·  wheel: zoom in time" },
                "Drag The lamp over The keeper: where they overlap, one camera glides into the other. Cut a shot in two and " +
                "nothing changes until you touch one half. Open Boat and move a key: the curve never goes past its keys. " +
                "From outside, choose a shot and make it start and end at your own view.",
                "Unity Timeline and Cinemachine; Fritsch & Carlson, \"Monotone Piecewise Cubic Interpolation\" (1980)"),
            new DemoInfo("13", "Game Console", "Commands · Completion · Scripts", Debugging,
                "A console for games, written from scratch. Mark a method or a field and it can be typed, with its arguments read by their types. It offers what can come next, points at mistakes before you press Enter, and runs small scripts that wait, repeat and use what other commands give back.",
                "GC_GameConsole",
                new[] { "Enter or click: write  ·  Esc: leave the line", "Tab: complete  ·  up and down: choose, or lines from before", "Click a thing: put its name in the line", "Right drag: orbit  ·  wheel: zoom" },
                "Write sp and Tab, then d and Tab. Write a wrong word and see it underlined, with what you may have meant. " +
                "Bind a key: bind g { explode (where last) }, press Esc and then G. Run half a million commands: the game does not stop, because each frame runs only some.",
                "Quake's console and its variables; Damerau, \"A Technique for Computer Detection and Correction of Spelling Errors\" (1964)"),
            new DemoInfo("14", "Rewind", "Recording · Time Travel Debugging", Debugging,
                "A debugger that records a game and goes back in it. Every field of every object is kept each tick in little memory; drag to any moment, ask when something happened and who did it, take the controls from there, and check that a second run repeats the first. The game is a small market with three bugs planted in it.",
                "RW_Rewind",
                new[] { "Space: play or pause  ·  J, K, L: back, stop, on  ·  arrows: one tick, with Shift a second  ·  M: speed", "Drag the timeline  ·  wheel: zoom  ·  right drag: slide  ·  F: all of it", "Click: choose  ·  N, P: next and previous match  ·  T: trails", "B: branch  ·  then W A S D: steer the chosen one  ·  right click: send a guard" },
                "Press 1 The wall, then step with the arrows: somebody is inside a hedge or the stone wall for one tick, and the field says which part of the game put them there. " +
                "Fix it and ask again. Plant outside dice and check: the first field that parts is found by halving. Branch, send a guard elsewhere and compare with the ghost.",
                "The replays of Quake and StarCraft; time travel debugging in rr; recorders such as Unreal's Rewind Debugger"),
        };

        public static bool TryGet(string scene, out DemoInfo demo)
        {
            foreach (var d in Demos)
            {
                if (d.Playable && d.Scene == scene)
                {
                    demo = d;
                    return true;
                }
            }
            demo = default;
            return false;
        }
    }
}
