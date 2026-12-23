// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.GameConsole
{
    /// <summary> Builds the meshes of the yard out of rounded boxes and turned profiles. Alpha 1 takes the colour of the thing, alpha 0 keeps its own </summary>
    public class Shapes
    {
        readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();

        public Mesh Mesh(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public Shapes Box(Vector3 centre, Vector3 size, float round, Color color, int steps = 1)
        {
            Vector3 half = size * 0.5f, inner = half - Vector3.one * round;
            int n = steps + 1;
            for (int face = 0; face < 6; face++)
            {
                int a = face / 2, u = (a + 1) % 3, v = (a + 2) % 3;
                float side = face % 2 == 0 ? 1f : -1f;
                int start = points.Count, row = n * 2;
                for (int i = 0; i < row; i++)
                    for (int j = 0; j < row; j++)
                    {
                        Vector3 p = default;
                        p[a] = half[a] * side; p[u] = Along(i, n, half[u], round); p[v] = Along(j, n, half[v], round);
                        var core = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                        var normal = (p - core).normalized;
                        points.Add(centre + core + normal * round); normals.Add(normal); colors.Add(color);
                    }
                for (int i = 0; i + 1 < row; i++)
                    for (int j = 0; j + 1 < row; j++) Quad(start + i * row + j, start + (i + 1) * row + j, start + (i + 1) * row + j + 1, start + i * row + j + 1, side < 0f);
            }
            return this;
        }

        static float Along(int i, int n, float half, float round) => i < n ? -half + round * i / (n - 1) : half - round * (n * 2 - 1 - i) / (n - 1);

        void Quad(int a, int b, int c, int d, bool turned)
        {
            if (turned) { triangles.Add(a); triangles.Add(d); triangles.Add(c); triangles.Add(a); triangles.Add(c); triangles.Add(b); }
            else { triangles.Add(a); triangles.Add(b); triangles.Add(c); triangles.Add(a); triangles.Add(c); triangles.Add(d); }
        }

        public Shapes Ball(Vector3 centre, Vector3 radius, Color color, int across = 18, Func<int, int, Color> paint = null)
        {
            int down = across / 2, start = points.Count;
            for (int i = 0; i <= down; i++)
                for (int j = 0; j <= across; j++)
                {
                    float up = Mathf.PI * i / down, round = Mathf.PI * 2f * j / across;
                    var n = new Vector3(Mathf.Sin(up) * Mathf.Cos(round), Mathf.Cos(up), Mathf.Sin(up) * Mathf.Sin(round));
                    points.Add(centre + Vector3.Scale(n, radius)); normals.Add(new Vector3(n.x / radius.x, n.y / radius.y, n.z / radius.z).normalized);
                    colors.Add(paint != null ? paint(i, j) : color);
                }
            for (int i = 0; i < down; i++) for (int j = 0; j < across; j++) { int k = start + i * (across + 1) + j; Quad(k, k + 1, k + across + 2, k + across + 1, false); }
            return this;
        }

        /// <summary> Turns a profile (radius, height) round the y axis. Each stretch is flat, so edges stay sharp </summary>
        public Shapes Turn(Vector2[] profile, Color[] paints, int across = 20)
        {
            for (int s = 0; s + 1 < profile.Length; s++)
            {
                Vector2 a = profile[s], b = profile[s + 1], d = (b - a).normalized;
                int start = points.Count;
                for (int j = 0; j <= across; j++)
                {
                    float t = Mathf.PI * 2f * j / across;
                    var way = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t));
                    var n = way * d.y - Vector3.up * d.x;
                    points.Add(way * a.x + Vector3.up * a.y); points.Add(way * b.x + Vector3.up * b.y);
                    normals.Add(n); normals.Add(n); colors.Add(paints[s % paints.Length]); colors.Add(paints[s % paints.Length]);
                }
                for (int j = 0; j < across; j++) { int k = start + j * 2; Quad(k, k + 1, k + 3, k + 2, false); }
            }
            return this;
        }
    }
}
