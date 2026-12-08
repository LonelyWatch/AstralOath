using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class TowerRankTests
    {
        [TestCase("playerRank", "playerRankPrefix", TextAlignmentOptions.MidlineLeft)]
        [TestCase("opponentRank", "opponentRankPrefix", TextAlignmentOptions.MidlineRight)]
        public void FormationRankReusesTheProfileArtworkInsideItsExistingLayoutRole(
            string role, string prefixKey, TextAlignmentOptions alignment)
        {
            var tower = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab");
            var ui = tower.GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>();
            var profile = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab")
                .GetComponent<BindingMap>();
            var value = ui.Require<GameText>(role);
            var expected = profile.Require<GameText>("rank");
            Assert.That(value.font, Is.SameAs(expected.font));
            Assert.That(value.fontSharedMaterial, Is.SameAs(expected.fontSharedMaterial));
            Assert.That(value.fontStyle, Is.EqualTo(FontStyles.Normal));
            Assert.That(value.fontSize, Is.EqualTo(expected.fontSize));
            Assert.That(value.color, Is.EqualTo(Color.white));
            Assert.That(value.richText, Is.False);
            Assert.That(value.enableAutoSizing, Is.False);
            Assert.That(value.enableWordWrapping, Is.False);
            Assert.That(value.alignment, Is.EqualTo(alignment));
            var prefix = ui.Require<Image>(prefixKey);
            Assert.That(prefix.transform.parent, Is.SameAs(value.transform));
            Assert.That(prefix.sprite, Is.SameAs(profile.Require<Image>("rankPrefix").sprite));
            Assert.That(prefix.raycastTarget, Is.False);
            Assert.That(prefix.rectTransform.sizeDelta, Is.EqualTo(new Vector2(94.5f, 33.75f)));
        }
    }
}
