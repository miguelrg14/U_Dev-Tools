// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DevTools.GameConsole.Tests
{
    public class GameConsoleTests
    {
        enum Fruit { Apple, Pear, Cherry }

        class Game
        {
            public readonly List<string> Said = new List<string>();
            [Variable("height", "How high", 0f, 10f)] public float Height = 2.5f;
            [Variable("lives", "How many", 0f, 9f)] public int Lives { get; set; } = 3;
            [Variable("god", "Cannot die")] bool god = false;
            [Variable("sky", "Its colour")] public Color Sky = Color.white;
            [Variable("motto", "Some words")] public string Motto = "none";
            public bool God => god;
            [Command("say", "")] void Say(string text) => Said.Add(text);
            [Command("give", "")] void Give(Fruit fruit, int count = 1, Vector3 at = default) => Said.Add(FormattableString.Invariant($"{fruit} {count} {at.x}/{at.y}/{at.z}"));
            [Command("give_all", "")] void GiveAll() => Said.Add("all");
            [Command("add", "")] static float Add(float a, float b) => a + b;
            [Command("move", "")] void Move(Vector3 to) => Said.Add("place " + to.x);
            [Command("move", "")] void Move(Fruit to) => Said.Add("fruit " + to);
            [Command("fail", "")] void Fail() => throw new InvalidOperationException("it broke");
        }

        Game game; Registry registry; Log log; Runner runner;

        [SetUp]
        public void Make()
        {
            game = new Game(); registry = new Registry(); log = new Log(); runner = new Runner(registry, log);
            new Basics(registry, log); registry.Add(game);
        }

        string Errors() => string.Join("|", Enumerable.Range(0, log.Count).Where(i => log[i].Level == Level.Error).Select(i => log[i].Text));
        void Run(string s) { runner.Start(s); Assert.AreEqual("", Errors(), s); }

        [Test]
        public void WordsAreReadWithQuotesBracketsAndComments()
        {
            var lines = Reader.Read("say \"two words\" x; ; add 1 (add 2 3) // rest ; no\nsay a\"b c\"d {x; {y}}");
            Assert.AreEqual(3, lines.Count);
            Assert.AreEqual("two words", lines[0].Words[1].Text);
            Assert.AreEqual(PartKind.Call, lines[1].Words[2].Parts[0].Kind);
            Assert.AreEqual("ab cd", lines[2].Words[1].Text);
            Assert.IsTrue(lines[2].Words[2].Block);
            Assert.AreEqual("x; {y}", lines[2].Words[2].Text);
            foreach (string s in new[] { "a b", "", "x\"y", "$n", "a\\b", "//no", "{", "two\nlines", "plain" })
                Assert.AreEqual(s, Reader.Read("say " + Reader.Quote(s))[0].Words[1].Text);
        }

        [TestCase("give aple", 5, 4, "Did you mean apple")]
        [TestCase("give apple two", 11, 3, "whole number")]
        [TestCase("give apple 2 1,x,3", 13, 5, "x,y,z")]
        [TestCase("give apple 2 1,2,3 more", 19, 4, "one word too many")]
        [TestCase("say hi; gve pear", 8, 3, "Did you mean give")]
        [TestCase("repeat 3 { give aple }", 16, 4, "Did you mean apple")]
        [TestCase("say (add 1 x)", 11, 1, "number")]
        [TestCase("height tall", 7, 4, "number")]
        [TestCase("give", 4, 1, "missing fruit")]
        [TestCase("say \"half", 4, 1, "never closed")]
        [TestCase("say )", 4, 1, "closes nothing")]
        public void MistakesPointAtTheirLettersBeforeAndWhileRunning(string line, int at, int length, string says)
        {
            var e = runner.Check(line);
            Assert.IsNotNull(e);
            StringAssert.Contains(says, e.Message);
            Assert.AreEqual((at, length), (e.At, e.Length));
            runner.Start(line);
            StringAssert.Contains(says, Errors());
        }

        [Test]
        public void ArgumentsAreReadByTheirTypesAndMayBeLeftOut()
        {
            Run("give pear; GIVE Cherry 4; give apple 2 1,2.5,-3; give apple 1 4,5; say many words here; move 3,0,0; move pear");
            CollectionAssert.AreEqual(new[] { "Pear 1 0/0/0", "Cherry 4 0/0/0", "Apple 2 1/2.5/-3", "Apple 1 4/0/5", "many words here", "place 3", "fruit Pear" }, game.Said);
        }

        [Test]
        public void VariablesKeepTheirRangeAndComeBack()
        {
            Run("height 4; height += 1.5; lives = 7; god on; sky #ff8000");
            Assert.AreEqual(5.5f, game.Height); Assert.AreEqual(7, game.Lives); Assert.IsTrue(game.God);
            Run("height 99; lives -= 20; toggle god");
            Assert.AreEqual(10f, game.Height); Assert.AreEqual(0, game.Lives); Assert.IsFalse(game.God);
            Run("reset height");
            Assert.AreEqual(2.5f, game.Height); Assert.AreEqual(0, game.Lives);
        }

        [Test]
        public void WhatConfigWritesLeavesAnotherGameTheSame()
        {
            var random = new System.Random(4);
            for (int n = 0; n < 300; n++)
            {
                Make();
                game.Height = (float)(random.NextDouble() * 10); game.Lives = random.Next(10); game.Motto = new string(Enumerable.Range(0, random.Next(9)).Select(_ => "ab \"\\;{}()$#/"[random.Next(13)]).ToArray());
                game.Sky = new Color32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255);
                Run("alias twice { say $1; say $1 }");
                string kept = registry.Keep();
                var before = game;
                Make();
                Run(kept);
                Assert.AreEqual((before.Height, before.Lives, before.Motto, (Color32)before.Sky), (game.Height, game.Lives, game.Motto, (Color32)game.Sky), kept);
                Assert.AreEqual(kept, registry.Keep());
            }
        }

        [Test]
        public void ResultsNamesAndAliasesGoWhereTheyAreAsked()
        {
            Run("set who (add 1 (add 2 3)); say got $who and (add 0.5 0.25); say \"$who!\"; say $height");
            Run("alias both { say $1; say $2-$1 }; both a b; repeat 2 { repeat 2 { say $i } }");
            Run("if (add 1 1) > 1 { say yes } { say no }; if a = b { say yes } { say no }");
            CollectionAssert.AreEqual(new[] { "got 6 and 0.75", "6!", "2.5", "a", "b-a", "1", "2", "1", "2", "yes", "no" }, game.Said);
        }

        [Test]
        public void WaitsAddUpWhateverTheFrames()
        {
            foreach (double frame in new[] { 0.004, 0.0166, 0.3 })
            {
                Make();
                runner.Start("repeat 20 { say x; wait 0.05 }");
                Assert.AreEqual(1, game.Said.Count);
                double t = 0; // the twentieth is due at 0.95
                while (t + frame < 0.9) runner.Tick(t += frame);
                Assert.AreEqual(1 + (int)(t / 0.05 + 1e-6), game.Said.Count, 1, "with frames of " + frame);
                while (t < 1.5) runner.Tick(t += frame);
                Assert.AreEqual(20, game.Said.Count); Assert.AreEqual(0, runner.Running);
            }
        }

        [Test]
        public void ALongScriptIsSharedAmongFramesAndCanBeStopped()
        {
            runner.Start("repeat 3000 { say x }");
            Assert.Less(game.Said.Count, Runner.PerTick + 1);
            runner.Start("say me too");
            CollectionAssert.Contains(game.Said, "me too");
            int frames = 0;
            while (runner.Running > 0 && frames < 100) { int was = game.Said.Count; runner.Tick(++frames * 0.016); Assert.LessOrEqual(game.Said.Count - was, Runner.PerTick); }
            Assert.AreEqual(3001, game.Said.Count);
            runner.Start("repeat 1000000000 { }"); runner.Start("repeat 1000000000 { say y }");
            runner.Tick(10); Assert.AreEqual(2, runner.Running);
            runner.Start("stop"); Assert.AreEqual(0, runner.Running);
        }

        [Test]
        public void WhatGoesWrongInsideEndsOnlyThatLine()
        {
            runner.Start("say a; fail; say b"); runner.Start("alias me { me }; me"); runner.Start("say (wait 1)"); runner.Start("say $nobody"); runner.Start("say (say x)");
            for (int i = 1; i < 5; i++) runner.Tick(i);
            CollectionAssert.AreEqual(new[] { "a", "x" }, game.Said);
            var e = Errors().Split('|');
            Assert.AreEqual(5, e.Length, Errors());
            StringAssert.Contains("it broke", e[0]); StringAssert.Contains("for ever", e[1]); StringAssert.Contains("waiting", e[2]); StringAssert.Contains("$nobody", e[3]); StringAssert.Contains("nothing back", e[4]);
        }

        [Test]
        public void NoTextBreaksIt()
        {
            string[] bits = { "say", "give", "height", "repeat", "alias", "if", "set", "(", ")", "{", "}", "\"", "\\", "$", "$i", ";", " ", " ", " ", "//", "\n", "1", "-2.5", ",", "apple", "+=", "é", "#ff" , "add" };
            var random = new System.Random(9);
            int good = 0;
            for (int n = 0; n < 20000; n++)
            {
                string s = string.Concat(Enumerable.Range(0, random.Next(1, 14)).Select(_ => bits[random.Next(bits.Length)]));
                int caret = random.Next(s.Length + 1);
                var help = Finder.Suggest(registry, s, caret);
                Assert.IsTrue(help.Start >= 0 && help.Start <= caret && help.End >= caret && help.End <= s.Length, s);
                var e = runner.Check(s);
                if (e == null) good++; else Assert.IsTrue(e.At >= 0 && e.At <= s.Length, s + " at " + e.At);
            }
            Assert.Greater(good, 500);
        }

        [Test]
        public void LettersFindTheSameAsTryingEveryWay()
        {
            int Best(string a, string b, int i, int last)
            {
                if (i == a.Length) return 0;
                int top = Finder.None;
                for (int j = last + 1; j < b.Length; j++)
                {
                    if (a[i] != b[j]) continue;
                    int rest = Best(a, b, i + 1, j);
                    if (rest > Finder.None) top = Math.Max(top, rest + (j == 0 ? 12 : b[j - 1] == '_' ? 8 : 1) + (i > 0 && j == last + 1 ? 6 : 0));
                }
                return top;
            }
            var random = new System.Random(2);
            string Word(int most) => new string(Enumerable.Range(0, random.Next(1, most)).Select(_ => "abc_"[random.Next(4)]).ToArray());
            for (int n = 0; n < 5000; n++)
            {
                string a = Word(5), b = Word(12);
                int score = Finder.Score(a, b, out var hits), real = Best(a, b, 0, -1);
                Assert.AreEqual(real > Finder.None ? real * 4 - b.Length : Finder.None, score, a + " in " + b);
                if (score > Finder.None) for (int i = 0; i < a.Length; i++) { Assert.AreEqual(a[i], b[hits[i]]); if (i > 0) Assert.Greater(hits[i], hits[i - 1]); }
            }
        }

        [TestCase("gi", "give")] [TestCase("ga", "give_all")] [TestCase("say (ad", "add")] [TestCase("give ch", "cherry")] [TestCase("repeat 2 { give pe", "pear")]
        [TestCase("give apple 1; hei", "height")] [TestCase("say $li", "lives")] [TestCase("god o", "on")] [TestCase("reset mo", "motto")]
        public void TheBestSuggestionIsTheOneMeant(string line, string first) => Assert.AreEqual(first, Finder.Suggest(registry, line, line.Length).List[0].Text);

        [Test]
        public void WhatIsAcceptedIsAlwaysRight()
        {
            foreach (string name in registry.Commands.Keys)
                for (int n = 1; n <= name.Length; n++)
                    Assert.IsTrue(Finder.Suggest(registry, name.Substring(0, n), n).List.Any(s => s.Text == name), name);
            foreach (string start in new[] { "give ", "god ", "sky ", "reset ", "toggle ", "height ", "help " })
            {
                var list = Finder.Suggest(registry, start, start.Length).List;
                Assert.IsNotEmpty(list, start);
                foreach (var s in list) Assert.IsNull(runner.Check(start + s.Text), start + s.Text);
            }
            var h = Finder.Suggest(registry, "give apple 2 ", 13);
            Assert.AreEqual(2, h.Argument); Assert.AreEqual("give", h.Command.Name);
        }

        [Test]
        public void TheLogCountsRepeatsAndForgetsTheOldest()
        {
            var l = new Log(10);
            for (int i = 0; i < 5; i++) l.Write("same");
            Assert.AreEqual(1, l.Count); Assert.AreEqual(5, l[0].Times); Assert.AreEqual(5, l.Of(Level.Info));
            for (int i = 0; i < 12; i++) l.Write("line " + i, i % 2 == 0 ? Level.Warning : Level.Error);
            Assert.AreEqual(10, l.Count); Assert.AreEqual("line 2", l[0].Text); Assert.AreEqual("line 11", l[9].Text);
            Assert.AreEqual((0, 5, 5), (l.Of(Level.Info), l.Of(Level.Warning), l.Of(Level.Error)));
            var found = new List<int>(); l.Find("LINE 1", v => v == Level.Error, found);
            CollectionAssert.AreEqual(new[] { "line 11" }, found.Select(i => l[i].Text));
        }

        [Test]
        public void OldLinesComeBackByHowTheyStart()
        {
            var p = new Past();
            foreach (string s in new[] { "give pear", "say a", "give apple", "say b", "say a" }) p.Add(s);
            Assert.AreEqual("say a", p.Back("")); Assert.AreEqual("say b", p.Back("say a")); Assert.AreEqual("say a", p.Forward("")); Assert.AreEqual("", p.Forward(""));
            Assert.AreEqual("give apple", p.Back("gi")); Assert.AreEqual("give pear", p.Back("")); Assert.AreEqual("give pear", p.Back("give pear"));
            Assert.AreEqual("give apple", p.Forward("")); Assert.AreEqual("gi", p.Forward(""));
        }

        [Test]
        public void TheYardObeys()
        {
            var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            var yard = new Yard(sun);
            try
            {
                registry.Kinds.Add<Things>(new Kind { Name = "things", Read = yard.Choose, Write = v => "", Options = yard.Options });
                registry.Add(yard);
                Run("spawn crate 3; spawn duck 2 1,0,1 1.5; tower 2; paint duck_* pink; size crate_1 2; freeze last; push crate_* 1,0,0");
                Assert.AreEqual(13, yard.All.Count);
                Run("say (count duck_*) (count all) (count crate_*)");
                Assert.AreEqual("2 13 11", game.Said[game.Said.Count - 1]);
                Assert.IsTrue(yard.Last.Body.isKinematic);
                Assert.AreEqual(8f, yard.Choose("crate_1").List[0].Body.mass, 0.01f);
                foreach (string o in yard.Options()) Assert.IsNull(runner.Check("count " + o), o);
                Assert.IsNotNull(runner.Check("count crate_99"));
                Run("delete crate_*; delete duck_1");
                Assert.AreEqual(1, yard.All.Count);
                runner.Start("spawn ball 1000");
                StringAssert.Contains("full", Errors());
                Assert.AreEqual(Yard.Most, yard.All.Count);
            }
            finally { yard.Dispose(); UnityEngine.Object.DestroyImmediate(sun.gameObject); }
        }
    }
}
