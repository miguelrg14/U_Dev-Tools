// Miguel Rodríguez Gallego
using System.Collections.Generic;
using DevTools.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DevTools.FrameProfiler
{
    /// <summary>
    ///     An in-game profiler measuring a small town: every frame as a bar split by system, budget lines, spikes caught and
    ///     held, the tree of the frame with self times and allocations, and switches that swap each system's cheap way for
    ///     its costly one
    /// </summary>
    [DemoScene("FP_FrameProfiler")]
    public class FrameProfilerDemo : MonoBehaviour
    {
        const int Bars = 300;
        const float GraphX = 70f, GraphW = 84f, GraphY = 4f, GraphH = 56f, GraphMs = 50f;
        static readonly string[] Systems = { "Steering", "Paths", "Labels", "Autosave", "Draw" };
        static readonly Color[] Colors =
        {
            new Color32(96, 190, 235, 255), new Color32(184, 146, 236, 255), new Color32(240, 186, 90, 255),
            new Color32(236, 104, 96, 255), new Color32(120, 210, 150, 255),
        };
        static readonly Color Rest = new Color(0.32f, 0.35f, 0.42f), Wall = new Color(0.17f, 0.19f, 0.25f), Walker = new Color(0.85f, 0.88f, 0.95f);

        Recorder recorder;
        Town town;
        ShapeBatch shapes;
        int walkers = 800, view;
        bool held, first = true;
        int spikes, lastSpikeFrame = -1;
        readonly List<Node> tree = new List<Node>();
        readonly bool[] spikeAt = new bool[Bars];
        readonly List<Vector3> path = new List<Vector3>(128);
        static readonly float[] Budgets = { 1000f / 60f, 1000f / 30f };
        long allocatedBefore;

        void Awake()
        {
            shapes = new ShapeBatch();
            recorder = new Recorder(Bars);
            foreach (var s in Systems) recorder.Id(s);
            Restart();
            var cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out Camera2D camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                camera2D.View = new Rect(-2f, -3f, GraphX + GraphW + 4f, 70f);
                cam.backgroundColor = new Color32(14, 15, 22, 255);
            }
        }

        void OnDestroy() => shapes?.Dispose();

        void Restart()
        {
            town = new Town(7, recorder) { GridNeighbours = town?.GridNeighbours ?? true, PooledLabels = town?.PooledLabels ?? true, BuilderSave = town?.BuilderSave ?? false, Autosave = town?.Autosave ?? true, PathsPerFrame = town?.PathsPerFrame ?? 4 };
            town.Resize(walkers);
        }

        void Update()
        {
            if (LabInput.KeyDown(Key.Space)) held = !held;
            if (LabInput.KeyDown(Key.Digit1)) town.GridNeighbours = !town.GridNeighbours;
            if (LabInput.KeyDown(Key.Digit2)) town.PooledLabels = !town.PooledLabels;
            if (LabInput.KeyDown(Key.Digit3)) town.Autosave = !town.Autosave;
            if (LabInput.KeyDown(Key.Digit4)) town.BuilderSave = !town.BuilderSave;
            if (held) return;

            // The frame that just ended: its full length is this frame's delta time
            if (!first)
            {
                long heap = System.GC.GetTotalMemory(false);
                recorder.EndFrame(Time.unscaledDeltaTime * 1000f, System.Math.Max(0, heap - allocatedBefore));
                bool spike = recorder.IsSpike(0);
                spikeAt[(recorder.Frames - 1) % Bars] = spike;
                if (spike)
                {
                    spikes++;
                    lastSpikeFrame = recorder.Frames - 1;
                    recorder.Capture();
                }
            }
            first = false;
            allocatedBefore = System.GC.GetTotalMemory(false);
            town.Step(Mathf.Min(Time.deltaTime, 1f / 30f));
        }

        void LateUpdate()
        {
            if (!held) recorder.Begin(4);
            shapes.Clear();
            DrawTown();
            DrawGraph();
            if (!held) recorder.End();
            shapes.Render();
        }

        static Color Lin(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        void DrawTown()
        {
            shapes.FillRect(new Rect(0f, 0f, Town.Size, Town.Size), Lin(new Color(0.09f, 0.1f, 0.14f)), 0.1f);
            for (int c = 0; c < town.Wall.Length; c++)
                if (town.Wall[c]) shapes.FillRect(new Rect(c % Town.Size, c / Town.Size, 1f, 1f), Lin(Wall));
            var white = Lin(Walker);
            for (int i = 0; i < town.Count; i++) shapes.Disc(town.Position[i], 0.28f, white, 6);
            // One walker's route, to show the paths are real
            var route = town.Route[0];
            if (route.Count > 0)
            {
                path.Clear();
                path.Add(town.Position[0]);
                for (int k = route.Count - 1; k >= 0; k--) path.Add(new Vector3(route[k] % Town.Size + 0.5f, route[k] / Town.Size + 0.5f));
                shapes.Polyline(path, Lin(Colors[1]));
                shapes.Disc(town.Position[0], 0.6f, Lin(Colors[1]), 16);
            }
        }

        void DrawGraph()
        {
            shapes.FillRect(new Rect(GraphX, GraphY, GraphW, GraphH), Lin(new Color(0.08f, 0.09f, 0.13f)), 0.1f);
            float w = GraphW / Bars, unit = GraphH / GraphMs;
            int kept = recorder.Kept;
            for (int ago = 0; ago < kept; ago++)
            {
                float x = GraphX + GraphW - (ago + 1) * w, y = GraphY;
                float total = Mathf.Min(recorder.Total(ago), GraphMs), used = 0f;
                for (int m = 0; m < Systems.Length; m++)
                {
                    float ms = Mathf.Min(recorder.Split(ago, m), GraphMs - used);
                    if (ms <= 0f) continue;
                    shapes.FillRect(new Rect(x, y, w * 0.85f, ms * unit), Lin(Colors[m]));
                    y += ms * unit;
                    used += ms;
                }
                if (total > used) shapes.FillRect(new Rect(x, y, w * 0.85f, (total - used) * unit), Lin(Rest));
                if (recorder.Collected(ago)) shapes.FillRect(new Rect(x, GraphY - 1.2f, w * 0.85f, 0.8f), Lin(new Color(1f, 0.85f, 0.3f)));
                if (spikeAt[(recorder.Frames - 1 - ago) % Bars]) shapes.Disc(new Vector3(x + w * 0.4f, GraphY + total * unit + 0.9f), 0.45f, Lin(new Color(1f, 0.35f, 0.3f)), 10);
            }
            // Budgets: 60 and 30 frames per second
            foreach (float ms in Budgets)
                shapes.Line(new Vector3(GraphX, GraphY + ms * unit), new Vector3(GraphX + GraphW, GraphY + ms * unit), Lin(new Color(1f, 1f, 1f, ms < 20f ? 0.6f : 0.35f)));
            shapes.Rect(new Rect(GraphX, GraphY, GraphW, GraphH), Lin(new Color(1f, 1f, 1f, 0.15f)));
        }

        void OnGUI()
        {
            var cam = Camera.main;
            if (cam != null && Event.current.type == EventType.Repaint)
            {
                var style = LabSkin.Label(11f, PanelGUI.Scale, FontStyle.Normal, LabSkin.MutedText);
                foreach (var (ms, text) in new[] { (1000f / 60f, "16.7 ms · 60 fps"), (1000f / 30f, "33.3 ms · 30 fps") })
                {
                    var p = cam.WorldToScreenPoint(new Vector3(GraphX + 0.5f, GraphY + ms * GraphH / GraphMs));
                    GUI.Label(new Rect(p.x, Screen.height - p.y - 16f * PanelGUI.Scale, 200f, 20f), text, style);
                }
                var t = cam.WorldToScreenPoint(new Vector3(GraphX, GraphY + GraphH + 2.5f));
                GUI.Label(new Rect(t.x, Screen.height - t.y, 600f, 22f), $"Last {Bars} frames, newest on the right · red dot: spike · yellow under a bar: a garbage collection", style);
            }

            PanelGUI.Begin();
            PanelGUI.Title("Frame Profiler", "Where the milliseconds go");

            PanelGUI.Header("Frame");
            int frames = Mathf.Min(recorder.Kept, 240);
            PanelGUI.Value("Median · 99th percentile", $"{recorder.Percentile(50f, frames):0.0} · {recorder.Percentile(99f, frames):0.0} ms");
            PanelGUI.Value("Frames per second · 1 % low", $"{1000f / Mathf.Max(0.01f, recorder.Percentile(50f, frames)):0} · {recorder.OnePercentLow(frames):0}");
            PanelGUI.Value("Allocated last frame", Bytes(recorder.Kept > 0 ? recorder.Allocated(0) : 0));
            int collections = 0;
            for (int i = 0; i < recorder.Kept; i++) if (recorder.Collected(i)) collections++;
            PanelGUI.Value("Collections in the graph · spikes", $"{collections} · {spikes}");

            PanelGUI.Header("Town");
            int n = PanelGUI.IntSlider("Walkers", walkers, 100, 4000);
            if (n != walkers)
            {
                walkers = n;
                town.Resize(walkers);
            }
            town.PathsPerFrame = PanelGUI.IntSlider("Paths searched per frame", town.PathsPerFrame, 0, 40);
            town.GridNeighbours = PanelGUI.Toggle("Neighbours through a grid (1)", town.GridNeighbours);
            town.PooledLabels = PanelGUI.Toggle("Labels into reused buffers (2)", town.PooledLabels);
            town.Autosave = PanelGUI.Toggle("Autosave as text every 3 s (3)", town.Autosave);
            town.BuilderSave = PanelGUI.Toggle("Save into one reused builder (4)", town.BuilderSave);

            PanelGUI.Header("Systems, last frame");
            for (int m = 0; m < Systems.Length; m++)
                PanelGUI.Value(Systems[m], recorder.Kept > 0 ? $"{recorder.Split(0, m):0.00} ms" : "—", Colors[m]);

            PanelGUI.Header("Tree");
            view = PanelGUI.Toolbar(view, new[] { "Last frame", recorder.HeldFrame >= 0 ? $"Spike · {recorder.HeldMs:0.0} ms" : "No spike yet" });
            if (view == 1 && recorder.HeldFrame >= 0) recorder.Tree(recorder.Held, recorder.HeldCount, tree);
            else recorder.Tree(recorder.Last, recorder.LastCount, tree);
            PanelGUI.Muted("calls · total · self · allocated");
            foreach (var node in tree)
            {
                string name = new string(' ', node.Depth * 3) + recorder.Names[node.Marker] + (node.Calls > 1 ? $" ×{node.Calls}" : "");
                PanelGUI.Value(name, $"{node.Total:0.00} · {node.Self:0.00} · {Bytes(node.Allocated)}", node.Depth == 0 && node.Marker < Colors.Length ? Colors[node.Marker] : (Color?)null);
            }
            if (recorder.Unbalanced > 0) PanelGUI.Value("Unbalanced Begin / End", $"{recorder.Unbalanced}", new Color(1f, 0.4f, 0.35f));

            PanelGUI.Space(4);
            if (PanelGUI.Button(held ? "Resume (Space)" : "Hold (Space)")) held = !held;
            PanelGUI.Muted("Allocation is read as growth of the managed heap, which grows in whole blocks: a few bytes show up now and then as a few kilobytes.");
            PanelGUI.End();
        }

        static string Bytes(long b) => b == 0 ? "0 B" : b < 1024 ? $"{b} B" : b < 1 << 20 ? $"{b / 1024f:0.0} kB" : $"{b / 1048576f:0.0} MB";
    }
}
