// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Text;

namespace DevTools.GameConsole
{
    /// <summary> The commands any game wants: help, and what to do with variables and with the log </summary>
    public class Basics
    {
        readonly Registry registry;
        readonly Log log;
        public string Filter = "";

        public Basics(Registry registry, Log log)
        {
            this.registry = registry; this.log = log;
            registry.Kinds.Add<Variable>(new Kind
            {
                Name = "variable",
                Read = s => registry.Variables.TryGetValue(s, out var v) ? v : null,
                Write = v => ((Variable)v).Name,
                Options = () => registry.Variables.Keys,
            });
            registry.Kinds.Add<Command>(new Kind
            {
                Name = "command",
                Read = s => registry.Commands.TryGetValue(s, out var c) ? c[0] : null,
                Write = c => ((Command)c).Name,
                Options = () => registry.Commands.Keys,
            });
            registry.Add(this);
        }

        [Command("help", "What there is, or how to use one command")]
        string Help(Command command = null)
        {
            var b = new StringBuilder();
            if (command == null)
            {
                foreach (var list in registry.Commands.Values) b.Append(list[0].Name).Append("  ·  ").Append(list[0].About).Append('\n');
                b.Append("Variables: ").Append(string.Join(", ", registry.Variables.Keys));
                return b.ToString();
            }
            foreach (var c in registry.Commands[command.Name])
            {
                b.Append(registry.Signature(c)).Append('\n').Append("    ").Append(c.About).Append('\n');
                foreach (var p in c.Parameters)
                {
                    var kind = registry.Kinds.Of(p.Type);
                    b.Append("    ").Append(p.Name).Append(": ").Append(kind.Name);
                    if (p.Type.IsEnum) b.Append(" (").Append(string.Join(", ", kind.Options())).Append(')');
                    b.Append('\n');
                }
            }
            return b.ToString().TrimEnd('\n');
        }

        [Command("echo", "Writes something")] string Echo(string text) => text;
        [Command("warn", "Writes a warning")] void Warn(string text) => log.Write(text, Level.Warning);
        [Command("clear", "Empties the log")] void Clear() => log.Clear();
        [Command("filter", "Shows only the lines that hold some text. Alone, shows all")] void Only(string text = "") => Filter = text;
        [Command("toggle", "Turns a variable on or off")]
        string Toggle(Variable variable)
        {
            if (variable.Type != typeof(bool)) throw new InvalidOperationException(variable.Name + " is not on or off");
            return registry.Assign(variable, !(bool)variable.Get());
        }

        [Command("reset", "Leaves a variable as it was at the start. Alone, all of them")]
        void Reset(Variable variable = null)
        {
            foreach (var v in registry.Variables.Values) if (variable == null || v == variable) v.Set(v.Default);
        }

        [Command("config", "The lines that leave variables and aliases as they are now")]
        string Config() { string s = registry.Keep(); return s.Length > 0 ? s : "// nothing has changed"; }
    }
}
