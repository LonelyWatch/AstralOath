using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Shop;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using PrefabUtility = AstralOath.Editor.NamePrefabs;
using Object = UnityEngine.Object;
using Q = AstralOath.Editor.QuantityUiBuilder;

namespace AstralOath.Editor
{
    public static class CommerceUiBuilder
    {
        public const string WalletPath = "Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab";
        public const string PurchasePath = "Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab";
        internal const string ArtPath = "Assets/Game/Modules/Shop/Res/Textures/Commerce/";
        const string Common = "Assets/Game/Common/Res/";
        static TMP_FontAsset Font => Q.Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");

        [MenuItem("Tools/商店/生成购买弹层")]
        public static void GenerateDialogs()
        {
            PopupUiBuilder.Generate();
            GenerateWallet();
            Save(BuildPurchase(), PurchasePath);
            UIViewRegistry.ValidatePrefab<ShopPurchase>(Q.Load<GameObject>(PurchasePath));
        }

        public static void GenerateWallet()
        {
            Save(BuildWallet(), WalletPath);
            UIViewRegistry.ValidatePrefab<WalletBuy>(Q.Load<GameObject>(WalletPath));
        }

        static GameObject BuildWallet()
        {
            var root = Root("WalletBuy", .55f);
            var native = Native((RectTransform)root.transform, "NativeContent");
            Backdrop((RectTransform)root.transform, 110.5f, 499, 110.5f);
            native.SetAsLastSibling(); // The backdrop is behind every foreground control, including nested buttons.
            var bindings = new List<(string Key, Object Value)>();
            var title = PopupUiBuilder.Title(native, new Vector2(0, 200.5f), new Vector2(600, 48));
            Rule(native, new Vector2(0, 165.5f), 640);
            bindings.Add(("title", title));
            var instruction = Label(native, "Instruction", new Vector2(0, 117), new Vector2(850, 44), 20, new Color32(180, 180, 180, 255));
            instruction.fontSharedMaterial = Font.material; // Original text_disc has no outline.
            bindings.Add(("instruction", instruction));
            Image(native, "ProductShade", "ProductShade", new Vector2(0, -12), new Vector2(1161, 161), false).color = new Color32(105, 183, 255, 38);
            var line = Q.Box(native, "ChoiceDivider", new Vector2(0, -12.5f), new Vector2(127, 4)).gameObject.AddComponent<Image>();
            line.sprite = Q.Load<Sprite>("Assets/Game/Common/Res/Textures/Popup/ZTileBar.png");
            line.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
            line.color = new Color32(255, 255, 255, 102);
            line.raycastTarget = false;
            const float tileCenterY = 14f;
            for (int i = 0; i < 2; i++)
            {
                var choice = Q.Box(native, "Option" + i, new Vector2(i == 0 ? -140 : 140, -14), new Vector2(236, 132));
                var surface = choice.gameObject.AddComponent<Image>(); surface.color = Color.clear;
                var button = choice.gameObject.AddComponent<GameButton>(); button.targetGraphic = surface;
                button.transition = Selectable.Transition.None;
                var selected = Image(choice, "Selected", "Selection", Vector2.zero, new Vector2(236, 132), false);
                selected.type = UnityEngine.UI.Image.Type.Sliced;
                bindings.Add(("selected" + i, selected.gameObject)); bindings.Add(("option" + i, button));
                PopupUiBuilder.Exchange(choice, new Vector2(0, tileCenterY));
                for (int slot = 0; slot < 2; slot++)
                {
                    string key = slot == 0 ? "cost" : "grant";
                    var frame = Image(choice, key == "cost" ? "CostFrame" : "GrantFrame", "ItemBase", new Vector2(slot == 0 ? -64 : 64, tileCenterY), new Vector2(96, 96), true);
                    var icon = Image(frame.rectTransform, "Icon", slot == 0 ? "Friendship" : "Flags", Vector2.zero, new Vector2(84, 84), true);
                    bindings.Add((key + "Frame" + i, frame));
                    bindings.Add((key + "Icon" + i, icon));
                    // Keep the displayed count baseline aligned while moving the card art down.
                    var count = WalletLabel(frame.rectTransform, key == "cost" ? "Cost" : "Grant", new Vector2(-1, 12), new Vector2(92, 35), 24, Color.white);
                    count.rectTransform.anchorMin = count.rectTransform.anchorMax = new Vector2(.5f, 0);
                    bindings.Add((key + i, count));
                }
                bindings.Add(("owned" + i, WalletLabel(choice, "Owned", new Vector2(0, -49), new Vector2(220, 30), 20, new Color32(107, 193, 27, 255))));
            }
            var footer = Label(native, "Footer", new Vector2(0, -126), new Vector2(720, 36), 19, new Color32(234, 210, 130, 255));
            ShopUiAuthor.ConfigureWalletFooter(footer, Q.Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Tower/IconMenuStore.png"));
            bindings.Add(("footer", footer));
            var cancel = SharedButton(native, "Cancel", "RoundedGold", new Vector2(-107.18f, -192.58f), new Vector2(205.64f, 67.84f));
            var confirm = SharedButton(native, "Confirm", "Green", new Vector2(106.82f, -192.58f), new Vector2(205.64f, 67.84f));
            bindings.Add(("cancel", cancel.Require<GameButton>("button"))); bindings.Add(("cancelLabel", cancel.Require<GameText>("label")));
            bindings.Add(("confirm", confirm.Require<GameButton>("button"))); bindings.Add(("confirmLabel", confirm.Require<GameText>("label")));
            bindings.Add(("status", Label(native, "Status", new Vector2(0, -232), new Vector2(940, 28), 17, Mist)));
            var library = Q.Box(native, "ArtLibrary", Vector2.zero, Vector2.zero);
            foreach (var entry in new[] { ("friendship", "Friendship"), ("skystones", "Skystones"), ("leaf", "Leaf"), ("flags", "Flags"), ("energy", "Energy") })
            {
                bindings.Add(("art." + entry.Item1, Image(library, entry.Item2, entry.Item2, Vector2.zero, Vector2.one, true)));
                // item_token original grades: crystal/light3; friendpoint/pvpkey/stamina1.
                bindings.Add(("frame." + entry.Item1, Image(library, entry.Item2 + "Frame", entry.Item1 == "skystones" || entry.Item1 == "leaf" ? "ItemBlue" : "ItemBase", Vector2.zero, Vector2.one, true)));
            }
            library.gameObject.SetActive(false);
            bindings.Add(("messageChrome",ArenaUiBuilder.CreateShopToast((RectTransform)root.transform)));
            Q.Bind(root, bindings.ToArray());
            root.SetActive(false);
            return root;
        }

        static GameObject BuildPurchase()
        {
            var root = Root("ShopPurchase", .70f);
            var bindings = new List<(string Key, Object Value)>();
            var regular = Fill((RectTransform)root.transform, "Regular");
            var background = Backdrop(regular, 109, 460, 151);
            bindings.Add(("regular", regular.gameObject));
            bindings.Add(("regularTop", background.Top)); bindings.Add(("regularFrame", background.Frame)); bindings.Add(("regularBottom", background.Bottom));
            var content = Native(regular, "RegularContent");
            Rule(content, new Vector2(0, 168), 640);
            bindings.Add(("instruction", Label(content, "Instruction", new Vector2(0, 123), new Vector2(755 * .83f, 86 * .83f), 20, Mist)));
            Image(content, "ProductShade", "ProductShade", new Vector2(0, 8.5f), new Vector2(989, 141), false).color = new Color32(105, 183, 255, 38);
            var product = Image(content, "Product", "Energy", new Vector2(-97, 8), new Vector2(108, 108), true);
            bindings.Add(("icon", product));
            bindings.Add(("kind", Label(content, "Kind", new Vector2(117, 31), new Vector2(230, 25), 18, new Color32(179, 202, 196, 255), TextAlignmentOptions.MidlineLeft)));
            bindings.Add(("name", Label(content, "Name", new Vector2(159, 6), new Vector2(314, 45), 22, Color.white, TextAlignmentOptions.MidlineLeft)));
            bindings.Add(("remaining", Label(content, "Remaining", new Vector2(159, -31), new Vector2(314, 30), 19, Mist, TextAlignmentOptions.MidlineLeft)));
            var quantity = (GameObject)PrefabUtility.InstantiatePrefab(Q.Load<GameObject>(Q.PrefabPath), content);
            quantity.name = "QuantitySelect";
            Place((RectTransform)quantity.transform, new Vector2(0, -134), new Vector2(620, 110));
            quantity.SetActive(false);
            bindings.Add(("quantity", quantity.GetComponent<BindingMap>()));
            // Product descriptions are shown by the existing item inspector, not placed over the quantity controls.
            var description = Label(content, "Description", new Vector2(0, 8), new Vector2(640, 60), 18, Mist);
            description.gameObject.SetActive(false); bindings.Add(("description", description));

            var cash = Fill((RectTransform)root.transform, "Cash");
            var cashContent = Native(cash, "CashContent");
            bindings.Add(("cash", cash.gameObject));
            var cashFrame = Image(cashContent, "CashFrame", "CashFrame", new Vector2(0, 28), new Vector2(850, 596), false);
            cashFrame.type = UnityEngine.UI.Image.Type.Sliced;
            cashFrame.material = Q.Load<Material>(SourceOverlay.MaterialPath);
            Rule(cashContent, new Vector2(0, 250), 782);
            var cashProduct = Image(cashContent, "CashProduct", "SkySmall", new Vector2(-255, 140), new Vector2(224, 198), true);
            bindings.Add(("cashProduct", cashProduct));
            var cashDescription = Label(cashContent, "CashDescription", new Vector2(-255, 12), new Vector2(288, 74), 17, Mist, TextAlignmentOptions.TopLeft);
            cashDescription.enableWordWrapping = true;
            bindings.Add(("cashDescription", cashDescription));
            for (int i = 0; i < 2; i++)
            {
                float y = i == 0 ? 194 : 88;
                var row = Q.Box(cashContent, "Reward" + i, new Vector2(160, y), new Vector2(500, 106));
                var rowImage = row.gameObject.AddComponent<Image>();
                Color rowTint = new Color32(105, 183, 255, 25);
                rowImage.color = rowTint;
                rowImage.material = Q.Load<Material>(SourceOverlay.MaterialPath);
                rowImage.raycastTarget = false;
                rowImage.sprite = Q.Load<Sprite>(ArtPath + "RewardBase.png"); rowImage.type = UnityEngine.UI.Image.Type.Sliced;
                if (i == 0)
                {
                    Image(row, "BonusLeft", "BonusLeft", new Vector2(-135, 0), new Vector2(215, 100), false).material = Q.Load<Material>(SourceOverlay.MaterialPath);
                    var right = Image(row, "BonusRight", "BonusRight", new Vector2(142, 0), new Vector2(215, 100), false);
                    right.rectTransform.localScale = new Vector3(-1, 1, 1); // Original deco_r has flipX=true.
                    right.material = Q.Load<Material>(SourceOverlay.MaterialPath);
                    bindings.Add(("bonusRow", row.gameObject));
                }
                var reward = CashPurchaseArt.CreateRewardCard(row);
                if (i == 0) Image(row, "BonusBadge", "BonusBadge", new Vector2(-226, 37), new Vector2(42, 42), true);
                bindings.Add(("cashKind" + i, Label(row, "Kind", new Vector2(-75, 34), new Vector2(160, 23), 17, Mist, TextAlignmentOptions.MidlineLeft)));
                bindings.Add(("cashName" + i, Label(row, "Name", new Vector2(-10, 10), new Vector2(290, 46), 21, Color.white, TextAlignmentOptions.MidlineLeft)));
                bindings.Add(("cashCount" + i, reward.Require<GameText>("stat")));
            }
            cash.gameObject.SetActive(false);
            var controls = Native((RectTransform)root.transform, "Controls");
            bindings.Add(("title", PopupUiBuilder.Title(controls, new Vector2(0, 205), new Vector2(720, 48))));
            var cancel = SharedButton(controls, "Cancel", "RoundedGold", new Vector2(-159.18f, -152.08f), new Vector2(205.64f, 67.84f));
            var confirm = SharedButton(controls, "Confirm", "GreenCost", new Vector2(109.025f, -152.08f), new Vector2(310.05f, 67.84f));
            CommonButtonAuthor.ExcludeDefault(confirm.Require<GameButton>("button"));
            bindings.Add(("cancel", cancel.Require<GameButton>("button"))); bindings.Add(("cancelLabel", cancel.Require<GameText>("label")));
            bindings.Add(("confirm", confirm.Require<GameButton>("button"))); bindings.Add(("confirmLabel", confirm.Require<GameText>("label")));
            bindings.Add(("price", confirm.Require<GameText>("cost"))); bindings.Add(("costPlate", confirm.Require<Image>("costPlate")));
            bindings.Add(("currencyIcon", confirm.Require<Image>("costIcon")));
            bindings.Add(("status", Label(controls, "Status", new Vector2(0, -278), new Vector2(940, 28), 16, Mist)));
            bindings.Add(("messageChrome",ArenaUiBuilder.CreateShopToast((RectTransform)root.transform)));
            Q.Bind(root, bindings.ToArray());
            CashPurchaseArt.ConfigureNew(root.GetComponent<BindingMap>());
            ShopUiAuthor.ConfigurePurchaseSkins(root.GetComponent<BindingMap>());
            RegularPurchaseArt.ConfigureNew(root.GetComponent<BindingMap>());
            new ShopPurchase(root.GetComponent<BindingMap>()).SetPresentation(false, false);
            root.SetActive(false);
            return root;
        }

        static Color Mist => new Color32(185, 191, 193, 255);
        static GameObject Root(string name, float dim)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            var rect = (RectTransform)root.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.sizeDelta = Vector2.zero;
            root.GetComponent<Image>().color = new Color(0, 0, 0, dim);
            root.GetComponent<Image>().material = Q.Load<Material>(SourceOverlay.MaterialPath);
            return root;
        }

        internal static RectTransform Fill(RectTransform parent, string name)
        {
            var rect = Q.Box(parent, name, Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        static RectTransform Native(RectTransform parent, string name)
        {
            var content = Q.Box(parent, name, Vector2.zero, new Vector2(1280, 720));
            content.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var scale = parent.gameObject.AddComponent<AuthoredHeightLayout>();
            var data = new SerializedObject(scale);
            data.FindProperty("content").objectReferenceValue = content;
            data.FindProperty("authoredHeight").floatValue = 720;
            data.ApplyModifiedPropertiesWithoutUndo();
            return content;
        }

        static (LayoutElement Top, LayoutElement Frame, LayoutElement Bottom) Backdrop(RectTransform root, float top, float height, float bottom)
        {
            var map = PopupUiBuilder.Backdrop(root, top, height, bottom);
            return (map.Require<LayoutElement>("top"), map.Require<LayoutElement>("frame"), map.Require<LayoutElement>("bottom"));
        }

        static void Rule(RectTransform parent, Vector2 position, float width)
        {
            PopupUiBuilder.Rule(parent, position, width);
        }

        internal static Image Image(RectTransform parent, string name, string art, Vector2 position, Vector2 size, bool aspect)
        {
            var image = Q.Box(parent, name, position, size).gameObject.AddComponent<Image>();
            string path = art == "Leaf" ? "Assets/Game/Common/Res/Textures/ItemIcon/TokenLight.png" : ArtPath + art + ".png";
            image.sprite = Q.Load<Sprite>(path); image.preserveAspect = aspect; image.raycastTarget = false;
            return image;
        }

        internal static GameText Label(RectTransform parent, string name, Vector2 position, Vector2 size, float fontSize, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var text = Q.Text(parent, name, Font, position, size, fontSize);
            text.color = color; text.alignment = alignment;
            // Original title tables use a white stroke; body/counter tables use RGB26.
            text.fontSharedMaterial = Q.Load<Material>(Common + "Materials/" + (name == "Title" ? "RewardTitle" : "RoundCaption") + ".mat");
            return text;
        }

        static GameText WalletLabel(RectTransform parent, string name, Vector2 position, Vector2 size, float fontSize, Color color)
        {
            var text = Label(parent, name, position, size, fontSize, color);
            // Actual private .09/.10 probes select .09 for the closest counter ink;
            // this local preset keeps the original EpicSeven atlas and leaves RoundCaption unchanged.
            text.fontSharedMaterial = Q.Load<Material>(Common + "Materials/PopupCount.mat");
            return text;
        }

        static BindingMap SharedButton(RectTransform parent, string name, string style, Vector2 position, Vector2 size)
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(Q.Load<GameObject>(PopupUiBuilder.ButtonPath(style)), parent);
            root.name = name; Place((RectTransform)root.transform, position, size);
            var map = root.GetComponent<BindingMap>();
            map.Require<GameText>("label").fontSize = 20;
            if (style == "GreenCost") map.Require<GameText>("cost").fontSize = 23;
            PrefabUtility.RecordPrefabInstancePropertyModifications(root.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(map.Require<GameText>("label"));
            return map;
        }

        static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }

        static void Save(GameObject root, string path)
        {
            try
            {
                foreach (var component in root.GetComponentsInChildren<Component>(true))
                    if (component && PrefabUtility.IsPartOfPrefabInstance(component))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
