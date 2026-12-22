// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using DevTools.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DevTools.GraphEditor
{
    /// <summary>
    ///     A node editor that makes textures: drag from an output to an input to connect, right click to add a node,
    ///     every node shows what it gives, and the whole graph is compiled again after each change. Loops and colours
    ///     flowing into numbers are refused with the reason; everything can be undone
    /// </summary>
    [DemoScene("GE_GraphEditor")]
    public class GraphEditorDemo : MonoBehaviour
    {
        const float Width = 4.6f, Title = 0.8f, Row = 0.62f, Thumb = 2.4f, Port = 0.2f;
        const int ThumbSize = 48, PreviewSize = 160;

        static readonly Color Body = new Color(0.12f, 0.13f, 0.18f), Header = new Color(0.2f, 0.22f, 0.3f), Number = new Color(0.55f, 0.7f, 0.9f), Colour = new Color(0.95f, 0.65f, 0.35f);

        Graph graph;
        int preset;
        readonly Dictionary<int, Texture2D> thumbs = new Dictionary<int, Texture2D>();
        Texture2D preview;
        Color32[] thumbPixels = new Color32[ThumbSize * ThumbSize], previewPixels = new Color32[PreviewSize * PreviewSize];
        bool dirty = true;
        float compileMs;

        int selected = -1, dragging = -1, wireFrom = -1;
        Vector2 dragOffset, mouse;
        bool addMenu;
        Vector2 addAt, addScreen;
        string message;
        float messageUntil;
        float lastValueEdit;
        ShapeBatch shapes;
        readonly List<Vector3> curve = new List<Vector3>(24);

        void Awake()
        {
            shapes = new ShapeBatch();
            preview = new Texture2D(PreviewSize, PreviewSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out Camera2D camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                camera2D.View = new Rect(-12.5f, -8.5f, 35.5f, 14.5f);
                cam.backgroundColor = new Color32(14, 15, 22, 255);
            }
            Load(0);
        }

        void OnDestroy()
        {
            shapes?.Dispose();
            foreach (var t in thumbs.Values) Destroy(t);
            Destroy(preview);
        }

        void Load(int index)
        {
            preset = index;
            graph = Presets.Make(index);
            selected = graph.Output.Id;
            dirty = true;
        }

        // ───────────────────────────── Geometry ─────────────────────────────

        static float Height(Node n) => Title + n.Info.Inputs.Length * Row + (n.Info.HasOutput || n.Kind == NodeKind.Output ? Thumb + 0.3f : 0.2f);
        static Rect Box(Node n) => new Rect(n.Position.x, n.Position.y - Height(n), Width, Height(n));
        static Vector2 InputAt(Node n, int p) => new Vector2(n.Position.x, n.Position.y - Title - (p + 0.5f) * Row);
        static Vector2 OutputAt(Node n) => new Vector2(n.Position.x + Width, n.Position.y - Title * 0.5f);
        static Rect ThumbRect(Node n) => new Rect(n.Position.x + (Width - Thumb) * 0.5f, n.Position.y - Height(n) + 0.15f, Thumb, Thumb);

        (Node node, int port) InputUnder(Vector2 p)
        {
            foreach (var n in graph.Nodes)
                for (int k = 0; k < n.Info.Inputs.Length; k++)
                    if ((InputAt(n, k) - p).sqrMagnitude < 0.35f * 0.35f) return (n, k);
            return (null, -1);
        }

        Node OutputUnder(Vector2 p)
        {
            foreach (var n in graph.Nodes)
                if (n.Info.HasOutput && (OutputAt(n) - p).sqrMagnitude < 0.35f * 0.35f) return n;
            return null;
        }

        Node NodeUnder(Vector2 p)
        {
            for (int i = graph.Nodes.Count - 1; i >= 0; i--)
                if (Box(graph.Nodes[i]).Contains(p)) return graph.Nodes[i];
            return null;
        }

        void Say(string text)
        {
            message = text;
            messageUntil = Time.time + 2.5f;
        }

        // ───────────────────────────── Input ─────────────────────────────

        void Update()
        {
            var cam = Camera.main;
            if (cam == null) return;
            mouse = cam.ScreenToWorldPoint(LabInput.MousePosition);
            bool ctrl = LabInput.KeyHeld(Key.LeftCtrl) || LabInput.KeyHeld(Key.RightCtrl);
            if (ctrl && LabInput.KeyDown(Key.Z)) Undo();
            if (ctrl && LabInput.KeyDown(Key.Y)) Redo();
            if ((LabInput.KeyDown(Key.Delete) || LabInput.KeyDown(Key.Backspace)) && selected >= 0) Delete(selected);
            for (int k = 0; k < Presets.Names.Length; k++)
                if (LabInput.KeyDown(Key.Digit1 + k)) Load(k);

            if (addMenu || LabInput.MouseOverPanel) return;

            if (LabInput.LeftDown)
            {
                var output = OutputUnder(mouse);
                var (input, port) = InputUnder(mouse);
                if (output != null) wireFrom = output.Id;
                else if (input != null && graph.Source(input.Id, port) is int source)
                {
                    // Pick up the wire from the input it ends on
                    graph.Record();
                    graph.Disconnect(input.Id, port);
                    wireFrom = source;
                    dirty = true;
                }
                else
                {
                    var n = NodeUnder(mouse);
                    selected = n?.Id ?? -1;
                    if (n != null)
                    {
                        graph.Record();
                        dragging = n.Id;
                        dragOffset = n.Position - mouse;
                        // Brought to the front
                        graph.Nodes.Remove(n);
                        graph.Nodes.Add(n);
                    }
                }
            }
            if (dragging >= 0 && LabInput.LeftHeld) graph.Find(dragging).Position = mouse + dragOffset;
            if (LabInput.LeftUp)
            {
                if (wireFrom >= 0)
                {
                    var (input, port) = InputUnder(mouse);
                    if (input != null)
                    {
                        var result = graph.CanConnect(wireFrom, input.Id, port);
                        if (result == Connection.Made)
                        {
                            graph.Record();
                            graph.Connect(wireFrom, input.Id, port);
                            dirty = true;
                        }
                        else
                            Say(result switch
                            {
                                Connection.Cycle => "Refused: that wire would make a loop",
                                Connection.WrongType => "Refused: a colour would flow into a number",
                                Connection.SameNode => "Refused: a node cannot read itself",
                                _ => "Refused",
                            });
                    }
                }
                wireFrom = dragging = -1;
            }
            if (LabInput.RightDown && NodeUnder(mouse) == null)
            {
                addMenu = true;
                addAt = mouse;
                addScreen = LabInput.MousePosition;
            }
        }

        void Undo()
        {
            graph.Undo();
            dirty = true;
        }

        void Redo()
        {
            graph.Redo();
            dirty = true;
        }

        void Delete(int id)
        {
            var n = graph.Find(id);
            if (n == null || n.Kind == NodeKind.Output) return;
            graph.Record();
            graph.Remove(id);
            selected = -1;
            dirty = true;
        }

        // ───────────────────────────── Compile and draw ─────────────────────────────

        void Compile()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var n in graph.Nodes)
            {
                if (!thumbs.TryGetValue(n.Id, out var t))
                    thumbs[n.Id] = t = new Texture2D(ThumbSize, ThumbSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                new Program(graph, n.Id).Fill(thumbPixels, ThumbSize);
                t.SetPixels32(thumbPixels);
                t.Apply();
            }
            new Program(graph, graph.Output.Id).Fill(previewPixels, PreviewSize);
            preview.SetPixels32(previewPixels);
            preview.Apply();
            compileMs = (float)sw.Elapsed.TotalMilliseconds;
            dirty = false;
        }

        static Color Lin(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
        Color TypeColor(PortType t) => t == PortType.Color ? Colour : Number;

        void Wire(Vector2 a, Vector2 b, Color color)
        {
            curve.Clear();
            float bend = Mathf.Max(1.5f, Mathf.Abs(b.x - a.x) * 0.5f);
            Vector2 c1 = a + Vector2.right * bend, c2 = b - Vector2.right * bend;
            for (int i = 0; i <= 20; i++)
            {
                float t = i / 20f, s = 1f - t;
                curve.Add(s * s * s * a + 3f * s * s * t * c1 + 3f * s * t * t * c2 + t * t * t * b);
            }
            shapes.ThickPolyline(curve, 0.07f, Lin(color));
        }

        void LateUpdate()
        {
            if (dirty) Compile();
            shapes.Clear();
            foreach (var e in graph.Edges)
            {
                Node a = graph.Find(e.From), b = graph.Find(e.To);
                if (a != null && b != null) Wire(OutputAt(a), InputAt(b, e.Port), TypeColor(graph.OutputType(a.Id)));
            }
            if (wireFrom >= 0 && graph.Find(wireFrom) is Node from)
            {
                var (input, port) = InputUnder(mouse);
                var ok = input == null || graph.CanConnect(wireFrom, input.Id, port) == Connection.Made;
                Wire(OutputAt(from), input != null ? InputAt(input, port) : mouse, ok ? Color.white : new Color(1f, 0.35f, 0.3f));
            }
            foreach (var n in graph.Nodes)
            {
                var box = Box(n);
                if (n.Id == selected) shapes.FillRect(new Rect(box.x - 0.1f, box.y - 0.1f, box.width + 0.2f, box.height + 0.2f), Lin(new Color(0.4f, 0.75f, 1f)));
                shapes.FillRect(box, Lin(Body));
                shapes.FillRect(new Rect(box.x, n.Position.y - Title, Width, Title), Lin(n.Kind == NodeKind.Output ? new Color(0.25f, 0.4f, 0.3f) : Header));
                for (int p = 0; p < n.Info.Inputs.Length; p++)
                    shapes.Disc(InputAt(n, p), Port, Lin(graph.Source(n.Id, p) != null ? TypeColor(n.Info.InputTypes[p] == PortType.Float ? PortType.Float : PortType.Color) : new Color(0.35f, 0.38f, 0.45f)), 12);
                if (n.Info.HasOutput) shapes.Disc(OutputAt(n), Port, Lin(TypeColor(graph.OutputType(n.Id))), 12);
            }
            shapes.Render();
        }

        void OnGUI()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Rect ToScreen(Rect r)
            {
                Vector2 a = cam.WorldToScreenPoint(new Vector3(r.xMin, r.yMax)), b = cam.WorldToScreenPoint(new Vector3(r.xMax, r.yMin));
                return new Rect(a.x, Screen.height - a.y, b.x - a.x, a.y - b.y);
            }
            if (Event.current.type == EventType.Repaint)
            {
                float unit = cam.WorldToScreenPoint(Vector3.right).x - cam.WorldToScreenPoint(Vector3.zero).x;
                var title = LabSkin.Label(Mathf.Clamp(unit * 0.46f, 10f, 17f) / PanelGUI.Scale, PanelGUI.Scale, FontStyle.Bold, LabSkin.Text);
                var label = LabSkin.Label(Mathf.Clamp(unit * 0.42f, 9.5f, 15f) / PanelGUI.Scale, PanelGUI.Scale, FontStyle.Normal, new Color(0.8f, 0.83f, 0.9f));
                foreach (var n in graph.Nodes)
                {
                    var head = ToScreen(new Rect(n.Position.x + 0.25f, n.Position.y - Title, Width - 0.5f, Title));
                    GUI.Label(head, n.Info.Title + (n.Info.Generic ? (graph.OutputType(n.Id) == PortType.Color ? " · colour" : " · number") : ""), title);
                    for (int p = 0; p < n.Info.Inputs.Length; p++)
                    {
                        var at = InputAt(n, p);
                        string value = graph.Source(n.Id, p) != null ? "" : n.Info.InputTypes[p] == PortType.Float ? $"  {n.Values[p].x:0.##}" : "";
                        GUI.Label(ToScreen(new Rect(at.x + 0.35f, at.y - Row * 0.5f, Width - 0.6f, Row)), n.Info.Inputs[p] + value, label);
                        if (graph.Source(n.Id, p) == null && n.Info.InputTypes[p] == PortType.Color)
                            GUI.DrawTexture(ToScreen(new Rect(n.Position.x + Width - 0.75f, at.y - 0.2f, 0.4f, 0.4f)), Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0, (Color)n.Values[p], 0, 0);
                    }
                    if (thumbs.TryGetValue(n.Id, out var t) && (n.Info.HasOutput || n.Kind == NodeKind.Output)) GUI.DrawTexture(ToScreen(ThumbRect(n)), t);
                }
                if (message != null && Time.time < messageUntil)
                {
                    var p = cam.WorldToScreenPoint(mouse);
                    GUI.Label(new Rect(p.x + 14, Screen.height - p.y + 10, 400, 24), message, LabSkin.Label(13f, PanelGUI.Scale, FontStyle.Bold, new Color(1f, 0.45f, 0.4f)));
                }
            }

            if (addMenu)
            {
                var area = new Rect(addScreen.x, Screen.height - addScreen.y, 150 * PanelGUI.Scale, 26 * PanelGUI.Scale * 12);
                GUI.Box(area, GUIContent.none);
                GUILayout.BeginArea(area);
                foreach (NodeKind kind in Enum.GetValues(typeof(NodeKind)))
                {
                    if (kind == NodeKind.Output) continue;
                    if (GUILayout.Button(NodeInfo.All[kind].Title))
                    {
                        graph.Record();
                        selected = graph.Add(kind, addAt).Id;
                        dirty = true;
                        addMenu = false;
                    }
                }
                if (GUILayout.Button("Cancel")) addMenu = false;
                GUILayout.EndArea();
            }

            PanelGUI.Begin();
            PanelGUI.Title("Graph Editor", "Nodes that make a texture");
            PanelGUI.Header("Output");
            var r = PanelGUI.Reserve(170f);
            float side = Mathf.Min(r.width, r.height);
            GUI.DrawTexture(new Rect(r.x + (r.width - side) * 0.5f, r.y, side, side), preview);
            PanelGUI.Value("Nodes · wires · compiled steps", $"{graph.Nodes.Count} · {graph.Edges.Count} · {new Program(graph, graph.Output.Id).Length}");
            PanelGUI.Value("Every preview filled in", $"{compileMs:0.0} ms");

            PanelGUI.Header("Graph");
            int chosen = PanelGUI.Toolbar(preset, Presets.Names);
            if (chosen != preset) Load(chosen);

            var node = graph.Find(selected);
            if (node != null)
            {
                PanelGUI.Header($"Selected · {node.Info.Title}");
                bool any = false;
                for (int p = 0; p < node.Info.Inputs.Length; p++)
                {
                    if (graph.Source(node.Id, p) != null) continue;
                    any = true;
                    var before = node.Values[p];
                    var v = before;
                    if (node.Info.InputTypes[p] == PortType.Float)
                    {
                        var (min, max) = Range(node.Kind, p);
                        v = Vector4.one * PanelGUI.Slider(node.Info.Inputs[p], v.x, min, max);
                    }
                    else
                    {
                        PanelGUI.Muted(node.Info.Inputs[p]);
                        v.x = PanelGUI.Slider("   red", v.x, 0f, 1f);
                        v.y = PanelGUI.Slider("   green", v.y, 0f, 1f);
                        v.z = PanelGUI.Slider("   blue", v.z, 0f, 1f);
                    }
                    if (v != before)
                    {
                        // A slider drag is one change for undo
                        if (Time.time - lastValueEdit > 0.4f)
                        {
                            node.Values[p] = before;
                            graph.Record();
                        }
                        node.Values[p] = v;
                        lastValueEdit = Time.time;
                        dirty = true;
                    }
                }
                if (!any) PanelGUI.Muted("Every input is wired.");
                if (node.Kind != NodeKind.Output && PanelGUI.Button("Delete node (Del)")) Delete(node.Id);
            }

            PanelGUI.Header("Edit");
            if (PanelGUI.Button($"Undo (Ctrl+Z){(graph.CanUndo ? "" : " · nothing")}")) Undo();
            if (PanelGUI.Button($"Redo (Ctrl+Y){(graph.CanRedo ? "" : " · nothing")}")) Redo();
            PanelGUI.Value("Saved as text", $"{graph.Save().Length:N0} characters");
            PanelGUI.Muted("Blue wires carry numbers, orange ones colours. Add, Multiply and Mix give a colour only when a colour comes in.");
            PanelGUI.End();
        }

        static (float, float) Range(NodeKind kind, int port) => kind switch
        {
            NodeKind.Noise when port == 2 => (0.5f, 20f),
            NodeKind.Sine when port == 1 => (1f, 100f),
            _ => (0f, 1f),
        };
    }
}
