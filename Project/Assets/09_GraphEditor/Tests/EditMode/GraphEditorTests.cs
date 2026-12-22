// Miguel Rodríguez Gallego
using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Random = System.Random;

namespace DevTools.GraphEditor.Tests
{
    public class GraphEditorTests
    {
        [Test]
        public void ConnectionsAreChecked()
        {
            var g = new Graph();
            var u = g.Add(NodeKind.U, Vector2.zero);
            var sine = g.Add(NodeKind.Sine, Vector2.zero);
            var colour = g.Add(NodeKind.Color, Vector2.zero);
            var add = g.Add(NodeKind.Add, Vector2.zero);
            var output = g.Add(NodeKind.Output, Vector2.zero);
            Assert.AreEqual(Connection.Made, g.Connect(u.Id, sine.Id, 0));
            Assert.AreEqual(Connection.SameNode, g.Connect(sine.Id, sine.Id, 0));
            Assert.AreEqual(Connection.WrongType, g.Connect(colour.Id, sine.Id, 1), "a colour never flows into a number");
            Assert.AreEqual(Connection.Made, g.Connect(sine.Id, add.Id, 0), "a number flows into a colour");
            Assert.AreEqual(Connection.NoSuchPort, g.Connect(output.Id, add.Id, 1), "the output has no output");
            Assert.AreEqual(Connection.NoSuchPort, g.Connect(u.Id, add.Id, 5));
            Assert.AreEqual(Connection.Made, g.Connect(add.Id, output.Id, 0));
            // add → mix → add would be a loop
            var mix = g.Add(NodeKind.Mix, Vector2.zero);
            Assert.AreEqual(Connection.Made, g.Connect(add.Id, mix.Id, 0));
            Assert.AreEqual(Connection.Cycle, g.Connect(mix.Id, add.Id, 1));

            // A generic node gives a number until a colour comes in, and then refuses what would carry it into a number
            var n = g.Add(NodeKind.Multiply, Vector2.zero);
            var s2 = g.Add(NodeKind.Sine, Vector2.zero);
            Assert.AreEqual(Connection.Made, g.Connect(u.Id, n.Id, 0));
            Assert.AreEqual(PortType.Float, g.OutputType(n.Id));
            Assert.AreEqual(Connection.Made, g.Connect(n.Id, s2.Id, 0));
            Assert.AreEqual(Connection.WrongType, g.Connect(colour.Id, n.Id, 1), "the colour would reach the sine through the multiply");
            Assert.AreEqual(PortType.Float, g.OutputType(n.Id));
            Assert.IsTrue(g.Typed());
        }

        [Test]
        public void AnInputTakesOneEdge()
        {
            var g = new Graph();
            var a = g.Add(NodeKind.U, Vector2.zero);
            var b = g.Add(NodeKind.V, Vector2.zero);
            var sine = g.Add(NodeKind.Sine, Vector2.zero);
            g.Connect(a.Id, sine.Id, 0);
            g.Connect(b.Id, sine.Id, 0);
            Assert.AreEqual(1, g.Edges.Count);
            Assert.AreEqual(b.Id, g.Source(sine.Id, 0));
            g.Remove(b.Id);
            Assert.IsEmpty(g.Edges);
        }

        [Test]
        public void RandomEditsNeverMakeALoop()
        {
            var random = new Random(1);
            var kinds = (NodeKind[])Enum.GetValues(typeof(NodeKind));
            for (int trial = 0; trial < 30; trial++)
            {
                var g = new Graph();
                for (int i = 0; i < 25; i++) g.Add(kinds[random.Next(kinds.Length)], Vector2.zero);
                int refused = 0;
                for (int k = 0; k < 400; k++)
                {
                    var a = g.Nodes[random.Next(g.Nodes.Count)];
                    var b = g.Nodes[random.Next(g.Nodes.Count)];
                    if (b.Info.Inputs.Length == 0) continue;
                    if (g.Connect(a.Id, b.Id, random.Next(b.Info.Inputs.Length)) == Connection.Cycle) refused++;
                }
                // A topological order exists for all nodes: Kahn's algorithm uses every one
                var incoming = g.Nodes.ToDictionary(n => n.Id, n => g.Edges.Count(e => e.To == n.Id));
                var ready = new System.Collections.Generic.Queue<int>(incoming.Where(p => p.Value == 0).Select(p => p.Key));
                int visited = 0;
                while (ready.Count > 0)
                {
                    int n = ready.Dequeue();
                    visited++;
                    foreach (var e in g.Edges.Where(e => e.From == n))
                        if (--incoming[e.To] == 0) ready.Enqueue(e.To);
                }
                Assert.AreEqual(g.Nodes.Count, visited);
                Assert.IsTrue(g.Typed());
                Assert.Greater(refused, 0, "the random edits tried to close loops");
            }
        }

        [Test]
        public void TheOrderPutsEveryNodeAfterItsInputsAndLeavesOutDeadNodes()
        {
            var g = Presets.Make(0);
            var dead = g.Add(NodeKind.Noise, Vector2.zero);
            g.Connect(g.Nodes[0].Id, dead.Id, 0);
            var order = g.Order(g.Output.Id);
            Assert.IsFalse(order.Contains(dead));
            Assert.AreEqual(g.Nodes.Count - 1, order.Count);
            for (int i = 0; i < order.Count; i++)
                foreach (var e in g.Edges.Where(e => e.To == order[i].Id && e.To != dead.Id))
                    Assert.Less(order.FindIndex(n => n.Id == e.From), i);
            Assert.AreEqual(NodeKind.Output, order.Last().Kind);
        }

        [Test]
        public void TheProgramMatchesWalkingTheGraph()
        {
            for (int preset = 0; preset < 3; preset++)
            {
                var g = Presets.Make(preset);
                foreach (var target in g.Nodes)
                {
                    var program = new Program(g, target.Id);
                    for (int k = 0; k < 50; k++)
                    {
                        float u = k * 0.137f % 1f, v = k * 0.291f % 1f;
                        Assert.AreEqual(0f, (program.Run(u, v) - Program.Evaluate(g, target.Id, u, v)).magnitude, 1e-5f);
                    }
                }
            }
        }

        [Test]
        public void NodesComputeWhatTheySay()
        {
            var g = new Graph();
            var u = g.Add(NodeKind.U, Vector2.zero);
            var v = g.Add(NodeKind.V, Vector2.zero);
            var d = g.Add(NodeKind.Distance, Vector2.zero);
            g.Connect(u.Id, d.Id, 0);
            g.Connect(v.Id, d.Id, 1);
            Assert.AreEqual(Mathf.Sqrt(0.2f * 0.2f + 0.1f * 0.1f), new Program(g, d.Id).Run(0.7f, 0.6f).x, 1e-6f);

            var gradient = g.Add(NodeKind.Gradient, Vector2.zero);
            gradient.Values[1] = new Vector4(1, 0, 0, 1);
            gradient.Values[2] = new Vector4(0, 0, 1, 1);
            g.Connect(u.Id, gradient.Id, 0);
            var c = new Program(g, gradient.Id).Run(0.25f, 0f);
            Assert.AreEqual(0.75f, c.x, 1e-6f);
            Assert.AreEqual(0.25f, c.z, 1e-6f);

            var sine = g.Add(NodeKind.Sine, Vector2.zero);
            g.Connect(u.Id, sine.Id, 0);
            sine.Values[1] = Vector4.one * Mathf.PI;
            Assert.AreEqual(1f, new Program(g, sine.Id).Run(0.5f, 0f).x, 1e-6f);
        }

        [Test]
        public void NoiseIsSmoothAndInRange()
        {
            float min = 1f, max = 0f, step = 0f;
            for (int i = 0; i < 20000; i++)
            {
                float x = i * 0.0037f, y = i * 0.0021f;
                float n = Program.ValueNoise(x, y);
                min = Mathf.Min(min, n);
                max = Mathf.Max(max, n);
                step = Mathf.Max(step, Mathf.Abs(Program.ValueNoise(x + 1e-3f, y) - n));
            }
            Assert.GreaterOrEqual(min, 0f);
            Assert.LessOrEqual(max, 1f);
            Assert.Greater(max - min, 0.5f);
            Assert.Less(step, 0.01f, "no jumps: a thousandth of a step changes it by under 1 %");
        }

        [Test]
        public void SavingAndLoadingGivesTheSameGraph()
        {
            for (int preset = 0; preset < 3; preset++)
            {
                var g = Presets.Make(preset);
                var back = Graph.Load(g.Save());
                Assert.AreEqual(g.Save(), back.Save());
                var a = new Program(g, g.Output.Id);
                var b = new Program(back, back.Output.Id);
                Assert.AreEqual(a.Run(0.3f, 0.6f), b.Run(0.3f, 0.6f));
            }
        }

        [Test]
        public void UndoAndRedoWalkBackAndForward()
        {
            var random = new Random(5);
            var g = Presets.Make(1);
            var states = new System.Collections.Generic.List<string> { g.Save() };
            var kinds = (NodeKind[])Enum.GetValues(typeof(NodeKind));
            for (int k = 0; k < 40; k++)
            {
                g.Record();
                switch (random.Next(4))
                {
                    case 0: g.Add(kinds[random.Next(kinds.Length - 1)], new Vector2(k, k)); break;
                    case 1: g.Remove(g.Nodes[random.Next(g.Nodes.Count)].Id); break;
                    case 2:
                        var a = g.Nodes[random.Next(g.Nodes.Count)];
                        var b = g.Nodes[random.Next(g.Nodes.Count)];
                        if (b.Info.Inputs.Length > 0) g.Connect(a.Id, b.Id, random.Next(b.Info.Inputs.Length));
                        break;
                    default:
                        var n = g.Nodes[random.Next(g.Nodes.Count)];
                        if (n.Values.Length > 0) n.Values[0] = Vector4.one * (float)random.NextDouble();
                        break;
                }
                states.Add(g.Save());
            }
            for (int k = states.Count - 2; k >= 0; k--)
            {
                g.Undo();
                Assert.AreEqual(states[k], g.Save(), $"undo to step {k}");
            }
            Assert.IsFalse(g.CanUndo);
            for (int k = 1; k < states.Count; k++)
            {
                g.Redo();
                Assert.AreEqual(states[k], g.Save(), $"redo to step {k}");
            }
            g.Undo();
            g.Record(); // a new change drops what could be redone
            Assert.IsFalse(g.CanRedo);
        }

        [Test]
        public void AFullPreviewIsQuick()
        {
            var g = Presets.Make(0);
            var program = new Program(g, g.Output.Id);
            var pixels = new Color32[256 * 256];
            program.Fill(pixels, 256);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            program.Fill(pixels, 256);
            double compiled = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            for (int i = 0; i < 4096; i++) Program.Evaluate(g, g.Output.Id, i / 4096f, 0.5f);
            double walked = sw.Elapsed.TotalMilliseconds * 16;
            TestContext.WriteLine($"256 × 256: program {compiled:0.0} ms, walking the graph about {walked:0} ms");
            Assert.Less(compiled, 500);
            Assert.Less(compiled * 3, walked);
        }
    }
}
