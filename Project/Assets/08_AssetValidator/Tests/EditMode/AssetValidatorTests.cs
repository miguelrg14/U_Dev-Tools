// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace DevTools.AssetValidator.Tests
{
    public class AssetValidatorTests
    {
        static readonly string[] NeedAPerson = { "Missing reference", "Power of two", "Mesh budget", "Unused" };

        [Test]
        public void TheCleanProjectPassesEveryRule()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                var set = SampleProject.Clean(seed);
                var issues = new Validator().Run(set);
                Assert.IsEmpty(issues, $"seed {seed}: {string.Join("; ", issues.Take(3))}");
                Assert.Greater(set.Count, 90);
            }
        }

        [Test]
        public void ItFindsExactlyTheSeededProblems()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                var set = SampleProject.WithProblems(seed, 3, out var seeded);
                var found = new Validator().Run(set).Select(i => $"{i.Rule.Name}: {i.Asset.Path}").OrderBy(s => s).ToList();
                var expected = seeded.Select(s => s.ToString()).OrderBy(s => s).ToList();
                CollectionAssert.AreEqual(expected, found, $"seed {seed}");
            }
        }

        [Test]
        public void FixingAllLeavesOnlyWhatNeedsAPerson()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                var set = SampleProject.WithProblems(seed, 3, out var seeded);
                var validator = new Validator();
                int fixes = validator.FixAll(set);
                var left = validator.Run(set);
                Assert.AreEqual(seeded.Count(s => !NeedAPerson.Contains(s.Rule)), fixes, $"seed {seed}");
                CollectionAssert.AreEquivalent(seeded.Where(s => NeedAPerson.Contains(s.Rule)).Select(s => s.Rule), left.Select(i => i.Rule.Name), $"seed {seed}");
                Assert.AreEqual(0, validator.FixAll(set), "a second pass finds nothing more to fix");
            }
        }

        [Test]
        public void FixesKeepEverythingInUse()
        {
            var set = SampleProject.WithProblems(4, 3, out _);
            var before = set.Reachable().Select(g => set.Find(g)).Where(a => !a.Path.Contains("_Copy")).Select(a => a.Guid).ToList();
            int missing = new Validator().Run(set).Count(i => i.Rule is MissingReferenceRule);
            new Validator().FixAll(set);
            var after = set.Reachable();
            foreach (var g in before) Assert.IsTrue(after.Contains(g), set.Find(g)?.Path ?? g);
            Assert.AreEqual(missing, new Validator().Run(set).Count(i => i.Rule is MissingReferenceRule), "renames and merges break no reference");
            Assert.IsFalse(set.Assets.Any(a => a.Path.Contains("_Copy")));
        }

        [Test]
        public void DuplicatesAreMergedIntoTheOriginal()
        {
            var set = SampleProject.WithProblems(9, 1, out var seeded);
            var copy = set.FindPath(seeded.First(s => s.Rule == "Duplicate").Path);
            var original = set.Assets.First(a => a != copy && a.Hash == copy.Hash);
            var users = set.UsedBy(copy.Guid);
            Assert.IsNotEmpty(users);
            var issue = new Validator(new List<Rule> { new DuplicateRule() }).Run(set).Single();
            Validator.Fix(set, issue);
            Assert.IsNull(set.Find(copy.Guid));
            foreach (var u in users) CollectionAssert.Contains(u.References, original.Guid);
        }

        [TestCase("Barrel_Albedo", Kind.Texture, "T_Barrel_Albedo")]
        [TestCase("barrel albedo", Kind.Texture, "T_Barrel_Albedo")]
        [TestCase("T_Barrel-Albedo", Kind.Texture, "T_Barrel_Albedo")]
        [TestCase("T_barrel_Albedo", Kind.Texture, "T_Barrel_Albedo")]
        [TestCase("heroWalkCycle", Kind.Texture, "T_Hero_Walk_Cycle")]
        [TestCase("tex_Grass", Kind.Texture, "T_Grass")]
        [TestCase("Goblin", Kind.Prefab, "P_Goblin")]
        [TestCase("mat_stone wall", Kind.Material, "M_Stone_Wall")]
        public void NamesAreSuggested(string name, Kind kind, string expected)
        {
            Assert.IsFalse(NamingRule.Valid(name, kind));
            Assert.AreEqual(expected, NamingRule.Suggest(name, kind));
            Assert.IsTrue(NamingRule.Valid(expected, kind));
        }

        [Test]
        public void ARenameNeverTakesAnotherAssetsPath()
        {
            var set = new AssetSet();
            set.Add(new Asset { Guid = "a", Path = "Assets/T_Grass.png", Kind = Kind.Texture, Width = 4, Height = 4, MaxSize = 4 });
            set.Add(new Asset { Guid = "b", Path = "Assets/grass.png", Kind = Kind.Texture, Width = 4, Height = 4, MaxSize = 4 });
            new Validator(new List<Rule> { new NamingRule() }).FixAll(set);
            Assert.AreEqual("Assets/T_Grass_2.png", set.Find("b").Path);
            Assert.IsTrue(NamingRule.Valid(set.Find("b").Name, Kind.Texture));
        }

        [Test]
        public void TextureMemoryFollowsTheImportSettings()
        {
            var t = new Asset { Kind = Kind.Texture, Width = 2048, Height = 2048, MaxSize = 2048 };
            Assert.AreEqual(2048L * 2048 * 4 / 3, t.TextureMemory);
            t.MaxSize = 1024;
            Assert.AreEqual(1024L * 1024 * 4 / 3, t.TextureMemory);
            t.Readable = true;
            Assert.AreEqual(1024L * 1024 * 4 / 3 + 1024L * 1024 * 4, t.TextureMemory);

            var set = SampleProject.WithProblems(2, 3, out _);
            long before = set.TextureMemory();
            new Validator().FixAll(set);
            TestContext.WriteLine($"texture memory {before / 1048576f:0.0} MB before fixing, {set.TextureMemory() / 1048576f:0.0} MB after");
            Assert.Less(set.TextureMemory(), before * 0.8);
        }

        [Test]
        public void ReachabilityMatchesAFixedPoint()
        {
            var random = new Random(3);
            for (int trial = 0; trial < 50; trial++)
            {
                var set = new AssetSet();
                int n = 60;
                for (int i = 0; i < n; i++) set.Add(new Asset { Guid = $"g{i}", Path = $"Assets/x{i}", Kind = Kind.Other });
                for (int i = 0; i < n * 2; i++) set.Assets[random.Next(n)].References.Add($"g{random.Next(n + 5)}"); // some point nowhere
                for (int r = 0; r < 3; r++) set.Roots.Add($"g{random.Next(n)}");

                var reach = new HashSet<string>(set.Roots);
                for (bool grew = true; grew;)
                {
                    grew = false;
                    foreach (var a in set.Assets)
                        if (reach.Contains(a.Guid))
                            foreach (var g in a.References)
                                if (set.Find(g) != null && reach.Add(g)) grew = true;
                }
                CollectionAssert.AreEquivalent(reach, set.Reachable());
            }
        }

        [Test]
        public void AThousandsOfAssetsProjectIsCheckedQuickly()
        {
            var big = new AssetSet();
            for (int seed = 1; seed <= 50; seed++)
            {
                var part = SampleProject.WithProblems(seed, 2, out _);
                foreach (var a in part.Assets)
                {
                    a.Path = a.Path.Replace("Assets/", $"Assets/Game{seed}/");
                    big.Add(a);
                }
                big.Roots.AddRange(part.Roots);
            }
            var validator = new Validator();
            validator.Run(big);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var issues = validator.Run(big);
            sw.Stop();
            TestContext.WriteLine($"{big.Count} assets, {issues.Count} issues, {sw.Elapsed.TotalMilliseconds:0.0} ms");
            Assert.Greater(big.Count, 5000);
            Assert.Less(sw.Elapsed.TotalMilliseconds, 1000);
        }
    }
}
