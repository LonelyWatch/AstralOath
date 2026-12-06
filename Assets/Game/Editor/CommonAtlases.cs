using System;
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
            if (!AssetDatabase.IsValidFolder(Atlases))
                AssetDatabase.CreateFolder("Assets/Game/Common/Res", "Atlas");

            foreach (string folder in AssetDatabase.GetSubFolders(Textures).OrderBy(path => path, StringComparer.Ordinal))
            {
                string name = Path.GetFileName(folder);
                var sprites = AssetDatabase.FindAssets("t:Sprite", new[] { folder })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(path => path, StringComparer.Ordinal)
                    .SelectMany(AssetDatabase.LoadAllAssetsAtPath)
                    .OfType<Sprite>()
                    .ToArray();
                if (sprites.Length == 0) continue;

                string path = Atlases + "/" + name + ".spriteatlasv2";
                var definition = new SpriteAtlasAsset();
                try
                {
                    definition.Add(sprites.Cast<Object>().ToArray());
                    SpriteAtlasAsset.Save(definition, path);
                }
                finally
                {
                    Object.DestroyImmediate(definition);
                }

                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                if (AssetImporter.GetAtPath(path) is not SpriteAtlasImporter importer)
                    throw new InvalidDataException("Unity could not import " + path);
                var packing = importer.packingSettings;
                packing.enableRotation = false;
                packing.enableTightPacking = false;
                importer.packingSettings = packing;
                importer.includeInBuild = true;
                importer.SaveAndReimport();

                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
                if (!atlas) throw new InvalidDataException("Unity did not create " + path);
                SpriteAtlasUtility.PackAtlases(new[] { atlas }, EditorUserBuildSettings.activeBuildTarget);
                if (sprites.Any(sprite => !atlas.CanBindTo(sprite)))
                    throw new InvalidDataException("The packed atlas is missing one or more source sprites: " + path);
                Debug.Log($"Common Atlas {name}: {atlas.spriteCount} sprites, expected {sprites.Length}.");
            }
        }
    }
}
