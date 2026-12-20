// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Reflection;
using DevTools.Shared;
using UnityEngine;

namespace DevTools.RuntimeCSharp
{
    /// <summary>
    ///     A particle fountain whose per-particle rule is C# typed while the game runs: recompiled on every key, kept
    ///     running from the last version that compiled, with a console for one-off lines and the world's fields live
    /// </summary>
    [DemoScene("RC_RuntimeCSharp")]
    public class RuntimeCSharpDemo : MonoBehaviour
    {
        static readonly string[] PresetNames = { "Fountain", "Vortex", "Flow", "Wave" };
        public static readonly string[] Presets =
        {
            "// Runs for every particle, every frame\n" +
            "p.Velocity += Gravity * dt;\n" +
            "bool falling = p.Velocity.y < 0;\n" +
            "if (p.Position.y < Floor && falling)\n" +
            "    p.Velocity.y *= -Bounce;\n" +
            "float t = p.Age / p.Life;\n" +
            "p.Color = Color.Lerp(Cold, Hot, t);",

            "Vector2 r = p.Position;\n" +
            "Vector2 swirl = new Vector2(-r.y, r.x);\n" +
            "swirl *= Spin;\n" +
            "p.Velocity += (swirl - r * Pull) * dt;\n" +
            "p.Velocity *= 1 - 0.5f * dt;\n" +
            "float k = r.magnitude / 5;\n" +
            "p.Color = Color.Lerp(Hot, Cold, k);",

            "// Follow a field of angles from noise\n" +
            "Vector2 q = p.Position * 0.35f;\n" +
            "float a = Noise(q.x + Time * 0.2f, q.y) * 6;\n" +
            "Vector2 flow = new Vector2(Mathf.Cos(a),\n" +
            "                           Mathf.Sin(a));\n" +
            "Vector2 steer = flow * 4 - p.Velocity;\n" +
            "p.Velocity += steer * 2 * dt;\n" +
            "p.Color = Color.Lerp(Cold, Hot, p.Seed);",

            "// Ride a travelling wave\n" +
            "float speed = 3 * (p.Seed - 0.5f) + 1;\n" +
            "p.Velocity = new Vector2(speed, 0);\n" +
            "float x = p.Position.x + Time * 2;\n" +
            "float y = Mathf.Sin(x) * 1.5f;\n" +
            "p.Position.y += (y - p.Position.y) * dt * 4;\n" +
            "float k = (y + 1.5f) / 3;\n" +
            "p.Color = Color.Lerp(Cold, Hot, k);",
        };

        readonly ScriptCompiler compiler = new ScriptCompiler().Allow(typeof(Particle)).Allow(typeof(World));
        ParticleSystem2D system;
        ShapeBatch shapes;

        string source;
        int preset;
        string status = "";
        bool statusIsError;
        float compileMs;
        string command = "";
        readonly List<(string text, bool error)> console = new List<(string, bool)>();
        int seenOutput;
        GUIStyle code, consoleLine;
        static readonly FieldInfo[] Live = Array.FindAll(typeof(World).GetFields(BindingFlags.Public | BindingFlags.Instance), f => f.Name != nameof(World.Output));

        void Awake()
        {
            system = new ParticleSystem2D(7);
            shapes = new ShapeBatch();
            var cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out Camera2D camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                camera2D.View = new Rect(-6.5f, -4.5f, 13f, 9f);
                cam.backgroundColor = new Color32(18, 20, 28, 255);
            }
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-rcPreset");
            if (at >= 0 && at + 1 < args.Length) int.TryParse(args[at + 1], out preset);
            preset = Mathf.Clamp(preset, 0, Presets.Length - 1);
            Load(preset);
            Run("Count");
            Run("Spin = 3");
            Run("Log(\"Particles: \" + Count + \", life \" + Life + \" s\")");
        }

        void OnDestroy() => shapes?.Dispose();

        void Load(int index)
        {
            preset = index;
            source = Presets[index];
            Recompile();
        }

        void Recompile()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var rule = compiler.Compile<Action<World, Particle, float>>(source, ("world", typeof(World)), ("p", typeof(Particle)), ("dt", typeof(float)));
                compileMs = (float)watch.Elapsed.TotalMilliseconds;
                system.SetRule(rule);
                status = $"Compiled in {compileMs:0.0} ms";
                statusIsError = false;
            }
            catch (ScriptError e)
            {
                // Keep running the last rule that compiled
                status = e.ToString();
                statusIsError = true;
            }
        }

        void Run(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            console.Add(("> " + line, false));
            try
            {
                var result = compiler.Compile<Func<World, object>>(line, ("world", typeof(World)))(system.World);
                FlushOutput();
                if (result != null) console.Add(("= " + Format(result), false));
            }
            catch (ScriptError e)
            {
                console.Add((e.ToString(), true));
            }
            catch (Exception e)
            {
                console.Add((e.Message, true));
            }
            if (console.Count > 60) console.RemoveRange(0, console.Count - 60);
        }

        void FlushOutput()
        {
            var output = system.World.Output;
            if (seenOutput > output.Count) seenOutput = 0;
            for (; seenOutput < output.Count; seenOutput++) console.Add((output[seenOutput], false));
        }

        static string Format(object value) => value switch
        {
            float f => f.ToString("0.###"),
            Vector2 v => $"({v.x:0.##}, {v.y:0.##})",
            Color c => $"rgba({c.r:0.##}, {c.g:0.##}, {c.b:0.##}, {c.a:0.##})",
            _ => value.ToString(),
        };

        static Color Lin(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        void Update()
        {
            system.Step(Mathf.Min(Time.deltaTime, 1f / 30f));
            FlushOutput();

            shapes.Clear();
            shapes.Line(new Vector3(-20f, system.World.Floor), new Vector3(20f, system.World.Floor), Lin(new Color(1f, 1f, 1f, 0.2f)));
            foreach (var p in system.Particles)
            {
                var c = p.Color;
                c.a *= Mathf.Clamp01((p.Life - p.Age) * 2f);
                shapes.Disc(p.Position, p.Size, Lin(c), 8);
            }
            shapes.Render();
        }

        void Styles()
        {
            if (code != null && Mathf.Approximately(code.fontSize, Mathf.RoundToInt(14 * PanelGUI.Scale))) return;
            var mono = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Cascadia Mono", "Courier New" }, 13);
            code = new GUIStyle(GUI.skin.textArea) { font = mono, fontSize = Mathf.RoundToInt(14 * PanelGUI.Scale), wordWrap = false };
            code.normal.textColor = code.focused.textColor = new Color(0.88f, 0.92f, 1f);
            consoleLine = new GUIStyle(GUI.skin.label) { font = mono, fontSize = Mathf.RoundToInt(14 * PanelGUI.Scale), wordWrap = true };
        }

        void OnGUI()
        {
            // Enter in the console runs the line
            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && GUI.GetNameOfFocusedControl() == "console")
            {
                Run(command);
                command = "";
                e.Use();
            }

            PanelGUI.Begin();
            Styles();
            PanelGUI.Title("Runtime C#", "Typed, compiled and run while playing");
            int chosen = PanelGUI.Toolbar(preset, PresetNames);
            if (chosen != preset) Load(chosen);

            PanelGUI.Header("Rule (this, Particle p, float dt)");
            var area = PanelGUI.Reserve(200);
            string edited = GUI.TextArea(area, source, code);
            if (edited != source)
            {
                source = edited;
                Recompile();
            }
            PanelGUI.Value(statusIsError ? "Error (still running the last good rule)" : "Status", "", statusIsError ? new Color(1f, 0.45f, 0.45f) : (Color?)null);
            GUILayout.Label(status, consoleLine);
            if (system.Failure != null)
            {
                var old = GUI.color;
                GUI.color = new Color(1f, 0.5f, 0.5f);
                GUILayout.Label($"Stopped: {system.Failure.Message}. Edit the rule to run it again.", consoleLine);
                GUI.color = old;
            }
            PanelGUI.Value("Rule time", $"{system.RuleMilliseconds:0.00} ms · {system.Particles.Count} particles");

            PanelGUI.Header("Console");
            int first = Mathf.Max(0, console.Count - 6);
            for (int i = first; i < console.Count; i++)
            {
                var old = GUI.color;
                if (console[i].error) GUI.color = new Color(1f, 0.5f, 0.5f);
                GUILayout.Label(console[i].text, consoleLine);
                GUI.color = old;
            }
            GUI.SetNextControlName("console");
            command = GUILayout.TextField(command, code);
            PanelGUI.Muted("Enter runs a line: Gravity = new Vector2(2, -6), Count = 4000, Log(Time)…");

            PanelGUI.Header("Live variables");
            foreach (var f in Live) PanelGUI.Value(f.Name, Format(f.GetValue(system.World)));
            PanelGUI.End();
        }
    }
}
