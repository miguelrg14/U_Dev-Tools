// Miguel Rodríguez Gallego
using UnityEngine;

namespace DevTools.Timeline
{
    /// <summary> The film that comes with the demo, and the paths its people follow. Half a minute, an evening at a lighthouse </summary>
    public static class Keeper
    {
        public static readonly Vector3 Lamp = new Vector3(6f, 17.6f, 4f), Pier = new Vector3(-9f, 0.9f, -9.5f);
        static readonly Vector3[] Walk = { new Vector3(-3.4f, 3.05f, 2.2f), new Vector3(-1.4f, 3.1f, 0.4f), new Vector3(1.2f, 3.3f, 0.1f), new Vector3(3.6f, 3.6f, 1.4f), new Vector3(5.2f, 3.8f, 2.1f) };
        static readonly Vector3[] Sail = { new Vector3(-88f, 0f, 62f), new Vector3(-64f, 0f, 22f), new Vector3(-46f, 0f, -14f), new Vector3(-28f, 0f, -20f), new Vector3(-13.6f, 0f, -12.4f) };

        static Vector3 On(Vector3[] p, float s)
        {
            s = Mathf.Clamp01(s) * (p.Length - 1);
            int i = Mathf.Min((int)s, p.Length - 2);
            float t = s - i;
            Vector3 a = p[Mathf.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Mathf.Min(p.Length - 1, i + 2)];
            return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
        }

        public static Vector3 WalkAt(float s) => On(Walk, s);
        public static Vector3 SailAt(float s) => On(Sail, s);
        public static Vector3 WalkWay(float s) => (On(Walk, Mathf.Min(1f, s + 0.02f)) - On(Walk, Mathf.Min(1f, s + 0.02f) - 0.04f)).normalized;
        public static Vector3 SailWay(float s) => (On(Sail, Mathf.Min(1f, s + 0.02f)) - On(Sail, Mathf.Min(1f, s + 0.02f) - 0.04f)).normalized;

        /// <summary> Where each one is, for the shots that follow them </summary>
        public static Vector3 Where(Film film, string who, float time)
        {
            switch (who)
            {
                case "Boat": return SailAt(film.Value("Boat", time)) + Vector3.up * 1.5f;
                case "Keeper": return WalkAt(film.Value("Keeper", time)) + Vector3.up * 1.2f;
                case "Lamp": return Lamp;
                default: return Vector3.zero;
            }
        }

        static void Shot(Film f, string name, float start, float end, string aim, Vector3 at0, Vector3 at1, Vector3 aim0, Vector3 aim1, float fov0, float fov1, Ease ease = Ease.InOut)
        {
            var c = new Clip { Name = name, Start = start, Length = end - start, Aim = aim, Ease = ease };
            c.SetVector(0, at0); c.SetVector(3, at1); c.SetVector(6, aim0); c.SetVector(9, aim1); c.Data[12] = fov0; c.Data[13] = fov1;
            f["Camera"].Clips.Add(c);
        }

        public static Film Make()
        {
            var f = new Film { Length = 32f };
            f.Add("Camera", TrackKind.Shots); f.Add("Titles", TrackKind.Titles); f.Add("Fade", TrackKind.Fade); f.Add("Signals", TrackKind.Signals);
            var boat = f.Add("Boat", TrackKind.Curve); var keeper = f.Add("Keeper", TrackKind.Curve);
            var lamp = f.Add("Lamp", TrackKind.Curve); var sun = f.Add("Sun", TrackKind.Curve, -20f, 30f); var beam = f.Add("Beam", TrackKind.Curve, 0f, 1440f);

            Shot(f, "The island", 0f, 7.5f, "", new Vector3(-46f, 9f, -40f), new Vector3(-30f, 7f, -34f), new Vector3(2f, 7f, 2f), new Vector3(2f, 7.5f, 2f), 34f, 32f, Ease.Out);
            Shot(f, "The boat", 7.5f, 13f, "Boat", new Vector3(-62f, 2.6f, -4f), new Vector3(-52f, 2.2f, -13f), new Vector3(0f, 0.6f, 0f), new Vector3(0f, 1.2f, 0f), 30f, 38f);
            Shot(f, "The keeper", 13f, 19.5f, "Keeper", new Vector3(-6.5f, 5f, -7.5f), new Vector3(-1.5f, 5.2f, -7f), new Vector3(0f, 0.2f, 0f), new Vector3(0f, 0.9f, 0f), 32f, 36f);
            Shot(f, "The lamp", 18f, 24.5f, "Lamp", new Vector3(-7f, 13f, -13f), new Vector3(-12f, 22f, -15f), new Vector3(0f, -1f, 0f), new Vector3(0f, -1.5f, 0f), 34f, 40f);
            Shot(f, "Home", 23f, 32f, "", new Vector3(-20f, 3f, -34f), new Vector3(-37f, 13f, -46f), new Vector3(-4f, 5f, -4f), new Vector3(0f, 7f, 0f), 40f, 40f);

            void Say(string text, float a, float b) => f["Titles"].Clips.Add(new Clip { Name = text, Start = a, Length = b - a });
            Say("Every evening, the same hour.", 2f, 5.6f); Say("Somebody is late tonight.", 8.4f, 11.8f); Say("So he goes up early.", 14.2f, 17.2f); Say("There.", 20.6f, 22.4f);
            void Dark(float a, float b, float from, float to) { var c = new Clip { Name = from > to ? "In" : "Out", Start = a, Length = b - a }; c.Data[0] = from; c.Data[1] = to; f["Fade"].Clips.Add(c); }
            Dark(0f, 1.8f, 1f, 0f); Dark(29.6f, 31.7f, 0f, 1f);
            foreach (var (t, n) in new[] { (9.6f, "Bell"), (11.2f, "Bell"), (19.8f, "Lamp"), (25.4f, "Bell"), (28.2f, "Moor") }) f["Signals"].Signals.Add(new Signal { Time = t, Name = n });
            foreach (var (t, v) in new[] { (0f, 0f), (7f, 0.18f), (13f, 0.44f), (21f, 0.66f), (28.2f, 1f) }) boat.Curve.Keys.Add(new Key(t, v));
            foreach (var (t, v) in new[] { (13.2f, 0f), (18.8f, 1f) }) keeper.Curve.Keys.Add(new Key(t, v));
            foreach (var k in new[] { new Key(19.8f, 0f, Leave.Straight), new Key(20.1f, 0.55f, Leave.Straight), new Key(20.3f, 0.2f, Leave.Straight), new Key(20.8f, 1f) }) lamp.Curve.Keys.Add(k);
            foreach (var (t, v) in new[] { (0f, 13f), (12f, 5f), (20f, -5f), (32f, -14f) }) sun.Curve.Keys.Add(new Key(t, v));
            foreach (var k in new[] { new Key(20.4f, 180f), new Key(23f, 330f, Leave.Straight), new Key(32f, 990f) }) beam.Curve.Keys.Add(k);
            return f;
        }
    }
}
