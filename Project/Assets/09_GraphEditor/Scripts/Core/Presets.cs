// Miguel Rodríguez Gallego
using UnityEngine;

namespace DevTools.GraphEditor
{
    /// <summary> Starting graphs for the demo, laid out left to right </summary>
    public static class Presets
    {
        public static readonly string[] Names = { "Marble", "Rings", "Clouds", "Empty" };

        public static Graph Make(int index)
        {
            var g = new Graph();
            switch (index)
            {
                case 0: Marble(g); break;
                case 1: Rings(g); break;
                case 2: Clouds(g); break;
                default: g.Add(NodeKind.Output, new Vector2(10f, 0f)); break;
            }
            return g;
        }

        static void Color(Node n, Color c) => n.Values[0] = c;

        /// <summary> Veins: a sine of u bent by noise, through a gradient of two stones </summary>
        static void Marble(Graph g)
        {
            var u = g.Add(NodeKind.U, new Vector2(-12f, 4f));
            var v = g.Add(NodeKind.V, new Vector2(-12f, 0f));
            var noise = g.Add(NodeKind.Noise, new Vector2(-6f, 2f));
            g.Connect(u.Id, noise.Id, 0);
            g.Connect(v.Id, noise.Id, 1);
            noise.Values[2] = Vector4.one * 5f;
            var bend = g.Add(NodeKind.Mix, new Vector2(0f, 4f));
            g.Connect(u.Id, bend.Id, 0);
            g.Connect(noise.Id, bend.Id, 1);
            bend.Values[2] = Vector4.one * 0.3f;
            var sine = g.Add(NodeKind.Sine, new Vector2(6f, 4f));
            g.Connect(bend.Id, sine.Id, 0);
            sine.Values[1] = Vector4.one * 34f;
            var light = g.Add(NodeKind.Color, new Vector2(6f, -1f));
            Color(light, new Color(0.93f, 0.9f, 0.85f));
            var dark = g.Add(NodeKind.Color, new Vector2(6f, -5f));
            Color(dark, new Color(0.25f, 0.27f, 0.33f));
            var gradient = g.Add(NodeKind.Gradient, new Vector2(12f, 1f));
            g.Connect(sine.Id, gradient.Id, 0);
            g.Connect(dark.Id, gradient.Id, 1);
            g.Connect(light.Id, gradient.Id, 2);
            var output = g.Add(NodeKind.Output, new Vector2(18f, 1f));
            g.Connect(gradient.Id, output.Id, 0);
        }

        /// <summary> Wood: rings around a centre, wobbled by noise, tinted </summary>
        static void Rings(Graph g)
        {
            var u = g.Add(NodeKind.U, new Vector2(-12f, 4f));
            var v = g.Add(NodeKind.V, new Vector2(-12f, 0f));
            var distance = g.Add(NodeKind.Distance, new Vector2(-6f, 4f));
            g.Connect(u.Id, distance.Id, 0);
            g.Connect(v.Id, distance.Id, 1);
            distance.Values[2] = Vector4.one * 0.3f;
            var noise = g.Add(NodeKind.Noise, new Vector2(-6f, -2f));
            g.Connect(u.Id, noise.Id, 0);
            g.Connect(v.Id, noise.Id, 1);
            noise.Values[2] = Vector4.one * 3f;
            var wobble = g.Add(NodeKind.Mix, new Vector2(0f, 2f));
            g.Connect(distance.Id, wobble.Id, 0);
            g.Connect(noise.Id, wobble.Id, 1);
            wobble.Values[2] = Vector4.one * 0.15f;
            var sine = g.Add(NodeKind.Sine, new Vector2(6f, 2f));
            g.Connect(wobble.Id, sine.Id, 0);
            sine.Values[1] = Vector4.one * 70f;
            var gradient = g.Add(NodeKind.Gradient, new Vector2(12f, 0f));
            g.Connect(sine.Id, gradient.Id, 0);
            gradient.Values[1] = new Color(0.45f, 0.26f, 0.13f);
            gradient.Values[2] = new Color(0.78f, 0.55f, 0.32f);
            var output = g.Add(NodeKind.Output, new Vector2(18f, 0f));
            g.Connect(gradient.Id, output.Id, 0);
        }

        /// <summary> Sky: noise times itself for contrast, over a vertical gradient </summary>
        static void Clouds(Graph g)
        {
            var u = g.Add(NodeKind.U, new Vector2(-12f, 4f));
            var v = g.Add(NodeKind.V, new Vector2(-12f, 0f));
            var noise = g.Add(NodeKind.Noise, new Vector2(-6f, 3f));
            g.Connect(u.Id, noise.Id, 0);
            g.Connect(v.Id, noise.Id, 1);
            noise.Values[2] = Vector4.one * 4f;
            var contrast = g.Add(NodeKind.Multiply, new Vector2(0f, 3f));
            g.Connect(noise.Id, contrast.Id, 0);
            g.Connect(noise.Id, contrast.Id, 1);
            var sky = g.Add(NodeKind.Gradient, new Vector2(0f, -3f));
            g.Connect(v.Id, sky.Id, 0);
            sky.Values[1] = new Color(0.55f, 0.72f, 0.95f);
            sky.Values[2] = new Color(0.17f, 0.36f, 0.75f);
            var mix = g.Add(NodeKind.Mix, new Vector2(7f, 0f));
            g.Connect(sky.Id, mix.Id, 0);
            mix.Values[1] = Vector4.one;
            g.Connect(contrast.Id, mix.Id, 2);
            var output = g.Add(NodeKind.Output, new Vector2(13f, 0f));
            g.Connect(mix.Id, output.Id, 0);
        }
    }
}
