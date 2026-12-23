// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.GameConsole
{
    public enum Level { Command, Info, Warning, Error }

    public struct Entry { public string Text; public Level Level; public int Times; public float Moment; }

    /// <summary> The last lines written. The same line again only adds to its count, and the oldest go when it is full </summary>
    public class Log
    {
        readonly Entry[] ring;
        int first;
        readonly int[] counts = new int[4];

        public int Count { get; private set; }
        /// <summary> Changes whenever anything is written, so lists made from this know when to look again </summary>
        public int Version { get; private set; }

        public Log(int most = 2000) => ring = new Entry[most];

        public Entry this[int i] => ring[(first + i) % ring.Length];
        /// <summary> Lines of a level still kept, repeats included </summary>
        public int Of(Level level) => counts[(int)level];

        public void Write(string text, Level level = Level.Info, float moment = 0f)
        {
            Version++;
            if (text.IndexOf('\n') >= 0) { foreach (string line in text.Split('\n')) if (line.Length > 0) Write(line.TrimEnd('\r'), level, moment); return; }
            counts[(int)level]++;
            if (Count > 0 && level != Level.Command)
            {
                int last = (first + Count - 1) % ring.Length;
                if (ring[last].Level == level && ring[last].Text == text) { ring[last].Times++; ring[last].Moment = moment; return; }
            }
            if (Count == ring.Length) { counts[(int)ring[first].Level] -= ring[first].Times; first = (first + 1) % ring.Length; Count--; }
            ring[(first + Count++) % ring.Length] = new Entry { Text = text, Level = level, Times = 1, Moment = moment };
        }

        public void Clear() { first = Count = 0; Array.Clear(counts, 0, counts.Length); Version++; }

        /// <summary> The lines that hold some text, of the levels wanted </summary>
        public void Find(string text, Predicate<Level> wanted, List<int> found)
        {
            found.Clear();
            for (int i = 0; i < Count; i++)
            {
                var e = this[i];
                if (wanted(e.Level) && (string.IsNullOrEmpty(text) || e.Text.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)) found.Add(i);
            }
        }
    }

    /// <summary> Lines written before. Going back only stops at those that start like what is already written </summary>
    public class Past
    {
        public readonly List<string> Lines = new List<string>();
        int at = -1;
        string start = "";

        public bool Browsing => at >= 0;

        public void Add(string line)
        {
            at = -1;
            if (line.Trim().Length == 0) return;
            Lines.Remove(line);
            Lines.Add(line);
            if (Lines.Count > 200) Lines.RemoveAt(0);
        }

        public void Leave() => at = -1;

        public string Back(string written)
        {
            if (at < 0) { start = written; at = Lines.Count; }
            for (int i = at - 1; i >= 0; i--) if (Lines[i].StartsWith(start, StringComparison.OrdinalIgnoreCase)) { at = i; return Lines[i]; }
            if (at == Lines.Count) at = -1;
            return written;
        }

        public string Forward(string written)
        {
            if (at < 0) return written;
            for (int i = at + 1; i < Lines.Count; i++) if (Lines[i].StartsWith(start, StringComparison.OrdinalIgnoreCase)) { at = i; return Lines[i]; }
            at = -1;
            return start;
        }
    }
}
