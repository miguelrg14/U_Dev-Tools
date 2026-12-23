// Miguel Rodríguez Gallego
using System.Collections.Generic;

namespace DevTools.Rewind
{
    /// <summary> The tape unrolled for drawing: every value of every tick, who wrote it, and what happened. Grows with the tape and forgets with it </summary>
    public class Track
    {
        public class Row
        {
            public float[] Values;
            public byte[] Writers; // 0: not written on that tick
            public readonly List<Happening> Events = new List<Happening>();
        }

        readonly Recorder of;
        readonly Reader reader;
        readonly List<Row> rows = new List<Row>();
        readonly Stack<Row> spare = new Stack<Row>();
        Tape tape;
        int start; // the first row in use: dropped ones are cleared away now and then
        public int First { get; private set; }
        public int Last => First + rows.Count - start - 1;

        public Track(Recorder of) { this.of = of; reader = new Reader(of); }

        public Row this[int tick] => rows[start + tick - First];
        public float Value(int channel, int tick) => this[tick].Values[channel];

        public void Update(Tape over)
        {
            if (over != tape)
            {
                tape = over;
                for (int i = start; i < rows.Count; i++) spare.Push(rows[i]);
                rows.Clear(); start = 0; First = over.First; reader.Forget();
            }
            while (First < over.First && start < rows.Count) { spare.Push(rows[start++]); First++; }
            if (start == rows.Count) First = over.First;
            if (start > 1024) { rows.RemoveRange(0, start); start = 0; }
            for (int t = Last + 1; t <= over.Last; t++)
            {
                reader.At(over, t);
                var row = spare.Count > 0 ? spare.Pop() : new Row { Values = new float[of.Channels.Count], Writers = new byte[of.Channels.Count] };
                for (int i = 0; i < row.Values.Length; i++) row.Values[i] = (float)reader.Values[i];
                System.Array.Clear(row.Writers, 0, row.Writers.Length);
                foreach (var c in reader.Changes) row.Writers[c.Channel] = (byte)c.Writer;
                row.Events.Clear(); row.Events.AddRange(reader.Events);
                rows.Add(row);
            }
        }

        /// <summary> The last tick at or before this one (way -1), or the first after it (way 1), on which a value was written. -1 if none </summary>
        public int Written(int channel, int tick, int way)
        {
            for (int t = way < 0 ? System.Math.Min(tick, Last) : System.Math.Max(tick + 1, First); t >= First && t <= Last; t += way)
                if (this[t].Writers[channel] != 0) return t;
            return -1;
        }
    }
}
