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
                "inbattle_hud_0 n_soul has the source slot indicators, not an amount/capacity caption.");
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
            Assert.That(fill.anchoredPosition.x,Is.EqualTo((490f+194.008f)*1.5f).Within(.002f));
            Assert.That(fill.anchoredPosition.y,Is.EqualTo(25.119f*1.5f).Within(.002f));
            Assert.That(fill.sizeDelta,Is.EqualTo(new Vector2(350,10)*1.5f));
        }

        [Test]
        public void SoulGaugeBackingUsesTheSameSourceVersionAsTheRestoredRing()
        {
            var soul=Hud().Require<Image>("soulFill").transform.parent;
            var ornament=soul.Find(NodeLabel.Path("Ornament")).GetComponent<Image>();
            Assert.That(AssetDatabase.GetAssetPath(ornament.sprite),Is.EqualTo(
                "Assets/Game/Modules/BattleScene/Res/Textures/Hud/General/GameHudSoulbg1386D.png"),
                "This recording and the restored gold circle use inbattle_hud_0, not the older underscore-backed variant.");
            Assert.That(ornament.rectTransform.anchoredPosition.x,Is.EqualTo((490f+236.911f)*1.5f).Within(.002f));
            Assert.That(ornament.rectTransform.anchoredPosition.y,Is.EqualTo(55.381f*1.5f).Within(.002f));
            var track=soul.Find(NodeLabel.Path("Track")).GetComponent<Image>().rectTransform;
            Assert.That(track.anchoredPosition.x,Is.EqualTo((490f+208.605f)*1.5f).Within(.002f));
            Assert.That(track.anchoredPosition.y,Is.EqualTo(29.088f*1.5f).Within(.002f));
        }
    }
}
