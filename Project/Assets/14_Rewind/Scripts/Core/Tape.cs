// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.Rewind
{
    /// <summary> Bytes being written or read: whole numbers take as few bytes as they need </summary>
    public class Bytes
    {
        public byte[] Data = new byte[256];
        public int At;

        public void Clear() => At = 0;
        public void Byte(int b) { if (At == Data.Length) Array.Resize(ref Data, Data.Length * 2); Data[At++] = (byte)b; }
        public void Var(ulong v) { while (v >= 128) { Byte((int)(v & 127) | 128); v >>= 7; } Byte((int)v); }
        /// <summary> Small numbers of either sign stay small </summary>
        public void Signed(long v) => Var((ulong)((v << 1) ^ (v >> 63)));
        public void Four(int v) { Byte(v); Byte(v >> 8); Byte(v >> 16); Byte(v >> 24); }
        public void Float(float f) => Four(BitConverter.SingleToInt32Bits(f));
        public void Text(string s) { var b = System.Text.Encoding.UTF8.GetBytes(s); Var((ulong)b.Length); foreach (var x in b) Byte(x); }

        public int Byte() => Data[At++];
        public ulong Var()
        {
            ulong v = 0;
            for (int shift = 0; shift < 64; shift += 7) { int b = Data[At++]; v |= (ulong)(b & 127) << shift; if (b < 128) return v; }
            throw new FormatException("a number that never ends");
        }
        public long Signed() { ulong v = Var(); return (long)(v >> 1) ^ -(long)(v & 1); }
        public int Four() => Byte() | Byte() << 8 | Byte() << 16 | Byte() << 24;
        public float Float() => BitConverter.Int32BitsToSingle(Four());
        public string Text() { int n = (int)Var(); var s = System.Text.Encoding.UTF8.GetString(Data, At, n); At += n; return s; }
    }

    /// <summary> The frames of a recording, in a ring of fixed size: the oldest go when there is no room. The oldest one kept is always a key frame </summary>
    public class Tape
    {
        struct Frame { public int At, Length; public bool Key; }

        readonly byte[] ring;
        Frame[] frames = new Frame[1024];
        int head, count, write;

        public readonly int Budget;
        /// <summary> The platform it was recorded on </summary>
        public string Origin = "";
        /// <summary> The settings of the game while it was recorded </summary>
        public string Rules = "";
        /// <summary> Tick of the oldest frame kept </summary>
        public int First { get; private set; }
        public int Count => count;
        public int Last => First + count - 1;
        /// <summary> Bytes of the frames kept </summary>
        public int Used { get; private set; }

        public Tape(int budget, int first = 0) { Budget = budget; ring = new byte[budget]; First = first; }

        ref Frame F(int i) => ref frames[(head + i) % frames.Length];

        void Drop() { Used -= F(0).Length; head = (head + 1) % frames.Length; count--; First++; }

        /// <summary> Adds the next tick. False when making room left nothing to lean on: then it has to be a key frame </summary>
        public bool Add(byte[] data, int length, bool key)
        {
            if (length > Budget / 2) throw new InvalidOperationException("the memory budget is too small for one key frame");
            if (write + length > Budget)
            {
                while (count > 0 && F(0).At >= write) Drop(); // those left at the far end are the oldest
                write = 0;
            }
            while (count > 0 && F(0).At < write + length && F(0).At + F(0).Length > write) Drop();
            while (count > 0 && !F(0).Key) Drop();
            if (count == 0 && !key) return false;
            if (count == frames.Length)
            {
                var more = new Frame[count * 2];
                for (int i = 0; i < count; i++) more[i] = F(i);
                frames = more; head = 0;
            }
            Buffer.BlockCopy(data, 0, ring, write, length);
            F(count) = new Frame { At = write, Length = length, Key = key };
            count++; write += length; Used += length;
            return true;
        }

        public bool Has(int tick) => tick >= First && tick <= Last;
        public bool IsKey(int tick) => F(tick - First).Key;
        public int Length(int tick) => F(tick - First).Length;

        public void Read(int tick, Bytes into)
        {
            ref var f = ref F(tick - First);
            if (into.Data.Length < f.Length) into.Data = new byte[f.Length * 2];
            Buffer.BlockCopy(ring, f.At, into.Data, 0, f.Length);
            into.At = 0;
        }

        /// <summary> The key frame at or before a tick </summary>
        public int KeyBefore(int tick) { while (tick > First && !IsKey(tick)) tick--; return tick; }

        /// <summary> A copy up to a tick: the start of another future </summary>
        public Tape Until(int tick, int budget)
        {
            var copy = new Tape(budget, First) { Origin = Origin, Rules = Rules };
            var b = new Bytes();
            for (int t = First; t <= tick; t++) { Read(t, b); copy.Add(b.Data, Length(t), IsKey(t)); }
            return copy;
        }
    }
}
