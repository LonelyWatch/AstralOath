using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class HeroLevelBadgeSourceLayoutTests
    {
        private const string BadgePath = "Assets/Game/Common/Res/Prefab/HeroLevelBadge.prefab";

        // Hand-derived from mob_icon.csb/n_info, not from the generator:
        // frame 30x27 at (89.69,80.35), element 24x21 at (88.7,81.35).
        [TestCase(30f, 27f)]
        [TestCase(45f, 38f)]
        [TestCase(42f, 35f)]
        [TestCase(60f, 54f)]
        public void ResizingTheSharedBadgeKeepsTheOriginalFrameAndOffsetElementTogether(float width, float height)
        {
            using var fixture = new Badge(width, height);
            float scale = height / 27f;
            Rect frame = fixture.Bounds(fixture.Map.Require<Image>("frame").rectTransform);
            Rect element = fixture.Bounds(fixture.Map.Require<Image>("element").rectTransform);
            Assert.That(frame.width, Is.EqualTo(30f * scale).Within(.02f), "Do not stretch the 30x27 source frame to a different aspect ratio.");
            Assert.That(frame.height, Is.EqualTo(height).Within(.02f));
            Assert.That(frame.center.x, Is.EqualTo(0f).Within(.02f));
            Assert.That(frame.center.y, Is.EqualTo(0f).Within(.02f));
            Assert.That(element.width, Is.EqualTo(24f * scale).Within(.02f));
            Assert.That(element.height, Is.EqualTo(21f * scale).Within(.02f));
            Assert.That(element.center.x - frame.center.x, Is.EqualTo(-.99f * scale).Within(.02f), "The original element plate is slightly left of the frame center.");
            Assert.That(element.center.y - frame.center.y, Is.EqualTo(scale).Within(.02f), "The original element plate is one source unit above the frame center.");
        }

        // The original nested l1/l2 Sprite transforms yield source quads
        // x=78.65..92.95 and 86.35..100.65, y=72..90.7. Subtract the frame
        // center (89.69,80.35): 14.3x18.7 quads, 7.7 pitch, common y=-8.35.
        [TestCase(30f, 27f, 1)]
        [TestCase(45f, 38f, 9)]
        [TestCase(42f, 35f, 60)]
        [TestCase(60f, 54f, 99)]
        public void TheSingleTextScalesWithItsFrameAndRetainsTheOriginalDigitQuads(float width, float height, int level)
        {
            using var fixture = new Badge(width, height);
            HeroLevelBadgeBinder.Show(fixture.Map, level);
            var value = fixture.Map.Require<GameText>("value");
            value.ForceMeshUpdate(true, true);
            var originalNumber = level.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.That(value.textInfo.characterCount, Is.EqualTo(originalNumber.Length));
            Assert.That(value.text, Is.EqualTo(originalNumber), "The original badge shows one digit for levels below10; it never prepends a zero.");
            float scale = height / 27f;
            for (int index = 0; index < originalNumber.Length; index++)
            {
                var character = value.textInfo.characterInfo[index];
                Vector2 lower = fixture.ToBadge(value.rectTransform, character.bottomLeft);
                Vector2 upper = fixture.ToBadge(value.rectTransform, character.topRight);
                float expectedLeft = -.04f - (14.3f + 7.7f * (originalNumber.Length - 1)) * .5f + index * 7.7f;
                Assert.That(lower.x, Is.EqualTo(expectedLeft * scale).Within(.03f), "The single text must preserve the source quad origin while its owner is resized.");
                Assert.That(lower.y, Is.EqualTo(-8.35f * scale).Within(.03f));
                Assert.That(upper.x - lower.x, Is.EqualTo(14.3f * scale).Within(.03f));
                Assert.That(upper.y - lower.y, Is.EqualTo(18.7f * scale).Within(.03f), "Changing only the root size must not leave the number at its old fixed screen size.");
            }
        }

        [TestCase("Assets/Game/Common/Res/Prefab/HeroAvatar.prefab")]
        [TestCase("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab")]
        [TestCase("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab")]
        public void PortraitStageFormationAndPotionEntriesReferenceTheExistingSharedBadge(string consumerPath)
        {
            var consumer = AssetDatabase.LoadAssetAtPath<GameObject>(consumerPath);
            Assert.That(consumer, Is.Not.Null);
            var badges = consumer.GetComponentsInChildren<BindingMap>(true)
                .Where(map => map.name == global::AstralOath.Client.Core.NodeLabel.Format("HeroLevelBadge")).ToArray();
            Assert.That(badges, Is.Not.Empty, "The entry must retain actual nested shared badges, not copied level artwork.");
            foreach (var badge in badges)
            {
                var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(badge.gameObject);
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(AssetDatabase.GetAssetPath(original)), Is.EqualTo(BadgePath));
                Assert.That(badge.Require<GameText>("value"), Is.Not.Null);
            }
            Assert.That(AssetDatabase.AssetPathToGUID(BadgePath), Is.EqualTo("29298427f3e0a6c40a9c9171473ed2a4"), "Repair the existing shared asset instead of introducing a replacement GUID.");
        }

        private sealed class Badge : IDisposable
        {
            private readonly GameObject canvas;
            private readonly RectTransform root;
            internal readonly BindingMap Map;

            internal Badge(float width, float height)
            {
                canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Source badge layout test"), typeof(RectTransform), typeof(Canvas));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(800, 600);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BadgePath);
                Assert.That(prefab, Is.Not.Null);
                var instance = Object.Instantiate(prefab, canvas.transform, false);
                root = (RectTransform)instance.transform;
                root.anchorMin = root.anchorMax = new Vector2(.5f, .5f);
                root.pivot = new Vector2(.5f, .5f);
                root.anchoredPosition = Vector2.zero;
                root.sizeDelta = new Vector2(width, height);
                Map = instance.GetComponent<BindingMap>();
                HeroLevelBadgeBinder.Show(Map, 1);
                LayoutRebuilder.ForceRebuildLayoutImmediate(root);
                Canvas.ForceUpdateCanvases();
            }

            internal Vector2 ToBadge(RectTransform child, Vector3 point) => root.InverseTransformPoint(child.TransformPoint(point));

            internal Rect Bounds(RectTransform child)
            {
                var corners = new Vector3[4];
                child.GetWorldCorners(corners);
                var lower = root.InverseTransformPoint(corners[0]);
                var upper = root.InverseTransformPoint(corners[2]);
                return Rect.MinMaxRect(lower.x, lower.y, upper.x, upper.y);
            }

            public void Dispose() => Object.DestroyImmediate(canvas);
        }
    }
}
