// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace DevTools.Timeline
{
    public enum TrackKind { Shots, Titles, Fade, Signals, Curve }
    public enum Ease { Linear, InOut, In, Out }

    /// <summary> A stretch of time on a track. What the numbers mean depends on the track </summary>
    public sealed class Clip
    {
        public string Name = "";
        public float Start, Length;
        public Ease Ease = Ease.InOut;
        /// <summary> Which part of its movement it plays: cutting a clip in two gives half to each </summary>
        public float From, To = 1f;
        /// <summary> Shots: position at both ends (6), aim at both ends (6), and field of view (2). Fades: darkness at both ends </summary>
        public float[] Data = new float[14];
        /// <summary> Shots: who the aim is measured from. Empty: the world </summary>
        public string Aim = "";
        public float End => Start + Length;

        public float Along(float time)
        {
            float t = Mathf.Lerp(From, To, Length <= 0f ? 0f : (time - Start) / Length);
            switch (Ease)
            {
                case Ease.InOut: return t * t * (3f - 2f * t);
                case Ease.In: return t * t;
                case Ease.Out: return t * (2f - t);
                default: return t;
            }
        }

        public Vector3 Vector(int at, float t) => Vector3.Lerp(new Vector3(Data[at], Data[at + 1], Data[at + 2]), new Vector3(Data[at + 3], Data[at + 4], Data[at + 5]), t);
        public void SetVector(int at, Vector3 v) { Data[at] = v.x; Data[at + 1] = v.y; Data[at + 2] = v.z; }
        public Clip Copy() { var c = (Clip)MemberwiseClone(); c.Data = (float[])Data.Clone(); return c; }
    }

    public sealed class Signal { public float Time; public string Name; }

    public sealed class Track
    {
        public string Name;
        public TrackKind Kind;
        public readonly List<Clip> Clips = new List<Clip>();
        public readonly List<Signal> Signals = new List<Signal>();
        public readonly Curve Curve = new Curve();
        public float Low, High = 1f;
    }

    /// <summary> Where the camera is, where it looks and how wide </summary>
    public struct Pose
    {
        public Vector3 At, Aim;
        public float Fov;
        public static Pose Mix(Pose a, Pose b, float t) => new Pose { At = Vector3.Lerp(a.At, b.At, t), Aim = Vector3.Lerp(a.Aim, b.Aim, t), Fov = Mathf.Lerp(a.Fov, b.Fov, t) };
    }

    /// <summary>
    ///     A film as data. Everything on screen is asked for by time and nothing is remembered between frames, so jumping to
    ///     a moment and playing up to it give the same picture
    /// </summary>
    public sealed class Film
    {
        public const float Least = 0.25f;
        public float Length = 30f;
        public readonly List<Track> Tracks = new List<Track>();

        public Track this[string name] { get { foreach (var t in Tracks) if (t.Name == name) return t; return null; } }

        public Track Add(string name, TrackKind kind, float low = 0f, float high = 1f) { var t = new Track { Name = name, Kind = kind, Low = low, High = high }; Tracks.Add(t); return t; }

        // ───────────────────────────── Asking ─────────────────────────────

        public float Value(string track, float time) => this[track].Curve.At(time);

        /// <param name="where"> Where somebody is at a time, for shots that follow them </param>
        public Pose Camera(float time, Func<string, float, Vector3> where)
        {
            var clips = this["Camera"].Clips;
            if (clips.Count == 0) return new Pose { At = new Vector3(0f, 10f, -30f), Fov = 45f };
            Pose Of(Clip c)
            {
                float t = c.Along(Mathf.Clamp(time, c.Start, c.End));
                return new Pose { At = c.Vector(0, t), Aim = c.Vector(6, t) + (c.Aim == "" ? Vector3.zero : where(c.Aim, time)), Fov = Mathf.Lerp(c.Data[12], c.Data[13], t) };
            }
            int last = 0;
            for (int i = 0; i < clips.Count; i++) if (clips[i].Start <= time) last = i;
            var pose = Of(clips[last]);
            if (last > 0 && clips[last - 1].End > time)
            {
                // Two at once: from one to the other
                float t = Mathf.InverseLerp(clips[last].Start, clips[last - 1].End, time);
                pose = Pose.Mix(Of(clips[last - 1]), pose, t * t * (3f - 2f * t));
            }
            return pose;
        }

        /// <summary> 0: nothing covers the picture, 1: black. After a fade it stays as it left it </summary>
        public float Dark(float time)
        {
            var clips = this["Fade"].Clips;
            float dark = clips.Count > 0 ? clips[0].Data[0] : 0f;
            foreach (var c in clips) if (c.Start <= time) dark = Mathf.Lerp(c.Data[0], c.Data[1], c.Along(Mathf.Min(time, c.End)));
            return dark;
        }

        public string Title(float time, out float seen)
        {
            foreach (var c in this["Titles"].Clips)
                if (time >= c.Start && time < c.End) { seen = Mathf.Clamp01(Mathf.Min(time - c.Start, c.End - time) / 0.35f); return c.Name; }
            seen = 0f;
            return null;
        }

        /// <summary> Seconds since a signal last fired, or a very long time </summary>
        public float Since(string signal, float time)
        {
            float best = 1e6f;
            foreach (var s in this["Signals"].Signals) if (s.Name == signal && s.Time <= time) best = Mathf.Min(best, time - s.Time);
            return best;
        }

        /// <summary> What fires while playing from one moment to the next, both given: each signal once, however long the frame. Going round the end counts too </summary>
        public void Fired(float from, float to, List<Signal> into)
        {
            foreach (var t in Tracks)
                foreach (var s in t.Signals)
                    if (from <= to ? s.Time > from && s.Time <= to : s.Time > from || s.Time <= to) into.Add(s);
        }

        // ───────────────────────────── Changing ─────────────────────────────

        /// <summary> How far each end of a clip can go. Shots may overlap with the next one, and never with the one after </summary>
        public void Room(Track track, int i, out float startLow, out float startHigh, out float endLow, out float endHigh)
        {
            var c = track.Clips; var me = c[i];
            startLow = 0f; endHigh = Length; startHigh = me.End - Least; endLow = me.Start + Least;
            if (track.Kind == TrackKind.Shots)
            {
                if (i > 0) { startLow = c[i - 1].Start + Least; endLow = Mathf.Max(endLow, c[i - 1].End + Least); }
                if (i > 1) startLow = Mathf.Max(startLow, c[i - 2].End);
                if (i + 1 < c.Count) { endHigh = c[i + 1].End - Least; startHigh = Mathf.Min(startHigh, c[i + 1].Start - Least); }
                if (i + 2 < c.Count) endHigh = Mathf.Min(endHigh, c[i + 2].Start);
            }
            else
            {
                if (i > 0) startLow = c[i - 1].End;
                if (i + 1 < c.Count) endHigh = c[i + 1].Start;
            }
        }

        public void Move(Track track, int i, float start)
        {
            var c = track.Clips[i];
            Room(track, i, out float a, out _, out _, out float d);
            // Both ends move together, so what limits one limits the other
            float lo = a, hi = d - c.Length;
            if (track.Kind == TrackKind.Shots)
            {
                if (i > 0) lo = Mathf.Max(lo, track.Clips[i - 1].End + Least - c.Length);
                if (i + 1 < track.Clips.Count) hi = Mathf.Min(hi, track.Clips[i + 1].Start - Least);
            }
            if (lo <= hi) c.Start = Mathf.Clamp(start, lo, hi);
        }

        public void TrimStart(Track track, int i, float start)
        {
            var c = track.Clips[i]; float end = c.End;
            Room(track, i, out float a, out float b, out _, out _);
            if (a > b) return;
            c.Start = Mathf.Clamp(start, a, b); c.Length = end - c.Start;
        }

        public void TrimEnd(Track track, int i, float end)
        {
            var c = track.Clips[i];
            Room(track, i, out _, out _, out float a, out float b);
            if (a > b) return;
            c.Length = Mathf.Clamp(end, a, b) - c.Start;
        }

        /// <summary> Cuts a clip in two. The film stays exactly as it was </summary>
        public bool Split(Track track, float time)
        {
            for (int i = 0; i < track.Clips.Count; i++)
            {
                var c = track.Clips[i];
                if (time < c.Start + Least || time > c.End - Least) continue;
                // Not in the middle of a mix: three shots would play at once
                if (track.Kind == TrackKind.Shots && (i > 0 && track.Clips[i - 1].End > time - Least || i + 1 < track.Clips.Count && track.Clips[i + 1].Start < time + Least)) continue;
                var second = c.Copy();
                float cut = Mathf.Lerp(c.From, c.To, (time - c.Start) / c.Length), end = c.End;
                c.Length = time - c.Start; c.To = cut;
                second.Start = time; second.Length = end - time; second.From = cut;
                track.Clips.Insert(i + 1, second);
                return true;
            }
            return false;
        }

        /// <summary> Takes a clip out. With ripple, what comes after moves back to fill the gap </summary>
        public void Remove(Track track, int i, bool ripple)
        {
            var c = track.Clips[i];
            float from = i > 0 ? Mathf.Max(c.Start, track.Clips[i - 1].End) : c.Start, gap = i + 1 < track.Clips.Count ? track.Clips[i + 1].Start - from : 0f;
            track.Clips.RemoveAt(i);
            if (ripple && gap > 0f) for (int k = i; k < track.Clips.Count; k++) track.Clips[k].Start -= gap;
            if (track.Kind == TrackKind.Shots && i > 1 && i < track.Clips.Count && track.Clips[i - 2].End > track.Clips[i].Start) track.Clips[i - 2].Length = track.Clips[i].Start - track.Clips[i - 2].Start;
        }

        /// <summary> A new clip in the first free place from a time on. Null if there is none </summary>
        public Clip Insert(Track track, float time, float length)
        {
            int i = 0;
            while (i < track.Clips.Count && track.Clips[i].End <= time + 1e-4f) i++;
            float start = i > 0 ? Mathf.Max(time, track.Clips[i - 1].End) : time;
            while (i < track.Clips.Count && track.Clips[i].Start - start < Least) { start = Mathf.Max(start, track.Clips[i].End); i++; }
            float room = (i < track.Clips.Count ? track.Clips[i].Start : Length) - start;
            if (room < Least) return null;
            var c = new Clip { Start = start, Length = Mathf.Min(length, room) };
            track.Clips.Insert(i, c);
            return c;
        }

        /// <summary> The nearest edge, key or signal within reach, or the time as it was </summary>
        public float Snap(float time, float reach, float head, Clip not = null)
        {
            float best = reach, to = time;
            void Try(float t) { float d = Mathf.Abs(t - time); if (d < best) { best = d; to = t; } }
            Try(head); Try(0f); Try(Length);
            foreach (var t in Tracks)
            {
                foreach (var c in t.Clips) if (c != not) { Try(c.Start); Try(c.End); }
                foreach (var s in t.Signals) Try(s.Time);
                foreach (var k in t.Curve.Keys) Try(k.Time);
            }
            return to;
        }

        // ───────────────────────────── As text ─────────────────────────────

        static string F(float v) => v.ToString("R", CultureInfo.InvariantCulture);
        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        static string Quote(string s) => (s ?? "").Replace("\\", "\\\\").Replace("|", "\\p").Replace("\n", "\\n");
        static string Unquote(string s)
        {
            var o = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '\\' || i + 1 == s.Length) { o.Append(s[i]); continue; }
                char c = s[++i]; o.Append(c == 'p' ? '|' : c == 'n' ? '\n' : c);
            }
            return o.ToString();
        }

        /// <summary> One thing on each line, so that two versions can be compared </summary>
        public string Save()
        {
            var o = new StringBuilder();
            o.Append("film|").Append(F(Length)).Append('\n');
            foreach (var t in Tracks)
            {
                o.Append("track|").Append(Quote(t.Name)).Append('|').Append(t.Kind).Append('|').Append(F(t.Low)).Append('|').Append(F(t.High)).Append('\n');
                foreach (var c in t.Clips)
                {
                    o.Append(" clip|").Append(Quote(c.Name)).Append('|').Append(F(c.Start)).Append('|').Append(F(c.Length)).Append('|').Append(c.Ease).Append('|').Append(F(c.From)).Append('|').Append(F(c.To)).Append('|').Append(Quote(c.Aim)).Append('|');
                    int n = c.Data.Length;
                    while (n > 0 && c.Data[n - 1] == 0f) n--;
                    for (int i = 0; i < n; i++) o.Append(i > 0 ? " " : "").Append(F(c.Data[i]));
                    o.Append('\n');
                }
                foreach (var s in t.Signals) o.Append(" signal|").Append(Quote(s.Name)).Append('|').Append(F(s.Time)).Append('\n');
                foreach (var k in t.Curve.Keys) o.Append(" key|").Append(F(k.Time)).Append('|').Append(F(k.Value)).Append('|').Append(k.Leave).Append('\n');
            }
            return o.ToString();
        }

        public static Film Load(string text)
        {
            var film = new Film(); Track track = null;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                var p = line.Split('|');
                switch (p[0])
                {
                    case "film": film.Length = F(p[1]); break;
                    case "track": track = film.Add(Unquote(p[1]), (TrackKind)Enum.Parse(typeof(TrackKind), p[2]), F(p[3]), F(p[4])); break;
                    case "clip":
                        var c = new Clip { Name = Unquote(p[1]), Start = F(p[2]), Length = F(p[3]), Ease = (Ease)Enum.Parse(typeof(Ease), p[4]), From = F(p[5]), To = F(p[6]), Aim = Unquote(p[7]) };
                        if (p[8].Length > 0) { var d = p[8].Split(' '); for (int i = 0; i < d.Length; i++) c.Data[i] = F(d[i]); }
                        track.Clips.Add(c); break;
                    case "signal": track.Signals.Add(new Signal { Name = Unquote(p[1]), Time = F(p[2]) }); break;
                    case "key": track.Curve.Keys.Add(new Key(F(p[1]), F(p[2]), (Leave)Enum.Parse(typeof(Leave), p[3]))); break;
                    default: throw new FormatException("Not a line of a film: " + line);
                }
            }
            return film;
        }
    }

    /// <summary> Undo and redo by keeping whole films as text: a couple of kilobytes each, and nothing to get wrong </summary>
    public sealed class History
    {
        readonly List<string> past = new List<string>(), future = new List<string>();
        public int Past => past.Count;
        public int Future => future.Count;

        /// <summary> Call it before a change, or at the start of a drag </summary>
        public void Record(Film film)
        {
            string now = film.Save();
            if (past.Count > 0 && past[past.Count - 1] == now) return;
            past.Add(now); future.Clear();
            if (past.Count > 200) past.RemoveAt(0);
        }

        public Film Undo(Film film) => Step(film, past, future);
        public Film Redo(Film film) => Step(film, future, past);

        static Film Step(Film film, List<string> from, List<string> to)
        {
            string now = film.Save();
            // A drag that ended where it began left a copy of the present
            while (from.Count > 0 && from[from.Count - 1] == now) from.RemoveAt(from.Count - 1);
            if (from.Count == 0) return film;
            to.Add(now);
            var film2 = Film.Load(from[from.Count - 1]);
            from.RemoveAt(from.Count - 1);
            return film2;
        }
    }
}
