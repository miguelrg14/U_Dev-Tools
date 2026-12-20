// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.VisualDebug
{
    /// <summary>
    ///     Andrew's monotone chain, with <see cref="Draw"/> calls left in. They cost nothing worth noticing when no
    ///     one records, and under a recorder each push and pop becomes a frame to step through
    /// </summary>
    public static class ConvexHull
    {
        public static readonly Color PointColor = new Color(0.6f, 0.65f, 0.75f);
        public static readonly Color ChainColor = new Color(0.35f, 0.8f, 1f);
        public static readonly Color CandidateColor = new Color(1f, 0.85f, 0.3f);
        public static readonly Color PopColor = new Color(1f, 0.35f, 0.35f);
        public static readonly Color DoneColor = new Color(0.45f, 0.9f, 0.5f);

        public struct Stats
        {
            public int Pushes, Pops;
        }

        /// <summary> Cross product of (a→b) and (a→c): positive for a left turn </summary>
        public static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        /// <summary> Hull in counter-clockwise order, without collinear points </summary>
        public static List<Vector2> Build(IReadOnlyList<Vector2> input, out Stats stats)
        {
            stats = default;
            var points = new List<Vector2>(input);
            points.Sort((p, q) => p.x != q.x ? p.x.CompareTo(q.x) : p.y.CompareTo(q.y));

            Draw.Step("Sort the points by x");
            Draw.Persist = true;
            foreach (var p in points) Draw.Point(p, PointColor, 0.07f);
            Draw.Persist = false;
            if (points.Count < 3) return points;

            var lower = Chain(points, "lower", ref stats);
            Draw.Persist = true;
            DrawChain(lower, DoneColor, 0.03f);
            Draw.Persist = false;
            var reversed = new List<Vector2>(points);
            reversed.Reverse();
            var upper = Chain(reversed, "upper", ref stats);

            // Each chain ends where the other starts
            lower.RemoveAt(lower.Count - 1);
            upper.RemoveAt(upper.Count - 1);
            lower.AddRange(upper);

            Draw.Step($"Done: {lower.Count} of {points.Count} points on the hull");
            for (int i = 0; i < lower.Count; i++) Draw.Line(lower[i], lower[(i + 1) % lower.Count], DoneColor, 0.05f);
            foreach (var p in lower) Draw.Point(p, DoneColor, 0.11f);
            return lower;
        }

        static List<Vector2> Chain(List<Vector2> points, string name, ref Stats stats)
        {
            var chain = new List<Vector2>();
            foreach (var p in points)
            {
                // A chain that does not turn left at its end point gets that point removed
                while (chain.Count >= 2 && Cross(chain[chain.Count - 2], chain[chain.Count - 1], p) <= 0f)
                {
                    Draw.Step($"{Capital(name)} chain: right turn at the last point, pop it");
                    DrawChain(chain, ChainColor, 0.03f);
                    Draw.Line(chain[chain.Count - 2], chain[chain.Count - 1], PopColor, 0.05f);
                    Draw.Line(chain[chain.Count - 1], p, PopColor, 0.05f);
                    Draw.Point(chain[chain.Count - 1], PopColor, 0.13f);
                    Draw.Point(p, CandidateColor, 0.11f);
                    chain.RemoveAt(chain.Count - 1);
                    stats.Pops++;
                }
                chain.Add(p);
                stats.Pushes++;
                Draw.Step($"{Capital(name)} chain: push ({p.x:0.0}, {p.y:0.0})");
                DrawChain(chain, ChainColor, 0.03f);
                Draw.Point(p, CandidateColor, 0.11f);
                if (chain.Count >= 2) Draw.Arrow(chain[chain.Count - 2], p, CandidateColor, 0.04f);
            }
            return chain;
        }

        static void DrawChain(List<Vector2> chain, Color color, float width)
        {
            for (int i = 1; i < chain.Count; i++) Draw.Line(chain[i - 1], chain[i], color, width);
        }

        static string Capital(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
