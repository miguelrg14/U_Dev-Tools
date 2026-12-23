// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace DevTools.GameConsole
{
    public enum Shape { Crate, Ball, Barrel, Domino, Duck }

    public class Thing
    {
        public string Name;
        public Shape Kind;
        public Rigidbody Body;
        public Renderer Renderer;
        public Color Color;
        public float Size = 1f;
    }

    /// <summary> Some of the things of the yard, chosen by a name, by a pattern such as crate_* or by a word such as all </summary>
    public class Things { public readonly List<Thing> List = new List<Thing>(); }

    /// <summary> A yard to play in. It knows nothing about the console: it only marks what can be asked of it </summary>
    public class Yard : IDisposable
    {
        public const int Most = 400;
        static readonly int ColorId = Shader.PropertyToID("_Color"), KindId = Shader.PropertyToID("_Kind"), RimId = Shader.PropertyToID("_Rim");
        static readonly Color[] Usual = { new Color(0.8f, 0.58f, 0.34f), new Color(0.86f, 0.24f, 0.22f), new Color(0.2f, 0.5f, 0.62f), new Color(0.93f, 0.91f, 0.86f), new Color(1f, 0.8f, 0.2f) };

        public readonly List<Thing> All = new List<Thing>();
        readonly Dictionary<string, Thing> named = new Dictionary<string, Thing>(StringComparer.OrdinalIgnoreCase);
        readonly int[] made = new int[5];
        readonly Mesh[] meshes = new Mesh[5];
        readonly Mesh drum, ground, dome;
        readonly Material material, floor, sky;
        readonly PhysicsMaterial surface = new PhysicsMaterial { hideFlags = HideFlags.HideAndDontSave };
        readonly GameObject root;
        readonly Light sun;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Vector4[] blasts = new Vector4[8], ages = new Vector4[8];
        int blast;
        readonly Vector3 gravityBefore;

        [Variable("gravity", "How hard things fall, in m/s²", -20f, 40f)] public float Gravity = 9.81f;
        [Variable("speed", "How fast time goes", 0f, 4f)] public float Speed = 1f;
        [Variable("bounce", "How much things bounce", 0f, 1f)] public float Bounce = 0.15f;
        [Variable("grip", "How much things rub", 0f, 1.5f)] public float Grip = 0.6f;
        [Variable("wind", "Push towards x on everything, in m/s²", -20f, 20f)] public float Wind;
        [Variable("hour", "Time of day", 0f, 24f)] public float Hour = 16.5f;
        [Variable("names", "Shows the name of each thing")] public bool Names;
        [Variable("haze", "Colour of the far away")] public Color Haze = new Color(0.62f, 0.74f, 0.84f);

        public Thing Last => All.Count > 0 ? All[All.Count - 1] : null;

        public Yard(Light sun)
        {
            this.sun = sun;
            gravityBefore = Physics.gravity;
            root = new GameObject("Yard");
            var shader = Resources.Load<Shader>("DevTools-Yard");
            Material Make(float kind) { var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave }; m.SetFloat(KindId, kind); return m; }
            material = Make(0f); floor = Make(1f); sky = Make(2f);
            BuildMeshes();
            drum = new Shapes().Turn(new[] { new Vector2(0f, -0.62f), new Vector2(0.45f, -0.62f), new Vector2(0.45f, 0.62f), new Vector2(0f, 0.62f) }, new[] { Color.white }, 12).Mesh("Drum");
            ground = new Shapes().Turn(new[] { new Vector2(90f, 0f), new Vector2(0f, 0f) }, new[] { Color.white }, 48).Mesh("Ground");
            dome = new Shapes().Ball(Vector3.zero, Vector3.one * 200f, Color.white, 32).Mesh("Sky");
            Show("Ground", ground, floor, true).AddComponent<BoxCollider>();
            var box = root.transform.GetChild(0).GetComponent<BoxCollider>();
            box.center = new Vector3(0f, -5f, 0f); box.size = new Vector3(180f, 10f, 180f); box.sharedMaterial = surface;
            Show("Sky", dome, sky, false);
            Apply(0f);
        }

        GameObject Show(string name, Mesh mesh, Material with, bool shadows)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root.transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = with;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        void BuildMeshes()
        {
            Color tint = Color.white, dark = new Color(0.78f, 0.78f, 0.78f, 1f), white = new Color(0.94f, 0.93f, 0.9f, 0f), iron = new Color(0.3f, 0.32f, 0.35f, 0f);
            var crate = new Shapes().Box(Vector3.zero, Vector3.one * 0.9f, 0.01f, dark);
            for (int a = 0; a < 3; a++)
                for (int k = 0; k < 4; k++)
                {
                    Vector3 at = default, size = Vector3.one * 0.14f;
                    at[(a + 1) % 3] = (k % 2 - 0.5f) * 0.86f; at[(a + 2) % 3] = (k / 2 - 0.5f) * 0.86f; size[a] = 1f;
                    crate.Box(at, size, 0.02f, tint);
                }
            meshes[0] = crate.Mesh("Crate");
            meshes[1] = new Shapes().Ball(Vector3.zero, Vector3.one * 0.5f, tint, 24, (i, j) => i <= 1 || i >= 11 || j / 4 % 2 == 0 ? white : tint).Mesh("Ball");
            var profile = new[] { new Vector2(0f, -0.6f), new Vector2(0.4f, -0.6f), new Vector2(0.4f, -0.62f), new Vector2(0.45f, -0.62f), new Vector2(0.45f, -0.55f), new Vector2(0.43f, -0.54f), new Vector2(0.43f, -0.24f), new Vector2(0.455f, -0.22f), new Vector2(0.455f, -0.18f), new Vector2(0.43f, -0.16f),
                new Vector2(0.43f, 0.16f), new Vector2(0.455f, 0.18f), new Vector2(0.455f, 0.22f), new Vector2(0.43f, 0.24f), new Vector2(0.43f, 0.54f), new Vector2(0.45f, 0.55f), new Vector2(0.45f, 0.62f), new Vector2(0.4f, 0.62f), new Vector2(0.4f, 0.59f), new Vector2(0f, 0.59f) };
            var paints = new Color[profile.Length - 1];
            for (int i = 0; i < paints.Length; i++) paints[i] = i >= 2 && i <= 4 || i >= 14 && i <= 17 ? iron : i == 9 ? white : tint;
            meshes[2] = new Shapes().Turn(profile, paints, 24).Mesh("Barrel");
            var domino = new Shapes().Box(Vector3.zero, new Vector3(0.24f, 1.6f, 0.8f), 0.04f, tint, 2).Box(Vector3.zero, new Vector3(0.25f, 0.03f, 0.66f), 0.005f, iron);
            for (int side = -1; side <= 1; side += 2) foreach (var (y, z) in new[] { (0.4f, 0f), (-0.25f, -0.2f), (-0.55f, 0.2f) }) domino.Ball(new Vector3(side * 0.118f, y, z), new Vector3(0.012f, 0.085f, 0.085f), iron, 12);
            meshes[3] = domino.Mesh("Domino");
            Color beak = new Color(0.95f, 0.45f, 0.1f, 0f), eye = new Color(0.05f, 0.05f, 0.07f, 0f);
            meshes[4] = new Shapes().Ball(new Vector3(0f, -0.1f, 0f), new Vector3(0.36f, 0.3f, 0.48f), tint).Ball(new Vector3(0f, 0.32f, 0.2f), new Vector3(0.25f, 0.24f, 0.25f), tint)
                .Ball(new Vector3(0f, 0.05f, -0.42f), new Vector3(0.13f, 0.16f, 0.14f), tint, 12).Ball(new Vector3(0.33f, -0.04f, -0.05f), new Vector3(0.09f, 0.18f, 0.28f), dark, 12).Ball(new Vector3(-0.33f, -0.04f, -0.05f), new Vector3(0.09f, 0.18f, 0.28f), dark, 12)
                .Ball(new Vector3(0f, 0.28f, 0.48f), new Vector3(0.12f, 0.04f, 0.13f), beak, 12).Ball(new Vector3(0.12f, 0.4f, 0.39f), Vector3.one * 0.04f, eye, 10).Ball(new Vector3(-0.12f, 0.4f, 0.39f), Vector3.one * 0.04f, eye, 10).Mesh("Duck");
        }

        public void Dispose()
        {
            Physics.gravity = gravityBefore; Time.timeScale = 1f;
            Kill(root);
            foreach (var m in meshes) Kill(m);
            foreach (var o in new Object[] { drum, ground, dome, material, floor, sky, surface }) Kill(o);
        }

        static void Kill(Object o) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

        /// <summary> Puts the variables to work </summary>
        public void Apply(float seconds)
        {
            Physics.gravity = new Vector3(0f, -Gravity, 0f);
            Time.timeScale = Speed;
            surface.bounciness = Bounce; surface.dynamicFriction = Grip; surface.staticFriction = Grip * 1.1f;
            surface.bounceCombine = PhysicsMaterialCombine.Maximum;
            float turn = (Hour - 6f) / 12f * Mathf.PI, high = Mathf.Sin(turn), day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.12f, 0.25f, high)), low = Mathf.Exp(-high * high * 14f);
            bool moon = high < -0.05f;
            var from = new Vector3(Mathf.Cos(turn) * (moon ? -1f : 1f), Mathf.Max(0.16f, Mathf.Abs(high)), -0.45f).normalized;
            sun.transform.rotation = Quaternion.LookRotation(-from);
            Color light = Color.Lerp(new Color(0.34f, 0.42f, 0.66f), Color.Lerp(new Color(1f, 0.95f, 0.86f), new Color(1f, 0.55f, 0.28f), low), day);
            Color top = Color.Lerp(new Color(0.05f, 0.075f, 0.17f), Color.Lerp(new Color(0.2f, 0.42f, 0.7f), new Color(0.24f, 0.3f, 0.52f), low), day);
            Color far = Color.Lerp(new Color(0.12f, 0.16f, 0.29f), Color.Lerp(Haze.linear, new Color(0.86f, 0.5f, 0.32f), low * 0.75f), day);
            for (int i = 0; i < ages.Length; i++) ages[i].x += seconds;
            foreach (var m in new[] { material, floor, sky })
            {
                m.SetVector("_Sun", from); m.SetColor("_SunColor", light); m.SetColor("_High", top); m.SetColor("_Low", far); m.SetFloat("_Night", 1f - day);
                m.SetVectorArray("_Blasts", blasts); m.SetVectorArray("_Ages", ages);
            }
        }

        public void Step()
        {
            if (Wind != 0f) foreach (var t in All) if (!t.Body.isKinematic) t.Body.AddForce(Wind, 0f, 0f, ForceMode.Acceleration);
            // Whatever leaves the yard comes back from above
            foreach (var t in All)
                if (t.Body.position.y < -8f || t.Body.position.sqrMagnitude > 85f * 85f) { t.Body.position = new Vector3(Random.Range(-4f, 4f), 14f, Random.Range(-4f, 4f)); if (!t.Body.isKinematic) t.Body.linearVelocity = Vector3.zero; }
        }

        Thing Make(Shape kind, Vector3 at, Quaternion turn)
        {
            if (All.Count >= Most) throw new InvalidOperationException("the yard is full: " + Most + " things");
            int k = (int)kind;
            var go = Show(kind.ToString(), meshes[k], material, true);
            go.transform.SetPositionAndRotation(at, turn);
            var body = go.AddComponent<Rigidbody>();
            body.mass = kind == Shape.Barrel ? 2f : kind == Shape.Ball ? 0.5f : 1f;
            void Ball(Vector3 c, float r) { var s = go.AddComponent<SphereCollider>(); s.center = c; s.radius = r; s.sharedMaterial = surface; }
            if (kind == Shape.Ball) Ball(Vector3.zero, 0.5f);
            else if (kind == Shape.Duck) { Ball(new Vector3(0f, -0.08f, 0.1f), 0.33f); Ball(new Vector3(0f, -0.08f, -0.12f), 0.33f); Ball(new Vector3(0f, 0.32f, 0.2f), 0.25f); body.centerOfMass = new Vector3(0f, -0.3f, 0f); }
            else if (kind == Shape.Barrel) { var c = go.AddComponent<MeshCollider>(); c.sharedMesh = drum; c.convex = true; c.sharedMaterial = surface; }
            else { var c = go.AddComponent<BoxCollider>(); c.size = kind == Shape.Domino ? new Vector3(0.24f, 1.6f, 0.8f) : Vector3.one; c.sharedMaterial = surface; }
            var t = new Thing { Kind = kind, Name = kind.ToString().ToLowerInvariant() + "_" + ++made[k], Body = body, Renderer = go.GetComponent<Renderer>() };
            go.name = t.Name;
            All.Add(t); named[t.Name] = t;
            Color.RGBToHSV(Usual[k], out float h, out float s1, out float v);
            Paint(t, Color.HSVToRGB(Mathf.Repeat(h + Random.Range(-0.02f, 0.02f), 1f), s1, Mathf.Clamp01(v * Random.Range(0.88f, 1.06f))));
            return t;
        }

        void Paint(Thing t, Color c) { t.Color = c; Light(t, false); }

        /// <summary> Marks the one under the mouse </summary>
        public void Light(Thing t, bool on)
        {
            if (t == null || t.Renderer == null) return;
            block.SetColor(ColorId, t.Color); block.SetFloat(RimId, on ? 1f : 0f);
            t.Renderer.SetPropertyBlock(block);
        }

        public Thing Of(Collider c) { foreach (var t in All) if (t.Body.gameObject == c.gameObject) return t; return null; }

        // ───────────────────────────── Choosing things ─────────────────────────────

        public static readonly string[] Words = { "all", "last" };

        public Things Choose(string s)
        {
            var found = new Things();
            if (s == "last") { if (Last != null) found.List.Add(Last); return found; }
            if (s == "all" || s == "*") { found.List.AddRange(All); return found; }
            if (named.TryGetValue(s, out var one)) { found.List.Add(one); return found; }
            if (s.EndsWith("*"))
            {
                string start = s.Substring(0, s.Length - 1);
                bool kind = false;
                foreach (var k in Enum.GetNames(typeof(Shape))) kind |= (k.ToLowerInvariant() + "_").StartsWith(start, StringComparison.OrdinalIgnoreCase);
                foreach (var t in All) if (t.Name.StartsWith(start, StringComparison.OrdinalIgnoreCase)) found.List.Add(t);
                return kind ? found : null;
            }
            return null;
        }

        public IEnumerable<string> Options()
        {
            foreach (string w in Words) yield return w;
            foreach (var k in Enum.GetNames(typeof(Shape))) yield return k.ToLowerInvariant() + "_*";
            foreach (var t in All) yield return t.Name;
        }

        // ───────────────────────────── Commands ─────────────────────────────

        [Command("spawn", "Drops things in the yard")]
        string Spawn(Shape kind, int count = 1, Vector3 at = default, float size = 1f)
        {
            if (count < 1) throw new InvalidOperationException("at least one");
            if (size < 0.2f || size > 4f) throw new InvalidOperationException("sizes go from 0.2 to 4");
            Thing t = null;
            for (int i = 0; i < count; i++)
            {
                float turn = i * 2.4f, far = 0.8f * Mathf.Sqrt(i % 24) * size; // like the seeds of a sunflower, in layers
                t = Make(kind, at + new Vector3(Mathf.Cos(turn) * far, 5f + i / 24 * 1.4f * size, Mathf.Sin(turn) * far), Quaternion.Euler(0f, turn * 57.3f, 0f));
                if (size != 1f) Resize(t, size);
            }
            return t.Name;
        }

        [Command("tower", "Builds a tower of crates")]
        void Tower(int floors = 8, Vector3 at = default)
        {
            for (int y = 0; y < Mathf.Clamp(floors, 1, 25); y++)
                for (int k = 0; k < 4; k++) Make(Shape.Crate, at + Quaternion.Euler(0f, y * 7f, 0f) * new Vector3((k % 2 - 0.5f) * 1.02f, 0f, (k / 2 - 0.5f) * 1.02f) + Vector3.up * (0.5f + y * 1.001f), Quaternion.Euler(0f, y * 7f, 0f));
        }

        [Command("pyramid", "Builds a wall that ends in a point")]
        void Pyramid(Shape kind = Shape.Barrel, int wide = 7, Vector3 at = default)
        {
            wide = Mathf.Clamp(wide, 1, 14);
            float tall = kind == Shape.Barrel ? 1.242f : kind == Shape.Domino ? 1.602f : 1.002f;
            for (int y = 0; y < wide; y++) for (int x = 0; x < wide - y; x++) Make(kind, at + new Vector3((x - (wide - y - 1) * 0.5f) * 1.04f, tall * (y + 0.5f), 0f), Quaternion.identity);
        }

        [Command("dominoes", "Stands dominoes in a spiral")]
        string Dominoes(int count = 70, Vector3 at = default)
        {
            Thing first = null;
            float turn = 0f;
            for (int i = 0; i < Mathf.Clamp(count, 2, 200); i++)
            {
                float far = 7.5f - turn * 0.42f;
                if (far < 1.6f) break;
                var t = Make(Shape.Domino, at + new Vector3(Mathf.Cos(turn) * far, 0.8f, Mathf.Sin(turn) * far), Quaternion.Euler(0f, -turn * Mathf.Rad2Deg - 90f, 0f));
                Paint(t, Color.HSVToRGB(Mathf.Repeat(i / 70f, 1f), 0.55f, 0.92f));
                first ??= t;
                turn += 0.72f / far;
            }
            return first.Name;
        }

        [Command("explode", "Blows up at a place and throws what is near")]
        void Explode(Vector3 at = default, float power = 12f, float radius = 6f)
        {
            blasts[blast] = new Vector4(at.x, at.y + 0.5f, at.z, Mathf.Clamp(radius, 0.5f, 40f)); ages[blast] = new Vector4(0f, Mathf.Clamp(power / 12f, 0.2f, 2f)); blast = (blast + 1) % blasts.Length;
            foreach (var t in All) if (!t.Body.isKinematic) t.Body.AddExplosionForce(power, at, radius, 0.6f, ForceMode.VelocityChange);
        }

        [Command("push", "Gives things a speed, in m/s")]
        void Push(Things things, Vector3 speed)
        {
            // At the height of the head, so tall things fall over
            foreach (var t in Need(things)) if (!t.Body.isKinematic) t.Body.AddForceAtPosition(speed * t.Body.mass, t.Body.position + Vector3.up * (t.Kind == Shape.Domino ? 0.7f : 0.1f), ForceMode.Impulse);
        }

        [Command("paint", "Changes the colour of things")]
        void Paint(Things things, Color color) { foreach (var t in Need(things)) Paint(t, color); }

        [Command("size", "Makes things bigger or smaller")]
        void Size(Things things, float size)
        {
            if (size < 0.2f || size > 4f) throw new InvalidOperationException("sizes go from 0.2 to 4");
            foreach (var t in Need(things)) Resize(t, size);
        }

        static void Resize(Thing t, float size)
        {
            t.Body.mass *= Mathf.Pow(size / t.Size, 3f);
            t.Size = size;
            t.Body.transform.localScale = Vector3.one * size;
            t.Body.WakeUp();
        }

        [Command("lift", "Moves things up")]
        void Lift(Things things, float metres = 4f) { foreach (var t in Need(things)) { t.Body.position += Vector3.up * metres; t.Body.WakeUp(); } }

        [Command("freeze", "Leaves things still in the air, or lets them go")]
        void Freeze(Things things, bool on = true) { foreach (var t in Need(things)) { t.Body.isKinematic = on; if (!on) t.Body.WakeUp(); } }

        [Command("delete", "Takes things away")]
        string Delete(Things things)
        {
            int n = things.List.Count;
            foreach (var t in things.List) { named.Remove(t.Name); t.Renderer = null; Kill(t.Body.gameObject); }
            var gone = new HashSet<Thing>(things.List);
            All.RemoveAll(gone.Contains);
            if (All.Count == 0) Array.Clear(made, 0, made.Length);
            return n == 1 ? "1 gone" : n + " gone";
        }

        [Command("count", "How many there are")] int Count(Things things) => things.List.Count;
        [Command("where", "Place of a thing")] Vector3 Where(Things things) { var p = Need(things)[0].Body.position; return new Vector3(Round(p.x), Round(p.y), Round(p.z)); }
        [Command("random", "A number between two")] static float Any(float from = 0f, float to = 1f) => Round(Random.Range(from, to));
        [Command("pick", "The name of one of them, by chance")] string Pick(Things things) { var l = Need(things); return l[Random.Range(0, l.Count)].Name; }

        static float Round(float v) => Mathf.Round(v * 100f) / 100f;
        static List<Thing> Need(Things things) => things.List.Count > 0 ? things.List : throw new InvalidOperationException("there are none");
    }
}
