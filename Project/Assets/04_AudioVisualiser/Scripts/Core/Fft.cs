// Miguel Rodríguez Gallego
using System;

namespace DevTools.AudioVisualiser
{
    /// <summary>
    ///     Iterative radix-2 Cooley–Tukey FFT of a power-of-two size: a bit-reversal shuffle, then log₂ n passes of
    ///     butterflies with precomputed twiddle factors. In place, no allocation per call
    /// </summary>
    public sealed class Fft
    {
        public readonly int Size;
        readonly int[] reversed;
        readonly float[] cos, sin;

        public Fft(int size)
        {
            if (size < 2 || (size & (size - 1)) != 0) throw new ArgumentException("Size must be a power of two");
            Size = size;
            int bits = 0;
            while (1 << bits < size) bits++;
            reversed = new int[size];
            for (int i = 0; i < size; i++)
            {
                int r = 0;
                for (int b = 0; b < bits; b++) r |= ((i >> b) & 1) << (bits - 1 - b);
                reversed[i] = r;
            }
            cos = new float[size / 2];
            sin = new float[size / 2];
            for (int k = 0; k < size / 2; k++)
            {
                double a = -2 * Math.PI * k / size;
                cos[k] = (float)Math.Cos(a);
                sin[k] = (float)Math.Sin(a);
            }
        }

        /// <summary> X[k] = Σ x[n] e^(−2πikn/N), in place on the real and imaginary arrays </summary>
        public void Forward(float[] re, float[] im)
        {
            int n = Size;
            for (int i = 0; i < n; i++)
            {
                int j = reversed[i];
                if (j <= i) continue;
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
            for (int length = 2; length <= n; length <<= 1)
            {
                int half = length >> 1, step = n / length;
                for (int start = 0; start < n; start += length)
                for (int k = 0; k < half; k++)
                {
                    float wr = cos[k * step], wi = sin[k * step];
                    int a = start + k, b = a + half;
                    float tr = re[b] * wr - im[b] * wi, ti = re[b] * wi + im[b] * wr;
                    re[b] = re[a] - tr;
                    im[b] = im[a] - ti;
                    re[a] += tr;
                    im[a] += ti;
                }
            }
        }

        /// <summary> The O(n²) definition, kept to check the fast version against </summary>
        public static void NaiveDft(float[] re, float[] im, float[] outRe, float[] outIm)
        {
            int n = re.Length;
            for (int k = 0; k < n; k++)
            {
                double sr = 0, si = 0;
                for (int t = 0; t < n; t++)
                {
                    double a = -2 * Math.PI * k * t / n;
                    sr += re[t] * Math.Cos(a) - im[t] * Math.Sin(a);
                    si += re[t] * Math.Sin(a) + im[t] * Math.Cos(a);
                }
                outRe[k] = (float)sr;
                outIm[k] = (float)si;
            }
        }

        /// <summary> Hann window: tapers each block to zero at its ends so a tone does not leak into every bin </summary>
        public static float[] Hann(int n)
        {
            var w = new float[n];
            for (int i = 0; i < n; i++) w[i] = 0.5f - 0.5f * (float)Math.Cos(2 * Math.PI * i / n);
            return w;
        }
    }
}
