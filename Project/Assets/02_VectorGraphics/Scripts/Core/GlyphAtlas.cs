// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.VectorGraphics
{
    /// <summary>
    ///     Glyphs rasterised into one texture, twice: as a signed distance field (128 = on the edge, more = inside,
    ///     <see cref="Spread"/> pixels of range each way) and as plain coverage (4 × 4 samples per pixel), so the two
    ///     can be compared at any zoom
    /// </summary>
    public sealed class GlyphAtlas
    {
        public struct Entry
        {
            public Glyph Glyph;
            public RectInt Pixels;     // where the cell is in the atlas
            public Vector2 Origin;     // font units of the cell's lower-left corner
        }

        public int Width { get; private set; }
        public int Height { get; private set; }
        public int PixelsPerEm { get; private set; }
        public int Spread { get; private set; }
        public float Scale { get; private set; } // pixels per font unit
        public byte[] Sdf { get; private set; }
        public byte[] Coverage { get; private set; }
        public readonly Dictionary<char, Entry> Entries = new Dictionary<char, Entry>();

        public static GlyphAtlas Build(TrueTypeFont font, string characters, int pixelsPerEm = 48, int spread = 6, int width = 512)
        {
            var atlas = new GlyphAtlas
            {
                PixelsPerEm = pixelsPerEm, Spread = spread, Width = width, Scale = pixelsPerEm / (float)font.UnitsPerEm,
            };

            // Shelf packing: left to right, a new row when one is full
            int x = 0, y = 0, rowHeight = 0;
            var placed = new List<(char c, Glyph g, RectInt r)>();
            foreach (char c in characters)
            {
                if (atlas.Entries.ContainsKey(c) || !font.HasCharacter(c)) continue;
                var glyph = font.GetGlyph(c);
                if (glyph.Contours.Count == 0)
                {
                    atlas.Entries[c] = new Entry { Glyph = glyph };
                    continue;
                }
                int w = Mathf.CeilToInt(glyph.Bounds.width * atlas.Scale) + 2 * spread + 1;
                int h = Mathf.CeilToInt(glyph.Bounds.height * atlas.Scale) + 2 * spread + 1;
                if (x + w > width)
                {
                    x = 0;
                    y += rowHeight;
                    rowHeight = 0;
                }
                var rect = new RectInt(x, y, w, h);
                placed.Add((c, glyph, rect));
                x += w;
                rowHeight = Mathf.Max(rowHeight, h);
            }
            atlas.Height = Mathf.NextPowerOfTwo(y + rowHeight);
            atlas.Sdf = new byte[width * atlas.Height];
            atlas.Coverage = new byte[width * atlas.Height];

            foreach (var (c, glyph, rect) in placed)
            {
                var origin = glyph.Bounds.min - Vector2.one * (spread / atlas.Scale);
                atlas.Entries[c] = new Entry { Glyph = glyph, Pixels = rect, Origin = origin };
                atlas.Rasterise(glyph, rect, origin);
            }
            return atlas;
        }

        void Rasterise(Glyph glyph, RectInt rect, Vector2 origin)
        {
            var edges = Outline.Flatten(glyph, 16);
            var segments = new List<Segment>(glyph.Segments);
            var boxes = new Rect[segments.Count];
            for (int i = 0; i < boxes.Length; i++)
            {
                var s = segments[i];
                boxes[i] = Rect.MinMaxRect(Mathf.Min(s.P0.x, Mathf.Min(s.P1.x, s.P2.x)), Mathf.Min(s.P0.y, Mathf.Min(s.P1.y, s.P2.y)),
                                           Mathf.Max(s.P0.x, Mathf.Max(s.P1.x, s.P2.x)), Mathf.Max(s.P0.y, Mathf.Max(s.P1.y, s.P2.y)));
            }
            var crossings = new List<(float x, int dir)>();
            float unit = 1f / Scale;

            for (int py = 0; py < rect.height; py++)
            {
                // Signed distance at pixel centres: sign from the winding along this row, size from the curves
                float fy = origin.y + (py + 0.5f) * unit;
                Outline.Crossings(edges, fy, crossings);
                for (int px = 0; px < rect.width; px++)
                {
                    float fx = origin.x + (px + 0.5f) * unit;
                    var p = new Vector2(fx, fy);
                    float best = float.MaxValue;
                    for (int i = 0; i < segments.Count; i++)
                    {
                        // A curve lies inside its control triangle's box: skip boxes farther than the best so far
                        var b = boxes[i];
                        float dx = Mathf.Max(0f, Mathf.Max(b.xMin - fx, fx - b.xMax)), dy = Mathf.Max(0f, Mathf.Max(b.yMin - fy, fy - b.yMax));
                        if (dx * dx + dy * dy >= best * best) continue;
                        best = Mathf.Min(best, Outline.Distance(p, segments[i]));
                    }
                    bool inside = Outline.Winding(crossings, fx) != 0;
                    float d = (inside ? best : -best) * Scale / Spread;
                    Sdf[(rect.y + py) * Width + rect.x + px] = (byte)Mathf.Clamp(Mathf.RoundToInt(128f + d * 127f), 0, 255);
                }
            }

            // Coverage: 4 × 4 samples a pixel, one scanline per sample row
            var counts = new int[rect.width];
            for (int py = 0; py < rect.height; py++)
            {
                System.Array.Clear(counts, 0, counts.Length);
                for (int sy = 0; sy < 4; sy++)
                {
                    float fy = origin.y + (py + (sy + 0.5f) / 4f) * unit;
                    Outline.Crossings(edges, fy, crossings);
                    if (crossings.Count == 0) continue;
                    for (int px = 0; px < rect.width; px++)
                    for (int sx = 0; sx < 4; sx++)
                        if (Outline.Winding(crossings, origin.x + (px + (sx + 0.5f) / 4f) * unit) != 0) counts[px]++;
                }
                for (int px = 0; px < rect.width; px++)
                    Coverage[(rect.y + py) * Width + rect.x + px] = (byte)Mathf.RoundToInt(counts[px] * 255f / 16f);
            }
        }

        /// <summary> Bilinear sample of a channel at atlas pixel coordinates (pixel centres at +0.5), 0…1 </summary>
        public float Sample(byte[] channel, float x, float y)
        {
            x -= 0.5f;
            y -= 0.5f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(x), 0, Width - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(y), 0, Height - 1);
            int x1 = Mathf.Min(x0 + 1, Width - 1), y1 = Mathf.Min(y0 + 1, Height - 1);
            float tx = Mathf.Clamp01(x - x0), ty = Mathf.Clamp01(y - y0);
            float a = Mathf.Lerp(channel[y0 * Width + x0], channel[y0 * Width + x1], tx);
            float b = Mathf.Lerp(channel[y1 * Width + x0], channel[y1 * Width + x1], tx);
            return Mathf.Lerp(a, b, ty) / 255f;
        }
    }

    /// <summary> Lays a string out as one quad per glyph, using advances only (Inter keeps its kerning in GPOS, not read here) </summary>
    public static class TextLayout
    {
        public struct Quad
        {
            public Rect World;
            public Rect Uv;
            public char Character;
        }

        /// <summary> Returns the size of the block. <paramref name="emSize"/> is world units per em; lines go down </summary>
        public static Vector2 Build(TrueTypeFont font, GlyphAtlas atlas, string text, float emSize, Vector2 topLeft, List<Quad> into)
        {
            into.Clear();
            float unit = emSize / font.UnitsPerEm;
            float lineHeight = font.LineHeight * unit;
            Vector2 pen = topLeft + Vector2.down * font.Ascender * unit;
            float widest = 0f;
            int lines = 1;
            foreach (char c in text)
            {
                if (c == '\n')
                {
                    widest = Mathf.Max(widest, pen.x - topLeft.x);
                    pen = new Vector2(topLeft.x, pen.y - lineHeight);
                    lines++;
                    continue;
                }
                if (!atlas.Entries.TryGetValue(c, out var entry)) continue;
                if (entry.Pixels.width > 0)
                {
                    var r = entry.Pixels;
                    into.Add(new Quad
                    {
                        Character = c,
                        World = new Rect(pen + entry.Origin * unit, new Vector2(r.width, r.height) / atlas.Scale * unit),
                        Uv = new Rect(r.x / (float)atlas.Width, r.y / (float)atlas.Height, r.width / (float)atlas.Width, r.height / (float)atlas.Height),
                    });
                }
                pen.x += entry.Glyph.Advance * unit;
            }
            widest = Mathf.Max(widest, pen.x - topLeft.x);
            return new Vector2(widest, lines * lineHeight);
        }
    }
}
