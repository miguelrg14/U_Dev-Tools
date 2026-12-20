// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DevTools.AudioVisualiser.Tests
{
    public class AudioVisualiserTests
    {
        [Test]
        public void TheFftMatchesTheDefinition()
        {
            var random = new System.Random(1);
            int n = 256;
            var re = new float[n];
            var im = new float[n];
            for (int i = 0; i < n; i++)
            {
                re[i] = (float)random.NextDouble() * 2f - 1f;
                im[i] = (float)random.NextDouble() * 2f - 1f;
            }
            var dRe = new float[n];
            var dIm = new float[n];
            Fft.NaiveDft(re, im, dRe, dIm);
            double energy = 0, spectrum = 0;
            for (int i = 0; i < n; i++) energy += re[i] * re[i] + im[i] * im[i];
            new Fft(n).Forward(re, im);
            float worst = 0f;
            for (int k = 0; k < n; k++)
            {
                worst = Mathf.Max(worst, Mathf.Abs(re[k] - dRe[k]), Mathf.Abs(im[k] - dIm[k]));
                spectrum += re[k] * re[k] + im[k] * im[k];
            }
            Assert.Less(worst, 1e-3f);
            Assert.AreEqual(energy, spectrum / n, energy * 1e-5, "Parseval: the same energy on both sides");
        }

        [Test]
        public void ASineReadsItsAmplitudeInItsBinAndTheWindowStopsLeakage()
        {
            const int rate = 44100, size = 2048;
            var analyser = new Analyser(size, rate);
            float binHz = analyser.BinHz;

            // Exactly on a bin: one peak of the right height
            var tone = Sine(binHz * 100, 0.5f, size, rate);
            analyser.UseWindow = false;
            analyser.Analyse(tone, size);
            Assert.AreEqual(0.5f, analyser.Magnitude[100], 0.005f);
            analyser.UseWindow = true;
            analyser.Analyse(tone, size);
            Assert.AreEqual(0.5f, analyser.Magnitude[100], 0.005f, "the window is compensated for");

            // Halfway between bins: without a window the energy spreads far
            var between = Sine(binHz * 100.5f, 0.5f, size, rate);
            float Leak()
            {
                analyser.Analyse(between, size);
                double near = 0, far = 0;
                for (int k = 0; k < analyser.Magnitude.Length; k++)
                {
                    double e = analyser.Magnitude[k] * analyser.Magnitude[k];
                    if (Math.Abs(k - 100.5) < 4) near += e;
                    else far += e;
                }
                return (float)(far / (near + far));
            }
            analyser.UseWindow = false;
            float rectangle = Leak();
            analyser.UseWindow = true;
            float hann = Leak();
            Debug.Log($"Energy more than 4 bins from an off-bin tone: rectangle {rectangle:P2}, Hann {hann:P4}");
            Assert.Less(hann, rectangle / 100f);
        }

        static float[] Sine(float hz, float amplitude, int count, int rate)
        {
            var s = new float[count];
            for (int i = 0; i < count; i++) s[i] = amplitude * Mathf.Sin(2f * Mathf.PI * hz * i / rate);
            return s;
        }

        [Test]
        public void TheFastTransformIsFarFasterThanTheDefinition()
        {
            int n = 1024;
            var re = new float[n];
            var im = new float[n];
            var o1 = new float[n];
            var o2 = new float[n];
            var fft = new Fft(n);
            fft.Forward(re, im);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 200; i++) fft.Forward(re, im);
            double fast = watch.Elapsed.TotalMilliseconds / 200;
            watch.Restart();
            Fft.NaiveDft(re, im, o1, o2);
            double slow = watch.Elapsed.TotalMilliseconds;
            Debug.Log($"1024 points: FFT {fast * 1000:0} µs, definition {slow:0.0} ms ({slow / fast:0}×)");
            Assert.Greater(slow / fast, 50);
        }

        static (int hits, int misses, int extras, double meanError) Detect(Track track, out BeatDetector detector)
        {
            var analyser = new Analyser(2048, track.SampleRate);
            detector = new BeatDetector();
            const int hop = 512;
            for (long end = hop; end <= track.Samples.Length; end += hop)
            {
                analyser.Analyse(track.Samples, end);
                detector.Push(analyser.LowFlux, Analyser.BlockTime(end, analyser.Size, hop, track.SampleRate), out _);
            }
            int hits = 0, extras = 0;
            double error = 0, signed = 0;
            var matched = new HashSet<int>();
            foreach (double b in detector.Beats)
            {
                int best = -1;
                for (int k = 0; k < track.Kicks.Count; k++)
                    if (Math.Abs(track.Kicks[k] - b) < 0.05 && !matched.Contains(k)) best = k;
                if (best < 0) extras++;
                else
                {
                    hits++;
                    matched.Add(best);
                    error += Math.Abs(track.Kicks[best] - b);
                    signed += b - track.Kicks[best];
                }
            }
            return (hits, track.Kicks.Count - hits, extras, hits > 0 ? error / hits : 0);
        }

        [Test]
        public void TheDetectorFindsTheKicksAndTheTempoAtSeveralSpeeds()
        {
            foreach (float bpm in new[] { 96f, 120f, 138f })
            {
                var track = Synth.Render(bpm, 20f, 3);
                var (hits, misses, extras, error) = Detect(track, out var detector);
                float tempo = detector.Tempo();
                Debug.Log($"{bpm} BPM: {hits} of {track.Kicks.Count} kicks, {extras} extra, mean error {error * 1000:0.0} ms, tempo {tempo:0.0}");
                Assert.GreaterOrEqual(hits, track.Kicks.Count * 0.9, $"{bpm} BPM recall");
                Assert.LessOrEqual(extras, track.Kicks.Count * 0.1, $"{bpm} BPM precision");
                Assert.Less(error, 0.008, $"{bpm} BPM timing");
                Assert.AreEqual(bpm, tempo, 0.5f);
            }
        }

        [Test]
        public void SilenceAndASteadyToneGiveNoBeats()
        {
            foreach (var samples in new[] { new float[44100 * 5], Sine(220f, 0.5f, 44100 * 5, 44100) })
            {
                var track = new Track { SampleRate = 44100, Samples = samples };
                Detect(track, out var detector);
                Assert.LessOrEqual(detector.Beats.Count, 1, "at most the tone starting");
            }
        }

        [Test]
        public void TheTrackIsTheSameForTheSameSeedAndStaysInRange()
        {
            var a = Synth.Render(120f, 4f, 9);
            var b = Synth.Render(120f, 4f, 9);
            CollectionAssert.AreEqual(a.Samples, b.Samples);
            float peak = 0f;
            foreach (float s in a.Samples) peak = Mathf.Max(peak, Mathf.Abs(s));
            Assert.AreEqual(0.9f, peak, 1e-4f);
            Assert.AreEqual(8, a.Kicks.Count);
        }
    }
}
