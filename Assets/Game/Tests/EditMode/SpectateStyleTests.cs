#if UNITY_EDITOR
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class SpectateStyleTests
    {
        const string Winner = "Assets/Game/Modules/BattleScene/Res/Prefab/MockResult.prefab";
        static BindingMap Map(string path)
        { var prefab = Assets.LoadAssetAtPath<GameObject>(path); Assert.That(prefab, Is.Not.Null); return prefab.GetComponent<BindingMap>(); }

        [Test]
        public void WinnerStrokeExpandsOutwardWithoutErodingTheRegularGlyphCore()
        {
            var map = Map(Winner); var original = Assets.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            foreach (string key in new[] { "winnerLabel", "winnerName", "realmName" })
            {
                var text = map.Require<GameText>(key); var material = text.fontSharedMaterial;
                Assert.That(text.font, Is.SameAs(original)); Assert.That(text.fontStyle, Is.EqualTo(FontStyles.Normal));
                float outline = material.GetFloat(ShaderUtilities.ID_OutlineWidth);
                Assert.That(outline, Is.GreaterThan(0));
                // Mobile SDF: inner bias = .5 - (FaceDilate-OutlineWidth)*ratio/2.
                // Equal values retain the unoutlined Regular face threshold.
                Assert.That(material.GetFloat(ShaderUtilities.ID_FaceDilate), Is.EqualTo(outline).Within(.000001f), key + " original face coverage");
            }
        }

        [Test]
        public void WinnerUsesItsOriginalCentralGradientAndNativeBounds()
        {
            var image = Map(Winner).Require<Image>("winnerBackdrop");
            Assert.That(SourceAssetKey.Of(image.sprite), Is.EqualTo("_grow"));
            Assert.That(image.material.shader.name, Is.EqualTo("AstralOath/UI/SourceOverlay"));
            Assert.That(image.color.a, Is.EqualTo(178f / 255f).Within(.000001f));
            var rect = image.rectTransform;
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.one * .5f)); Assert.That(rect.anchorMax, Is.EqualTo(rect.anchorMin));
            Assert.That(rect.anchoredPosition.x, Is.EqualTo((628 - 640) * 1.5f).Within(.001f));
            Assert.That(rect.anchoredPosition.y, Is.EqualTo((190 - 360) * 1.5f).Within(.001f));
            Assert.That(rect.sizeDelta.x, Is.EqualTo(164 * 5.34f * 1.5f).Within(.001f));
            Assert.That(rect.sizeDelta.y, Is.EqualTo(167 * 2.95f * 1.5f).Within(.001f));
        }
    }
}
#endif
