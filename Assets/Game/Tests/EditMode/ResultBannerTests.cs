using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class ResultBannerTests
    {
        public const string OriginalPath="Assets/Game/Common/Res/RewardNotice/RewardBanner.png";

        public static Image Surface(string page)
        {
            if(page=="Pop")return Map("Assets/Game/Common/Res/Prefab/RewardNotice.prefab").Require<Image>("banner");
            if(page=="Mail")return Map("Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab")
                .Require<RectTransform>("rewardItems").parent.GetComponent<Image>();
            var growth=Map("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab").Require<BindingMap>("growth");
            return growth.Require<GameObject>("result").transform.Find(NodeLabel.Path("Result strip")).GetComponent<Image>();
        }

        static BindingMap Map(string path)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab,Is.Not.Null,path);return prefab.GetComponent<BindingMap>();
        }

        [TestCase("Pop"),TestCase("Mail"),TestCase("Growth")]
        public void AllResultEntriesShareTheOriginalSpriteAndSourceComposition(string page)
        {
            var image=Surface(page);
            Assert.That(image.sprite,Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(OriginalPath)),
                page+" must refer to the same original resource GUID, rather than its own duplicate copy.");
            Assert.That(image.type,Is.EqualTo(Image.Type.Sliced));
            Assert.That(image.sprite.border,Is.EqualTo(new Vector4(0,30,0,30)));
            Assert.That(image.pixelsPerUnitMultiplier,Is.EqualTo(2f/3f).Within(.0001f));
            Assert.That(image.material.shader.name,Is.EqualTo("AstralOath/UI/SourceOverlay"));
            Assert.That(AssetDatabase.GetAssetPath(image.material),Is.EqualTo("Assets/Game/Common/Res/Materials/ResultBanner.mat"));
            Assert.That(image.material.GetFloat("_GammaPremulFilter"),Is.EqualTo(1));
            Assert.That(image.material.IsKeywordEnabled("RESULT_BANNER_GAMMA_FILTER"),Is.True);
            Assert.That((Color32)image.color,Is.EqualTo(new Color32(255,255,255,255)));
            if(page=="Mail")
            {
                Assert.That(image.rectTransform.anchorMin.y,Is.EqualTo(127f/720f).Within(.0001f));
                Assert.That(image.rectTransform.anchorMax.y,Is.EqualTo(601f/720f).Within(.0001f));
            }
        }

        [Test]
        public void GrowthResultDoesNotStackAnOpaqueUnderlayOrDarkRectanglesOverTheOriginalRules()
        {
            var growth=Map("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab").Require<BindingMap>("growth");
            var result=growth.Require<GameObject>("result").transform;
            Assert.That(result.Find(NodeLabel.Path("Midnight underlay")),Is.Null,
                "The source banner is alpha230 and must retain the actual page beneath it.");
            var strip=Surface("Growth").transform;
            Assert.That(strip.Find(NodeLabel.Path("Upper rim tone")),Is.Null);
            Assert.That(strip.Find(NodeLabel.Path("Lower rim tone")),Is.Null);
        }

        [Test]
        public void GrowthRetainsTheSource242OpacityLayerOnlyInsideThe473UnitClip()
        {
            var outer=Surface("Growth");
            var inset=outer.transform.Find(NodeLabel.Path("SourceInset"));
            Assert.That(inset,Is.Not.Null,"dlg_promote_levelup has a second original PNG inside clipping_deco, not a flat substitute.");
            Assert.That(inset.GetComponent<RectMask2D>(),Is.Not.Null);
            var clip=(RectTransform)inset;
            Assert.That(clip.anchorMin.y,Is.EqualTo(9f/491f).Within(.0001f));
            Assert.That(clip.anchorMax.y,Is.EqualTo(482f/491f).Within(.0001f));
            var image=inset.Find(NodeLabel.Path("InsetBanner")).GetComponent<Image>();
            Assert.That(image.sprite,Is.SameAs(outer.sprite));
            Assert.That(((Color32)image.color).a,Is.EqualTo(242));
            Assert.That(image.material,Is.SameAs(outer.material));
        }

        [Test]
        public void LevelResultUsesTheOriginalBitmapNumeralsAtBothSourcePositions()
        {
            var growth=Map("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab").Require<BindingMap>("growth");
            foreach(var entry in new[]{("resultLevelBefore",650f),("resultLevelAfter",746f)})
            {
                var number=growth.Require<GameText>(entry.Item1);
                Assert.That(AssetDatabase.GetAssetPath(number.font),Is.EqualTo("Assets/Game/Common/Res/Fonts/HeroLevelDigits.asset"));
                Assert.That(number.fontStyle,Is.EqualTo(TMPro.FontStyles.Normal));
                Assert.That(number.fontSize,Is.EqualTo(36));
                Assert.That(number.characterSpacing,Is.EqualTo(10),
                    "The source19px pitch needs3px beyond the bitmap font16px advance, or10% at pointSize30.");
                Assert.That(number.rectTransform.anchorMin.x,Is.EqualTo((entry.Item2+43*.8f)/1280f).Within(.00001f));
                Assert.That(number.rectTransform.anchorMax.y,Is.EqualTo(1-296.5f/720f).Within(.00001f));
                var prefix=number.transform.parent.Find(NodeLabel.Path(entry.Item1+"Tag")).GetComponent<Image>();
                Assert.That(SourceAssetKey.Of(prefix.sprite),Is.EqualTo("hero_lv_artiskill"));
                Assert.That(prefix.rectTransform.anchorMin.x,Is.EqualTo(entry.Item2/1280f).Within(.00001f));
            }
            Assert.That(growth.Require<GameObject>("resultLevelArt").activeSelf,Is.False);
        }

        [Test]
        public void PopTextSizesAndCloseInkMatchTheOriginalFriendCalculateFields()
        {
            var map=Map("Assets/Game/Common/Res/Prefab/RewardNotice.prefab");
            Assert.That(map.Require<GameText>("title").fontSize,Is.EqualTo(50*.62f*1.5f).Within(.01f));
            Assert.That(map.Require<GameText>("message").fontSize,Is.EqualTo(24*.83f*1.5f).Within(.01f));
            var close=map.Require<GameText>("closeLabel");
            Assert.That(close.fontSize,Is.EqualTo(24*.84f*1.5f).Within(.01f));
            Assert.That((Color32)close.color,Is.EqualTo(new Color32(255,255,255,102)));
            var arrow=Surface("Pop").transform.Find(NodeLabel.Path("CloseArrow")).GetComponent<Image>();
            Assert.That((Color32)arrow.color,Is.EqualTo(new Color32(255,255,255,102)));
            Assert.That(arrow.material.shader.name,Is.EqualTo("UI/Default"));
        }
    }
}
