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

        public static readonly string[] Categories = { Debugging, Runtime, Media };

        public static string CategoryBlurb(string category) => category switch
        {
            Debugging => "Seeing what the code is doing",
            Runtime => "Changing a running game",
            _ => "Sound, video and presentation",
        };

        public static Color CategoryColor(string category) => category switch
        {
            Debugging => new Color32(96, 190, 235, 255),
            Runtime => new Color32(184, 146, 236, 255),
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
                "Record frames, GIFs and turntables of a scene for READMEs and videos.",
                null, null, null, "Sebastian Lague, \"VidTools\""),

            new DemoInfo("06", "Calendar Widget", "UI Toolkit · Dates", Media,
                "A calendar and date picker, with events, for in-game and editor UI.",
                null, null, null, "Sebastian Lague, \"Calendar\""),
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
