// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.GraphEditor
{
    public enum PortType { Float, Color }

    public enum NodeKind { U, V, Number, Color, Noise, Sine, Add, Multiply, Mix, Gradient, Distance, Output }

    /// <summary> What a kind of node takes and gives, and the parameters it shows when an input is not connected </summary>
    public sealed class NodeInfo
    {
        public string Title;
        public string[] Inputs;
        public PortType[] InputTypes;
        public Vector4[] Defaults;
        public PortType Output;
        public bool HasOutput = true;
        /// <summary> Gives a colour only when a colour comes in, and a number otherwise </summary>
        public bool Generic;

        static NodeInfo AnyType(NodeInfo info)
        {
            info.Generic = true;
            return info;
        }

        static NodeInfo F(string title, params (string name, PortType type, float value)[] inputs) => Make(title, PortType.Float, inputs);

        static NodeInfo Make(string title, PortType output, params (string name, PortType type, float value)[] inputs)
        {
            var info = new NodeInfo { Title = title, Output = output, Inputs = new string[inputs.Length], InputTypes = new PortType[inputs.Length], Defaults = new Vector4[inputs.Length] };
            for (int i = 0; i < inputs.Length; i++)
            {
                info.Inputs[i] = inputs[i].name;
                info.InputTypes[i] = inputs[i].type;
                info.Defaults[i] = Vector4.one * inputs[i].value;
            }
            return info;
        }

        public static readonly Dictionary<NodeKind, NodeInfo> All = new Dictionary<NodeKind, NodeInfo>
        {
            [NodeKind.U] = F("U"),
            [NodeKind.V] = F("V"),
            [NodeKind.Number] = F("Number", ("Value", PortType.Float, 0.5f)),
            [NodeKind.Color] = Make("Colour", PortType.Color, ("Colour", PortType.Color, 1f)),
            [NodeKind.Noise] = F("Noise", ("U", PortType.Float, 0f), ("V", PortType.Float, 0f), ("Scale", PortType.Float, 6f)),
            [NodeKind.Sine] = F("Sine", ("X", PortType.Float, 0f), ("Frequency", PortType.Float, 10f)),
            [NodeKind.Add] = AnyType(Make("Add", PortType.Color, ("A", PortType.Color, 0f), ("B", PortType.Color, 0f))),
            [NodeKind.Multiply] = AnyType(Make("Multiply", PortType.Color, ("A", PortType.Color, 1f), ("B", PortType.Color, 1f))),
            [NodeKind.Mix] = AnyType(Make("Mix", PortType.Color, ("A", PortType.Color, 0f), ("B", PortType.Color, 1f), ("T", PortType.Float, 0.5f))),
            [NodeKind.Gradient] = Make("Gradient", PortType.Color, ("T", PortType.Float, 0.5f), ("From", PortType.Color, 0f), ("To", PortType.Color, 1f)),
            [NodeKind.Distance] = F("Distance", ("U", PortType.Float, 0f), ("V", PortType.Float, 0f), ("Centre U", PortType.Float, 0.5f), ("Centre V", PortType.Float, 0.5f)),
            [NodeKind.Output] = new NodeInfo { Title = "Output", Inputs = new[] { "Colour" }, InputTypes = new[] { PortType.Color }, Defaults = new[] { Vector4.zero }, HasOutput = false },
        };
    }

    [Serializable]
    public sealed class Node
    {
        public int Id;
        public NodeKind Kind;
        public Vector2 Position;
        public Vector4[] Values; // the value of each input while it is not connected
        public NodeInfo Info => NodeInfo.All[Kind];
    }

    [Serializable]
    public struct Edge
    {
        public int From, To, Port;
        public Edge(int from, int to, int port)
        {
            From = from;
            To = to;
            Port = port;
        }
    }

    public enum Connection { Made, SameNode, Cycle, WrongType, NoSuchPort }

    /// <summary>
    ///     A node graph: nodes, and edges from a node's output to one input of another. Each input takes one edge, the
    ///     graph never holds a cycle, and a colour never flows into a number. Every change goes through methods that
    ///     keep those true, and an undo stack of saved states
    /// </summary>
    [Serializable]
    public sealed class Graph
    {
        public List<Node> Nodes = new List<Node>();
        public List<Edge> Edges = new List<Edge>();
        public int NextId = 1;

        public Node Find(int id) => Nodes.Find(n => n.Id == id);

        public Node Add(NodeKind kind, Vector2 position)
        {
            var info = NodeInfo.All[kind];
            var node = new Node { Id = NextId++, Kind = kind, Position = position, Values = (Vector4[])info.Defaults.Clone() };
            Nodes.Add(node);
            return node;
        }

        public void Remove(int id)
        {
            Nodes.RemoveAll(n => n.Id == id);
            Edges.RemoveAll(e => e.From == id || e.To == id);
        }

        public int? Source(int node, int port)
        {
            foreach (var e in Edges)
                if (e.To == node && e.Port == port) return e.From;
            return null;
        }

        /// <summary> Whether <paramref name="to"/> can be reached from <paramref name="from"/> by following edges </summary>
        public bool Reaches(int from, int to)
        {
            var stack = new Stack<int>();
            var seen = new HashSet<int>();
            stack.Push(from);
            while (stack.Count > 0)
            {
                int n = stack.Pop();
                if (n == to) return true;
                if (!seen.Add(n)) continue;
                foreach (var e in Edges)
                    if (e.From == n) stack.Push(e.To);
            }
            return false;
        }

        public Connection CanConnect(int from, int to, int port)
        {
            var a = Find(from);
            var b = Find(to);
            if (a == null || b == null || !a.Info.HasOutput || port < 0 || port >= b.Info.Inputs.Length) return Connection.NoSuchPort;
            if (from == to) return Connection.SameNode;
            // The new edge closes a loop if the source can already be reached from the target
            if (Reaches(to, from)) return Connection.Cycle;
            // A colour may make a generic node give colours, which may then reach a number input further on: try the
            // edge and check every edge of the graph
            var replaced = Edges.FindIndex(e => e.To == to && e.Port == port);
            var old = replaced >= 0 ? Edges[replaced] : default;
            if (replaced >= 0) Edges.RemoveAt(replaced);
            Edges.Add(new Edge(from, to, port));
            bool typed = Typed();
            Edges.RemoveAt(Edges.Count - 1);
            if (replaced >= 0) Edges.Insert(replaced, old);
            return typed ? Connection.Made : Connection.WrongType;
        }

        /// <summary> What a node gives: fixed by its kind, or for a generic node, a colour if any input brings one </summary>
        public PortType OutputType(int id)
        {
            var n = Find(id);
            if (!n.Info.Generic) return n.Info.Output;
            for (int p = 0; p < n.Info.Inputs.Length; p++)
            {
                var s = Source(id, p);
                if (s != null && n.Info.InputTypes[p] == PortType.Color && OutputType(s.Value) == PortType.Color) return PortType.Color;
            }
            return PortType.Float;
        }

        /// <summary> No colour flows into a number anywhere </summary>
        public bool Typed()
        {
            foreach (var e in Edges)
                if (Find(e.To).Info.InputTypes[e.Port] == PortType.Float && OutputType(e.From) == PortType.Color) return false;
            return true;
        }

        public Connection Connect(int from, int to, int port)
        {
            var result = CanConnect(from, to, port);
            if (result != Connection.Made) return result;
            Disconnect(to, port);
            Edges.Add(new Edge(from, to, port));
            return result;
        }

        public void Disconnect(int to, int port) => Edges.RemoveAll(e => e.To == to && e.Port == port);

        /// <summary> The nodes that feed <paramref name="target"/>, each after everything it reads: a depth-first post-order </summary>
        public List<Node> Order(int target)
        {
            var order = new List<Node>();
            var done = new HashSet<int>();
            void Visit(int id)
            {
                if (!done.Add(id)) return;
                var n = Find(id);
                for (int p = 0; p < n.Info.Inputs.Length; p++)
                {
                    var s = Source(id, p);
                    if (s != null) Visit(s.Value);
                }
                order.Add(n);
            }
            if (Find(target) != null) Visit(target);
            return order;
        }

        public Node Output => Nodes.Find(n => n.Kind == NodeKind.Output);

        // ───────────────────────────── Saving and undo ─────────────────────────────

        public string Save() => JsonUtility.ToJson(this);

        public static Graph Load(string json) => JsonUtility.FromJson<Graph>(json);

        [NonSerialized] readonly List<string> past = new List<string>();
        [NonSerialized] readonly List<string> future = new List<string>();

        /// <summary> Call before a change: the state before it goes on the undo stack </summary>
        public void Record()
        {
            past.Add(Save());
            if (past.Count > 200) past.RemoveAt(0);
            future.Clear();
        }

        public bool CanUndo => past.Count > 0;
        public bool CanRedo => future.Count > 0;

        public void Undo()
        {
            if (past.Count == 0) return;
            future.Add(Save());
            Restore(past[past.Count - 1]);
            past.RemoveAt(past.Count - 1);
        }

        public void Redo()
        {
            if (future.Count == 0) return;
            past.Add(Save());
            Restore(future[future.Count - 1]);
            future.RemoveAt(future.Count - 1);
        }

        void Restore(string json)
        {
            var g = Load(json);
            Nodes = g.Nodes;
            Edges = g.Edges;
            NextId = g.NextId;
        }
    }
}
