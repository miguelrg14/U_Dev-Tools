// Miguel Rodríguez Gallego
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DevTools.VectorGraphics.Tests
{
    public class VectorGraphicsTests
    {
        static TrueTypeFont font;

        static TrueTypeFont Font => font ??= new TrueTypeFont(Resources.Load<TextAsset>("Inter-Regular").bytes);

        static IEnumerable<char> Printable()
        {
            for (char c = '!'; c <= '~'; c++) yield return c;
        }

        [Test]
        public void TheFontReadsItsMetricsAndCharacterMap()
        {
            var f = Font;
            Debug.Log($"Font: {f.UnitsPerEm} units per em, {f.GlyphCount} glyphs, ascender {f.Ascender}, descender {f.Descender}");
            Assert.Greater(f.UnitsPerEm, 0);
            Assert.Greater(f.GlyphCount, 200);
            Assert.Greater(f.Ascender, 0);
            Assert.Less(f.Descender, 0);
            foreach (char c in Printable()) Assert.IsTrue(f.HasCharacter(c), $"'{c}' mapped");
            Assert.Less(f.GetGlyph('i').Advance, f.GetGlyph('W').Advance);
            var space = f.GetGlyph(' ');
            Assert.AreEqual(0, space.Contours.Count);
            Assert.Greater(space.Advance, 0);
            Assert.AreEqual(2, f.GetGlyph('o').Contours.Count, "an o is a ring: outside and hole");
            Assert.AreEqual(3, f.GetGlyph('B').Contours.Count);
        }

        [Test]
        public void EveryContourIsClosedAndMatchesTheBoundsInItsHeader()
        {
            var accented = "éàüñÅçÉ";
            foreach (char c in new List<char>(Printable()) { 'é', 'à', 'ü', 'ñ', 'Å', 'ç', 'É' })
            {
                var g = Font.GetGlyph(c);
                Assert.Greater(g.Contours.Count, 0, $"'{c}'");
                float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
                foreach (var contour in g.Contours)
                {
                    for (int i = 0; i < contour.Count; i++)
                    {
                        var s = contour[i];
                        Assert.AreEqual(s.P2, contour[(i + 1) % contour.Count].P0, $"'{c}' contour joins up");
                        foreach (var p in s.IsLine ? new[] { s.P0, s.P2 } : new[] { s.P0, s.P1, s.P2 })
                        {
                            xMin = Mathf.Min(xMin, p.x);
                            yMin = Mathf.Min(yMin, p.y);
                            xMax = Mathf.Max(xMax, p.x);
                            yMax = Mathf.Max(yMax, p.y);
                        }
                    }
                }
                // The header stores the bounds of all points, on and off the curve
                Assert.AreEqual(g.Bounds.xMin, xMin, 1f, $"'{c}'");
                Assert.AreEqual(g.Bounds.yMin, yMin, 1f, $"'{c}'");
                Assert.AreEqual(g.Bounds.xMax, xMax, 1f, $"'{c}'");
                Assert.AreEqual(g.Bounds.yMax, yMax, 1f, $"'{c}'");
            }
            int composites = 0;
            foreach (char c in accented)
                if (Font.GetGlyph(c).IsComposite) composites++;
            Debug.Log($"Composite glyphs among {accented}: {composites}");
        }

        [Test]
        public void DistanceToACurveMatchesDenseSampling()
        {
            var random = new System.Random(4);
            float R() => (float)random.NextDouble() * 2f - 1f;
            float worst = 0f;
            for (int trial = 0; trial < 300; trial++)
            {
                var s = Segment.Curve(new Vector2(R(), R()), new Vector2(R(), R()) * 2f, new Vector2(R(), R()));
                var p = new Vector2(R(), R()) * 1.5f;
                float sampled = float.MaxValue;
                for (int i = 0; i <= 20000; i++) sampled = Mathf.Min(sampled, (s.Evaluate(i / 20000f) - p).magnitude);
                float exact = Outline.Distance(p, s);
                Assert.LessOrEqual(exact, sampled + 1e-5f, "never farther than a sampled point");
                worst = Mathf.Max(worst, sampled - exact);
            }
            Debug.Log($"Curve distance: worst gap to 20 000 samples {worst:E2}");
            Assert.Less(worst, 1e-3f);
        }

        [Test]
        public void TheFilledAreaEqualsTheExactAreaOfTheOutline()
        {
            foreach (char c in "oeB8g@&")
            {
                var g = Font.GetGlyph(c);
                var edges = Outline.Flatten(g, 64);
                var crossings = new List<(float x, int dir)>();
                // Exact span lengths along fine scanlines: no sampling in x
                double area = 0;
                int rows = 2000;
                float dy = g.Bounds.height / rows;
                for (int r = 0; r < rows; r++)
                {
                    Outline.Crossings(edges, g.Bounds.yMin + (r + 0.5f) * dy, crossings);
                    int w = 0;
                    for (int i = 0; i < crossings.Count; i++)
                    {
                        int before = w;
                        w += crossings[i].dir;
                        if (before == 0 && w != 0) area -= crossings[i].x * (double)dy;
                        if (before != 0 && w == 0) area += crossings[i].x * (double)dy;
                    }
                }
                float exact = Mathf.Abs(Outline.SignedArea(g));
                Assert.AreEqual(exact, area, exact * 0.002, $"'{c}'");
            }
            Assert.Less(Mathf.Abs(Outline.SignedArea(Font.GetGlyph('o'))), Mathf.Abs(Outline.SignedArea(Font.GetGlyph('O'))) * 0.8f, "the hole counts against the area");
        }

        [Test]
        public void TheDistanceFieldAgreesWithCoverageAndChangesAtMostOnePixelPerPixel()
        {
            var atlas = GlyphAtlas.Build(Font, "g&R", 48, 6);
            float step = 127f / atlas.Spread;
            foreach (var entry in atlas.Entries.Values)
            {
                var r = entry.Pixels;
                int disagree = 0, total = 0;
                for (int y = r.yMin; y < r.yMax; y++)
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    int i = y * atlas.Width + x;
                    bool sdfInside = atlas.Sdf[i] > 128, covered = atlas.Coverage[i] > 128;
                    total++;
                    if (sdfInside != covered) disagree++;
                    if (x + 1 < r.xMax) Assert.LessOrEqual(Mathf.Abs(atlas.Sdf[i] - atlas.Sdf[i + 1]), step + 1.5f);
                    if (y + 1 < r.yMax) Assert.LessOrEqual(Mathf.Abs(atlas.Sdf[i] - atlas.Sdf[i + atlas.Width]), step + 1.5f);
                }
                Assert.Less(disagree, total * 0.02f, "only on edge pixels");
            }
        }

        [Test]
        public void ZoomedInTheDistanceFieldKeepsTheShapeBetterThanCoverage()
        {
            var atlas = GlyphAtlas.Build(Font, "aSg&", 24, 4);
            const int zoom = 8;
            int sdfWrong = 0, coverageWrong = 0, edge = 0;
            var crossings = new List<(float x, int dir)>();
            foreach (var entry in atlas.Entries.Values)
            {
                var edges = Outline.Flatten(entry.Glyph, 64);
                var r = entry.Pixels;
                for (int y = 0; y < r.height * zoom; y++)
                {
                    float py = (y + 0.5f) / zoom;
                    Outline.Crossings(edges, entry.Origin.y + py / atlas.Scale, crossings);
                    for (int x = 0; x < r.width * zoom; x++)
                    {
                        float px = (x + 0.5f) / zoom;
                        bool truth = Outline.Winding(crossings, entry.Origin.x + px / atlas.Scale) != 0;
                        bool sdf = atlas.Sample(atlas.Sdf, r.x + px, r.y + py) > 0.5f;
                        float coverage = atlas.Sample(atlas.Coverage, r.x + px, r.y + py);
                        bool cov = coverage > 0.5f;
                        if (coverage > 0.02f && coverage < 0.98f) edge++;
                        if (sdf != truth) sdfWrong++;
                        if (cov != truth) coverageWrong++;
                    }
                }
            }
            Debug.Log($"Zoom ×{zoom} at 24 px/em: wrong samples SDF {sdfWrong}, coverage {coverageWrong}, of {edge} blurred by coverage");
            Assert.Less(sdfWrong, coverageWrong);
        }

        [Test]
        public void TextAdvancesGlyphByGlyphAndLineByLine()
        {
            var atlas = GlyphAtlas.Build(Font, "AV", 32, 4);
            var quads = new List<TextLayout.Quad>();
            float em = 2f, unit = em / Font.UnitsPerEm;
            var size = TextLayout.Build(Font, atlas, "AV", em, Vector2.zero, quads);
            Assert.AreEqual((Font.GetGlyph('A').Advance + Font.GetGlyph('V').Advance) * unit, size.x, 1e-4f);
            Assert.AreEqual(2, quads.Count);
            var two = TextLayout.Build(Font, atlas, "A\nV", em, Vector2.zero, quads);
            Assert.AreEqual(2 * Font.LineHeight * unit, two.y, 1e-4f);
            Assert.Greater(quads[0].World.yMin, quads[1].World.yMax - 0.01f, "the second line sits below the first");
            // The glyph's own outline lies inside its quad, with the spread around it
            var a = quads[0].World;
            var bounds = Font.GetGlyph('A').Bounds;
            Assert.AreEqual(bounds.xMin * unit - 4f / atlas.Scale * unit, a.xMin, 1e-4f);
        }
    }
}
