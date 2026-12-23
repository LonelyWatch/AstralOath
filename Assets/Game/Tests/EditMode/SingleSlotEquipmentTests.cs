using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AstralOath.Client.Common;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class SingleSlotEquipmentTests
    {
        [Test]
        public void EquippedPopupKeepsFixedDesignDimensionsAndNativeQualitySurface()
        {
            var window = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/SingleSlotEquipment.prefab").GetComponent<BindingMap>();
            var panel = (RectTransform)window.Require<GameObject>("popup").transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Detail safe area/Equipment details"));
            Assert.That(panel.GetComponent<AspectRatioFitter>(), Is.Null, "The worn detail must not resize itself to its available height.");
            Assert.That(panel.anchorMin, Is.EqualTo(Vector2.one * .5f));
            Assert.That(panel.anchorMax, Is.EqualTo(Vector2.one * .5f));
            Assert.That(panel.pivot, Is.EqualTo(Vector2.one * .5f));
            Assert.That(panel.anchoredPosition, Is.EqualTo(Vector2.zero));
            Assert.That(panel.sizeDelta, Is.EqualTo(new Vector2(585, 900)));
            var surface = window.Require<Image>("popupPlate");
            Assert.That(surface, Is.SameAs(window.Require<Image>("popupPlate")));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(surface.sprite), Is.EqualTo("_box_equip_1"));
            Assert.That(surface.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(surface.color.a, Is.EqualTo(1f));
            Assert.That(panel.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame/Readable interior")), Is.Null,
                "An opaque overlay must not hide the native leather, trim and ornament.");
        }

        [Test]
        public void ComparisonTextRetainsSolidStrokesAtItsDisplayedSize()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"));
            try
            {
                var browser = root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                var page = browser.Require<BindingMap>("singleSlot");
                var title = page.Require<GameText>("title");
                var original = title.fontSharedMaterial;
                using var scope = new AstralOath.Client.Core.BindingScope(default);
                EquipInfoStyleTests.BindEquipmentInk(browser,scope);
                var ink = title.fontSharedMaterial;
                Assert.That(ink, Is.Not.EqualTo(title.font.material), "The detail page has its own SDF edge response.");
                Assert.That(ink.GetFloat("_Sharpness"), Is.GreaterThan(0f));
                Assert.That(ink.GetFloat("_OutlineWidth"), Is.Zero);
                Assert.That(ink.mainTexture, Is.EqualTo(title.font.atlasTexture));
                Assert.That(ink.IsKeywordEnabled("UNDERLAY_ON"), Is.True);
                void Check(GameText value) => Assert.That(value.fontSharedMaterial, Is.EqualTo(ink), value.name);
                foreach (var key in new[] { "current", "candidate", "popupItem" })
                {
                    var column = page.Require<BindingMap>(key);
                    foreach (var text in new[] { "name", "grade", "set", "description" })
                        Check(column.Require<GameText>(text));
                    foreach (var keyWithRegularStrokes in new[] { "grade", "name", "set" })
                        Assert.That(column.Require<GameText>(keyWithRegularStrokes).fontStyle, Is.EqualTo(TMPro.FontStyles.Normal));
                    Assert.That(column.Require<GameText>("set").richText, Is.True, "Only the set name is bold.");
                    foreach (var row in new[] { "main", "sub0", "sub1", "sub2", "sub3", "score" })
                    {
                        var map = column.Require<BindingMap>(row);
                        Check(map.Require<GameText>("label"));
                        Check(map.Require<GameText>("value"));
                    }
                    Assert.That(column.Require<BindingMap>("score").Require<GameText>("label").fontStyle, Is.EqualTo(TMPro.FontStyles.Normal));
                }
                var candidate = page.Require<GameObject>("row").GetComponent<BindingMap>();
                Check(candidate.Require<GameText>("stat"));
                Check(candidate.Require<GameText>("name"));
                Check(page.Require<GameButton>("unequip").GetComponentInChildren<GameText>(true));
                Check(page.Require<GameButton>("equip").GetComponentInChildren<GameText>(true));
                scope.Dispose();
                Assert.That(title.fontSharedMaterial, Is.SameAs(original));
                Assert.That(!ink, Is.True, "The window must release its shared shadow material.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ComparisonAndEquippedDetailShowDescriptionAndItemScore()
        {
            var view = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/SingleSlotEquipment.prefab").GetComponent<BindingMap>();
            foreach (var key in new[] { "current", "candidate", "popupItem" })
            {
                var column = view.Require<BindingMap>(key);
                var description = column.Require<GameText>("description");
                var score = column.Require<BindingMap>("score");
                Assert.That(description.enableWordWrapping, Is.True);
                Assert.That(score.Require<GameText>("value").color.g, Is.GreaterThan(.7f));
                Assert.That(score.Require<GameText>("value").color.b, Is.LessThan(.6f));
                Assert.That(score.transform.parent.GetComponent<VerticalLayoutGroup>(), Is.Not.Null,
                    "The gold score row must follow the last visible substat, including on one-substat training gear.");
            }
            // SingleSlotLayout positions fixed anchors at runtime. Measure the laid-out buttons, not the serialized anchor span.
            var live = Object.Instantiate(view);
            try
            {
                var root = (RectTransform)live.transform;
                root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 1920);
                root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 1080);
                var layout = live.GetComponent<SingleSlotLayout>();
                layout.SetLayoutHorizontal();
                layout.SetLayoutVertical();
                foreach (var key in new[] { "equip", "unequip" })
                {
                    var button = live.Require<GameButton>(key);
                    var rect = (RectTransform)button.transform;
                    float parentHeight = ((RectTransform)rect.parent).rect.height;
                    Assert.That(parentHeight, Is.Positive);
                    Assert.That(rect.rect.height / parentHeight, Is.EqualTo(.110f).Within(.0001f), key);
                    var caption = button.GetComponentInChildren<GameText>(true);
                    Assert.That(caption.fontSize, Is.GreaterThanOrEqualTo(30));
                    Assert.That(caption.fontStyle.HasFlag(TMPro.FontStyles.Bold), Is.True);
                }
            }
            finally { Object.DestroyImmediate(live.gameObject); }
        }

        [Test]
        public void HeroSlotsHaveAnIndependentComparisonAndAnEquippedItemPopup()
        {
            const string home = "Assets/Game/Modules/Home/Res/Prefab/";
            var owner = AssetDatabase.LoadAssetAtPath<GameObject>(home + "HeroInventory.prefab").GetComponent<BindingMap>();
            var slot = owner.Require<BindingMap>("gearBrowser").Require<BindingMap>("singleSlot");
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(slot.gameObject),
                Is.EqualTo(AssetDatabase.LoadAssetAtPath<GameObject>(home + "SingleSlotEquipment.prefab")));
            foreach (var key in new[] { "current", "candidate", "popupItem" })
            {
                var column = slot.Require<BindingMap>(key);
                var card = column.Require<BindingMap>("card");
                Assert.That(PrefabUtility.GetCorrespondingObjectFromOriginalSource(card.gameObject).name,
                    Is.EqualTo(global::AstralOath.Client.Core.NodeLabel.Format("EquipmentItemCard")));
                var main = column.Require<BindingMap>("main");
                Assert.That(PrefabUtility.GetCorrespondingObjectFromOriginalSource(main.gameObject).name,
                    Is.EqualTo(global::AstralOath.Client.Core.NodeLabel.Format("EquipmentStatRow")));
                for (int i = 0; i < 4; i++) Assert.That(column.Require<BindingMap>("sub" + i), Is.Not.Null);
            }
            var current = slot.Require<BindingMap>("current");
            var candidate = slot.Require<BindingMap>("candidate");
            var fitters = new[] { current, candidate, slot.Require<BindingMap>("popupItem"),
                slot.Require<GameObject>("row").GetComponent<BindingMap>() }
                .SelectMany(column => column.Require<BindingMap>("card").GetComponentsInParent<AspectRatioFitter>(true).Take(1)).ToArray();
            Assert.That(fitters.Length, Is.EqualTo(4));
            Assert.That(fitters.All(f => f.aspectMode == AspectRatioFitter.AspectMode.FitInParent && f.aspectRatio == 1f),
                "The square thumbnail ratios must survive serialization off-canvas.");
            var title = slot.Require<GameText>("title").rectTransform;
            var back = (RectTransform)slot.Require<GameButton>("back").transform;
            Assert.That(title.anchorMin.x, Is.EqualTo(back.anchorMin.x));
            Assert.That(title.offsetMin.x, Is.GreaterThanOrEqualTo(back.rect.width),
                "The title must clear the back button when the game window becomes narrow.");
            Assert.That(current.Require<GameObject>("empty"), Is.Not.SameAs(candidate.Require<GameObject>("empty")));
            Assert.That(slot.Require<ScrollRect>("candidates").vertical, Is.True);
            Assert.That(slot.Require<GameButton>("popupRemove").transform.IsChildOf(slot.Require<GameObject>("popup").transform), Is.True);
            Assert.That(slot.Require<GameButton>("equip").transform.IsChildOf(slot.Require<GameObject>("comparison").transform), Is.True);
        }
    }
}
