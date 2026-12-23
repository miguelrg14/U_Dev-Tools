// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.Rewind
{
    public delegate ref int IntField();
    public delegate ref float FloatField();
    public delegate ref bool BoolField();

    /// <summary> Anything that can be recorded says which of its fields count, one line for each. No reflection: it is all compiled ahead of time </summary>
    public interface IRecorded { void Record(Fields fields); }

    /// <summary> Where an object writes down its fields. A float with a quantum is kept to the nearest step of that size; without one, bit for bit </summary>
    public readonly struct Fields
    {
        readonly Recorder into;
        readonly string name;
        public Fields(Recorder into, string name) { this.into = into; this.name = name; }
        public void Int(string field, IntField at) => into.Watch(name, field, Kind.Int, () => at(), v => at() = (int)v);
        public void Bool(string field, BoolField at) => into.Watch(name, field, Kind.Bool, () => at() ? 1 : 0, v => at() = v != 0);
        public void Float(string field, FloatField at, float quantum = 0f) => into.Watch(name, field, quantum > 0f ? Kind.Quant : Kind.Float, () => at(), v => at() = (float)v, quantum);
        /// <summary> For what is not a plain number, such as an enum </summary>
        public void Int(string field, Func<int> get, Action<int> set) => into.Watch(name, field, Kind.Int, () => get(), v => set((int)v));
    }

    public enum Kind { Int, Bool, Float, Quant }

    /// <summary> One recorded value: a field of one object </summary>
    public class Channel
    {
        public string Name;
        public int Object;
        public Kind Kind;
        public float Quantum;
        public Func<double> Get;
        public Action<double> Set;

        /// <summary> The whole number that stands for a value on the tape </summary>
        public long Code(double v) => Kind == Kind.Quant ? (long)Math.Round((float)v / (double)Quantum) : Kind == Kind.Float ? (uint)BitConverter.SingleToInt32Bits((float)v) : (long)v;
        public double Value(long code) => Kind == Kind.Quant ? (double)(float)(code * (double)Quantum) : Kind == Kind.Float ? (double)BitConverter.Int32BitsToSingle((int)(uint)code) : (double)code;
    }

    public class Watched
    {
        public string Name;
        public readonly List<int> Channels = new List<int>();
    }

    public struct Happening { public int Kind, From, To, Value; }
    /// <summary> A debug drawing: a line, or a ring when Ring is true (then X2 is the radius) </summary>
    public struct Mark { public bool Ring; public int Colour; public float X, Y, X2, Y2; }

    /// <summary>
    ///     Records the watched fields of any object, tick by tick. A frame holds what changed since the one before, and who changed it;
    ///     every so often a key frame also holds every value bit for bit, to start from. Then events, inputs and debug drawings.
    /// </summary>
    public class Recorder
    {
        public const float Fine = 32f; // debug drawings are kept to 1/32 of a unit
        public readonly List<Watched> Objects = new List<Watched>();
        public readonly List<Channel> Channels = new List<Channel>();
        public readonly List<string> Writers = new List<string> { "?" }, Events = new List<string>();
        readonly Dictionary<string, int> writerIds = new Dictionary<string, int>(), eventIds = new Dictionary<string, int>(), channelIds = new Dictionary<string, int>(), objectIds = new Dictionary<string, int>();
        readonly List<Happening> happened = new List<Happening>();
        readonly List<Mark> marks = new List<Mark>();
        readonly Bytes frame = new Bytes();
        long[] now, kept;
        int[] writer;
        int sinceKey;

        /// <summary> Where this is being recorded: fractions need not come out the same somewhere else </summary>
        public string Platform =
#if UNITY_WEBGL && !UNITY_EDITOR
            "WebGL"
#elif UNITY_STANDALONE_WIN
            "Windows"
#elif UNITY_STANDALONE_OSX
            "macOS"
#elif UNITY_STANDALONE_LINUX
            "Linux"
#else
            "elsewhere"
#endif
#if ENABLE_IL2CPP
            + " IL2CPP";
#else
            + " Mono";
#endif
        public int KeyEvery = 60;
        public Tape Tape;
        public int Budget;
        public long TotalBytes;

        public Recorder(int budget = 4 << 20) => Budget = budget;

        // ───────────────────────────── Registering ─────────────────────────────

        public int Object(string name)
        {
            if (objectIds.TryGetValue(name, out int i)) return i;
            objectIds[name] = Objects.Count;
            Objects.Add(new Watched { Name = name });
            Tape = null; // another set of fields is another recording
            return Objects.Count - 1;
        }

        /// <summary> One field by hand: any value that can be read and written as a number </summary>
        public void Watch(string name, string field, Kind kind, Func<double> get, Action<double> set, float quantum = 0f)
        {
            int o = Object(name);
            channelIds[name + "." + field] = Channels.Count;
            Objects[o].Channels.Add(Channels.Count);
            Channels.Add(new Channel { Name = field, Object = o, Kind = kind, Get = get, Set = set, Quantum = quantum });
            Tape = null;
        }

        /// <summary> The one line: every field the object says </summary>
        public int Watch(string name, IRecorded target)
        {
            int o = Object(name);
            target.Record(new Fields(this, name));
            return o;
        }

        public int Find(string name, string field) => channelIds.TryGetValue(name + "." + field, out int i) ? i : -1;
        public int FindObject(string name) => objectIds.TryGetValue(name, out int i) ? i : -1;
        public string Title(int channel) => Objects[Channels[channel].Object].Name + "." + Channels[channel].Name;

        public int EventKind(string name)
        {
            if (!eventIds.TryGetValue(name, out int i)) { eventIds[name] = i = Events.Count; Events.Add(name); }
            return i;
        }

        int Writer(string name)
        {
            if (!writerIds.TryGetValue(name, out int i)) { writerIds[name] = i = Writers.Count; Writers.Add(name); }
            return i;
        }

        // ───────────────────────────── Recording ─────────────────────────────

        public void Start()
        {
            now = new long[Channels.Count]; kept = new long[Channels.Count]; writer = new int[Channels.Count];
            Tape = new Tape(Budget) { Origin = Platform };
            sinceKey = 0; TotalBytes = 0;
            happened.Clear(); marks.Clear();
        }

        /// <summary> Goes on recording onto a tape that ends where a reader stands </summary>
        public void Resume(Tape tape, Reader at)
        {
            Tape = tape;
            for (int i = 0; i < now.Length; i++) now[i] = kept[i] = at.Codes[i];
            sinceKey = tape.Last - tape.KeyBefore(tape.Last) + 1;
            happened.Clear(); marks.Clear();
        }

        /// <summary> Says that a part of the game has just run: what changed since the last call is its doing </summary>
        public void By(string who)
        {
            int w = Writer(who);
            for (int i = 0; i < now.Length; i++)
            {
                long c = Channels[i].Code(Channels[i].Get());
                if (c != now[i]) { now[i] = c; writer[i] = w; }
            }
        }

        public void Event(string kind, int from = -1, int to = -1, int value = 0) => happened.Add(new Happening { Kind = EventKind(kind), From = from, To = to, Value = value });
        public void Line(float x, float y, float x2, float y2, int colour) => marks.Add(new Mark { X = x, Y = y, X2 = x2, Y2 = y2, Colour = colour });
        public void Ring(float x, float y, float radius, int colour) => marks.Add(new Mark { Ring = true, X = x, Y = y, X2 = radius, Colour = colour });

        public string WriterOf(int channel) => Writers[writer[channel]];

        /// <summary> Closes the tick </summary>
        public void Tick(IReadOnlyList<int> inputs = null)
        {
            if (Tape == null) Start();
            By("?");
            bool key = Tape.Count == 0 || sinceKey >= KeyEvery;
            Encode(key, inputs);
            if (!Tape.Add(frame.Data, frame.At, key)) { key = true; Encode(true, inputs); Tape.Add(frame.Data, frame.At, true); }
            sinceKey = key ? 1 : sinceKey + 1;
            TotalBytes += frame.At;
            Array.Copy(now, kept, now.Length);
            happened.Clear(); marks.Clear();
        }

        void Encode(bool key, IReadOnlyList<int> inputs)
        {
            var b = frame;
            b.Clear();
            b.Byte(key ? 1 : 0);
            if (key)
                for (int i = 0; i < Channels.Count; i++)
                {
                    var c = Channels[i];
                    if (c.Kind == Kind.Quant || c.Kind == Kind.Float) b.Float((float)c.Get()); else b.Signed(now[i]);
                }
            int changed = 0;
            for (int i = 0; i < now.Length; i++) if (now[i] != kept[i]) changed++;
            b.Var((ulong)changed);
            int last = -1, who = -1;
            for (int i = 0; i < now.Length; i++)
            {
                if (now[i] == kept[i]) continue;
                bool same = writer[i] == who;
                b.Var((ulong)((i - last - 1) * 2 + (same ? 1 : 0)));
                if (!same) b.Var((ulong)(who = writer[i]));
                if (Channels[i].Kind == Kind.Float) b.Var((ulong)(now[i] ^ kept[i])); else b.Signed(now[i] - kept[i]);
                last = i;
            }
            int n = inputs?.Count ?? 0;
            b.Var((ulong)n);
            for (int i = 0; i < n; i++) b.Signed(inputs[i]);
            b.Var((ulong)happened.Count);
            foreach (var e in happened) { b.Var((ulong)e.Kind); b.Var((ulong)(e.From + 1)); b.Var((ulong)(e.To + 1)); b.Signed(e.Value); }
            b.Var((ulong)marks.Count);
            foreach (var m in marks)
            {
                b.Byte(m.Colour * 2 + (m.Ring ? 1 : 0));
                b.Signed((long)Math.Round(m.X * Fine)); b.Signed((long)Math.Round(m.Y * Fine)); b.Signed((long)Math.Round(m.X2 * Fine));
                if (!m.Ring) b.Signed((long)Math.Round(m.Y2 * Fine));
            }
        }

        // ───────────────────────────── Numbers ─────────────────────────────

        /// <summary> What the same ticks would take as they are: four bytes a field </summary>
        public int RawPerTick => Channels.Count * 4;
        public float Ratio => Tape == null || Tape.Used == 0 ? 0f : (float)Tape.Count * RawPerTick / Tape.Used;
        public float BytesPerObjectSecond(int rate) => Tape == null || Tape.Count == 0 ? 0f : (float)Tape.Used / Tape.Count * rate / Objects.Count;
    }
}
