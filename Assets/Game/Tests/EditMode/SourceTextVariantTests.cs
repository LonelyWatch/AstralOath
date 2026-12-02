using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Linq;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using YooAsset.Editor;

namespace AstralOath.Client.Tests
{
    public sealed class SourceTextVariantTests
    {
        [TestCase(false,false),TestCase(true,false),TestCase(false,true),TestCase(true,true)]
        public void ResultBannerAndDefaultOverlayKeepEveryUiClipCombination(bool rectangle,bool alpha)
        {
            const string common="Assets/Game/Common/Res/";
            var variants=AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(common+"Materials/SourceTextVariants.shadervariants");
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(common+"Materials/SourceOverlay.shader");
            Assert.That(variants,Is.Not.Null);Assert.That(shader,Is.Not.Null);
            var clipping=new[]{rectangle?"UNITY_UI_CLIP_RECT":null,alpha?"UNITY_UI_ALPHACLIP":null}.Where(value=>value!=null).ToArray();
            foreach(var keywords in new[]{clipping,clipping.Concat(new[]{"RESULT_BANNER_GAMMA_FILTER"}).ToArray()})
                Assert.That(variants.Contains(new ShaderVariantCollection.ShaderVariant(shader,PassType.Normal,keywords)),Is.True,
                    "Explicitly retain both default and original-gamma banner variants: "+string.Join(" ",keywords));
        }

        [Test]
        public void SourceCaptionsAndBitmapNumbersExplicitlyCollectTheirUiVariants()
        {
            const string common = "Assets/Game/Common/Res/";
            const string variantsPath = common + "Materials/SourceTextVariants.shadervariants";
            var variants = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(variantsPath);
            Assert.That(variants, Is.Not.Null);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/TextMesh Pro/Shaders/TMP_SDF-Mobile.shader");
            Assert.That(variants.shaderCount, Is.EqualTo(3));
            Assert.That(variants.variantCount, Is.EqualTo(16));
            foreach (var keywords in new[]
            {
                new[] { "OUTLINE_ON" },
                new[] { "OUTLINE_ON", "UNITY_UI_CLIP_RECT" },
                new[] { "OUTLINE_ON", "UNITY_UI_ALPHACLIP" },
                new[] { "OUTLINE_ON", "UNITY_UI_CLIP_RECT", "UNITY_UI_ALPHACLIP" }
            })
                Assert.That(variants.Contains(new ShaderVariantCollection.ShaderVariant(
                    shader, PassType.Normal, keywords)), Is.True, string.Join(" ", keywords));

            var bitmap = AssetDatabase.LoadAssetAtPath<Shader>(common + "Materials/SourceBitmapNumber.shader");
            Assert.That(bitmap, Is.Not.Null);
            foreach (var keywords in new[]
            {
                new string[0], new[] { "UNITY_UI_CLIP_RECT" },
                new[] { "UNITY_UI_ALPHACLIP" },
                new[] { "UNITY_UI_CLIP_RECT", "UNITY_UI_ALPHACLIP" }
            })
                Assert.That(variants.Contains(new ShaderVariantCollection.ShaderVariant(
                    bitmap, PassType.Normal, keywords)), Is.True, "Bitmap " + string.Join(" ", keywords));

            var settings = AssetDatabase.LoadAssetAtPath<AssetBundleCollectorSetting>(
                "Assets/Game/Modules/FoundationDemo/AssetBundleCollectorSetting.asset");
            Assert.That(settings, Is.Not.Null);
            var package = settings.Packages.Single(entry => entry.PackageName == "Foundation");
            var group = package.Groups.Single(entry => entry.GroupName == "HomeArena");
            var collector = group.Collectors.Single(entry => entry.CollectPath == variantsPath);
            Assert.That(collector.CollectorType, Is.EqualTo(ECollectorType.MainAssetCollector));
            Assert.That(collector.PackRuleName, Is.EqualTo(nameof(PackShaderVariants)));
            Assert.That(collector.AddressRuleName, Is.EqualTo(nameof(HomeArenaAddressRule)));
            var address = new HomeArenaAddressRule().GetAssetAddress(new AddressRuleData(
                variantsPath, collector.CollectPath, group.GroupName, collector.UserData));
            Assert.That(address, Is.EqualTo("common/source-text-variants"));
        }
    }
}
