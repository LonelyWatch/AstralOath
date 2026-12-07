using AstralOath.Client.Common;
using AstralOath.Client.FoundationDemo;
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
            var background = map.Require<RawImage>("background");
            Assert.That(background.raycastTarget, Is.False);
            AssertStretch(root);
            AssertStretch(background.rectTransform);
            AssertStretch((RectTransform)map.Require<GameButton>("continue").transform);
            var arrow = map.Require<Image>("arrow");
            Assert.That(arrow.sprite, Is.EqualTo(AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/Management/CmIconEtcarrow.png")));
            Assert.That(arrow.raycastTarget, Is.False);
            Assert.That(arrow.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(-4.5f, 45)));
            var energy = map.Require<GameText>("energy").rectTransform;
            Assert.That(energy.anchorMin, Is.EqualTo(new Vector2(.5f, 0)));
            Assert.That(energy.anchorMax, Is.EqualTo(energy.anchorMin));
            Assert.That(energy.anchoredPosition.y, Is.GreaterThan(map.Require<GameText>("continueLabel").rectTransform.anchoredPosition.y));
        }

        [Test]
        public void UsesTheOriginalRankSkeletonDigitsAndParticleAssets()
        {
            var art = AssetDatabase.LoadAssetAtPath<RankUpArt>("Assets/Game/Modules/FoundationDemo/Res/RankUp/RankUpArt.asset");
            Assert.That(art, Is.Not.Null);
            Assert.That(art.backdrop.width, Is.EqualTo(128));
            Assert.That(art.emblemPage.height, Is.EqualTo(1332));
            Assert.That(art.emblemAtlas.text, Does.Contain("new_rankup.sct"));
            Assert.That(art.emblemRig.text, Does.Contain("\"intro\"").And.Contain("\"loop\"").And.Contain("\"multiply\""));
            Assert.That(art.digitAtlas.text, Does.Contain("new_rankup_number.sct"));
            Assert.That(art.digitPage.width, Is.EqualTo(274));
            Assert.That(art.particles.text, Does.Contain("particle/pati_01.sct"));
            Assert.That(art.particlePage, Is.Not.Null);
            Assert.That(art.backdropShader, Is.Not.Null);
            Assert.That(art.cue.samples, Is.EqualTo(105666));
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
