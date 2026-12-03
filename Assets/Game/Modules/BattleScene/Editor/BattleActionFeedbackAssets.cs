using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.BattleScene.Editor
{
    internal static class BattleActionFeedbackAssets
    {
        internal static BattleSkillPresentationAsset[] Load()
        {
            return BattleRosterPolicy.FeedbackRows(global::AstralOath.Editor.NameFiles.ReadAllText).Select(row =>
            {
                if (!string.IsNullOrEmpty(row.Texture)) PreserveFeedbackTexture(row.Texture);
                return BattleSkillPresentationAssets.Materialize(row);
            }).ToArray();
        }

        private static void PreserveFeedbackTexture(string path)
        {
            var importer = (TextureImporter)global::AstralOath.Editor.NameImporter.GetAtPath(path);
            var windows = importer.GetPlatformTextureSettings("Standalone");
            if (importer.userData == "AstralOath.ImportOverride" && !importer.mipmapEnabled &&
                !importer.alphaIsTransparency && importer.sRGBTexture && importer.npotScale == TextureImporterNPOTScale.None &&
                importer.wrapMode == TextureWrapMode.Clamp && importer.textureCompression == TextureImporterCompression.Uncompressed &&
                windows.overridden && windows.format == TextureImporterFormat.RGBA32 &&
                windows.textureCompression == TextureImporterCompression.Uncompressed) return;

            // PMA color and coverage must stay paired. A Windows DXT5 override otherwise
            // compresses the two channels independently when the page dimensions allow it.
            importer.userData = "AstralOath.ImportOverride";
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = false;
            importer.sRGBTexture = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;
            windows.overridden = true;
            windows.format = TextureImporterFormat.RGBA32;
            windows.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(windows);
            importer.SaveAndReimport();
        }

        // Called after the existing skill collector; it also supports repeated scene regeneration.
        internal static void AppendTo(SerializedProperty property)
        {
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < property.arraySize; i++) indices[property.GetArrayElementAtIndex(i).FindPropertyRelative("source").stringValue] = i;
            foreach (var asset in BattleRosterPolicy.FeedbackRows(global::AstralOath.Editor.NameFiles.ReadAllText))
            {
                if (!string.IsNullOrEmpty(asset.Texture)) PreserveFeedbackTexture(asset.Texture);
                if (!indices.TryGetValue(asset.Source, out int index)) { index = property.arraySize++; indices.Add(asset.Source, index); }
                BattleSkillPresentationAssets.Apply(property.GetArrayElementAtIndex(index), asset);
            }
        }
    }
}
