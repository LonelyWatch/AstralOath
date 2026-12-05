using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using PrefabUtility = AstralOath.Editor.NamePrefabs;
using Q = AstralOath.Editor.QuantityUiBuilder;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class ShopUiAuthor
    {
        const string Shop = "Assets/Game/Modules/Shop/Res/Prefab/";
        const string Common = "Assets/Game/Common/Res/";

        [MenuItem("Tools/商店/接入购买与详情")]
        public static void Generate()
        {
            Update(Shop + "ShopItem.prefab", ConfigureItem);
            Update(Shop + "ShopWindow.prefab", ConfigureNew);
        }

        [MenuItem("Tools/商店/校正目录外观")]
        public static void GenerateLook() => Update(Shop + "ShopWindow.prefab", ConfigureLook);

        static void Update(string path, Action<BindingMap> configure)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                configure(root.GetComponent<BindingMap>());
                foreach (var component in root.GetComponentsInChildren<Component>(true))
                    if (component && PrefabUtility.IsPartOfPrefabInstance(component)) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void ConfigureItem(BindingMap map)
        {
            var action = map.Require<GameButton>("action");
            var currency = action.transform.Find(NodeLabel.Path("Conquest points"));
            if (!currency || !currency.TryGetComponent<Image>(out var image)) throw new InvalidOperationException("Shop product's original currency image is missing.");
            Add(map, "currency", image);
            var face = map.Require<Image>("icon").rectTransform.parent as RectTransform;
            var ribbon = face.Find("CashBonus") as RectTransform;
            if (!ribbon)
            {
                ribbon = CommerceUiBuilder.Image(face, "CashBonus", "CashRibbon", Vector2.zero, new Vector2(215, 52), false).rectTransform;
                ribbon.anchorMin = ribbon.anchorMax = new Vector2(.5f, 1);
                ribbon.anchoredPosition = Vector2.zero;
                ribbon.GetComponent<Image>().type = Image.Type.Sliced;
                var caption = CommerceUiBuilder.Label(ribbon, "Caption", Vector2.zero, new Vector2(195, 44), 23, new Color32(255, 239, 35, 255));
                caption.fontStyle = FontStyles.Bold;
            }
            Add(map, "cashBonus", ribbon.gameObject);
            Add(map, "cashBonusLabel", ribbon.GetComponentInChildren<GameText>(true));
            ribbon.gameObject.SetActive(false);
        }

        public static void ConfigureNew(BindingMap map)
        {
            var root = (RectTransform)map.transform;
            var purchase = ChildPrefab(root, "Purchase", CommerceUiBuilder.PurchasePath);
            Add(map, "purchase", purchase.GetComponent<BindingMap>());
            purchase.SetActive(false);
            var tooltip = ChildPrefab(root, "ItemTooltip", Common + "Prefab/ItemTooltip.prefab");
            Add(map, "itemTooltip", tooltip.GetComponent<BindingMap>());
            tooltip.SetActive(false);
            var library = root.Find("CommerceArt") as RectTransform ?? Q.Box(root, "CommerceArt", Vector2.zero, Vector2.zero);
            var assets = new Dictionary<string, string>
            {
                ["friendship"]="Friendship", ["skystones"]="Skystones", ["leaf"]="Leaf", ["flags"]="Flags", ["energy"]="Energy", ["gold"]="Gold",
                ["quality1"]="ItemBase", ["quality3"]="ItemBlue", ["normal.energy"]="Energy", ["energy.leaf"]="Energy",
                ["energy.skystones"]="Energy", ["flags.friendship"]="FlagProduct", ["flags.skystones"]="FlagProduct",
                ["skystones.30"]="SkySmall", ["skystones.60"]="SkyThree", ["skystones.155"]="SkyPile", ["skystones.320"]="SkyBag",
                ["skystones.990"]="SkyCrate", ["skystones.1800"]="SkyCase", ["skystones.3800"]="SkyChest"
            };
            var sprites = new Dictionary<string, Image>();
            foreach (var asset in assets)
            {
                if (!sprites.TryGetValue(asset.Value, out var image))
                {
                    var existing = library.Find(asset.Value);
                    image = existing ? existing.GetComponent<Image>() : CommerceUiBuilder.Image(library, asset.Value, asset.Value, Vector2.zero, Vector2.one, true);
                    if (!image) throw new InvalidOperationException("Commerce art role changed: " + asset.Value);
                    sprites.Add(asset.Value, image);
                }
                // The original arena product already owns art.energy; its product illustration is not a currency token.
                Add(map, asset.Key == "energy" ? "art.currency.energy" : "art." + asset.Key, asset.Key == "normal.energy" || asset.Key == "energy.leaf" || asset.Key == "energy.skystones" ? RegularPurchaseArt.EnergyProduct(map, image, asset.Key) : image);
            }
            Add(map, "art.token_stamina", sprites["Energy"]);
            Add(map, "art.token_pvpkey", sprites["Flags"]);
            Add(map, "art.token_crystal", sprites["Skystones"]);
            Add(map, "art.conquest_point", map.Require<BindingMap>("item").Require<Image>("currency"));
            library.gameObject.SetActive(false);

            var money = map.Require<GameText>("balance").GetComponentInParent<BindingMap>().transform.parent as RectTransform;
            Add(map, "arenaCurrencies", money.gameObject);
            var commerceMoney = money.parent.Find("CommerceCurrencies") as RectTransform;
            if (!commerceMoney)
            {
                commerceMoney = Q.Box((RectTransform)money.parent, "CommerceCurrencies", money.anchoredPosition, money.sizeDelta);
                commerceMoney.anchorMin = money.anchorMin; commerceMoney.anchorMax = money.anchorMax; commerceMoney.pivot = money.pivot;
                var row = commerceMoney.gameObject.AddComponent<HorizontalLayoutGroup>();
                row.childAlignment = TextAnchor.MiddleRight; row.childControlWidth = row.childControlHeight = true;
                row.childForceExpandWidth = row.childForceExpandHeight = false; row.spacing = 3;
                commerceMoney.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                foreach (string key in new[] { "friendship", "energy", "leaf", "gold", "skystones" })
                {
                    var token = (GameObject)PrefabUtility.InstantiatePrefab(Q.Load<GameObject>(Common + "Prefab/TopBarToken.prefab"), commerceMoney);
                    token.name = char.ToUpperInvariant(key[0]) + key.Substring(1);
                    var bindings = token.GetComponent<BindingMap>();
                    bindings.Require<Image>("icon").sprite = sprites[assets[key]].sprite;
                    bindings.Require<GameObject>("plus").SetActive(key == "energy" || key == "skystones");
                    Add(map, "currency." + key, bindings);
                    if (key == "energy" || key == "skystones")
                    {
                        Add(map, key == "energy" ? "commerceEnergyShop" : "commerceSkyShop", bindings.Require<GameButton>("button"));
                    }
                }
            }
            Add(map, "commerceCurrencies", commerceMoney.gameObject);
            root.GetComponent<ShopLayout>().ConfigureCommerce(commerceMoney);
            commerceMoney.gameObject.SetActive(false);

            foreach (var rail in new[] { ("arena", "exchange"), ("normal", "store"), ("skystones", "charge") })
            {
                var slot = root.Find(NodeLabel.Path("Shop rail " + rail.Item2)) as RectTransform;
                if (!slot) throw new InvalidOperationException("Original shop rail is missing: " + rail.Item2);
                if (rail.Item2 == "exchange") Add(map, "exchange", slot.GetComponent<GameButton>() ?? Shortcut(slot, null));
                var selection = rail.Item2 == "exchange" ? slot.Find(NodeLabel.Path("Selected exchange")) as RectTransform : slot.Find("SelectedCommerce") as RectTransform;
                if (!selection)
                {
                    var original = root.Find(NodeLabel.Path("Shop rail exchange") + "/" + NodeLabel.Path("Selected exchange")).GetComponent<Image>();
                    var selectedImage = Q.Box(slot, "SelectedCommerce", Vector2.zero, slot.rect.size).gameObject.AddComponent<Image>();
                    selectedImage.sprite = original.sprite; selectedImage.type = original.type; selectedImage.raycastTarget = false;
                    selection = selectedImage.rectTransform;
                    selection.anchorMin = Vector2.zero; selection.anchorMax = Vector2.one;
                    selection.sizeDelta = new Vector2(slot.rect.width * .06f, 0);
                    selection.anchoredPosition = new Vector2(slot.rect.width * -.048f, 0);
                    selection.localScale = new Vector3(-1, 1, 1);
                    selection.SetAsFirstSibling();
                }
                Add(map, "selectedRail." + rail.Item1, selection.gameObject);
                Add(map, "railTitle." + rail.Item1, slot.Find(NodeLabel.Path("Title")).GetComponent<GameText>());
                Add(map, "railIcon." + rail.Item1, slot.Find(NodeLabel.Path("Icon")).GetComponent<Image>());
                selection.gameObject.SetActive(rail.Item1 == "arena");
            }
            foreach (string tab in new[] { "arena", "glory", "trials", "constellation" })
            {
                var original = root.Find(NodeLabel.Path("Exchange tab " + tab));
                if (!original) throw new InvalidOperationException("Original shop tab is missing: " + tab);
                Add(map, "arenaTab." + tab, original.gameObject);
            }
            var content = root.Find(NodeLabel.Path("Exchange content")) as RectTransform;
            var tabs = content.Find("NormalTabs") as RectTransform;
            if (!tabs)
            {
                tabs = Q.Box(content, "NormalTabs", new Vector2(0, -99), new Vector2(0, 109.8f));
                tabs.anchorMin = new Vector2(0, 1); tabs.anchorMax = new Vector2(1, 1); tabs.pivot = new Vector2(.5f, 1);
                var row = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
                row.childControlWidth = row.childControlHeight = true; row.childForceExpandWidth = row.childForceExpandHeight = true;
                for (int i = 0; i < 6; i++)
                {
                    var rect = Q.Box(tabs, "Tab" + i, Vector2.zero, Vector2.zero);
                    var element = rect.gameObject.AddComponent<LayoutElement>(); element.minWidth = element.preferredWidth = 0; element.flexibleWidth = 1;
                    var button = Shortcut(rect, null);
                    if (i == 0)
                    {
                        var selected = CommerceUiBuilder.Image(rect, "Selected", "TabSelected", Vector2.zero, Vector2.zero, false).rectTransform;
                        selected.anchorMin = Vector2.zero; selected.anchorMax = Vector2.one; selected.offsetMin = selected.offsetMax = Vector2.zero;
                    }
                    var label = CommerceUiBuilder.Label(rect, "Label", Vector2.zero, Vector2.zero, 27, i == 0 ? Color.white : (Color)new Color32(174, 179, 191, 202));
                    label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
                    label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
                    Add(map, "catalogTab" + i, button); Add(map, "catalogTabLabel" + i, label);
                }
            }
            Add(map, "normalTabs", tabs.gameObject); tabs.gameObject.SetActive(false);
            Add(map, "seasonNote", content.Find(NodeLabel.Path("Season information")).gameObject);
            Add(map, "seasonLabel", content.Find(NodeLabel.Path("Catalog edition")).gameObject);
            var note = content.Find("InspectionNote");
            if (!note)
            {
                var label = CommerceUiBuilder.Label(content, "InspectionNote", Vector2.zero, new Vector2(900, 56), 23, new Color32(240, 240, 240, 160), TextAlignmentOptions.MidlineLeft);
                var rect = label.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0, 0); rect.pivot = new Vector2(0, .5f);
                rect.anchoredPosition = new Vector2(18, 54);
                label.text = "";
                note = rect;
            }
            Add(map, "inspectionNote", note.gameObject); Add(map, "inspectionLabel", note.GetComponent<GameText>());
            note.gameObject.SetActive(false);
            ShopMotionAuthor.ConfigureNew(map);
            ConfigureLook(map);
            map.Validate();
        }

        public static void ConfigureLook(BindingMap map)
        {
            // Actual Frame80/94 game viewport excludes its144px recording gutter.
            // Keep both original routing identities; only one featured entry is shown.
            map.Require<GameButton>("featured1").gameObject.SetActive(true);
            map.Require<GameButton>("featured2").gameObject.SetActive(false);
            var rails = new[] { ("featured1", 240f), ("packages", 372f), ("charge", 504f),
                ("store", 636f), ("exchange", 768f), ("skin", 900f) };
            foreach (var (key, center) in rails)
            {
                var rect = (RectTransform)map.Require<GameButton>(key).transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -center * (1080f / 1200) + rect.sizeDelta.y * .5f);
            }
            // The separate event-shop entry already sits at the original lower edge.
            map.GetComponent<ShopLayout>().ConfigureNormalCatalog(map.Require<GameObject>("normalTabs"));

            var note = map.Require<GameText>("inspectionLabel");
            note.rectTransform.anchoredPosition = new Vector2(74, note.rectTransform.anchoredPosition.y);
            var original = map.Require<GameObject>("seasonNote").transform.Find(NodeLabel.Path("Information")).GetComponent<Image>();
            var found = note.transform.Find("Information");
            var info = found ? found.GetComponent<Image>() : Q.Box(note.rectTransform, "Information", Vector2.zero, new Vector2(34, 34)).gameObject.AddComponent<Image>();
            info.sprite = original.sprite; info.color = original.color; info.material = original.material;
            info.preserveAspect = true; info.raycastTarget = false;
            var icon = info.rectTransform;
            icon.anchorMin = icon.anchorMax = new Vector2(0, .5f);
            icon.pivot = Vector2.one * .5f; icon.anchoredPosition = new Vector2(-37, 0); icon.sizeDelta = new Vector2(34, 34);
        }

        // Called by the wallet builder only. Native HLG keeps the original leading
        // scales attached to the localized sentence instead of a guessed text width.
        public static void ConfigureWalletFooter(GameText footer, Sprite scales)
        {
            if (!scales) throw new InvalidOperationException("The original store-scales sprite is required.");
            var text = footer.rectTransform;
            var row = Q.Box((RectTransform)text.parent, "FooterRow", text.anchoredPosition, text.sizeDelta);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            layout.spacing = 9 * .79f;
            var icon = Q.Box(row, "Scales", Vector2.zero, new Vector2(34.76f, 34.76f)).gameObject.AddComponent<Image>();
            icon.sprite = scales; icon.preserveAspect = true; icon.raycastTarget = false;
            icon.color = new Color32(255, 236, 159, 229);
            icon.material = Q.Load<Material>(SourceOverlay.MaterialPath);
            var element = icon.gameObject.AddComponent<LayoutElement>();
            element.minWidth = element.preferredWidth = element.minHeight = element.preferredHeight = 34.76f;
            element.flexibleWidth = element.flexibleHeight = 0;
            text.SetParent(row, false);
        }

        // BindingMap references stay inside the purchase hierarchy. These four
        // inactive Image references carry source sprites, never duplicate buttons.
        public static void ConfigurePurchaseSkins(BindingMap map)
        {
            var root = (RectTransform)map.transform;
            var found = root.Find("PurchaseSkins");
            var library = found ? (RectTransform)found : Q.Box(root, "PurchaseSkins", Vector2.zero, Vector2.zero);
            foreach (var style in new[] { ("cashCancel", "Gold/CancelButton.prefab"), ("cashConfirm", "GreenCost/ConfirmButton.prefab") })
            {
                var button = Q.Load<GameObject>(Common + "Prefab/Styles/" + style.Item2).GetComponent<BindingMap>().Require<GameButton>("button");
                SpriteRef(style.Item1 + "Skin", ((Image)button.targetGraphic).sprite);
                SpriteRef(style.Item1 + "Pressed", button.spriteState.pressedSprite);
            }
            library.gameObject.SetActive(false);

            void SpriteRef(string key, Sprite sprite)
            {
                if (!sprite) throw new InvalidOperationException("Purchase source skin is missing: " + key);
                string name = char.ToUpperInvariant(key[0]) + key.Substring(1);
                var existing = library.Find(name);
                var image = existing ? existing.GetComponent<Image>() : Q.Box(library, name, Vector2.zero, Vector2.one).gameObject.AddComponent<Image>();
                image.sprite = sprite; image.raycastTarget = false;
                // Cash uses the unscaled native _btn_gold/_btn_green cap table;
                // regular round buttons keep their original .53 source scale.
                image.pixelsPerUnitMultiplier = 1;
                Add(map, key, image);
            }
        }

        static GameObject ChildPrefab(RectTransform parent, string name, string path)
        {
            var child = parent.Find(name);
            if (child) return child.gameObject;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(Q.Load<GameObject>(path), parent);
            instance.name = name;
            return instance;
        }

        static GameButton Shortcut(RectTransform parent, string name)
        {
            var rect = name == null ? parent : CommerceUiBuilder.Fill(parent, name);
            var image = rect.GetComponent<Image>() ?? rect.gameObject.AddComponent<Image>(); image.color = Color.clear;
            var button = rect.GetComponent<GameButton>() ?? rect.gameObject.AddComponent<GameButton>();
            button.targetGraphic = image; button.transition = Selectable.Transition.None;
            return button;
        }

        static void Add(BindingMap map, string key, Object value)
        {
            if (!value) throw new InvalidOperationException("Commerce binding is missing: " + key);
            var data = new SerializedObject(map); var entries = data.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key)
                {
                    if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("component").objectReferenceValue != value)
                        throw new InvalidOperationException("Commerce binding ownership changed: " + key);
                    return;
                }
            int index = entries.arraySize++;
            var entry = entries.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("key").stringValue = key;
            entry.FindPropertyRelative("component").objectReferenceValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
