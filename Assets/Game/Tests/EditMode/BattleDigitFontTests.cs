using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor.Tests
{
    public sealed class BattleDigitFontTests
    {
        [TestCase("StatusFont", "BattleStatusDigits")]
        [TestCase("ComboFont", "BattleComboDigits")]
        [TestCase("LevelFont", null)]
        public void BattleProfileProvidesOriginalDrawableDecimalGlyphs(string field, string expected)
        {
            const string path = "Assets/Game/Modules/BattleScene/Res/Configs/UnitPresentation.asset";
            var profile = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            Assert.That(profile, Is.Not.Null);
            var reference = new SerializedObject(profile).FindProperty(field);
            Assert.That(reference, Is.Not.Null, field);
            var font = reference.objectReferenceValue as TMP_FontAsset;
            Assert.That(font, Is.Not.Null, field);
            if (field == "LevelFont")
                Assert.That(AssetDatabase.GetAssetPath(font), Is.EqualTo(AssetNamePaths.Resolve(
                    "Assets/Game/Common/Res/Fonts/EquipmentEnhancementDigits.asset")));
            else
                Assert.That(font.name, Is.EqualTo(expected));
            Assert.That(font.material.shader.name, Is.EqualTo("AstralOath/UI/SourceBitmapNumber"));
            for (char digit = '0'; digit <= '9'; digit++)
            {
                Assert.That(font.characterLookupTable.TryGetValue(digit, out var entry), Is.True, digit.ToString());
                Assert.That(entry.glyph.glyphRect.width, Is.GreaterThan(0));
                Assert.That(entry.glyph.glyphRect.height, Is.GreaterThan(0));
            }
        }
    }
}
