// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.LevelBrush
{
    /// <summary> Low-poly meshes built in code, with flat faces: every triangle has its own vertices and normal </summary>
    public static class Shapes
    {
        sealed class Builder
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Color> c = new List<Color>();

            public void Triangle(Vector3 a, Vector3 b, Vector3 d, Color color)
            {
                var normal = Vector3.Cross(b - a, d - a).normalized;
                v.Add(a); v.Add(b); v.Add(d);
                for (int i = 0; i < 3; i++)
                {
                    n.Add(normal);
                    c.Add(color);
                }
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetColors(c);
                var index = new int[v.Count];
                for (int i = 0; i < index.Length; i++) index[i] = i;
                mesh.SetTriangles(index, 0);
                mesh.RecalculateBounds();
                return mesh;
            }

            /// <summary> A ring-to-ring band, or a cone when the top radius is zero </summary>
            public void Band(float y0, float r0, float y1, float r1, int sides, Color color, float twist = 0f)
            {
                for (int s = 0; s < sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides, b = (s + 1) * Mathf.PI * 2f / sides;
                    Vector3 P(float angle, float r, float y) => new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r);
                    var p0 = P(a, r0, y0);
                    var p1 = P(b, r0, y0);
                    var q0 = P(a + twist, r1, y1);
                    var q1 = P(b + twist, r1, y1);
                    Triangle(p0, q0, p1, color);
                    if (r1 > 0f) Triangle(p1, q0, q1, color);
                }
            }
        }

        public static Mesh Tree()
        {
            var b = new Builder();
            var trunk = new Color(0.42f, 0.3f, 0.2f);
            b.Band(-0.2f, 0.22f, 1.2f, 0.16f, 6, trunk);
            var leaves = new Color(0.25f, 0.5f, 0.27f);
            b.Band(1f, 1.3f, 3f, 0f, 7, leaves);
            b.Band(2.1f, 1f, 3.9f, 0f, 7, leaves * 1.1f, 0.4f);
            b.Band(3.1f, 0.7f, 4.7f, 0f, 7, leaves * 1.2f, 0.8f);
            return b.Build("Tree");
        }

        public static Mesh Rock()
        {
            var b = new Builder();
            var grey = new Color(0.55f, 0.53f, 0.5f);
            // A squashed, lumpy octahedron cut once: eight faces made of four triangles each
            var random = new System.Random(3);
            Vector3 J(Vector3 p) => p + new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 0.25f;
            var top = J(new Vector3(0f, 0.9f, 0f));
            var bottom = new Vector3(0f, -0.3f, 0f);
            var ring = new Vector3[6];
            for (int i = 0; i < 6; i++) ring[i] = J(new Vector3(Mathf.Cos(i * Mathf.PI / 3f) * 0.9f, 0.25f, Mathf.Sin(i * Mathf.PI / 3f) * 0.8f));
            for (int i = 0; i < 6; i++)
            {
                var a = ring[i];
                var d = ring[(i + 1) % 6];
                b.Triangle(a, top, d, grey * (0.9f + 0.05f * (i % 3)));
                b.Triangle(d, bottom, a, grey * 0.8f);
            }
            return b.Build("Rock");
        }

        public static Mesh Bush()
        {
            var b = new Builder();
            var green = new Color(0.36f, 0.58f, 0.25f);
            b.Band(-0.1f, 0.45f, 0.45f, 0.7f, 6, green * 0.9f);
            b.Band(0.45f, 0.7f, 0.85f, 0.45f, 6, green, 0.3f);
            b.Band(0.85f, 0.45f, 1f, 0f, 6, green * 1.1f, 0.6f);
            return b.Build("Bush");
        }

        /// <summary> The ground as one mesh, coloured by height and slope, and tinted red where <paramref name="forbidden"/> says so </summary>
        public static void Ground(Heightfield g, Mesh mesh, System.Func<Vector3, bool> forbidden = null)
        {
            int r = g.Resolution;
            float step = g.Size / (r - 1), half = g.Size * 0.5f;
            var v = new Vector3[r * r];
            var n = new Vector3[r * r];
            var c = new Color[r * r];
            for (int z = 0; z < r; z++)
                for (int x = 0; x < r; x++)
                {
                    int i = z * r + x;
                    float wx = x * step - half, wz = z * step - half;
                    v[i] = new Vector3(wx, g.Sample(x, z), wz);
                    n[i] = g.Normal(wx, wz);
                    float slope = Vector3.Angle(Vector3.up, n[i]);
                    var grass = Color.Lerp(new Color(0.27f, 0.42f, 0.18f), new Color(0.5f, 0.5f, 0.3f), Mathf.InverseLerp(3f, 11f, v[i].y));
                    var color = Color.Lerp(grass, new Color(0.48f, 0.45f, 0.42f), Mathf.InverseLerp(28f, 40f, slope));
                    if (forbidden != null && forbidden(v[i])) color = Color.Lerp(color, new Color(0.8f, 0.3f, 0.26f), 0.4f);
                    c[i] = color;
                }
            var t = new int[(r - 1) * (r - 1) * 6];
            int k = 0;
            for (int z = 0; z < r - 1; z++)
                for (int x = 0; x < r - 1; x++)
                {
                    int i = z * r + x;
                    t[k++] = i; t[k++] = i + r; t[k++] = i + 1;
                    t[k++] = i + 1; t[k++] = i + r; t[k++] = i + r + 1;
                }
            mesh.Clear();
            mesh.vertices = v;
            mesh.normals = n;
            mesh.colors = c;
            mesh.triangles = t;
            mesh.RecalculateBounds();
        }
    }
}
