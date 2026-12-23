// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Globalization;

namespace DevTools.Rewind
{
    public class QueryError : Exception
    {
        public readonly int At;
        public QueryError(string message, int at) : base(message) => At = at;
    }

    /// <summary>
    ///     A question about a tick: Bruno.target = none, *.mood &lt; 0, changed(Bakery.till), wall(*), sum(coins) != Market.minted.
    ///     A star stands for any object. Parsed by hand into a tree of little functions.
    /// </summary>
    public class Query
    {
        class Frame { public double[] Now, Then; public int It, Tick; public List<Happening> Events; }
        delegate double Node(Frame f, double[] v);

        readonly Recorder of;
        readonly Func<double, double, bool> inWall;
        readonly Node root;
        readonly Frame frame = new Frame();
        /// <summary> The objects a star may stand for, or null when there is no star </summary>
        readonly List<int> stars;
        public readonly string Text;
        /// <summary> The fields it looks at, the first first </summary>
        public readonly List<string> Fields = new List<string>();

        // ───────────────────────────── Parsing ─────────────────────────────

        string s;
        int at, deep;
        readonly List<string> starFields = new List<string>();
        bool star;

        public Query(Recorder of, string text, Func<double, double, bool> inWall = null)
        {
            this.of = of; this.inWall = inWall; Text = s = text;
            root = Or();
            Skip();
            if (at < s.Length) throw new QueryError("\"" + s.Substring(at) + "\" is left over", at);
            if (!star) return;
            stars = new List<int>();
            for (int o = 0; o < of.Objects.Count; o++)
                if (starFields.TrueForAll(f => of.Find(of.Objects[o].Name, f) >= 0)) stars.Add(o);
            if (stars.Count == 0) throw new QueryError("no object has all those fields", 0);
        }

        void Skip() { while (at < s.Length && char.IsWhiteSpace(s[at])) at++; }

        bool Take(string what)
        {
            Skip();
            if (string.Compare(s, at, what, 0, what.Length, StringComparison.OrdinalIgnoreCase) != 0) return false;
            int end = at + what.Length;
            if (char.IsLetter(what[0]) && end < s.Length && (char.IsLetterOrDigit(s[end]) || s[end] == '_' || s[end] == '.')) return false;
            at = end;
            return true;
        }

        void Need(string what) { if (!Take(what)) throw new QueryError("\"" + what + "\" is missing", at); }

        string Word()
        {
            Skip();
            int from = at;
            while (at < s.Length && (char.IsLetterOrDigit(s[at]) || s[at] == '_')) at++;
            return s.Substring(from, at - from);
        }

        static double Truth(bool b) => b ? 1 : 0;

        Node Or()
        {
            if (++deep > 60) throw new QueryError("too many brackets", at);
            var a = And();
            while (Take("or")) { Node x = a, y = And(); a = (f, v) => Truth(x(f, v) != 0 || y(f, v) != 0); }
            deep--;
            return a;
        }

        Node And()
        {
            var a = Not();
            while (Take("and")) { Node x = a, y = Not(); a = (f, v) => Truth(x(f, v) != 0 && y(f, v) != 0); }
            return a;
        }

        Node Not()
        {
            if (!Take("not")) return Compare();
            if (++deep > 60) throw new QueryError("too many nots", at);
            var x = Not();
            deep--;
            return (f, v) => Truth(x(f, v) == 0);
        }

        Node Compare()
        {
            Node x = Sum(), y;
            if (Take("!=")) { y = Sum(); return (f, v) => Truth(x(f, v) != y(f, v)); }
            if (Take("<=")) { y = Sum(); return (f, v) => Truth(x(f, v) <= y(f, v)); }
            if (Take(">=")) { y = Sum(); return (f, v) => Truth(x(f, v) >= y(f, v)); }
            if (Take("<")) { y = Sum(); return (f, v) => Truth(x(f, v) < y(f, v)); }
            if (Take(">")) { y = Sum(); return (f, v) => Truth(x(f, v) > y(f, v)); }
            if (Take("==") || Take("=")) { y = Sum(); return (f, v) => Truth(x(f, v) == y(f, v)); }
            return x;
        }

        Node Sum()
        {
            var a = Product();
            while (true)
            {
                if (Take("+")) { Node x = a, y = Product(); a = (f, v) => x(f, v) + y(f, v); }
                else if (Take("-")) { Node x = a, y = Product(); a = (f, v) => x(f, v) - y(f, v); }
                else return a;
            }
        }

        Node Product()
        {
            var a = Value();
            while (true)
            {
                if (Take("*")) { Node x = a, y = Value(); a = (f, v) => x(f, v) * y(f, v); }
                else if (Take("/")) { Node x = a, y = Value(); a = (f, v) => x(f, v) / y(f, v); }
                else return a;
            }
        }

        Node Value()
        {
            Skip();
            if (at >= s.Length) throw new QueryError("something is missing at the end", at);
            if (Take("(")) { var inside = Or(); Need(")"); return inside; }
            if (Take("-"))
            {
                if (++deep > 60) throw new QueryError("too many signs", at);
                var x = Value();
                deep--;
                return (f, v) => -x(f, v);
            }
            if (char.IsDigit(s[at]))
            {
                int from = at;
                while (at < s.Length && (char.IsDigit(s[at]) || s[at] == '.')) at++;
                if (!double.TryParse(s.Substring(from, at - from), NumberStyles.Float, CultureInfo.InvariantCulture, out double n)) throw new QueryError("not a number", from);
                return (f, v) => n;
            }
            int start = at;
            if (s[at] == '*') { at++; if (!Take(".")) throw new QueryError("after a star comes a dot and a field", at); return Field(null, Word(), start); }
            var word = Word();
            if (word.Length == 0) throw new QueryError("\"" + s[at] + "\" makes no sense here", at);
            if (Take(".")) return Field(word, Word(), start);
            if (Take("(")) return Call(word.ToLowerInvariant(), start);
            switch (word.ToLowerInvariant())
            {
                case "true": return (f, v) => 1;
                case "false": return (f, v) => 0;
                case "none": return (f, v) => -1;
                case "tick": return (f, v) => f.Tick;
            }
            int o = Named(word, start);
            return (f, v) => o; // the name of an object is its number, as in a target
        }

        int Named(string word, int where)
        {
            for (int i = 0; i < of.Objects.Count; i++) if (string.Equals(of.Objects[i].Name, word, StringComparison.OrdinalIgnoreCase)) return i;
            throw new QueryError("there is nothing called " + word, where);
        }

        Node Field(string name, string field, int where)
        {
            field = field.ToLowerInvariant();
            if (name == null)
            {
                var map = new int[of.Objects.Count];
                bool any = false;
                for (int o = 0; o < map.Length; o++) { map[o] = of.Find(of.Objects[o].Name, field); any |= map[o] >= 0; }
                if (!any) throw new QueryError("nothing has a field called " + field, where);
                star = true; starFields.Add(field); Fields.Add("*." + field);
                return (f, v) => v[map[f.It]];
            }
            var obj = of.Objects[Named(name, where)];
            int c = of.Find(obj.Name, field);
            if (c < 0) throw new QueryError(obj.Name + " has no field called " + field, where);
            Fields.Add(obj.Name + "." + field);
            return (f, v) => v[c];
        }

        /// <summary> An object given to a function: its number, or the star </summary>
        Func<Frame, int> Who()
        {
            Skip();
            int where = at;
            if (Take("*")) { star = true; return f => f.It; }
            var word = Word();
            if (word.Length == 0) throw new QueryError("the name of an object is missing", where);
            int o = Named(word, where);
            return f => o;
        }

        Node Call(string name, int where)
        {
            Node result;
            switch (name)
            {
                case "prev": { var x = Or(); result = (f, v) => x(f, f.Then); break; }
                case "changed": { var x = Or(); result = (f, v) => Truth(x(f, f.Now) != x(f, f.Then)); break; }
                case "delta": { var x = Or(); result = (f, v) => x(f, f.Now) - x(f, f.Then); break; }
                case "abs": { var x = Or(); result = (f, v) => Math.Abs(x(f, v)); break; }
                case "sum":
                {
                    var field = Word().ToLowerInvariant();
                    var list = new List<int>();
                    for (int o = 0; o < of.Objects.Count; o++) { int c = of.Find(of.Objects[o].Name, field); if (c >= 0) list.Add(c); }
                    if (list.Count == 0) throw new QueryError("nothing has a field called " + field, where);
                    Fields.Add("*." + field);
                    var all = list.ToArray();
                    result = (f, v) => { double t = 0; for (int i = 0; i < all.Length; i++) t += v[all[i]]; return t; };
                    break;
                }
                case "event":
                {
                    var word = Word().ToLowerInvariant();
                    int kind = of.Events.IndexOf(word);
                    if (kind < 0) throw new QueryError("there is no event called " + word, where);
                    result = (f, v) => { foreach (var e in f.Events) if (e.Kind == kind) return 1; return 0; };
                    break;
                }
                case "dist":
                case "wall":
                {
                    var a = Who();
                    int[] xs = new int[of.Objects.Count], ys = new int[of.Objects.Count];
                    for (int o = 0; o < xs.Length; o++) { xs[o] = of.Find(of.Objects[o].Name, "x"); ys[o] = of.Find(of.Objects[o].Name, "y"); }
                    if (name == "dist")
                    {
                        Need(",");
                        var b = Who();
                        result = (f, v) =>
                        {
                            int p = a(f), q = b(f);
                            if (xs[p] < 0 || xs[q] < 0) return double.MaxValue;
                            double dx = v[xs[p]] - v[xs[q]], dy = v[ys[p]] - v[ys[q]];
                            return Math.Sqrt(dx * dx + dy * dy);
                        };
                    }
                    else
                    {
                        if (inWall == null) throw new QueryError("this game has no walls to ask about", where);
                        result = (f, v) => { int p = a(f); return Truth(xs[p] >= 0 && inWall(v[xs[p]], v[ys[p]])); };
                    }
                    break;
                }
                default: throw new QueryError("there is no function called " + name, where);
            }
            Need(")");
            return result;
        }

        // ───────────────────────────── Asking ─────────────────────────────

        public int Stars => stars?.Count ?? 1;
        public int Object(int star) => stars == null ? -1 : stars[star];

        /// <summary> Is it true on this tick, for the object the star number i stands for? </summary>
        public bool True(Reader r, int i = 0)
        {
            frame.Now = r.Values; frame.Then = r.Before; frame.Events = r.Events; frame.Tick = r.Tick;
            frame.It = stars == null ? 0 : stars[i];
            return root(frame, r.Values) != 0;
        }
    }

    public struct Match { public int Tick, Object; }

    /// <summary> The ticks on which a question begins to be true, found over the whole tape and kept up to date as it grows </summary>
    public class Search
    {
        public readonly Query Query;
        public readonly List<Match> Matches = new List<Match>();
        readonly Reader reader;
        readonly bool[] was;
        Tape tape;
        int done;

        public Search(Recorder of, Query query) { Query = query; reader = new Reader(of); was = new bool[query.Stars]; }

        public void Update(Tape over)
        {
            if (over != tape) { tape = over; done = over.First - 1; Matches.Clear(); Array.Clear(was, 0, was.Length); }
            for (int t = Math.Max(done + 1, over.First); t <= over.Last; t++)
            {
                reader.At(over, t);
                for (int i = 0; i < was.Length; i++)
                {
                    bool now = t > 0 && Query.True(reader, i); // nothing has changed yet on the first tick
                    if (now && !was[i]) Matches.Add(new Match { Tick = t, Object = Query.Object(i) });
                    was[i] = now;
                }
            }
            done = over.Last;
            while (Matches.Count > 0 && Matches[0].Tick < over.First) Matches.RemoveAt(0);
        }

        /// <summary> The index of the match after (way 1) or before (way -1) a tick, or -1 </summary>
        public int Next(int tick, int way)
        {
            if (way > 0) { for (int i = 0; i < Matches.Count; i++) if (Matches[i].Tick > tick) return i; }
            else for (int i = Matches.Count - 1; i >= 0; i--) if (Matches[i].Tick < tick) return i;
            return -1;
        }
    }
}
