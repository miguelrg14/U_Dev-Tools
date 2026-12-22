// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.GraphEditor
{
    /// <summary>
    ///     A graph compiled for one target node: its nodes in order, each reading its inputs from registers (the result of
    ///     an earlier node) or constants. Evaluating a pixel is a loop over a flat array, with no lookups, so a whole
    ///     preview can be filled after every change. <see cref="Evaluate(Graph,int,float,float)"/> walks the graph
    ///     instead and is what the program is checked against
    /// </summary>
    public sealed class Program
    {
        struct Step
        {
            public NodeKind Kind;
            public int[] Registers; // per input: a register, or -1 for the constant
            public Vector4[] Constants;
        }

        readonly Step[] steps;
        readonly Vector4[] registers;
        readonly Vector4[] inputs = new Vector4[4];
        public int Length => steps.Length;

        public Program(Graph graph, int target)
        {
            var order = graph.Order(target);
            var slot = new Dictionary<int, int>();
            steps = new Step[order.Count];
            for (int i = 0; i < order.Count; i++)
            {
                var n = order[i];
                var info = n.Info;
                var step = new Step { Kind = n.Kind, Registers = new int[info.Inputs.Length], Constants = (Vector4[])n.Values.Clone() };
                for (int p = 0; p < info.Inputs.Length; p++)
                {
                    var s = graph.Source(n.Id, p);
                    step.Registers[p] = s != null ? slot[s.Value] : -1;
                }
                slot[n.Id] = i;
                steps[i] = step;
            }
            registers = new Vector4[steps.Length];
        }

        public Vector4 Run(float u, float v)
        {
            for (int i = 0; i < steps.Length; i++)
            {
                ref var s = ref steps[i];
                for (int p = 0; p < s.Registers.Length; p++) inputs[p] = s.Registers[p] >= 0 ? registers[s.Registers[p]] : s.Constants[p];
                registers[i] = Apply(s.Kind, u, v, inputs);
            }
            return steps.Length > 0 ? registers[steps.Length - 1] : Vector4.zero;
        }

        /// <summary> Fills <paramref name="pixels"/>, a square of <paramref name="size"/>, row by row from the bottom </summary>
        public void Fill(Color32[] pixels, int size)
        {
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var c = Run((x + 0.5f) / size, (y + 0.5f) / size);
                    pixels[y * size + x] = new Color(Mathf.Clamp01(c.x), Mathf.Clamp01(c.y), Mathf.Clamp01(c.z), 1f);
                }
        }

        /// <summary> The same result by walking the graph from the target, every time </summary>
        public static Vector4 Evaluate(Graph graph, int target, float u, float v)
        {
            var n = graph.Find(target);
            var inputs = new Vector4[4];
            for (int p = 0; p < n.Info.Inputs.Length; p++)
            {
                var s = graph.Source(n.Id, p);
                inputs[p] = s != null ? Evaluate(graph, s.Value, u, v) : n.Values[p];
            }
            return Apply(n.Kind, u, v, inputs);
        }

        static Vector4 Apply(NodeKind kind, float u, float v, Vector4[] input)
        {
            switch (kind)
            {
                case NodeKind.U: return Vector4.one * u;
                case NodeKind.V: return Vector4.one * v;
                case NodeKind.Number:
                case NodeKind.Color:
                case NodeKind.Output: return input[0];
                case NodeKind.Noise: return Vector4.one * ValueNoise(input[0].x * input[2].x, input[1].x * input[2].x);
                case NodeKind.Sine: return Vector4.one * (0.5f + 0.5f * Mathf.Sin(input[0].x * input[1].x));
                case NodeKind.Add: return input[0] + input[1];
                case NodeKind.Multiply: return Vector4.Scale(input[0], input[1]);
                case NodeKind.Mix: return Vector4.LerpUnclamped(input[0], input[1], input[2].x);
                case NodeKind.Gradient: return Vector4.Lerp(input[1], input[2], input[0].x);
                case NodeKind.Distance:
                    float du = input[0].x - input[2].x, dv = input[1].x - input[3].x;
                    return Vector4.one * Mathf.Sqrt(du * du + dv * dv);
                default: return Vector4.zero;
            }
        }

        /// <summary> Value noise: random values on integer points, smoothly blended, with three octaves </summary>
        public static float ValueNoise(float x, float y)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f;
            for (int o = 0; o < 3; o++)
            {
                sum += amplitude * Lattice(x, y);
                total += amplitude;
                x *= 2f;
                y *= 2f;
                amplitude *= 0.5f;
            }
            return sum / total;
        }

        static float Lattice(float x, float y)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Hash(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
        }
    }
}
