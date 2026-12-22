using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace AstralOath.Editor.Tests
{
    public sealed class AtlasFolderTests
    {
        [Test]
        public void AtlasInputsAreExclusiveFoldersRatherThanFrozenSpriteLists()
        {
            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            string[] atlases = Directory.GetFiles("Assets/Game", "*.spriteatlasv2", SearchOption.AllDirectories);
            Assert.That(atlases, Is.Not.Empty);
            foreach (string raw in atlases)
            {
                string path = raw.Replace('\\', '/');
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
                Assert.That(atlas, Is.Not.Null, path);
                var packables = atlas.GetPackables();
                Assert.That(packables, Is.Not.Empty, path);
                foreach (var packable in packables)
                {
                    string folder = AssetDatabase.GetAssetPath(packable);
                    Assert.That(AssetDatabase.IsValidFolder(folder), Is.True,
                        path + " must collect an owned directory so future source sprites enter automatically: " + folder);
                    foreach (var prior in owners)
                        Assert.That(folder == prior.Key || folder.StartsWith(prior.Key + "/", StringComparison.Ordinal)
                            || prior.Key.StartsWith(folder + "/", StringComparison.Ordinal), Is.False,
                            path + " overlaps " + prior.Value + " at " + folder);
                    owners.Add(folder, path);
                }
            }
        }

        [TestCase(2, "eb2e904433c95a12a6d45152894ce6a0")]
        [TestCase(3, "6dc2885c2fd75a7c8046127299c288e0")]
        [TestCase(4, "d083fcc92bad5948866ac4172d7e1686")]
        [TestCase(5, "5574a56f0a03582c8708cd01280ac73a")]
        public void SharedItemFramesPreserveExistingInventoryReferences(int grade, string guid)
        {
            const string folder = "Assets/Game/Common/Res/Textures/ItemCard";
            string path = $"{folder}/ItembgStuff{grade}.png";
            Assert.That(AssetDatabase.GUIDToAssetPath(guid), Is.EqualTo(path));
            Assert.That(AssetDatabase.LoadAssetAtPath<Sprite>(path), Is.Not.Null);
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>("Assets/Game/Common/Res/Atlas/ItemCard.spriteatlasv2");
            Assert.That(atlas.GetPackables().Select(asset => AssetDatabase.GetAssetPath(asset)), Does.Contain(folder));
        }

        [Test]
        public void FolderPackingPreservesTheExistingIndependentGoldSlices()
        {
            string path = "Assets/Game/Tests/EditMode/AtlasProbe" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".spriteatlasv2";
            var definition = new SpriteAtlasAsset();
            try
            {
                definition.Add(new[] { AssetDatabase.LoadAssetAtPath<DefaultAsset>("Assets/Game/Common/Res/Textures/InventoryButtons") });
                SpriteAtlasAsset.Save(definition, path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
                SpriteAtlasUtility.PackAtlases(new[] { atlas }, EditorUserBuildSettings.activeBuildTarget);
                foreach (string name in new[] { "BtnGold", "BtnGoldP" })
                {
                    var slice = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/InventoryButtons/" + name + ".asset");
                    Assert.That(slice, Is.Not.Null);
                    Assert.That(slice.border, Is.EqualTo(new Vector4(40, 11, 40, 11)), "Do not replace the inventory's authored slice.");
                    Assert.That(atlas.CanBindTo(slice), Is.True, "A directory input must include independent serialized Sprites as well as PNG sprites: " + name);
                }
            }
            finally { AssetDatabase.DeleteAsset(path); UnityEngine.Object.DestroyImmediate(definition); }
        }

        [Test]
        public void ANewItemIconBindsWithoutRegeneratingItsAtlas()
        {
            const string folder = "Assets/Game/Common/Res/Textures/ItemIcon";
            string path = folder + "/AtlasProbe" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png";
            var pixels = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            try
            {
                pixels.SetPixels(Enumerable.Repeat(Color.magenta, 16).ToArray()); pixels.Apply();
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var texture = (TextureImporter)AssetImporter.GetAtPath(path);
                texture.textureType = TextureImporterType.Sprite; texture.spriteImportMode = SpriteImportMode.Single;
                texture.SaveAndReimport();
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>("Assets/Game/Common/Res/Atlas/ItemIcon.spriteatlasv2");
                SpriteAtlasUtility.PackAtlases(new[] { atlas }, EditorUserBuildSettings.activeBuildTarget);
                Assert.That(atlas.CanBindTo(AssetDatabase.LoadAssetAtPath<Sprite>(path)), Is.True,
                    "Adding a source item must not require changing or regenerating the atlas list.");
            }
            finally { AssetDatabase.DeleteAsset(path); UnityEngine.Object.DestroyImmediate(pixels); }
        }

        [Test]
        public void NewlyAddedSpriteAndItsOrdinaryViewUseTheAtlasBundle()
        {
            string stem = "AtlasProbe" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string imagePath = "Assets/Game/Common/Res/Textures/ItemIcon/" + stem + ".png";
            string viewPath = "Assets/Game/Tests/EditMode/" + stem + ".prefab";
            var pixels = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var view = new GameObject(stem, typeof(RectTransform), typeof(UnityEngine.CanvasRenderer), typeof(UnityEngine.UI.Image));
            YooAsset.Editor.AssetBundleCollectorGroup atlasGroup = null, consumerGroup = null, previous = null;
            int priorSlot = -1;
            var package = YooAsset.Editor.AssetBundleCollectorSettingData.Setting.Packages.Single(entry => entry.PackageName == "Foundation");
            try
            {
                pixels.SetPixels(Enumerable.Repeat(Color.magenta, 16).ToArray()); pixels.Apply();
                File.WriteAllBytes(imagePath, pixels.EncodeToPNG());
                AssetDatabase.ImportAsset(imagePath, ImportAssetOptions.ForceSynchronousImport);
                var texture = (TextureImporter)AssetImporter.GetAtPath(imagePath);
                texture.textureType = TextureImporterType.Sprite; texture.spriteImportMode = SpriteImportMode.Single;
                texture.SaveAndReimport();
                view.GetComponent<UnityEngine.UI.Image>().sprite = AssetDatabase.LoadAssetAtPath<Sprite>(imagePath);
                PrefabUtility.SaveAsPrefabAsset(view, viewPath);
                var create = typeof(HotUpdateBuilder).GetMethod("CreateUiAtlasDependencies", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                atlasGroup = (YooAsset.Editor.AssetBundleCollectorGroup)create.Invoke(null, null);
                var member = atlasGroup.Collectors.SingleOrDefault(item => item.CollectPath == imagePath);
                Assert.That(member, Is.Not.Null, "The build collector must expand folder packables, including new PNGs.");
                consumerGroup = new YooAsset.Editor.AssetBundleCollectorGroup { GroupName = stem };
                consumerGroup.Collectors.Add(new YooAsset.Editor.AssetBundleCollector
                {
                    CollectPath = viewPath, CollectorGUID = AssetDatabase.AssetPathToGUID(viewPath),
                    CollectorType = YooAsset.Editor.ECollectorType.StaticAssetCollector,
                    PackRuleName = nameof(UiAtlasPackRule), UserData = "AtlasProbeConsumer"
                });
                previous = package.Groups.SingleOrDefault(g => g.GroupName == atlasGroup.GroupName);
                if (previous != null) { priorSlot = package.Groups.IndexOf(previous); package.Groups.RemoveAt(priorSlot); }
                package.Groups.Add(atlasGroup); package.Groups.Add(consumerGroup);
                var map = new YooAsset.Editor.TaskGetBuildMap().CreateBuildMap(false, new YooAsset.Editor.BuiltinBuildParameters
                {
                    BuildTarget = BuildTarget.StandaloneWindows64, PackageName = "Foundation",
                    BuildPipeline = YooAsset.Editor.EBuildPipeline.BuiltinBuildPipeline.ToString(),
                    BuildBundleType = (int)YooAsset.EBuildBundleType.AssetBundle, UseAssetDependencyDB = false
                });
                var included = map.Collection.SelectMany(bundle => bundle.AllPackAssets).ToDictionary(asset => asset.AssetInfo.AssetPath, StringComparer.Ordinal);
                var sprite = included[imagePath];
                var atlas = included["Assets/Game/Common/Res/Atlas/ItemIcon.spriteatlasv2"];
                Assert.That(sprite.BundleName, Is.EqualTo(atlas.BundleName));
                Assert.That(included[viewPath].AllDependAssetInfos.Any(item => item.BundleName == atlas.BundleName), Is.True,
                    "An ordinary serialized Image must carry the newly added icon's atlas dependency.");
            }
            finally
            {
                if (atlasGroup != null) package.Groups.Remove(atlasGroup);
                if (consumerGroup != null) package.Groups.Remove(consumerGroup);
                if (previous != null) package.Groups.Insert(priorSlot, previous);
                AssetDatabase.DeleteAsset(viewPath); AssetDatabase.DeleteAsset(imagePath);
                UnityEngine.Object.DestroyImmediate(view); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
