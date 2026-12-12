using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class BattleHudDetailTests
    {
        const string Path="Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab";
        static BindingMap Hud()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.That(prefab,Is.Not.Null);
            return prefab.GetComponent<BindingMap>();
        }

        [Test]
        public void OriginalSoulGaugeDoesNotDisplayAnInventedNumericCounter()
        {
            var count=Hud().Require<GameText>("soulCount");
            Assert.That(count,Is.Not.Null,"Keep the existing view contract and runtime count updates.");
            Assert.That(count.gameObject.activeSelf,Is.False,
                "inbattle_hud n_soul has the source slot indicators, not an amount/capacity caption.");
        }

        [Test]
        public void AutomaticBattleIconIncludesItsSeparateSourceLetter()
        {
            var button=Hud().Require<GameButton>("auto");
            var child=button.transform.Find(NodeLabel.Path("AutoLabel"));
            Assert.That(child,Is.Not.Null,
                "inbattle_topbar n_top_auto/A is a separate Text. The original arrow PNG contains no A.");
            var label=child.GetComponent<GameText>();
            Assert.That(label,Is.Not.Null);
            Assert.That(label.text,Is.EqualTo("A"));
            Assert.That(label.gameObject.activeSelf&&label.enabled,Is.True);
            Assert.That(label.raycastTarget,Is.False);
            Assert.That(label.alignment,Is.EqualTo(TextAlignmentOptions.Center));
            Assert.That(label.font,Is.SameAs(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/Game/Modules/BattleScene/Res/Fonts/BattleAutoLabel.asset")),"Use the original Dinmed letter, not the Chinese caption font.");
            Assert.That(label.fontSize,Is.EqualTo(24f*.68f*1.5f).Within(.002f));
            Assert.That(label.rectTransform.anchoredPosition,Is.EqualTo(Vector2.zero));
            Assert.That(label.rectTransform.sizeDelta.x,Is.EqualTo(19f*.68f*1.5f).Within(.002f));
            Assert.That(label.rectTransform.sizeDelta.y,Is.EqualTo(31f*.68f*1.5f).Within(.002f));
        }

        [Test]
        public void SoulGaugeFillUsesTheRecordedHudSourceGeometry()
        {
            var fill=Hud().Require<Image>("soulFill").rectTransform;
            Assert.That(fill.anchoredPosition - Vector2.Scale(fill.pivot, fill.sizeDelta),
                Is.EqualTo(new Vector2(490+18,20)*1.5f), "Source loading bar starts at the lower left of the rail.");
            Assert.That(fill.sizeDelta,Is.EqualTo(new Vector2(368,23)*1.5f));
            var image=fill.GetComponent<Image>();
            Assert.That(image.type,Is.EqualTo(Image.Type.Filled));
            Assert.That(image.fillMethod,Is.EqualTo(Image.FillMethod.Horizontal));
            Assert.That(image.fillOrigin,Is.EqualTo((int)Image.OriginHorizontal.Left));
        }

        [Test]
        public void SoulGaugeBackingUsesTheSameSourceVersionAsTheRestoredRing()
        {
            var soul=Hud().Require<Image>("soulFill").transform.parent;
            var ornament=soul.Find(NodeLabel.Path("Ornament")).GetComponent<Image>();
            Assert.That(AssetDatabase.GetAssetPath(ornament.sprite),Is.EqualTo(
                "Assets/Game/Modules/BattleScene/Res/Textures/Hud/General/GameHudSoulbg1.png"),
                "The segmented ring uses inbattle_hud.csb sbg1 (_game_hud_soulbg1).");
            Assert.That(ornament.color.a,Is.EqualTo(153f/255f).Within(.001f));
            Assert.That(ornament.rectTransform.anchoredPosition.x,Is.EqualTo((490f+238.911f)*1.5f).Within(.002f));
            Assert.That(ornament.rectTransform.anchoredPosition.y,Is.EqualTo(56.381f*1.5f).Within(.002f));
            var track=soul.Find(NodeLabel.Path("Track")).GetComponent<Image>().rectTransform;
            Assert.That(track.anchoredPosition,Is.EqualTo(new Vector2(490+213,29)*1.5f));
        }
    }
}
