using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor.Tests
{
    public sealed class ScoreClockFontTests
    {
        private const string DraftArt = "Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset";
        private const string OnlineArt = "Assets/Game/Modules/BattleScene/Configs/AstrOaOnlTransit4EDB.asset";
        private const string DraftArtRoot = "Assets/Game/Modules/Arena/Res/Textures/Draft/";

        [Test]
        public void DraftAndOnlineTurnClocksUseTheSameOriginalRgbaGlyphs()
        {
            var draft = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(DraftArt));
            var online = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(OnlineArt));
            var draftField = draft.FindProperty("scoreFont");
            var onlineField = online.FindProperty("hudScoreFont");
            Assert.That(draftField, Is.Not.Null, "The draft artwork needs a real serialized score font.");
            Assert.That(onlineField, Is.Not.Null, "Online decisions need the same saved font.");
            var font = draftField.objectReferenceValue as TMP_FontAsset;
            Assert.That(font, Is.Not.Null);
            Assert.That(onlineField.objectReferenceValue, Is.SameAs(font));
            Assert.That(font.material.shader.name, Is.EqualTo("AstralOath/UI/SourceBitmapNumber"));

            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(source.LoadImage(File.ReadAllBytes(DraftArtRoot + "ScoreAtlas.png")), Is.True);
                var page = font.atlasTexture;
                Assert.That(page.format, Is.EqualTo(TextureFormat.RGBA32));
                var descriptors = File.ReadAllLines(DraftArtRoot + "ScoreFnt.txt");
                for (int digit = 0; digit < 10; digit++)
                {
                    uint unicode = (uint)('0' + digit);
                    Assert.That(font.characterLookupTable.TryGetValue(unicode, out var entry), Is.True, digit.ToString());
                    string descriptor = System.Array.Find(descriptors, line => line.StartsWith("char id=" + unicode + " "));
                    Assert.That(descriptor, Is.Not.Null);
                    var pixel = entry.glyph.glyphRect;
                    int width = Metric(descriptor, "width"), height = Metric(descriptor, "height");
                    int sourceX = Metric(descriptor, "x"), sourceY = source.height - Metric(descriptor, "y") - height;
                    Assert.That((pixel.width, pixel.height), Is.EqualTo((width, height)));
                    Assert.That(entry.glyph.metrics.horizontalAdvance, Is.EqualTo(Metric(descriptor, "xadvance")));
                    Assert.That(page.GetPixels(pixel.x, pixel.y, width, height),
                        Is.EqualTo(source.GetPixels(sourceX, sourceY, width, height)), digit.ToString());
                }
            }
            finally { Object.DestroyImmediate(source); }
        }

        private static int Metric(string descriptor, string key) =>
            int.Parse(Regex.Match(descriptor, $@"\b{key}=(-?\d+)").Groups[1].Value);
    }
}
