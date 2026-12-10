using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.U2D;
using YooAsset;
using YooAsset.Editor;

namespace AstralOath.Editor.Tests
{
    public sealed class UiAtlasBundleTests
    {
        [TestCase("BtnGold")]
        [TestCase("BtnGoldP")]
        public void InventoryGoldUsesTheSharedTextureAndItsOwnSlice(string name)
        {
            const string root = "Assets/Game/Common/Res/";
            string sourcePath = root + "Textures/Buttons/" + name + ".png";
            string variantPath = root + "Textures/InventoryButtons/" + name + ".asset";
            var original = AssetDatabase.LoadAssetAtPath<Sprite>(sourcePath);
            var inventory = AssetDatabase.LoadAssetAtPath<Sprite>(variantPath);
            Assert.That(original, Is.Not.Null, sourcePath);
            Assert.That(inventory, Is.Not.Null, variantPath);
            Assert.That(original.border, Is.EqualTo(new Vector4(50, 14, 50, 12)));
            Assert.That(inventory.border, Is.EqualTo(new Vector4(40, 11, 40, 11)));
            Assert.That(AssetDatabase.GetDependencies(variantPath, false), Does.Contain(sourcePath));
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(root + "Atlas/InventoryButtons.spriteatlasv2");
            UnityEditor.U2D.SpriteAtlasUtility.PackAtlases(new[] { atlas }, EditorUserBuildSettings.activeBuildTarget);
            Assert.That(atlas.CanBindTo(inventory), Is.True);
        }

        [Test]
        public void FoundationAtlasBundlesIncludeTheirSpritesAndAreOrdinaryViewDependencies()
        {
            var create = typeof(HotUpdateBuilder).GetMethod("CreateUiAtlasDependencies", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(create, Is.Not.Null, "Foundation needs an explicit atlas and sprite collection rule.");
            var group = (AssetBundleCollectorGroup)create.Invoke(null, null);
            var package = AssetBundleCollectorSettingData.Setting.Packages.Single(entry => entry.PackageName == "Foundation");
            var previous = package.Groups.SingleOrDefault(g => g.GroupName == group.GroupName);
            int index = previous == null ? -1 : package.Groups.IndexOf(previous);
            if (previous != null) package.Groups.RemoveAt(index);
            package.Groups.Add(group);
            try
            {
                var parameters = new BuiltinBuildParameters
                {
                    BuildTarget = BuildTarget.StandaloneWindows64,
                    PackageName = "Foundation",
                    BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                    BuildBundleType = (int)EBuildBundleType.AssetBundle,
                    UseAssetDependencyDB = false
                };
                var map = new TaskGetBuildMap().CreateBuildMap(false, parameters);
                var included = map.Collection.SelectMany(bundle => bundle.AllPackAssets)
                    .ToDictionary(asset => asset.AssetInfo.AssetPath, StringComparer.Ordinal);
                var expected = group.Collectors.Where(item => item.CollectorType == ECollectorType.StaticAssetCollector).ToArray();
                Assert.That(expected.Length, Is.GreaterThan(11), "Include business atlases as well as Common atlases.");
                foreach (var collector in expected)
                {
                    Assert.That(included.TryGetValue(collector.CollectPath, out var atlas), Is.True, collector.CollectPath);
                    var members = group.Collectors.Where(item => item.UserData == collector.UserData && item != collector).ToArray();
                    Assert.That(members, Is.Not.Empty, collector.CollectPath);
                    foreach (var member in members)
                    {
                        Assert.That(included.TryGetValue(member.CollectPath, out var sprite), Is.True, member.CollectPath);
                        Assert.That(sprite.BundleName, Is.EqualTo(atlas.BundleName), member.CollectPath);
                    }
                }
                var wallet = included.Values.Single(entry => entry.Address == "shop/wallet-buy");
                var spriteAtlasBundles = map.SpriteAtlasAssetList.Select(asset => asset.BundleName).ToHashSet(StringComparer.Ordinal);
                Assert.That(wallet.AllDependAssetInfos.Any(asset => spriteAtlasBundles.Contains(asset.BundleName)), Is.True,
                    "An ordinary addressed prefab must gain its atlas bundle through its serialized sprite references.");
            }
            finally { package.Groups.Remove(group); if (previous != null) package.Groups.Insert(index, previous); }
        }
    }
}
