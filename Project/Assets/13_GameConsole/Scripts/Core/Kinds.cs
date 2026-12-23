// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace DevTools.GameConsole
{
    /// <summary> Commands written between braces, to be run by whoever gets them </summary>
    public readonly struct Script
    {
        public readonly string Text;
        public readonly int At;
        public Script(string text, int at = 0) { Text = text; At = at; }
        public override string ToString() => "{" + Text + "}";
    }

    /// <summary> A kind of value: what it is called, how it is read, how it is written, and which ones there are to offer </summary>
    public class Kind
    {
        public string Name;
        public Func<string, object> Read; // null when it is not one
        public Func<object, string> Write = v => Convert.ToString(v, CultureInfo.InvariantCulture);
        public Func<IEnumerable<string>> Options;
    }

    /// <summary> Turns words into values and back. A game adds its own kinds; every enum is known already </summary>
    public class Kinds
    {
        static readonly CultureInfo Plain = CultureInfo.InvariantCulture;
        static readonly (string, Color)[] Paints =
        {
            ("white", Color.white), ("black", new Color(0.08f, 0.08f, 0.1f)), ("grey", new Color(0.5f, 0.52f, 0.56f)), ("red", new Color(0.86f, 0.22f, 0.2f)), ("orange", new Color(0.95f, 0.55f, 0.16f)),
            ("yellow", new Color(0.98f, 0.82f, 0.25f)), ("green", new Color(0.34f, 0.7f, 0.34f)), ("teal", new Color(0.16f, 0.66f, 0.62f)), ("blue", new Color(0.24f, 0.48f, 0.86f)),
            ("purple", new Color(0.56f, 0.36f, 0.8f)), ("pink", new Color(0.94f, 0.5f, 0.68f)), ("brown", new Color(0.52f, 0.35f, 0.22f)),
        };

        readonly Dictionary<Type, Kind> kinds = new Dictionary<Type, Kind>();

        public Kinds()
        {
            Add<int>(new Kind { Name = "whole number", Read = s => int.TryParse(s, NumberStyles.AllowLeadingSign, Plain, out int v) ? (object)v : null });
            Add<float>(new Kind { Name = "number", Read = s => Number(s, out float v) ? (object)v : null, Write = v => Write((float)v) });
            Add<string>(new Kind { Name = "text", Read = s => s });
            Add<bool>(new Kind { Name = "on or off", Read = Truth, Write = v => (bool)v ? "on" : "off", Options = () => new[] { "on", "off" } });
            Add<Script>(new Kind { Name = "{ commands }", Read = s => new Script(s) });
            Add<Vector3>(new Kind { Name = "x,y,z", Read = Place, Write = v => { var p = (Vector3)v; return Write(p.x) + "," + Write(p.y) + "," + Write(p.z); } });
            Add<Color>(new Kind { Name = "colour", Read = Paint, Write = WritePaint, Options = () => { var names = new List<string>(); foreach (var (n, _) in Paints) names.Add(n); return names; } });
        }

        public void Add<T>(Kind kind) => kinds[typeof(T)] = kind;

        public Kind Of(Type type)
        {
            if (kinds.TryGetValue(type, out var kind)) return kind;
            if (!type.IsEnum) throw new ArgumentException("the console cannot read a " + type.Name);
            return kinds[type] = new Kind
            {
                Name = type.Name.ToLowerInvariant(),
                Read = s => { foreach (var n in Enum.GetNames(type)) if (string.Equals(n, s, StringComparison.OrdinalIgnoreCase)) return Enum.Parse(type, n); return null; },
                Write = v => v.ToString().ToLowerInvariant(),
                Options = () => { var names = Enum.GetNames(type); for (int i = 0; i < names.Length; i++) names[i] = names[i].ToLowerInvariant(); return names; },
            };
        }

        public string Write(object value) => value == null ? "" : Of(value.GetType()).Write(value);

        /// <summary> The shortest way of writing it that reads back as the same number </summary>
        public static string Write(float v)
        {
            for (int digits = 3; digits < 9; digits++)
            {
                string s = v.ToString("G" + digits, Plain);
                if (float.Parse(s, Plain) == v) return s;
            }
            return v.ToString("G9", Plain);
        }

        static bool Number(string s, out float v) => float.TryParse(s, NumberStyles.Float, Plain, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

        static object Truth(string s)
        {
            switch (s.ToLowerInvariant())
            {
                case "on": case "true": case "yes": case "1": return true;
                case "off": case "false": case "no": case "0": return false;
                default: return null;
            }
        }

        /// <summary> Three numbers, or two for a place on the ground </summary>
        static object Place(string s)
        {
            var p = s.Split(',');
            if (p.Length == 2 && Number(p[0], out float a) && Number(p[1], out float b)) return new Vector3(a, 0f, b);
            return p.Length == 3 && Number(p[0], out float x) && Number(p[1], out float y) && Number(p[2], out float z) ? (object)new Vector3(x, y, z) : null;
        }

        static object Paint(string s)
        {
            foreach (var (name, c) in Paints) if (string.Equals(name, s, StringComparison.OrdinalIgnoreCase)) return c;
            return s.Length == 7 && s[0] == '#' && int.TryParse(s.Substring(1), NumberStyles.AllowHexSpecifier, Plain, out int v) ? (object)(Color)new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255) : null;
        }

        static string WritePaint(object value)
        {
            var c = (Color)value;
            foreach (var (name, p) in Paints) if (p == c) return name;
            Color32 b = c;
            return "#" + b.r.ToString("x2") + b.g.ToString("x2") + b.b.ToString("x2");
        }
    }
}
