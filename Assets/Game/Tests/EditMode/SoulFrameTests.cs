using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class SoulFrameTests
    {
        [Test]
        public void ExistingBattleHudContainsTheOriginalEmptyGuardianRing()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab");
            Assert.That(source, Is.Not.Null);
            var map = source.GetComponent<BindingMap>();
            var soul = map.Require<Image>("soulFill").transform.parent;
            var node = soul.Find(NodeLabel.Path("SoulFrame"));
            Assert.That(node, Is.Not.Null,
                "The recorded inbattle_hud n_sinsu four-segment circle remains visible even when no guardian is equipped.");
            var image = node.GetComponent<Image>();
            Assert.That(image, Is.Not.Null);
            Assert.That(image.enabled && image.gameObject.activeSelf, Is.True);
            Assert.That(image.raycastTarget, Is.False, "An unavailable guardian decoration cannot steal battle input.");
            Assert.That(image.sprite, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(image.sprite), Is.EqualTo(
                "Assets/Game/Modules/BattleScene/Res/Textures/Hud/General/HeroSFrameAlly.png"));
            Assert.That(image.rectTransform.anchoredPosition.x, Is.EqualTo((490f + 415.611f + .781f * 1.2f) * 1.5f).Within(.002f));
            Assert.That(image.rectTransform.anchoredPosition.y, Is.EqualTo((53.706f + 1.2f) * 1.5f).Within(.002f));
            Assert.That(image.rectTransform.sizeDelta.x, Is.EqualTo(126f * .68f * 1.2f * 1.5f).Within(.002f));
            Assert.That(image.rectTransform.sizeDelta.y, Is.EqualTo(126f * .68f * 1.2f * 1.5f).Within(.002f));
        }
    }
}
