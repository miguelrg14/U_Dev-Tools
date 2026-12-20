// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace DevTools.VisualDebug.Tests
{
    public class VisualDebugTests
    {
        [SetUp]
        public void Reset()
        {
            Draw.Live.Clear();
            Draw.Live.BeginFrame(0, 0f);
            Draw.Recorder = null;
            Draw.Persist = false;
        }

        [Test]
        public void AOneFrameShapeLastsItsFrameEvenWithTimeStopped()
        {
            Draw.Live.BeginFrame(10, 5f);
            Draw.Line(Vector3.zero, Vector3.one, Color.red);
            Draw.Live.BeginFrame(10, 5f); // a second pass in the same frame keeps it
            Assert.AreEqual(1, Draw.Live.Items.Count);
            Draw.Live.BeginFrame(11, 5f); // next frame, time paused: gone anyway
            Assert.AreEqual(0, Draw.Live.Items.Count);
        }

        [Test]
        public void ATimedShapeLastsItsDuration()
        {
            Draw.Live.BeginFrame(1, 10f);
            Draw.Point(Vector3.zero, Color.white, duration: 2f);
            Draw.Live.BeginFrame(100, 11.99f);
            Assert.AreEqual(1, Draw.Live.Items.Count);
            Draw.Live.BeginFrame(101, 12.01f);
            Assert.AreEqual(0, Draw.Live.Items.Count);
        }

        [Test]
        public void TenThousandShapesAFrameAllocateNothing()
        {
            void Frame(int f)
            {
                Draw.Live.BeginFrame(f, f / 60f);
                for (int i = 0; i < 10000; i++) Draw.Line(new Vector3(i, 0f), new Vector3(i, 1f), Color.green);
            }
            for (int f = 0; f < 5; f++) Frame(f); // let the list grow to its size
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 5; f < 65; f++) Frame(f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, allocated, "60 frames of 10 000 lines");
            Assert.AreEqual(10000, Draw.Live.Items.Count);
        }

        [Test]
        public void ARecordingKeepsEachStepAndFadesPersistedShapesIntoLaterOnes()
        {
            var recorder = new DebugRecorder();
            Draw.Recorder = recorder;
            recorder.Begin();
            Draw.Step("one");
            Draw.Persist = true;
            Draw.Point(Vector3.zero, Color.white);
            Draw.Persist = false;
            Draw.Line(Vector3.zero, Vector3.right, Color.red);
            Draw.Step("two");
            Draw.Line(Vector3.zero, Vector3.up, Color.blue);
            recorder.End();
            Draw.Line(Vector3.zero, Vector3.one, Color.green); // after the recording: live again

            Assert.AreEqual(2, recorder.Frames.Count);
            Assert.AreEqual(0, Draw.Live.Items.Count - 1, "only the last line went live");
            var visible = new List<(Command, bool)>();
            recorder.Visible(0, visible);
            Assert.AreEqual(2, visible.Count);
            recorder.Visible(1, visible);
            Assert.AreEqual(2, visible.Count, "the persisted point and frame two's line");
            Assert.AreEqual(Shape.Point, visible[0].Item1.Shape);
            Assert.IsTrue(visible[0].Item2, "drawn faded");
            Assert.IsFalse(visible[1].Item2);
        }

        [Test]
        public void ARecordingSurvivesSavingAndLoading()
        {
            var recorder = new DebugRecorder();
            Draw.Recorder = recorder;
            recorder.Begin();
            var random = new System.Random(2);
            var points = new List<Vector2>();
            for (int i = 0; i < 40; i++) points.Add(new Vector2((float)random.NextDouble() * 10f, (float)random.NextDouble() * 6f));
            ConvexHull.Build(points, out _);
            recorder.End();

            var stream = new MemoryStream();
            recorder.Save(stream);
            stream.Position = 0;
            var loaded = DebugRecorder.Load(stream);
            Debug.Log($"Recording: {recorder.Frames.Count} frames, {stream.Length / 1024f:0.0} KB");
            Assert.AreEqual(recorder.Frames.Count, loaded.Frames.Count);
            for (int f = 0; f < recorder.Frames.Count; f++)
            {
                Assert.AreEqual(recorder.Frames[f].Label, loaded.Frames[f].Label);
                CollectionAssert.AreEqual(recorder.Frames[f].Commands, loaded.Frames[f].Commands);
            }
            Assert.Throws<InvalidDataException>(() => DebugRecorder.Load(new MemoryStream(new byte[16])));
        }

        [Test]
        public void TheHullMatchesABruteForceHullAndPopsAtMostOncePerPoint()
        {
            var random = new System.Random(5);
            for (int trial = 0; trial < 100; trial++)
            {
                var unique = new HashSet<Vector2>();
                int n = 3 + random.Next(28);
                while (unique.Count < n) unique.Add(new Vector2(random.Next(24), random.Next(24)) * 0.25f);
                var points = new List<Vector2>(unique);
                var hull = ConvexHull.Build(points, out var stats);

                // Brute force: a point is a corner unless it lies in a closed triangle of three others
                var expected = new List<Vector2>();
                foreach (var p in points)
                    if (!InsideAnyTriangle(points, p)) expected.Add(p);
                CollectionAssert.AreEquivalent(expected, hull, $"trial {trial}");
                for (int i = 0; i < hull.Count; i++)
                    Assert.Greater(ConvexHull.Cross(hull[i], hull[(i + 1) % hull.Count], hull[(i + 2) % hull.Count]), 0f, "counter-clockwise, no collinear points");
                Assert.LessOrEqual(stats.Pops, 2 * n, "each point pops at most once per chain");
            }
        }

        static bool InsideAnyTriangle(List<Vector2> points, Vector2 p)
        {
            int n = points.Count;
            for (int i = 0; i < n; i++)
            for (int j = i; j < n; j++)
            for (int k = j; k < n; k++)
            {
                Vector2 a = points[i], b = points[j], c = points[k];
                if (a == p || b == p || c == p) continue;
                float d1 = ConvexHull.Cross(a, b, p), d2 = ConvexHull.Cross(b, c, p), d3 = ConvexHull.Cross(c, a, p);
                bool inside;
                if (d1 == 0f && d2 == 0f && d3 == 0f) // all on one line: inside if within their extent
                    inside = p.x >= Mathf.Min(a.x, Mathf.Min(b.x, c.x)) && p.x <= Mathf.Max(a.x, Mathf.Max(b.x, c.x)) &&
                             p.y >= Mathf.Min(a.y, Mathf.Min(b.y, c.y)) && p.y <= Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                else inside = d1 >= 0f && d2 >= 0f && d3 >= 0f || d1 <= 0f && d2 <= 0f && d3 <= 0f;
                if (inside) return true;
            }
            return false;
        }

        [Test]
        public void ArrowHeadsScaleWithShortArrowsAndStopGrowingOnLongOnes()
        {
            var (l, r) = Draw.ArrowHead(Vector3.zero, Vector3.right);
            Assert.AreEqual(0.7f, l.x, 1e-5f);
            Assert.AreEqual(0.15f, Mathf.Abs(l.y), 1e-5f, "half as wide as long");
            Assert.AreEqual(-l.y, r.y, 1e-5f, "one stroke each side");
            var (longL, _) = Draw.ArrowHead(Vector3.zero, Vector3.right * 10f);
            Assert.AreEqual(10f - 0.35f, longL.x, 1e-4f, "capped head length");
        }
    }
}
