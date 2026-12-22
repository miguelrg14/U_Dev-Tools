// Miguel Rodríguez Gallego
using System.Linq;
using DevTools.AssetValidator.Editor;
using NUnit.Framework;
using UnityEditor;

namespace DevTools.AssetValidator.Tests.Editor
{
    /// <summary> The validator run on this repository, as a check on every push </summary>
    public class ThisProjectTests
    {
        [Test]
        public void ThisProjectsContentHasNoMissingReferencesAndEveryBuildSceneIsFound()
        {
            var set = ProjectScanner.Scan();
            Assert.Greater(set.Count, 100);
            var missing = new Validator(new System.Collections.Generic.List<Rule> { new MissingReferenceRule() }).Run(set);
            // The render pipeline assets made by the URP template still name scripts and debug shaders that URP has
            // since removed; Unity skips them without a word. Everything outside them must resolve
            var template = missing.Where(i => i.Asset.Path.StartsWith("Assets/Settings/")).ToList();
            foreach (var group in template.GroupBy(i => i.Asset.Path)) TestContext.WriteLine($"{group.Key}: {group.Count()} stale references");
            var content = missing.Except(template).ToList();
            Assert.IsEmpty(content, string.Join("\n", content.Take(5)));
            foreach (var scene in EditorBuildSettings.scenes.Where(s => s.enabled))
                CollectionAssert.Contains(set.Roots, scene.guid.ToString(), scene.path);
        }

        [Test]
        public void AMaterialsTexturesAreItsReferences()
        {
            var set = ProjectScanner.Scan();
            var withTextures = set.Assets.Where(a => a.Kind == Kind.Material && a.References.Any(g => set.Find(g)?.Kind == Kind.Texture)).ToList();
            foreach (var m in withTextures)
                foreach (var dependency in AssetDatabase.GetDependencies(m.Path, false).Where(p => p.StartsWith("Assets")))
                    CollectionAssert.Contains(m.References, AssetDatabase.AssetPathToGUID(dependency), m.Path);
        }
    }
}
