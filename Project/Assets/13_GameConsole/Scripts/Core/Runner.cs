// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DevTools.GameConsole
{
    /// <summary>
    ///     Runs lines. Each is a task that goes on over many frames if it waits or if it has a lot to do:
    ///     a frame runs a limited number of commands, so no script can hang the game.
    /// </summary>
    public class Runner
    {
        class Scope { public Scope Above; public readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); public int Deep; public bool Now; }
        class Result { public string Text; }
        class Task { public IEnumerator<float> Steps; public double Wake; }

        public const int PerTick = 500;
        const int Deepest = 50;

        public readonly Registry Registry;
        public readonly Log Log;
        public readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly List<Task> tasks = new List<Task>();
        readonly Dictionary<(string, int), List<Line>> known = new Dictionary<(string, int), List<Line>>();
        double now;

        public int Running => tasks.Count;
        /// <summary> Commands run since the start </summary>
        public long Done { get; private set; }

        public Runner(Registry registry, Log log)
        {
            Registry = registry; Log = log;
            Parameter P(string name, Type type, object value = null) => new Parameter { Name = name, Type = type, Optional = value != null, Default = value };
            void Add(string name, string about, Flow flow, Func<object[], object> run, params Parameter[] p) => registry.Add(new Command { Name = name, About = about, Flow = flow, Run = run, Parameters = p });
            Add("repeat", "Runs commands many times. $i counts from 1", Flow.Repeat, null, P("times", typeof(int)), P("commands", typeof(Script)));
            Add("wait", "Waits some seconds before what comes next", Flow.Wait, null, P("seconds", typeof(float)));
            Add("if", "Runs commands only if two values compare so", Flow.If, null, P("a", typeof(string)), P("compare", typeof(Compare)), P("b", typeof(string)), P("commands", typeof(Script)), P("otherwise", typeof(Script), new Script("")));
            registry.Kinds.Add<Compare>(new Kind { Name = "comparison", Read = s => Array.IndexOf(Signs, s) is int i && i >= 0 ? (object)(Compare)i : null, Write = v => Signs[(int)v], Options = () => Signs });
            Add("set", "Keeps a value under a name, to use it as $name", Flow.None, a => { Name((string)a[0]); Names[(string)a[0]] = (string)a[1]; return null; }, P("name", typeof(string)), new Parameter { Name = "value", Type = typeof(string), Rest = true });
            Add("alias", "Makes a command out of others. $1, $2… are what follows it", Flow.None, a =>
            {
                string name = (string)a[0];
                Name(name);
                if (registry.Commands.ContainsKey(name) || registry.Variables.ContainsKey(name)) throw new InvalidOperationException(name + " already means something");
                string text = ((Script)a[1]).Text;
                if (text.Trim().Length == 0) registry.Aliases.Remove(name); else registry.Aliases[name] = text;
                return null;
            }, P("name", typeof(string)), P("commands", typeof(Script)));
            Add("stop", "Stops every script that is running", Flow.None, a => { int n = tasks.Count; foreach (var t in tasks) t.Steps = null; return n > 1 ? "stopped " + (n - 1) : null; });
        }

        enum Compare { Less, More, Same, Different, LessOrSame, MoreOrSame }
        static readonly string[] Signs = { "<", ">", "=", "!=", "<=", ">=" };

        static void Name(string name)
        {
            foreach (char c in name) if (!Reader.IsName(c)) throw new InvalidOperationException("a name has only letters, digits and _");
        }

        /// <summary> Starts a line. It begins at once, and what it leaves for later goes on in <see cref="Tick"/> </summary>
        /// <param name="shown"> Written by somebody: it is copied to the log, and so is what it gives back </param>
        public void Start(string text, bool shown = true)
        {
            if (text.Trim().Length == 0) return;
            if (shown) Log.Write(text, Level.Command, (float)now);
            var task = new Task { Wake = now };
            try { task.Steps = Run(Parse(text, 0), new Scope(), new Result(), shown).GetEnumerator(); }
            catch (ConsoleError e) { Report(e); return; }
            tasks.Add(task);
            int left = PerTick;
            Advance(task, ref left);
            tasks.RemoveAll(t => t.Steps == null);
        }

        public void Tick(double time)
        {
            now = Math.Max(now, time);
            int left = PerTick;
            for (int i = 0; i < tasks.Count; i++) Advance(tasks[i], ref left);
            tasks.RemoveAll(t => t.Steps == null);
            // Whoever starts first would starve the rest if the frame runs out of commands
            if (left <= 0 && tasks.Count > 1) { var t = tasks[0]; tasks.RemoveAt(0); tasks.Add(t); }
        }

        void Advance(Task task, ref int left)
        {
            try
            {
                while (task.Steps != null && task.Wake <= now && left-- > 0)
                {
                    var steps = task.Steps;
                    if (!steps.MoveNext()) { task.Steps = null; break; }
                    task.Wake += steps.Current; // from when it should have woken, so many short waits add up right
                }
                if (task.Steps != null && left <= 0 && task.Wake < now) task.Wake = now;
            }
            catch (ConsoleError e) { task.Steps = null; Report(e); }
            catch (Exception e) { task.Steps = null; Log.Write(e.Message, Level.Error, (float)now); }
        }

        void Report(ConsoleError e)
        {
            Log.Write(e.Message, Level.Error, (float)now);
        }

        List<Line> Parse(string text, int shift)
        {
            if (known.TryGetValue((text, shift), out var lines)) return lines;
            if (known.Count > 500) known.Clear();
            return known[(text, shift)] = Reader.Read(text, shift);
        }

        IEnumerable<float> Run(List<Line> lines, Scope scope, Result result, bool shown = false)
        {
            if (scope.Deep > Deepest) throw new ConsoleError("this command calls itself for ever", lines.Count > 0 ? lines[0].Words[0].At : 0);
            foreach (var line in lines)
            {
                Done++;
                var name = line.Words[0];
                string what = Expand(name, scope);
                var words = new List<Given>(line.Words.Count - 1);
                for (int i = 1; i < line.Words.Count; i++) { var w = line.Words[i]; words.Add(new Given { Text = w.Block ? w.Text : Expand(w, scope), At = w.At, Length = w.Length, Block = w.Block }); }
                result.Text = null;
                if (Registry.Commands.ContainsKey(what))
                {
                    var command = Registry.Choose(what, name.At, words, out var values);
                    if (command.Flow == Flow.None)
                    {
                        object back;
                        try { back = command.Run(values); }
                        catch (ConsoleError) { throw; }
                        catch (Exception e) { throw new ConsoleError(what + ": " + e.Message, name.At, name.Length); }
                        result.Text = back == null ? null : Registry.Kinds.Write(back);
                    }
                    else if (command.Flow == Flow.Wait)
                    {
                        if (scope.Now) throw new ConsoleError("there is no waiting inside ( )", name.At, name.Length);
                        yield return Math.Max(0f, (float)values[0]);
                    }
                    else if (command.Flow == Flow.If)
                    {
                        var script = (Script)values[Holds((string)values[0], (Compare)values[1], (string)values[2]) ? 3 : 4];
                        foreach (float w in Run(Parse(script.Text, script.At), new Scope { Above = scope, Deep = scope.Deep + 1, Now = scope.Now }, result, shown)) yield return w;
                        continue;
                    }
                    else
                    {
                        var script = (Script)values[1];
                        var inner = Parse(script.Text, script.At);
                        var within = new Scope { Above = scope, Deep = scope.Deep + 1, Now = scope.Now };
                        int times = (int)values[0];
                        for (int k = 1; k <= times; k++)
                        {
                            within.Names["i"] = k.ToString(CultureInfo.InvariantCulture);
                            foreach (float w in Run(inner, within, result)) yield return w;
                            if (inner.Count == 0) yield return 0f;
                        }
                        result.Text = null;
                    }
                }
                else if (Registry.Variables.TryGetValue(what, out var variable)) result.Text = Use(variable, words, name, shown);
                else if (Registry.Aliases.TryGetValue(what, out string text))
                {
                    var within = new Scope { Deep = scope.Deep + 1, Now = scope.Now };
                    for (int i = 0; i < 9; i++) within.Names[(i + 1).ToString()] = i < words.Count ? words[i].Text : "";
                    List<Line> inner;
                    try { inner = Parse(text, 0); } catch (ConsoleError e) { throw new ConsoleError(what + ": " + e.Message, name.At, name.Length); }
                    using var steps = Run(inner, within, result).GetEnumerator();
                    while (true)
                    {
                        // What fails inside is shown on the word that was written, since the rest is not on the line
                        try { if (!steps.MoveNext()) break; } catch (ConsoleError e) { throw new ConsoleError(e.Message.StartsWith("this command calls") ? e.Message : what + ": " + e.Message, name.At, name.Length); }
                        yield return steps.Current;
                    }
                }
                else throw Registry.Unknown(what, name.At);
                if (shown && !string.IsNullOrEmpty(result.Text)) Log.Write(result.Text, Level.Info, (float)now);
                yield return 0f;
            }
        }

        string Use(Variable v, List<Given> words, Word name, bool shown)
        {
            if (words.Count == 0) return shown ? v.Name + " = " + Registry.Kinds.Write(v.Get()) + "  ·  " + v.About + (v.Ranged ? ", from " + Kinds.Write(v.Min) + " to " + Kinds.Write(v.Max) : "") : Registry.Kinds.Write(v.Get());
            string sign = words[0].Text;
            bool step = sign == "+=" || sign == "-=" || sign == "*=";
            if ((step || sign == "=") && words.Count > 1) words = words.GetRange(1, words.Count - 1);
            if (words.Count > 1) throw new ConsoleError("one word too many: " + v.Name + " takes one value", words[1].At, words[1].Length);
            object value = Registry.Value(v.Type, v.Name, words[0]);
            if (step)
            {
                if (!(value is float || value is int)) throw new ConsoleError(v.Name + " is not a number", name.At, name.Length);
                double a = Convert.ToDouble(v.Get()), b = Convert.ToDouble(value), r = sign == "+=" ? a + b : sign == "-=" ? a - b : a * b;
                value = value is int ? (object)(int)Math.Max(int.MinValue, Math.Min(int.MaxValue, r)) : (float)Math.Max(float.MinValue, Math.Min(float.MaxValue, r));
            }
            string said = Registry.Assign(v, value);
            return shown ? said : null;
        }

        static bool Holds(string a, Compare how, string b)
        {
            int c = double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
                ? x.CompareTo(y) : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            switch (how)
            {
                case Compare.Less: return c < 0;
                case Compare.More: return c > 0;
                case Compare.Same: return c == 0;
                case Compare.Different: return c != 0;
                case Compare.LessOrSame: return c <= 0;
                default: return c >= 0;
            }
        }

        string Expand(Word word, Scope scope)
        {
            if (word.Fixed) return word.Text;
            var b = new StringBuilder();
            foreach (var p in word.Parts)
            {
                if (p.Kind == PartKind.Text) b.Append(p.Text);
                else if (p.Kind == PartKind.Name) b.Append(Find(p, scope));
                else
                {
                    var result = new Result();
                    foreach (float wait in Run(p.Call, new Scope { Above = scope, Deep = scope.Deep + 1, Now = true }, result)) { }
                    if (result.Text == null) throw new ConsoleError("this gives nothing back", p.At, 1);
                    b.Append(result.Text);
                }
            }
            return b.ToString();
        }

        string Find(Part p, Scope scope)
        {
            for (var s = scope; s != null; s = s.Above) if (s.Names.TryGetValue(p.Text, out string v)) return v;
            if (Names.TryGetValue(p.Text, out string kept)) return kept;
            if (Registry.Variables.TryGetValue(p.Text, out var variable)) return Registry.Kinds.Write(variable.Get());
            string near = Finder.Nearest(p.Text, Names.Keys) ?? Finder.Nearest(p.Text, Registry.Variables.Keys);
            throw new ConsoleError("nothing is called $" + p.Text + (near != null ? ". Did you mean $" + near + "?" : ""), p.At, p.Text.Length + 1);
        }

        /// <summary> Looks for mistakes without running anything. What depends on a $name or on ( ) is left for when it runs </summary>
        public ConsoleError Check(string text)
        {
            try { Check(Reader.Read(text)); return null; }
            catch (ConsoleError e) { return e; }
        }

        void Check(List<Line> lines)
        {
            foreach (var line in lines)
            {
                var name = line.Words[0];
                foreach (var w in line.Words) foreach (var p in w.Parts) if (p.Kind == PartKind.Call) Check(p.Call);
                if (!name.Fixed) continue;
                string what = name.Text;
                var words = new List<Given>();
                for (int i = 1; i < line.Words.Count; i++) { var w = line.Words[i]; words.Add(new Given { Text = w.Text, At = w.At, Length = w.Length, Block = w.Block, Unknown = !w.Fixed }); }
                if (Registry.Commands.ContainsKey(what))
                {
                    var c = Registry.Choose(what, name.At, words, out var values);
                    for (int i = 0; i < c.Parameters.Length && i < words.Count; i++) if (values[i] is Script s) Check(Reader.Read(s.Text, s.At));
                }
                else if (Registry.Variables.TryGetValue(what, out var v))
                {
                    if (words.Count == 0) continue;
                    int k = words.Count > 1 && Array.IndexOf(Steps, words[0].Text) >= 0 ? 1 : 0;
                    if (words.Count > k + 1) throw new ConsoleError("one word too many: " + v.Name + " takes one value", words[k + 1].At, words[k + 1].Length);
                    Registry.Value(v.Type, v.Name, words[k]);
                }
                else if (!Registry.Aliases.ContainsKey(what)) throw Registry.Unknown(what, name.At);
            }
        }

        static readonly string[] Steps = { "=", "+=", "-=", "*=" };
    }
}
