// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace DevTools.Rewind.Tests
{
    public class RewindTests
    {
        const int Seed = Cases.Seed, Long = Cases.History;

        /// <summary> A market played for a while, with what every field really was on every tick </summary>
        class Played
        {
            public Market Market;
            public Session Session;
            public readonly List<double[]> Truth = new List<double[]>();
            public Recorder R => Session.Recorder;

            public double[] Live() { var v = new double[R.Channels.Count]; for (int i = 0; i < v.Length; i++) v[i] = R.Channels[i].Get(); return v; }

            public Played(int ticks, Market market = null, int budget = 4 << 20)
            {
                Market = market ?? new Market(Seed);
                Session = new Session(Market, budget);
                Truth.Add(Live());
                var mayor = new Random(Seed);
                var inputs = new List<int>();
                for (int t = 1; t < ticks; t++) { Market.Mayor(mayor, t, Market, inputs); Session.Advance(inputs); Truth.Add(Live()); }
            }

            /// <summary> Exact fields bit for bit, rounded ones within their step </summary>
            public void Same(double[] values, int tick, string how)
            {
                for (int i = 0; i < values.Length; i++)
                {
                    var c = R.Channels[i];
                    if (c.Kind == Kind.Quant) Assert.That(Math.Abs(values[i] - Truth[tick][i]), Is.LessThanOrEqualTo(c.Quantum), how + " " + R.Title(i) + " on " + tick);
                    else if (values[i] != Truth[tick][i]) Assert.Fail($"{how} {R.Title(i)} on {tick}: {values[i]} and it was {Truth[tick][i]}");
                }
            }
        }

        static Played shared;
        static Played Shared => shared ??= new Played(Long);

        [Test]
        public void EveryTickRestored_IsTheOneRecorded()
        {
            var p = Shared;
            for (int t = 0; t < Long; t++) { p.Session.Go(t); p.Same(p.Live(), t, "restored"); }
            p.Session.Resume();
            Assert.That(p.Live(), Is.EqualTo(p.Truth[Long - 1]), "the head comes back bit for bit");
        }

        [Test]
        public void SeekingAnywhere_IsTheSameAsPlayingInOrder()
        {
            var p = Shared;
            var order = new Reader(p.R);
            var all = new List<(long[], double[], double[])>();
            for (int t = 0; t < Long; t++) { order.At(p.Session.Tape, t); all.Add(((long[])order.Codes.Clone(), (double[])order.Values.Clone(), (double[])order.Before.Clone())); }
            var jumping = new Reader(p.R);
            var random = new Random(2);
            for (int n = 0; n < 500; n++)
            {
                int t = n < 4 ? new[] { 0, Long - 1, 60, 59 }[n] : random.Next(Long);
                jumping.At(p.Session.Tape, t);
                Assert.That(jumping.Codes, Is.EqualTo(all[t].Item1), "codes on " + t);
                Assert.That(jumping.Values, Is.EqualTo(all[t].Item2), "values on " + t);
                if (t > 0) Assert.That(jumping.Before, Is.EqualTo(all[t].Item3), "before on " + t);
            }
        }

        [Test]
        public void TheTape_IsManyTimesSmallerThanTheRawValues()
        {
            var r = Shared.R;
            TestContext.WriteLine($"{r.Objects.Count} objects, {r.Channels.Count} fields, {r.Tape.Used} bytes for {r.Tape.Count} ticks, raw {r.RawPerTick * r.Tape.Count}, {r.Ratio:0.00}x, {r.BytesPerObjectSecond(30):0.0} B per object and second");
            Assert.That(r.Ratio, Is.GreaterThan(6f));
            Assert.That(r.BytesPerObjectSecond(Market.Rate), Is.LessThan(150f));
        }

        [Test]
        public void TheBudgetIsKept_AndTheOldestTicksGo()
        {
            var p = new Played(1500, budget: 48 * 1024);
            var tape = p.Session.Tape;
            Assert.That(tape.Used, Is.LessThanOrEqualTo(48 * 1024));
            Assert.That(tape.Used, Is.GreaterThan(30 * 1024), "and it is used");
            Assert.That(tape.First, Is.GreaterThan(0));
            Assert.That(tape.Last, Is.EqualTo(1499));
            Assert.That(tape.IsKey(tape.First));
            var reader = new Reader(p.R);
            Assert.That(reader.At(tape, tape.First - 1), Is.False);
            for (int t = tape.First; t <= tape.Last; t++) { Assert.That(reader.At(tape, t)); p.Same(reader.Values, t, "kept"); }
            var d = p.Session.Check();
            Assert.That(d.Found, Is.False, "it still runs again from the oldest tick kept");
            TestContext.WriteLine($"48 KB keep {tape.Count} ticks");
        }

        [Test]
        public void RunningAgain_GivesTheSameStates()
        {
            var p = Shared;
            var d = p.Session.Check();
            Assert.That(d.Found, Is.False);
            float worst = 0f;
            for (int t = 1; t < Long; t += 97)
            {
                var (error, wrong) = p.Session.Compare(t);
                Assert.That(wrong, Is.Zero, "exact fields on " + t);
                worst = Math.Max(worst, error);
            }
            Assert.That(worst, Is.LessThanOrEqualTo(0.125f));
            // bit for bit, rounded fields too
            p.Session.RunAgain = true;
            for (int t = 1; t < Long; t += 131) { p.Session.Go(t); Assert.That(p.Live(), Is.EqualTo(p.Truth[t]), "run again on " + t); }
            p.Session.RunAgain = false;
            p.Session.Resume();
            TestContext.WriteLine($"restoring is off by {worst:0.0000} at most");
        }

        [Test]
        public void APlantedCause_IsFoundOnItsFirstTickAndField([Values(1, 2)] int cause)
        {
            Market Make() => new Market(Seed) { OutsideDice = cause == 1, LooseOrder = cause == 2 };
            var p = new Played(1200, Make());
            // the slow way: one second run, looked at on every tick
            var s = p.Session;
            var reader = new Reader(p.R);
            int first = -1;
            var fields = new List<int>();
            s.Game.Replaying();
            reader.At(s.Tape, 0);
            reader.Restore();
            for (int t = 1; t < 1200 && first < 0; t++)
            {
                reader.At(s.Tape, t);
                s.Game.Step(reader.Inputs, null);
                for (int i = 0; i < p.R.Channels.Count; i++)
                    if (p.R.Channels[i].Code(p.R.Channels[i].Get()) != reader.Codes[i]) { first = t; fields.Add(i); }
            }
            Assert.That(first, Is.GreaterThan(0), "the cause does part them");
            var d = s.Check();
            Assert.That(d.Tick, Is.EqualTo(first));
            Assert.That(d.Channels, Is.EqualTo(fields));
            Assert.That(d.Probes, Is.LessThan(16), "by halving");
            string name = p.R.Title(d.Channels[0]);
            TestContext.WriteLine($"cause {cause}: tick {d.Tick}, {name}, written by {d.Writer}, {d.Probes} runs");
            Assert.That(name, Does.EndWith(cause == 1 ? ".goal" : ".serving").Or.EndWith(".until"));
            Assert.That(d.Writer, Is.EqualTo(cause == 1 ? "Shoppers.think" : "Stalls.serve").Or.EqualTo("Stalls.serve"));
        }

        [Test]
        public void Questions_AgreeWithLookingAtEveryTick()
        {
            var p = Shared;
            var r = p.R;
            int F(string o, string f) => r.Find(o, f);
            double[] V(int t) { var reader = new Reader(r); reader.At(p.Session.Tape, t); return reader.Values; }
            var states = new List<double[]>();
            var forward = new Reader(r);
            for (int t = 0; t < Long; t++) { forward.At(p.Session.Tape, t); states.Add((double[])forward.Values.Clone()); }
            Assert.That(V(777), Is.EqualTo(states[777]));
            double Money(double[] v)
            {
                double sum = -v[F("Market", "minted")] + v[F("Magpie", "loot")];
                foreach (var s in p.Market.Stalls) sum += v[F(s.Name, "till")];
                foreach (var s in p.Market.People) sum += v[F(s.Name, "coins")];
                return sum;
            }
            void Ask(string text, Func<double[], double[], bool> truth)
            {
                var search = new Search(r, new Query(r, text, Market.InWall));
                search.Update(p.Session.Tape);
                var expected = new List<int>();
                bool was = false;
                for (int t = 1; t < Long; t++) { bool now = truth(states[t], states[t - 1]); if (now && !was) expected.Add(t); was = now; }
                Assert.That(search.Matches.ConvertAll(m => m.Tick), Is.EqualTo(expected), text);
                Assert.That(expected, Is.Not.Empty, text);
                int middle = expected[expected.Count / 2];
                int next = search.Next(middle, 1), previous = search.Next(middle, -1);
                if (next >= 0) Assert.That(search.Matches[next].Tick, Is.GreaterThan(middle));
                if (previous >= 0) Assert.That(search.Matches[previous].Tick, Is.LessThan(middle));
            }
            Ask("Bakery.till > 9", (v, b) => v[F("Bakery", "till")] > 9);
            Ask("changed(Ada.coins)", (v, b) => v[F("Ada", "coins")] != b[F("Ada", "coins")]);
            Ask("changed(sum(coins) + sum(till) + sum(loot) - Market.minted)", (v, b) => Money(v) != Money(b));
            Ask("Magpie.loot >= 2 and not Magpie.hidden", (v, b) => v[F("Magpie", "loot")] >= 2 && v[F("Magpie", "hidden")] == 0);
            Ask("Bruno.target = Magpie or Olga.target = Magpie", (v, b) => v[F("Bruno", "target")] == r.FindObject("Magpie") || v[F("Olga", "target")] == r.FindObject("Magpie"));
            Ask("dist(Bruno, Olga) < 2", (v, b) => Math.Sqrt(Math.Pow(v[F("Bruno", "x")] - v[F("Olga", "x")], 2) + Math.Pow(v[F("Bruno", "y")] - v[F("Olga", "y")], 2)) < 2);
            Ask("delta(Dairy.till) * 2 + 1 > 3", (v, b) => (v[F("Dairy", "till")] - b[F("Dairy", "till")]) * 2 + 1 > 3);

            // a star: each object for itself
            var any = new Search(r, new Query(r, "*.coins < 1"));
            any.Update(p.Session.Tape);
            var found = new List<(int, int)>();
            var held = new bool[r.Objects.Count];
            for (int t = 1; t < Long; t++)
                for (int o = 0; o < r.Objects.Count; o++)
                {
                    int c = F(r.Objects[o].Name, "coins");
                    if (c < 0) continue;
                    bool now = states[t][c] < 1;
                    if (now && !held[o]) found.Add((t, o));
                    held[o] = now;
                }
            Assert.That(any.Matches.ConvertAll(m => (m.Tick, m.Object)), Is.EqualTo(found));

            var steals = new Search(r, new Query(r, "event(steal)"));
            steals.Update(p.Session.Tape);
            Assert.That(steals.Matches, Is.Not.Empty);
        }

        [Test]
        public void TheParser_TakesGoodQuestions_AndSaysWhereBadOnesFail()
        {
            var r = Shared.R;
            var reader = new Reader(r);
            reader.At(Shared.Session.Tape, 100);
            bool Is_(string text) => new Query(r, text, Market.InWall).True(reader);
            Assert.That(Is_("1 + 2 * 3 = 7"));
            Assert.That(Is_("(1 + 2) * 3 == 9 and not 2 > 3"));
            Assert.That(Is_("-4 / 2 < -1 or false"));
            Assert.That(Is_("TICK = 100 AND none = -1"));
            Assert.That(Is_("abs(2 - 5) >= 3 and prev(tick) = 100"));
            Assert.That(Is_("changed(market.tick)"), "names are taken in any case");
            foreach (var good in new[] { "*.mood < 0", "wall(*)", "dist(*, Magpie) < 1", "prev(*.target) != none and *.target = none" }) Assert.That(() => new Query(r, good, Market.InWall), Throws.Nothing, good);
            foreach (var (bad, at) in new[] { ("", 0), ("1 +", 3), ("Ada.coins <", 11), ("Nobody.coins", 0), ("Ada.wings", 0), ("(1 > 0", 6), ("1 2", 2), ("frob(1)", 0), ("*.wings > 1", 0), ("*.till > *.coins", 0), ("sum(wings)", 0), ("event(party)", 0), ("Ada..coins", 0), ("1 ? 2", 2), ("dist(Ada)", 8), ("9..9 > 1", 0), (new string('(', 500), 60), (new string('-', 5000) + "1", 61), ("Ada", -1) })
            {
                if (at < 0) { Assert.That(() => new Query(r, bad), Throws.Nothing, "a name alone is its number"); continue; }
                var error = Assert.Throws<QueryError>(() => new Query(r, bad, Market.InWall), bad);
                Assert.That(error.Message, Is.Not.Empty);
                if (at > 0) Assert.That(error.At, Is.InRange(at - 2, at + 2), bad + ": " + error.Message);
            }
            Assert.That(() => new Query(r, "wall(*)"), Throws.TypeOf<QueryError>(), "a game without walls");
        }

        [Test]
        public void ABranch_LeavesTheOldRecordingAsItWas()
        {
            var p = new Played(900);
            var s = p.Session;
            var before = Archive.Save(s.Recorder, s.Tape);
            s.Branch(400);
            Assert.That(p.Live(), Is.EqualTo(p.Truth[400]), "the new future starts from the very same state");
            var guard = p.Market.Guards[0];
            for (int i = 0; i < 300; i++) s.Advance(i < 60 ? new List<int> { Market.Steer(guard.Id, 0, -1) } : null);
            Assert.That(Archive.Save(s.Recorder, s.Ghost), Is.EqualTo(before));
            Assert.That(s.Tape.Last, Is.EqualTo(700));
            var differ = new List<int>();
            s.Differences(400, differ);
            Assert.That(differ, Is.Empty);
            s.Differences(650, differ);
            Assert.That(differ, Is.Not.Empty);
            Assert.That(differ, Does.Contain(s.Recorder.Find("Bruno", "x")));
            Assert.That(s.Check().Found, Is.False, "the branch runs again as well");
        }

        [Test]
        public void ARecording_GoesOutAsTextAndComesBackEqual()
        {
            var p = new Played(600);
            string text = Archive.Text(p.R, p.Session.Tape);
            var other = new Played(5);
            var tape = Archive.FromText(other.R, text, 4 << 20);
            Assert.That(Archive.Text(other.R, tape), Is.EqualTo(text));
            other.Session.Open(tape);
            Assert.That(other.Live(), Is.EqualTo(p.Truth[599]), "the game is where it was left");
            for (int t = 0; t < 600; t += 41) { other.Session.Go(t); p.Same(other.Live(), t, "loaded"); }
            // and it goes on just as the first one does
            p.Session.Advance(); other.Session.Advance();
            Assert.That(other.Live(), Is.EqualTo(p.Live()));
        }

        [Test]
        public void ARecording_BringsTheRulesItWasMadeUnder()
        {
            var made = Cases.Play(new Market(Seed) { PushThroughWalls = false, CountTwice = false }, Seed, 900);
            var here = Cases.Play(new Market(Seed), Seed, 5);
            here.Open(Archive.FromText(here.Recorder, Archive.Text(made.Recorder, made.Tape), 4 << 20));
            Assert.That(here.Game.Rules, Is.EqualTo("g"));
            Assert.That(here.Check().Found, Is.False, "run again with the bugs it had, it repeats");
        }

        [Test]
        public void ADamagedRecording_IsRefused()
        {
            var p = new Played(200);
            var bytes = Archive.Save(p.R, p.Session.Tape);
            Assert.That(() => Archive.Load(p.R, bytes, 1 << 20), Throws.Nothing);
            var random = new Random(4);
            for (int n = 0; n < 300; n++)
            {
                var bad = (byte[])bytes.Clone();
                bad[random.Next(bad.Length)] ^= (byte)(1 << random.Next(8));
                Assert.Throws<FormatException>(() => Archive.Load(p.R, bad, 1 << 20));
            }
            var cut = new byte[bytes.Length / 2];
            Array.Copy(bytes, cut, cut.Length);
            Assert.Throws<FormatException>(() => Archive.Load(p.R, cut, 1 << 20));
            var newer = (byte[])bytes.Clone();
            newer[2] = 9;
            uint sum = Archive.Checksum(newer, newer.Length - 4);
            for (int i = 0; i < 4; i++) newer[newer.Length - 4 + i] = (byte)(sum >> i * 8);
            Assert.That(Assert.Throws<FormatException>(() => Archive.Load(p.R, newer, 1 << 20)).Message, Does.Contain("version"));
            var stranger = new Recorder();
            stranger.Watch("Market", new Purse());
            Assert.That(Assert.Throws<FormatException>(() => Archive.Load(stranger, bytes, 1 << 20)).Message, Does.Contain("other"));
            foreach (var text in new[] { "", "hello", "REWIND:###", "REWIND:AAAA" }) Assert.Throws<FormatException>(() => Archive.FromText(p.R, text, 1 << 20), text);
        }

        [Test]
        public void RecordingATick_IsCheap_AndMakesNoGarbage()
        {
            var p = new Played(1500, budget: 64 * 1024); // small, so that the ring has gone round
            var r = p.R;
            var x = p.Market.People[0];
            var inputs = new List<int> { 5 };
            void Tick(int i)
            {
                x.X += 0.05f; x.Coins = i; p.Market.Purse.Tick++;
                r.By("Shoppers.walk");
                r.Event("sale", 1, 2, 3); r.Line(0, 0, 1, 1, 1); r.Ring(0, 0, 1, 2);
                r.Tick(inputs);
            }
            for (int i = 0; i < 2000; i++) Tick(i);
            int at = 0;
            Assert.That(() => { for (int i = 0; i < 300; i++) Tick(at++); }, Is.Not.AllocatingGCMemory());
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 2000; i++) { r.By("Shoppers.walk"); r.Tick(); }
            double us = watch.Elapsed.TotalMilliseconds * 1000 / 2000;
            TestContext.WriteLine($"{us:0.0} us a tick for {r.Channels.Count} fields, one mark and the frame");
            Assert.That(us, Is.LessThan(1000));
        }

        [Test]
        public void TheThreePlantedBugs_AreFoundByTheirQuestions_AndNotWhenFixed()
        {
            var writers = new[] { "Crowd.push", "Stalls.serve", "Guards.watch" };
            var whole = Shared;
            var clean = Cases.Play(new Market(Seed) { PushThroughWalls = false, CountTwice = false, ForgetTarget = false }, Seed);
            for (int k = 0; k < 3; k++)
            {
                var search = new Search(whole.R, new Query(whole.R, Cases.Questions[k], Market.InWall));
                search.Update(whole.Session.Tape);
                Assert.That(search.Matches.Count, Is.GreaterThanOrEqualTo(2), Cases.Questions[k]);
                var reader = new Reader(whole.R);
                foreach (var m in search.Matches)
                {
                    reader.At(whole.Session.Tape, m.Tick);
                    Assert.That(reader.Changes.Exists(c => whole.R.Writers[c.Writer] == writers[k]), writers[k]);
                    if (k > 0) continue;
                    var w = whole.R.Objects[m.Object].Name;
                    Assert.That(Market.WallAt(reader.Values[whole.R.Find(w, "x")], reader.Values[whole.R.Find(w, "y")]), Is.EqualTo("a hedge").Or.EqualTo("the stone wall"), "the report talks of a wall");
                }
                TestContext.WriteLine($"bug {k + 1}: first on tick {search.Matches[0].Tick}, {search.Matches.Count} times");
                Assert.That(Cases.Times(clean, k), Is.Zero, "fixed: " + Cases.Questions[k]);
            }
        }

        [Test]
        public void EverySeed_ShowsEveryBugAtLeastTwice()
        {
            var least = new[] { int.MaxValue, int.MaxValue, int.MaxValue };
            for (int seed = 1; seed <= 50; seed++)
            {
                var session = Cases.Play(new Market(seed), seed);
                for (int k = 0; k < 3; k++)
                {
                    int times = Cases.Times(session, k);
                    Assert.That(times, Is.GreaterThanOrEqualTo(2), $"seed {seed}, bug {k + 1}");
                    least[k] = Math.Min(least[k], times);
                }
            }
            TestContext.WriteLine($"over 50 seeds, at the least {least[0]}, {least[1]} and {least[2]} times");
        }

        [Test]
        public void EveryFieldOfTheGame_IsRecorded_InTheSameBytesAsByReflection()
        {
            var market = new Market(Seed);
            var session = new Session(market);
            // the same game, registered by looking at its fields, as the slow and sure way
            var mirror = new Recorder();
            var r = session.Recorder;
            var things = new List<object> { market.Purse };
            things.AddRange(market.Stalls);
            things.AddRange(market.Walkers);
            var settings = new[] { "name", "id", "x", "y", "front" };
            for (int o = 0; o < things.Count; o++)
            {
                var fields = new Dictionary<string, FieldInfo>();
                foreach (var f in things[o].GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
                    if (!(things[o] is Stall && Array.IndexOf(settings, f.Name.ToLowerInvariant()) >= 0) && f.Name != "Name" && f.Name != "Id") fields.Add(f.Name.ToLowerInvariant(), f);
                Assert.That(r.Objects[o].Channels.Count, Is.EqualTo(fields.Count), "none forgotten in " + r.Objects[o].Name);
                foreach (int c in r.Objects[o].Channels)
                {
                    var channel = r.Channels[c];
                    var field = fields[channel.Name];
                    var thing = things[o];
                    mirror.Watch(r.Objects[o].Name, channel.Name, channel.Kind, () => Convert.ToDouble(field.GetValue(thing)), v => { }, channel.Quantum);
                }
            }
            foreach (var e in r.Events) mirror.EventKind(e);
            mirror.Start();
            mirror.By("start");
            mirror.Tick();
            var mayor = new Random(Seed);
            var inputs = new List<int>();
            for (int t = 1; t < 400; t++)
            {
                Market.Mayor(mayor, t, market, inputs);
                session.Advance(inputs);
                mirror.Tick(inputs);
            }
            var one = new Reader(r);
            var two = new Reader(mirror);
            for (int t = 0; t < 400; t++)
            {
                one.At(session.Tape, t); two.At(mirror.Tape, t);
                Assert.That(two.Codes, Is.EqualTo(one.Codes), "on " + t);
                Assert.That(two.Values, Is.EqualTo(one.Values), "on " + t);
            }
        }

        [Test]
        public void ARecordingFromAnotherPlatform_ClaimsNoDesync()
        {
            var p = Cases.Play(new Market(Seed) { OutsideDice = true }, Seed, 300);
            var local = Cases.Play(new Market(Seed) { OutsideDice = true }, Seed, 300);
            Assert.That(local.Check().Found);
            Assert.That(local.Check().Elsewhere, Is.Null, "here it is a desync");
            // recorded with another platform written in it
            p.Tape.Origin = "Another IL2CPP";
            string text = Archive.Text(p.Recorder, p.Tape);
            var tape = Archive.FromText(local.Recorder, text, 4 << 20);
            Assert.That(tape.Origin, Is.EqualTo("Another IL2CPP"));
            local.Open(tape);
            Assert.That(local.Foreign);
            var d = local.Check();
            Assert.That(d.Elsewhere, Is.EqualTo("Another IL2CPP"), "a difference is told as such");
            local.RunAgain = true;
            var reader = new Reader(local.Recorder);
            reader.At(tape, 123);
            local.Go(123);
            for (int i = 0; i < reader.Values.Length; i++) Assert.That(local.Recorder.Channels[i].Get(), Is.EqualTo(reader.Values[i]), "put back as written, not run again");
        }

        [Test]
        public void SearchAndTrack_KeepUpWithAGrowingTape()
        {
            var p = new Played(100, budget: 48 * 1024);
            var search = new Search(p.R, new Query(p.R, "changed(Ada.x)"));
            var track = new Track(p.R);
            for (int n = 0; n < 20; n++)
            {
                for (int i = 0; i < 70; i++) p.Session.Advance();
                search.Update(p.Session.Tape); track.Update(p.Session.Tape);
            }
            var tape = p.Session.Tape;
            Assert.That(tape.First, Is.GreaterThan(0));
            Assert.That(track.First, Is.EqualTo(tape.First));
            Assert.That(track.Last, Is.EqualTo(tape.Last));
            var reader = new Reader(p.R);
            int x = p.R.Find("Ada", "x");
            for (int t = tape.First; t <= tape.Last; t += 13) { reader.At(tape, t); Assert.That(track.Value(x, t), Is.EqualTo((float)reader.Values[x])); }
            Assert.That(search.Matches.TrueForAll(m => tape.Has(m.Tick)));
        }
    }
}
