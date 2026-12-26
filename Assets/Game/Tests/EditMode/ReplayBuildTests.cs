using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEditor;
using YooAsset;
using YooAsset.Editor;

namespace AstralOath.Client.Tests
{
    public sealed class ReplayBuildTests
    {
        // 验证回放采用规则指纹且收据不再要求第二套资源。无参数、无返回值。
        [Test]
        public void FoundationReceiptPinsBattleRulesWithoutSecondPackage()
        {
            var receipt = typeof(HotUpdateBuilder).GetNestedType("PackageReceipt", BindingFlags.NonPublic);
            Assert.That(receipt, Is.Not.Null);
            Assert.That(receipt.GetField("replayPackageDirectory"), Is.Null);
            Assert.That(receipt.GetField("replayFingerprint")?.FieldType, Is.EqualTo(typeof(string)));
            string fingerprint = ReplayInputs.Fingerprint(Directory.GetCurrentDirectory());
            Assert.That(ReplayInputs.ArchiveId(fingerprint), Does.Match("^[0-9a-f]{32}$"));
            Assert.That(ReplayInputs.ArchiveId(ReplayInputs.R82), Is.EqualTo("ad1c952dbda14c01b906a3b85c762a3c"));
        }

        // 使用真实 Foundation 收集与原生分包图检查回放地址和逐角色分包。无参数、无返回值。
        [Test]
        public void FoundationOwnsReplayControlsAndSeparateBattleRosterBundles()
        {
            var settings = AssetBundleCollectorSettingData.Setting;
            Assert.That(settings.Packages.Any(p => p.PackageName == "ReplayArchive"), Is.False);
            var foundation = settings.Packages.Single(p => p.PackageName == "Foundation");
            AssetBundleCollectorGroup dependency = null;
            try
            {
                if (!foundation.Groups.Any(g => g.GroupName == "BattleCharacterDependencies"))
                {
                    var method = typeof(HotUpdateBuilder).GetMethod("CreateBattleCharacterDependencies",
                        BindingFlags.Static | BindingFlags.NonPublic);
                    Assert.That(method, Is.Not.Null);
                    dependency = (AssetBundleCollectorGroup)method.Invoke(null, null);
                    foundation.Groups.Add(dependency);
                }
                var source = settings.BeginCollect("Foundation", true, false).CollectAssets;
                foreach (string address in new[] { "battle/online-scene", "battle/online-transition", "battle/replay-bar",
                    "battle/roster/index", "battle/roster/shared", "common/source-text-variants" })
                    Assert.That(source.Count(a => a.Address == address), Is.EqualTo(1), address);
                var roster = source.Where(a => a.Address != null && a.Address.StartsWith("battle/roster/", StringComparison.Ordinal)
                    && a.Address != "battle/roster/index").ToArray();
                Assert.That(roster.Length, Is.GreaterThan(1));
                Assert.That(roster.Select(a => a.BundleName).Distinct().Count(), Is.EqualTo(roster.Length));

                var parameters = new BuiltinBuildParameters
                {
                    BuildTarget = BuildTarget.StandaloneWindows64,
                    PackageName = "Foundation",
                    BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                    BuildBundleType = (int)EBuildBundleType.AssetBundle,
                    EnableSharePackRule = false,
                    SingleReferencedPackAlone = true
                };
                var native = new TaskGetBuildMap().CreateBuildMap(false, parameters).GetPipelineBuilds(false);
                var rosterPaths = new HashSet<string>(roster.Select(a => a.AssetInfo.AssetPath), StringComparer.Ordinal);
                foreach (var hero in roster)
                {
                    var bundle = native.Single(b => b.assetBundleName == hero.BundleName);
                    Assert.That(bundle.assetNames, Does.Contain(hero.AssetInfo.AssetPath));
                    Assert.That(bundle.assetNames.Count(rosterPaths.Contains), Is.EqualTo(1));
                }
            }
            finally
            {
                if (dependency != null) foundation.Groups.Remove(dependency);
            }
        }
    }
}
