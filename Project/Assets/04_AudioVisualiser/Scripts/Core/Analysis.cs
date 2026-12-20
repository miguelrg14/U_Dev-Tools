// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.AudioVisualiser
{
    /// <summary>
    ///     Short-time spectrum of a signal: one windowed FFT per block, magnitudes scaled so a sine of amplitude A
    ///     reads A, grouped into log-spaced bands, plus spectral flux (how much louder the spectrum got since the
    ///     last block, counting only increases) over all bins and over the kick drum's range
    /// </summary>
    public sealed class Analyser
    {
        public readonly int Size, SampleRate;
        public readonly float[] Magnitude;
        public readonly float[] Bands;
        public readonly float[] BandEdges;
        public float Flux { get; private set; }
        public float LowFlux { get; private set; }
        public bool UseWindow = true;

        readonly Fft fft;
        readonly float[] window, re, im, logMag, previousLog;
        readonly float[] Magnitude0;
        float windowGain;

        public const float LowFrom = 30f, LowTo = 160f; // the kick sweeps from 150 Hz down to 50

        public Analyser(int size, int sampleRate, int bands = 48, float minHz = 30f, float maxHz = 16000f)
        {
            Size = size;
            SampleRate = sampleRate;
            fft = new Fft(size);
            window = Fft.Hann(size);
            re = new float[size];
            im = new float[size];
            Magnitude = new float[size / 2 + 1];
            logMag = new float[size / 2 + 1];
            previousLog = new float[size / 2 + 1];
            Magnitude0 = new float[size / 2 + 1];
            Bands = new float[bands];
            BandEdges = new float[bands + 1];
            for (int b = 0; b <= bands; b++) BandEdges[b] = minHz * (float)Math.Pow(maxHz / minHz, b / (double)bands);
        }

        public float BinHz => SampleRate / (float)Size;

        /// <summary> Analyses the block of <see cref="Size"/> samples ending just before <paramref name="end"/> </summary>
        public void Analyse(float[] samples, long end, bool wrap = false)
        {
            float gain = 0f;
            for (int i = 0; i < Size; i++)
            {
                long at = end - Size + i;
                float s;
                if (wrap) s = samples[(int)(((at % samples.Length) + samples.Length) % samples.Length)];
                else s = at >= 0 && at < samples.Length ? samples[at] : 0f;
                float w = UseWindow ? window[i] : 1f;
                re[i] = s * w;
                im[i] = 0f;
                gain += w;
            }
            windowGain = gain;
            fft.Forward(re, im);

            // A sine of amplitude A puts A·gain/2 into its bin, so 2/gain brings it back to A
            float scale = 2f / windowGain;
            float flux = 0f, low = 0f;
            for (int k = 0; k < Magnitude.Length; k++)
            {
                float m = (float)Math.Sqrt(re[k] * re[k] + im[k] * im[k]) * scale;
                Magnitude[k] = m;
                float l = (float)Math.Log(1 + 100 * m);
                float rise = Math.Max(0f, l - previousLog[k]);
                flux += rise;
                float hz = k * BinHz;
                // The kick band uses plain magnitudes: the log above would lift a quiet bass note as high as a loud kick
                if (hz >= LowFrom && hz <= LowTo) low += Math.Max(0f, m - Magnitude0[k]);
                Magnitude0[k] = m;
                previousLog[k] = l;
                logMag[k] = l;
            }
            Flux = flux;
            LowFlux = low;

            for (int b = 0; b < Bands.Length; b++)
            {
                // Low bands are narrower than a bin: they take the bin they fall in
                int k0 = (int)(BandEdges[b] / BinHz), k1 = Math.Max(k0, (int)(BandEdges[b + 1] / BinHz));
                float peak = 0f;
                for (int k = k0; k <= k1 && k < Magnitude.Length; k++) peak = Math.Max(peak, Magnitude[k]);
                Bands[b] = peak;
            }
        }

        /// <summary>
        ///     When an onset seen in the block ending at <paramref name="end"/> happened: the middle of its window.
        ///     Measured on synthesised kicks, this lands within a few milliseconds once the kick band reaches the
        ///     150 Hz the kick starts at (a band stopping at 75 Hz saw it 46 ms late, as its pitch fell into range)
        /// </summary>
        public static double BlockTime(long end, int size, int hop, int sampleRate) => (end - size / 2) / (double)sampleRate;

        /// <summary> Level in decibels relative to a full-scale sine </summary>
        public static float Decibels(float magnitude) => 20f * (float)Math.Log10(magnitude + 1e-7f);
    }

    /// <summary>
    ///     Picks beats out of a stream of flux values: a value counts if it beats the recent mean by
    ///     <see cref="Sensitivity"/> standard deviations, is a local peak (one block of look-ahead), and comes at
    ///     least <see cref="MinInterval"/> after the last beat. The tempo is the median gap between recent beats
    /// </summary>
    public sealed class BeatDetector
    {
        public float Sensitivity = 2.5f;
        /// <summary> Below this nothing counts, however quiet the recent past was (silence is not a beat) </summary>
        public float Floor = 0.02f;
        public double MinInterval = 0.28;
        public int HistoryLength = 64;
        public readonly List<double> Beats = new List<double>();

        readonly Queue<float> history = new Queue<float>();
        float previous, beforePrevious;
        double previousTime;
        double lastBeat = double.NegativeInfinity;
        public float Threshold { get; private set; }

        /// <summary> Feeds the flux of the block at <paramref name="time"/>; returns true if the previous block was a beat </summary>
        public bool Push(float flux, double time, out double beatTime)
        {
            beatTime = 0;
            bool beat = false;
            if (history.Count >= 8)
            {
                double mean = 0, sq = 0;
                foreach (var v in history)
                {
                    mean += v;
                    sq += v * v;
                }
                mean /= history.Count;
                double std = Math.Sqrt(Math.Max(0, sq / history.Count - mean * mean));
                Threshold = Math.Max(Floor, (float)(mean + Sensitivity * std));
                // The previous block is a beat if it stands above the threshold and above both neighbours
                if (previous > Threshold && previous >= beforePrevious && previous > flux && previousTime - lastBeat >= MinInterval)
                {
                    // A parabola through the peak and its neighbours places it between blocks
                    float curve = beforePrevious - 2f * previous + flux;
                    double shift = curve < 0f ? 0.5 * (beforePrevious - flux) / curve : 0.0;
                    beat = true;
                    beatTime = previousTime + Math.Max(-0.5, Math.Min(0.5, shift)) * (time - previousTime);
                    lastBeat = beatTime;
                    Beats.Add(beatTime);
                    if (Beats.Count > 256) Beats.RemoveAt(0);
                }
            }
            history.Enqueue(flux);
            if (history.Count > HistoryLength) history.Dequeue();
            beforePrevious = previous;
            previous = flux;
            previousTime = time;
            return beat;
        }

        /// <summary> Beats per minute from the gaps near the median of the last beats, folded into 70–180 </summary>
        public float Tempo(int recent = 16)
        {
            int n = Math.Min(recent, Beats.Count);
            if (n < 4) return 0f;
            var gaps = new List<double>();
            for (int i = Beats.Count - n + 1; i < Beats.Count; i++) gaps.Add(Beats[i] - Beats[i - 1]);
            gaps.Sort();
            double median = gaps[gaps.Count / 2];
            // Blocks come in steps of a hop: average the gaps close to the median to get between the steps
            double sum = 0;
            int count = 0;
            foreach (double g in gaps)
                if (Math.Abs(g - median) < median * 0.15)
                {
                    sum += g;
                    count++;
                }
            double bpm = 60.0 / (sum / count);
            while (bpm < 70) bpm *= 2;
            while (bpm >= 180) bpm /= 2;
            return (float)bpm;
        }

        public void Reset()
        {
            history.Clear();
            Beats.Clear();
            previous = beforePrevious = 0f;
            lastBeat = double.NegativeInfinity;
        }
    }
}
