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
        [Test]
        public void DungeonAndFormationCollectorsHaveOneOwner()
        {
            var package=AssetBundleCollectorSettingData.Setting.Packages.Single(p=>p.PackageName=="Foundation");
            var home=package.Groups.Single(g=>g.GroupName=="HomeArena");
            var separate=package.Groups.Where(g=>g.GroupName=="Dungeons" || g.GroupName=="CommonFormation")
                .SelectMany(g=>g.Collectors).ToArray();
            Assert.That(separate.Length,Is.GreaterThanOrEqualTo(7));
            foreach(var entry in separate)
            {
                Assert.That(home.Collectors.Any(c=>c.CollectorGUID==entry.CollectorGUID || c.CollectPath==entry.CollectPath),
                    Is.False,entry.CollectPath);
                Assert.That(package.Groups.SelectMany(g=>g.Collectors).Count(c=>c.CollectorGUID==entry.CollectorGUID),
                    Is.EqualTo(1),entry.CollectPath);
            }
        }

        [Test]
        public void MonsterArtIsAddressedExactlyOnceInTheDungeonBuildMap()
        {
            DungeonCollect.Synchronize();
            const string path = MonsterAssets.IndexPath;
            const string address = AstralOath.Client.CharacterPresentation.MonsterArtIndex.Address;
            var index = AssetDatabase.LoadAssetAtPath<AstralOath.Client.CharacterPresentation.MonsterArtIndex>(path);
            Assert.That(index, Is.Not.Null);
            var ids = Newtonsoft.Json.Linq.JObject.Parse(index.catalog.text)["definitions"].Select(row => (string)row["id"]);
            Assert.That(index.entries.Select(row => row.id), Is.EquivalentTo(ids));
            var package = AssetBundleCollectorSettingData.Setting.Packages.Single(p => p.PackageName == "Foundation");
            var owner = package.Groups.SelectMany(g => g.Collectors).Where(c => c.CollectPath == path).ToArray();
            Assert.That(owner.Length, Is.EqualTo(1), "The generated monster index needs one explicit runtime address, not just an Editor fixture.");
            string before = JsonUtility.ToJson(package);
            DungeonCollect.Synchronize();
            Assert.That(JsonUtility.ToJson(package), Is.EqualTo(before));
            Assert.DoesNotThrow(ArenaUiBuilder.Validate);
            var create = typeof(HotUpdateBuilder).GetMethod("CreateUiAtlasDependencies", BindingFlags.NonPublic | BindingFlags.Static);
            var group = (AssetBundleCollectorGroup)create.Invoke(null, null);
            var previous = package.Groups.SingleOrDefault(g => g.GroupName == group.GroupName);
            int position = previous == null ? -1 : package.Groups.IndexOf(previous);
            if (previous != null) package.Groups.RemoveAt(position);
            package.Groups.Add(group);
            try
            {
                var map = new TaskGetBuildMap().CreateBuildMap(false, new BuiltinBuildParameters
                {
                    BuildTarget = BuildTarget.StandaloneWindows64, PackageName = "Foundation",
                    BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                    BuildBundleType = (int)EBuildBundleType.AssetBundle, UseAssetDependencyDB = false
                });
                var assets = map.Collection.SelectMany(b => b.AllPackAssets).ToArray();
                Assert.That(assets.Count(a => a.AssetInfo.AssetPath == path), Is.EqualTo(1));
                var root = assets.SingleOrDefault(a => a.Address == address);
                Assert.That(root, Is.Not.Null, "The actual runtime lookup monster/art must be present in the package map.");
                Assert.That(root.AssetInfo.AssetPath, Is.EqualTo(path));
                foreach (string child in AssetDatabase.GetDependencies(path, true).Where(p => p.EndsWith(".asset") && p != path))
                    Assert.That(assets.Any(a => a.AssetInfo.AssetPath == child) || root.AllDependAssetInfos.Any(a => a.AssetInfo.AssetPath == child), Is.True, child);
            }
            finally { package.Groups.Remove(group); if (previous != null) package.Groups.Insert(position, previous); }
        }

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
        public void FormationControlsKeepTheirRegisteredAddressAndSingleAtlasBundle()
        {
            const string atlasPath = "Assets/Game/Common/Res/Atlas/FormationCtrl.spriteatlasv2";
            const string atlasBundle = "Assets/Game/Common/Res/Atlas/FormationCtrl";
            DungeonCollect.Synchronize();
            Assert.DoesNotThrow(ArenaUiBuilder.Validate, "Keep the complete source address registry, including common/formation-controls.");
            var package = AssetBundleCollectorSettingData.Setting.Packages.Single(entry => entry.PackageName == "Foundation");
            var common = package.Groups.Single(entry => entry.GroupName == "CommonFormation");
            string before = JsonUtility.ToJson(common);
            DungeonCollect.Synchronize();
            Assert.That(JsonUtility.ToJson(common), Is.EqualTo(before), "Synchronization must be idempotent.");
            var owner = common.Collectors.Single(item => item.CollectPath == atlasPath);
            Assert.That(owner.CollectorGUID, Is.EqualTo(AssetDatabase.AssetPathToGUID(atlasPath)));
            Assert.That(owner.CollectorType, Is.EqualTo(ECollectorType.MainAssetCollector));
            Assert.That(owner.AddressRuleName, Is.EqualTo(nameof(HomeArenaAddressRule)));
            Assert.That(owner.PackRuleName, Is.EqualTo(nameof(UiAtlasPackRule)));
            Assert.That(owner.UserData, Is.EqualTo(atlasBundle));

            var create = typeof(HotUpdateBuilder).GetMethod("CreateUiAtlasDependencies", BindingFlags.NonPublic | BindingFlags.Static);
            var group = (AssetBundleCollectorGroup)create.Invoke(null, null);
            var previous = package.Groups.SingleOrDefault(entry => entry.GroupName == group.GroupName);
            int index = previous == null ? -1 : package.Groups.IndexOf(previous);
            if (previous != null) package.Groups.RemoveAt(index);
            package.Groups.Add(group);
            try
            {
                var map = new TaskGetBuildMap().CreateBuildMap(false, new BuiltinBuildParameters
                {
                    BuildTarget = BuildTarget.StandaloneWindows64, PackageName = "Foundation",
                    BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                    BuildBundleType = (int)EBuildBundleType.AssetBundle, UseAssetDependencyDB = false
                });
                var assets = map.Collection.SelectMany(bundle => bundle.AllPackAssets).ToArray();
                Assert.That(assets.Count(asset => asset.AssetInfo.AssetPath == atlasPath), Is.EqualTo(1));
                var atlas = assets.Single(asset => asset.Address == "common/formation-controls");
                Assert.That(atlas.AssetInfo.AssetPath, Is.EqualTo(atlasPath));
                var members = group.Collectors.Where(item => item.UserData == atlasBundle && item.CollectPath != atlasPath).ToArray();
                Assert.That(members, Is.Not.Empty, "The addressed atlas still owns its actual sprite inputs.");
                foreach (var member in members)
                    Assert.That(assets.Single(asset => asset.AssetInfo.AssetPath == member.CollectPath).BundleName,
                        Is.EqualTo(atlas.BundleName), member.CollectPath);
            }
            finally { package.Groups.Remove(group); if (previous != null) package.Groups.Insert(index, previous); }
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
