// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Text;

namespace DevTools.GameConsole
{
    /// <summary> Something wrong in a line, and which letters are to blame </summary>
    public class ConsoleError : Exception
    {
        public readonly int At, Length;
        public ConsoleError(string message, int at, int length = 1) : base(message) { At = at; Length = Math.Max(1, length); }
    }

    public enum PartKind { Text, Name, Call }

    /// <summary> A piece of a word: letters as they are, a <c>$name</c>, or a <c>(command)</c> whose result goes there </summary>
    public struct Part
    {
        public PartKind Kind;
        public string Text;
        public List<Line> Call;
        public int At;
    }

    /// <summary> A word of a command. A block keeps what is between its braces as text, to be read when it runs </summary>
    public class Word
    {
        public readonly List<Part> Parts = new List<Part>();
        public int At, Length;
        public bool Block, Quoted;

        /// <summary> Nothing has to be worked out before knowing what it says </summary>
        public bool Fixed { get { foreach (var p in Parts) if (p.Kind != PartKind.Text) return false; return true; } }
        public string Text { get { if (Parts.Count == 1 && Parts[0].Kind == PartKind.Text) return Parts[0].Text; var b = new StringBuilder(); foreach (var p in Parts) b.Append(p.Text); return b.ToString(); } }
    }

    /// <summary> One command: its name and what follows </summary>
    public class Line
    {
        public readonly List<Word> Words = new List<Word>();
    }

    /// <summary> Splits text into commands and words. Commands end at a <c>;</c> or at the end of the line; <c>//</c> starts a comment </summary>
    public static class Reader
    {
        const int Deepest = 40;

        /// <param name="shift"> Where this text starts in the line it was cut from, so errors point at the right letters </param>
        public static List<Line> Read(string text, int shift = 0)
        {
            int i = 0;
            return Read(text, ref i, shift, false, 0);
        }

        static List<Line> Read(string s, ref int i, int shift, bool inside, int deep)
        {
            if (deep > Deepest) throw new ConsoleError("too many brackets one inside another", i + shift);
            int opened = i - 1;
            var lines = new List<Line>();
            var line = new Line();
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ';' || c == '\n') { if (line.Words.Count > 0) { lines.Add(line); line = new Line(); } i++; }
                else if (char.IsWhiteSpace(c)) i++;
                else if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; }
                else if (c == ')')
                {
                    if (!inside) throw new ConsoleError("this ) closes nothing", i + shift);
                    i++;
                    if (line.Words.Count > 0) lines.Add(line);
                    if (lines.Count == 0) throw new ConsoleError("nothing between the brackets", opened + shift, i - opened);
                    return lines;
                }
                else line.Words.Add(ReadWord(s, ref i, shift, inside, deep));
            }
            if (inside) throw new ConsoleError("this ( is never closed", opened + shift);
            if (line.Words.Count > 0) lines.Add(line);
            return lines;
        }

        static Word ReadWord(string s, ref int i, int shift, bool inside, int deep)
        {
            var word = new Word { At = i + shift };
            int start = i;
            if (s[i] == '{')
            {
                int end = Closing(s, i);
                if (end < 0) throw new ConsoleError("this { is never closed", i + shift);
                word.Block = true;
                word.Parts.Add(new Part { Text = s.Substring(i + 1, end - i - 1), At = i + 1 + shift });
                i = end + 1;
                word.Length = i - start;
                return word;
            }
            var plain = new StringBuilder();
            int from = i;
            void Flush() { if (plain.Length > 0) { word.Parts.Add(new Part { Text = plain.ToString(), At = from + shift }); plain.Clear(); } }
            bool quoted = false;
            while (i < s.Length)
            {
                char c = s[i];
                if (quoted)
                {
                    if (c == '"') { quoted = false; i++; continue; }
                    if (c == '\\' && i + 1 < s.Length && (s[i + 1] == '"' || s[i + 1] == '\\' || s[i + 1] == 'n' || s[i + 1] == '$')) { plain.Append(s[i + 1] == 'n' ? '\n' : s[i + 1]); i += 2; continue; }
                }
                else
                {
                    if (c == '"') { quoted = word.Quoted = true; i++; continue; }
                    if (char.IsWhiteSpace(c) || c == ';' || (c == ')' && inside)) break;
                    if (c == ')') throw new ConsoleError("this ) closes nothing", i + shift);
                    if (c == '}' || c == '{') throw new ConsoleError("a " + c + " goes after a space", i + shift);
                    if (c == '(')
                    {
                        Flush();
                        int at = i++;
                        word.Parts.Add(new Part { Kind = PartKind.Call, Call = Read(s, ref i, shift, true, deep + 1), At = at + shift, Text = "" });
                        from = i;
                        continue;
                    }
                }
                if (c == '$' && i + 1 < s.Length && IsName(s[i + 1]))
                {
                    Flush();
                    int at = i++;
                    while (i < s.Length && IsName(s[i])) i++;
                    word.Parts.Add(new Part { Kind = PartKind.Name, Text = s.Substring(at + 1, i - at - 1), At = at + shift });
                    from = i;
                    continue;
                }
                if (plain.Length == 0) from = i;
                plain.Append(c);
                i++;
            }
            if (quoted) throw new ConsoleError("these quotes are never closed", s.IndexOf('"', start) + shift);
            Flush();
            word.Length = i - start;
            return word;
        }

        public static bool IsName(char c) => char.IsLetterOrDigit(c) || c == '_';

        /// <summary> The brace that closes the one at <paramref name="open"/>, or -1. Braces in quotes do not count </summary>
        static int Closing(string s, int open)
        {
            int deep = 0;
            bool quoted = false;
            for (int i = open; i < s.Length; i++)
            {
                if (quoted && s[i] == '\\') i++;
                else if (s[i] == '"') quoted = !quoted;
                else if (quoted) continue;
                else if (s[i] == '{') deep++;
                else if (s[i] == '}' && --deep == 0) return i;
            }
            return -1;
        }

        /// <summary> Puts quotes round a word when it needs them to be read back as one </summary>
        public static string Quote(string word)
        {
            bool plain = word.Length > 0 && !word.StartsWith("//");
            foreach (char c in word) if (char.IsWhiteSpace(c) || "\"\\;(){}$".IndexOf(c) >= 0) plain = false;
            return plain ? word : "\"" + word.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("$", "\\$").Replace("\n", "\\n") + "\"";
        }

        /// <summary> What is being written at a place of a line that may be half written: the command there, its words so far and the one under the caret </summary>
        public struct Place { public List<string> Before; public int Start, End; public string Partial; public bool Open; }

        public static Place Look(string s, int caret)
        {
            caret = Math.Max(0, Math.Min(caret, s.Length));
            var above = new Stack<(List<string>, int)>();
            var words = new List<string>();
            int start = -1;
            bool quoted = false;
            for (int i = 0; i < caret; i++)
            {
                char c = s[i];
                if (quoted) { if (c == '\\') i++; else if (c == '"') quoted = false; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/' && start < 0)
                {
                    int end = s.IndexOf('\n', i);
                    if (end < 0 || end >= caret) return new Place { Before = words, Start = caret, End = caret, Partial = "", Open = false };
                    i = end - 1;
                    continue;
                }
                if (c == '"') { quoted = true; if (start < 0) start = i; }
                else if (c == '(' || (c == '{' && start < 0)) { above.Push((words, start < 0 ? i : start)); words = new List<string>(); start = -1; }
                else if ((c == ')' || c == '}') && above.Count > 0) { if (start >= 0) words.Add(s.Substring(start, i - start)); (words, start) = above.Pop(); }
                else if (c == ';' || c == '\n') { words = new List<string>(); start = -1; }
                else if (char.IsWhiteSpace(c)) { if (start >= 0) words.Add(s.Substring(start, i - start)); start = -1; }
                else if (start < 0) start = i;
            }
            if (start < 0 || start > caret) start = caret;
            int to = caret;
            while (to < s.Length && !char.IsWhiteSpace(s[to]) && ";(){}\"".IndexOf(s[to]) < 0) to++;
            return new Place { Before = words, Start = start, End = to, Partial = s.Substring(start, caret - start), Open = true };
        }
    }
}
