using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class CommonAtlases
    {
        private const string Textures = "Assets/Game/Common/Res/Textures";
        private const string Atlases = "Assets/Game/Common/Res/Atlas";

        [MenuItem("Tools/UI/生成 Common 图集")]
        public static void Generate()
        {
            if (!AssetDatabase.IsValidFolder(Atlases)) AssetDatabase.CreateFolder("Assets/Game/Common/Res", "Atlas");
            foreach (string folder in AssetDatabase.GetSubFolders(Textures).Where(IsAtlasSourceFolder).OrderBy(path => path, StringComparer.Ordinal))
            {
                var sprites = Sprites(folder);
                if (sprites.Length == 0) continue;
                string path = Atlases + "/" + Path.GetFileName(folder) + ".spriteatlasv2";
                SetFolders(path, new[] { folder });
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
                SpriteAtlasUtility.PackAtlases(new[] { atlas }, EditorUserBuildSettings.activeBuildTarget);
                if (sprites.Any(sprite => !atlas.CanBindTo(sprite))) throw new InvalidDataException("The packed atlas is missing source sprites: " + path);
                Debug.Log($"Common Atlas {Path.GetFileName(folder)}: {atlas.spriteCount} sprites, expected {sprites.Length}.");
            }
        }

        // Whole original scenes are shared by menus and world stages, not UI small-image atlases.
        internal static bool IsAtlasSourceFolder(string folder) => !string.Equals(folder, Textures + "/DungeonBackdrops", StringComparison.Ordinal);

        // Existing atlas names and importer settings remain authoritative. Before invoking this
        // migration, move mixed parent-directory inputs into the audited, exclusive leaf folders.
        [MenuItem("Tools/UI/同步图集目录归属")]
        public static void SynchronizeFolders()
        {
            string[] paths = Directory.GetFiles("Assets/Game", "*.spriteatlasv2", SearchOption.AllDirectories)
                .Select(path => path.Replace('\\', '/')).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            var plans = paths.ToDictionary(path => path, path => Folders(AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path)), StringComparer.Ordinal);
            var ownership = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var plan in plans)
                foreach (string folder in plan.Value)
                {
                    foreach (var prior in ownership)
                        if (folder == prior.Key || folder.StartsWith(prior.Key + "/", StringComparison.Ordinal) || prior.Key.StartsWith(folder + "/", StringComparison.Ordinal))
                            throw new InvalidDataException($"Atlas directory {folder} in {plan.Key} overlaps {prior.Key} in {prior.Value}.");
                    ownership.Add(folder, plan.Key);
                }
            // Validate every ownership boundary before the first asset write.
            foreach (var plan in plans) SetFolders(plan.Key, plan.Value);
        }

        private static string[] Folders(SpriteAtlas atlas)
        {
            if (!atlas) throw new InvalidDataException("Atlas import is missing.");
            string[] candidates = atlas.GetPackables().Select(AssetDatabase.GetAssetPath)
                .Select(path => AssetDatabase.IsValidFolder(path) ? path : Path.GetDirectoryName(path)?.Replace('\\', '/'))
                .Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            if (candidates.Length == 0 || candidates.Any(path => string.IsNullOrEmpty(path) || !AssetDatabase.IsValidFolder(path)))
                throw new InvalidDataException("Atlas has missing source paths: " + AssetDatabase.GetAssetPath(atlas));
            return candidates.Where(path => !candidates.Any(parent => path.StartsWith(parent + "/", StringComparison.Ordinal))).ToArray();
        }

        private static Sprite[] Sprites(string folder) => AssetDatabase.FindAssets("t:Sprite", new[] { folder })
            .Select(AssetDatabase.GUIDToAssetPath).Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal)
            .SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<Sprite>().ToArray();

        internal static void SetFolders(string path, string[] folders)
        {
            var existing = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            bool existed = existing;
            var current = existing ? existing.GetPackables() : Array.Empty<Object>();
            if (current.Select(AssetDatabase.GetAssetPath).SequenceEqual(folders, StringComparer.Ordinal)) return;
            var definition = existing ? SpriteAtlasAsset.Load(path) : new SpriteAtlasAsset();
            try
            {
                if (current.Length > 0) definition.Remove(current);
                definition.Add(folders.Select(AssetDatabase.LoadAssetAtPath<DefaultAsset>).Cast<Object>().ToArray());
                SpriteAtlasAsset.Save(definition, path);
            }
            finally { Object.DestroyImmediate(definition); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            if (!existed)
            {
                if (AssetImporter.GetAtPath(path) is not SpriteAtlasImporter importer) throw new InvalidDataException("Unity could not import " + path);
                var packing = importer.packingSettings; packing.enableRotation = false; packing.enableTightPacking = false;
                importer.packingSettings = packing; importer.includeInBuild = true; importer.SaveAndReimport();
            }
        }
    }
}
