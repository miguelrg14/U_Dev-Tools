// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DevTools.Timeline.Tests
{
    public class TimelineTests
    {
        static Pose Eye(Film f, float t) => f.Camera(t, (who, time) => Keeper.Where(f, who, time));

        static void Same(Film a, Film b, float within = 0.002f)
        {
            for (float t = 0f; t <= a.Length; t += 0.037f)
            {
                Pose p = Eye(a, t), q = Eye(b, t);
                Assert.That((p.At - q.At).magnitude + (p.Aim - q.Aim).magnitude + Mathf.Abs(p.Fov - q.Fov), Is.LessThan(within), $"at {t}");
                Assert.That(b.Dark(t), Is.EqualTo(a.Dark(t)).Within(0.001f), $"at {t}");
            }
        }

        [Test]
        public void ACurve_GoesThroughItsKeys_AndNeverBeyondThem()
        {
            var random = new System.Random(1);
            for (int n = 0; n < 300; n++)
            {
                var c = new Curve(); float t = 0f;
                for (int i = 0; i < 8; i++) { c.Keys.Add(new Key(t, (float)random.NextDouble() * 10f, n % 3 == 0 ? (Leave)random.Next(3) : Leave.Smooth)); t += 0.1f + (float)random.NextDouble() * 3f; }
                for (int i = 0; i + 1 < 8; i++)
                {
                    Key a = c.Keys[i], b = c.Keys[i + 1];
                    Assert.That(c.At(a.Time), Is.EqualTo(a.Value).Within(1e-4f));
                    for (int k = 0; k < 30; k++) Assert.That(c.At(Mathf.Lerp(a.Time, b.Time, k / 30f)), Is.InRange(Mathf.Min(a.Value, b.Value) - 1e-3f, Mathf.Max(a.Value, b.Value) + 1e-3f));
                }
            }
        }

        [Test]
        public void TheCameraNeverJumpsInsideAMix_AndCutsWhereShotsOnlyTouch()
        {
            var f = Keeper.Make();
            float Jump(float t) => (Eye(f, t + 0.002f).At - Eye(f, t - 0.002f).At).magnitude;
            Assert.That(Jump(7.5f), Is.GreaterThan(5f), "a cut");
            for (float t = 17.5f; t < 25f; t += 0.01f) Assert.That(Jump(t), Is.LessThan(0.25f), $"mixing at {t}");
        }

        [Test]
        public void CuttingAClip_LeavesTheFilmAsItWas()
        {
            var f = Keeper.Make();
            int cuts = 0;
            foreach (float t in new[] { 1f, 3.3f, 9.7f, 15.1f, 21f, 27.4f, 29.9f, 30.8f }) { if (f.Split(f["Camera"], t)) cuts++; if (f.Split(f["Fade"], t)) cuts++; }
            Assert.That(cuts, Is.GreaterThan(7));
            Same(Keeper.Make(), f);
        }

        /// <summary> No more than two shots at once, in order; and nothing else overlaps </summary>
        static void Sound(Film f)
        {
            foreach (var t in f.Tracks)
            {
                for (int i = 0; i < t.Clips.Count; i++)
                {
                    var c = t.Clips[i];
                    Assert.That(c.Start, Is.GreaterThanOrEqualTo(-1e-3f)); Assert.That(c.End, Is.LessThanOrEqualTo(f.Length + 1e-3f)); Assert.That(c.Length, Is.GreaterThan(0.2f));
                    if (i > 0) Assert.That(c.Start, Is.GreaterThanOrEqualTo(t.Kind == TrackKind.Shots ? t.Clips[i - 1].Start : t.Clips[i - 1].End - 1e-3f));
                    if (i > 0 && t.Kind == TrackKind.Shots) Assert.That(c.End, Is.GreaterThanOrEqualTo(t.Clips[i - 1].End - 1e-3f));
                    if (i > 1) Assert.That(c.Start, Is.GreaterThanOrEqualTo(t.Clips[i - 2].End - 1e-3f));
                }
                for (int i = 1; i < t.Curve.Keys.Count; i++) Assert.That(t.Curve.Keys[i].Time, Is.GreaterThan(t.Curve.Keys[i - 1].Time));
            }
        }

        static void Edit(Film f, System.Random random)
        {
            float R(float a, float b) => a + (b - a) * (float)random.NextDouble();
            var t = f.Tracks[random.Next(f.Tracks.Count)];
            if (t.Kind == TrackKind.Signals) return;
            if (t.Kind == TrackKind.Curve)
            {
                if (random.Next(3) == 0) t.Curve.Set(new Key(R(0f, f.Length), R(t.Low, t.High))); else t.Curve.Move(random.Next(t.Curve.Keys.Count), R(-5f, f.Length + 5f), R(t.Low, t.High), f.Length);
                return;
            }
            int i = t.Clips.Count > 0 ? random.Next(t.Clips.Count) : -1;
            switch (random.Next(6))
            {
                case 0: if (i >= 0) f.Move(t, i, R(-5f, f.Length + 5f)); break;
                case 1: if (i >= 0) f.TrimStart(t, i, R(-5f, f.Length + 5f)); break;
                case 2: if (i >= 0) f.TrimEnd(t, i, R(-5f, f.Length + 5f)); break;
                case 3: f.Split(t, R(0f, f.Length)); break;
                case 4: if (i >= 0 && t.Clips.Count > 2) f.Remove(t, i, random.Next(2) == 0); break;
                default: f.Insert(t, R(0f, f.Length), R(0.3f, 4f)); break;
            }
        }

        [Test]
        public void WhateverIsDoneToIt_TheFilmStaysSound()
        {
            for (int seed = 0; seed < 40; seed++)
            {
                var f = Keeper.Make(); var random = new System.Random(seed);
                for (int k = 0; k < 250; k++) { Edit(f, random); Sound(f); }
            }
        }

        [Test]
        public void UndoingEverything_GoesBackToTheStart_AndRedoingToTheEnd()
        {
            var f = Keeper.Make(); var h = new History(); var random = new System.Random(5);
            string start = f.Save();
            for (int k = 0; k < 120; k++) { h.Record(f); Edit(f, random); }
            string end = f.Save();
            while (h.Past > 0) f = h.Undo(f);
            Assert.That(f.Save(), Is.EqualTo(start));
            while (h.Future > 0) f = h.Redo(f);
            Assert.That(f.Save(), Is.EqualTo(end));
        }

        [Test]
        public void AsText_NothingIsLost()
        {
            var f = Keeper.Make();
            f["Titles"].Clips[0].Name = "A | bar, a \\ and\ntwo lines";
            var back = Film.Load(f.Save());
            Assert.That(back.Save(), Is.EqualTo(f.Save()));
            Assert.That(back["Titles"].Clips[0].Name, Is.EqualTo(f["Titles"].Clips[0].Name));
            Same(f, back, 1e-5f);
            Assert.Throws<FormatException>(() => Film.Load("a letter to somebody"));
        }

        [Test]
        public void EachSignalFiresOnce_HoweverLongTheFrames([Values(0.004f, 0.0167f, 0.11f, 0.9f)] float frame)
        {
            var f = Keeper.Make(); var fired = new List<Signal>();
            f["Signals"].Signals.Add(new Signal { Time = 0f, Name = "Bell" }); f["Signals"].Signals.Add(new Signal { Time = f.Length, Name = "Bell" });
            float time = 0f; int laps = 0;
            while (laps < 3) { float before = time; time += frame; if (time >= f.Length) { time -= f.Length; laps++; } f.Fired(before, time, fired); }
            var times = new Dictionary<Signal, int>();
            foreach (var s in fired) { times.TryGetValue(s, out int n); times[s] = n + 1; }
            foreach (var s in f["Signals"].Signals) Assert.That(times[s], Is.InRange(s.Time > 0f && s.Time < 1f ? 2 : 3, 4), $"{s.Name} at {s.Time}");
            foreach (var s in f["Signals"].Signals) if (s.Time > 1f && s.Time < f.Length - 1f) Assert.That(times[s], Is.EqualTo(3));
        }

        [Test]
        public void ClosingTheGap_BringsTheRestForward()
        {
            var f = Keeper.Make(); var t = f["Titles"];
            float second = t.Clips[1].Start, third = t.Clips[2].Start - t.Clips[1].Start;
            f.Remove(t, 1, true);
            Assert.That(t.Clips[1].Start, Is.EqualTo(second).Within(1e-4f));
            Assert.That(third, Is.GreaterThan(0f));
            Sound(f);
        }

        [Test]
        public void EdgesCatchWithinReach_AndNotBeyond()
        {
            var f = Keeper.Make();
            Assert.That(f.Snap(7.6f, 0.2f, 0f), Is.EqualTo(7.5f));
            Assert.That(f.Snap(6.1f, 0.2f, 0f), Is.EqualTo(6.1f));
            Assert.That(f.Snap(6.1f, 0.2f, 6.2f), Is.EqualTo(6.2f), "the playhead too");
        }
    }
}
