// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.VectorGraphics
{
    /// <summary> One piece of an outline: a quadratic Bézier from P0 to P2 pulled toward P1, or a straight line </summary>
    public struct Segment
    {
        public Vector2 P0, P1, P2;
        public bool IsLine;

        public static Segment Line(Vector2 a, Vector2 b) => new Segment { P0 = a, P1 = (a + b) * 0.5f, P2 = b, IsLine = true };
        public static Segment Curve(Vector2 a, Vector2 c, Vector2 b) => new Segment { P0 = a, P1 = c, P2 = b };

        public Vector2 Evaluate(float t)
        {
            float u = 1f - t;
            return u * u * P0 + 2f * u * t * P1 + t * t * P2;
        }
    }

    /// <summary> A glyph's outline in font units: closed contours of segments, plus its advance width </summary>
    public sealed class Glyph
    {
        public int Index;
        public int Advance;
        public Rect Bounds;           // from the glyf header
        public readonly List<List<Segment>> Contours = new List<List<Segment>>();
        public bool IsComposite;

        public IEnumerable<Segment> Segments
        {
            get
            {
                foreach (var c in Contours)
                foreach (var s in c) yield return s;
            }
        }
    }

    /// <summary>
    ///     Reads the parts of a TrueType file needed to draw text: units per em, line metrics, advances, the
    ///     character map (formats 4 and 12) and the glyf outlines, simple and composite. Big-endian throughout
    /// </summary>
    public sealed class TrueTypeFont
    {
        public int UnitsPerEm { get; private set; }
        public int GlyphCount { get; private set; }
        public int Ascender { get; private set; }
        public int Descender { get; private set; }
        public int LineGap { get; private set; }
        public int LineHeight => Ascender - Descender + LineGap;

        readonly byte[] data;
        readonly Dictionary<string, int> tables = new Dictionary<string, int>();
        readonly Dictionary<int, int> charToGlyph = new Dictionary<int, int>();
        readonly Dictionary<int, Glyph> cache = new Dictionary<int, Glyph>();
        int[] glyphOffsets;
        int[] advances;

        public TrueTypeFont(byte[] bytes)
        {
            data = bytes;
            uint version = U32(0);
            if (version != 0x00010000 && version != 0x74727565) throw new FormatException("Not a TrueType font (CFF outlines are not supported)");
            int count = U16(4);
            for (int i = 0; i < count; i++)
            {
                int record = 12 + i * 16;
                string tag = new string(new[] { (char)data[record], (char)data[record + 1], (char)data[record + 2], (char)data[record + 3] });
                tables[tag] = (int)U32(record + 8);
            }
            foreach (var needed in new[] { "head", "maxp", "hhea", "hmtx", "loca", "glyf", "cmap" })
                if (!tables.ContainsKey(needed)) throw new FormatException($"Missing table {needed}");

            int head = tables["head"];
            UnitsPerEm = U16(head + 18);
            bool longOffsets = S16(head + 50) != 0;
            GlyphCount = U16(tables["maxp"] + 4);

            int hhea = tables["hhea"];
            Ascender = S16(hhea + 4);
            Descender = S16(hhea + 6);
            LineGap = S16(hhea + 8);
            int metrics = U16(hhea + 34);

            advances = new int[GlyphCount];
            int hmtx = tables["hmtx"];
            for (int i = 0; i < GlyphCount; i++) advances[i] = U16(hmtx + Math.Min(i, metrics - 1) * 4);

            glyphOffsets = new int[GlyphCount + 1];
            int loca = tables["loca"];
            for (int i = 0; i <= GlyphCount; i++) glyphOffsets[i] = longOffsets ? (int)U32(loca + i * 4) : U16(loca + i * 2) * 2;

            ReadCharacterMap();
        }

        // ------------------------------------------------------------------ bytes

        int U16(int at) => data[at] << 8 | data[at + 1];
        int S16(int at) => (short)(data[at] << 8 | data[at + 1]);
        uint U32(int at) => (uint)(data[at] << 24 | data[at + 1] << 16 | data[at + 2] << 8 | data[at + 3]);
        float F2Dot14(int at) => S16(at) / 16384f;

        // ------------------------------------------------------------------ character map

        void ReadCharacterMap()
        {
            int cmap = tables["cmap"];
            int count = U16(cmap + 2);
            int best = -1, bestScore = -1;
            for (int i = 0; i < count; i++)
            {
                int platform = U16(cmap + 4 + i * 8), encoding = U16(cmap + 6 + i * 8);
                int offset = cmap + (int)U32(cmap + 8 + i * 8);
                int format = U16(offset);
                // Prefer the full Unicode table (format 12), then the basic plane (format 4)
                int score = format == 12 && (platform == 3 && encoding == 10 || platform == 0) ? 2
                          : format == 4 && (platform == 3 && encoding == 1 || platform == 0) ? 1 : -1;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = offset;
                }
            }
            if (best < 0) throw new FormatException("No Unicode character map");

            if (U16(best) == 12)
            {
                uint groups = U32(best + 12);
                for (int g = 0; g < groups; g++)
                {
                    int at = best + 16 + g * 12;
                    uint start = U32(at), end = U32(at + 4), glyph = U32(at + 8);
                    for (uint c = start; c <= end && c < 0x30000; c++) charToGlyph[(int)c] = (int)(glyph + c - start);
                }
                return;
            }

            int segments = U16(best + 6) / 2;
            int ends = best + 14, starts = ends + segments * 2 + 2, deltas = starts + segments * 2, ranges = deltas + segments * 2;
            for (int s = 0; s < segments; s++)
            {
                int start = U16(starts + s * 2), end = U16(ends + s * 2), delta = S16(deltas + s * 2), range = U16(ranges + s * 2);
                for (int c = start; c <= end && c != 0xFFFF; c++)
                {
                    int glyph;
                    if (range == 0) glyph = (c + delta) & 0xFFFF;
                    else
                    {
                        // The offset is counted from where this range offset itself is stored
                        int at = ranges + s * 2 + range + (c - start) * 2;
                        glyph = U16(at);
                        if (glyph != 0) glyph = (glyph + delta) & 0xFFFF;
                    }
                    if (glyph != 0) charToGlyph[c] = glyph;
                }
            }
        }

        public bool HasCharacter(int codepoint) => charToGlyph.ContainsKey(codepoint);

        public int GlyphIndex(int codepoint) => charToGlyph.TryGetValue(codepoint, out int g) ? g : 0;

        public Glyph GetGlyph(char c) => Load(GlyphIndex(c));

        // ------------------------------------------------------------------ outlines

        public Glyph Load(int index)
        {
            if (cache.TryGetValue(index, out var cached)) return cached;
            var glyph = new Glyph { Index = index, Advance = advances[index] };
            cache[index] = glyph;
            int start = tables["glyf"] + glyphOffsets[index];
            if (glyphOffsets[index + 1] == glyphOffsets[index]) return glyph; // a space: no outline

            int contours = S16(start);
            glyph.Bounds = Rect.MinMaxRect(S16(start + 2), S16(start + 4), S16(start + 6), S16(start + 8));
            if (contours >= 0) ReadSimple(glyph, start, contours);
            else ReadComposite(glyph, start);
            return glyph;
        }

        void ReadSimple(Glyph glyph, int start, int contourCount)
        {
            int at = start + 10;
            var ends = new int[contourCount];
            for (int i = 0; i < contourCount; i++) ends[i] = U16(at + i * 2);
            at += contourCount * 2;
            int points = contourCount > 0 ? ends[contourCount - 1] + 1 : 0;
            at += 2 + U16(at); // skip the hinting instructions

            var flags = new byte[points];
            for (int i = 0; i < points;)
            {
                byte flag = data[at++];
                flags[i++] = flag;
                if ((flag & 8) != 0)
                {
                    int repeat = data[at++];
                    for (int r = 0; r < repeat && i < points; r++) flags[i++] = flag;
                }
            }

            var xs = new int[points];
            var ys = new int[points];
            int value = 0;
            for (int i = 0; i < points; i++)
            {
                byte f = flags[i];
                if ((f & 2) != 0) value += (f & 16) != 0 ? data[at++] : -data[at++];
                else if ((f & 16) == 0)
                {
                    value += S16(at);
                    at += 2;
                }
                xs[i] = value;
            }
            value = 0;
            for (int i = 0; i < points; i++)
            {
                byte f = flags[i];
                if ((f & 4) != 0) value += (f & 32) != 0 ? data[at++] : -data[at++];
                else if ((f & 32) == 0)
                {
                    value += S16(at);
                    at += 2;
                }
                ys[i] = value;
            }

            int first = 0;
            for (int c = 0; c < contourCount; c++)
            {
                int count = ends[c] - first + 1;
                var pts = new Vector2[count];
                var on = new bool[count];
                for (int i = 0; i < count; i++)
                {
                    pts[i] = new Vector2(xs[first + i], ys[first + i]);
                    on[i] = (flags[first + i] & 1) != 0;
                }
                var contour = BuildContour(pts, on);
                if (contour.Count > 0) glyph.Contours.Add(contour);
                first = ends[c] + 1;
            }
        }

        /// <summary>
        ///     Turns on- and off-curve points into segments. Two off-curve points in a row have an implied
        ///     on-curve point halfway between them
        /// </summary>
        public static List<Segment> BuildContour(Vector2[] pts, bool[] on)
        {
            var segments = new List<Segment>();
            int n = pts.Length;
            if (n < 2) return segments;

            // Start from an on-curve point, or the implied one between the last and first points
            int startIndex = Array.IndexOf(on, true);
            Vector2 start = startIndex >= 0 ? pts[startIndex] : (pts[0] + pts[n - 1]) * 0.5f;
            if (startIndex < 0) startIndex = 0;
            else startIndex = (startIndex + 1) % n;

            Vector2 current = start;
            Vector2? control = null;
            for (int k = 0; k < n; k++)
            {
                int i = (startIndex + k) % n;
                // Skip the starting on-curve point when we wrap round to it: it closes the contour below
                Vector2 p = pts[i];
                if (on[i])
                {
                    if (control.HasValue) segments.Add(Segment.Curve(current, control.Value, p));
                    else if (p != current) segments.Add(Segment.Line(current, p));
                    current = p;
                    control = null;
                }
                else
                {
                    if (control.HasValue)
                    {
                        Vector2 mid = (control.Value + p) * 0.5f;
                        segments.Add(Segment.Curve(current, control.Value, mid));
                        current = mid;
                    }
                    control = p;
                }
            }
            // Close back to the start
            if (control.HasValue) segments.Add(Segment.Curve(current, control.Value, start));
            else if (current != start) segments.Add(Segment.Line(current, start));
            return segments;
        }

        void ReadComposite(Glyph glyph, int start)
        {
            glyph.IsComposite = true;
            int at = start + 10;
            while (true)
            {
                int flags = U16(at), component = U16(at + 2);
                at += 4;
                float dx, dy;
                if ((flags & 1) != 0)
                {
                    dx = S16(at);
                    dy = S16(at + 2);
                    at += 4;
                }
                else
                {
                    dx = (sbyte)data[at];
                    dy = (sbyte)data[at + 1];
                    at += 2;
                }
                if ((flags & 2) == 0) dx = dy = 0f; // point matching: rare, not supported

                float a = 1f, b = 0f, c = 0f, d = 1f;
                if ((flags & 8) != 0)
                {
                    a = d = F2Dot14(at);
                    at += 2;
                }
                else if ((flags & 0x40) != 0)
                {
                    a = F2Dot14(at);
                    d = F2Dot14(at + 2);
                    at += 4;
                }
                else if ((flags & 0x80) != 0)
                {
                    a = F2Dot14(at);
                    b = F2Dot14(at + 2);
                    c = F2Dot14(at + 4);
                    d = F2Dot14(at + 6);
                    at += 8;
                }

                var part = Load(component);
                Vector2 Map(Vector2 p) => new Vector2(a * p.x + c * p.y + dx, b * p.x + d * p.y + dy);
                foreach (var contour in part.Contours)
                {
                    var moved = new List<Segment>(contour.Count);
                    foreach (var s in contour)
                        moved.Add(new Segment { P0 = Map(s.P0), P1 = Map(s.P1), P2 = Map(s.P2), IsLine = s.IsLine });
                    glyph.Contours.Add(moved);
                }
                if ((flags & 0x20) == 0) break;
            }
        }
    }
}
