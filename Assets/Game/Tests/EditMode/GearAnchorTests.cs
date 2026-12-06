using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GearAnchorTests
    {
        const string PagePath = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const float Scale = 1.5f;
        static readonly string[] SlotKeys = { "weapon", "helm", "armor", "neck", "ring", "boots" };
        static readonly string[] ActionNames = { "roster_manage_equipment", "roster_auto_equip", "roster_remove_all" };

        sealed class Fixture : IDisposable
        {
            internal readonly RectTransform Surface;
            internal readonly BindingMap Page;
            internal readonly RectTransform Detail;
            internal Fixture(float width)
            {
                Surface = new GameObject("GearAnchorSurface", typeof(RectTransform)).GetComponent<RectTransform>();
                Surface.sizeDelta = new Vector2(width, 1080);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PagePath);
                Assert.That(asset, Is.Not.Null);
                Page = ((GameObject)PrefabUtility.InstantiatePrefab(asset, Surface)).GetComponent<BindingMap>();
                Page.Require<GameObject>("bag").SetActive(false);
                Page.Require<GameObject>("roster").SetActive(true);
                Detail = Page.Require<RectTransform>("rosterDetail");
                LayoutRebuilder.ForceRebuildLayoutImmediate(Detail);
                Canvas.ForceUpdateCanvases();
                Assert.That(Detail.rect.size, Is.EqualTo(new Vector2(width, 1080)));
            }
            public void Dispose() { if (Surface) Object.DestroyImmediate(Surface.gameObject); }
        }

        readonly struct Control
        {
            internal readonly RectTransform Rect;
            internal readonly float X, Y, Width, Height;
            internal Control(RectTransform rect, float x, float y, float width, float height)
            { Rect = rect; X = x; Y = y; Width = width; Height = height; }
        }

        static IEnumerable<Control> Controls(Fixture fixture)
        {
            for (int i = 0; i < SlotKeys.Length; i++)
                yield return new Control((RectTransform)fixture.Page.Require<BindingMap>("equipmentSlot_" + SlotKeys[i]).transform,
                    i < 3 ? (i == 0 ? 449 : 450) : 909, i % 3 == 0 ? 397 : i % 3 == 1 ? 292 : 188, 98, 99);
            yield return new Control((RectTransform)fixture.Page.Require<BindingMap>("artifactEquipmentSlot").transform, 929, 539, 123, 137);
            // Existing 1920x1080 design centers, captured before changing anchors.
            float[] x = { 584.32f, 675.2f, 766.08f };
            for (int i = 0; i < ActionNames.Length; i++)
                yield return new Control((RectTransform)fixture.Detail.Find(NodeLabel.Path(ActionNames[i])), x[i], 89, 95, 97);
            yield return new Control((RectTransform)fixture.Detail.Find(NodeLabel.Path("Inspect equipment")), 860.8f, 91, 60, 60);
        }

        static Vector2 Center(RectTransform surface, RectTransform child)
        {
            var corners = new Vector3[4]; child.GetWorldCorners(corners);
            Vector2 local = surface.InverseTransformPoint((corners[0] + corners[2]) * .5f);
            return local - surface.rect.min;
        }

        [Test]
        public void OriginalRatioKeepsSerializedDesignRects()
        {
            using var fixture = new Fixture(1920);
            foreach (var control in Controls(fixture))
            {
                Vector2 center = Center(fixture.Surface, control.Rect);
                Assert.That(center.x, Is.EqualTo(control.X * Scale).Within(.003f), control.Rect.name);
                Assert.That(center.y, Is.EqualTo(control.Y * Scale).Within(.003f), control.Rect.name);
                Assert.That(control.Rect.rect.width, Is.EqualTo(control.Width * Scale).Within(.003f), control.Rect.name);
                Assert.That(control.Rect.rect.height, Is.EqualTo(control.Height * Scale).Within(.003f), control.Rect.name);
            }
        }

        [TestCase(1920f)]
        [TestCase(2464f)]
        [TestCase(3440f)]
        public void RightColumnsFollowBottomActionCenterOnWideScreens(float width)
        {
            using var fixture = new Fixture(width);
            float left = Center(fixture.Surface, (RectTransform)fixture.Page.Require<BindingMap>("equipmentSlot_weapon").transform).x;
            float bottom = Center(fixture.Surface, (RectTransform)fixture.Detail.Find(NodeLabel.Path("roster_auto_equip"))).x;
            // Keep the existing 5.7 UI-pixel reference-ratio mid-point offset.
            // The original video establishes a common center, not a fixed span.
            float expectedRight = bottom * 2 - left + 11.4f;
            foreach (string key in new[] { "neck", "ring", "boots" })
            {
                var right = (RectTransform)fixture.Page.Require<BindingMap>("equipmentSlot_" + key).transform;
                Assert.That(Center(fixture.Surface, right).x, Is.EqualTo(expectedRight).Within(.003f), key);
            }
            var artifact = (RectTransform)fixture.Page.Require<BindingMap>("artifactEquipmentSlot").transform;
            Assert.That(Center(fixture.Surface, artifact).x, Is.EqualTo(expectedRight + 30).Within(.003f));
        }

        [Test]
        public void RightSlotsUseOrdinaryFixedContentAnchors()
        {
            using var fixture = new Fixture(2464);
            foreach (string key in new[] { "equipmentSlot_neck", "equipmentSlot_ring", "equipmentSlot_boots", "artifactEquipmentSlot" })
            {
                var rect = (RectTransform)fixture.Page.Require<BindingMap>(key).transform;
                Assert.That(rect.anchorMin, Is.EqualTo(new Vector2(.5f, 0)), key);
                Assert.That(rect.anchorMax, Is.EqualTo(new Vector2(.5f, 0)), key);
            }
        }

        [Test]
        public void NarrowLayoutKeepsExistingRosterClearance()
        {
            using var fixture = new Fixture(1280);
            foreach (string key in new[] { "neck", "ring", "boots" })
                Assert.That(Center(fixture.Surface, (RectTransform)fixture.Page.Require<BindingMap>("equipmentSlot_" + key).transform).x,
                    Is.EqualTo(1280 - 556.5f).Within(.003f), key);
            Assert.That(Center(fixture.Surface, (RectTransform)fixture.Page.Require<BindingMap>("artifactEquipmentSlot").transform).x,
                Is.EqualTo(1280 - 526.5f).Within(.003f));
        }

        [TestCase(1920f)]
        [TestCase(2464f)]
        [TestCase(3440f)]
        [TestCase(1280f)]
        public void LeftSlotsAndBottomActionsKeepExistingGeometry(float width)
        {
            using var fixture = new Fixture(width);
            int i = 0;
            foreach (var control in Controls(fixture))
            {
                bool retained = i < 3 || i >= 7; i++;
                if (!retained) continue;
                var center = Center(fixture.Surface, control.Rect);
                Assert.That(center.x, Is.EqualTo(width * control.X / 1280).Within(.003f), control.Rect.name);
                Assert.That(center.y, Is.EqualTo(control.Y * Scale).Within(.003f), control.Rect.name);
                Assert.That(control.Rect.rect.width, Is.EqualTo(control.Width * Scale).Within(.003f), control.Rect.name);
                Assert.That(control.Rect.rect.height, Is.EqualTo(control.Height * Scale).Within(.003f), control.Rect.name);
            }
        }

        [TestCase(1920f)]
        [TestCase(2464f)]
        [TestCase(3440f)]
        [TestCase(1280f)]
        public void SlotClicksUseTheSameMovedFrame(float width)
        {
            using var fixture = new Fixture(width);
            var keys = new List<string>(); foreach (string key in SlotKeys) keys.Add("equipmentSlot_" + key);
            keys.Add("artifactEquipmentSlot");
            foreach (string key in keys)
            {
                var map = fixture.Page.Require<BindingMap>(key);
                var click = map.GetComponent<GameButton>();
                var frame = map.Require<Image>("frame");
                Assert.That(click, Is.Not.Null, key);
                Assert.That(click.transform, Is.SameAs(map.transform), key);
                Assert.That(click.targetGraphic, Is.SameAs(frame), key);
                Assert.That(frame.raycastTarget, Is.True, key);
                var outer = new Vector3[4]; var inner = new Vector3[4];
                ((RectTransform)map.transform).GetWorldCorners(outer); frame.rectTransform.GetWorldCorners(inner);
                for (int i = 0; i < 4; i++) Assert.That(Vector3.Distance(outer[i], inner[i]), Is.LessThan(.003f), key);
            }
            foreach (string name in ActionNames)
            {
                var map = fixture.Detail.Find(NodeLabel.Path(name)).GetComponent<BindingMap>();
                Assert.That(map.Require<GameButton>("button").targetGraphic.raycastTarget, Is.True, name);
            }
        }

        [Test]
        public void EquipmentKeepsReusablePrefabIdentities()
        {
            using var fixture = new Fixture(1920);
            foreach (string key in SlotKeys)
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(
                    fixture.Page.Require<BindingMap>("equipmentSlot_" + key).gameObject)),
                    Is.EqualTo("Assets/Game/Common/Res/Prefab/EquipmentSlot.prefab"));
            Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(
                fixture.Page.Require<BindingMap>("artifactEquipmentSlot").gameObject)),
                Is.EqualTo("Assets/Game/Common/Res/Prefab/EquipmentSlot.prefab"));
            foreach (string name in ActionNames)
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(
                    fixture.Detail.Find(NodeLabel.Path(name)).gameObject)),
                    Is.EqualTo("Assets/Game/Common/Res/Prefab/RoundActionButton.prefab"));
        }
    }
}
