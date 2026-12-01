using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class NotificationBadgeDigitSpriteTests
    {
        [Test]
        public void PlusThreeUsesOneOriginalBitmapGameText()
        {
            WithBadge((map, binder) =>
            {
                binder.Set(false, 3);
                var label = map.Require<GameText>("label");
                Assert.That(label.enabled, Is.True);
                Assert.That(label.text, Is.EqualTo("+3"));
                Assert.That(map.GetComponentsInChildren<GameText>(true).Length, Is.EqualTo(1));
                Assert.That(map.GetComponentsInChildren<BitmapNumber>(true), Is.Empty);
                Assert.That(map.GetComponentsInChildren<Image>(true).Where(IsSourceGlyph), Is.Empty,
                    "A whole numeric run must not retain a per-digit image bank, prefix or template.");
            });
        }

        [Test]
        public void PlusFifteenRetainsNativeBitmapQuadsAndSourceAdvancesAtAuthoredScale()
        {
            WithBadge((map, binder) =>
            {
                binder.Set(false, 15);
                var label = map.Require<GameText>("label");
                var font = label.font;
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(AssetDatabase.GetAssetPath(font)), Is.EqualTo("Assets/Game/Common/Res/Fonts/EquipmentEnhancementDigits.asset"));
                Assert.That(font.faceInfo.pointSize, Is.EqualTo(34));
                Assert.That(label.fontSharedMaterial.shader.name, Is.EqualTo("AstralOath/UI/SourceBitmapNumber"));
                Assert.That(label.geometrySortingOrder, Is.EqualTo(VertexSortingOrder.Reverse),
                    "The source draws the ones first and the overlapping plus last.");
                Assert.That(label.enableAutoSizing, Is.False);
                Assert.That(label.color, Is.EqualTo(Color.white));
                const float sourceScale = .855f;
                float fontScale = label.fontSize / font.faceInfo.pointSize * font.faceInfo.scale;
                Assert.That(fontScale, Is.EqualTo(sourceScale).Within(.0001f),
                    "Scale comes from the authored 34px font metrics, not the label rectangle.");
                label.ForceMeshUpdate();
                Assert.That(label.textInfo.characterCount, Is.EqualTo(3));
                foreach (char token in "+15")
                {
                    var glyph = font.characterLookupTable[token].glyph;
                    Assert.That(new Vector2(glyph.metrics.width, glyph.metrics.height), Is.EqualTo(new Vector2(26, 34)));
                    Assert.That(new Vector2(glyph.glyphRect.width, glyph.glyphRect.height), Is.EqualTo(new Vector2(26, 34)));
                    Assert.That(glyph.metrics.horizontalAdvance, Is.EqualTo(token == '+' ? 15 : 16));
                }
                var characters = label.textInfo.characterInfo;
                Assert.That(characters.Take(3).All(character => character.isVisible && character.fontAsset == font), Is.True);
                Assert.That(characters[1].origin - characters[0].origin, Is.EqualTo(15 * sourceScale).Within(.001f));
                Assert.That(characters[2].origin - characters[1].origin, Is.EqualTo(16 * sourceScale).Within(.001f));
            });
        }

        [Test]
        public void ReusingFifteenAsThreeAndThenADotKeepsOneTextWithoutOldDigitNodes()
        {
            WithBadge((map, binder) =>
            {
                var label = map.Require<GameText>("label");
                int nodes = map.GetComponentsInChildren<Transform>(true).Length;
                binder.Set(false, 15);
                Assert.That(label.enabled, Is.True);
                Assert.That(label.text, Is.EqualTo("+15"));
                binder.Set(false, 3);
                Assert.That(map.Require<GameText>("label"), Is.SameAs(label));
                Assert.That(label.enabled, Is.True);
                Assert.That(label.text, Is.EqualTo("+3"));
                binder.Set(true);
                Assert.That(label.enabled, Is.False);
                Assert.That(label.text, Is.Empty);
                Assert.That(map.GetComponentsInChildren<Image>(true).Where(IsSourceGlyph), Is.Empty);
                Assert.That(map.GetComponentsInChildren<BitmapNumber>(true), Is.Empty);
                binder.Set(false, 15);
                Assert.That(label.text, Is.EqualTo("+15"));
                Assert.That(label.enabled, Is.True);
                Assert.That(map.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(nodes));
                Assert.That(map.GetComponentsInChildren<GameText>(true), Is.EqualTo(new[] { label }));
            });
        }

        private static bool IsSourceGlyph(Image image) => image.sprite && global::AstralOath.Client.Common.SourceAssetKey.Of(image.sprite).StartsWith("itxt_num", StringComparison.Ordinal);

        private static void WithBadge(Action<BindingMap, NotificationBadgeBinder> check)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/NotificationBadge.prefab");
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Badge bitmap text"), typeof(RectTransform), typeof(Canvas));
            var instance = Object.Instantiate(prefab, canvas.transform, false);
            try
            {
                var map = instance.GetComponent<BindingMap>();
                check(map, new NotificationBadgeBinder(map));
            }
            finally { Object.DestroyImmediate(canvas); }
        }
    }
}
