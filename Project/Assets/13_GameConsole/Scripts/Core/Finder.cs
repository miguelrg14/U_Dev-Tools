// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.GameConsole
{
    public class Suggestion
    {
        public string Text, About;
        public int Score, Order;
        public int[] Hits; // letters that match, to light them
    }

    /// <summary> What could be written at a place, best first, and the command it belongs to </summary>
    public class Help
    {
        public readonly List<Suggestion> List = new List<Suggestion>();
        public int Start, End;       // letters that a suggestion replaces
        public Command Command;      // the one being written, if it is known
        public Variable Variable;
        public int Argument = -1;    // which of its parameters is next
    }

    /// <summary> Finds names by a few of their letters, and the nearest name to a wrong one </summary>
    public static class Finder
    {
        public const int None = int.MinValue / 2;

        /// <summary> How well the letters appear in the name, in order. Counts for more at the start, after a _ and one next to another </summary>
        public static int Score(string letters, string name, out int[] hits)
        {
            int n = letters.Length, m = name.Length;
            hits = new int[n];
            if (n == 0) return -m;
            if (n > m) return None;
            // best[i, j]: the best way of placing the first i + 1 letters with the last of them at j
            var best = new int[n, m];
            var from = new int[n, m];
            for (int i = 0; i < n; i++)
            {
                int before = None, where = -1;
                for (int j = 0; j < m; j++)
                {
                    if (i > 0 && j > 1 && best[i - 1, j - 2] > before) { before = best[i - 1, j - 2]; where = j - 2; }
                    best[i, j] = None;
                    if (char.ToLowerInvariant(letters[i]) != char.ToLowerInvariant(name[j])) continue;
                    int here = j == 0 ? 12 : name[j - 1] == '_' ? 8 : 1;
                    if (i == 0) { best[i, j] = here; continue; }
                    int next = j > 0 ? best[i - 1, j - 1] : None;
                    if (next > None && next + 6 >= before) { best[i, j] = next + 6 + here; from[i, j] = j - 1; }
                    else if (before > None) { best[i, j] = before + here; from[i, j] = where; }
                }
            }
            int top = None, end = -1;
            for (int j = 0; j < m; j++) if (best[n - 1, j] > top) { top = best[n - 1, j]; end = j; }
            if (end < 0) return None;
            for (int i = n - 1; i >= 0; i--) { hits[i] = end; end = from[i, end]; }
            return top * 4 - m;
        }

        /// <summary> Letters to change, add, take away or swap to turn one word into the other </summary>
        public static int Distance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                {
                    char p = char.ToLowerInvariant(a[i - 1]), q = char.ToLowerInvariant(b[j - 1]);
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + (p == q ? 0 : 1));
                    if (i > 1 && j > 1 && p == char.ToLowerInvariant(b[j - 2]) && q == char.ToLowerInvariant(a[i - 2])) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            return d[a.Length, b.Length];
        }

        /// <summary> The name most like a wrong one, or null if none is close </summary>
        public static string Nearest(string wrong, IEnumerable<string> names)
        {
            if (wrong.Length == 0 || wrong.Length > 40) return null;
            string near = null;
            int least = Math.Max(1, wrong.Length / 3) + 1;
            foreach (string n in names) { int d = Distance(wrong, n); if (d < least) { least = d; near = n; } }
            return near;
        }

        public static Help Suggest(Registry registry, string text, int caret, IEnumerable<string> names = null)
        {
            var place = Reader.Look(text, caret);
            var help = new Help { Start = place.Start, End = place.End };
            if (!place.Open) return help;
            string part = place.Partial;
            int dollar = part.LastIndexOf('$');
            if (dollar >= 0 && AllName(part, dollar + 1))
            {
                help.Start += dollar + 1;
                string p = part.Substring(dollar + 1);
                if (names != null) foreach (string n in names) Offer(help, p, n, "value kept with set");
                foreach (var v in registry.Variables.Values) Offer(help, p, v.Name, registry.Kinds.Write(v.Get()));
            }
            else if (place.Before.Count == 0)
            {
                foreach (var c in registry.Commands) Offer(help, part, c.Key, c.Value[0].About);
                foreach (var v in registry.Variables.Values) Offer(help, part, v.Name, "= " + registry.Kinds.Write(v.Get()) + "  ·  " + v.About);
                foreach (var a in registry.Aliases) Offer(help, part, a.Key, "{" + a.Value + "}");
                Know(registry, help, part, 0);
            }
            else
            {
                Know(registry, help, place.Before[0], place.Before.Count);
                Kind kind = null;
                if (help.Variable != null && place.Before.Count == 1)
                {
                    kind = registry.Kinds.Of(help.Variable.Type);
                    if (kind.Options == null)
                    {
                        // A number is not looked for by letters in the middle
                        void Value(string text, string about) { if (text.StartsWith(part, StringComparison.Ordinal)) Offer(help, part, text, about); }
                        Value(kind.Write(help.Variable.Default), "as it was at the start");
                        if (help.Variable.Ranged) { Value(Kinds.Write(help.Variable.Min), "its lowest"); Value(Kinds.Write(help.Variable.Max), "its highest"); }
                    }
                }
                else if (help.Command != null && help.Argument >= 0) kind = registry.Kinds.Of(help.Command.Parameters[help.Argument].Type);
                if (kind?.Options != null && part.IndexOf('(') < 0) foreach (string o in kind.Options()) Offer(help, part.TrimStart('"'), o, "");
            }
            help.List.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Order.CompareTo(b.Order));
            return help;
        }

        static bool AllName(string s, int from) { for (int i = from; i < s.Length; i++) if (!Reader.IsName(s[i])) return false; return true; }

        /// <summary> The command being written. Of several with the same name, the first that takes that many words </summary>
        static void Know(Registry registry, Help help, string name, int argument)
        {
            if (registry.Variables.TryGetValue(name, out help.Variable) || !registry.Commands.TryGetValue(name, out var list)) return;
            help.Command = list[0];
            foreach (var c in list) if (argument <= c.Parameters.Length || c.Rest) { help.Command = c; break; }
            int last = help.Command.Parameters.Length;
            help.Argument = argument == 0 ? -1 : argument <= last ? argument - 1 : help.Command.Rest ? last - 1 : -1;
        }

        static void Offer(Help help, string part, string text, string about)
        {
            foreach (var s in help.List) if (s.Text == text) return;
            int score = Score(part, text, out var hits);
            // With nothing written yet, they stay in the order they are given
            if (score > None) help.List.Add(new Suggestion { Text = text, About = about, Score = part.Length == 0 ? 0 : score, Order = help.List.Count, Hits = hits });
        }
    }
}
