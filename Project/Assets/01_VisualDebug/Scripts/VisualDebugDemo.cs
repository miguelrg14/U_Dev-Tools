// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.IO;
using DevTools.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DevTools.VisualDebug
{
    /// <summary>
    ///     Two uses of the same one-line drawing API: live gizmos on moving agents, and a convex hull algorithm
    ///     recorded step by step and played back
    /// </summary>
    [DemoScene("VD_VisualDebug")]
    public class VisualDebugDemo : MonoBehaviour
    {
        enum Mode { Live, Replay }

        static readonly string[] ModeNames = { "Live gizmos", "Recorded algorithm" };
        static readonly Rect Box = new Rect(-8f, -5f, 16f, 10f);

        Mode mode;
        Vector2[] positions, velocities;
        int selected;
        float trailTimer;
        bool showArrows = true, showTrails = true, showNeighbours = true;
        float perception = 2.5f;

        readonly DebugRecorder recorder = new DebugRecorder();
        List<Vector2> points = new List<Vector2>();
        ConvexHull.Stats stats;
        int frame;
        bool playing;
        float playTimer, stepsPerSecond = 6f;
        int seed = 1;
        string fileNote = "";
        float hullMs;

        string SavePath => Path.Combine(Application.persistentDataPath, "hull.vdbg");

        void Awake()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out Camera2D camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                camera2D.View = new Rect(-8.5f, -5.5f, 17f, 11f);
                cam.backgroundColor = new Color32(22, 24, 32, 255);
            }
            var random = new System.Random(3);
            positions = new Vector2[24];
            velocities = new Vector2[24];
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i] = new Vector2(Mathf.Lerp(Box.xMin, Box.xMax, (float)random.NextDouble()), Mathf.Lerp(Box.yMin, Box.yMax, (float)random.NextDouble()));
                float a = (float)random.NextDouble() * 6.283f;
                velocities[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 1.8f;
            }
            Record();

            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-vdFrame");
            if (at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out int f))
            {
                mode = Mode.Replay;
                frame = Mathf.Clamp(f, 0, recorder.Frames.Count - 1);
            }
        }

        void OnDisable() => DrawRenderer.Playback = null;

        void Record()
        {
            var random = new System.Random(seed);
            points = new List<Vector2>();
            for (int i = 0; i < 28; i++)
            {
                // Points in a soft blob so the hull has both long and short edges
                float a = (float)random.NextDouble() * 6.283f, r = Mathf.Sqrt((float)random.NextDouble());
                points.Add(new Vector2(Mathf.Cos(a) * r * 6.5f, Mathf.Sin(a) * r * 4.2f));
            }
            // Timed with its Draw calls left in, after one warm-up run so JIT compiling is not counted
            ConvexHull.Build(points, out _);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) ConvexHull.Build(points, out _);
            watch.Stop();
            Draw.Live.Clear(); // not recording, so those went to the live list
            hullMs = (float)watch.Elapsed.TotalMilliseconds / 20f;

            Draw.Recorder = recorder;
            recorder.Begin();
            ConvexHull.Build(points, out stats);
            recorder.End();
            Draw.Recorder = null;
            frame = 0;
        }

        void Update()
        {
            if (LabInput.KeyDown(Key.Tab)) mode = mode == Mode.Live ? Mode.Replay : Mode.Live;
            if (mode == Mode.Live) Live();
            else Replay();
            DrawRenderer.Playback = mode == Mode.Replay ? recorder : null;
            DrawRenderer.PlaybackFrame = frame;
        }

        void Live()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (LabInput.LeftDown && !LabInput.MouseOverPanel && Camera.main != null)
            {
                Vector2 mouse = Camera.main.ScreenToWorldPoint(LabInput.MousePosition);
                float best = float.MaxValue;
                for (int i = 0; i < positions.Length; i++)
                {
                    float d = (positions[i] - mouse).sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        selected = i;
                    }
                }
            }

            // Separation steering, so there is something worth drawing
            for (int i = 0; i < positions.Length; i++)
            {
                Vector2 push = Vector2.zero;
                int near = 0;
                for (int j = 0; j < positions.Length; j++)
                {
                    if (i == j) continue;
                    Vector2 away = positions[i] - positions[j];
                    float d = away.magnitude;
                    if (d > perception || d < 1e-4f) continue;
                    near++;
                    push += away / (d * d);
                    if (i == selected && showNeighbours) Draw.Line(positions[i], positions[j], new Color(1f, 0.85f, 0.3f, 0.6f));
                }
                velocities[i] = Vector2.ClampMagnitude(velocities[i] + push * dt * 1.5f, 2.6f);
                if (velocities[i].magnitude < 1.2f) velocities[i] = velocities[i].normalized * 1.2f;
                positions[i] += velocities[i] * dt;
                if (positions[i].x < Box.xMin && velocities[i].x < 0f || positions[i].x > Box.xMax && velocities[i].x > 0f) velocities[i].x = -velocities[i].x;
                if (positions[i].y < Box.yMin && velocities[i].y < 0f || positions[i].y > Box.yMax && velocities[i].y > 0f) velocities[i].y = -velocities[i].y;

                var color = i == selected ? new Color(1f, 0.85f, 0.3f) : new Color(0.4f, 0.8f, 1f);
                Draw.Point(positions[i], color, 0.14f);
                if (showArrows) Draw.Arrow(positions[i], positions[i] + velocities[i] * 0.5f, color, 0.03f);
                if (i == selected)
                {
                    Draw.Circle(positions[i], perception, new Color(1f, 0.85f, 0.3f, 0.5f));
                    Draw.Text(positions[i] + Vector2.up * 0.55f, $"#{i} · {near} near · {velocities[i].magnitude:0.0} m/s", Color.white);
                }
            }

            // Breadcrumbs that fade on their own: a duration is all it takes
            trailTimer -= dt;
            if (showTrails && trailTimer <= 0f)
            {
                trailTimer = 0.1f;
                foreach (var p in positions) Draw.Point(p, new Color(0.4f, 0.8f, 1f, 0.35f), 0.04f, duration: 1.5f);
            }
            Draw.Rect(Box, new Color(1f, 1f, 1f, 0.25f));
        }

        void Replay()
        {
            int last = recorder.Frames.Count - 1;
            if (LabInput.KeyDown(Key.RightArrow)) frame = Mathf.Min(last, frame + 1);
            if (LabInput.KeyDown(Key.LeftArrow)) frame = Mathf.Max(0, frame - 1);
            if (LabInput.KeyDown(Key.Space)) playing = !playing;
            if (playing)
            {
                playTimer += Time.deltaTime * stepsPerSecond;
                while (playTimer >= 1f)
                {
                    playTimer -= 1f;
                    frame++;
                }
                if (frame >= last)
                {
                    frame = last;
                    playing = false;
                }
            }
        }

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Visual Debug", "Draw from anywhere, in builds");
            mode = (Mode)PanelGUI.Toolbar((int)mode, ModeNames);
            PanelGUI.Value("Shapes on screen", $"{DrawRenderer.LastCount}");
            if (mode == Mode.Live)
            {
                PanelGUI.Header("Gizmos");
                showArrows = PanelGUI.Toggle("Velocity arrows", showArrows);
                showNeighbours = PanelGUI.Toggle("Lines to neighbours", showNeighbours);
                showTrails = PanelGUI.Toggle("Trails (1.5 s duration)", showTrails);
                perception = PanelGUI.Slider("Perception", perception, 0.5f, 5f, "0.0 m");
                PanelGUI.Muted("Click an agent to select it. Every shape here is one Draw call from the demo's Update.");
            }
            else
            {
                int last = recorder.Frames.Count - 1;
                PanelGUI.Header("Convex hull, monotone chain");
                PanelGUI.Value("Points · on the hull", $"{points.Count} · {(recorder.Frames.Count > 0 ? HullSize() : 0)}");
                PanelGUI.Value("Pushes · pops", $"{stats.Pushes} · {stats.Pops}");
                PanelGUI.Value("Without recording", $"{hullMs:0.000} ms");
                PanelGUI.Header("Step");
                PanelGUI.Text(frame >= 0 && frame <= last ? recorder.Frames[frame].Label : "");
                frame = PanelGUI.IntSlider("Step", frame + 1, 1, last + 1) - 1;
                stepsPerSecond = PanelGUI.Slider("Play speed", stepsPerSecond, 1f, 30f, "0 /s");
                if (PanelGUI.Button(playing ? "Pause (Space)" : "Play (Space)")) playing = !playing;
                if (PanelGUI.Button("New points"))
                {
                    seed++;
                    Record();
                }
                PanelGUI.Header("File");
                if (PanelGUI.Button("Save recording"))
                {
                    using (var file = File.Create(SavePath)) recorder.Save(file);
                    fileNote = $"Saved {new FileInfo(SavePath).Length / 1024f:0.0} KB";
                }
                if (PanelGUI.Button("Load recording") && File.Exists(SavePath))
                {
                    using var file = File.OpenRead(SavePath);
                    var loaded = DebugRecorder.Load(file);
                    recorder.Frames.Clear();
                    recorder.Frames.AddRange(loaded.Frames);
                    frame = 0;
                    fileNote = $"Loaded {loaded.Frames.Count} steps";
                }
                if (fileNote.Length > 0) PanelGUI.Muted(fileNote);
                PanelGUI.Muted("Faded shapes come from earlier steps that marked them to persist.");
            }
            PanelGUI.Muted("Tab switches mode.");
            PanelGUI.End();
        }

        int HullSize()
        {
            var final = recorder.Frames[recorder.Frames.Count - 1];
            int n = 0;
            foreach (var c in final.Commands)
                if (c.Shape == Shape.Point) n++;
            return n;
        }
    }
}
