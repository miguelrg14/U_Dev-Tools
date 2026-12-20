// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using DevTools.Shared;
using UnityEngine;
using UnityEngine.Rendering;

namespace DevTools.VectorGraphics
{
    /// <summary>
    ///     A TrueType font read from its bytes: one glyph's outline with its control points, and text drawn from a
    ///     signed distance field atlas, next to the same atlas read as plain coverage
    /// </summary>
    [DemoScene("VG_VectorGraphics")]
    public class VectorGraphicsDemo : MonoBehaviour
    {
        const string Characters = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~áéíóúñüçÁÉÍÓÚÑ¿¡€";
        const string Sample =
            "Signed distance fields\n" +
            "keep text sharp at any zoom.\n" +
            "The quick brown fox jumps over the lazy dog.\n" +
            "0123456789  ¿Qué tal? ¡Años, pingüino!";

        TrueTypeFont font;
        GlyphAtlas atlas;
        Texture2D sdfTexture, coverageTexture;
        Material material;
        Mesh textMesh, atlasMesh;
        ShapeBatch shapes;
        Camera2D camera2D;

        bool coverage, showAtlas, showPoints = true;
        float weight, outline;
        string glyphText = "g";
        float buildMs;
        int lines, curves;

        static readonly Vector2 GlyphOrigin = new Vector2(-9.5f, -2.5f);
        const float GlyphEm = 7f;

        void Awake()
        {
            font = new TrueTypeFont(Resources.Load<TextAsset>("Inter-Regular").bytes);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            atlas = GlyphAtlas.Build(font, Characters, 48, 6);
            buildMs = (float)watch.Elapsed.TotalMilliseconds;
            sdfTexture = MakeTexture(atlas.Sdf);
            coverageTexture = MakeTexture(atlas.Coverage);
            material = new Material(Shader.Find("Hidden/DevTools/SdfText")) { hideFlags = HideFlags.HideAndDontSave };
            shapes = new ShapeBatch();

            var cam = Camera.main;
            if (cam != null)
            {
                if (!cam.TryGetComponent(out camera2D)) camera2D = cam.gameObject.AddComponent<Camera2D>();
                camera2D.View = new Rect(-10f, -4.6f, 25f, 9.2f);
                cam.backgroundColor = new Color32(24, 26, 34, 255);
            }

            var args = Environment.GetCommandLineArgs();
            coverage = Array.IndexOf(args, "-vgCoverage") >= 0;
            if (Array.IndexOf(args, "-vgZoom") >= 0 && camera2D != null) camera2D.View = new Rect(-0.05f, 3.6f, 0.9f, 0.4f);

            BuildText();
        }

        Texture2D MakeTexture(byte[] pixels)
        {
            var texture = new Texture2D(atlas.Width, atlas.Height, TextureFormat.R8, false, true)
            {
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            texture.SetPixelData(pixels, 0);
            texture.Apply(false, true);
            return texture;
        }

        static Color Lin(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        void BuildText()
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            var quads = new List<TextLayout.Quad>();

            void Add(string text, float em, Vector2 topLeft, Color color)
            {
                var size = TextLayout.Build(font, atlas, text, em, topLeft, quads);
                foreach (var q in quads)
                {
                    int i = vertices.Count;
                    vertices.Add(new Vector3(q.World.xMin, q.World.yMin));
                    vertices.Add(new Vector3(q.World.xMax, q.World.yMin));
                    vertices.Add(new Vector3(q.World.xMax, q.World.yMax));
                    vertices.Add(new Vector3(q.World.xMin, q.World.yMax));
                    uvs.Add(new Vector2(q.Uv.xMin, q.Uv.yMin));
                    uvs.Add(new Vector2(q.Uv.xMax, q.Uv.yMin));
                    uvs.Add(new Vector2(q.Uv.xMax, q.Uv.yMax));
                    uvs.Add(new Vector2(q.Uv.xMin, q.Uv.yMax));
                    for (int k = 0; k < 4; k++) colors.Add(Lin(color));
                    triangles.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                }
            }

            // The same paragraph at three sizes, each twice the last
            float y = 4f;
            float[] ems = { 0.2f, 0.4f, 0.8f };
            foreach (float em in ems)
            {
                Add(Sample, em, new Vector2(0f, y), Color.white);
                y -= font.LineHeight * em / font.UnitsPerEm * 4f + 0.3f;
            }
            Add("Aa", 2f, new Vector2(12f, 4.2f), new Color(1f, 0.8f, 0.4f));
            // The chosen glyph, filled under its outline
            Add(glyphText, GlyphEm, GlyphOrigin + new Vector2(0f, font.Ascender * GlyphEm / font.UnitsPerEm), new Color(0.35f, 0.55f, 0.9f, 0.35f));

            textMesh ??= new Mesh { indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            textMesh.Clear();
            textMesh.SetVertices(vertices);
            textMesh.SetUVs(0, uvs);
            textMesh.SetColors(colors);
            textMesh.SetTriangles(triangles, 0);
            textMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e4f);

            // A quad showing the atlas itself
            atlasMesh ??= new Mesh { hideFlags = HideFlags.HideAndDontSave };
            float h = 9f, w = h * atlas.Width / atlas.Height;
            var at = new Vector3(-10f, -5f);
            atlasMesh.SetVertices(new[] { at, at + new Vector3(w, 0f), at + new Vector3(w, h), at + new Vector3(0f, h) });
            atlasMesh.SetUVs(0, new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up });
            atlasMesh.SetColors(new[] { Color.white, Color.white, Color.white, Color.white });
            atlasMesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);

            var glyph = font.GetGlyph(glyphText.Length > 0 ? glyphText[0] : 'g');
            lines = curves = 0;
            foreach (var s in glyph.Segments)
                if (s.IsLine) lines++;
                else curves++;
        }

        void OnDestroy()
        {
            shapes?.Dispose();
            if (textMesh != null) Destroy(textMesh);
            if (atlasMesh != null) Destroy(atlasMesh);
            if (sdfTexture != null) Destroy(sdfTexture);
            if (coverageTexture != null) Destroy(coverageTexture);
            if (material != null) Destroy(material);
        }

        void Update()
        {
            material.mainTexture = coverage ? coverageTexture : sdfTexture;
            material.SetFloat("_Mode", coverage ? 1f : 0f);
            material.SetFloat("_Weight", weight);
            material.SetFloat("_Outline", outline);
            material.SetColor("_OutlineColor", Lin(new Color(0.9f, 0.3f, 0.45f)));
            var parameters = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(parameters, showAtlas ? atlasMesh : textMesh, 0, Matrix4x4.identity);

            shapes.Clear();
            if (!showAtlas && glyphText.Length > 0) DrawOutline(font.GetGlyph(glyphText[0]));
            shapes.Render();
        }

        void DrawOutline(Glyph glyph)
        {
            float unit = GlyphEm / font.UnitsPerEm;
            Vector3 W(Vector2 p) => GlyphOrigin + p * unit;
            // Baseline and advance
            shapes.Line(W(new Vector2(-200f, 0f)), W(new Vector2(glyph.Advance + 200f, 0f)), Lin(new Color(1f, 1f, 1f, 0.25f)));
            shapes.Line(W(new Vector2(glyph.Advance, font.Descender)), W(new Vector2(glyph.Advance, font.Ascender)), Lin(new Color(1f, 1f, 1f, 0.15f)));
            shapes.Line(W(new Vector2(0f, font.Descender)), W(new Vector2(0f, font.Ascender)), Lin(new Color(1f, 1f, 1f, 0.15f)));
            var curve = new List<Vector3>();
            foreach (var s in glyph.Segments)
            {
                curve.Clear();
                int steps = s.IsLine ? 1 : 16;
                for (int i = 0; i <= steps; i++) curve.Add(W(s.Evaluate(i / (float)steps)));
                shapes.ThickPolyline(curve, 0.03f, Lin(s.IsLine ? new Color(0.5f, 0.9f, 0.6f) : new Color(0.45f, 0.8f, 1f)));
                if (!showPoints) continue;
                if (!s.IsLine)
                {
                    shapes.ThickLine(W(s.P0), W(s.P1), 0.012f, Lin(new Color(1f, 0.75f, 0.3f, 0.6f)));
                    shapes.ThickLine(W(s.P1), W(s.P2), 0.012f, Lin(new Color(1f, 0.75f, 0.3f, 0.6f)));
                    shapes.Disc(W(s.P1), 0.05f, Lin(new Color(1f, 0.75f, 0.3f)));
                }
                shapes.Disc(W(s.P0), 0.07f, Lin(Color.white));
            }
        }

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Vector Graphics", "TrueType outlines, distance-field text");
            PanelGUI.Header("Text");
            int mode = PanelGUI.Toolbar(coverage ? 1 : 0, new[] { "Distance field", "Coverage" });
            coverage = mode == 1;
            using (new GUIEnabled(!coverage))
            {
                weight = PanelGUI.Slider("Weight", weight, -0.15f, 0.15f, "+0.00;-0.00");
                outline = PanelGUI.Slider("Outline", outline, 0f, 0.3f);
            }
            showAtlas = PanelGUI.Toggle("Show the atlas", showAtlas);
            PanelGUI.Muted("Zoom in with the wheel: the distance field stays sharp, coverage turns soft.");

            PanelGUI.Header("Glyph");
            string typed = GUILayout.TextField(glyphText, 1);
            if (typed != glyphText && (typed.Length == 0 || font.HasCharacter(typed[0])))
            {
                glyphText = typed;
                if (typed.Length > 0 && !atlas.Entries.ContainsKey(typed[0])) glyphText = "g";
                BuildText();
            }
            if (glyphText.Length > 0)
            {
                var g = font.GetGlyph(glyphText[0]);
                PanelGUI.Value("Glyph index", $"{g.Index}{(g.IsComposite ? " (composite)" : "")}");
                PanelGUI.Value("Contours", $"{g.Contours.Count}");
                PanelGUI.Value("Lines · curves", $"{lines} · {curves}");
                PanelGUI.Value("Advance", $"{g.Advance} units");
            }
            showPoints = PanelGUI.Toggle("Control points", showPoints);

            PanelGUI.Header("Font");
            PanelGUI.Value("Units per em", $"{font.UnitsPerEm}");
            PanelGUI.Value("Glyphs in file", $"{font.GlyphCount}");
            PanelGUI.Value("Atlas", $"{atlas.Width} × {atlas.Height}, {atlas.Entries.Count} chars");
            PanelGUI.Value("Built in", $"{buildMs:0} ms");
            PanelGUI.Muted("Inter, SIL Open Font License.");
            PanelGUI.End();
        }

        readonly struct GUIEnabled : IDisposable
        {
            readonly bool was;

            public GUIEnabled(bool enabled)
            {
                was = GUI.enabled;
                GUI.enabled = enabled;
            }

            public void Dispose() => GUI.enabled = was;
        }
    }
}
