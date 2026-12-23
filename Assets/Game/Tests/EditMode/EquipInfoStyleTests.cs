using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Assets = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class EquipInfoStyleTests
    {
        internal static void BindEquipmentInk(BindingMap gear, BindingScope scope)
        {
            var style = typeof(HeroInventory).Assembly.GetType("AstralOath.Client.Home.EquipmentInfoStyle",true);
            style.GetMethod("BindInk",BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null,new object[] {gear,scope});
        }

        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-CN";
            public string VoiceLocale => "ja";
            public event System.Action TextChanged { add { } remove { } }
            public void SelectText(string locale) { }
            public void SelectVoice(string locale) { }
            public string Resolve(string key) => key;
        }

        [Test]
        public void LongEquipmentHeadingsWrapAndRestoreWhenTheSelectedItemChanges()
        {
            const string path = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(path));
            try
            {
                var gear = root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                var bag = gear.Require<BindingMap>("bagPane");
                var quality = bag.Require<GameText>("quality");
                var name = bag.Require<GameText>("name");
                var style = typeof(HeroInventory).Assembly.GetType("AstralOath.Client.Home.EquipmentInfoStyle", true);
                const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
                var paint = style.GetMethod("PaintBag", hidden);
                var layout = style.GetMethod("LayoutBag", hidden);
                void Select(string grade, string title, string itemName)
                {
                    quality.text = title;
                    name.text = itemName;
                    paint.Invoke(null, new object[] { gear, bag, grade });
                    var position = name.rectTransform.anchoredPosition;
                    layout.Invoke(null, new object[] { gear, bag });
                    Assert.That(name.rectTransform.anchoredPosition, Is.EqualTo(position));
                    Assert.That(bag.Require<Image>("plate").sprite,
                        Is.SameAs(gear.Require<BindingMap>("singleSlot").Require<Image>("popup_" + grade).sprite));
                }

                void CheckLines(GameText source, int expected)
                {
                    var canvas = new GameObject("EquipmentTitle", typeof(RectTransform), typeof(Canvas));
                    try
                    {
                        canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                        var copy = Object.Instantiate(source, canvas.transform, false);
                        copy.gameObject.SetActive(true);
                        Canvas.ForceUpdateCanvases();
                        copy.ForceMeshUpdate(true, true);
                        Assert.That(copy.textInfo.lineCount, Is.EqualTo(expected), source.text);
                        Assert.That(copy.isTextTruncated, Is.False, source.text);
                        Assert.That(copy.textBounds.size.x, Is.LessThanOrEqualTo(copy.rectTransform.rect.width + 1), source.text);
                    }
                    finally { Object.DestroyImmediate(canvas); }
                }

                Select("rare", "稀有鞋子", "速度套装鞋子");
                var original = name.rectTransform.anchoredPosition;
                Select("epic", "异界传说戒指", "回击套装戒指");
                Assert.That(quality.enableWordWrapping, Is.True);
                CheckLines(quality, 2);
                Assert.That(name.rectTransform.anchoredPosition.y, Is.LessThan(original.y - 10f));
                Select("epic", "异界传说戒指", "用于检查详情长名称是否能够自动换行以及恢复布局的戒指");
                Assert.That(name.enableWordWrapping, Is.True);
                CheckLines(name, 2);
                Assert.That(name.rectTransform.rect.height, Is.GreaterThan(55));
                Select("rare", "稀有鞋子", "速度套装鞋子");
                CheckLines(quality, 1);
                CheckLines(name, 1);
                Assert.That(name.rectTransform.anchoredPosition, Is.EqualTo(original));
                Assert.That(name.rectTransform.rect.height, Is.LessThan(42));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void BagUsesTheSameUnstretchedLeatherAndTextHierarchyAsSingleItemDetails()
        {
            const string path = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(path));
            try
            {
                var frame = (RectTransform)root.transform;
                frame.sizeDelta = new Vector2(2217.6f, 1080);
                var inventory = new HeroInventory();
                const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
                typeof(UIBaseView).GetMethod("Attach", hidden).Invoke(inventory, new object[] { root });
                typeof(HeroInventory).GetMethod("LayoutBagPage", hidden).Invoke(inventory, null);

                var gear = root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                var bag = gear.Require<BindingMap>("bagPane");
                using var scope = new BindingScope(default);
                BindEquipmentInk(gear,scope);
                var thumb = bag.Require<BindingMap>("thumbnail");
                Assert.That(thumb.Require<GameButton>("select").KeepBrightnessWhenDisabled, Is.True);
                Assert.That(thumb.Require<GameButton>("select").interactable, Is.False);
                var primary = gear.Require<BindingMap>("bagMain");
                var secondary = gear.Require<BindingMap>("bagSub0");
                foreach (var row in new[] { primary, secondary, gear.Require<BindingMap>("bagScore") })
                    Assert.That(row.Require<GameText>("value").fontSize, Is.GreaterThan(row.Require<GameText>("label").fontSize));
                Assert.That(secondary.Require<GameText>("value").fontSize, Is.LessThanOrEqualTo(primary.Require<GameText>("value").fontSize));
                // The prefab and page each add a LayoutElement. Check the height Unity
                // actually chooses when both components participate in the layout.
                var liveRow = Object.Instantiate(secondary);
                try
                {
                    liveRow.gameObject.SetActive(true);
                    Assert.That(LayoutUtility.GetPreferredHeight((RectTransform)liveRow.transform), Is.EqualTo(33.3f).Within(.6f));
                }
                finally { Object.DestroyImmediate(liveRow.gameObject); }
                Assert.That(secondary.Require<GameText>("value").color.r, Is.GreaterThan(secondary.Require<GameText>("label").color.r));
                Assert.That(bag.Require<GameButton>("setInfo").GetComponent<Image>().color.a, Is.Zero);
                Assert.That(((Color32)bag.Require<GameObject>("detail").transform.Find("SetBand").GetComponent<Image>().color).a,
                    Is.GreaterThan(0));
                var plate = bag.Require<Image>("plate");
                Assert.That(plate.type, Is.EqualTo(Image.Type.Sliced));
                Assert.That(plate.rectTransform.rect.width, Is.EqualTo(669f).Within(2f));
                var popup = gear.Require<BindingMap>("singleSlot");
                SingleSlotEquipmentBinder.ShowPreview(popup, gear, new Labels(), new EquipmentInventoryItem
                {
                    slot = "boots", grade = "epic", setId = "speed", templateId = "dungeon_85_epic_boots_speed",
                    itemLevel = 85, mainStat = new EquipmentStatValue { kind = "speed", value = 8 },
                    substats = System.Array.Empty<EquipmentStatValue>()
                });
                var item = popup.Require<BindingMap>("popupItem");
                Assert.That(item.Require<GameText>("name").fontSharedMaterial,
                    Is.SameAs(bag.Require<GameText>("name").fontSharedMaterial));
                Assert.That(item.Require<GameText>("grade").fontSharedMaterial,
                    Is.SameAs(bag.Require<GameText>("quality").fontSharedMaterial));
                // A long-press preview uses its own, larger read-only stat and has no actions.
                var power = item.Require<BindingMap>("main").Require<GameText>("value");
                Assert.That(power.fontSize, Is.EqualTo(44));
                Assert.That(popup.Require<GameButton>("popupRemove").gameObject.activeSelf, Is.False);
                foreach (string key in new[] { "share", "lock", "delete", "extract", "keep", "setInfo" })
                    Assert.That(item.Require<GameButton>(key).gameObject.activeSelf, Is.False, key);
                var style = typeof(HeroInventory).Assembly.GetType("AstralOath.Client.Home.EquipmentInfoStyle",true);
                style.GetMethod("LayoutPopup",BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null,new object[] { popup,gear,false,"",null });
                Assert.That(power.fontSize, Is.EqualTo(primary.Require<GameText>("value").fontSize));
                Assert.That(popup.Require<Image>("popupPlate").material,
                    Is.SameAs(Graphic.defaultGraphicMaterial), "Interactive leather must not carry the shop display curve.");
                foreach (var grade in new[] { "normal", "good", "rare", "heroic", "epic" })
                {
                    var sprite = popup.Require<Image>("popup_" + grade).sprite;
                    Assert.That(sprite.border.w, Is.GreaterThanOrEqualTo(260f), grade);
                    Assert.That(sprite.border.y + sprite.border.w, Is.LessThan(sprite.rect.height));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
