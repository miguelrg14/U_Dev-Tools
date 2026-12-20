// Miguel Rodríguez Gallego
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DevTools.VisualDebug
{
    public enum Shape : byte { Line, Arrow, Point, Circle, Rect, Text }

    /// <summary> One thing to draw. A struct so a frame full of them costs no garbage </summary>
    public struct Command
    {
        public Shape Shape;
        public Vector3 A, B;     // Rect: A = min corner, B = max corner. Circle and Point: A = centre
        public float Size;       // line width, point or circle radius (0 = thin line)
        public Color Color;
        public string Text;
        public int Frame;        // frame it was added on
        public float Until;      // timed commands live until this time; 0 = this frame only
        public bool Persist;     // in a recording: stays visible, faded, in later frames
    }

    /// <summary>
    ///     The commands alive now. Each frame starts with <see cref="BeginFrame"/>, which drops what has expired:
    ///     one-frame commands by frame number (so they still go away while the game is paused), timed ones by
    ///     unscaled time. Removal compacts the list in place: no allocation once its capacity is reached
    /// </summary>
    public sealed class DrawList
    {
        public readonly List<Command> Items = new List<Command>(1024);
        public int Frame { get; private set; }
        public float Time { get; private set; }

        public void BeginFrame(int frame, float time)
        {
            Frame = frame;
            Time = time;
            int kept = 0;
            for (int i = 0; i < Items.Count; i++)
            {
                var c = Items[i];
                bool alive = c.Until > 0f ? c.Until > time : c.Frame >= frame;
                if (alive) Items[kept++] = c;
            }
            Items.RemoveRange(kept, Items.Count - kept);
        }

        public void Add(Command command, float duration)
        {
            command.Frame = Frame;
            command.Until = duration > 0f ? Time + duration : 0f;
            Items.Add(command);
        }

        public void Clear() => Items.Clear();
    }

    /// <summary> A labelled step of a recording </summary>
    public sealed class RecordedFrame
    {
        public string Label;
        public readonly List<Command> Commands = new List<Command>();
        public RecordedFrame(string label) => Label = label;
    }

    /// <summary>
    ///     Records an algorithm as a list of frames to step through afterwards. While recording, every
    ///     <see cref="Draw"/> call lands in the current frame instead of the screen
    /// </summary>
    public sealed class DebugRecorder
    {
        public readonly List<RecordedFrame> Frames = new List<RecordedFrame>();
        public bool Recording { get; private set; }

        public void Begin()
        {
            Frames.Clear();
            Recording = true;
        }

        public void End() => Recording = false;

        public void NextFrame(string label) => Frames.Add(new RecordedFrame(label));

        public void Add(Command command)
        {
            if (Frames.Count == 0) NextFrame("");
            Frames[Frames.Count - 1].Commands.Add(command);
        }

        /// <summary> What frame <paramref name="index"/> shows: earlier persisted commands (faded = true), then its own </summary>
        public void Visible(int index, List<(Command command, bool faded)> into)
        {
            into.Clear();
            if (index < 0 || index >= Frames.Count) return;
            for (int f = 0; f < index; f++)
                foreach (var c in Frames[f].Commands)
                    if (c.Persist) into.Add((c, true));
            foreach (var c in Frames[index].Commands) into.Add((c, false));
        }

        // A small binary format so a recording made in a build can be opened again later

        const int Magic = 0x56444247; // "VDBG"

        public void Save(Stream stream)
        {
            using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
            w.Write(Magic);
            w.Write(Frames.Count);
            foreach (var f in Frames)
            {
                w.Write(f.Label ?? "");
                w.Write(f.Commands.Count);
                foreach (var c in f.Commands)
                {
                    w.Write((byte)c.Shape);
                    WriteVector(w, c.A);
                    WriteVector(w, c.B);
                    w.Write(c.Size);
                    w.Write(c.Color.r);
                    w.Write(c.Color.g);
                    w.Write(c.Color.b);
                    w.Write(c.Color.a);
                    w.Write(c.Text != null);
                    if (c.Text != null) w.Write(c.Text);
                    w.Write(c.Persist);
                }
            }
        }

        public static DebugRecorder Load(Stream stream)
        {
            using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
            if (r.ReadInt32() != Magic) throw new InvalidDataException("Not a visual debug recording");
            var recorder = new DebugRecorder();
            int frames = r.ReadInt32();
            for (int i = 0; i < frames; i++)
            {
                var frame = new RecordedFrame(r.ReadString());
                int count = r.ReadInt32();
                for (int j = 0; j < count; j++)
                {
                    var c = new Command
                    {
                        Shape = (Shape)r.ReadByte(), A = ReadVector(r), B = ReadVector(r), Size = r.ReadSingle(),
                        Color = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                    };
                    if (r.ReadBoolean()) c.Text = r.ReadString();
                    c.Persist = r.ReadBoolean();
                    frame.Commands.Add(c);
                }
                recorder.Frames.Add(frame);
            }
            return recorder;
        }

        static void WriteVector(BinaryWriter w, Vector3 v)
        {
            w.Write(v.x);
            w.Write(v.y);
            w.Write(v.z);
        }

        static Vector3 ReadVector(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    }

    /// <summary>
    ///     One-line drawing from anywhere: <c>Draw.Arrow(from, to, Color.red)</c>. Works in builds, not only in the
    ///     Scene view. A duration keeps the shape on screen that many seconds; without one it lasts this frame.
    ///     While <see cref="Recorder"/> is recording, calls go into the recording instead
    /// </summary>
    public static class Draw
    {
        public static readonly DrawList Live = new DrawList();
        public static DebugRecorder Recorder;

        /// <summary> Commands drawn after this go into later frames faded, as background </summary>
        public static bool Persist;

        static void Add(Command c, float duration)
        {
            c.Persist = Persist;
            if (Recorder != null && Recorder.Recording) Recorder.Add(c);
            else Live.Add(c, duration);
        }

        /// <summary> Starts a new step in the recording, if one is running </summary>
        public static void Step(string label)
        {
            if (Recorder != null && Recorder.Recording) Recorder.NextFrame(label);
        }

        public static void Line(Vector3 a, Vector3 b, Color color, float width = 0f, float duration = 0f) =>
            Add(new Command { Shape = Shape.Line, A = a, B = b, Color = color, Size = width }, duration);

        public static void Arrow(Vector3 from, Vector3 to, Color color, float width = 0f, float duration = 0f) =>
            Add(new Command { Shape = Shape.Arrow, A = from, B = to, Color = color, Size = width }, duration);

        public static void Point(Vector3 at, Color color, float radius = 0.08f, float duration = 0f) =>
            Add(new Command { Shape = Shape.Point, A = at, Color = color, Size = radius }, duration);

        public static void Circle(Vector3 centre, float radius, Color color, float duration = 0f) =>
            Add(new Command { Shape = Shape.Circle, A = centre, Color = color, Size = radius }, duration);

        public static void Rect(Rect rect, Color color, float duration = 0f) =>
            Add(new Command { Shape = Shape.Rect, A = rect.min, B = rect.max, Color = color }, duration);

        public static void Text(Vector3 at, string text, Color color, float duration = 0f) =>
            Add(new Command { Shape = Shape.Text, A = at, Text = text, Color = color }, duration);

        /// <summary> The two short strokes of an arrow head, sized to the arrow but never huge </summary>
        public static (Vector3 left, Vector3 right) ArrowHead(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float length = d.magnitude;
            if (length < 1e-6f) return (to, to);
            float head = Mathf.Min(length * 0.3f, 0.35f);
            Vector3 back = -d / length * head;
            Vector3 side = new Vector3(-back.y, back.x, 0f) * 0.5f;
            return (to + back + side, to + back - side);
        }
    }
}
