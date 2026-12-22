#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class CashVisualTests
    {
        const string Path = "Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab";
        static BindingMap Map() => Assets.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();

        [Test]
        public void CashOwnsTheSourceCounterRemainingAndSectionRules()
        {
            var map = Map(); var cash = map.Require<GameObject>("cash");
            var data = new SerializedObject(map).FindProperty("entries");
            string[] required = { "cashCounter", "cashCounterFrame", "cashRemaining", "cashDivider", "cashInfoLeft", "cashInfoRight", "cashBottomRule" };
            foreach (string key in required)
            {
                UnityEngine.Object value = null;
                for (int i = 0; i < data.arraySize; i++)
                    if (data.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key)
                        value = data.GetArrayElementAtIndex(i).FindPropertyRelative("component").objectReferenceValue;
                Assert.That(value, Is.Not.Null, "shop_popup_purchase4.csb and actual Frame20/30 contain " + key + "; regular remaining under an inactive Regular ancestor is not a cash display.");
                Assert.That(value, Is.InstanceOf<Component>(), key);
                Assert.That(((Component)value).transform.IsChildOf(cash.transform), Is.True, key + " must remain visible when Regular is hidden.");
            }
            Assert.That(map.Require<Image>("cashCounterFrame").sprite,
                Is.SameAs(Assets.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/Buttons/BtnSmallWhite.png")));
            foreach (string key in new[] { "cashInfoLeft", "cashInfoRight" })
                Assert.That(map.Require<Image>(key).sprite, Is.SameAs(Assets.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/Popup/Bar1.png")), key);
        }

        [Test]
        public void CashRewardQuantityBelongsInsideItsCompleteCardBackground()
        {
            var map = Map();
            for (int i = 0; i < 2; i++)
            {
                var count = map.Require<GameText>("cashCount" + i).rectTransform;
                var owner = count.GetComponentInParent<EquipmentCardLayout>(true);
                Assert.That(owner, Is.Not.Null, "Quantity belongs to the shared tall card, rather than its square grade plate.");
                var card = owner.GetComponent<BindingMap>();
                var frame = (Image)card.Require<GameButton>("select").targetGraphic;
                Assert.That(card.Require<GameText>("stat").rectTransform, Is.SameAs(count), "Keep the existing cash quantity alias on the shared card footer.");
                Assert.That(count.IsChildOf(frame.transform), Is.True);
                Assert.That(frame.sprite, Is.SameAs(Assets.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/ItemCard/CmItemSlot.png")));
                Assert.That(frame.type, Is.EqualTo(Image.Type.Sliced));
                var grade = card.Require<Image>("gradeFrame");
                Assert.That(grade.rectTransform.rect.width, Is.EqualTo(grade.rectTransform.rect.height).Within(.003f), "Original grade background is square; it is not the quantity shell.");
                Assert.That(grade.preserveAspect, Is.True);
                var corners = new Vector3[4]; count.GetWorldCorners(corners);
                foreach (var p in corners)
                {
                    Vector2 local = frame.rectTransform.InverseTransformPoint(p);
                    Assert.That(local.x, Is.InRange(frame.rectTransform.rect.xMin - .003f, frame.rectTransform.rect.xMax + .003f));
                    Assert.That(local.y, Is.InRange(frame.rectTransform.rect.yMin - .003f, frame.rectTransform.rect.yMax + .003f));
                }
            }
        }

        [Test]
        public void CashRetainsTheOriginalTranslucentBoxWithoutInventedOpaqueFill()
        {
            var image = Map().GetComponentsInChildren<Image>(true).Single(i => i.name == "CashFrame");
            string path = AssetDatabase.GetAssetPath(image.sprite);
            using var sha = SHA256.Create();
            Assert.That(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(),
                Is.EqualTo("7aa82d305f97434ab9f4044915a879b23f14814cb8bcd1cca7f4386b6995e270"), "Byte-exact original renew_popup_bg_alpha.png; its center alpha is230, not255.");
            Assert.That(image.material, Is.SameAs(Assets.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/SourceOverlay.mat")));
            Assert.That(image.color, Is.EqualTo(Color.white));
            Assert.That(image.type, Is.EqualTo(Image.Type.Sliced));
        }

        [Test]
        public void CashInnerSectionsKeepTheActualRuntimeReferenceBounds()
        {
            var map = Map();
            var native = map.Require<GameObject>("cash").transform.Find("CashContent");
            var divider = map.Require<Image>("cashDivider").rectTransform;
            var corners = new Vector3[4]; divider.GetWorldCorners(corners);
            var y = corners.Select(p => native.InverseTransformPoint(p).y).ToArray();
            // Frame20/30 runtime overrides the authored309px divider/line203 positions.
            // At the same1200px viewport: nativeY244..-116 ->193.33..793.33px; lineY-124 ->806.67px.
            // The outer850x596 box and its center remain unchanged.
            Assert.That(y.Min(), Is.EqualTo(-116).Within(.003f), "Actual reference divider reaches just above the bottom section, not the authored309px endpoint711px.");
            Assert.That(y.Max(), Is.EqualTo(244).Within(.003f));
            Assert.That(map.Require<Image>("cashBottomRule").rectTransform.anchoredPosition.y, Is.EqualTo(-124).Within(.003f));
        }
    }
}
#endif
