// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using DevTools.Shared;

namespace DevTools.Rewind
{
    /// <summary> A painter of flat shapes, back to front, in one mesh </summary>
    public class Paint : IDisposable
    {
        readonly Mesh mesh = new Mesh { name = "Market", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<Color> colours = new List<Color>();
        readonly List<int> triangles = new List<int>();
        static readonly Vector2[] Around = Make(24);
        static Vector2[] Make(int n) { var a = new Vector2[n]; for (int i = 0; i < n; i++) a[i] = new Vector2(Mathf.Cos(i * Mathf.PI * 2f / n), Mathf.Sin(i * Mathf.PI * 2f / n)); return a; }

        Material own;
        readonly int layer;
        /// <param name="layer"> Lower is drawn first </param>
        public Paint(int layer = 0) => this.layer = layer;

        public void Clear() { points.Clear(); colours.Clear(); triangles.Clear(); }

        int Point(float x, float y, Color c) { points.Add(new Vector3(x, y, 0f)); colours.Add(QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c); return points.Count - 1; }

        void Fan(int from) { for (int i = from + 2; i < points.Count; i++) { triangles.Add(from); triangles.Add(i - 1); triangles.Add(i); } }

        public void Oval(float x, float y, float rx, float ry, Color c)
        {
            int from = points.Count;
            foreach (var a in Around) Point(x + a.x * rx, y + a.y * ry, c);
            Fan(from);
        }

        public void Disc(float x, float y, float r, Color c) => Oval(x, y, r, r, c);

        public void Triangle(float ax, float ay, float bx, float by, float cx, float cy, Color c)
        {
            int from = points.Count;
            Point(ax, ay, c); Point(bx, by, c); Point(cx, cy, c);
            Fan(from);
        }

        public void Quad(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy, Color c)
        {
            int from = points.Count;
            Point(ax, ay, c); Point(bx, by, c); Point(cx, cy, c); Point(dx, dy, c);
            Fan(from);
        }

        public void Box(float x, float y, float w, float h, Color c, float round = 0f)
        {
            if (round <= 0f) { Quad(x, y, x + w, y, x + w, y + h, x, y + h, c); return; }
            round = Mathf.Min(round, Mathf.Min(w, h) * 0.5f);
            int from = points.Count;
            for (int corner = 0; corner < 4; corner++)
            {
                float cx = corner == 0 || corner == 3 ? x + w - round : x + round, cy = corner < 2 ? y + h - round : y + round;
                for (int i = 0; i <= 6; i++) { var a = Around[(corner * 6 + i) % 24]; Point(cx + a.x * round, cy + a.y * round, c); }
            }
            Fan(from);
        }

        public void Line(float ax, float ay, float bx, float by, float wide, Color c)
        {
            float dx = bx - ax, dy = by - ay, l = Mathf.Sqrt(dx * dx + dy * dy);
            if (l < 1e-5f) return;
            float sx = -dy / l * wide * 0.5f, sy = dx / l * wide * 0.5f;
            Quad(ax - sx, ay - sy, bx - sx, by - sy, bx + sx, by + sy, ax + sx, ay + sy, c);
        }

        public void Dashed(float ax, float ay, float bx, float by, float wide, Color c, float dash, float slide)
        {
            float dx = bx - ax, dy = by - ay, l = Mathf.Sqrt(dx * dx + dy * dy);
            if (l < 1e-4f) return;
            dx /= l; dy /= l;
            for (float s = slide % (dash * 2f) - dash * 2f; s < l; s += dash * 2f)
            {
                float from = Mathf.Max(0f, s), to = Mathf.Min(l, s + dash);
                if (to > from) Line(ax + dx * from, ay + dy * from, ax + dx * to, ay + dy * to, wide, c);
            }
        }

        public void Ring(float x, float y, float r, float wide, Color c)
        {
            for (int i = 0; i < 24; i++)
            {
                Vector2 a = Around[i], b = Around[(i + 1) % 24];
                float o = r + wide * 0.5f, n = r - wide * 0.5f;
                Quad(x + a.x * n, y + a.y * n, x + a.x * o, y + a.y * o, x + b.x * o, y + b.y * o, x + b.x * n, y + b.y * n, c);
            }
        }

        public void Render()
        {
            Upload();
            Draw();
        }

        public void Upload()
        {
            mesh.Clear();
            mesh.SetVertices(points); mesh.SetColors(colours); mesh.SetTriangles(triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
        }

        /// <summary> Draws what was last uploaded: what does not move is uploaded once </summary>
        public void Draw()
        {
            if (own == null)
            {
                if (ShapeBatch.Material == null) return;
                own = new Material(ShapeBatch.Material) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3000 + layer };
            }
            Graphics.RenderMesh(new RenderParams(own) { shadowCastingMode = ShadowCastingMode.Off }, mesh, 0, Matrix4x4.identity);
        }

        public void Dispose()
        {
            foreach (var o in new UnityEngine.Object[] { mesh, own })
                if (o != null) { if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }
        }
    }

    /// <summary> Draws the market as the objects stand, whether they are playing or have been put back </summary>
    public static class MarketView
    {
        static Color Rgb(int hex, float a = 1f) => new Color((hex >> 16 & 255) / 255f, (hex >> 8 & 255) / 255f, (hex & 255) / 255f, a);

        static readonly Color Shade = new Color(0.16f, 0.1f, 0.08f, 0.22f), Ink = Rgb(0x2b2330), Skin = Rgb(0xf2c9a0), Coin = Rgb(0xffcf4a), Wood = Rgb(0x9a6a44), Dark = Rgb(0x6d4730);
        public static readonly Color[] Coats = Array.ConvertAll(new[] { 0xe4675c, 0x58a6a0, 0xe59a45, 0x8b78c9, 0x78a857, 0xd9719b, 0x5f8fd0, 0xc9a13b, 0xb5705a, 0x4fb0c6, 0xa4699f, 0x8a9a4f, 0xd98662, 0x6c7fb8, 0x5aa876, 0xc85d78 }, h => Rgb(h));
        static readonly Color[] Awnings = { Rgb(0xd9783f), Rgb(0xc9484a), Rgb(0x3f7fb5), Rgb(0xa55aa0), Rgb(0xd7a92f) };
        static readonly Color[] Hair = { Rgb(0x4a2f22), Rgb(0x2b2330), Rgb(0xb4672f), Rgb(0xdcae5a), Rgb(0x8d8a90) };

        public static Color Of(Walker w, int index) => w is Thief ? Rgb(0x55456e) : w is Guard g ? (g.Name == "Bruno" ? Rgb(0x3567b0) : Rgb(0x2a8f9e)) : Coats[index % Coats.Length];

        static float Noise(int i, int k) { uint h = (uint)(i * 374761393 + k * 668265263); h = (h ^ h >> 13) * 1274126177u; return (h >> 8 & 0xffff) / 65535f; }

        public static void Ground(Paint p)
        {
            p.Box(-14.7f, -8.7f, 29.4f, 17.4f, Rgb(0x6f9a5a), 0.8f);
            for (int i = 0; i < 130; i++)
            {
                float x = Noise(i, 1) * 29f - 14.5f, y = Noise(i, 2) * 17f - 8.5f;
                p.Disc(x, y, 0.08f + Noise(i, 3) * 0.16f, Rgb(Noise(i, 4) > 0.5f ? 0x82ad66 : 0x5f8a4e));
            }
            p.Box(-14f, -8f, 28f, 16f, Rgb(0xd9c29a), 0.6f);
            for (int i = 0; i < 620; i++)
            {
                float x = Noise(i, 5) * 27.2f - 13.6f, y = Noise(i, 6) * 15.2f - 7.6f;
                p.Oval(x, y, 0.16f + Noise(i, 7) * 0.14f, 0.11f + Noise(i, 8) * 0.08f, Rgb(Noise(i, 9) > 0.55f ? 0xe3cfa9 : 0xceb58c));
            }
            foreach (var (x, y, w, h) in new[] { (-14.7f, 0.5f, 1.1f, 1.8f), (13.6f, 0.9f, 1.1f, 1.8f), (-0.3f, -8.7f, 1.8f, 1.1f) })
            {
                p.Box(x, y, w, h, Rgb(0xb48f66), 0.2f);
                p.Box(x + 0.15f, y + 0.15f, w - 0.3f, h - 0.3f, Rgb(0xcaa87c), 0.15f);
            }
            // the thief's corner and the lock-up
            var hide = Market.Hideout;
            for (int i = 0; i < 9; i++) p.Disc(hide.X - 0.6f + Noise(i, 11) * 1.4f, hide.Y - 0.75f + Noise(i, 12) * 0.9f, 0.32f + Noise(i, 13) * 0.2f, Rgb(Noise(i, 14) > 0.5f ? 0x47683f : 0x537a48));
            var jail = Market.Jail;
            p.Box(jail.X - 0.8f, jail.Y - 0.75f, 1.6f, 1.5f, Rgb(0x8d8890), 0.15f);
            p.Box(jail.X - 0.65f, jail.Y - 0.6f, 1.3f, 1.2f, Rgb(0x57525e), 0.1f);
        }

        public static void Walls(Paint p, float time)
        {
            int n = 0;
            foreach (var w in Market.Walls)
            {
                n++;
                if (w.Look != 3) p.Box(w.X + 0.12f, w.Y - 0.22f, w.W, w.H, Shade, 0.2f);
                switch (w.Look)
                {
                    case 0: // hedge
                        p.Box(w.X, w.Y, w.W, w.H, Rgb(0x3f6b3a), 0.22f);
                        int leaves = (int)(w.W * w.H * 16f);
                        for (int i = 0; i < leaves; i++)
                        {
                            float x = w.X + 0.14f + Noise(i, 20 + n) * (w.W - 0.28f), y = w.Y + 0.14f + Noise(i, 30 + n) * (w.H - 0.28f);
                            p.Disc(x, y, 0.13f, Rgb(Noise(i, 40) > 0.5f ? 0x578c48 : 0x4a7c40));
                            if (i % 9 == 0) p.Disc(x + 0.03f, y + 0.03f, 0.05f, Rgb(0xf3e6e0));
                        }
                        break;
                    case 1: // stone
                        p.Box(w.X, w.Y, w.W, w.H, Rgb(0x8f8a86), 0.1f);
                        for (float x = w.X + 0.03f; x < w.X + w.W - 0.1f; x += 0.6f)
                            p.Box(x, w.Y + 0.05f, Mathf.Min(0.54f, w.X + w.W - x - 0.03f), w.H - 0.1f, Rgb(((int)(x * 10f) & 1) == 0 ? 0xbab3aa : 0xa9a39c), 0.09f);
                        break;
                    case 2: // fence
                        p.Box(w.X + w.W * 0.36f, w.Y, w.W * 0.28f, w.H, Dark);
                        for (float y = w.Y; y < w.Y + w.H - 0.2f; y += 0.55f) p.Box(w.X, y + 0.05f, w.W, 0.34f, Wood, 0.1f);
                        break;
                    case 3: // fountain
                        float cx = w.X + w.W * 0.5f, cy = w.Y + w.H * 0.5f;
                        p.Oval(cx + 0.12f, cy - 0.2f, 1.14f, 1.14f, Shade);
                        p.Disc(cx, cy, 1.1f, Rgb(0xc3bcb4));
                        p.Disc(cx, cy, 0.88f, Rgb(0x5fb3cf));
                        for (int i = 0; i < 3; i++) { float t = (time * 0.5f + i / 3f) % 1f; p.Ring(cx, cy, 0.2f + t * 0.65f, 0.05f, new Color(1f, 1f, 1f, 0.55f * (1f - t))); }
                        p.Disc(cx, cy, 0.26f, Rgb(0xd8d2ca));
                        p.Disc(cx, cy + 0.03f, 0.13f, Rgb(0xbfe8f2));
                        break;
                    default: // shed
                        p.Box(w.X, w.Y, w.W, w.H, Rgb(0x8c4a3c), 0.12f);
                        p.Box(w.X, w.Y + w.H * 0.5f, w.W, w.H * 0.5f, Rgb(0xa85a47), 0.12f);
                        for (float x = w.X + 0.35f; x < w.X + w.W; x += 0.4f) p.Line(x, w.Y + 0.05f, x, w.Y + w.H - 0.05f, 0.05f, new Color(0f, 0f, 0f, 0.18f));
                        p.Line(w.X, w.Y + w.H * 0.5f, w.X + w.W, w.Y + w.H * 0.5f, 0.12f, Rgb(0x6e372d));
                        break;
                }
            }
        }

        public static void Stalls(Paint p, Market m)
        {
            for (int k = 0; k < m.Stalls.Length; k++)
            {
                var s = m.Stalls[k];
                float x = s.X, y = s.Y, back = -s.Front;
                p.Box(x - 1.45f, y - 0.62f, 3.1f, 1.45f, Shade, 0.2f);
                p.Box(x - 1.55f, y - 0.42f, 3.1f, 1.05f, Wood, 0.14f);
                p.Box(x - 1.47f, y - 0.32f, 2.94f, 0.85f, Rgb(0xc99a68), 0.1f);
                for (int i = 0; i < 14; i++)
                {
                    float gx = x - 1.22f + i % 7 * 0.34f, gy = y - 0.1f + i / 7 * 0.34f + (i % 2) * 0.03f;
                    switch (k)
                    {
                        case 0: p.Oval(gx, gy, 0.17f, 0.11f, Rgb(0xb9732f)); p.Line(gx - 0.06f, gy - 0.03f, gx + 0.05f, gy + 0.05f, 0.03f, Rgb(0xf0c988)); break;
                        case 1: p.Disc(gx, gy, 0.13f, Rgb(i % 3 == 0 ? 0x8fbb45 : 0xd8433f)); p.Disc(gx - 0.04f, gy + 0.04f, 0.035f, new Color(1f, 1f, 1f, 0.7f)); break;
                        case 2: p.Oval(gx, gy, 0.16f, 0.08f, Rgb(0x8fb7cf)); p.Triangle(gx + 0.12f, gy, gx + 0.23f, gy + 0.09f, gx + 0.23f, gy - 0.09f, Rgb(0x6d98b6)); p.Disc(gx - 0.08f, gy + 0.01f, 0.022f, Ink); break;
                        case 3: var bloom = i % 4 == 0 ? Rgb(0xf4f0e6) : i % 4 == 1 ? Rgb(0xe86a9a) : i % 4 == 2 ? Rgb(0xf2b53a) : Rgb(0x9a6fd0); p.Disc(gx, gy - 0.04f, 0.09f, Rgb(0x4f8a45)); for (int q = 0; q < 5; q++) p.Disc(gx + Mathf.Cos(q * 1.257f) * 0.08f, gy + 0.03f + Mathf.Sin(q * 1.257f) * 0.08f, 0.06f, bloom); p.Disc(gx, gy + 0.03f, 0.04f, Coin); break;
                        default: p.Triangle(gx - 0.14f, gy - 0.08f, gx + 0.15f, gy - 0.08f, gx + 0.09f, gy + 0.13f, Rgb(0xf5c945)); p.Disc(gx + 0.02f, gy - 0.01f, 0.03f, Rgb(0xd99a26)); break;
                    }
                }
                // awning behind the counter, seen from above, with a wavy edge
                float a = y + back * 0.56f, b = y + back * 1.5f;
                for (int i = 0; i < 8; i++)
                {
                    float l = x - 1.68f + i * 0.42f;
                    var c = i % 2 == 0 ? Awnings[k] : Rgb(0xfbf2e2);
                    p.Disc(l + 0.21f, a, 0.21f, c);
                    p.Box(l, Mathf.Min(a, b), 0.42f, Mathf.Abs(b - a), c);
                }
                p.Box(x - 1.68f, b - 0.06f, 3.36f, 0.12f, Dark, 0.06f);
                // the till: a stack of coins for every five
                p.Box(x + 1.66f, y - 0.36f, 0.6f, 0.42f, Dark, 0.08f);
                for (int i = 0; i < Mathf.Min(10, (s.Till + 4) / 5); i++) p.Oval(x + 1.83f + i / 5 * 0.27f, y - 0.2f + i % 5 * 0.09f, 0.12f, 0.08f, i % 2 == 0 ? Coin : Rgb(0xe3ac2c));
                if (s.Serving >= 0) p.Ring(x - 1.85f, y + 0.1f, 0.13f, 0.07f, Rgb(0x58c56f));
            }
        }

        public static void Person(Paint p, Walker w, int index, float alpha = 1f)
        {
            var coat = Of(w, index);
            float x = w.X, y = w.Y, dx = w.Dx, dy = w.Dy, step = Mathf.Sin((w.X + w.Y) * 9f);
            Color A(Color c) => new Color(c.r, c.g, c.b, c.a * alpha);
            p.Oval(x + 0.06f, y - 0.24f, 0.36f, 0.17f, A(Shade));
            if (w is Shopper s && s.Cart > 0 || w is Shopper q && q.Doing != Doing.Home && q.Need > 0)
            {
                var shop = (Shopper)w;
                float cx = x - dx * 0.56f, cy = y - dy * 0.42f - 0.06f;
                p.Disc(cx - 0.17f, cy - 0.17f, 0.07f, A(Ink)); p.Disc(cx + 0.17f, cy - 0.17f, 0.07f, A(Ink));
                p.Box(cx - 0.25f, cy - 0.15f, 0.5f, 0.3f, A(Rgb(0x8b8f9b)), 0.07f);
                p.Box(cx - 0.2f, cy - 0.09f, 0.4f, 0.2f, A(Rgb(0xc5c9d2)), 0.05f);
                for (int i = 0; i < Mathf.Min(6, shop.Cart); i++) p.Disc(cx - 0.13f + i % 3 * 0.13f, cy + 0.01f + i / 3 * 0.11f, 0.08f, A(Coats[(index + i * 5 + 2) % Coats.Length]));
            }
            p.Disc(x - 0.13f, y - 0.24f + step * 0.035f, 0.09f, A(Ink)); p.Disc(x + 0.13f, y - 0.24f - step * 0.035f, 0.09f, A(Ink));
            p.Oval(x, y - 0.03f, 0.31f, 0.29f, A(Ink));
            p.Oval(x, y - 0.02f, 0.28f, 0.26f, A(coat));
            float hx = x + dx * 0.05f, hy = y + 0.27f + dy * 0.02f;
            p.Disc(hx, hy, 0.245f, A(Ink));
            p.Disc(hx, hy, 0.215f, A(Skin));
            float ex = hx + dx * 0.09f, ey = hy + dy * 0.06f - 0.02f;
            if (w is Thief)
            {
                p.Oval(hx, hy + 0.11f, 0.23f, 0.13f, A(Ink));
                p.Box(hx - 0.22f, ey - 0.06f, 0.44f, 0.12f, A(Ink), 0.05f);
                p.Disc(ex - 0.08f, ey, 0.045f, A(Color.white)); p.Disc(ex + 0.08f, ey, 0.045f, A(Color.white));
                var loot = (Thief)w;
                if (loot.Loot > 0) { p.Disc(x - dx * 0.34f, y + 0.06f - dy * 0.2f, 0.21f, A(Rgb(0xb59464))); p.Disc(x - dx * 0.34f, y + 0.06f - dy * 0.2f, 0.09f, A(Coin)); }
            }
            else
            {
                if (w is Guard)
                {
                    p.Oval(hx, hy + 0.15f, 0.25f, 0.13f, A(coat));
                    p.Box(hx - 0.2f + dx * 0.1f, hy + 0.05f, 0.4f, 0.07f, A(Ink), 0.03f);
                    p.Disc(hx, hy + 0.2f, 0.05f, A(Coin)); p.Disc(x + 0.08f, y - 0.01f, 0.055f, A(Coin));
                }
                else p.Oval(hx - dx * 0.05f, hy + 0.12f, 0.22f, 0.13f, A(Hair[(index * 7 + 3) % Hair.Length]));
                p.Disc(ex - 0.07f, ey, 0.036f, A(Ink)); p.Disc(ex + 0.07f, ey, 0.036f, A(Ink));
            }
            if (w is Shopper angry && angry.Mood < 0f) { p.Disc(x + 0.3f, y + 0.55f, 0.16f, A(Rgb(0xe0453f))); p.Box(x + 0.275f, y + 0.53f, 0.05f, 0.14f, A(Color.white)); p.Disc(x + 0.3f, y + 0.485f, 0.03f, A(Color.white)); }
        }
    }
}
