using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEngine;
using YooAsset.Editor;

namespace AstralOath.Client.Tests
{
    public sealed class CollectorPathsTests
    {
        // These checks deliberately use the native AssetDatabase. The editor's
        // NameAssetDb path adapter would hide a stale serialized CollectPath.
        private static IEnumerable<(AssetBundleCollector Collector, string Group)> Collectors()
        {
            string[] settingsGuids = UnityEditor.AssetDatabase.FindAssets(
                "t:AssetBundleCollectorSetting", new[] { "Assets/Game" });
            Assert.That(settingsGuids, Is.Not.Empty, "A missing collector setting must not produce a vacuous pass.");
            foreach (string guid in settingsGuids)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                var setting = UnityEditor.AssetDatabase.LoadAssetAtPath<AssetBundleCollectorSetting>(path);
                Assert.That(setting, Is.Not.Null, path);
                foreach (var package in setting.Packages)
                foreach (var group in package.Groups)
                foreach (var collector in group.Collectors)
                    yield return (collector, group.GroupName);
            }
        }

        [Test]
        public void EverySerializedCollectorPathExistsAndMatchesItsRecordedGuid()
        {
            var errors = new List<string>();
            int scanned = 0;
            foreach (var entry in Collectors())
            {
                scanned++;
                var collector = entry.Collector;
                string label = entry.Group + ": " + collector.CollectPath;
                string pathGuid = UnityEditor.AssetDatabase.AssetPathToGUID(collector.CollectPath);
                string guidPath = UnityEditor.AssetDatabase.GUIDToAssetPath(collector.CollectorGUID);
                if (string.IsNullOrEmpty(pathGuid)) errors.Add(label + " has no native AssetDatabase GUID.");
                else if (pathGuid != collector.CollectorGUID) errors.Add(label + " resolves a different GUID: " + pathGuid);
                if (string.IsNullOrEmpty(guidPath)) errors.Add(label + " records an unknown CollectorGUID: " + collector.CollectorGUID);
                else if (guidPath != collector.CollectPath) errors.Add(label + " is stored at " + guidPath + " for the same GUID.");
            }
            Assert.That(scanned, Is.GreaterThan(0), "All real packages and groups must be inspected.");
            Assert.That(errors.Count, Is.Zero,
                "Inspected " + scanned + " serialized collectors; found " + errors.Count + " physical path/GUID errors.\n" +
                string.Join("\n", errors.Take(40)));
        }

        [Test]
        public void EveryConfiguredAddressRuleHasARealAssetStabilityCase()
        {
            Assert.That(Collectors().Where(item => item.Collector.CollectorType == ECollectorType.MainAssetCollector)
                .Select(item => item.Collector.AddressRuleName).Distinct(), Is.EquivalentTo(new[]
            {
                "FoundationDemoAddressRule", "HomeArenaAddressRule", "CharacterLabAddressRule", "EntryThemeAddressRule", "UiAudioClipAddress", "HeroUiCollect", "HelpImageRule", "BattleRosterRule"
            }), "A new rule needs an independent stable-address case, not just a successful path remap.");
        }

        [TestCase("f23d68a2300f5921a379d4f35facc33d", "HelpImageRule", "home/help-image/autoslayer_1_1_image")]
        [TestCase("029d186c6b349de4a9879e70f1bcc432", "BattleRosterRule", "battle/roster/c1001")]
        [TestCase("92600f9bb7e552ef9707afb242624ba4", "HeroUiCollect", "character/ui/sprite/92600f9bb7e552ef9707afb242624ba4")]
        [TestCase("752ddc5cce1848643b83c3a44848698c", "FoundationDemoAddressRule", "foundation/demo-config")]
        [TestCase("8efd66b481424c15a6ea69aa63578e02", "FoundationDemoAddressRule", "foundation/demo-localization")]
        [TestCase("251e24655c7c41e49b0865a0fa747c5b", "FoundationDemoAddressRule", "foundation/demo-resource")]
        [TestCase("4d72dda201daf3345b029b38c1162fb6", "FoundationDemoAddressRule", "foundation/foundation-window")]
        [TestCase("8be61fee165b3c9468a7cb70985ae04c", "HomeArenaAddressRule", "home/main")]
        [TestCase("158375bb9d3b6fb4893425b8fefb40d0", "HomeArenaAddressRule", "arena/directory")]
        [TestCase("684f618e281dfd248b9b24266083f63e", "HomeArenaAddressRule", "arena/zh-hans")]
        [TestCase("c0e9bd68f30f77b43a84e4c1337460f8", "CharacterLabAddressRule", "characterlab/catalog")]
        [TestCase("90f69058d6b85b84f8548feb572e594b", "CharacterLabAddressRule", "characterlab/localization")]
        [TestCase("688773227fb74ac45aef01a953e49b36", "CharacterLabAddressRule", "characterlab/character-lab-window")]
        [TestCase("67aa90a6c3aa4eb08a1fbac65845d0f6", "EntryThemeAddressRule", "entry/theme")]
        [TestCase("865153796f2f5ddaa7ff411f856af62f", "UiAudioClipAddress", "ui/audio/uiblocked")]
        public void CurrentPhysicalAssetsKeepTheirLiteralRuntimeAddresses(string assetGuid, string ruleName, string expected)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(assetGuid);
            Assert.That(path, Is.Not.Empty, "The test must address an actual imported asset: " + assetGuid);
            Assert.That(UnityEditor.AssetDatabase.AssetPathToGUID(path), Is.EqualTo(assetGuid));
            Assert.That(UnityEditor.AssetDatabase.LoadMainAssetAtPath(path), Is.Not.Null, path);
            var candidates = Collectors().Where(item => item.Collector.AddressRuleName == ruleName &&
                (item.Collector.CollectorGUID == assetGuid || UnityEditor.AssetDatabase.IsValidFolder(
                    UnityEditor.AssetDatabase.GUIDToAssetPath(item.Collector.CollectorGUID)) &&
                 path.StartsWith(UnityEditor.AssetDatabase.GUIDToAssetPath(item.Collector.CollectorGUID) + "/", StringComparison.Ordinal))).ToArray();
            Assert.That(candidates.Length, Is.EqualTo(1), "The physical asset must have one matching real collector: " + path);
            var entry = candidates[0];
            var data = new AddressRuleData(path, entry.Collector.CollectPath, entry.Group, entry.Collector.UserData);
            Assert.That(Rule(ruleName).GetAssetAddress(data), Is.EqualTo(expected), "A physical rename must not rename the runtime address.");
        }

        // 无参数，返回 void。直接读取 Unity 实际导入的编队挂件，检查角色地址、待机时间轴和资源引用。
        [Test]
        public void EachFormationPackHasOneAddressAndNoCombatGraphs()
        {
            var collector = Collectors().Single(row => row.Group == "FormationEffects").Collector;
            Assert.That(collector.PackRuleName, Is.EqualTo(nameof(PackSeparately)));
            var guids = UnityEditor.AssetDatabase.FindAssets("t:BattleHeroAssets", new[] { collector.CollectPath });
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (string guid in guids)
            {
                var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                var pack = UnityEditor.AssetDatabase.LoadAssetAtPath<BattleScene.BattleHeroAssets>(path);
                Assert.That(pack, Is.Not.Null, path);
                Assert.That(ids.Add(pack.heroId), Is.True, path);
                CurrentPhysicalAssetsKeepTheirLiteralRuntimeAddresses(guid, "BattleRosterRule", "battle/formation/" + pack.heroId);
                Assert.That(pack.graphs == null || pack.graphs.Length == 0, Is.True, path);
                Assert.That(pack.skillAssets[0].source, Does.EndWith(".timeline"), path);
                Assert.That(pack.skillAssets.Any(item => item.source.EndsWith(".cfx", StringComparison.Ordinal)), Is.True, path);
                foreach (var item in pack.skillAssets)
                {
                    Assert.That(item.document || item.texture, Is.True, path + " " + item.source);
                    if (item.source.EndsWith(".scsp", StringComparison.Ordinal))
                        Assert.That(item.atlas && item.pages.Length > 0 && item.pages.All(page => page), Is.True, item.source);
                }
            }
            Assert.That(ids, Does.Contain("c2050").And.Contain("c1076"));
        }

        private static IAddressRule Rule(string name)
        {
            switch (name)
            {
                case "FoundationDemoAddressRule": return new FoundationDemoAddressRule();
                case "HomeArenaAddressRule": return new HomeArenaAddressRule();
                case "CharacterLabAddressRule": return new CharacterLabAddressRule();
                case "EntryThemeAddressRule": return new EntryThemeAddressRule();
                case "HeroUiCollect": return new HeroUiCollect();
                case "HelpImageRule": return new HelpImageRule();
                case "BattleRosterRule": return new BattleRosterRule();
                case "UiAudioClipAddress": return new UiAudioClipAddress();
                default: throw new ArgumentOutOfRangeException(nameof(name), name, "Uncovered address rule.");
            }
        }
    }
}
