// Miguel Rodríguez Gallego
using System.Collections.Generic;

namespace DevTools.AssetValidator
{
    /// <summary> Runs the enabled rules over a project and applies their fixes </summary>
    public sealed class Validator
    {
        public readonly List<Rule> Rules;
        public Validator(List<Rule> rules = null) => Rules = rules ?? AssetValidator.Rules.All();

        public List<Issue> Run(AssetSet set)
        {
            var issues = new List<Issue>();
            foreach (var r in Rules)
                if (r.Enabled) r.Check(set, issues);
            // Errors first, then by path, so the list reads the same on every run
            issues.Sort((a, b) => a.Severity != b.Severity ? b.Severity.CompareTo(a.Severity) : string.CompareOrdinal(a.Asset.Path, b.Asset.Path));
            return issues;
        }

        /// <summary>
        ///     Fixes everything that can be fixed, rule by rule in order, checking each rule again just before fixing so
        ///     one fix never acts on an asset another fix removed. Returns how many fixes were applied
        /// </summary>
        public int FixAll(AssetSet set, IAssetEditor editor = null)
        {
            int fixes = 0;
            foreach (var r in Rules)
            {
                if (!r.Enabled) continue;
                var found = new List<Issue>();
                r.Check(set, found);
                foreach (var issue in found)
                {
                    if (!r.CanFix(issue) || set.Find(issue.Asset.Guid) == null) continue;
                    r.Fix(set, issue, editor);
                    fixes++;
                }
            }
            return fixes;
        }

        public static void Fix(AssetSet set, Issue issue, IAssetEditor editor = null)
        {
            if (issue.Fixable && set.Find(issue.Asset.Guid) != null) issue.Rule.Fix(set, issue, editor);
        }
    }
}
