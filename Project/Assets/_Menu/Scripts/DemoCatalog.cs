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
                "Draw points, arrows, shapes and text from any script in one line, in the game and in builds.",
                null, null, null, "Sebastian Lague, \"Visual Debug\" and his drawing library in \"Smoke Simulation\""),

            new DemoInfo("02", "Vector Graphics", "Anti-aliased Shapes · Text", Debugging,
                "Lines, curves and text drawn with signed distance functions, crisp at any zoom.",
                null, null, null, "Sebastian Lague, \"Coding Adventure: Rendering Text\""),

            new DemoInfo("03", "Runtime C#", "Scripting at Runtime", Runtime,
                "Write and run C# snippets while the game is running, with a console and live variables.",
                null, null, null, "Sebastian Lague, \"Runtime C# Test\""),

            new DemoInfo("04", "Audio Visualiser", "FFT · Spectrum", Media,
                "Microphone or music analysed into a spectrum and beats that drive visuals.",
                null, null, null, "Sebastian Lague, \"Audio Experiments\""),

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
