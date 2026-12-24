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
        // 校验段位进度底槽、填充和文字层级。无参数。返回 void，样式失效时断言失败。
        [Test]
        public void RankMeterKeepsTheShadowedTotalAboveTheSquareTrack()
        {
            var page = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab")
                .GetComponent<BindingMap>();
            var fill = page.Require<Image>("rankProgress");
            var track = fill.transform.parent.GetComponent<Image>();
            Assert.That(track.sprite.name, Is.EqualTo("SliderTrack"));
            Assert.That(track.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(fill.sprite.name, Is.EqualTo("SliderProgress"));
            Assert.That(fill.type, Is.EqualTo(Image.Type.Filled));
            Assert.That(fill.fillMethod, Is.EqualTo(Image.FillMethod.Horizontal));
            Assert.That(track.raycastTarget || fill.raycastTarget, Is.False);
            var label = page.Require<GameText>("progress");
            var rank = page.Require<GameText>("rank");
            Assert.That(track.transform.parent, Is.SameAs(rank.transform));
            Assert.That(rank.transform.GetSiblingIndex(), Is.LessThan(label.transform.GetSiblingIndex()));
            Assert.That(label.fontSharedMaterial.IsKeywordEnabled("UNDERLAY_ON"), Is.True);
            Assert.That(rank.fontSharedMaterial.IsKeywordEnabled("UNDERLAY_ON"), Is.True);
        }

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
