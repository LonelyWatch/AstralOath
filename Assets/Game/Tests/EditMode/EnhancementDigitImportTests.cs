using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class EnhancementDigitImportTests
    {
        [Test]
        public void EnhancementNumeralsHaveOneFontTextureAndNoImportedGlyphSprites()
        {
            const string root = "Assets/Game/Common/Res";
            const string fontPath = root + "/Fonts/WhiteDigits.asset";
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontPath);
            Assert.That(font, Is.Not.Null);
            Assert.That(font.atlasTextures, Has.Length.EqualTo(1));
            var atlas = font.atlasTextures[0];
            Assert.That(AssetDatabase.GetAssetPath(atlas), Is.EqualTo(fontPath));
            Assert.That(atlas.format, Is.EqualTo(TextureFormat.RGBA32));
            Assert.That(atlas.mipmapCount, Is.EqualTo(1));
            Assert.That("+0123456789".All(c => font.characterLookupTable.ContainsKey(c)), Is.True);
            var spritePaths = AssetDatabase.FindAssets("t:Sprite", new[] { root + "/Textures" })
                .Select(AssetDatabase.GUIDToAssetPath);
            Assert.That(spritePaths.Any(path => path.Contains("/EnhancementDigits/")), Is.False);
        }
    }
}
