// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using DevTools.Shared;
using Debug = UnityEngine.Debug;
using Keys = UnityEngine.InputSystem.Key;

namespace DevTools.GameConsole
{
    /// <summary> A yard of loose things and the console that rules it: type, and see what can come next </summary>
    [DemoScene("GC_GameConsole")]
    public class GameConsoleDemo : MonoBehaviour
    {
        static readonly Color Name = new Color(0.45f, 0.79f, 0.98f), Number = new Color(0.97f, 0.7f, 0.42f), Quoted = new Color(0.62f, 0.86f, 0.55f), Dollar = new Color(0.82f, 0.64f, 0.98f), Faint = new Color(0.66f, 0.7f, 0.79f), Wrong = new Color(1f, 0.42f, 0.38f), Careful = new Color(1f, 0.8f, 0.35f);
        static readonly (string, string)[] Scripts =
        {
            ("Tower and blast", "delete all; tower 10; wait 1.5; explode 1,1,1 14"),
            ("Dominoes", "delete all; dominoes; wait 1; push domino_1 1.5,0,0"),
            ("Rain of ducks", "delete all; repeat 60 { spawn duck 1 (random -4 4),(random 0 4),(random -4 4) (random 0.6 1.5); wait 0.12 }"),
            ("Bombs in a ring", "delete all; pyramid barrel 8; wait 1; repeat 6 { explode (random -5 5),0,(random -1 2) 8 5; wait 0.5 }"),
            ("On the Moon", "gravity 1.62; bounce 0.6; hour 23; spawn ball 24; push ball_* 0,3,0"),
            ("Half a million commands", "repeat 500000 { set n $i }; echo counted up to $n"),
            ("All as at the start", "stop; delete all; reset; tower 6 -3,0,1; pyramid barrel 4 3,0,-1"),
        };
        static readonly string[] Lesson = { "spawn duck 12", "paint duck_* pink", "explode 0,0,0 9", "gravity 1.6", "lift all 3", "gravity 9.81", "repeat 5 { spawn crate 1 $i,$i,0; wait 0.2 }", "help spawn" };

        Registry registry;
        Log log;
        Runner runner;
        Basics basics;
        Yard yard;
        Camera cam;
        OrbitCamera orbit;
        UniversalRenderPipelineAsset pipeline;
        float shadowDistance;
        readonly Dictionary<Keys, string> bound = new Dictionary<Keys, string>();

        string line = "";
        int caret, place = -1;         // place: where the caret has to go on the next chance
        bool focus, typing, looking = true;
        Help help = new Help();
        ConsoleError error;
        int chosen;
        bool moved;                    // the list was moved with the arrows, so Enter takes from it
        readonly Past past = new Past();
        readonly List<int> shown = new List<int>();
        int version = -1;
        string filtered;
        float scroll;
        readonly bool[] levels = { true, true, true, true };
        double clock, took;
        Thing under;

        int lesson = -1, letters;      // the lines that write themselves
        float next;
        bool still;                    // taking a picture: the mouse of whoever is there does not count

        GUIStyle text, input, faint, small;
        float styled = -1f;

        void Awake()
        {
            log = new Log();
            registry = new Registry();
            runner = new Runner(registry, log);
            basics = new Basics(registry, log);
            var sun = FindFirstObjectByType<Light>();
            if (sun == null) sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
            yard = new Yard(sun);
            registry.Kinds.Add<Things>(new Kind { Name = "name of things", Read = yard.Choose, Write = v => string.Join(" ", ((Things)v).List.ConvertAll(t => t.Name)), Options = yard.Options });
            registry.Add(yard);
            registry.Add(this);
            pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null) { shadowDistance = pipeline.shadowDistance; pipeline.shadowDistance = 55f; }
            cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false; cam.fieldOfView = 45f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 500f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
                if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
                orbit.MinDistance = 4f; orbit.MaxDistance = 60f; orbit.Target = new Vector3(0f, 2f, 0f); orbit.Distance = 21f; orbit.Yaw = -24f; orbit.Pitch = 17f; Place();
            }
            Application.logMessageReceived += Heard;
            log.Write("Click here or press Enter to write. Tab completes, the arrows choose, and help tells what there is.");
            runner.Start("tower 6 -3,0,1; pyramid barrel 4 3,0,-1", false);
            var args = Environment.GetCommandLineArgs();
            string Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
            if (Arg("-gcRun") is string run) { still = true; Submit(run); }
            if (Arg("-gcLine") is string half) { still = true; Write(half, half.Length); }
            if (!still) { lesson = 0; next = 2.5f; }
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= Heard;
            if (pipeline != null) pipeline.shadowDistance = shadowDistance;
            if (cam != null) cam.ResetProjectionMatrix();
            yard?.Dispose();
        }

        void Heard(string message, string stack, LogType type) => log.Write(message, type == LogType.Log ? Level.Info : type == LogType.Warning ? Level.Warning : Level.Error, (float)clock);

        [Command("bind", "Runs commands with a key, while you are not writing")]
        void Bind(Keys key, Script commands)
        {
            if (key == Keys.Escape || key == Keys.H || key == Keys.F12 || key == Keys.Enter || key == Keys.None) throw new InvalidOperationException("that key already does something here");
            if (commands.Text.Trim().Length == 0) bound.Remove(key); else bound[key] = commands.Text;
        }

        [Command("camera", "Turns the camera and moves it away")]
        void Look(float yaw, float pitch = 17f, float distance = 21f) { orbit.Yaw = yaw; orbit.Pitch = Mathf.Clamp(pitch, -5f, 89f); orbit.Distance = Mathf.Clamp(distance, orbit.MinDistance, orbit.MaxDistance); Place(); }

        /// <summary> At once, also while the mouse is over a panel and the orbit is off </summary>
        void Place() { var turn = Quaternion.Euler(orbit.Pitch, orbit.Yaw, 0f); cam.transform.SetPositionAndRotation(orbit.Target - turn * Vector3.forward * orbit.Distance, turn); }

        [Command("copy", "Puts what config writes in the clipboard")]
        string Copy() { GUIUtility.systemCopyBuffer = registry.Keep(); return "copied"; }

        // ───────────────────────────── Writing ─────────────────────────────

        void Write(string to, int at) { line = to; caret = place = at; Think(); }

        void Think()
        {
            var watch = Stopwatch.StartNew();
            help = Finder.Suggest(registry, line, caret, runner.Names.Keys);
            error = runner.Check(line);
            took = watch.Elapsed.TotalMilliseconds;
            chosen = 0; moved = false;
            looking = line.Trim().Length > 0;
        }

        bool Listing => looking && help.List.Count > 0 && !past.Browsing && !(help.List.Count == 1 && help.List[0].Text == line.Substring(help.Start, Mathf.Min(help.End, line.Length) - help.Start));

        void Submit(string what)
        {
            past.Add(what);
            runner.Start(what);
            scroll = 0f;
            Write("", 0);
        }

        void Accept(Suggestion s)
        {
            int end = Mathf.Min(help.End, line.Length);
            bool dollar = help.Start > 0 && line[help.Start - 1] == '$', last = end == line.Length;
            Write(line.Substring(0, help.Start) + s.Text + (last && !dollar ? " " : "") + line.Substring(end), help.Start + s.Text.Length + (last && !dollar ? 1 : 0));
        }

        /// <summary> Puts the name of what was clicked where the caret is </summary>
        void Insert(string name)
        {
            string before = line.Substring(0, caret), after = line.Substring(caret);
            if (before.Length > 0 && !char.IsWhiteSpace(before[before.Length - 1]) && "({".IndexOf(before[before.Length - 1]) < 0) before += " ";
            Write(before + name + (after.Length == 0 ? " " : after), before.Length + name.Length + (after.Length == 0 ? 1 : 0));
        }

        void Keyboard()
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || !typing) return;
            lesson = -1;
            bool used = true;
            if (e.keyCode == KeyCode.Tab || e.character == '\t') { if (e.keyCode == KeyCode.Tab && Listing) Accept(help.List[chosen]); }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { if (moved && Listing) Accept(help.List[chosen]); else if (line.Trim().Length > 0) Submit(line); }
            else if (e.character == '\n') { }
            else if (e.keyCode == KeyCode.Escape) { if (Listing) looking = false; else { GUIUtility.keyboardControl = 0; focus = false; } }
            else if (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.DownArrow)
            {
                int way = e.keyCode == KeyCode.UpArrow ? 1 : -1; // the list grows upwards, with the best next to the line
                if (Listing) { chosen = (chosen + way + help.List.Count) % help.List.Count; moved = true; }
                else { string old = way > 0 ? past.Back(line) : past.Forward(line); bool browsing = past.Browsing; if (old != line || browsing) { Write(old, old.Length); looking = false; } }
            }
            else if (e.keyCode == KeyCode.L && e.control) log.Clear();
            else used = false;
            if (used) e.Use(); else if (e.keyCode != KeyCode.None && !e.shift && !e.control) past.Leave();
        }

        void Teach(float seconds)
        {
            if (lesson < 0 || (next -= seconds) > 0f) return;
            if (lesson >= Lesson.Length) { lesson = -1; return; }
            string all = Lesson[lesson];
            if (letters < all.Length) { letters++; Write(all.Substring(0, letters), letters); next = letters == all.Length ? 1f : 0.075f; }
            else { Submit(all); letters = 0; lesson++; next = 2.4f; }
        }

        // ───────────────────────────── The yard ─────────────────────────────

        void Update()
        {
            float seconds = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            clock += seconds;
            Teach(seconds);
            runner.Tick(clock);
            yard.Apply(seconds);
            if (LabInput.KeyDown(Keys.Enter) || LabInput.KeyDown(Keys.NumpadEnter)) { focus = true; lesson = -1; }
            foreach (var b in new List<KeyValuePair<Keys, string>>(bound)) if (LabInput.KeyDown(b.Key)) runner.Start(b.Value, false);
            if (cam == null) return;
            var mouse = LabInput.MousePosition;
            bool free = !LabInput.MouseOverPanel && !Area.Contains(new Vector2(mouse.x, Screen.height - mouse.y)) && mouse.x > PanelGUI.LeftInset;
            orbit.enabled = !still && (free || LabInput.RightHeld);
            if (still) Place();
            cam.ResetProjectionMatrix();
            var m = cam.projectionMatrix;
            m.m02 -= (PanelGUI.LeftInset - PanelGUI.ScreenWidth) / Screen.width;
            m.m12 -= (Screen.height - Area.y) / Screen.height;
            cam.projectionMatrix = m;
            var now = free && !still && !LabInput.RightHeld && Physics.Raycast(cam.ScreenPointToRay(mouse), out var hit) ? yard.Of(hit.collider) : null;
            if (now != under) { yard.Light(under, false); yard.Light(now, true); under = now; }
            if (under != null && LabInput.LeftDown) { lesson = -1; Insert(under.Name); focus = true; }
        }

        void FixedUpdate() => yard.Step();

        // ───────────────────────────── On screen ─────────────────────────────

        float K => OverlayScale.Current;
        Rect Area { get { float x = PanelGUI.LeftInset + 10f * K, tall = Screen.height * 0.35f, foot = PanelGUI.LeftInset > 0f ? 12f * K : 60f * K; return new Rect(x, Screen.height - tall - foot, Mathf.Max(200f, Screen.width - PanelGUI.ScreenWidth - x), tall); } }

        void Styles()
        {
            if (styled == K && text != null) return;
            styled = K;
            text = new GUIStyle(LabSkin.Label(15f, K, FontStyle.Normal, Color.white, TextAnchor.MiddleLeft)) { wordWrap = false, richText = false, clipping = TextClipping.Clip, padding = new RectOffset(), margin = new RectOffset() };
            var font = LabSkin.Monospace(text.fontSize);
            if (font != null) text.font = font;
            small = new GUIStyle(text) { fontSize = OverlayScale.Font(13f, K), font = null, alignment = TextAnchor.MiddleCenter };
            faint = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft };
            input = new GUIStyle(text);
            input.normal.textColor = input.hover.textColor = input.focused.textColor = input.active.textColor = Color.clear;
        }

        float Wide(string s) => text.CalcSize(new GUIContent(s)).x;

        float Say(float x, Rect row, string s, Color c, GUIStyle style = null)
        {
            style ??= text;
            float w = style.CalcSize(new GUIContent(s)).x;
            if (Event.current.type == EventType.Repaint) { style.normal.textColor = c; style.Draw(new Rect(x, row.y, w + 2f, row.height), s, false, false, false, false); }
            return x + w;
        }

        void OnGUI()
        {
            GUI.skin = LabSkin.Get(K);
            Styles();
            if (yard.Names) Labels();
            DrawConsole();
            DrawPanel();
        }

        void Labels()
        {
            int n = 0;
            foreach (var t in yard.All)
            {
                if (n++ > 120) break;
                var p = cam.WorldToScreenPoint(t.Body.position + Vector3.up * (t.Size * 0.75f));
                if (p.z < 0f || Screen.height - p.y > Area.y - 12f * K) continue;
                Say(p.x - 24f * K, new Rect(0f, Screen.height - p.y - 10f * K, 0f, 20f * K), t.Name, new Color(1f, 1f, 1f, 0.9f), faint);
            }
        }

        void DrawConsole()
        {
            var e = Event.current;
            var area = Area;
            float row = 21f * K, pad = 12f * K;
            var field = new Rect(area.x + 8f * K, area.yMax - 40f * K, area.width - 16f * K, 32f * K);
            var hint = new Rect(field.x + 6f * K, field.y - 24f * K, field.width - 12f * K, 22f * K);
            LabSkin.DrawRounded(area, 10f * K, new Color(0.045f, 0.052f, 0.078f, 0.93f));

            // ─── the lines written before
            var view = new Rect(area.x + pad, area.y + 34f * K, area.width - pad * 2f, hint.y - area.y - 38f * K);
            Say(area.x + pad, new Rect(0f, area.y + 6f * K, 0f, 24f * K), runner.Running > 0 ? "running " + runner.Running + (runner.Running == 1 ? " script" : " scripts") : "console", runner.Running > 0 ? Careful : Faint, faint);
            float right = area.xMax - pad;
            for (int i = 3; i >= 1; i--)
            {
                string label = (i == 1 ? "lines " : i == 2 ? "warnings " : "errors ") + log.Of((Level)i);
                float w = small.CalcSize(new GUIContent(label)).x + 18f * K;
                var chip = new Rect(right - w, area.y + 7f * K, w, 22f * K);
                LabSkin.DrawRounded(chip, 6f * K, levels[i] ? new Color(0.17f, 0.2f, 0.28f) : new Color(0.09f, 0.1f, 0.14f));
                Say(chip.x + 9f * K, chip, label, !levels[i] ? Faint : i == 1 ? LabSkin.Text : i == 2 ? Careful : Wrong, faint);
                if (GUI.Button(chip, GUIContent.none, GUIStyle.none)) { levels[i] = !levels[i]; version = -1; }
                right = chip.x - 6f * K;
            }
            if (basics.Filter.Length > 0) Say(area.x + pad + 110f * K, new Rect(0f, area.y + 6f * K, 0f, 24f * K), "only lines with \"" + basics.Filter + "\"", Careful, faint);
            if (version != log.Version || filtered != basics.Filter) { version = log.Version; filtered = basics.Filter; log.Find(filtered, l => levels[(int)l], shown); }
            int fit = Mathf.Max(1, (int)(view.height / row));
            if (e.type == EventType.ScrollWheel && area.Contains(e.mousePosition)) { scroll -= e.delta.y; e.Use(); }
            scroll = Mathf.Clamp(scroll, 0f, Mathf.Max(0, shown.Count - fit));
            int bottom = shown.Count - 1 - (int)scroll;
            for (int k = 0; k < fit && bottom - k >= 0; k++)
            {
                var entry = log[shown[bottom - k]];
                var r = new Rect(view.x, view.yMax - (k + 1) * row, view.width, row);
                if (entry.Level == Level.Command)
                {
                    float x = Say(r.x, r, "> ", Faint);
                    Paint(entry.Text, x, r, 0f);
                    if (e.type == EventType.MouseDown && r.Contains(e.mousePosition) && !Popup.Contains(e.mousePosition)) { Write(entry.Text, entry.Text.Length); looking = false; focus = true; lesson = -1; e.Use(); }
                }
                else
                {
                    float x = Say(r.x + Wide("> "), r, entry.Text, entry.Level == Level.Error ? Wrong : entry.Level == Level.Warning ? Careful : LabSkin.Text);
                    if (entry.Times > 1) Say(x + 10f * K, r, "×" + entry.Times, Faint);
                }
            }
            if (shown.Count > fit)
            {
                float tall = Mathf.Max(14f * K, view.height * fit / shown.Count), at = (view.height - tall) * (1f - scroll / (shown.Count - fit));
                LabSkin.DrawRounded(new Rect(area.xMax - 7f * K, view.y + at, 3f * K, tall), 1.5f * K, new Color(1f, 1f, 1f, 0.2f));
            }

            // ─── the line
            LabSkin.DrawRounded(field, 7f * K, typing ? new Color(0.13f, 0.155f, 0.22f) : new Color(0.09f, 0.105f, 0.15f));
            var letters = new Rect(field.x + 26f * K, field.y, field.width - 36f * K, field.height);
            Say(field.x + 10f * K, field, ">", typing ? Name : Faint);
            Keyboard();
            GUI.SetNextControlName("line");
            string now = GUI.TextField(letters, line, 2000, input);
            if (focus) { GUI.FocusControl("line"); focus = false; if (place < 0) place = line.Length; }
            typing = GUI.GetNameOfFocusedControl() == "line";
            float slid = 0f;
            if (typing)
            {
                var editor = (TextEditor)GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl);
                if (e.type == EventType.MouseDown) lesson = -1;
                if (now != line) { line = now; caret = Mathf.Clamp(editor.cursorIndex, 0, line.Length); place = -1; Think(); }
                else if (place >= 0) { editor.text = line; editor.cursorIndex = editor.selectIndex = Mathf.Min(place, line.Length); if (e.type == EventType.Repaint) place = -1; }
                else if (editor.cursorIndex != caret && editor.cursorIndex <= line.Length) { bool keep = looking; caret = editor.cursorIndex; Think(); looking = keep; }
                slid = editor.scrollOffset.x;
            }
            if (line.Length == 0 && !typing) Say(letters.x, letters, "Enter or click to write", Faint);
            GUI.BeginClip(letters);
            var inside = new Rect(0f, 0f, letters.width, letters.height);
            Paint(line, 0f, inside, slid);
            var bad = Told;
            if (bad != null && line.Length > 0)
            {
                float from = Wide(line.Substring(0, Mathf.Min(bad.At, line.Length))) - slid, to = bad.At >= line.Length ? from + 10f * K : Wide(line.Substring(0, Mathf.Min(bad.At + bad.Length, line.Length))) - slid;
                LabSkin.DrawRounded(new Rect(from, letters.height - 7f * K, to - from, 2f * K), 1f, Wrong);
            }
            if (Listing && caret == line.Length && help.List[chosen].Text.StartsWith(line.Substring(help.Start), StringComparison.OrdinalIgnoreCase))
                Say(Wide(line) - slid, inside, help.List[chosen].Text.Substring(line.Length - help.Start), new Color(1f, 1f, 1f, 0.28f));
            GUI.EndClip();

            Hint(hint, bad);
            if (Listing) List(letters, hint, slid);
        }

        /// <summary> The mistake to show, unless what is wrong is only that the word is not finished </summary>
        ConsoleError Told
        {
            get
            {
                if (error == null || line.Length == 0) return null;
                if (caret == line.Length && (error.At >= line.TrimEnd().Length || error.Message.EndsWith("never closed"))) return null;
                return error.At <= caret && error.At + error.Length >= caret && Listing ? null : error;
            }
        }

        void Hint(Rect r, ConsoleError bad)
        {
            if (bad != null) { Say(r.x, r, bad.Message, Wrong, faint); return; }
            if (help.Variable != null) { var v = help.Variable; Say(Say(r.x, r, v.Name, Name) + 12f * K, r, v.About + (v.Ranged ? ", from " + Kinds.Write(v.Min) + " to " + Kinds.Write(v.Max) : "") + ". Now " + registry.Kinds.Write(v.Get()), Faint, faint); return; }
            var c = help.Command;
            if (c == null) { if (line.Length == 0) Say(r.x, r, "Tab: complete  ·  ↑ ↓: choose, or lines from before  ·  click a thing: its name".Replace("↑ ↓", "up, down"), Faint, faint); return; }
            float x = Say(r.x, r, c.Name + " ", Name);
            for (int i = 0; i < c.Parameters.Length; i++) x = Say(x, r, registry.Signature(c.Parameters[i]) + " ", i == help.Argument ? Color.white : Faint);
            Say(x + 8f * K, r, help.Argument >= 0 ? c.Parameters[help.Argument].Name + ": " + registry.Kinds.Of(c.Parameters[help.Argument].Type).Name : c.About, help.Argument >= 0 ? Number : Faint, faint);
        }

        Rect popup;
        Rect Popup => Listing ? popup : default;

        void List(Rect letters, Rect hint, float slid)
        {
            const int most = 8;
            var e = Event.current;
            float row = 23f * K;
            int count = Mathf.Min(most, help.List.Count), first = Mathf.Clamp(chosen - most + 1, 0, help.List.Count - count);
            float names = 0f, wide = 0f;
            for (int i = 0; i < count; i++) { var s = help.List[first + i]; names = Mathf.Max(names, Wide(s.Text)); wide = Mathf.Max(wide, faint.CalcSize(new GUIContent(s.About)).x); }
            float width = Mathf.Min(names + (wide > 0f ? wide + 24f * K : 0f) + 24f * K, letters.width), x = Mathf.Min(letters.x + Wide(line.Substring(0, help.Start)) - slid - 10f * K, letters.xMax - width);
            bool more = help.List.Count > count;
            popup = new Rect(x, hint.y - count * row - (more ? row : 0f) - 12f * K, width, count * row + (more ? row : 0f) + 8f * K);
            LabSkin.DrawRounded(new Rect(popup.x - 1f, popup.y - 1f, popup.width + 2f, popup.height + 2f), 8f * K, new Color(0.3f, 0.36f, 0.5f));
            LabSkin.DrawRounded(popup, 8f * K, new Color(0.1f, 0.115f, 0.165f));
            if (more) Say(popup.x + 10f * K, new Rect(0f, popup.y + 4f * K, 0f, row), help.List.Count - count + " more", Faint, faint);
            GUI.BeginClip(popup);
            for (int i = 0; i < count; i++)
            {
                var s = help.List[first + i];
                var r = new Rect(4f * K, popup.height - 4f * K - (i + 1) * row, width - 8f * K, row);
                if (first + i == chosen) LabSkin.DrawRounded(r, 5f * K, new Color(0.19f, 0.3f, 0.45f));
                float at = 10f * K;
                for (int k = 0; k < s.Text.Length; k++) at = Say(10f * K + Wide(s.Text.Substring(0, k)), r, s.Text.Substring(k, 1), Array.IndexOf(s.Hits, k) >= 0 ? Name : LabSkin.Text);
                Say(names + 26f * K, r, s.About, Faint, faint);
                if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { Accept(s); focus = true; lesson = -1; e.Use(); break; }
            }
            GUI.EndClip();
        }

        /// <summary> A line in colours: names, numbers, quotes, values and brackets </summary>
        void Paint(string s, float x, Rect row, float slid)
        {
            if (Event.current.type != EventType.Repaint) return;
            bool first = true;
            for (int i = 0; i < s.Length;)
            {
                int from = i;
                char c = s[i];
                Color color = LabSkin.Text;
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { i = s.Length; color = Faint; }
                else if (c == '"') { i++; while (i < s.Length && s[i] != '"') i += s[i] == '\\' ? 2 : 1; i = Mathf.Min(s.Length, i + 1); color = Quoted; first = false; }
                else if (";(){}".IndexOf(c) >= 0) { i++; color = Faint; first = c != ')' && c != '}'; }
                else if (c == '$') { i++; while (i < s.Length && Reader.IsName(s[i])) i++; color = Dollar; first = false; }
                else
                {
                    while (i < s.Length && !char.IsWhiteSpace(s[i]) && ";(){}\"$".IndexOf(s[i]) < 0) i++;
                    string word = s.Substring(from, i - from);
                    if (first) color = registry.Knows(word) ? Name : LabSkin.Text;
                    else if (char.IsDigit(c) || ((c == '-' || c == ',' || c == '.') && word.Length > 1) || c == ',') color = Number;
                    first = false;
                }
                Say(x + Wide(s.Substring(0, from)) - slid, row, s.Substring(from, i - from), color);
            }
        }

        void DrawPanel()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Game console", "A yard ruled by commands");
            PanelGUI.Header("Try");
            foreach (var (name, script) in Scripts) if (PanelGUI.Button(name)) { lesson = -1; Submit(script); }
            if (PanelGUI.Button(lesson >= 0 ? "Stop writing by itself" : "Write by itself")) { if (lesson >= 0) { lesson = -1; Write("", 0); } else { lesson = letters = 0; next = 0.2f; } }
            PanelGUI.Header("Variables");
            PanelGUI.Muted("Made from the same marks the console reads");
            foreach (var v in registry.Variables.Values)
            {
                if (v.Type == typeof(float) && v.Ranged)
                {
                    float was = (float)v.Get(), to = PanelGUI.Slider(v.Name + (v.Changed ? " *" : ""), was, v.Min, v.Max);
                    if (to != was) v.Set(Mathf.Round(to * 100f) / 100f);
                }
                else if (v.Type == typeof(bool)) { bool was = (bool)v.Get(), to = PanelGUI.Toggle(v.Name, was); if (to != was) v.Set(to); }
                else PanelGUI.Value(v.Name, registry.Kinds.Write(v.Get()), v.Type == typeof(Color) ? (Color?)(Color)v.Get() : null);
            }
            PanelGUI.Header("Now");
            PanelGUI.Value("Things", yard.All.Count + " of " + Yard.Most);
            PanelGUI.Value("Commands run", runner.Done.ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
            PanelGUI.Value("Suggest and check", took.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms");
            foreach (var b in bound) PanelGUI.Value("Key " + b.Key, b.Value.Trim());
            PanelGUI.End();
        }
    }
}
