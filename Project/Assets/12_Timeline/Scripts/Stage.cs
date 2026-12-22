// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using DevTools.Shared;

namespace DevTools.Timeline
{
    /// <summary> The island, the boat and the keeper, put where the film says for a moment. It keeps nothing between frames </summary>
    public sealed class Stage : IDisposable
    {
        sealed class Maker
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Color> c = new List<Color>();
            readonly List<int> t = new List<int>();

            public void Face(Color color, params Vector3[] p)
            {
                Vector3 normal = Vector3.Cross(p[1] - p[0], p[2] - p[0]).normalized;
                int first = v.Count;
                foreach (var q in p) { v.Add(q); n.Add(normal); c.Add(color); }
                for (int i = 2; i < p.Length; i++) { t.Add(first); t.Add(first + i - 1); t.Add(first + i); }
            }

            public void Box(Vector3 at, Vector3 size, Color color, float narrow = 1f)
            {
                Vector3 h = size * 0.5f;
                Vector3 P(int x, int y, int z) => at + new Vector3(x * h.x * (y > 0 ? narrow : 1f), y * h.y, z * h.z * (y > 0 ? narrow : 1f));
                Face(color, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1)); Face(color, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1));
                Face(color, P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1)); Face(color, P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1));
                Face(color, P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1)); Face(color, P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1));
            }

            /// <summary> A drum, or a cone if one of the ends has no width </summary>
            public void Drum(Vector3 at, float low, float high, float tall, Color color, int around = 14)
            {
                for (int i = 0; i < around; i++)
                {
                    float a = i * Mathf.PI * 2f / around, b = (i + 1) * Mathf.PI * 2f / around;
                    Vector3 u = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), w = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)), up = Vector3.up * tall;
                    if (high > 0f) { Face(color, at + u * low, at + u * high + up, at + w * high + up, at + w * low); Face(color, at + up, at + w * high + up, at + u * high + up); }
                    else Face(color, at + u * low, at + up, at + w * low);
                }
            }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
                return m;
            }
        }

        readonly Material material;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Mesh land, sea, sky, boat, person, leg, beam, lampHead;
        readonly Light sun;
        /// <summary> Colours seen at the horizon, for whoever clears the screen </summary>
        public Color Low { get; private set; }

        static Color C(float r, float g, float b, float light = 0f) { var c = new Color(r, g, b).linear; c.a = 1f - light; return c; }

        public static float Ground(float x, float z)
        {
            float dx = x - 1f, dz = z - 1f, a = Mathf.Atan2(dz, dx), r = Mathf.Sqrt(dx * dx + dz * dz) + Mathf.Sin(a * 5f) * 1.3f;
            float h = r < 11f ? 3.2f : Mathf.Lerp(3.2f, -2f, Mathf.SmoothStep(0f, 1f, (r - 11f) / 9f));
            return h + (Mathf.PerlinNoise(x * 0.2f + 20f, z * 0.2f + 8f) - 0.5f) * 1.1f * Mathf.Clamp01((r - 7.5f) / 4f);
        }

        public Stage(Light light)
        {
            sun = light;
            material = new Material(Shader.Find("Hidden/DevTools/Stage")) { hideFlags = HideFlags.HideAndDontSave };
            land = Land(); boat = Boat(); person = Person(); sky = Sky(); beam = Beam();
            var m = new Maker(); m.Box(Vector3.down * 0.3f, new Vector3(0.2f, 0.62f, 0.24f), C(0.16f, 0.17f, 0.24f)); m.Box(new Vector3(0f, -0.62f, 0.05f), new Vector3(0.21f, 0.12f, 0.36f), C(0.1f, 0.08f, 0.07f)); leg = m.Build("Leg");
            m = new Maker(); m.Drum(new Vector3(0f, -0.65f, 0f), 0.42f, 0.42f, 1.3f, C(1f, 0.8f, 0.45f, 1f), 10); lampHead = m.Build("Lamp");
            m = new Maker();
            // Finer where the camera goes
            const int n = 150;
            float S(int i) { float u = i / (float)n * 2f - 1f; return (Mathf.Abs(u) < 0.6f ? u * 110f : Mathf.Sign(u) * (66f + Mathf.Pow((Mathf.Abs(u) - 0.6f) / 0.4f, 2.2f) * 420f)); }
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) m.Face(Color.white, new Vector3(S(i), 0f, S(j)), new Vector3(S(i), 0f, S(j + 1)), new Vector3(S(i + 1), 0f, S(j + 1)), new Vector3(S(i + 1), 0f, S(j)));
            sea = m.Build("Sea"); sea.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
        }

        public void Dispose()
        {
            foreach (var m in new[] { land, sea, sky, boat, person, leg, beam, lampHead }) UnityEngine.Object.Destroy(m);
            UnityEngine.Object.Destroy(material);
        }

        static Mesh Land()
        {
            var m = new Maker();
            var random = new System.Random(4);
            float R(float a, float b) => a + (b - a) * (float)random.NextDouble();
            const float cell = 1.15f; const int half = 20;
            var p = new Vector3[half * 2 + 1, half * 2 + 1];
            for (int j = 0; j <= half * 2; j++) for (int i = 0; i <= half * 2; i++)
            {
                float x = 1f + (i - half + R(-0.25f, 0.25f)) * cell, z = 1f + (j - half + R(-0.25f, 0.25f)) * cell;
                p[i, j] = new Vector3(x, Ground(x, z), z);
            }
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                float h = (a.y + b.y + c.y) / 3f, flat = Vector3.Cross(b - a, c - a).normalized.y;
                if (h < -1.8f) return;
                float w = R(0.92f, 1.08f);
                m.Face(h < 0.55f ? C(0.72f * w, 0.62f * w, 0.45f * w) : flat < 0.86f ? C(0.42f * w, 0.39f * w, 0.37f * w) : C(0.34f * w, 0.46f * w, 0.22f * w), a, b, c);
            }
            for (int j = 0; j < half * 2; j++) for (int i = 0; i < half * 2; i++) { Tri(p[i, j], p[i, j + 1], p[i + 1, j + 1]); Tri(p[i, j], p[i + 1, j + 1], p[i + 1, j]); }

            // The lighthouse, in bands
            Vector3 foot = new Vector3(6f, 3.1f, 4f);
            for (int k = 0; k < 6; k++) m.Drum(foot + Vector3.up * (k * 2.1f), 2f - 0.14f * k, 1.86f - 0.14f * k, 2.1f, k % 2 == 0 ? C(0.9f, 0.88f, 0.84f) : C(0.68f, 0.16f, 0.13f), 16);
            m.Drum(foot + Vector3.up * 12.6f, 1.75f, 1.75f, 0.28f, C(0.2f, 0.2f, 0.22f), 16);
            for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f; m.Box(foot + new Vector3(Mathf.Cos(a) * 1.65f, 13.3f, Mathf.Sin(a) * 1.65f), new Vector3(0.06f, 0.9f, 0.06f), C(0.2f, 0.2f, 0.22f)); }
            for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3f + 0.4f; m.Box(foot + new Vector3(Mathf.Cos(a) * 0.95f, 14.35f, Mathf.Sin(a) * 0.95f), new Vector3(0.09f, 2.2f, 0.09f), C(0.15f, 0.15f, 0.17f)); }
            m.Drum(foot + Vector3.up * 15.4f, 1.35f, 0f, 1.4f, C(0.6f, 0.14f, 0.12f), 16);
            m.Box(foot + new Vector3(-1.0f, 0.85f, -1.68f), new Vector3(0.9f, 1.8f, 0.3f), C(0.25f, 0.15f, 0.09f));
            for (int k = 0; k < 3; k++) m.Box(foot + new Vector3(-1.05f + 0.1f * k, 4.2f + 3f * k, -1.3f + 0.17f * k), new Vector3(0.4f, 0.7f, 0.5f), C(1f, 0.72f, 0.35f, 1f));

            // His house
            Vector3 home = new Vector3(-5.4f, 3f, 4f);
            m.Box(home + Vector3.up * 1.2f, new Vector3(4.4f, 2.6f, 3.4f), C(0.88f, 0.84f, 0.76f));
            foreach (int s in new[] { -1, 1 })
            {
                Color roof = C(0.36f, 0.22f, 0.18f);
                m.Face(roof, home + new Vector3(-2.5f, 2.4f, s * 2f), home + new Vector3(-2.5f, 4.1f, 0f), home + new Vector3(2.5f, 4.1f, 0f), home + new Vector3(2.5f, 2.4f, s * 2f));
                m.Face(C(0.88f, 0.84f, 0.76f), home + new Vector3(s * 2.2f, 2.5f, -1.7f), home + new Vector3(s * 2.2f, 4f, 0f), home + new Vector3(s * 2.2f, 2.5f, 1.7f));
            }
            m.Box(home + new Vector3(-1.3f, 3.9f, 0.5f), new Vector3(0.6f, 1.4f, 0.6f), C(0.5f, 0.3f, 0.24f));
            m.Box(home + new Vector3(1.4f, 0.9f, -1.7f), new Vector3(0.9f, 1.8f, 0.14f), C(0.2f, 0.33f, 0.36f));
            m.Box(home + new Vector3(-0.7f, 1.4f, -1.7f), new Vector3(1f, 0.9f, 0.12f), C(1f, 0.72f, 0.35f, 1f));

            // The pier
            for (int k = 0; k < 11; k++)
            {
                Vector3 at = Vector3.Lerp(new Vector3(-6f, 1.0f, -8f), new Vector3(-13.4f, 0.85f, -14.8f), k / 10f);
                m.Box(at, new Vector3(1.9f, 0.14f, 0.85f), C(0.42f, 0.31f, 0.21f));
                if (k % 3 == 0) foreach (int s in new[] { -1, 1 }) m.Box(at + new Vector3(s * 0.85f, -0.7f, 0f), new Vector3(0.22f, 2.6f, 0.22f), C(0.3f, 0.22f, 0.16f));
            }
            for (int k = 0; k < 60; k++)
            {
                float a = R(0f, 6.28f), r = R(5f, 19.5f), x = 1f + Mathf.Cos(a) * r, z = 1f + Mathf.Sin(a) * r, y = Ground(x, z);
                if (y < -0.9f || new Vector2(x - 6f, z - 4f).magnitude < 3.2f || new Vector2(x + 5.4f, z - 4f).magnitude < 4f || z < 3f && x < 5f && x > -8f && y > 1f && r < 13f || new Vector2(x + 9f, z + 11f).magnitude < 5f) continue;
                if (y > 2.2f && k % 3 != 0) { float t = R(1.6f, 3f); m.Drum(new Vector3(x, y - 0.1f, z), 0.14f, 0.1f, t * 0.35f, C(0.3f, 0.2f, 0.13f), 6); for (int q = 0; q < 3; q++) m.Drum(new Vector3(x, y + t * (0.22f + 0.24f * q), z), t * (0.3f - 0.07f * q), 0f, t * 0.42f, C(0.16f + 0.03f * q, 0.3f + 0.03f * q, 0.17f), 7); }
                else { float s = R(0.4f, 1.3f); m.Drum(new Vector3(x, y - 0.3f, z), s, s * R(0.4f, 0.7f), s * R(0.7f, 1.2f), C(0.4f, 0.38f, 0.37f), 6); }
            }
            return m.Build("Island");
        }

        static Mesh Boat()
        {
            var m = new Maker();
            Color hull = C(0.2f, 0.36f, 0.42f), rim = C(0.85f, 0.8f, 0.7f), wood = C(0.5f, 0.35f, 0.22f);
            float[] z = { -2.6f, -1.6f, 0f, 1.5f, 2.9f }, w = { 0.75f, 1.05f, 1.15f, 0.85f, 0.03f }, top = { 0.95f, 0.85f, 0.8f, 0.95f, 1.35f };
            for (int i = 0; i < 4; i++)
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 a = new Vector3(s * w[i], top[i], z[i]), b = new Vector3(s * w[i + 1], top[i + 1], z[i + 1]), c = new Vector3(s * w[i + 1] * 0.5f, -0.4f, z[i + 1] * 0.92f), d = new Vector3(s * w[i] * 0.5f, -0.4f, z[i] * 0.92f), u = Vector3.up * 0.13f;
                    if (s > 0) { m.Face(hull, d, a, b, c); m.Face(rim, a, a + u, b + u, b); } else { m.Face(hull, c, b, a, d); m.Face(rim, b, b + u, a + u, a); }
                }
            for (int i = 0; i < 4; i++) m.Face(wood, new Vector3(-w[i], top[i] - 0.25f, z[i]), new Vector3(-w[i + 1], top[i + 1] - 0.25f, z[i + 1]), new Vector3(w[i + 1], top[i + 1] - 0.25f, z[i + 1]), new Vector3(w[i], top[i] - 0.25f, z[i]));
            m.Face(hull, new Vector3(-0.75f, 0.95f, -2.6f), new Vector3(0.75f, 0.95f, -2.6f), new Vector3(0.37f, -0.4f, -2.4f), new Vector3(-0.37f, -0.4f, -2.4f));
            m.Box(new Vector3(0f, 1.35f, -1.1f), new Vector3(1.25f, 1.5f, 1.5f), rim, 0.9f); m.Box(new Vector3(0f, 2.16f, -1.1f), new Vector3(1.5f, 0.12f, 1.8f), C(0.68f, 0.2f, 0.15f));
            m.Box(new Vector3(0f, 1.6f, -0.36f), new Vector3(0.8f, 0.5f, 0.06f), C(1f, 0.72f, 0.35f, 1f));
            m.Box(new Vector3(0f, 2f, 0.8f), new Vector3(0.1f, 3.2f, 0.1f), wood);
            m.Drum(new Vector3(0f, 3.45f, 0.8f), 0.16f, 0.16f, 0.34f, C(1f, 0.8f, 0.4f, 1f), 8);
            return m.Build("Boat");
        }

        static Mesh Person()
        {
            var m = new Maker();
            Color coat = C(0.88f, 0.68f, 0.16f), skin = C(0.8f, 0.58f, 0.44f);
            m.Drum(new Vector3(0f, 0.68f, 0f), 0.34f, 0.22f, 0.78f, coat, 9);
            m.Drum(new Vector3(0f, 1.46f, 0f), 0.17f, 0.17f, 0.3f, skin, 8);
            m.Drum(new Vector3(0f, 1.64f, 0f), 0.31f, 0.27f, 0.06f, coat, 9); m.Drum(new Vector3(0f, 1.7f, 0f), 0.2f, 0.12f, 0.17f, coat, 9);
            m.Box(new Vector3(0f, 1.5f, 0.16f), new Vector3(0.2f, 0.16f, 0.08f), C(0.86f, 0.86f, 0.84f)); // his beard
            foreach (int s in new[] { -1, 1 }) m.Box(new Vector3(s * 0.31f, 1.1f, 0.03f), new Vector3(0.13f, 0.6f, 0.15f), coat);
            return m.Build("Keeper");
        }

        static Mesh Sky()
        {
            var m = new Maker();
            const int a = 40, b = 24;
            Vector3 P(int i, int j) { float u = i * Mathf.PI * 2f / a, v = (j / (float)b - 0.5f) * Mathf.PI; return new Vector3(Mathf.Cos(v) * Mathf.Cos(u), Mathf.Sin(v), Mathf.Cos(v) * Mathf.Sin(u)) * 700f; }
            for (int j = 0; j < b; j++) for (int i = 0; i < a; i++) m.Face(Color.white, P(i, j), P(i, j + 1), P(i + 1, j + 1), P(i + 1, j));
            var mesh = m.Build("Sky"); mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
            return mesh;
        }

        /// <summary> Two sheets that cross, brighter near the lamp: drawn see-through </summary>
        static Mesh Beam()
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            for (int s = 0; s < 6; s++)
            {
                float a = s * Mathf.PI / 6f; var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                for (int half = -1; half <= 1; half += 2)
                {
                    int f = v.Count;
                    v.Add(Vector3.zero); v.Add(new Vector3(0f, 0f, 75f)); v.Add(d * (half * 6.5f) + Vector3.forward * 75f); v.Add(d * (half * 0.4f));
                    c.Add(new Color(1f, 0.8f, 0.45f, 0.13f)); c.Add(new Color(1f, 0.8f, 0.45f, 0f)); c.Add(new Color(1f, 0.8f, 0.45f, 0f)); c.Add(new Color(1f, 0.8f, 0.45f, 0f));
                    t.AddRange(new[] { f, f + 1, f + 2, f, f + 2, f + 3 });
                }
            }
            var m = new Mesh { name = "Beam", hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds();
            return m;
        }

        // ───────────────────────────── A moment ─────────────────────────────

        static readonly (float at, Color low, Color high, Color sun)[] Hours =
        {
            (-14f, new Color(0.14f, 0.18f, 0.3f), new Color(0.035f, 0.05f, 0.13f), new Color(0.06f, 0.08f, 0.14f)),
            (-6f, new Color(0.42f, 0.32f, 0.42f), new Color(0.09f, 0.12f, 0.27f), new Color(0.12f, 0.1f, 0.14f)),
            (0f, new Color(0.92f, 0.57f, 0.43f), new Color(0.3f, 0.34f, 0.54f), new Color(0.72f, 0.42f, 0.28f)),
            (8f, new Color(1f, 0.74f, 0.48f), new Color(0.34f, 0.46f, 0.68f), new Color(1.1f, 0.78f, 0.52f)),
            (30f, new Color(0.76f, 0.86f, 0.94f), new Color(0.25f, 0.5f, 0.82f), new Color(1.3f, 1.15f, 0.95f)),
        };

        void Put(Mesh mesh, Matrix4x4 at, float kind, float glow, bool shadow = true)
        {
            block.SetFloat("_Kind", kind); block.SetFloat("_Glow", glow);
            Graphics.DrawMesh(mesh, at, material, 0, null, 0, block, shadow ? ShadowCastingMode.On : ShadowCastingMode.Off, kind < 1.5f);
        }

        public void Draw(Film film, float time, ShapeBatch shapes)
        {
            float height = film.Value("Sun", time), lamp = film.Value("Lamp", time);
            int h = 0;
            while (h < Hours.Length - 2 && Hours[h + 1].at < height) h++;
            float t = Mathf.InverseLerp(Hours[h].at, Hours[h + 1].at, height), night = Mathf.InverseLerp(1f, -9f, height);
            Low = Color.Lerp(Hours[h].low, Hours[h + 1].low, t);
            Vector3 way = Quaternion.Euler(-height, 238f, 0f) * Vector3.forward; // towards the sun, which sets over the sea
            // At night what casts shadows is the moon
            Vector3 light = height > -2f ? new Vector3(way.x, Mathf.Max(way.y, 0.06f), way.z).normalized : new Vector3(0.62f, 0.34f, 0.7f).normalized;
            sun.transform.rotation = Quaternion.LookRotation(-light);
            material.SetVector("_Sun", height > -2f ? way : light);
            material.SetColor("_SunColor", Color.Lerp(Hours[h].sun, Hours[h + 1].sun, t).linear * 1.2f);
            material.SetColor("_Low", Low.linear); material.SetColor("_High", Color.Lerp(Hours[h].high, Hours[h + 1].high, t).linear);
            material.SetFloat("_Night", night); material.SetFloat("_Moment", time);
            material.SetVector("_LampAt", Keeper.Lamp); material.SetFloat("_Lamp", lamp);

            float s = film.Value("Boat", time), sway = Mathf.Sin(time * 1.3f);
            Vector3 b = Keeper.SailAt(s) + Vector3.up * (0.12f * Mathf.Sin(time * 1.1f)), ahead = Keeper.SailWay(s); ahead.y = 0f;
            var turn = Quaternion.LookRotation(ahead) * Quaternion.Euler(1.8f * Mathf.Sin(time * 1.1f + 1f), 0f, 3f * sway);
            var boatAt = Matrix4x4.TRS(b, turn, Vector3.one * 1.25f);
            Vector3 lantern = boatAt.MultiplyPoint3x4(new Vector3(0f, 3.6f, 0.8f));
            material.SetVector("_BoatAt", new Vector4(lantern.x, lantern.y, lantern.z, 1f));

            Put(sky, Matrix4x4.identity, 2f, 0f, false); Put(sea, Matrix4x4.identity, 1f, 0f, false);
            Put(land, Matrix4x4.identity, 0f, 0.15f + 1.9f * night);
            Put(boat, boatAt, 0f, 0.3f + 2.4f * night);
            Put(lampHead, Matrix4x4.Translate(Keeper.Lamp), 0f, 6f * lamp);

            // He is indoors until he comes out, and again once he is up there
            float k = film.Value("Keeper", time);
            if (k > 0.001f && k < 0.995f)
            {
                Vector3 at = Keeper.WalkAt(k), to = Keeper.WalkWay(k); to.y = 0f;
                float walked = k * 10.5f, swing = Mathf.Sin(walked * 4.4f);
                // Steps come from the distance, so feet do not slide whatever the curve says
                var man = Matrix4x4.TRS(at + Vector3.up * (0.05f * Mathf.Abs(swing)), Quaternion.LookRotation(to) * Quaternion.Euler(4f, 0f, 2f * swing), Vector3.one * 1.05f);
                Put(person, man, 0f, 0f);
                foreach (int side in new[] { -1, 1 }) Put(leg, man * Matrix4x4.TRS(new Vector3(side * 0.13f, 0.72f, 0f), Quaternion.Euler(-32f * swing * side, 0f, 0f), Vector3.one), 0f, 0f);
            }
            if (lamp > 0.02f)
                for (int i = 0; i < 2; i++)
                {
                    block.Clear();
                    Graphics.DrawMesh(beam, Matrix4x4.TRS(Keeper.Lamp, Quaternion.Euler(2f, film.Value("Beam", time) + 180f * i, 0f), new Vector3(1f, 1f, lamp)), ShapeBatch.Material, 0, null, 0, null, ShadowCastingMode.Off, false);
                }
            // Rings that leave the bell, the lamp and the boat as it touches the pier
            Rings(film.Since("Bell", time), lantern, new Color(1f, 0.9f, 0.7f), 7f, shapes);
            Rings(film.Since("Lamp", time), Keeper.Lamp, new Color(1f, 0.8f, 0.45f), 12f, shapes);
            Rings(film.Since("Moor", time), b + Vector3.up * 0.3f, new Color(0.85f, 0.95f, 1f), 6f, shapes);
        }

        void Rings(float since, Vector3 at, Color color, float size, ShapeBatch shapes)
        {
            for (int k = 0; k < 3; k++)
            {
                float t = (since - k * 0.18f) / 1.3f;
                if (t <= 0f || t >= 1f) continue;
                color.a = (1f - t) * 0.8f;
                float r = size * (1f - (1f - t) * (1f - t));
                Vector3 last = at + new Vector3(r, 0f, 0f);
                for (int i = 1; i <= 40; i++) { float a = i * Mathf.PI / 20f; Vector3 p = at + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r); shapes.Line(last, p, color); last = p; }
            }
        }
    }
}
