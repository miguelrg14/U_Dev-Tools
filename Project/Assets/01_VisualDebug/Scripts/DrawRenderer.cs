// Miguel Rodríguez Gallego
using System.Collections.Generic;
using DevTools.Shared;
using UnityEngine;

namespace DevTools.VisualDebug
{
    /// <summary>
    ///     Puts <see cref="Draw.Live"/> on screen. Creates itself the first time a scene loads, so a project only
    ///     needs the scripts: prunes expired shapes before any other Update, and builds one mesh after every
    ///     LateUpdate. Text goes through OnGUI. Also shows one frame of a recording when asked
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    public sealed class DrawRenderer : MonoBehaviour
    {
        static DrawRenderer instance;

        /// <summary> A recording frame to show over the live shapes, or null </summary>
        public static DebugRecorder Playback;
        public static int PlaybackFrame;

        /// <summary> Shapes drawn last frame, live and recorded </summary>
        public static int LastCount { get; private set; }

        ShapeBatch batch;
        readonly List<(Command command, bool faded)> visible = new List<(Command, bool)>();
        GUIStyle label;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("Draw (visual debug)") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<DrawRenderer>();
            go.AddComponent<DrawLateRender>().Owner = instance;
        }

        void Awake() => batch = new ShapeBatch();

        void OnDestroy() => batch?.Dispose();

        void Update() => Draw.Live.BeginFrame(Time.frameCount, Time.unscaledTime);

        static Color Shade(Color c, bool faded)
        {
            if (faded) c.a *= 0.3f;
            return QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;
        }

        internal void Build()
        {
            batch.Clear();
            int count = 0;
            if (Playback != null)
            {
                Playback.Visible(PlaybackFrame, visible);
                foreach (var (c, faded) in visible)
                {
                    Emit(c, faded);
                    count++;
                }
            }
            foreach (var c in Draw.Live.Items)
            {
                Emit(c, false);
                count++;
            }
            LastCount = count;
            batch.Render();
        }

        void Emit(in Command c, bool faded)
        {
            var color = Shade(c.Color, faded);
            switch (c.Shape)
            {
                case Shape.Line:
                    if (c.Size > 0f) batch.ThickLine(c.A, c.B, c.Size, color);
                    else batch.Line(c.A, c.B, color);
                    break;
                case Shape.Arrow:
                    var (l, r) = Draw.ArrowHead(c.A, c.B);
                    if (c.Size > 0f)
                    {
                        batch.ThickLine(c.A, c.B, c.Size, color);
                        batch.ThickLine(c.B, l, c.Size, color);
                        batch.ThickLine(c.B, r, c.Size, color);
                    }
                    else
                    {
                        batch.Line(c.A, c.B, color);
                        batch.Line(c.B, l, color);
                        batch.Line(c.B, r, color);
                    }
                    break;
                case Shape.Point:
                    batch.Disc(c.A, c.Size, color, 16);
                    break;
                case Shape.Circle:
                    batch.Circle(c.A, c.Size, color);
                    break;
                case Shape.Rect:
                    batch.Rect(new Rect(c.A, c.B - c.A), color, c.A.z);
                    break;
            }
        }

        void OnGUI()
        {
            var cam = Camera.main;
            if (cam == null || Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            label.fontSize = Mathf.RoundToInt(13 * PanelGUI.Scale);
            if (Playback != null)
                foreach (var (c, faded) in visible)
                    if (c.Shape == Shape.Text) Label(cam, c, faded);
            foreach (var c in Draw.Live.Items)
                if (c.Shape == Shape.Text) Label(cam, c, false);
        }

        void Label(Camera cam, in Command c, bool faded)
        {
            Vector3 s = cam.WorldToScreenPoint(c.A);
            if (s.z < 0f) return;
            var color = c.Color;
            if (faded) color.a *= 0.3f;
            label.normal.textColor = color;
            var size = label.CalcSize(new GUIContent(c.Text));
            GUI.Label(new Rect(s.x - size.x / 2f, Screen.height - s.y - size.y / 2f, size.x, size.y), c.Text, label);
        }
    }
}
