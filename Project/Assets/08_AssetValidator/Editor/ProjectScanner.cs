// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace DevTools.AssetValidator.Editor
{
    /// <summary>
    ///     Reads the real project into an <see cref="AssetSet"/>. Text assets (scenes, prefabs, materials) are read as
    ///     YAML for every GUID they mention, so a reference to a deleted asset is still seen: the AssetDatabase only
    ///     lists dependencies that exist
    /// </summary>
    public static class ProjectScanner
    {
        static readonly Regex GuidPattern = new Regex(@"guid: ([0-9a-f]{32})");
        static readonly HashSet<string> TextExtensions = new HashSet<string> { ".unity", ".prefab", ".mat", ".asset", ".controller", ".overrideController", ".anim", ".playable", ".mask", ".lighting" };

        public static AssetSet Scan(string root = "Assets")
        {
            var set = new AssetSet();
            foreach (var guid in AssetDatabase.FindAssets("", new[] { root }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) continue;
                set.Add(Read(guid, path));
            }

            // What the build starts from: its scenes, plus what is loaded by name or is not content at all
            foreach (var scene in EditorBuildSettings.scenes)
                if (scene.enabled && set.Find(scene.guid.ToString()) != null) set.Roots.Add(scene.guid.ToString());
            foreach (var a in set.Assets)
                if (a.Kind == Kind.Other || a.Path.Contains("/Resources/") || a.Path.Contains("/Editor/") || a.Path.Contains("/Tests/"))
                    set.Roots.Add(a.Guid);
            return set;
        }

        static Asset Read(string guid, string path)
        {
            var a = new Asset { Guid = guid, Path = path, MaxSize = 16384 };
            var full = Path.GetFullPath(path);
            a.Bytes = File.Exists(full) ? new FileInfo(full).Length : 0;
            var importer = AssetImporter.GetAtPath(path);
            var type = AssetDatabase.GetMainAssetTypeAtPath(path);

            if (importer is TextureImporter texture)
            {
                a.Kind = Kind.Texture;
                texture.GetSourceTextureWidthAndHeight(out a.Width, out a.Height);
                a.MaxSize = texture.maxTextureSize;
                a.Readable = texture.isReadable;
                a.Mipmaps = texture.mipmapEnabled;
            }
            else if (importer is AudioImporter audio)
            {
                a.Kind = Kind.Audio;
                a.Streaming = audio.defaultSampleSettings.loadType == AudioClipLoadType.Streaming;
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                a.Seconds = clip != null ? clip.length : 0f;
            }
            else if (importer is ModelImporter)
            {
                a.Kind = Kind.Mesh;
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (o is Mesh mesh)
                        for (int s = 0; s < mesh.subMeshCount; s++) a.Triangles += (int)mesh.GetIndexCount(s) / 3;
            }
            else if (type == typeof(Material)) a.Kind = Kind.Material;
            else if (type == typeof(SceneAsset)) a.Kind = Kind.Scene;
            else if (path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) a.Kind = Kind.Prefab;
            else a.Kind = Kind.Other;

            // Content hash, for duplicates, of the files whose bytes are the asset
            if (a.Kind == Kind.Texture || a.Kind == Kind.Audio || a.Kind == Kind.Mesh)
                using (var md5 = MD5.Create())
                using (var stream = File.OpenRead(full))
                    a.Hash = BitConverter.ToString(md5.ComputeHash(stream));

            if (TextExtensions.Contains(Path.GetExtension(path)))
            {
                foreach (Match m in GuidPattern.Matches(File.ReadAllText(full)))
                {
                    string g = m.Groups[1].Value;
                    if (g == guid || g.StartsWith("0000000000000000", StringComparison.Ordinal) || a.References.Contains(g)) continue;
                    string target = AssetDatabase.GUIDToAssetPath(g);
                    // A GUID that resolves outside the scan (a package) exists; one that resolves nowhere is missing
                    if (string.IsNullOrEmpty(target) || target.StartsWith("Assets", StringComparison.Ordinal)) a.References.Add(g);
                }
            }
            else
                foreach (var dependency in AssetDatabase.GetDependencies(path, false))
                    if (dependency != path && dependency.StartsWith("Assets", StringComparison.Ordinal))
                        a.References.Add(AssetDatabase.AssetPathToGUID(dependency));
            return a;
        }
    }

    /// <summary> Applies fixes to the real assets: import settings, renames, merged duplicates moved to the trash </summary>
    public sealed class ProjectEditor : IAssetEditor
    {
        public void Rename(Asset asset, string newName)
        {
            string error = AssetDatabase.RenameAsset(asset.Path, newName);
            if (!string.IsNullOrEmpty(error)) Debug.LogWarning($"Asset Validator: {error}");
        }

        public void Reimport(Asset asset)
        {
            var importer = AssetImporter.GetAtPath(asset.Path);
            if (importer is TextureImporter texture)
            {
                texture.maxTextureSize = asset.MaxSize;
                texture.isReadable = asset.Readable;
            }
            else if (importer is AudioImporter audio)
            {
                var settings = audio.defaultSampleSettings;
                settings.loadType = asset.Streaming ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
                audio.defaultSampleSettings = settings;
            }
            importer?.SaveAndReimport();
        }

        public void Delete(Asset asset) => AssetDatabase.MoveAssetToTrash(asset.Path);

        public void Redirect(Asset referrer, string from, string to)
        {
            if (!TextAsset(referrer.Path)) return;
            string full = Path.GetFullPath(referrer.Path);
            File.WriteAllText(full, File.ReadAllText(full).Replace($"guid: {from}", $"guid: {to}"));
            AssetDatabase.ImportAsset(referrer.Path);
        }

        static bool TextAsset(string path) => path.EndsWith(".unity") || path.EndsWith(".prefab") || path.EndsWith(".mat") || path.EndsWith(".asset");
    }
}
