// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.Rewind
{
    public struct Change { public int Channel, Writer; }

    /// <summary> Stands on one tick of a tape: its values, those of the tick before, what changed and what happened </summary>
    public class Reader
    {
        readonly Recorder of;
        readonly Bytes b = new Bytes();
        Tape tape;

        public long[] Codes = new long[0];
        public double[] Values = new double[0], Before = new double[0];
        public readonly List<Change> Changes = new List<Change>();
        public readonly List<int> Inputs = new List<int>();
        public readonly List<Happening> Events = new List<Happening>();
        public readonly List<Mark> Marks = new List<Mark>();
        public int Tick { get; private set; } = -1;

        public Reader(Recorder of) => this.of = of;

        /// <summary> Goes to a tick: on from where it stands if that is near, else from the key frame before </summary>
        public bool At(Tape from, int tick)
        {
            if (from == null || !from.Has(tick)) return false;
            if (Codes.Length != of.Channels.Count) { Codes = new long[of.Channels.Count]; Values = new double[Codes.Length]; Before = new double[Codes.Length]; tape = null; }
            if (from == tape && Tick == tick) return true;
            int key = from.KeyBefore(Math.Max(from.First, tick - 1)); // one before, so that Before is true
            if (from != tape || Tick > tick || Tick < key) { tape = from; Array.Clear(Codes, 0, Codes.Length); Array.Clear(Values, 0, Values.Length); Tick = key - 1; }
            while (Tick < tick) Step(Tick + 1);
            return true;
        }

        public void Forget() => tape = null;

        void Step(int tick)
        {
            Array.Copy(Values, Before, Values.Length);
            tape.Read(tick, b);
            bool key = b.Byte() == 1;
            int raw = b.At;
            if (key) Raw(false);
            Changes.Clear();
            int n = (int)b.Var(), i = -1, who = 0;
            while (n-- > 0)
            {
                int gap = (int)b.Var();
                i += gap / 2 + 1;
                if ((gap & 1) == 0) who = (int)b.Var();
                var c = of.Channels[i];
                if (c.Kind == Kind.Float) Codes[i] ^= (long)b.Var(); else Codes[i] += b.Signed();
                Values[i] = c.Value(Codes[i]);
                Changes.Add(new Change { Channel = i, Writer = who });
            }
            int rest = b.At;
            if (key) { b.At = raw; Raw(true); b.At = rest; } // the key frame has the last word
            Inputs.Clear(); Events.Clear(); Marks.Clear();
            for (n = (int)b.Var(); n > 0; n--) Inputs.Add((int)b.Signed());
            for (n = (int)b.Var(); n > 0; n--) Events.Add(new Happening { Kind = (int)b.Var(), From = (int)b.Var() - 1, To = (int)b.Var() - 1, Value = (int)b.Signed() });
            for (n = (int)b.Var(); n > 0; n--)
            {
                int t = b.Byte();
                var m = new Mark { Ring = (t & 1) == 1, Colour = t / 2, X = b.Signed() / Recorder.Fine, Y = b.Signed() / Recorder.Fine, X2 = b.Signed() / Recorder.Fine };
                if (!m.Ring) m.Y2 = b.Signed() / Recorder.Fine;
                Marks.Add(m);
            }
            Tick = tick;
        }

        void Raw(bool take)
        {
            for (int i = 0; i < of.Channels.Count; i++)
            {
                var c = of.Channels[i];
                if (c.Kind == Kind.Quant || c.Kind == Kind.Float)
                {
                    float f = b.Float();
                    if (take) { Values[i] = f; Codes[i] = c.Code(f); }
                }
                else
                {
                    long v = b.Signed();
                    if (take) { Codes[i] = v; Values[i] = v; }
                }
            }
        }

        /// <summary> Writes the values of this tick back into the objects </summary>
        public void Restore() { for (int i = 0; i < Values.Length; i++) of.Channels[i].Set(Values[i]); }
    }
}
