using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class FrenzyStyleTests
    {
        static BindingMap Map()
        {
            var prefab = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab");
            Assert.That(prefab, Is.Not.Null); return prefab.GetComponent<BindingMap>();
        }
        [Test]
        public void NativeRightAnchoredNextTitleAlsoAlignsItsLocalizedTextToTheRight()
            => Assert.That(Map().Require<GameText>("nextTitle").alignment, Is.EqualTo(TextAlignmentOptions.MidlineRight), "Fixed TMP label width cannot stand in for Cocos auto-sized right-anchored text.");

        [Test]
        public void GammaAuthoredFaintRulesAndArrowsReuseTheExistingSharedSourceMaterial()
        {
            var map = Map();
            var material = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/SourceOverlay.mat");
            Assert.That(material, Is.Not.Null);
            foreach (string role in new[] { "TitleRule", "FooterRule", "ArrowAttack", "ArrowEffectiveness", "ArrowHealth", "ArrowHealing", "ArrowBarrier" })
            {
                var image = map.Require<RectTransform>("panel").Find(role).GetComponent<Image>();
                Assert.That(image.material, Is.SameAs(material), role + ": preserve native gamma coverage without changing the shared shader or inventing alpha tints.");
            }
        }
    }
}
