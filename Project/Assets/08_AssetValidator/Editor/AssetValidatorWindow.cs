// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DevTools.AssetValidator.Editor
{
    /// <summary> The same rules over this project: issues by rule, select, fix one, or fix everything after a confirmation </summary>
    public class AssetValidatorWindow : EditorWindow
    {
        [MenuItem("Window/Dev Tools/Asset Validator")]
        static void Open() => GetWindow<AssetValidatorWindow>("Asset Validator");

        string root = "Assets";
        readonly Validator validator = new Validator();
        AssetSet set;
        List<Issue> issues = new List<Issue>();
        Vector2 scroll;
        readonly Dictionary<string, bool> open = new Dictionary<string, bool>();
        bool showInfo;

        void OnEnable() => Scan();

        void Scan()
        {
            set = ProjectScanner.Scan(root);
            issues = validator.Run(set);
        }

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                root = EditorGUILayout.TextField(root, EditorStyles.toolbarTextField, GUILayout.Width(220));
                if (GUILayout.Button("Scan", EditorStyles.toolbarButton, GUILayout.Width(60))) Scan();
                showInfo = GUILayout.Toggle(showInfo, "Show unused", EditorStyles.toolbarButton, GUILayout.Width(90));
                GUILayout.FlexibleSpace();
                int fixable = issues.FindAll(i => i.Fixable).Count;
                using (new EditorGUI.DisabledScope(fixable == 0))
                    if (GUILayout.Button($"Fix {fixable}", EditorStyles.toolbarButton, GUILayout.Width(70)) &&
                        EditorUtility.DisplayDialog("Asset Validator", $"Apply {fixable} fixes? Renames and import settings change on disk, and merged duplicates go to the trash.", "Fix", "Cancel"))
                    {
                        validator.FixAll(set, new ProjectEditor());
                        AssetDatabase.Refresh();
                        Scan();
                    }
            }
            EditorGUILayout.LabelField($"{set.Count} assets · {issues.Count} issues · textures {set.TextureMemory() / 1048576f:0.0} MB imported", EditorStyles.miniLabel);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var rule in validator.Rules)
            {
                var mine = issues.FindAll(i => i.Rule == rule);
                if (mine.Count == 0 || (rule.Severity == Severity.Info && !showInfo)) continue;
                open.TryGetValue(rule.Name, out bool expanded);
                var icon = rule.Severity == Severity.Error ? "console.erroricon.sml" : rule.Severity == Severity.Warning ? "console.warnicon.sml" : "console.infoicon.sml";
                open[rule.Name] = EditorGUILayout.Foldout(expanded, new GUIContent($" {rule.Name} ({mine.Count})", EditorGUIUtility.IconContent(icon).image, rule.Description), true);
                if (!open[rule.Name]) continue;
                foreach (var issue in mine)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(16);
                        if (GUILayout.Button(issue.Asset.Path, EditorStyles.linkLabel)) EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(issue.Asset.Path));
                        GUILayout.Label(issue.Message, EditorStyles.miniLabel);
                        GUILayout.FlexibleSpace();
                        if (issue.Fixable && GUILayout.Button("Fix", EditorStyles.miniButton, GUILayout.Width(40)))
                        {
                            Validator.Fix(set, issue, new ProjectEditor());
                            AssetDatabase.Refresh();
                            Scan();
                            GUIUtility.ExitGUI();
                        }
                    }
            }
            if (issues.Count == 0) EditorGUILayout.HelpBox("Every rule passes.", MessageType.Info);
            EditorGUILayout.EndScrollView();
        }
    }
}
