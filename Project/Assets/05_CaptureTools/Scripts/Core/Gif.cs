// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DevTools.CaptureTools
{
    /// <summary>
    ///     Reduces true colour to a palette of at most 256 entries. If the picture has that few colours, they are the
    ///     palette and nothing is lost. Otherwise median cut: start with one box around every colour, keep splitting
    ///     the box with the longest side at the pixel-weighted median along that side, and give each box its
    ///     weighted mean
    /// </summary>
    public static class Quantiser
    {
        public static Color32[] Palette(IReadOnlyList<Color32[]> frames, int colours, int maxSamples = 200000, Func<bool> cancelled = null)
        {
            long total = 0;
            foreach (var f in frames) total += f.Length;
            int stride = Math.Max(1, (int)(total / maxSamples));
            var counts = new Dictionary<int, int>();
            long index = 0;
            foreach (var f in frames)
            {
                for (int i = (int)((stride - index % stride) % stride); i < f.Length; i += stride)
                {
                    int key = Pack(f[i]);
                    counts.TryGetValue(key, out int c);
                    counts[key] = c + 1;
                }
                index += f.Length;
            }

            var colors = new List<(int key, int count)>(counts.Count);
            foreach (var pair in counts) colors.Add((pair.Key, pair.Value));
            colors.Sort((a, b) => a.key.CompareTo(b.key));
            if (colors.Count <= colours)
            {
                var exact = new Color32[colors.Count];
                for (int i = 0; i < exact.Length; i++) exact[i] = Unpack(colors[i].key);
                return exact;
            }

            var items = colors.ToArray();
            var boxes = new List<(int from, int to)> { (0, items.Length) };
            while (boxes.Count < colours)
            {
                if (cancelled != null && cancelled()) break;
                // Split the box whose colours are spread the most (squared error times pixels), across its widest axis
                int best = -1, bestAxis = 0;
                double bestError = 0;
                for (int b = 0; b < boxes.Count; b++)
                {
                    var (from, to) = boxes[b];
                    if (to - from < 2) continue;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        double w = 0, sum = 0, sq = 0;
                        for (int i = from; i < to; i++)
                        {
                            double v = Channel(items[i].key, axis);
                            w += items[i].count;
                            sum += v * items[i].count;
                            sq += v * v * items[i].count;
                        }
                        double error = sq - sum * sum / w;
                        if (error > bestError)
                        {
                            bestError = error;
                            best = b;
                            bestAxis = axis;
                        }
                    }
                }
                if (best < 0) break;

                var (f0, t0) = boxes[best];
                int ax = bestAxis;
                Array.Sort(items, f0, t0 - f0, Comparer<(int key, int count)>.Create((a, b) => Channel(a.key, ax).CompareTo(Channel(b.key, ax))));
                // Cut at the weighted mean, which lowers the squared error more than the median
                double weight = 0, mean = 0;
                for (int i = f0; i < t0; i++)
                {
                    weight += items[i].count;
                    mean += Channel(items[i].key, ax) * (double)items[i].count;
                }
                mean /= weight;
                int split = f0 + 1;
                while (split < t0 - 1 && Channel(items[split].key, ax) <= mean) split++;
                boxes[best] = (f0, split);
                boxes.Add((split, t0));
            }

            var palette = new double[boxes.Count, 3];
            var assigned = new int[items.Length];
            for (int b = 0; b < boxes.Count; b++)
                for (int i = boxes[b].from; i < boxes[b].to; i++)
                    assigned[i] = b;

            // A few rounds of k-means: move each entry to the mean of the colours nearest it, then reassign
            for (int round = 0; round < 6; round++)
            {
                if (cancelled != null && cancelled()) break;
                var sums = new double[boxes.Count, 4];
                for (int i = 0; i < items.Length; i++)
                {
                    var c = Unpack(items[i].key);
                    int b = assigned[i];
                    sums[b, 0] += c.r * (double)items[i].count;
                    sums[b, 1] += c.g * (double)items[i].count;
                    sums[b, 2] += c.b * (double)items[i].count;
                    sums[b, 3] += items[i].count;
                }
                for (int b = 0; b < boxes.Count; b++)
                    if (sums[b, 3] > 0)
                        for (int ch = 0; ch < 3; ch++) palette[b, ch] = sums[b, ch] / sums[b, 3];
                if (round == 5) break;
                for (int i = 0; i < items.Length; i++)
                {
                    var c = Unpack(items[i].key);
                    double bestD = double.MaxValue;
                    for (int b = 0; b < boxes.Count; b++)
                    {
                        double dr = palette[b, 0] - c.r, dg = palette[b, 1] - c.g, db = palette[b, 2] - c.b;
                        double d = dr * dr + dg * dg + db * db;
                        if (d < bestD)
                        {
                            bestD = d;
                            assigned[i] = b;
                        }
                    }
                }
            }

            var result = new Color32[boxes.Count];
            for (int b = 0; b < boxes.Count; b++)
                result[b] = new Color32((byte)Math.Round(palette[b, 0]), (byte)Math.Round(palette[b, 1]), (byte)Math.Round(palette[b, 2]), 255);
            return result;
        }

        public static int Pack(Color32 c) => (c.r << 16) | (c.g << 8) | c.b;
        public static Color32 Unpack(int k) => new Color32((byte)(k >> 16), (byte)(k >> 8), (byte)k, 255);
        static int Channel(int key, int axis) => (key >> (16 - 8 * axis)) & 255;
    }

    /// <summary>
    ///     Maps colours to palette indices. Palette colours map to themselves exactly; anything else goes to the
    ///     nearest entry, worked out once per 6-bit-per-channel cell and remembered
    /// </summary>
    public sealed class PaletteMapper
    {
        public readonly Color32[] Palette;
        readonly Dictionary<int, byte> exact = new Dictionary<int, byte>();
        readonly short[] cache = new short[1 << 18];

        public PaletteMapper(Color32[] palette)
        {
            Palette = palette;
            for (int i = 0; i < palette.Length; i++) exact.TryAdd(Quantiser.Pack(palette[i]), (byte)i);
            for (int i = 0; i < cache.Length; i++) cache[i] = -1;
        }

        public byte Index(int r, int g, int b)
        {
            r = Mathf.Clamp(r, 0, 255);
            g = Mathf.Clamp(g, 0, 255);
            b = Mathf.Clamp(b, 0, 255);
            if (exact.TryGetValue((r << 16) | (g << 8) | b, out byte e)) return e;
            int cell = ((r >> 2) << 12) | ((g >> 2) << 6) | (b >> 2);
            short known = cache[cell];
            if (known >= 0) return (byte)known;
            int cr = (r & ~3) + 2, cg = (g & ~3) + 2, cb = (b & ~3) + 2;
            int best = 0, bestD = int.MaxValue;
            for (int i = 0; i < Palette.Length; i++)
            {
                int dr = Palette[i].r - cr, dg = Palette[i].g - cg, db = Palette[i].b - cb;
                int d = dr * dr + dg * dg + db * db;
                if (d < bestD)
                {
                    bestD = d;
                    best = i;
                }
            }
            cache[cell] = (short)best;
            return (byte)best;
        }

        /// <summary> Indexes a frame; with dithering, each pixel's error is spread to its unvisited neighbours (Floyd–Steinberg) </summary>
        public void Map(Color32[] pixels, int width, int height, bool dither, byte[] output)
        {
            if (!dither)
            {
                for (int i = 0; i < pixels.Length; i++) output[i] = Index(pixels[i].r, pixels[i].g, pixels[i].b);
                return;
            }
            var row = new float[(width + 2) * 3];
            var next = new float[(width + 2) * 3];
            for (int y = 0; y < height; y++)
            {
                Array.Clear(next, 0, next.Length);
                for (int x = 0; x < width; x++)
                {
                    var p = pixels[y * width + x];
                    int o = (x + 1) * 3;
                    float r = p.r + row[o], g = p.g + row[o + 1], b = p.b + row[o + 2];
                    byte i = Index((int)Math.Round(r), (int)Math.Round(g), (int)Math.Round(b));
                    output[y * width + x] = i;
                    var q = Palette[i];
                    Spread(r - q.r, g - q.g, b - q.b, row, next, o);
                }
                (row, next) = (next, row);
            }
        }

        static void Spread(float er, float eg, float eb, float[] row, float[] next, int o)
        {
            void Add(float[] a, int at, float w)
            {
                a[at] += er * w;
                a[at + 1] += eg * w;
                a[at + 2] += eb * w;
            }
            Add(row, o + 3, 7f / 16f);
            Add(next, o - 3, 3f / 16f);
            Add(next, o, 5f / 16f);
            Add(next, o + 3, 1f / 16f);
        }
    }

    /// <summary>
    ///     GIF's variable-width LZW: codes start one bit wider than the palette index, grow to 12 bits as the
    ///     dictionary fills, and a clear code starts over when it reaches 4096 entries. Bits are packed least
    ///     significant first
    /// </summary>
    public static class Lzw
    {
        public static byte[] Encode(byte[] indices, int minCodeSize)
        {
            int clear = 1 << minCodeSize, end = clear + 1;
            int size = minCodeSize + 1, next = end + 1;
            var child = new short[4096 << minCodeSize];
            var output = new MemoryStream(indices.Length / 2 + 16);
            int buffer = 0, bits = 0;

            void Emit(int code)
            {
                buffer |= code << bits;
                bits += size;
                while (bits >= 8)
                {
                    output.WriteByte((byte)buffer);
                    buffer >>= 8;
                    bits -= 8;
                }
            }

            Emit(clear);
            if (indices.Length == 0)
            {
                Emit(end);
                if (bits > 0) output.WriteByte((byte)buffer);
                return output.ToArray();
            }

            int prefix = indices[0];
            for (int i = 1; i < indices.Length; i++)
            {
                int c = indices[i];
                int slot = (prefix << minCodeSize) | c;
                int found = child[slot];
                if (found != 0)
                {
                    prefix = found;
                    continue;
                }
                Emit(prefix);
                child[slot] = (short)next;
                next++;
                // The decoder adds each entry one code later than this, so the width grows one code later too
                if (next > (1 << size) && size < 12) size++;
                if (next == 4096)
                {
                    Emit(clear);
                    Array.Clear(child, 0, child.Length);
                    size = minCodeSize + 1;
                    next = end + 1;
                }
                prefix = c;
            }
            Emit(prefix);
            if (next == (1 << size) && size < 12) size++;
            Emit(end);
            if (bits > 0) output.WriteByte((byte)buffer);
            return output.ToArray();
        }

        public static byte[] Decode(byte[] data, int minCodeSize, int count)
        {
            int clear = 1 << minCodeSize, end = clear + 1;
            var prefix = new short[4096];
            var suffix = new byte[4096];
            var length = new short[4096];
            for (int i = 0; i < clear; i++)
            {
                suffix[i] = (byte)i;
                length[i] = 1;
                prefix[i] = -1;
            }
            var output = new byte[count];
            int written = 0, size = minCodeSize + 1, next = end + 1, previous = -1;
            int buffer = 0, bits = 0, at = 0;
            var stack = new byte[4096];

            while (written < count)
            {
                while (bits < size)
                {
                    if (at >= data.Length) return output;
                    buffer |= data[at++] << bits;
                    bits += 8;
                }
                int code = buffer & ((1 << size) - 1);
                buffer >>= size;
                bits -= size;

                if (code == clear)
                {
                    size = minCodeSize + 1;
                    next = end + 1;
                    previous = -1;
                    continue;
                }
                if (code == end) break;

                int first;
                if (previous < 0)
                {
                    if (code >= clear) throw new InvalidDataException("A GIF stream cannot start with a dictionary code");
                    output[written++] = (byte)code;
                    previous = code;
                    continue;
                }

                // The code just being defined is the previous string plus its own first byte
                int walk = code < next ? code : previous;
                int n = 0;
                while (walk >= 0)
                {
                    stack[n++] = suffix[walk];
                    walk = prefix[walk];
                }
                first = stack[n - 1];
                if (code >= next)
                {
                    if (code > next) throw new InvalidDataException($"LZW code {code} is beyond the dictionary ({next})");
                    for (int i = n - 1; i >= 0 && written < count; i--) output[written++] = stack[i];
                    if (written < count) output[written++] = (byte)first;
                }
                else
                    for (int i = n - 1; i >= 0 && written < count; i--) output[written++] = stack[i];

                if (next < 4096)
                {
                    prefix[next] = (short)previous;
                    suffix[next] = (byte)first;
                    length[next] = (short)(length[previous] + 1);
                    next++;
                    if (next == (1 << size) && size < 12) size++;
                }
                previous = code;
            }
            return output;
        }
    }

    public class GifOptions
    {
        public int Colours = 256;
        public bool Dither = true;
        /// <summary> 0 plays forever </summary>
        public int Loops = 0;
        public int DelayCentiseconds = 4;
    }

    /// <summary> Writes an animated GIF89a: one palette for all frames, so colours do not flicker between frames </summary>
    public static class GifWriter
    {
        /// <param name="frames"> True-colour frames, top row first </param>
        public static byte[] Encode(IReadOnlyList<Color32[]> frames, int width, int height, GifOptions options, Action<float> progress = null,
            Func<bool> cancelled = null)
        {
            var palette = Quantiser.Palette(frames, Mathf.Clamp(options.Colours, 2, 256), cancelled: cancelled);
            progress?.Invoke(0.1f);
            int bitsPerIndex = 1;
            while ((1 << bitsPerIndex) < palette.Length) bitsPerIndex++;
            int tableSize = 1 << bitsPerIndex;
            int minCodeSize = Math.Max(2, bitsPerIndex);
            var mapper = new PaletteMapper(palette);

            var s = new MemoryStream();
            void U16(int v)
            {
                s.WriteByte((byte)v);
                s.WriteByte((byte)(v >> 8));
            }
            void Ascii(string text)
            {
                foreach (char ch in text) s.WriteByte((byte)ch);
            }

            Ascii("GIF89a");
            U16(width);
            U16(height);
            s.WriteByte((byte)(0x80 | (7 << 4) | (bitsPerIndex - 1)));   // global table, 8 bits per channel, its size
            s.WriteByte(0);   // background colour
            s.WriteByte(0);   // square pixels
            for (int i = 0; i < tableSize; i++)
            {
                var c = i < palette.Length ? palette[i] : new Color32(0, 0, 0, 255);
                s.WriteByte(c.r);
                s.WriteByte(c.g);
                s.WriteByte(c.b);
            }

            // The Netscape extension is what makes browsers loop it
            s.WriteByte(0x21);
            s.WriteByte(0xFF);
            s.WriteByte(11);
            Ascii("NETSCAPE2.0");
            s.WriteByte(3);
            s.WriteByte(1);
            U16(options.Loops);
            s.WriteByte(0);

            var indices = new byte[width * height];
            for (int f = 0; f < frames.Count; f++)
            {
                if (cancelled != null && cancelled()) return null;
                // Graphic control: leave the frame in place, then wait the delay
                s.WriteByte(0x21);
                s.WriteByte(0xF9);
                s.WriteByte(4);
                s.WriteByte(1 << 2);
                U16(options.DelayCentiseconds);
                s.WriteByte(0);
                s.WriteByte(0);

                s.WriteByte(0x2C);
                U16(0);
                U16(0);
                U16(width);
                U16(height);
                s.WriteByte(0);   // no local table, not interlaced

                mapper.Map(frames[f], width, height, options.Dither, indices);
                var data = Lzw.Encode(indices, minCodeSize);
                s.WriteByte((byte)minCodeSize);
                for (int at = 0; at < data.Length; at += 255)
                {
                    int n = Math.Min(255, data.Length - at);
                    s.WriteByte((byte)n);
                    s.Write(data, at, n);
                }
                s.WriteByte(0);
                progress?.Invoke(0.1f + 0.9f * (f + 1) / frames.Count);
            }
            s.WriteByte(0x3B);
            return s.ToArray();
        }
    }

    public class GifFile
    {
        public int Width, Height, Loops = -1;
        public Color32[] Palette;
        public readonly List<Color32[]> Frames = new List<Color32[]>();
        public readonly List<int> Delays = new List<int>();
    }

    /// <summary>
    ///     Reads GIFs as written above and most others: global and local palettes, delays, the loop count,
    ///     transparency and the "leave in place" and "restore to background" disposals. Interlaced images are refused
    /// </summary>
    public static class GifReader
    {
        public static GifFile Read(byte[] bytes)
        {
            int at = 0;
            byte Byte() => bytes[at++];
            int U16()
            {
                int v = bytes[at] | (bytes[at + 1] << 8);
                at += 2;
                return v;
            }
            Color32[] Table(int entries)
            {
                var t = new Color32[entries];
                for (int i = 0; i < entries; i++) t[i] = new Color32(Byte(), Byte(), Byte(), 255);
                return t;
            }

            string magic = System.Text.Encoding.ASCII.GetString(bytes, 0, 6);
            if (magic != "GIF89a" && magic != "GIF87a") throw new InvalidDataException("Not a GIF");
            at = 6;
            var gif = new GifFile { Width = U16(), Height = U16() };
            int flags = Byte();
            int background = Byte();
            Byte();
            if ((flags & 0x80) != 0) gif.Palette = Table(1 << ((flags & 7) + 1));

            var canvas = new Color32[gif.Width * gif.Height];
            int delay = 0, transparent = -1, disposal = 0;
            while (at < bytes.Length)
            {
                int block = Byte();
                if (block == 0x3B) break;
                if (block == 0x21)
                {
                    int label = Byte();
                    if (label == 0xF9)
                    {
                        Byte();
                        int packed = Byte();
                        delay = U16();
                        int t = Byte();
                        transparent = (packed & 1) != 0 ? t : -1;
                        disposal = (packed >> 2) & 7;
                        Byte();
                        continue;
                    }
                    var first = new List<byte>();
                    bool firstBlock = true;
                    for (int n = Byte(); n > 0; n = Byte())
                    {
                        if (firstBlock || label == 0xFF && first.Count < 14)
                            for (int i = 0; i < n; i++) first.Add(bytes[at + i]);
                        firstBlock = false;
                        at += n;
                    }
                    if (label == 0xFF && first.Count >= 14 && System.Text.Encoding.ASCII.GetString(first.ToArray(), 0, 11) == "NETSCAPE2.0")
                        gif.Loops = first[12] | (first[13] << 8);
                    continue;
                }
                if (block != 0x2C) throw new InvalidDataException($"Unexpected block 0x{block:X2} at byte {at - 1}");

                int left = U16(), top = U16(), w = U16(), h = U16();
                int imageFlags = Byte();
                if ((imageFlags & 0x40) != 0) throw new NotSupportedException("Interlaced GIFs are not supported");
                var table = (imageFlags & 0x80) != 0 ? Table(1 << ((imageFlags & 7) + 1)) : gif.Palette;
                int minCodeSize = Byte();
                var data = new MemoryStream();
                for (int n = Byte(); n > 0; n = Byte())
                {
                    data.Write(bytes, at, n);
                    at += n;
                }
                var indices = Lzw.Decode(data.ToArray(), minCodeSize, w * h);
                var before = disposal == 3 ? (Color32[])canvas.Clone() : null;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = indices[y * w + x];
                    if (i == transparent) continue;
                    int cx = left + x, cy = top + y;
                    if (cx < gif.Width && cy < gif.Height) canvas[cy * gif.Width + cx] = table[i];
                }
                gif.Frames.Add((Color32[])canvas.Clone());
                gif.Delays.Add(delay);
                if (disposal == 2)
                    for (int y = top; y < top + h && y < gif.Height; y++)
                    for (int x = left; x < left + w && x < gif.Width; x++)
                        canvas[y * gif.Width + x] = default;
                else if (disposal == 3) canvas = before;
                delay = 0;
                transparent = -1;
                disposal = 0;
            }
            return gif;
        }
    }
}
