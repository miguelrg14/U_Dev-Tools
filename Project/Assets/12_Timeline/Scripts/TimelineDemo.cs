// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using DevTools.Shared;
using Keys = UnityEngine.InputSystem.Key;

namespace DevTools.Timeline
{
    /// <summary> An editor for short films: shots, titles, fades, signals and curves over time, and the film above it </summary>
    [DemoScene("TL_Timeline")]
    public class TimelineDemo : MonoBehaviour
    {
        enum Grab { None, Head, Clip, Start, End, Signal, Key }

        static readonly Color[] Paint = { new Color(0.27f, 0.5f, 0.74f), new Color(0.5f, 0.42f, 0.72f), new Color(0.36f, 0.38f, 0.45f), new Color(0.93f, 0.67f, 0.28f), new Color(0.35f, 0.72f, 0.52f) };
        static readonly Color Back = new Color(0.068f, 0.074f, 0.1f), Lane = new Color(0.105f, 0.115f, 0.152f), Head = new Color(1f, 0.42f, 0.32f);

        Film film;
        readonly History history = new History();
        Stage stage;
        ShapeBatch shapes;
        Camera cam;
        OrbitCamera orbit;
        UniversalRenderPipelineAsset pipeline;
        float shadowDistance;

        float time, speed = 1f, zoom = 1f, scroll;
        bool playing = true, director, ripple = true, snap = true;
        int track, item = -1; // what is chosen
        Grab grab;
        float grabOffset, snapped = -1f, message;
        string said;
        readonly List<Signal> fired = new List<Signal>();
        readonly Dictionary<Signal, float> lit = new Dictionary<Signal, float>();
        int count;

        void Awake()
        {
            film = Keeper.Make();
            shapes = new ShapeBatch();
            var sun = FindFirstObjectByType<Light>();
            if (sun == null) sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
            stage = new Stage(sun);
            pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null) { shadowDistance = pipeline.shadowDistance; pipeline.shadowDistance = 110f; }
            cam = Camera.main;
            if (cam != null)
            {
                cam.orthographic = false; cam.nearClipPlane = 0.3f; cam.farClipPlane = 1500f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Back;
                if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
                orbit.MinDistance = 5f; orbit.MaxDistance = 260f; orbit.Target = new Vector3(-10f, 4f, -8f); orbit.Distance = 95f; orbit.Yaw = 25f; orbit.Pitch = 32f; orbit.enabled = false;
            }
            track = 0; item = 3;
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-tlTime");
            if (at >= 0 && at + 1 < args.Length && float.TryParse(args[at + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float t)) { time = t; playing = false; }
            at = Array.IndexOf(args, "-tlTrack");
            if (at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out track)) item = 1;
            if (Array.IndexOf(args, "-tlDirector") >= 0) SetDirector(true);
        }

        void OnDestroy()
        {
            if (pipeline != null) pipeline.shadowDistance = shadowDistance;
            if (cam != null) cam.rect = new Rect(0f, 0f, 1f, 1f);
            stage?.Dispose(); shapes?.Dispose();
        }

        void SetDirector(bool on) { director = on; if (orbit != null) orbit.enabled = on; }
        void Say(string text) { said = text; message = 2.5f; }
        void Undo() { film = history.Undo(film); Check(); }
        void Redo() { film = history.Redo(film); Check(); }
        void Check() { if (track >= film.Tracks.Count) track = 0; if (item >= Count(film.Tracks[track])) item = -1; }
        static int Count(Track t) => t.Kind == TrackKind.Curve ? t.Curve.Keys.Count : t.Kind == TrackKind.Signals ? t.Signals.Count : t.Clips.Count;

        // ───────────────────────────── Layout, in screen pixels from the top ─────────────────────────────

        float K => OverlayScale.Current;
        const float HeadWide = 104f, RowHigh = 25f, Tall = 92f, RulerHigh = 24f;
        float Rows() { float h = 0f; for (int i = 0; i < film.Tracks.Count; i++) h += RowOf(i); return h; }
        float RowOf(int i) => i == track && film.Tracks[i].Kind == TrackKind.Curve ? Tall : RowHigh;
        float FullHeight => (RulerHigh + (film.Tracks.Count - 1) * RowHigh + Tall + 14f + (PanelGUI.LeftInset > 0f ? 6f : 52f)) * K; // with the help hidden, the menu buttons are under the names

        /// <summary> The whole strip at the foot of the screen, and inside it the part with time </summary>
        Rect Strip => new Rect(0f, Screen.height - FullHeight, Screen.width, FullHeight);
        Rect Lanes { get { float x = PanelGUI.LeftInset + (HeadWide + 10f) * K; return new Rect(x, Strip.y + (RulerHigh + 6f) * K, Mathf.Max(100f, Screen.width - PanelGUI.ScreenWidth - 14f * K - x), Rows() * K); } }
        float PerSecond => Lanes.width / film.Length * zoom;
        float X(float t) => Lanes.x + (t - scroll) * PerSecond;
        float T(float x) => (x - Lanes.x) / PerSecond + scroll;
        Rect Row(int i) { float y = Lanes.y; for (int k = 0; k < i; k++) y += RowOf(k) * K; return new Rect(Lanes.x, y, Lanes.width, RowOf(i) * K - 2f * K); }
        float Y(Track t, Rect r, float v) => Mathf.Lerp(r.yMax - 7f * K, r.y + 7f * K, Mathf.InverseLerp(t.Low, t.High, v));

        // ───────────────────────────── Update ─────────────────────────────

        void Update()
        {
            bool ctrl = LabInput.KeyHeld(Keys.LeftCtrl) || LabInput.KeyHeld(Keys.RightCtrl);
            if (GUIUtility.keyboardControl == 0)
            {
                if (LabInput.KeyDown(Keys.Space)) playing = !playing;
                if (ctrl && LabInput.KeyDown(Keys.Z)) Undo();
                if (ctrl && LabInput.KeyDown(Keys.Y)) Redo();
                if (LabInput.KeyDown(Keys.S) && !ctrl) Split();
                if (LabInput.KeyDown(Keys.K)) AddHere();
                if (LabInput.KeyDown(Keys.V)) SetDirector(!director);
                if (LabInput.KeyDown(Keys.Delete) || LabInput.KeyDown(Keys.Backspace)) Remove();
                if (LabInput.KeyDown(Keys.LeftArrow)) { time = Mathf.Max(0f, time - (LabInput.Shift ? 1f : 1f / 24f)); playing = false; }
                if (LabInput.KeyDown(Keys.RightArrow)) { time = Mathf.Min(film.Length, time + (LabInput.Shift ? 1f : 1f / 24f)); playing = false; }
                if (LabInput.KeyDown(Keys.Home)) time = 0f;
            }
            if (playing && grab != Grab.Head)
            {
                float before = time;
                time += Mathf.Min(Time.deltaTime, 0.25f) * speed;
                if (time >= film.Length) time -= film.Length;
                fired.Clear();
                film.Fired(before, time, fired);
                foreach (var s in fired) { lit[s] = Time.time; count++; }
            }
            message -= Time.deltaTime;
            shapes.Clear();
            stage.Draw(film, time, shapes);
            Place();
            if (director) DrawShots();
            shapes.Render();
        }

        Vector3 Where(string who, float t) => Keeper.Where(film, who, t);

        void Place()
        {
            if (cam == null) return;
            // The film goes above the strip
            float share = Mathf.Clamp(Strip.height / Screen.height, 0f, 0.8f);
            cam.rect = new Rect(0f, share, 1f, 1f - share);
            if (!director)
            {
                var pose = film.Camera(time, Where);
                cam.transform.SetPositionAndRotation(pose.At, Quaternion.LookRotation(pose.Aim - pose.At));
                cam.fieldOfView = pose.Fov;
            }
            else cam.fieldOfView = 42f;
        }

        void LateUpdate()
        {
            if (cam == null) return;
            if (orbit != null && Mouse.current != null) orbit.enabled = director && Screen.height - LabInput.MousePosition.y < Strip.y;
            cam.ResetProjectionMatrix();
            var m = cam.projectionMatrix;
            m.m02 -= (PanelGUI.LeftInset - PanelGUI.ScreenWidth) / Screen.width;
            cam.projectionMatrix = m;
        }

        /// <summary> The way of every shot, and what the camera sees now, from outside </summary>
        void DrawShots()
        {
            var clips = film["Camera"].Clips;
            for (int i = 0; i < clips.Count; i++)
            {
                var c = clips[i];
                bool chosen = track == 0 && item == i;
                Color color = chosen ? new Color(1f, 0.8f, 0.35f) : new Color(0.6f, 0.75f, 0.95f, 0.45f);
                Vector3 last = c.Vector(0, c.Along(c.Start));
                for (int k = 1; k <= 16; k++) { Vector3 p = c.Vector(0, c.Along(c.Start + c.Length * k / 16f)); shapes.Line(last, p, color); last = p; }
                if (chosen) for (int e = 0; e < 2; e++) { float t = e == 0 ? c.Start : c.End; Eye(c, t, color); }
            }
            var now = film.Camera(time, Where);
            Frustum(now, 7f, new Color(1f, 0.42f, 0.32f));
            shapes.Line(now.At, now.Aim, new Color(1f, 0.42f, 0.32f, 0.35f));
        }

        void Eye(Clip c, float t, Color color)
        {
            float u = c.Along(t);
            Frustum(new Pose { At = c.Vector(0, u), Aim = c.Vector(6, u) + (c.Aim == "" ? Vector3.zero : Where(c.Aim, t)), Fov = Mathf.Lerp(c.Data[12], c.Data[13], u) }, 3f, color);
        }

        void Frustum(Pose p, float far, Color color)
        {
            var turn = Quaternion.LookRotation(p.Aim - p.At);
            float h = Mathf.Tan(p.Fov * 0.5f * Mathf.Deg2Rad) * far, w = h * 1.7f;
            Vector3 C(int x, int y) => p.At + turn * new Vector3(x * w, y * h, far);
            Vector3 a = C(-1, -1), b = C(1, -1), c = C(1, 1), d = C(-1, 1);
            foreach (var q in new[] { a, b, c, d }) shapes.Line(p.At, q, color);
            shapes.Line(a, b, color); shapes.Line(b, c, color); shapes.Line(c, d, color); shapes.Line(d, a, color);
        }

        // ───────────────────────────── Changing ─────────────────────────────

        void Split()
        {
            var t = film.Tracks[track];
            if (t.Kind == TrackKind.Curve || t.Kind == TrackKind.Signals) { Say("Only clips can be cut"); return; }
            history.Record(film);
            if (film.Split(t, time)) { Say("Cut: the film is the same, now in two pieces"); item = -1; }
            else Say("No clip to cut here, or it is mixing with the next one");
        }

        void Remove()
        {
            if (item < 0) return;
            history.Record(film);
            var t = film.Tracks[track];
            if (t.Kind == TrackKind.Curve) { if (t.Curve.Keys.Count > 1) t.Curve.Keys.RemoveAt(item); else Say("A curve needs a key"); }
            else if (t.Kind == TrackKind.Signals) t.Signals.RemoveAt(item);
            else film.Remove(t, item, ripple);
            item = -1;
        }

        void AddHere()
        {
            history.Record(film);
            var t = film.Tracks[track];
            switch (t.Kind)
            {
                case TrackKind.Curve: item = t.Curve.Set(new Key(time, t.Curve.At(time))); break;
                case TrackKind.Signals: t.Signals.Add(new Signal { Time = time, Name = "Bell" }); item = t.Signals.Count - 1; break;
                default:
                    var c = film.Insert(t, time, t.Kind == TrackKind.Titles ? 2f : 3f);
                    if (c == null) { Say("There is no room from here on"); return; }
                    c.Name = t.Kind == TrackKind.Titles ? "Something to say" : t.Kind == TrackKind.Shots ? "New shot" : "Fade";
                    if (t.Kind == TrackKind.Shots) { Aim(c, 0); Aim(c, 1); }
                    if (t.Kind == TrackKind.Fade) c.Data[1] = 1f;
                    item = t.Clips.IndexOf(c);
                    break;
            }
        }

        /// <summary> One end of a shot, as seen now </summary>
        void Aim(Clip c, int end)
        {
            Transform eye = cam.transform;
            float t = end == 0 ? c.Start : c.End, far = 20f;
            Vector3 aim = eye.position + eye.forward * far;
            if (c.Aim != "") { far = Mathf.Max(3f, Vector3.Dot(Where(c.Aim, t) - eye.position, eye.forward)); aim = eye.position + eye.forward * far - Where(c.Aim, t); }
            c.From = 0f; c.To = 1f;
            c.SetVector(end * 3, eye.position); c.SetVector(6 + end * 3, aim); c.Data[12 + end] = cam.fieldOfView;
        }

        // ───────────────────────────── The strip ─────────────────────────────

        void OnGUI()
        {
            FilmOverlay();
            DrawStrip();
            Panel();
            Mouse_();
        }

        static readonly Dictionary<Color32, Texture2D> plain = new Dictionary<Color32, Texture2D>();

        /// <summary> The colour goes in the texture and not in the tint: in linear space a tint is read one way on Windows and another on the web </summary>
        static void Fill(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint || r.width <= 0f || r.height <= 0f) return;
            Color32 key = new Color(c.r, c.g, c.b, 1f);
            if (!plain.TryGetValue(key, out var texture) || texture == null)
            {
                texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                texture.SetPixel(0, 0, key); texture.Apply();
                plain[key] = texture;
            }
            var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, c.a); GUI.DrawTexture(r, texture); GUI.color = old;
        }

        void FilmOverlay()
        {
            float k = K, x = PanelGUI.LeftInset, w = Screen.width - PanelGUI.ScreenWidth - x;
            if (!director)
            {
                Fill(new Rect(0f, 0f, Screen.width, Strip.y), new Color(0f, 0f, 0f, film.Dark(time)));
                string title = film.Title(time, out float seen);
                if (title != null)
                {
                    var r = new Rect(x + w * 0.1f, Strip.y - 72f * k, w * 0.8f, 44f * k);
                    GUI.Label(new Rect(r.x + 2f * k, r.y + 2f * k, r.width, r.height), title, LabSkin.Label(25, k, FontStyle.Italic, new Color(0f, 0f, 0f, 0.8f * seen), TextAnchor.MiddleCenter));
                    GUI.Label(r, title, LabSkin.Label(25, k, FontStyle.Italic, new Color(1f, 0.97f, 0.9f, seen), TextAnchor.MiddleCenter));
                }
            }
            else GUI.Label(new Rect(x + 16f * k, 12f * k, w, 26f * k), "From outside: the red camera is the one of the film", LabSkin.Label(14, k, FontStyle.Normal, new Color(1f, 1f, 1f, 0.8f)));
            if (message > 0f) GUI.Label(new Rect(x, 14f * k, w - 16f * k, 28f * k), said, LabSkin.Label(16, k, FontStyle.Bold, new Color(1f, 0.85f, 0.5f, Mathf.Clamp01(message * 2f)), TextAnchor.MiddleRight));
        }

        static string Code(float t) => $"{(int)t:00}:{(int)(t % 1f * 24f + 0.001f):00}";

        void DrawStrip()
        {
            float k = K;
            Rect strip = Strip, lanes = Lanes;
            Fill(strip, Back); Fill(new Rect(0f, strip.y, Screen.width, 1f), new Color(1f, 1f, 1f, 0.14f));
            var small = LabSkin.Label(11, k, FontStyle.Normal, LabSkin.MutedText, TextAnchor.MiddleLeft);
            // Seconds, as many as fit
            float every = PerSecond > 60f * k ? 1f : PerSecond > 24f * k ? 2f : 5f;
            for (float t = 0f; t <= film.Length + 0.01f; t += every)
            {
                float x = X(t);
                if (x < lanes.x - 1f || x > lanes.xMax + 1f) continue;
                Fill(new Rect(x, lanes.y - 6f * k, 1f, lanes.height + 6f * k), new Color(1f, 1f, 1f, 0.055f));
                GUI.Label(new Rect(x + 3f * k, strip.y + 4f * k, 50f * k, 18f * k), $"{t:0} s", small);
            }
            for (int i = 0; i < film.Tracks.Count; i++)
            {
                var t = film.Tracks[i]; var r = Row(i);
                Fill(r, i == track ? Lane * 1.35f : Lane);
                var name = new Rect(PanelGUI.LeftInset + 8f * k, r.y, HeadWide * k, r.height);
                Fill(name, i == track ? Lane * 1.7f : Lane * 1.15f); Fill(new Rect(name.x, name.y, 3f * k, name.height), Paint[(int)t.Kind]);
                GUI.Label(new Rect(name.x + 10f * k, name.y, name.width, Mathf.Min(name.height, 23f * k)), t.Name, LabSkin.Label(13, k, i == track ? FontStyle.Bold : FontStyle.Normal, LabSkin.Text, TextAnchor.MiddleLeft));
                if (t.Kind == TrackKind.Curve) { if (r.height > 40f * k) GUI.Label(new Rect(name.x + 10f * k, name.y + 24f * k, name.width, 32f * k), $"{t.Curve.At(time):0.##}", LabSkin.Label(17, k, FontStyle.Bold, Paint[4])); }
                else for (int c = 0; c < t.Clips.Count; c++) DrawClip(t, i, c, r);
            }
            if (Event.current.type == EventType.Repaint) DrawInk();
            // The playhead, over everything
            float hx = X(time);
            if (hx >= lanes.x - 1f && hx <= lanes.xMax + 1f)
            {
                Fill(new Rect(hx - 1f, lanes.y - 8f * k, 2f * k, lanes.height + 8f * k), Head);
                LabSkin.DrawRounded(new Rect(Mathf.Clamp(hx - 26f * k, lanes.x, lanes.xMax - 52f * k), strip.y + 3f * k, 52f * k, 19f * k), 5f * k, Head);
                GUI.Label(new Rect(Mathf.Clamp(hx - 26f * k, lanes.x, lanes.xMax - 52f * k), strip.y + 3f * k, 52f * k, 19f * k), Code(time), LabSkin.Label(12, k, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter));
            }
            if (snapped >= 0f && grab != Grab.None && grab != Grab.Head) Fill(new Rect(X(snapped) - 0.5f, lanes.y, 1.5f * k, lanes.height), new Color(1f, 0.9f, 0.4f, 0.9f));
        }

        Rect ClipRect(Clip c, Rect r) { float a = Mathf.Max(r.x, X(c.Start)), b = Mathf.Min(r.xMax, X(c.End)); return new Rect(a, r.y + 1f, Mathf.Max(0f, b - a), r.height - 2f); }

        void DrawClip(Track t, int i, int c, Rect r)
        {
            var clip = t.Clips[c]; var box = ClipRect(clip, r); float k = K;
            if (box.width < 2f) return;
            bool chosen = i == track && c == item;
            Color color = Paint[(int)t.Kind]; if (c % 2 == 1) color *= 0.86f; color.a = 0.9f;
            if (chosen) LabSkin.DrawRounded(new Rect(box.x - 1.5f * k, box.y - 1.5f * k, box.width + 3f * k, box.height + 3f * k), 5f * k, new Color(1f, 0.85f, 0.5f));
            LabSkin.DrawRounded(box, 4f * k, color);
            if (box.width > 26f * k)
            {
                float left = c > 0 && t.Kind == TrackKind.Shots ? Mathf.Max(0f, X(t.Clips[c - 1].End) - box.x) : 0f;
                var style = LabSkin.Label(12, k, FontStyle.Normal, Color.white, TextAnchor.MiddleLeft); style.wordWrap = false; style.clipping = TextClipping.Clip;
                GUI.Label(new Rect(box.x + left + 6f * k, box.y, box.width - left - 8f * k, box.height), clip.Name, style);
            }
        }

        /// <summary> Mixes, fades, diamonds and curves, as lines over the lanes </summary>
        void DrawInk()
        {
            float k = K;
            ShapeBatch.OverlayMaterial.SetPass(0);
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
            GL.Begin(GL.TRIANGLES);
            for (int i = 0; i < film.Tracks.Count; i++)
            {
                var t = film.Tracks[i]; var r = Row(i);
                if (t.Kind == TrackKind.Shots)
                    for (int c = 1; c < t.Clips.Count; c++)
                    {
                        float a = X(t.Clips[c].Start), b = X(t.Clips[c - 1].End);
                        if (b > a && a > r.x && b < r.xMax) { Tri(a, r.yMax - 2f, b, r.y + 2f, b, r.yMax - 2f, new Color(1f, 1f, 1f, 0.22f)); Line(a, r.yMax - 2f, b, r.y + 2f, 1.5f * k, new Color(1f, 1f, 1f, 0.75f)); }
                    }
                if (t.Kind == TrackKind.Fade)
                    foreach (var c in t.Clips) { var q = ClipRect(c, r); if (q.width > 4f) Tri(q.x, q.yMax, q.xMax, q.yMax, c.Data[1] > c.Data[0] ? q.xMax : q.x, q.y, new Color(0f, 0f, 0f, 0.55f)); }
                for (int s = 0; s < t.Signals.Count; s++)
                {
                    float x = X(t.Signals[s].Time);
                    if (x < r.x || x > r.xMax) continue;
                    float hot = lit.TryGetValue(t.Signals[s], out float when) ? Mathf.Clamp01(1f - (Time.time - when) * 1.5f) : 0f;
                    Diamond(x, r.center.y, (7.5f + 7f * hot) * k, i == track && s == item ? Color.white : Color.Lerp(Paint[3], Color.white, hot));
                }
                if (t.Kind != TrackKind.Curve) continue;
                bool tall = r.height > 40f * k;
                Color ink = Paint[4]; ink.a = tall ? 1f : 0.7f;
                float step = 3f * k, py = Y(t, r, t.Curve.At(T(r.x)));
                for (float x = r.x + step; x <= r.xMax; x += step) { float y = Y(t, r, t.Curve.At(T(x))); Line(x - step, py, x, y, (tall ? 2f : 1.3f) * k, ink); py = y; }
                for (int s = 0; s < t.Curve.Keys.Count; s++)
                {
                    var key = t.Curve.Keys[s]; float x = X(key.Time);
                    if (x >= r.x - 1f && x <= r.xMax + 1f) Diamond(x, Y(t, r, key.Value), (tall ? 6.5f : 4f) * k, i == track && s == item ? Color.white : Color.Lerp(Paint[4], Color.white, 0.35f));
                }
            }
            GL.End();
            GL.PopMatrix();
        }

        // On the web what is drawn over the interface is encoded on its way to the screen; on Windows it is not
        static Color Ink(Color c) => Application.platform == RuntimePlatform.WebGLPlayer ? c.linear : c;
        static void Tri(float ax, float ay, float bx, float by, float cx, float cy, Color c) { GL.Color(Ink(c)); GL.Vertex3(ax, ay, 0f); GL.Vertex3(bx, by, 0f); GL.Vertex3(cx, cy, 0f); }
        static void Diamond(float x, float y, float r, Color c) { Tri(x - r, y, x, y - r, x + r, y, c); Tri(x - r, y, x + r, y, x, y + r, c); }
        static void Line(float ax, float ay, float bx, float by, float w, Color c)
        {
            Vector2 d = new Vector2(bx - ax, by - ay).normalized * (w * 0.5f);
            Tri(ax - d.y, ay + d.x, ax + d.y, ay - d.x, bx + d.y, by - d.x, c); Tri(ax - d.y, ay + d.x, bx + d.y, by - d.x, bx - d.y, by + d.x, c);
        }

        // ───────────────────────────── The mouse on it ─────────────────────────────

        void Mouse_()
        {
            var e = Event.current;
            Vector2 p = e.mousePosition;
            Rect lanes = Lanes; float k = K;
            var time_ = new Rect(lanes.x - 6f * k, Strip.y, lanes.width + 12f * k, lanes.yMax - Strip.y);
            if (e.type == EventType.ScrollWheel && time_.Contains(p))
            {
                float at = T(p.x);
                zoom = Mathf.Clamp(zoom * Mathf.Pow(0.9f, e.delta.y), 1f, 12f);
                scroll = Mathf.Clamp(at - (p.x - lanes.x) / PerSecond, 0f, film.Length - lanes.width / PerSecond);
                e.Use();
            }
            else if (e.type == EventType.MouseDown && e.button == 0) { if (Strip.Contains(p)) GUIUtility.keyboardControl = 0; Press(p, e.clickCount, time_); }
            else if (e.type == EventType.MouseDrag && e.button == 0 && grab != Grab.None) { Drag(p); e.Use(); }
            else if (e.rawType == EventType.MouseUp) { grab = Grab.None; snapped = -1f; }
        }

        void Press(Vector2 p, int clicks, Rect inside)
        {
            float k = K;
            for (int i = 0; i < film.Tracks.Count; i++)
            {
                var r = Row(i);
                if (p.y < r.y || p.y > r.yMax || p.x > r.xMax + 6f * k || p.x < PanelGUI.LeftInset) continue;
                if (p.x < r.x - 6f * k) { track = i; item = -1; return; } // the name
                var t = film.Tracks[i];
                if (t.Kind == TrackKind.Curve)
                {
                    int near = -1; float best = 11f * k;
                    for (int s = 0; s < t.Curve.Keys.Count; s++) { float d = Vector2.Distance(p, new Vector2(X(t.Curve.Keys[s].Time), Y(t, r, t.Curve.Keys[s].Value))); if (d < best) { best = d; near = s; } }
                    bool open = track == i;
                    track = i; item = near;
                    if (!open) return; // the row has just grown: the next click counts
                    if (near < 0 && clicks == 2) { history.Record(film); item = t.Curve.Set(new Key(Mathf.Clamp(T(p.x), 0f, film.Length), ValueAt(t, r, p.y))); }
                    else if (near >= 0) { history.Record(film); grab = Grab.Key; }
                    else { grab = Grab.Head; Drag(p); }
                    return;
                }
                if (t.Kind == TrackKind.Signals)
                {
                    track = i; item = -1;
                    for (int s = 0; s < t.Signals.Count; s++) if (Mathf.Abs(X(t.Signals[s].Time) - p.x) < 9f * k) { item = s; history.Record(film); grab = Grab.Signal; return; }
                    if (clicks == 2) { time = Mathf.Clamp(T(p.x), 0f, film.Length); AddHere(); }
                    return;
                }
                track = i; item = -1;
                for (int c = t.Clips.Count - 1; c >= 0; c--)
                {
                    var box = ClipRect(t.Clips[c], r);
                    if (p.x < box.x - 4f * k || p.x > box.xMax + 4f * k) continue;
                    item = c; history.Record(film);
                    float edge = Mathf.Min(8f * k, box.width * 0.25f);
                    grab = p.x < box.x + edge ? Grab.Start : p.x > box.xMax - edge ? Grab.End : Grab.Clip;
                    grabOffset = T(p.x) - t.Clips[c].Start;
                    return;
                }
                if (clicks == 2) { time = Mathf.Clamp(T(p.x), 0f, film.Length); AddHere(); } else { grab = Grab.Head; Drag(p); }
                return;
            }
            if (inside.Contains(p)) { grab = Grab.Head; Drag(p); }
        }

        float ValueAt(Track t, Rect r, float y) => Mathf.Lerp(t.Low, t.High, Mathf.InverseLerp(r.yMax - 7f * K, r.y + 7f * K, y));

        void Drag(Vector2 p)
        {
            float at = Mathf.Clamp(T(p.x), 0f, film.Length), reach = snap ? 8f * K / PerSecond : 0f;
            if (grab == Grab.Head) { time = at; playing = false; return; }
            var t = film.Tracks[track];
            if (item < 0 || item >= Count(t)) { grab = Grab.None; return; }
            snapped = -1f;
            float S(float want, Clip not = null) { float to = film.Snap(want, reach, time, not); if (to != want) snapped = to; return to; }
            switch (grab)
            {
                case Grab.Clip:
                    var c = t.Clips[item]; float start = T(p.x) - grabOffset, a = S(start, c), mark = snapped, b = S(start + c.Length, c);
                    // Whichever end is nearer to something
                    if (mark >= 0f && (snapped < 0f || Mathf.Abs(a - start) <= Mathf.Abs(b - start - c.Length))) { snapped = mark; film.Move(t, item, a); }
                    else film.Move(t, item, b - c.Length);
                    break;
                case Grab.Start: film.TrimStart(t, item, S(at, t.Clips[item])); break;
                case Grab.End: film.TrimEnd(t, item, S(at, t.Clips[item])); break;
                case Grab.Signal: t.Signals[item].Time = Mathf.Abs(time - at) < reach ? time : at; break;
                case Grab.Key: t.Curve.Move(item, Mathf.Abs(time - at) < reach ? time : at, ValueAt(t, Row(track), p.y), film.Length); break;
            }
        }

        // ───────────────────────────── Panel ─────────────────────────────

        void Panel()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Timeline", "An editor for short films");
            if (PanelGUI.Button(playing ? "Stop (Space)" : "Play (Space)")) playing = !playing;
            speed = PanelGUI.Slider("Speed", speed, 0.1f, 2f, "×0.0");
            bool d = PanelGUI.Toggle("From outside, with the cameras (V)", director);
            if (d != director) SetDirector(d);
            snap = PanelGUI.Toggle("Edges catch each other", snap);
            ripple = PanelGUI.Toggle("Close the gap when deleting", ripple);

            var t = film.Tracks[track];
            PanelGUI.Header(t.Name);
            if (PanelGUI.Button(t.Kind == TrackKind.Curve ? "Key here (K)" : t.Kind == TrackKind.Signals ? "Signal here (K)" : "New clip here (K)")) AddHere();
            if (item >= 0 && item < Count(t)) Chosen(t);
            else PanelGUI.Muted("Click something on this track to change it.");

            PanelGUI.Header("Film");
            GUILayout.BeginHorizontal();
            GUI.enabled = history.Past > 0; if (GUILayout.Button($"Undo ({history.Past})")) Undo();
            GUI.enabled = history.Future > 0; if (GUILayout.Button($"Redo ({history.Future})")) Redo();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Copy as text")) { GUIUtility.systemCopyBuffer = film.Save(); Say("Copied: one line for each thing"); }
            if (GUILayout.Button("Paste")) Paste();
            GUILayout.EndHorizontal();
            if (PanelGUI.Button("The film as it came")) { history.Record(film); film = Keeper.Make(); item = -1; }
            PanelGUI.Value("Signals fired", $"{count}");
            PanelGUI.End();
        }

        void Paste()
        {
            try
            {
                var loaded = Film.Load(GUIUtility.systemCopyBuffer);
                foreach (var t in film.Tracks) if (loaded[t.Name] == null || loaded[t.Name].Kind != t.Kind) throw new FormatException("There is no track called " + t.Name);
                history.Record(film); film = loaded; Check();
            }
            catch (Exception e) when (e is FormatException || e is ArgumentException || e is IndexOutOfRangeException || e is NullReferenceException) { Say("That is not a film"); }
        }

        void Chosen(Track t)
        {
            if (t.Kind == TrackKind.Curve)
            {
                var key = t.Curve.Keys[item];
                PanelGUI.Value("Key", $"{Code(key.Time)} · {key.Value:0.##}");
                float v = PanelGUI.Slider("Value", key.Value, t.Low, t.High, "0.##");
                var leave = PanelGUI.Toolbar(key.Leave, new[] { "Smooth", "Straight", "Hold" });
                if (v != key.Value || leave != key.Leave) { if (grab == Grab.None && GUIUtility.hotControl != edited) { history.Record(film); edited = GUIUtility.hotControl; } key.Value = v; key.Leave = leave; t.Curve.Keys[item] = key; }
                if (GUIUtility.hotControl == 0) edited = -1;
            }
            else if (t.Kind == TrackKind.Signals)
            {
                var s = t.Signals[item];
                string[] names = { "Bell", "Lamp", "Moor" };
                int now = Array.IndexOf(names, s.Name), to = PanelGUI.Toolbar(now, names);
                if (to != now && to >= 0) { history.Record(film); s.Name = names[to]; }
                PanelGUI.Value("At", Code(s.Time));
            }
            else
            {
                var c = t.Clips[item];
                string name = GUILayout.TextField(c.Name, 60);
                if (name != c.Name) { history.Record(film); c.Name = name; }
                PanelGUI.Value("From · to · length", $"{Code(c.Start)} · {Code(c.End)} · {c.Length:0.0} s");
                if (t.Kind != TrackKind.Titles)
                {
                    var ease = PanelGUI.Toolbar(c.Ease, new[] { "Even", "Soft", "Start soft", "End soft" });
                    if (ease != c.Ease) { history.Record(film); c.Ease = ease; }
                }
                if (t.Kind == TrackKind.Shots)
                {
                    string[] who = { "", "Boat", "Keeper", "Lamp" };
                    int now = Array.IndexOf(who, c.Aim), to = PanelGUI.Toolbar(now, new[] { "World", "Boat", "Keeper", "Lamp" });
                    if (to != now) { history.Record(film); c.Aim = who[to]; if (to > 0) { c.SetVector(6, Vector3.zero); c.SetVector(9, Vector3.zero); } else { c.SetVector(6, Where(who[now], c.Start)); c.SetVector(9, Where(who[now], c.End)); } }
                    if (director)
                    {
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button("Starts from my view")) { history.Record(film); Aim(c, 0); }
                        if (GUILayout.Button("Ends there")) { history.Record(film); Aim(c, 1); }
                        GUILayout.EndHorizontal();
                    }
                    else PanelGUI.Muted("From outside (V), its ends can be put where you are.");
                }
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Cut at the line (S)")) Split();
                if (GUILayout.Button("Delete")) Remove();
                GUILayout.EndHorizontal();
            }
        }

        int edited = -1;
    }
}
