// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace DevTools.FrameProfiler.Tests
{
    public class FrameProfilerTests
    {
        /// <summary> A clock that moves only when told to, one tick a microsecond </summary>
        sealed class FakeClock
        {
            public long Now;
            public void Wait(double ms) => Now += (long)Math.Round(ms * 1000);
        }

        static Recorder Fake(FakeClock clock, int capacity = 600) => new Recorder(capacity, () => clock.Now, 1_000_000, () => 0, () => 0);

        [Test]
        public void NestedSectionsMakeATreeWithSelfTimes()
        {
            var c = new FakeClock();
            var r = Fake(c);
            r.Begin("Update");
            c.Wait(1);
            for (int k = 0; k < 3; k++)
            {
                r.Begin("Physics");
                c.Wait(2);
                r.Begin("Contacts");
                c.Wait(0.5);
                r.End();
                r.End();
            }
            c.Wait(1);
            r.End();
            r.Begin("Render");
            c.Wait(4);
            r.End();
            r.EndFrame(16f);

            var tree = r.Tree(r.Last, r.LastCount);
            string Name(Node n) => r.Names[n.Marker];
            CollectionAssert.AreEqual(new[] { "Update", "Physics", "Contacts", "Render" }, tree.Select(Name).ToArray());
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 0 }, tree.Select(n => n.Depth).ToArray());
            var physics = tree[1];
            Assert.AreEqual(3, physics.Calls);
            Assert.AreEqual(7.5, physics.Total, 1e-9);
            Assert.AreEqual(6.0, physics.Self, 1e-9);
            Assert.AreEqual(9.5, tree[0].Total, 1e-9);
            Assert.AreEqual(2.0, tree[0].Self, 1e-9);
            Assert.AreEqual(13.5f, r.Work(0), 1e-4f);
        }

        [Test]
        public void AnUnclosedSectionIsClosedAndCounted()
        {
            var c = new FakeClock();
            var r = Fake(c);
            r.Begin("Open");
            c.Wait(3);
            r.End();
            r.End(); // one too many
            r.Begin("Forgotten");
            c.Wait(2);
            r.EndFrame(10f);
            Assert.AreEqual(2, r.Unbalanced);
            Assert.AreEqual(2, r.LastCount);
            Assert.AreEqual(5f, r.Work(0), 1e-4f);
        }

        [Test]
        public void TheHistoryKeepsTheLastFramesInOrder()
        {
            var r = Fake(new FakeClock(), capacity: 8);
            for (int i = 1; i <= 20; i++) r.EndFrame(i);
            Assert.AreEqual(8, r.Kept);
            Assert.AreEqual(20f, r.Total(0));
            Assert.AreEqual(13f, r.Total(7));
        }

        [Test]
        public void PercentilesAndOnePercentLow()
        {
            var r = Fake(new FakeClock(), capacity: 200);
            for (int i = 1; i <= 100; i++) r.EndFrame(i); // 1 to 100 ms
            Assert.AreEqual(50.5f, r.Percentile(50f, 100), 1e-4f);
            Assert.AreEqual(99.01f, r.Percentile(99f, 100), 1e-3f);
            Assert.AreEqual(1f, r.Percentile(0f, 100), 1e-4f);
            // The slowest 1 % of 100 frames is the single frame of 100 ms: 10 fps
            Assert.AreEqual(10f, r.OnePercentLow(100), 1e-4f);
        }

        [Test]
        public void ASpikeStandsOutFromTheFramesBeforeIt()
        {
            var r = Fake(new FakeClock());
            var rand = new Random(1);
            for (int i = 0; i < 60; i++) r.EndFrame(16f + (float)rand.NextDouble());
            Assert.IsFalse(r.IsSpike(0));
            r.EndFrame(45f);
            Assert.IsTrue(r.IsSpike(0));
            r.EndFrame(16.5f);
            Assert.IsFalse(r.IsSpike(0));
            Assert.IsTrue(r.IsSpike(1));
        }

        [Test]
        public void MeasuringAllocatesNothingOnceWarm()
        {
            var r = new Recorder();
            int id = r.Id("Hot");
            void Frame()
            {
                for (int i = 0; i < 200; i++)
                    using (r.Measure("Hot"))
                        r.Begin(id);
                r.EndFrame(16f);
            }
            for (int k = 0; k < 5; k++) Frame();
            // Unity's allocation counter for this thread: the heap is shared with the editor's other threads
            Assert.That(() => { for (int k = 0; k < 50; k++) Frame(); }, Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void ItSeesWhoAllocates()
        {
            // A collection in the middle shrinks the heap and hides what was allocated, so that round is measured again
            for (int round = 0; round < 10; round++)
            {
                System.GC.Collect();
                int collections = System.GC.CollectionCount(0);
                var r = new Recorder();
                List<string> keep = null;
                using (r.Measure("Clean"))
                {
                    int sum = 0;
                    for (int i = 0; i < 1000; i++) sum += i;
                }
                using (r.Measure("Dirty")) keep = Enumerable.Range(0, 5000).Select(i => "item " + i).ToList();
                r.EndFrame(16f);
                if (System.GC.CollectionCount(0) != collections) continue;
                var tree = r.Tree(r.Last, r.LastCount);
                long clean = tree.First(n => r.Names[n.Marker] == "Clean").Allocated, dirty = tree.First(n => r.Names[n.Marker] == "Dirty").Allocated;
                Assert.Greater(dirty, 20_000);
                // The heap is shared, so another thread may add a little to the clean section, never as much
                Assert.Less(clean, dirty / 10);
                Assert.AreEqual(5000, keep.Count);
                return;
            }
            Assert.Fail("a collection in every one of the ten rounds");
        }

        [Test]
        public void TheRealClockMeasuresTime()
        {
            var r = new Recorder();
            using (r.Measure("Wait"))
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.Elapsed.TotalMilliseconds < 3) { }
            }
            r.EndFrame(16f);
            Assert.GreaterOrEqual(r.Ms(r.Last[0]), 3.0);
            Assert.Less(r.Ms(r.Last[0]), 15.0, "a busy runner may be slow, not that slow");
        }

        [Test]
        public void TheCheapWaysOfTheTownAllocateNothing()
        {
            var r = new Recorder();
            var town = new Town(1, r) { Autosave = false };
            town.Resize(300);
            for (int i = 0; i < 120; i++)
            {
                town.Step(1f / 60f);
                r.EndFrame(16f);
            }
            Assert.That(() =>
            {
                for (int i = 0; i < 60; i++)
                {
                    town.Step(1f / 60f);
                    r.EndFrame(16f);
                }
            }, Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void TheGridFindsTheSameNeighboursForLess()
        {
            // Same walkers, same step: the grid and the pair loop push everyone the same way, up to the order of the sums
            var a = new Town(3, new Recorder()) { GridNeighbours = true, Autosave = false, PathsPerFrame = 0 };
            var b = new Town(3, new Recorder()) { GridNeighbours = false, Autosave = false, PathsPerFrame = 0 };
            a.Resize(400);
            b.Resize(400);
            a.Step(1f / 60f);
            b.Step(1f / 60f);
            int pushed = 0;
            for (int i = 0; i < 400; i++)
            {
                Assert.AreEqual(0f, (a.Velocity[i] - b.Velocity[i]).magnitude, 1e-5f);
                if (a.Velocity[i].sqrMagnitude > 0f) pushed++;
            }
            Assert.Greater(pushed, 20);
        }

        [Test]
        public void TheCostlyWaysAllocate()
        {
            var r = new Recorder();
            var town = new Town(1, r) { Autosave = false, PooledLabels = false };
            town.Resize(300);
            town.Step(1f / 60f);
            Assert.That(() => town.Step(1f / 60f), Is.AllocatingGCMemory());
            Assert.AreEqual("#7 " + town.Route[7].Count + " steps", town.LabelOf(7));
        }

        [Test]
        public void BothSavesWriteTheSameAndTheBuilderIsFaster()
        {
            var town = new Town(2, new Recorder()) { PathsPerFrame = 40 };
            town.Resize(1500);
            for (int i = 0; i < 40; i++) town.Step(1f / 60f);
            double Time(bool builder)
            {
                town.BuilderSave = builder;
                town.Save();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                town.Save();
                return sw.Elapsed.TotalMilliseconds;
            }
            double slow = Time(false);
            int length = town.LastSave;
            double fast = Time(true);
            TestContext.WriteLine($"1,500 walkers, {length} characters: adding strings {slow:0.0} ms, builder {fast:0.0} ms");
            Assert.AreEqual(length, town.LastSave);
            Assert.Greater(slow, 2 * fast, $"adding strings {slow:0.0} ms, builder {fast:0.0} ms");
        }

        [Test]
        public void PathsGoAroundWalls()
        {
            var t = new Town(5, new Recorder());
            var route = new List<int>();
            int from = Town.Cell(new UnityEngine.Vector2(2.5f, 2.5f)), to = Town.Cell(new UnityEngine.Vector2(60.5f, 60.5f));
            Assert.IsTrue(t.Search(from, to, route));
            Assert.AreEqual(to, route[0]);
            Assert.IsFalse(route.Any(c => t.Wall[c]));
            // Four ways on a grid: never shorter than the Manhattan distance
            Assert.GreaterOrEqual(route.Count, 58 + 58);
            for (int k = 1; k < route.Count; k++)
                Assert.AreEqual(1, Math.Abs(route[k] % Town.Size - route[k - 1] % Town.Size) + Math.Abs(route[k] / Town.Size - route[k - 1] / Town.Size));
        }
    }
}
