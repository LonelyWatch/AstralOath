using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class RankUpTests
    {
        private const string Prefab = "Assets/Game/Modules/FoundationDemo/Res/Prefab/RankUp.prefab";

        [Test]
        public void AccountRankUsesASeparateFullscreenView()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            Assert.That(prefab, Is.Not.Null, "The existing FeatureNotice is a banner; Rank up needs its own full-screen view.");
            var map = prefab.GetComponent<BindingMap>();
            var root = (RectTransform)prefab.transform;
            var background = map.Require<Image>("background");
            Assert.That(background.color.a, Is.EqualTo(1));
            AssertStretch(root);
            AssertStretch(background.rectTransform);
            AssertStretch((RectTransform)map.Require<GameButton>("continue").transform);
            var gradient = map.Require<Image>("gradient");
            AssertStretch(gradient.rectTransform);
            Assert.That(gradient.sprite, Is.EqualTo(AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Game/Common/Res/Textures/FeatureNotice/RenewPopupBg2.png")));
            Assert.That(gradient.raycastTarget, Is.False);
            var emblem = map.Require<Image>("emblem");
            Assert.That(emblem.sprite, Is.EqualTo(AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/UpgradeStar.png")));
            Assert.That(emblem.preserveAspect, Is.True);
            Assert.That(emblem.raycastTarget, Is.False);
            var rank = map.Require<GameText>("rank");
            Assert.That(rank.rectTransform.anchorMin, Is.EqualTo(new Vector2(.5f, .5f)));
            Assert.That(rank.rectTransform.anchorMax, Is.EqualTo(rank.rectTransform.anchorMin));
            Assert.That(rank.rectTransform.anchoredPosition, Is.EqualTo(emblem.rectTransform.anchoredPosition));
            var energy = map.Require<GameText>("energy").rectTransform;
            Assert.That(energy.anchorMin, Is.EqualTo(new Vector2(.5f, 0)));
            Assert.That(energy.anchorMax, Is.EqualTo(energy.anchorMin));
            Assert.That(energy.anchoredPosition.y, Is.GreaterThan(map.Require<GameText>("continueLabel").rectTransform.anchoredPosition.y));
        }

        private static void AssertStretch(RectTransform rect)
        {
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(rect.offsetMin, Is.EqualTo(Vector2.zero));
            Assert.That(rect.offsetMax, Is.EqualTo(Vector2.zero));
        }
    }
}
