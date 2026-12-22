// Miguel Rodríguez Gallego
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DevTools.LevelBrush.Tests
{
    public class LevelBrushTests
    {
        static List<Palette> Types() => new List<Palette>
        {
            new Palette { Name = "Tree", Spacing = 3f, MaxSlope = 25f, MinHeight = 0f, MaxHeight = 9f },
            new Palette { Name = "Rock", Spacing = 1.5f, MaxSlope = 60f, AlignToGround = true },
            new Palette { Name = "Bush", Spacing = 1f, MaxSlope = 35f },
        };

        static Placement Make(int seed = 1) => new Placement(new Heightfield(129, 64f, 3), Types(), seed);

        static void Scribble(Placement p, int strokes, int seed)
        {
            var random = new System.Random(seed);
            for (int s = 0; s < strokes; s++)
            {
                var c = new Vector3((float)random.NextDouble() * 56f - 28f, 0f, (float)random.NextDouble() * 56f - 28f);
                p.Paint(c, 2f + (float)random.NextDouble() * 6f, random.Next(3));
            }
        }

        [Test]
        public void TheGroundIsReadBetweenSamples()
        {
            var g = new Heightfield(33, 32f, 1);
            // On a sample the height is the sample; halfway it is the mean of the two
            Assert.AreEqual(g.Sample(4, 7), g.Height(-16f + 4f, -16f + 7f), 1e-4f);
            Assert.AreEqual((g.Sample(4, 7) + g.Sample(5, 7)) * 0.5f, g.Height(-16f + 4.5f, -16f + 7f), 1e-4f);
            // The normal leans away from the uphill side, measured over the same cell either side
            for (int k = 0; k < 50; k++)
            {
                float x = -14f + k * 0.55f, z = 3f;
                var n = g.Normal(x, z);
                float dx = g.Height(x + 1f, z) - g.Height(x - 1f, z);
                if (Mathf.Abs(dx) > 1e-3f) Assert.AreEqual(-Mathf.Sign(dx), Mathf.Sign(n.x));
                Assert.Greater(n.y, 0f);
            }
        }

        [Test]
        public void ARayStopsOnTheGround()
        {
            var g = new Heightfield(129, 64f, 2);
            var random = new System.Random(4);
            for (int k = 0; k < 200; k++)
            {
                var origin = new Vector3((float)random.NextDouble() * 40f - 20f, 60f, (float)random.NextDouble() * 40f - 20f);
                var target = new Vector3((float)random.NextDouble() * 50f - 25f, 0f, (float)random.NextDouble() * 50f - 25f);
                target.y = g.Height(target.x, target.z);
                var hit = g.Raycast(origin, target - origin);
                Assert.IsTrue(hit.HasValue);
                Assert.AreEqual(g.Height(hit.Value.x, hit.Value.z), hit.Value.y, 1e-3f);
                // Nothing on the way was under the ground
                for (float t = 0f; t < (hit.Value - origin).magnitude - 0.05f; t += 0.05f)
                {
                    var p = origin + (target - origin).normalized * t;
                    Assert.Greater(p.y, g.Height(p.x, p.z) - 2e-3f);
                }
            }
            Assert.IsFalse(g.Raycast(new Vector3(0f, 60f, 0f), Vector3.up).HasValue);
        }

        [Test]
        public void NothingStandsTooCloseToAnything()
        {
            var p = Make();
            Scribble(p, 300, 1);
            Assert.Greater(p.Instances.Count, 500);
            var all = p.Instances;
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                {
                    float dx = all[i].Position.x - all[j].Position.x, dz = all[i].Position.z - all[j].Position.z;
                    Assert.GreaterOrEqual(Mathf.Sqrt(dx * dx + dz * dz), p.Distance(all[i].Type, all[j].Type) - 1e-4f);
                }
        }

        [Test]
        public void EverythingFollowsItsRulesAndStandsOnTheGround()
        {
            var p = Make();
            Scribble(p, 300, 2);
            foreach (var i in p.Instances)
            {
                var t = p.Types[i.Type];
                Assert.LessOrEqual(p.Ground.Slope(i.Position.x, i.Position.z), t.MaxSlope + 1e-3f);
                Assert.That(i.Position.y, Is.InRange(t.MinHeight, t.MaxHeight));
                Assert.AreEqual(p.Ground.Height(i.Position.x, i.Position.z), i.Position.y, 1e-4f);
                Assert.That(i.Scale, Is.InRange(t.MinScale, t.MaxScale));
                if (t.AlignToGround) Assert.AreEqual(0f, Vector3.Angle(p.Ground.Normal(i.Position.x, i.Position.z), i.Up), 1e-3f);
                else Assert.AreEqual(Vector3.up, i.Up);
            }
            // The rules matter: the steep and high ground refuses trees somewhere
            Assert.Greater(p.Count(1), 0);
        }

        [Test]
        public void PaintingTheSameSpotFillsThenStops()
        {
            var p = Make();
            var centre = new Vector3(0f, 0f, 0f);
            var counts = new List<int>();
            for (int s = 0; s < 30; s++)
            {
                p.Paint(centre, 6f, 2);
                counts.Add(p.Count(2));
            }
            TestContext.WriteLine("bushes after each dab: " + string.Join(", ", counts));
            Assert.Greater(counts[0], 10);
            Assert.Greater(counts[5], counts[0], "more dabs fill the gaps");
            Assert.LessOrEqual(counts[29] - counts[24], counts[29] / 50 + 1, "and then it is full");
            // A disc of radius r holds at most about π r² / (√3/2 d²) points d apart (hexagonal packing)
            float limit = Mathf.PI * 7f * 7f / (Mathf.Sqrt(3f) / 2f);
            Assert.Less(counts[29], limit);
        }

        [Test]
        public void EraseTakesWhatIsInsideTheBrushOnly()
        {
            var p = Make();
            Scribble(p, 200, 3);
            var centre = new Vector3(3f, 0f, -2f);
            var inside = p.Instances.Where(i => new Vector2(i.Position.x - 3f, i.Position.z + 2f).magnitude <= 8f).ToList();
            var outside = p.Instances.Except(inside).ToList();
            int removed = p.Erase(centre, 8f);
            Assert.AreEqual(inside.Count, removed);
            CollectionAssert.AreEquivalent(outside, p.Instances);
            // Erasing one type leaves the others
            int rocks = p.Count(1), trees = p.Count(0);
            p.Erase(Vector3.zero, 100f, 1);
            Assert.AreEqual(0, p.Count(1));
            Assert.AreEqual(trees, p.Count(0));
            Assert.Greater(rocks, 0);
        }

        [Test]
        public void UndoAndRedoWalkThroughTheStrokes()
        {
            var p = Make();
            var states = new List<List<int>> { new List<int>() };
            var random = new System.Random(6);
            for (int s = 0; s < 25; s++)
            {
                var c = new Vector3((float)random.NextDouble() * 40f - 20f, 0f, (float)random.NextDouble() * 40f - 20f);
                p.BeginStroke();
                // A stroke is several dabs while the mouse is held
                for (int d = 0; d < 4; d++)
                {
                    c.x += 0.8f;
                    if (s % 5 == 4) p.Erase(c, 4f);
                    else p.Paint(c, 4f, random.Next(3));
                }
                p.EndStroke();
                states.Add(p.Instances.Select(i => i.Id).OrderBy(i => i).ToList());
            }
            var distinct = states.Select(s => string.Join(",", s)).ToList();
            for (int k = states.Count - 2; k >= 0; k--)
            {
                if (distinct[k + 1] == distinct[k]) continue; // an erase over empty ground is not a stroke
                p.Undo();
                CollectionAssert.AreEqual(states[k], p.Instances.Select(i => i.Id).OrderBy(i => i).ToList(), $"undo to {k}");
            }
            while (p.CanRedo) p.Redo();
            CollectionAssert.AreEqual(states.Last(), p.Instances.Select(i => i.Id).OrderBy(i => i).ToList());
            // Spacing still holds after the round trip, so the hash was rebuilt
            Assert.IsFalse(p.Allowed(p.Instances[0].Type, p.Instances[0].Position, out var why));
            Assert.AreEqual("spacing", why);
        }

        [Test]
        public void TheSameStrokesGiveTheSameLevel()
        {
            var a = Make(4);
            var b = Make(4);
            Scribble(a, 100, 9);
            Scribble(b, 100, 9);
            Assert.AreEqual(a.Instances.Count, b.Instances.Count);
            for (int i = 0; i < a.Instances.Count; i++) Assert.AreEqual(a.Instances[i].Position, b.Instances[i].Position);
        }

        [Test]
        public void TheHashFindsWhatABruteForceSearchFinds()
        {
            var random = new System.Random(8);
            var hash = new SpatialHash(2f);
            var points = new List<Vector3>();
            for (int i = 0; i < 2000; i++)
            {
                var v = new Vector3((float)random.NextDouble() * 80f - 40f, 0f, (float)random.NextDouble() * 80f - 40f);
                points.Add(v);
                hash.Add(i, v);
            }
            var near = new List<int>();
            for (int q = 0; q < 200; q++)
            {
                var c = new Vector3((float)random.NextDouble() * 80f - 40f, 0f, (float)random.NextDouble() * 80f - 40f);
                float r = (float)random.NextDouble() * 5f;
                hash.Near(c, r, near);
                var found = near.Where(i => new Vector2(points[i].x - c.x, points[i].z - c.z).magnitude <= r).OrderBy(i => i);
                var brute = Enumerable.Range(0, points.Count).Where(i => new Vector2(points[i].x - c.x, points[i].z - c.z).magnitude <= r);
                CollectionAssert.AreEqual(brute, found);
            }
        }

        [Test]
        public void ADabIsQuickOnACrowdedLevel()
        {
            var p = Make();
            Scribble(p, 600, 10);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < 20; k++) p.Paint(new Vector3(k - 10f, 0f, 0f), 8f, 2);
            double ms = sw.Elapsed.TotalMilliseconds / 20;
            TestContext.WriteLine($"{p.Instances.Count} things placed, a dab of radius 8 takes {ms:0.00} ms");
            Assert.Less(ms, 30);
        }
    }
}
