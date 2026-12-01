using Directory = global::AstralOath.Editor.NameDirs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.BattleScene.Editor
{
    internal static class BattleTurnHudAssets
    {
        private const string Folder = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Readiness";

        internal static void Import()
        {
            AssetDatabase.Refresh();
            foreach (string file in Directory.GetFiles(Folder, "*.png"))
            {
                string path = file.Replace('\\', '/');
                var importer = (TextureImporter)global::AstralOath.Editor.NameImporter.GetAtPath(path);
                bool gradient = Path.GetFileName(global::AstralOath.Editor.AssetNamePaths.OriginalNative(path)) == "_grow_s_white.png";
                // inbattle_order_detail.csb stretches (6,32,8,7), measured from the PNG's top-left.
                var gradientBorder = new Vector4(6, 74, 6, 32);
                if (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single &&
                    importer.npotScale == TextureImporterNPOTScale.None && !importer.mipmapEnabled &&
                    (!gradient || importer.spriteBorder == gradientBorder))
                    continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                if (gradient) importer.spriteBorder = gradientBorder;
                importer.SaveAndReimport();
            }
        }

        internal static IEnumerable<Sprite> Sprites()
        {
            foreach (string file in Directory.GetFiles(Folder, "*.png"))
                yield return AssetDatabase.LoadAssetAtPath<Sprite>(file.Replace('\\', '/'));

            const string skills = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Skills";
            foreach (string file in Directory.GetFiles(skills, "pa_*.png"))
                yield return AssetDatabase.LoadAssetAtPath<Sprite>(file.Replace('\\', '/'));
            yield return AssetDatabase.LoadAssetAtPath<Sprite>(skills + "/_frame_passive.png");
            yield return AssetDatabase.LoadAssetAtPath<Sprite>(skills + "/cm_cool_skill.png");
            yield return AssetDatabase.LoadAssetAtPath<Sprite>(skills + "/cm_cool_skill_passive.png");
        }
    }
}
