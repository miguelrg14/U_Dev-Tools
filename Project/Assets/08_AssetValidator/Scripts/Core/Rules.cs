// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace DevTools.AssetValidator
{
    public enum Severity { Info, Warning, Error }

    public sealed class Issue
    {
        public Rule Rule;
        public Asset Asset;
        public string Message;
        public Severity Severity => Rule.Severity;
        public bool Fixable => Rule.CanFix(this);
        public override string ToString() => $"{Rule.Name}: {Asset.Path}: {Message}";
    }

    /// <summary>
    ///     One check over the whole project. A rule may also know how to fix what it finds: the fix changes the asset set
    ///     (in the demo) or goes through an <see cref="IAssetEditor"/> that applies it to real assets (in the editor)
    /// </summary>
    public abstract class Rule
    {
        public abstract string Name { get; }
        public abstract string Description { get; }
        public virtual Severity Severity => Severity.Warning;
        public bool Enabled = true;
        public abstract void Check(AssetSet set, List<Issue> into);
        public virtual bool CanFix(Issue issue) => false;
        public virtual void Fix(AssetSet set, Issue issue, IAssetEditor editor) { }

        protected Issue Report(List<Issue> into, Asset a, string message)
        {
            var issue = new Issue { Rule = this, Asset = a, Message = message };
            into.Add(issue);
            return issue;
        }
    }

    /// <summary> Where fixes land: the in-memory set does nothing more, the editor writes import settings and renames files </summary>
    public interface IAssetEditor
    {
        void Rename(Asset asset, string newName);
        void Reimport(Asset asset);
        void Delete(Asset asset);
        /// <summary> Points <paramref name="referrer"/> at <paramref name="to"/> wherever it pointed at <paramref name="from"/> </summary>
        void Redirect(Asset referrer, string from, string to);
    }

    // ───────────────────────────── Rules ─────────────────────────────

    /// <summary> A prefix by kind, then words in PascalCase joined by underscores: T_Barrel_Albedo, SM_Barrel, M_Barrel </summary>
    public sealed class NamingRule : Rule
    {
        public override string Name => "Naming";
        public override string Description => "Prefix by kind (T_, M_, SM_, A_, P_), PascalCase words, no spaces";
        static readonly Regex Word = new Regex("^([A-Z][A-Za-z0-9]*|[0-9]+)$"); // a word, or a number as in T_Grass_2

        public static string Prefix(Kind k) => k switch
        {
            Kind.Texture => "T_",
            Kind.Material => "M_",
            Kind.Mesh => "SM_",
            Kind.Audio => "A_",
            Kind.Prefab => "P_",
            _ => null,
        };

        public static bool Valid(string name, Kind kind)
        {
            string prefix = Prefix(kind);
            if (prefix == null) return true;
            if (!name.StartsWith(prefix, StringComparison.Ordinal)) return false;
            var words = name.Substring(prefix.Length).Split('_');
            foreach (var w in words)
                if (!Word.IsMatch(w)) return false;
            return true;
        }

        /// <summary> The nearest valid name: words split at spaces, dashes, underscores and case changes, each capitalised, the prefix put in front </summary>
        public static string Suggest(string name, Kind kind)
        {
            string prefix = Prefix(kind);
            if (prefix == null) return name;
            foreach (var p in new[] { "T_", "M_", "SM_", "A_", "P_", "t_", "m_", "sm_", "a_", "p_", "tex_", "mat_", "Tex_", "Mat_" })
                if (name.StartsWith(p, StringComparison.Ordinal))
                {
                    name = name.Substring(p.Length);
                    break;
                }
            var words = Regex.Split(Regex.Replace(name, "([a-z0-9])([A-Z])", "$1 $2"), "[ _\\-.]+");
            var parts = new List<string>();
            foreach (var w in words)
                if (w.Length > 0) parts.Add(char.ToUpperInvariant(w[0]) + w.Substring(1));
            return prefix + string.Join("_", parts);
        }

        public override void Check(AssetSet set, List<Issue> into)
        {
            foreach (var a in set.Assets)
                if (!Valid(a.Name, a.Kind)) Report(into, a, $"should be {Suggest(a.Name, a.Kind)}");
        }

        public override bool CanFix(Issue issue) => true;

        public override void Fix(AssetSet set, Issue issue, IAssetEditor editor)
        {
            var a = issue.Asset;
            string name = Suggest(a.Name, a.Kind), folder = a.Folder;
            // Two assets must not end up with the same path
            string path = $"{folder}/{name}{a.Extension}";
            for (int n = 2; set.FindPath(path) != null; n++) path = $"{folder}/{name}_{n}{a.Extension}";
            editor?.Rename(a, path.Substring(folder.Length + 1, path.Length - folder.Length - 1 - a.Extension.Length));
            a.Path = path;
        }
    }

    /// <summary> Compressed formats and mipmaps want sides that are powers of two </summary>
    public sealed class PowerOfTwoRule : Rule
    {
        public override string Name => "Power of two";
        public override string Description => "Texture sides should be powers of two, or they compress badly and lose mipmaps on some platforms";
        static bool Pow2(int v) => v > 0 && (v & (v - 1)) == 0;

        public override void Check(AssetSet set, List<Issue> into)
        {
            foreach (var a in set.Assets)
                if (a.Kind == Kind.Texture && !(Pow2(a.Width) && Pow2(a.Height))) Report(into, a, $"{a.Width} × {a.Height}");
        }
    }

    /// <summary> A size budget by folder: UI and icons need less than characters </summary>
    public sealed class TextureBudgetRule : Rule
    {
        public override string Name => "Texture budget";
        public override string Description => "Imported size within the folder's budget: UI 1024, props 1024, the rest 2048";
        public static int Budget(string path) => path.Contains("/UI/") || path.Contains("/Props/") ? 1024 : 2048;

        public override void Check(AssetSet set, List<Issue> into)
        {
            foreach (var a in set.Assets)
                if (a.Kind == Kind.Texture && Math.Min(a.MaxSize, Math.Max(a.Width, a.Height)) > Budget(a.Path))
                    Report(into, a, $"imported at {Math.Min(a.MaxSize, Math.Max(a.Width, a.Height))}, budget {Budget(a.Path)}");
        }

        public override bool CanFix(Issue issue) => true;

        public override void Fix(AssetSet set, Issue issue, IAssetEditor editor)
        {
            issue.Asset.MaxSize = Budget(issue.Asset.Path);
            editor?.Reimport(issue.Asset);
        }
    }

    /// <summary> Read/Write keeps a copy of the pixels in memory: only for textures read from scripts </summary>
    public sealed class ReadableRule : Rule
    {
        public override string Name => "Read/Write";
        public override string Description => "Read/Write keeps a second copy of the texture in memory; only for folders named Readable";

        public override void Check(AssetSet set, List<Issue> into)
        {
            foreach (var a in set.Assets)
                if (a.Kind == Kind.Texture && a.Readable && !a.Path.Contains("/Readable/")) Report(into, a, $"{Mb(a.Width * (long)a.Height * 4)} kept on the CPU");
        }

        internal static string Mb(long b) => $"{b / 1048576f:0.0} MB";

        public override bool CanFix(Issue issue) => true;

        public override void Fix(AssetSet set, Issue issue, IAssetEditor editor)
        {
            issue.Asset.Readable = false;
            editor?.Reimport(issue.Asset);
        }
    }

    /// <summary> A long clip decompressed into memory: music and ambience should stream </summary>
    public sealed class StreamingRule : Rule
    {
        public const float Long = 10f;
        public override string Name => "Audio streaming";
        public override string Description => "Clips longer than 10 s should stream instead of being decompressed into memory";

        public override void Check(AssetSet set, List<Issue> into)
        {
            foreach (var a in set.Assets)
                if (a.Kind == Kind.Audio && a.Seconds > Long && !a.Streaming) Report(into, a, $"{a.Seconds:0} s loaded whole");
        }

        public override bool CanFix(Issue issue) => true;

        public override void Fix(AssetSet set, Issue issue, IAssetEditor editor)
        {
            issue.Asset.Streaming = true;
            editor?.Reimport(issue.Asset);
        }
    }

    /// <summary> Triangle budget by folder; nothing to fix automatically, it goes back to the artist </summary>
    public sealed class MeshBudgetRule : Rule
    {
        public override string Name => "Mesh budget";
        public override string Description => "Triangles within the folder's budget: props 5,000, characters 20,000";
        public static int Budget(string path) => path.Contains("/Props/") ? 5000 : 20000;

        public override void Check(AssetSet set, List<Issue> into)
        {
            foreach (var a in set.Assets)
                if (a.Kind == Kind.Mesh && a.Triangles > Budget(a.Path)) Report(into, a, $"{a.Triangles:N0} triangles, budget {Budget(a.Path):N0}");
        }
    }

    /// <summary> A GUID that points nowhere: what Unity shows as Missing </summary>
    public sealed class MissingReferenceRule : Rule
    {
        public override string Name => "Missing reference";
        public override Severity Severity => Severity.Error;
        public override string Description => "A reference to an asset that no longer exists";

        public override void Check(AssetSet set, List<Issue> into)
        {
            foreach (var a in set.Assets)
                foreach (var g in a.References)
                    if (set.Find(g) == null) Report(into, a, $"points to {g.Substring(0, 8)}…, which does not exist");
        }
    }

    /// <summary> Nothing in the build reaches it </summary>
    public sealed class UnusedRule : Rule
    {
        public override string Name => "Unused";
        public override Severity Severity => Severity.Info;
        public override string Description => "Not reachable from any scene in the build";

        public override void Check(AssetSet set, List<Issue> into)
        {
            var used = set.Reachable();
            foreach (var a in set.Assets)
                if (!used.Contains(a.Guid)) Report(into, a, "nothing in the build uses it");
        }
    }

    /// <summary> The same bytes twice: the fix points every user at one and deletes the other </summary>
    public sealed class DuplicateRule : Rule
    {
        public override string Name => "Duplicate";
        public override string Description => "Same content as another asset; references are moved to one and the copy deleted";
        readonly Dictionary<Issue, Asset> keep = new Dictionary<Issue, Asset>();

        public override void Check(AssetSet set, List<Issue> into)
        {
            keep.Clear();
            var first = new Dictionary<string, Asset>();
            // The shortest path is kept, which is usually the original rather than "…_Copy"
            var ordered = new List<Asset>(set.Assets);
            ordered.Sort((x, y) => x.Path.Length != y.Path.Length ? x.Path.Length.CompareTo(y.Path.Length) : string.CompareOrdinal(x.Path, y.Path));
            foreach (var a in ordered)
            {
                if (string.IsNullOrEmpty(a.Hash)) continue;
                if (first.TryGetValue(a.Hash, out var original)) keep[Report(into, a, $"same as {original.Path}")] = original;
                else first[a.Hash] = a;
            }
        }

        public override bool CanFix(Issue issue) => keep.ContainsKey(issue);

        public override void Fix(AssetSet set, Issue issue, IAssetEditor editor)
        {
            var copy = issue.Asset;
            var original = keep[issue];
            foreach (var user in set.UsedBy(copy.Guid))
            {
                for (int i = 0; i < user.References.Count; i++)
                    if (user.References[i] == copy.Guid) user.References[i] = original.Guid;
                editor?.Redirect(user, copy.Guid, original.Guid);
            }
            if (set.Roots.Contains(copy.Guid)) set.Roots[set.Roots.IndexOf(copy.Guid)] = original.Guid;
            editor?.Delete(copy);
            set.Remove(copy);
        }
    }

    public static class Rules
    {
        public static List<Rule> All() => new List<Rule>
        {
            new MissingReferenceRule(), new DuplicateRule(), new NamingRule(), new PowerOfTwoRule(), new TextureBudgetRule(),
            new ReadableRule(), new StreamingRule(), new MeshBudgetRule(), new UnusedRule(),
        };
    }
}
