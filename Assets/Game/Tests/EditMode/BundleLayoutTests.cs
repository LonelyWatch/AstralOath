using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEditor;
using YooAsset;
using YooAsset.Editor;

namespace AstralOath.Client.Tests
{
    public sealed class BundleLayoutTests
    {
        // relative 为相对角色路径，返回 Foundation 收集器给出的最终包名。
        private static string Part(string relative)
        {
            const string root = "Assets/Game/Modules/CharacterPresentation/Res/Characters";
            return new HeroPartPackRule().GetPackRuleResult(new PackRuleData(root + "/" + relative, root,
                "BattleCharacterDependencies", "")).GetBundleName("Foundation", false);
        }

        // 单独调整技能、相机、动作图不应让特写图集、技能贴图和角色模型同时更新。无参数和返回值。
        [Test]
        public void SkillEditsLeaveCutFramesAndTexturesAlone()
        {
            string script = Part("C2003/Configs/Stagept/CRoseMSkill01Graph.json");
            string effect = Part("C2003/Textures/Effect/RoseMSkill03.png");
            string cut = Part("C2003/Effects/Cut/Fhd/Frames/Frame010.png");
            string actor = Part("C2003/Textures/Model/Model.png");
            string portrait = Part("C2003/Animations/Portrait/Idle.json");
            Assert.That(new[] {script, effect, cut, actor, portrait}.Distinct().Count(), Is.EqualTo(5));
            Assert.That(Part("C2003/Animations/Camera/RoseMSkill03CmSpine.json"), Is.EqualTo(script));
            Assert.That(Part("C2003/Effects/Effect/Particle.json"), Is.EqualTo(script));
            Assert.That(Part("C1001/Configs/Stagept/CRasSkill01Graph.json"), Is.Not.EqualTo(script));
            Assert.That(Part("C2003/Effects/Cut/Fhd/SkC20033Cutin.json"), Is.EqualTo(script));
        }

        // 无参数和返回值。实际创建 Foundation 的原生分包图，校验公共依赖归属、地址及临时收集器回滚。
        [Test]
        public void FoundationKeepsPublicAddressesAndOwnsSharedInputsOnce()
        {
            var settings = AssetBundleCollectorSettingData.Setting;
            var package = settings.Packages.Single(x => x.PackageName == "Foundation");
            var method = typeof(HotUpdateBuilder).Assembly.GetType("AstralOath.Editor.BundleLayout")?
                .GetMethod("Apply", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, "Missing production bundle layout");
            var snapshot = EditorJsonUtility.ToJson(settings);
            var addresses = Addresses();
            using ((IDisposable)method.Invoke(null, new object[] {package}))
            {
                CollectionAssert.AreEqual(addresses, Addresses(), "Public loader addresses changed");
                var builds = new TaskGetBuildMap().CreateBuildMap(false, new BuiltinBuildParameters
                {
                    BuildTarget = BuildTarget.StandaloneWindows64, PackageName = "Foundation",
                    BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                    BuildBundleType = (int)EBuildBundleType.AssetBundle, EnableSharePackRule = false,
                    SingleReferencedPackAlone = true
                }).GetPipelineBuilds(false);
                var owners = builds.SelectMany(b => b.assetNames.Select(p => (p, b.assetBundleName)))
                    .ToDictionary(x => x.p, x => x.assetBundleName, StringComparer.Ordinal);
                string Owner(string end) => owners.Single(x => x.Key.EndsWith("/" + end, StringComparison.Ordinal)).Value;
                Assert.That(Owner("Common/Res/Fonts/EpicSeven.ttf"), Is.EqualTo(Owner("ThirdParty/Fonts/NotoSansSC.ttf")));
                Assert.That(Owner("HomeHeroArt.asset"), Is.Not.EqualTo(Owner("ArtifactArtCatalog.asset")));
                Assert.That(Owner("HeroInventory.prefab"), Is.Not.EqualTo(Owner("HomeWindow.prefab")));
                Assert.That(Owner("BattleCatalog.json"), Is.Not.EqualTo(Owner("SummonStage.asset")));
                Assert.That(Owner("BattleCatalog.json"), Is.Not.EqualTo(Owner("BattleScene.unity")));
                Assert.That(Owner("CRoseMSkill01Graph.json"), Is.Not.EqualTo(Owner("RoseMSkill03.png")));
                Assert.That(Owner("MailWindow.prefab"), Is.Not.EqualTo(Owner("MailEntry.prefab")));
                Assert.That(Owner("SkelDSkill01.json"), Is.Not.EqualTo(Owner("MonsterArtIndex.asset")));
                Assert.That(Owner("Voc1AudioJaBank.bytes"), Is.Not.EqualTo(Owner("Voc2AudioJaBank.bytes")));
                Assert.That(Owner("Sfx1Bank.bytes"), Is.Not.EqualTo(Owner("MasterBank.bytes")));
                Assert.That(builds.Length, Is.LessThan(3300), "Reserve space for signed transport entries");
            }
            Assert.That(EditorJsonUtility.ToJson(settings), Is.EqualTo(snapshot));

            string[] Addresses() => settings.BeginCollect("Foundation", true, false).CollectAssets
                .Where(x => !string.IsNullOrEmpty(x.Address)).Select(x => x.Address + "|" + x.AssetInfo.AssetPath)
                .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        }
    }
}
