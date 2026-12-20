// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.VectorGraphics
{
    /// <summary> Geometry on outlines: exact distance to a quadratic, exact area, and scanline winding </summary>
    public static class Outline
    {
        /// <summary>
        ///     Closest distance from p to a segment. For a curve B(t) = P0 + 2t·a + t²·b the closest point satisfies
        ///     (B − p)·B′ = 0, a cubic in t; its real roots in [0, 1] and the two ends are the candidates
        /// </summary>
        public static float Distance(Vector2 p, in Segment s)
        {
            if (s.IsLine) return LineDistance(p, s.P0, s.P2);
            Vector2 a = s.P1 - s.P0, b = s.P2 - 2f * s.P1 + s.P0, m = s.P0 - p;
            float bb = Vector2.Dot(b, b);
            if (bb < 1e-12f) return LineDistance(p, s.P0, s.P2); // control point on the chord's middle: a straight line
            // bb t³ + 3 ab t² + (2 aa + bm) t + am = 0
            float best = Mathf.Min((s.P0 - p).sqrMagnitude, (s.P2 - p).sqrMagnitude);
            Span<float> roots = stackalloc float[3];
            int n = SolveCubic(bb, 3f * Vector2.Dot(a, b), 2f * Vector2.Dot(a, a) + Vector2.Dot(b, m), Vector2.Dot(a, m), roots);
            for (int i = 0; i < n; i++)
            {
                float t = roots[i];
                if (t <= 0f || t >= 1f) continue;
                best = Mathf.Min(best, (s.Evaluate(t) - p).sqrMagnitude);
            }
            return Mathf.Sqrt(best);
        }

        static float LineDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-12f, ab.sqrMagnitude));
            return (a + ab * t - p).magnitude;
        }

        /// <summary> Real roots of a t³ + b t² + c t + d (a ≠ 0), polished with two Newton steps </summary>
        public static int SolveCubic(float a, float b, float c, float d, Span<float> roots)
        {
            double A = b / (double)a, B = c / (double)a, C = d / (double)a;
            double q = (3 * B - A * A) / 9, r = (9 * A * B - 27 * C - 2 * A * A * A) / 54;
            double disc = q * q * q + r * r;
            int n;
            if (disc > 0)
            {
                double s = Math.Sqrt(disc);
                double u = Math.Sign(r + s) * Math.Pow(Math.Abs(r + s), 1.0 / 3), v = Math.Sign(r - s) * Math.Pow(Math.Abs(r - s), 1.0 / 3);
                roots[0] = (float)(u + v - A / 3);
                n = 1;
            }
            else
            {
                double theta = q < 0 ? Math.Acos(Math.Max(-1, Math.Min(1, r / Math.Sqrt(-q * q * q)))) : 0;
                double m = 2 * Math.Sqrt(Math.Max(0, -q));
                roots[0] = (float)(m * Math.Cos(theta / 3) - A / 3);
                roots[1] = (float)(m * Math.Cos((theta + 2 * Math.PI) / 3) - A / 3);
                roots[2] = (float)(m * Math.Cos((theta + 4 * Math.PI) / 3) - A / 3);
                n = 3;
            }
            for (int i = 0; i < n; i++)
            {
                double t = roots[i];
                for (int k = 0; k < 2; k++)
                {
                    double f = ((a * t + b) * t + c) * t + d, df = (3 * a * t + 2 * b) * t + c;
                    if (Math.Abs(df) > 1e-12) t -= f / df;
                }
                roots[i] = (float)t;
            }
            return n;
        }

        /// <summary>
        ///     Signed area of the closed outline: the shoelace term of each chord plus, for a curve, two thirds of
        ///     the triangle P0 P1 P2 (the area between a parabola and its chord)
        /// </summary>
        public static float SignedArea(Glyph glyph)
        {
            double area = 0;
            foreach (var s in glyph.Segments)
            {
                area += (s.P0.x * (double)s.P2.y - s.P2.x * (double)s.P0.y) * 0.5;
                if (!s.IsLine)
                {
                    Vector2 u = s.P1 - s.P0, v = s.P2 - s.P0;
                    area += (2.0 / 3.0) * (u.x * (double)v.y - u.y * (double)v.x) * 0.5;
                }
            }
            return (float)area;
        }

        /// <summary> Straight edges approximating the outline, each curve split into <paramref name="steps"/> pieces </summary>
        public static List<(Vector2 a, Vector2 b)> Flatten(Glyph glyph, int steps = 12)
        {
            var edges = new List<(Vector2, Vector2)>();
            foreach (var s in glyph.Segments)
            {
                if (s.IsLine)
                {
                    edges.Add((s.P0, s.P2));
                    continue;
                }
                Vector2 previous = s.P0;
                for (int i = 1; i <= steps; i++)
                {
                    Vector2 next = s.Evaluate(i / (float)steps);
                    edges.Add((previous, next));
                    previous = next;
                }
            }
            return edges;
        }

        /// <summary>
        ///     Where the horizontal line at y crosses the outline, sorted by x, each with +1 or −1 for the edge's
        ///     direction. An edge counts if y0 ≤ y &lt; y1 (or the other way up), so a vertex is never counted twice
        /// </summary>
        public static void Crossings(List<(Vector2 a, Vector2 b)> edges, float y, List<(float x, int dir)> into)
        {
            into.Clear();
            foreach (var (a, b) in edges)
            {
                if (a.y <= y && b.y > y || b.y <= y && a.y > y)
                {
                    float t = (y - a.y) / (b.y - a.y);
                    into.Add((a.x + (b.x - a.x) * t, b.y > a.y ? 1 : -1));
                }
            }
            into.Sort((p, q) => p.x.CompareTo(q.x));
        }

        /// <summary> Nonzero winding at x along a row whose crossings are known </summary>
        public static int Winding(List<(float x, int dir)> crossings, float x)
        {
            int w = 0;
            foreach (var (cx, dir) in crossings)
            {
                if (cx > x) break;
                w += dir;
            }
            return w;
        }
    }
}
