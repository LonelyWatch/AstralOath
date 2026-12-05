using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class HeaderFontTests
    {
        [TestCase("wave")]
        [TestCase("Caption")]
        public void HudTextTemplateUsesDaumFontAndItsOwnAtlasMaterial(string role)
        {
            var expected = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            Assert.That(expected, Is.Not.Null);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab");
            Assert.That(prefab, Is.Not.Null);
            var text = role == "wave" ? prefab.GetComponent<BindingMap>().Require<GameText>(role) :
                prefab.GetComponentsInChildren<GameText>(true).Single(t => t.name == "Caption");
            Assert.That(text.font, Is.SameAs(expected), role + ": ordinary Chinese HUD templates must not use the demo Noto Thin font.");
            Assert.That(text.fontSharedMaterial, Is.SameAs(expected.material), role + ": changing the typeface alone must not retain the Noto atlas material.");
            Assert.That(AssetDatabase.GetAssetPath(text.font.sourceFontFile), Is.EqualTo("Assets/Game/Common/Res/Fonts/EpicSeven.ttf"));
        }
    }
}
