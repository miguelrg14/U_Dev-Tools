// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace DevTools.CaptureTools.Tests
{
    public class CaptureToolsTests
    {
        [Test]
        public void LzwRoundTripsAndCompressesRepetition()
        {
            var random = new System.Random(4);
            foreach (int bits in new[] { 2, 4, 8 })
            {
                // Noise forces the dictionary to fill and clear many times over
                var noise = new byte[200000];
                for (int i = 0; i < noise.Length; i++) noise[i] = (byte)random.Next(1 << bits);
                CollectionAssert.AreEqual(noise, Lzw.Decode(Lzw.Encode(noise, Math.Max(2, bits)), Math.Max(2, bits), noise.Length), $"{bits}-bit noise");

                var runs = new byte[200000];
                for (int i = 0; i < runs.Length; i++) runs[i] = (byte)(i / 700 % (1 << bits));
                var packed = Lzw.Encode(runs, Math.Max(2, bits));
                CollectionAssert.AreEqual(runs, Lzw.Decode(packed, Math.Max(2, bits), runs.Length), $"{bits}-bit runs");
                Debug.Log($"{bits}-bit runs: {runs.Length} → {packed.Length} bytes");
                Assert.Less(packed.Length, runs.Length / 10);
            }
            CollectionAssert.AreEqual(new byte[0], Lzw.Decode(Lzw.Encode(new byte[0], 8), 8, 0));
            CollectionAssert.AreEqual(new byte[] { 3 }, Lzw.Decode(Lzw.Encode(new byte[] { 3 }, 2), 2, 1));
        }

        static Color32[] Frame(int w, int h, Func<int, int, Color32> f)
        {
            var p = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) p[y * w + x] = f(x, y);
            return p;
        }

        [Test]
        public void AGifWithFewColoursComesBackExactly()
        {
            const int w = 61, h = 37;
            var colours = new[] { new Color32(255, 0, 0, 255), new Color32(0, 200, 90, 255), new Color32(20, 20, 30, 255), new Color32(250, 240, 10, 255), new Color32(0, 0, 255, 255) };
            var frames = new List<Color32[]>();
            for (int f = 0; f < 6; f++) frames.Add(Frame(w, h, (x, y) => colours[(x / 7 + y / 5 + f) % colours.Length]));
            var bytes = GifWriter.Encode(frames, w, h, new GifOptions { DelayCentiseconds = 7, Loops = 0 });
            var gif = GifReader.Read(bytes);
            Assert.AreEqual(w, gif.Width);
            Assert.AreEqual(h, gif.Height);
            Assert.AreEqual(0, gif.Loops);
            Assert.AreEqual(6, gif.Frames.Count);
            for (int f = 0; f < 6; f++)
            {
                Assert.AreEqual(7, gif.Delays[f]);
                CollectionAssert.AreEqual(frames[f], gif.Frames[f], $"frame {f}");
            }
            Assert.AreEqual(8, gif.Palette.Length, "five colours need a table of eight");

            // Kept for checking with another decoder
            File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "devtools_capture_exact.gif"), bytes);
        }

        static Color32[] Gradient(int w, int h) => Frame(w, h, (x, y) =>
            new Color32((byte)(x * 255 / (w - 1)), (byte)(y * 255 / (h - 1)), (byte)(128 + 60 * Mathf.Sin(x * 0.02f + y * 0.015f)), 255));

        static double MeanError(Color32[] a, Color32[] b)
        {
            double e = 0;
            for (int i = 0; i < a.Length; i++)
                e += Math.Sqrt((a[i].r - b[i].r) * (a[i].r - b[i].r) + (a[i].g - b[i].g) * (a[i].g - b[i].g) + (a[i].b - b[i].b) * (a[i].b - b[i].b));
            return e / a.Length;
        }

        static Color32[] Through(Color32[] image, int w, int h, int colours, bool dither)
        {
            var palette = Quantiser.Palette(new[] { image }, colours);
            Assert.LessOrEqual(palette.Length, colours);
            var mapper = new PaletteMapper(palette);
            var indices = new byte[image.Length];
            mapper.Map(image, w, h, dither, indices);
            var output = new Color32[image.Length];
            for (int i = 0; i < output.Length; i++) output[i] = palette[indices[i]];
            return output;
        }

        [Test]
        public void MedianCutErrorFallsAsThePaletteGrows()
        {
            const int w = 256, h = 160;
            var image = Gradient(w, h);
            double previous = double.MaxValue;
            foreach (int colours in new[] { 8, 32, 128, 256 })
            {
                double error = MeanError(image, Through(image, w, h, colours, false));
                Debug.Log($"{colours} colours: mean error {error:0.00} of 441");
                Assert.Less(error, previous);
                previous = error;
            }
            Assert.Less(previous, 8.0, "256 colours stay close to a smooth gradient");
        }

        [Test]
        public void DitheringKeepsTheLocalAverageColour()
        {
            const int w = 256, h = 160, block = 8;
            // A sky-like blend between two colours, the case where banding shows most
            var image = Frame(w, h, (x, y) => Color32.Lerp(new Color32(20, 30, 90, 255), new Color32(250, 160, 80, 255), x / (w - 1f)));
            double BlockError(Color32[] o)
            {
                double e = 0;
                int n = 0;
                for (int by = 0; by < h; by += block)
                for (int bx = 0; bx < w; bx += block)
                {
                    double dr = 0, dg = 0, db = 0;
                    for (int y = by; y < by + block; y++)
                    for (int x = bx; x < bx + block; x++)
                    {
                        dr += o[y * w + x].r - image[y * w + x].r;
                        dg += o[y * w + x].g - image[y * w + x].g;
                        db += o[y * w + x].b - image[y * w + x].b;
                    }
                    e += Math.Sqrt(dr * dr + dg * dg + db * db) / (block * block);
                    n++;
                }
                return e / n;
            }
            double plain = BlockError(Through(image, w, h, 8, false)), dithered = BlockError(Through(image, w, h, 8, true));
            Debug.Log($"8 colours, error of 8×8 block averages: plain {plain:0.00}, dithered {dithered:0.00}");
            Assert.Less(dithered, plain / 3);
        }

        [Test]
        public void EasesStartAndEndInPlaceAndInOutCurvesAreSymmetric()
        {
            foreach (var kind in Ease.All)
            {
                Assert.AreEqual(0f, Ease.Evaluate(kind, 0f), 1e-4f, kind.ToString());
                Assert.AreEqual(1f, Ease.Evaluate(kind, 1f), 1e-4f, kind.ToString());
                Assert.AreEqual(0f, Ease.PingPong(kind, 1f), 1e-4f, "a loop closes");
            }
            foreach (var kind in new[] { Ease.Kind.Linear, Ease.Kind.InOutSine, Ease.Kind.InOutCubic })
                for (float t = 0f; t <= 1f; t += 0.05f)
                    Assert.AreEqual(1f - Ease.Evaluate(kind, t), Ease.Evaluate(kind, 1f - t), 1e-4f);
            float overshoot = 0f;
            for (float t = 0f; t <= 1f; t += 0.001f) overshoot = Mathf.Max(overshoot, Ease.Evaluate(Ease.Kind.OutBack, t));
            Assert.AreEqual(1.1f, overshoot, 0.005f, "out-back overshoots by 10 %");
            for (float t = 0f; t <= 1f; t += 0.001f) Assert.LessOrEqual(Ease.Evaluate(Ease.Kind.OutBounce, t), 1f + 1e-5f, "a bounce never passes the floor");
        }

        [Test]
        public void TheOrbitPathHitsItsKeysSmoothlyAndLoopsWithoutASeam()
        {
            var path = new OrbitPath { Period = 4f };
            path.Keys.Add(new OrbitKey(0f, 15f, 6f));
            path.Keys.Add(new OrbitKey(80f, 35f, 4.5f));
            path.Keys.Add(new OrbitKey(190f, 10f, 7f));
            path.Keys.Add(new OrbitKey(280f, 25f, 5f));
            for (int k = 0; k < 4; k++)
            {
                var at = path.Evaluate(k * 1f);
                Assert.AreEqual(path.Keys[k].Yaw, at.Yaw, 1e-3f);
                Assert.AreEqual(path.Keys[k].Pitch, at.Pitch, 1e-3f);
                Assert.AreEqual(path.Keys[k].Distance, at.Distance, 1e-3f);
            }
            // Same speed arriving at and leaving each key, the end included
            const float e = 1e-3f;
            for (int k = 0; k <= 4; k++)
            {
                float t = k * 1f;
                float before = (path.Evaluate(t).Pitch - path.Evaluate(t - e).Pitch) / e;
                float after = (path.Evaluate(t + e).Pitch - path.Evaluate(t).Pitch) / e;
                Assert.AreEqual(before, after, 0.2f, $"pitch speed at key {k}");
                float yawBefore = (path.Evaluate(t).Yaw - path.Evaluate(t - e).Yaw) / e;
                float yawAfter = (path.Evaluate(t + e).Yaw - path.Evaluate(t).Yaw) / e;
                Assert.AreEqual(yawBefore, yawAfter, 1f, $"yaw speed at key {k}");
            }
            var start = path.Evaluate(0f);
            var end = path.Evaluate(4f);
            Assert.AreEqual(start.Yaw + 360f, end.Yaw, 1e-3f);
            Assert.AreEqual(start.Pitch, end.Pitch, 1e-3f);
        }

        [Test]
        public void DownsamplingAveragesBlocksAndFlipsRows()
        {
            var source = new Color32[4 * 4];
            for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++) source[y * 4 + x] = new Color32((byte)(y < 2 ? 0 : 200), (byte)(x % 2 == 0 ? 100 : 0), 7, 255);
            var output = Downsample.BoxFlip(source, 4, 4, 2);
            Assert.AreEqual(4, output.Length);
            Assert.AreEqual(200, output[0].r, "the bottom source rows end up on top");
            Assert.AreEqual(0, output[2].r);
            Assert.AreEqual(50, output[0].g);
            Assert.AreEqual(7, output[3].b);
        }

        [Test]
        public void ARealisticCaptureEncodesQuickly()
        {
            const int w = 400, h = 250, count = 30;
            var frames = new List<Color32[]>();
            for (int f = 0; f < count; f++)
            {
                float shift = f * 4f;
                frames.Add(Frame(w, h, (x, y) =>
                {
                    float dx = x - 200 - shift, dy = y - 125;
                    bool ball = dx * dx + dy * dy < 50 * 50;
                    return ball ? new Color32(240, (byte)(120 + y / 4), 60, 255) : new Color32((byte)(20 + y / 5), (byte)(25 + y / 6), (byte)(40 + x / 8), 255);
                }));
            }
            GifWriter.Encode(frames.GetRange(0, 2), w, h, new GifOptions());
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var bytes = GifWriter.Encode(frames, w, h, new GifOptions());
            double ms = watch.Elapsed.TotalMilliseconds;
            var gif = GifReader.Read(bytes);
            Debug.Log($"{count} frames of {w}×{h}: {ms:0} ms, {bytes.Length / 1024f:0.0} KB ({bytes.Length * 100f / (w * h * 3 * count):0.0} % of raw), mean error {MeanError(frames[5], gif.Frames[5]):0.00}");
            File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "devtools_capture_ball.gif"), bytes);
            Assert.AreEqual(count, gif.Frames.Count);
            Assert.Less(MeanError(frames[5], gif.Frames[5]), 6.0);
            Assert.Less(ms, 3000);
        }
    }
}
