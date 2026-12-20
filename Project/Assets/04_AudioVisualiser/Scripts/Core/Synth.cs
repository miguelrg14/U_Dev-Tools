// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.AudioVisualiser
{
    /// <summary>
    ///     A short loop of drums, bass and chords, synthesised from a seed. Because it is made here, the exact time
    ///     of every kick is known, which is what the beat detector is measured against
    /// </summary>
    public sealed class Track
    {
        public int SampleRate;
        public float Bpm;
        public float[] Samples;
        public readonly List<double> Kicks = new List<double>();
        public double Duration => Samples.Length / (double)SampleRate;
    }

    public static class Synth
    {
        // Roots of a four-bar progression (A minor, F, C, G), as semitones from A
        static readonly int[] Roots = { 0, -4, 3, -2 };
        static readonly int[][] Chords = { new[] { 0, 3, 7 }, new[] { 0, 4, 7 }, new[] { 0, 4, 7 }, new[] { 0, 4, 7 } };

        static double Note(int semitonesFromA2) => 110.0 * Math.Pow(2, semitonesFromA2 / 12.0);

        public static Track Render(float bpm, float seconds, int seed, int sampleRate = 44100)
        {
            var random = new Random(seed);
            int count = (int)(seconds * sampleRate);
            var mix = new float[count];
            var track = new Track { SampleRate = sampleRate, Bpm = bpm, Samples = mix };
            double beat = 60.0 / bpm;
            int beats = (int)(seconds / beat);

            for (int b = 0; b < beats; b++)
            {
                double t0 = b * beat;
                int bar = b / 4 % 4;
                Kick(mix, t0, sampleRate);
                track.Kicks.Add(t0);
                if (b % 4 == 1 || b % 4 == 3) Snare(mix, t0, sampleRate, random);
                for (int h = 0; h < 2; h++) Hat(mix, t0 + h * beat / 2, sampleRate, random, h == 0 ? 0.12f : 0.08f);
                // Bass on the off-beat eighths, so it does not sit on the kicks
                Bass(mix, t0 + beat / 2, beat / 2 * 0.9, Note(Roots[bar]), sampleRate);
                if (b % 4 == 0)
                    foreach (int interval in Chords[bar])
                        Pad(mix, t0, beat * 4, Note(Roots[bar] + interval + 24), sampleRate);
            }

            float peak = 0f;
            foreach (float s in mix) peak = Math.Max(peak, Math.Abs(s));
            if (peak > 0f)
                for (int i = 0; i < count; i++) mix[i] *= 0.9f / peak;
            return track;
        }

        static void Add(float[] mix, double start, double length, int rate, Func<double, double> voice)
        {
            int from = (int)(start * rate), to = Math.Min(mix.Length, (int)((start + length) * rate));
            for (int i = Math.Max(0, from); i < to; i++) mix[i] += (float)voice((i - from) / (double)rate);
        }

        // A sine that drops from 150 to 50 Hz: the pitch sweep is what makes it a kick
        static void Kick(float[] mix, double start, int rate)
        {
            double phase = 0, last = 0;
            Add(mix, start, 0.35, rate, t =>
            {
                double f = 50 + 100 * Math.Exp(-t * 30);
                phase += 2 * Math.PI * f * (t - last);
                last = t;
                return Math.Sin(phase) * Math.Exp(-t * 9) * 1.0;
            });
        }

        static void Snare(float[] mix, double start, int rate, Random random) =>
            Add(mix, start, 0.2, rate, t => ((random.NextDouble() * 2 - 1) * 0.35 + Math.Sin(2 * Math.PI * 190 * t) * 0.2) * Math.Exp(-t * 22));

        // White noise minus the previous sample: a crude high-pass, all hiss
        static void Hat(float[] mix, double start, int rate, Random random, float level)
        {
            double previous = 0;
            Add(mix, start, 0.06, rate, t =>
            {
                double n = random.NextDouble() * 2 - 1, hp = n - previous;
                previous = n;
                return hp * level * Math.Exp(-t * 70);
            });
        }

        // A saw with its top rounded off (a few harmonics), soft attack so its start barely registers as an onset
        static void Bass(float[] mix, double start, double length, double f, int rate) =>
            Add(mix, start, length, rate, t =>
            {
                double s = 0;
                for (int h = 1; h <= 5; h++) s += Math.Sin(2 * Math.PI * f * h * t) / h;
                double envelope = Math.Min(1, t / 0.03) * Math.Min(1, (length - t) / 0.02);
                return s * 0.25 * envelope;
            });

        static void Pad(float[] mix, double start, double length, double f, int rate) =>
            Add(mix, start, length, rate, t => Math.Sin(2 * Math.PI * f * t) * 0.05 * Math.Min(1, t / 0.4) * Math.Min(1, (length - t) / 0.4));
    }
}
