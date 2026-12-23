// Miguel Rodríguez Gallego
using System;

namespace DevTools.Rewind
{
    /// <summary> A recording as bytes or as a line of text, with a version and a checksum </summary>
    public static class Archive
    {
        public const int Version = 1;
        const string Head = "REWIND:";

        public static uint Checksum(byte[] data, int length)
        {
            uint crc = 0xffffffff;
            for (int i = 0; i < length; i++)
            {
                crc ^= data[i];
                for (int k = 0; k < 8; k++) crc = (crc >> 1) ^ (0xedb88320 & (uint)-(int)(crc & 1));
            }
            return ~crc;
        }

        /// <summary> The fields, in order, and the names the frames point to </summary>
        static string Shape(Recorder r)
        {
            var s = new System.Text.StringBuilder();
            foreach (var c in r.Channels) s.Append(r.Objects[c.Object].Name).Append('.').Append(c.Name).Append(':').Append((int)c.Kind).Append('/').Append(BitConverter.SingleToInt32Bits(c.Quantum)).Append(';');
            return s.ToString();
        }

        public static byte[] Save(Recorder r, Tape tape)
        {
            var b = new Bytes();
            b.Byte('R'); b.Byte('W'); b.Byte(Version);
            b.Text(Shape(r));
            b.Text(tape.Origin); b.Text(tape.Rules);
            b.Var((ulong)r.Writers.Count); foreach (var w in r.Writers) b.Text(w);
            b.Var((ulong)r.Events.Count); foreach (var e in r.Events) b.Text(e);
            b.Var((ulong)tape.First); b.Var((ulong)tape.Count);
            var frame = new Bytes();
            for (int t = tape.First; t <= tape.Last; t++)
            {
                tape.Read(t, frame);
                int n = tape.Length(t);
                b.Var((ulong)n);
                for (int i = 0; i < n; i++) b.Byte(frame.Data[i]);
            }
            b.Four((int)Checksum(b.Data, b.At));
            var all = new byte[b.At];
            Array.Copy(b.Data, all, b.At);
            return all;
        }

        public static Tape Load(Recorder r, byte[] data, int budget)
        {
            if (data.Length < 8 || data[0] != 'R' || data[1] != 'W') throw new FormatException("this is not a recording");
            var b = new Bytes { Data = data, At = data.Length - 4 };
            if ((uint)b.Four() != Checksum(data, data.Length - 4)) throw new FormatException("the checksum does not match: the recording is damaged");
            b.At = 2;
            int version = b.Byte();
            if (version != Version) throw new FormatException("version " + version + " of the format is not known");
            if (b.Text() != Shape(r)) throw new FormatException("it was recorded from other objects or fields");
            string origin = b.Text(), rules = b.Text();
            int n = (int)b.Var();
            for (int i = 0; i < n; i++) { var w = b.Text(); if (i >= r.Writers.Count) r.Writers.Add(w); else if (r.Writers[i] != w) throw new FormatException("it names other writers"); }
            n = (int)b.Var();
            for (int i = 0; i < n; i++) if (r.EventKind(b.Text()) != i) throw new FormatException("it names other events");
            int first = (int)b.Var(), count = (int)b.Var(), needed = 0, from = b.At;
            for (int i = 0; i < count; i++) { int length = (int)b.Var(); needed += length; b.At += length; }
            var tape = new Tape(Math.Max(budget, needed + 4096), first) { Origin = origin, Rules = rules };
            b.At = from;
            var frame = new Bytes();
            for (int i = 0; i < count; i++)
            {
                int length = (int)b.Var();
                if (frame.Data.Length < length) frame.Data = new byte[length * 2];
                Array.Copy(data, b.At, frame.Data, 0, length);
                b.At += length;
                if (!tape.Add(frame.Data, length, frame.Data[0] == 1)) throw new FormatException("the first frame is not a key frame");
            }
            return tape;
        }

        public static string Text(Recorder r, Tape tape) => Head + Convert.ToBase64String(Save(r, tape));

        public static Tape FromText(Recorder r, string text, int budget)
        {
            text = (text ?? "").Trim();
            if (!text.StartsWith(Head, StringComparison.Ordinal)) throw new FormatException("this is not a recording");
            byte[] data;
            try { data = Convert.FromBase64String(text.Substring(Head.Length)); }
            catch (FormatException) { throw new FormatException("the text is cut or damaged"); }
            return Load(r, data, budget);
        }
    }
}
