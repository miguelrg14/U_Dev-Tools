// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine.Scripting;

namespace DevTools.GameConsole
{
    /// <summary> Makes a method a command. Its parameters are read from the line by their types </summary>
    [RequireAttributeUsages, AttributeUsage(AttributeTargets.Method)]
    public class CommandAttribute : Attribute
    {
        public readonly string Name, About;
        public CommandAttribute(string name, string about) { Name = name; About = about; }
    }

    /// <summary> Makes a field or a property a variable of the console </summary>
    [RequireAttributeUsages, AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
    public class VariableAttribute : Attribute
    {
        public readonly string Name, About;
        public readonly float Min = float.NegativeInfinity, Max = float.PositiveInfinity;
        public VariableAttribute(string name, string about) { Name = name; About = about; }
        public VariableAttribute(string name, string about, float min, float max) : this(name, about) { Min = min; Max = max; }
    }

    public struct Parameter
    {
        public string Name;
        public Type Type;
        public bool Optional, Rest; // Rest: takes everything up to the end of the line
        public object Default;
    }

    /// <summary> Commands that decide what runs and when, so the runner does them itself </summary>
    public enum Flow { None, Repeat, Wait, If }

    public class Command
    {
        public string Name, About;
        public Parameter[] Parameters;
        public Func<object[], object> Run;
        public Flow Flow;
        public int Least { get { int n = 0; foreach (var p in Parameters) if (!p.Optional) n++; return n; } }
        public bool Rest => Parameters.Length > 0 && Parameters[Parameters.Length - 1].Rest;
    }

    public class Variable
    {
        public string Name, About;
        public Type Type;
        public Func<object> Get;
        public Action<object> Set;
        public float Min, Max;
        public object Default;
        public bool Ranged => !float.IsInfinity(Min) && !float.IsInfinity(Max);
        public bool Changed => !Equals(Get(), Default);
    }

    /// <summary> A word already worked out, and where it was </summary>
    public struct Given { public string Text; public int At, Length; public bool Block, Unknown; }

    /// <summary> Everything the console knows: commands, variables and the commands made of other commands </summary>
    public class Registry
    {
        public readonly Kinds Kinds = new Kinds();
        public readonly SortedDictionary<string, List<Command>> Commands = new SortedDictionary<string, List<Command>>(StringComparer.OrdinalIgnoreCase);
        public readonly SortedDictionary<string, Variable> Variables = new SortedDictionary<string, Variable>(StringComparer.OrdinalIgnoreCase);
        public readonly SortedDictionary<string, string> Aliases = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        /// <summary> Adds every marked method, field and property of an object </summary>
        public void Add(object owner)
        {
            foreach (var m in owner.GetType().GetMethods(All))
            {
                var mark = m.GetCustomAttribute<CommandAttribute>();
                if (mark == null) continue;
                var info = m.GetParameters();
                var parameters = new Parameter[info.Length];
                for (int i = 0; i < info.Length; i++)
                    parameters[i] = new Parameter { Name = info[i].Name, Type = info[i].ParameterType, Optional = info[i].IsOptional, Default = !info[i].IsOptional ? null : info[i].DefaultValue ?? (info[i].ParameterType.IsValueType ? Activator.CreateInstance(info[i].ParameterType) : null), Rest = i == info.Length - 1 && info[i].ParameterType == typeof(string) };
                var method = m;
                var on = m.IsStatic ? null : owner;
                Add(new Command
                {
                    Name = mark.Name, About = mark.About, Parameters = parameters,
                    Run = a => { try { return method.Invoke(on, a); } catch (TargetInvocationException e) { throw e.InnerException ?? e; } },
                });
            }
            foreach (var f in owner.GetType().GetFields(All))
            {
                var mark = f.GetCustomAttribute<VariableAttribute>();
                if (mark != null) { var field = f; Add(mark, f.FieldType, () => field.GetValue(owner), v => field.SetValue(owner, v)); }
            }
            foreach (var p in owner.GetType().GetProperties(All))
            {
                var mark = p.GetCustomAttribute<VariableAttribute>();
                if (mark != null) { var property = p; Add(mark, p.PropertyType, () => property.GetValue(owner), v => property.SetValue(owner, v)); }
            }
        }

        void Add(VariableAttribute mark, Type type, Func<object> get, Action<object> set)
        {
            Kinds.Of(type);
            Variables[mark.Name] = new Variable { Name = mark.Name, About = mark.About, Type = type, Get = get, Set = set, Min = mark.Min, Max = mark.Max, Default = get() };
        }

        /// <summary> Two commands may share a name if they take different things </summary>
        public void Add(Command command)
        {
            foreach (var p in command.Parameters) Kinds.Of(p.Type);
            if (!Commands.TryGetValue(command.Name, out var list)) Commands[command.Name] = list = new List<Command>();
            list.Add(command);
        }

        public bool Knows(string name) => Commands.ContainsKey(name) || Variables.ContainsKey(name) || Aliases.ContainsKey(name);

        /// <summary> Chooses the command that takes these words and reads them. Of those that fail, tells what the one that got furthest had to say </summary>
        public Command Choose(string name, int at, List<Given> words, out object[] values)
        {
            values = null;
            ConsoleError best = null;
            foreach (var c in Commands[name])
            {
                try { values = Take(c, at, name.Length, words); return c; }
                catch (ConsoleError e) { if (best == null || e.At > best.At) best = e; }
            }
            throw best;
        }

        object[] Take(Command c, int at, int length, List<Given> words)
        {
            var p = c.Parameters;
            if (words.Count > p.Length && !c.Rest) throw new ConsoleError(p.Length == 0 ? c.Name + " takes nothing after it" : "one word too many: " + Signature(c), words[p.Length].At, words[p.Length].Length);
            if (words.Count < c.Least) { var last = words.Count > 0 ? words[words.Count - 1] : new Given { At = at, Length = length }; throw new ConsoleError("missing " + p[words.Count].Name + ": " + Signature(c), last.At + last.Length, 1); }
            var values = new object[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                if (i >= words.Count) { values[i] = p[i].Default; continue; }
                if (p[i].Rest && words.Count > p.Length)
                {
                    var b = new StringBuilder();
                    for (int k = i; k < words.Count; k++) { if (k > i) b.Append(' '); b.Append(words[k].Text); }
                    values[i] = b.ToString();
                    break;
                }
                values[i] = Value(p[i].Type, p[i].Name, words[i]);
            }
            return values;
        }

        /// <summary> Reads one word as a value of a type, or says why it is not one </summary>
        public object Value(Type type, string what, Given word)
        {
            if (word.Unknown) return null;
            if (type == typeof(Script)) return word.Block ? new Script(word.Text, word.At + 1) : new Script(word.Text, word.At);
            var kind = Kinds.Of(type);
            object v = word.Block ? null : kind.Read(word.Text);
            if (v != null) return v;
            string near = kind.Options == null || word.Block ? null : Finder.Nearest(word.Text, kind.Options());
            throw new ConsoleError(what + " takes a " + kind.Name + ", not \"" + Short(word.Text) + "\"" + (near != null ? ". Did you mean " + near + "?" : ""), word.At, word.Length);
        }

        static string Short(string s) => s.Length > 24 ? s.Substring(0, 22) + "…" : s;

        public ConsoleError Unknown(string name, int at)
        {
            var names = new List<string>(Commands.Keys); names.AddRange(Variables.Keys); names.AddRange(Aliases.Keys);
            string near = Finder.Nearest(name, names);
            return new ConsoleError("there is no \"" + Short(name) + "\"" + (near != null ? ". Did you mean " + near + "?" : ""), at, name.Length);
        }

        /// <summary> Puts a value in a variable, kept inside its range </summary>
        public string Assign(Variable v, object value)
        {
            string note = "";
            if (value is float || value is int)
            {
                double n = Convert.ToDouble(value), kept = Math.Max(v.Min, Math.Min(v.Max, n));
                if (kept != n) { note = kept < n ? "  (its highest)" : "  (its lowest)"; value = value is int ? (object)(int)kept : (float)kept; }
            }
            v.Set(value);
            return v.Name + " = " + Kinds.Write(v.Get()) + note;
        }

        public string Signature(Command c)
        {
            var b = new StringBuilder(c.Name);
            for (int i = 0; i < c.Parameters.Length; i++) b.Append(' ').Append(Signature(c.Parameters[i]));
            return b.ToString();
        }

        public string Signature(Parameter p)
        {
            if (!p.Optional) return p.Type == typeof(Script) ? "{ " + p.Name + " }" : "<" + p.Name + ">";
            string d = p.Default == null ? "" : p.Default is string s ? s : Kinds.Write(p.Default);
            return "[" + p.Name + (d.Length > 0 ? " = " + d : "") + "]";
        }

        /// <summary> The commands that leave variables, aliases as they are now </summary>
        public string Keep()
        {
            var b = new StringBuilder();
            foreach (var v in Variables.Values) if (v.Changed) b.Append(v.Name).Append(' ').Append(Reader.Quote(Kinds.Write(v.Get()))).Append('\n');
            foreach (var a in Aliases) b.Append("alias ").Append(a.Key).Append(" {").Append(a.Value).Append("}\n");
            return b.ToString();
        }
    }
}
