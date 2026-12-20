// Miguel Rodríguez Gallego
using System;
using NUnit.Framework;
using UnityEngine;

namespace DevTools.RuntimeCSharp.Tests
{
    public class RuntimeCSharpTests
    {
        static ScriptCompiler NewCompiler() => new ScriptCompiler().Allow(typeof(Particle)).Allow(typeof(World));

        static object Eval(string source, World world = null) =>
            NewCompiler().Compile<Func<World, object>>(source, ("world", typeof(World)))(world ?? new World());

        [Test]
        public void ArithmeticFollowsCSharpPrecedenceAndTypes()
        {
            Assert.AreEqual(10, Eval("2 + 3 * 4 - (1 + 1) * 2"));
            Assert.AreEqual(3, Eval("7 / 2"), "int division");
            Assert.AreEqual(3.5f, Eval("7 / 2f"));
            Assert.AreEqual(1, Eval("7 % 3"));
            Assert.AreEqual(true, Eval("1 < 2 && !(3 >= 4) || false"));
            Assert.AreEqual(-5, Eval("-(2 + 3)"));
            Assert.AreEqual("n = 4", Eval("\"n = \" + (2 + 2)"));
            Assert.AreEqual(2f, Eval("1 > 0 ? 2f : 3"));
        }

        [Test]
        public void LocalsLoopsAndBranchesWork()
        {
            Assert.AreEqual(5050, Eval("int sum = 0; for (int i = 1; i <= 100; i++) sum += i; return sum;"));
            Assert.AreEqual(120, Eval("var f = 1; var n = 5; while (n > 1) { f *= n; n--; } f"));
            Assert.AreEqual(25, Eval("int odd = 0; for (int i = 0; i < 100; i++) { if (i % 2 == 0) continue; if (i > 50) break; odd++; } odd"));
            Assert.AreEqual("big", Eval("float x = 12; if (x > 10) return \"big\"; else return \"small\";"));
            Assert.AreEqual(2.5f, Eval("float x = 2; x += 0.5f; x"));
        }

        [Test]
        public void ScriptsReachFieldsMethodsAndUnityTypes()
        {
            var world = new World();
            Eval("Gravity = new Vector2(1, -2); Spin *= 3; Log(\"hi \" + Spin);", world);
            Assert.AreEqual(new Vector2(1f, -2f), world.Gravity);
            Assert.AreEqual(6f, world.Spin);
            Assert.AreEqual("hi 6", world.Output[0]);
            Assert.AreEqual(3f, Eval("Mathf.Sqrt(9)"));
            Assert.AreEqual(new Vector2(2f, 4f), Eval("new Vector2(1, 2) * 2"), "Vector2 * int works through float");
            Assert.AreEqual(Mathf.PI, Eval("Mathf.PI"));
            Assert.AreEqual(Color.Lerp(Color.red, Color.blue, 0.5f), Eval("Color.Lerp(Color.red, Color.blue, 0.5f)"));

            // A field of a struct stored in a field is written in place
            var rule = NewCompiler().Compile<Action<World, Particle, float>>(
                "p.Velocity.y *= -Bounce; p.Position.x = 3; Vector2 v = p.Velocity; v.x = 99;",
                ("world", typeof(World)), ("p", typeof(Particle)), ("dt", typeof(float)));
            var particle = new Particle { Velocity = new Vector2(1f, -10f) };
            rule(new World(), particle, 0.1f);
            Assert.AreEqual(new Vector2(1f, 6f), particle.Velocity, "the local copy does not write back");
            Assert.AreEqual(3f, particle.Position.x);
        }

        [Test]
        public void MistakesAreReportedWithTheirLine()
        {
            void Fails(string source, int line, string contains)
            {
                var e = Assert.Throws<ScriptError>(() => Eval(source), source);
                Assert.AreEqual(line, e.Line, e.ToString());
                StringAssert.Contains(contains, e.Message);
            }
            Fails("int x = 1;\nx = y + 1;", 2, "Unknown name 'y'");
            Fails("var a = 1;\n\nbool b = a;", 3, "Cannot use an int as a bool");
            Fails("float x = 1\nx = 2;", 2, "Expected ';'");
            Fails("Mathf.Sqrt(\"nine\")", 1, "No Mathf.Sqrt takes (string)");
            Fails("new Vector2(1, 2) * true", 1, "does not work on Vector2 and bool");
            Fails("Gravity.magnitude = 3;", 1, "cannot be set");
            Fails("break;", 1, "outside a loop");
            Fails("int x = 1; int x = 2;", 1, "already defined");
        }

        [Test]
        public void ARunawayLoopStopsInsteadOfFreezingTheGame()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.Throws<ScriptTimeout>(() => Eval("int i = 0; while (true) { i++; } i"));
            Assert.Less(watch.ElapsedMilliseconds, 2000);
            Assert.AreEqual(999999, Eval("int n = 0; for (int i = 0; i < 999999; i++) n++; n"), "a long loop under the budget is fine");

            var system = new ParticleSystem2D(1);
            system.World.Count = 10;
            system.SetRule(NewCompiler().Compile<Action<World, Particle, float>>("while (true) { }", ("world", typeof(World)), ("p", typeof(Particle)), ("dt", typeof(float))));
            system.Step(0.02f);
            Assert.IsInstanceOf<ScriptTimeout>(system.Failure);
            Assert.DoesNotThrow(() => system.Step(0.02f), "the particles keep moving without the rule");
        }

        [Test]
        public void ShortCircuitSkipsTheRightSide()
        {
            var world = new World();
            Eval("if (false && Spin++ > 0) { } if (true || Spin++ > 0) { } Spin", world);
            Assert.AreEqual(2f, world.Spin);
        }

        [Test]
        public void EveryPresetCompilesAndKeepsItsParticlesOnScreen()
        {
            foreach (var source in RuntimeCSharpDemo.Presets)
            {
                var system = new ParticleSystem2D(3);
                system.SetRule(NewCompiler().Compile<Action<World, Particle, float>>(source, ("world", typeof(World)), ("p", typeof(Particle)), ("dt", typeof(float))));
                for (int i = 0; i < 600; i++) system.Step(1f / 60f);
                Assert.IsNull(system.Failure, source);
                foreach (var p in system.Particles)
                    Assert.Less(p.Position.magnitude, 20f, source);
                foreach (var line in source.Split('\n')) Assert.LessOrEqual(line.Length, 44, "fits the editor box");
            }
        }

        [Test]
        public void ACompiledRuleRunsCloseToTheSameRuleWrittenInCSharp()
        {
            const string source = "Vector2 r = p.Position; p.Velocity += (new Vector2(-r.y, r.x) * Spin - r * Pull + Gravity) * dt; " +
                                  "p.Color = Color.Lerp(Cold, Hot, Mathf.Clamp01(p.Age / p.Life));";
            var compiled = NewCompiler().Compile<Action<World, Particle, float>>(source, ("world", typeof(World)), ("p", typeof(Particle)), ("dt", typeof(float)));
            Action<World, Particle, float> native = (w, p, dt) =>
            {
                Vector2 r = p.Position;
                p.Velocity += (new Vector2(-r.y, r.x) * w.Spin - r * w.Pull + w.Gravity) * dt;
                p.Color = Color.Lerp(w.Cold, w.Hot, Mathf.Clamp01(p.Age / p.Life));
            };
            var world = new World();
            var particles = new Particle[2000];
            for (int i = 0; i < particles.Length; i++) particles[i] = new Particle { Position = new Vector2(i % 40, i / 40) * 0.1f, Life = 3f, Age = i % 3 };

            double Time(Action<World, Particle, float> rule)
            {
                foreach (var p in particles) rule(world, p, 0.01f); // warm up
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int frame = 0; frame < 100; frame++)
                    foreach (var p in particles) rule(world, p, 0.01f);
                return watch.Elapsed.TotalMilliseconds;
            }
            double best = double.MaxValue, bestNative = double.MaxValue;
            for (int k = 0; k < 3; k++)
            {
                best = Math.Min(best, Time(compiled));
                bestNative = Math.Min(bestNative, Time(native));
            }

            var a = new Particle { Position = new Vector2(0.3f, -0.2f), Life = 2f, Age = 1f };
            var b = new Particle { Position = a.Position, Life = 2f, Age = 1f };
            compiled(world, a, 0.02f);
            native(world, b, 0.02f);
            Assert.AreEqual(b.Velocity, a.Velocity, "same result");
            Assert.AreEqual(b.Color, a.Color);
            Debug.Log($"200 000 rule calls: compiled script {best:0.0} ms, C# {bestNative:0.0} ms ({best / bestNative:0.00}×)");
            Assert.Less(best, bestNative * 2.0);
        }
    }
}
