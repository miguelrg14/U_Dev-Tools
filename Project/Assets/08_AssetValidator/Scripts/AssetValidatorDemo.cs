// Miguel Rodríguez Gallego
using System.Collections.Generic;
using DevTools.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DevTools.AssetValidator
{
    /// <summary>
    ///     A made-up game project laid out by folder, its references drawn between assets, every rule's findings marked,
    ///     and fixes applied one by one or all at once, with undo. The same rules run on the real project from
    ///     Window > Dev Tools > Asset Validator
    /// </summary>
    [DemoScene("AV_AssetValidator")]
    public class AssetValidatorDemo : MonoBehaviour
    {
        const float NodeW = 4.4f, NodeH = 0.8f, Gap = 0.25f, ColumnGap = 1.2f;

        static readonly Color Error = new Color(0.95f, 0.36f, 0.33f), Warning = new Color(0.96f, 0.75f, 0.3f), Info = new Color(0.45f, 0.7f, 0.95f);

        static Color KindColor(Kind k) => k switch
        {
            Kind.Scene => new Color32(120, 210, 150, 255),
            Kind.Prefab => new Color32(96, 190, 235, 255),
            Kind.Material => new Color32(184, 146, 236, 255),
            Kind.Texture => new Color32(236, 150, 120, 255),
            Kind.Mesh => new Color32(150, 160, 190, 255),
            Kind.Audio => new Color32(240, 200, 100, 255),
            _ => Color.gray,
        };

        AssetSet set;
        readonly Validator validator = new Validator();
        List<Issue> issues = new List<Issue>();
        readonly Stack<AssetSet> undo = new Stack<AssetSet>();
        readonly Dictionary<string, Rect> nodes = new Dictionary<string, Rect>();
        readonly List<(string name, float x, float y)> headers = new List<(string, float, float)>();
        HashSet<string> reachable = new HashSet<string>();
        string selected, hovered;
        int seed = 1, perRule = 2, fixedCount;
        long startMemory;
        ShapeBatch shapes;
        Camera2D camera2D;

        void Awake()
        {
            shapes = new ShapeBatch();
            var cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                cam.backgroundColor = new Color32(14, 15, 22, 255);
            }
            NewProject();
        }

        void OnDestroy() => shapes?.Dispose();

        void NewProject()
        {
            set = SampleProject.WithProblems(seed, perRule, out _);
            undo.Clear();
            fixedCount = 0;
            selected = null;
            startMemory = set.TextureMemory();
            Layout();
            Refresh();
        }

        void Refresh()
        {
            issues = validator.Run(set);
            reachable = set.Reachable();
            if (selected != null && set.Find(selected) == null) selected = null;
        }

        static string Group(Asset a)
        {
            var parts = a.Path.Split('/');
            return parts.Length > 3 ? parts[1] + "/" + parts[2] : parts[1];
        }

        /// <summary>
        ///     Folders as columns in two bands, what the game places on top and the art it is made of below; a column
        ///     taller than its band wraps into another
        /// </summary>
        void Layout()
        {
            nodes.Clear();
            headers.Clear();
            var bands = new[]
            {
                (rows: 10, folders: new[] { "Scenes", "Prefabs/Characters", "Prefabs/Props", "Prefabs/UI", "Audio/Music", "Audio/Sfx" }),
                (rows: 12, folders: new[] { "Art/Characters", "Art/Props", "Art/UI", "Art/Old" }),
            };
            var groups = new Dictionary<string, List<Asset>>();
            foreach (var a in set.Assets)
            {
                string g = Group(a);
                if (!groups.TryGetValue(g, out var list)) groups[g] = list = new List<Asset>();
                list.Add(a);
            }
            float top = 0f, width = 0f;
            foreach (var (rows, folders) in bands)
            {
                float x = 0f;
                foreach (var g in folders)
                {
                    if (!groups.TryGetValue(g, out var list)) continue;
                    list.Sort((p, q) => string.CompareOrdinal(p.Path, q.Path));
                    headers.Add((g, x, top + 1.75f));
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (i > 0 && i % rows == 0) x += NodeW + Gap;
                        nodes[list[i].Guid] = new Rect(x, top - (i % rows) * (NodeH + Gap), NodeW, NodeH);
                    }
                    x += NodeW + ColumnGap;
                }
                width = Mathf.Max(width, x);
                top -= rows * (NodeH + Gap) + 2.6f;
            }
            if (camera2D != null) camera2D.View = new Rect(-0.5f, top + 2.6f - 0.5f, width, -top - 2.6f + 3f);
        }

        Severity? Worst(string guid)
        {
            Severity? worst = null;
            foreach (var i in issues)
                if (i.Asset.Guid == guid && (worst == null || i.Severity > worst)) worst = i.Severity;
            return worst;
        }

        static Color Of(Severity s) => s == Severity.Error ? Error : s == Severity.Warning ? Warning : Info;
        static Color Lin(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        void Update()
        {
            if (LabInput.KeyDown(Key.F)) FixAll();
            if (LabInput.KeyDown(Key.Z)) Undo();
            if (LabInput.KeyDown(Key.N))
            {
                seed++;
                NewProject();
            }

            hovered = null;
            var cam = Camera.main;
            if (cam != null && !LabInput.MouseOverPanel)
            {
                Vector2 p = cam.ScreenToWorldPoint(LabInput.MousePosition);
                foreach (var kv in nodes)
                    if (kv.Value.Contains(p) && set.Find(kv.Key) != null) hovered = kv.Key;
                if (LabInput.LeftDown) selected = hovered;
            }
        }

        void Remember()
        {
            undo.Push(set.Clone());
        }

        void FixAll()
        {
            Remember();
            fixedCount += validator.FixAll(set);
            Refresh();
        }

        void Fix(Issue issue)
        {
            Remember();
            Validator.Fix(set, issue);
            fixedCount++;
            Refresh();
        }

        void Undo()
        {
            if (undo.Count == 0) return;
            set = undo.Pop();
            fixedCount = Mathf.Max(0, fixedCount - 1);
            Refresh();
        }

        void LateUpdate()
        {
            shapes.Clear();
            // References: faint for all, bright for the selected asset's (out) and its users (in)
            foreach (var a in set.Assets)
            {
                if (!nodes.TryGetValue(a.Guid, out var from)) continue;
                foreach (var g in a.References)
                {
                    if (!nodes.TryGetValue(g, out var to) || set.Find(g) == null) continue;
                    bool lit = selected != null && (a.Guid == selected || g == selected);
                    if (selected != null && !lit) continue;
                    var c = lit ? (a.Guid == selected ? new Color(1f, 1f, 1f, 0.8f) : new Color(0.5f, 0.85f, 1f, 0.8f)) : new Color(1f, 1f, 1f, 0.05f);
                    shapes.Line(new Vector3(from.xMax, from.center.y), new Vector3(to.xMin, to.center.y), Lin(c));
                }
            }
            foreach (var a in set.Assets)
            {
                if (!nodes.TryGetValue(a.Guid, out var r)) continue;
                bool used = reachable.Contains(a.Guid);
                var fill = KindColor(a.Kind) * (used ? 0.55f : 0.22f);
                fill.a = 1f;
                shapes.FillRect(r, Lin(fill));
                var worst = Worst(a.Guid);
                if (worst != null) shapes.FillRect(new Rect(r.x, r.y, 0.3f, r.height), Lin(Of(worst.Value)));
                if (a.Guid == selected || a.Guid == hovered) shapes.Rect(new Rect(r.x - 0.08f, r.y - 0.08f, r.width + 0.16f, r.height + 0.16f), Lin(Color.white));
            }
            shapes.Render();
        }

        void OnGUI()
        {
            var cam = Camera.main;
            if (cam != null && Event.current.type == EventType.Repaint)
            {
                float pixels = cam.WorldToScreenPoint(new Vector3(1f, 0f)).x - cam.WorldToScreenPoint(Vector3.zero).x;
                var header = LabSkin.Label(12f, PanelGUI.Scale, FontStyle.Bold, LabSkin.Text);
                foreach (var (name, x, y) in headers)
                {
                    var p = cam.WorldToScreenPoint(new Vector3(x, y));
                    GUI.Label(new Rect(p.x, Screen.height - p.y, 300f, 24f), name, header);
                }
                // Names fit once the nodes are big enough on screen
                if (pixels * NodeH > 11f)
                {
                    var style = LabSkin.Label(Mathf.Clamp(pixels * NodeH * 0.42f, 8f, 13f) / PanelGUI.Scale, PanelGUI.Scale, FontStyle.Normal, LabSkin.Text);
                    style.clipping = TextClipping.Clip;
                    foreach (var a in set.Assets)
                    {
                        if (!nodes.TryGetValue(a.Guid, out var r)) continue;
                        var p = cam.WorldToScreenPoint(new Vector3(r.x + 0.45f, r.yMax));
                        GUI.Label(new Rect(p.x, Screen.height - p.y, (r.width - 0.5f) * pixels, r.height * pixels), a.Name, style);
                    }
                }
            }

            PanelGUI.Begin();
            PanelGUI.Title("Asset Validator", "Rules over a project, and their fixes");

            PanelGUI.Header("Project");
            int errors = issues.FindAll(i => i.Severity == Severity.Error).Count, warnings = issues.FindAll(i => i.Severity == Severity.Warning).Count;
            PanelGUI.Value("Assets · in use", $"{set.Count} · {reachable.Count}");
            PanelGUI.Value("Errors · warnings · notes", $"{errors} · {warnings} · {issues.Count - errors - warnings}", errors > 0 ? Error : warnings > 0 ? Warning : (Color?)null);
            PanelGUI.Value("Texture memory", $"{startMemory / 1048576f:0.0} → {set.TextureMemory() / 1048576f:0.0} MB");
            PanelGUI.Value("Fixes applied", $"{fixedCount}");

            PanelGUI.Header("Rules");
            foreach (var rule in validator.Rules)
            {
                int n = issues.FindAll(i => i.Rule == rule).Count;
                bool on = PanelGUI.Toggle($"{rule.Name}  ({n})", rule.Enabled);
                if (on != rule.Enabled)
                {
                    rule.Enabled = on;
                    Refresh();
                }
            }

            var focus = selected != null ? set.Find(selected) : null;
            PanelGUI.Header(focus != null ? focus.Name : "Issues");
            if (focus != null)
            {
                PanelGUI.Muted($"{focus.Path} · {focus.Kind}{(reachable.Contains(focus.Guid) ? "" : " · unused")}");
                if (focus.Kind == Kind.Texture) PanelGUI.Value("Size · imported at", $"{focus.Width} × {focus.Height} · {Mathf.Min(focus.MaxSize, Mathf.Max(focus.Width, focus.Height))}{(focus.Readable ? " · Read/Write" : "")}");
                PanelGUI.Value("Uses · used by", $"{focus.References.Count} · {set.UsedBy(focus.Guid).Count}");
            }
            int shown = 0;
            Issue toFix = null;
            foreach (var issue in issues)
            {
                if (focus != null && issue.Asset != focus) continue;
                if (shown++ == 8)
                {
                    PanelGUI.Muted($"and {issues.Count - 8} more: click an asset");
                    break;
                }
                PanelGUI.Value(focus != null ? issue.Rule.Name : issue.Asset.Name, focus != null ? "" : issue.Rule.Name, Of(issue.Severity));
                if (focus != null) PanelGUI.Muted(issue.Message);
                if (issue.Fixable && focus != null && PanelGUI.Button($"Fix: {issue.Rule.Name}")) toFix = issue;
            }
            if (shown == 0) PanelGUI.Muted(focus != null ? "Nothing to report." : "Every enabled rule passes.");
            if (toFix != null) Fix(toFix);

            PanelGUI.Header("Actions");
            perRule = PanelGUI.IntSlider("Problems of each kind", perRule, 0, 4);
            if (PanelGUI.Button("Fix everything that can be fixed (F)")) FixAll();
            if (PanelGUI.Button($"Undo (Z) · {undo.Count}")) Undo();
            if (PanelGUI.Button("New project (N)"))
            {
                seed++;
                NewProject();
            }
            PanelGUI.Muted("Colour by kind; dim when nothing in the build uses it; a red, yellow or blue edge marks an error, warning or note.");
            PanelGUI.End();
        }
    }
}
