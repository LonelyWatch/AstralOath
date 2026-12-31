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

        [MenuItem("Tools/商店/更新赛季兑换行")]
        public static void GenerateSeason() => Update(Shop + "ShopWindow.prefab", ConfigureSeasonDirectory);

        [MenuItem("Tools/商店/更新购买与赛季装备目录")]
        public static void GeneratePurchaseAndSeasonDirectory()
        {
            Update(Shop + "ShopPurchase.prefab", ConfigureRegularPurchase);
            Update(Shop + "ShopWindow.prefab", ConfigureSeasonDirectory);
        }

        static void ConfigureRegularPurchase(BindingMap map)
        {
            var overlay = Q.Load<Material>(SourceOverlay.MaterialPath);
            var shade = map.Require<Image>("icon").transform.parent.Find("ProductShade").GetComponent<Image>();
            shade.material = overlay;
            shade.color = new Color32(95,169,255,51);
            var plate = map.Require<Image>("costPlate");
            plate.material = overlay;
            plate.color = new Color32(255,255,255,155);
            plate.pixelsPerUnitMultiplier = .84f;
            var price = map.Require<GameText>("price");
            price.fontSize = 20;
            price.enableAutoSizing = true;
            price.fontSizeMax = 20;
            price.fontSizeMin = 14;
        }

        [MenuItem("Tools/商店/更新商品目录与升级礼包")]
        public static void GenerateCatalog()
        {
            Update(Shop+"ShopPurchase.prefab",ConfigureCatalogPurchase);
            Update(Shop+"ShopItem.prefab",ConfigureCatalogItem);
            Update(Shop+"ShopWindow.prefab",ConfigureCatalog);
        }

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
            ConfigureCatalogItem(map);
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
            ConfigureCatalog(map);
            map.Validate();
        }

        public static void ConfigureLook(BindingMap map)
        {
            // Actual Frame80/94 game viewport excludes its144px recording gutter.
            // Keep the original routing identities. This client has no featured feed.
            map.Require<GameButton>("featured1").gameObject.SetActive(false);
            map.Require<GameButton>("featured2").gameObject.SetActive(false);
            var rails = new[] { ("packages", 240f), ("charge", 372f),
                ("store", 504f), ("exchange", 636f), ("skin", 768f), ("events",900f) };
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
            ConfigureCatalogPurchase(map);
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

        const string Textures="Assets/Game/Modules/Shop/Res/Textures/";
        const string Inventory="Assets/Game/Modules/Home/Res/Textures/Inventory/";

        static RectTransform Region(RectTransform parent,string key,float x,float y,float w,float h)
        {
            var name=NodeLabel.Format(key);
            var rect=parent.Find(name) as RectTransform ?? Q.Box(parent,name,Vector2.zero,Vector2.zero);
            rect.anchorMin=new Vector2(x,1-y-h);
            rect.anchorMax=new Vector2(x+w,1-y);
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            return rect;
        }

        static Image Picture(RectTransform rect,Sprite sprite)
        {
            var image=rect.GetComponent<Image>()??rect.gameObject.AddComponent<Image>();
            image.sprite=sprite;image.raycastTarget=false;image.preserveAspect=true;
            return image;
        }

        static void Dot(BindingMap map,RectTransform parent,string key,float x,float y)
        {
            var badge=ChildPrefab(parent,key,Common+"Prefab/NotificationBadge.prefab");
            var rect=(RectTransform)badge.transform;
            rect.anchorMin=rect.anchorMax=new Vector2(x,y);
            rect.pivot=new Vector2(1,.5f); rect.sizeDelta=new Vector2(34,34);
            float scale=key=="availableDot"?1.29f:1.45f;
            rect.localScale=Vector3.one*scale;
            rect.anchoredPosition=new Vector2(17*scale,0);
            Add(map,key,badge.GetComponent<BindingMap>());
            badge.SetActive(false);
        }

        // The directory has a second dimmer above the ordinary shop confirmation.
        // Keep it on the dismiss surface so closing the directory restores the shop.
        static void ConfigureDirectoryShade(GameButton dismiss)
        {
            dismiss.image.material = Q.Load<Material>(SourceOverlay.MaterialPath);
            dismiss.image.color = new Color32(0, 0, 0, 221);
        }

        // shop goods list, 09:22–09:29. All positions use the original 720-high space.
        static void ConfigureSeasonDirectory(BindingMap map)
        {
            var modal = (RectTransform)map.Require<GameObject>("modal").transform;
            var priceSkin = Q.Load<GameObject>(Shop+"ShopPurchase.prefab").GetComponent<BindingMap>().Require<Image>("costPlate");
            var overlay = Q.Load<Material>(SourceOverlay.MaterialPath);
            var outlined = Q.Load<Material>(Common+"Materials/RewardCount.mat");
            var captionInk = Q.Load<Material>(Common+"Materials/RoundCaption.mat");
            if (modal.Find("SeasonDirectory"))
            {
                var existing=map.Require<BindingMap>("seasonDirectory");
                ConfigureDirectoryShade(existing.Require<GameButton>("dismiss"));
                var old=existing.transform.Find("Surface/Detail");
                if(old)
                {
                    var entries=new SerializedObject(existing);
                    var list=entries.FindProperty("entries");
                    for(int n=list.arraySize-1;n>=0;n--)
                    {
                        var field=list.GetArrayElementAtIndex(n).FindPropertyRelative("component").objectReferenceValue;
                        var t=field is GameObject go ? go.transform : (field as Component)?.transform;
                        if(t && (t==old || t.IsChildOf(old))) list.DeleteArrayElementAtIndex(n);
                    }
                    entries.ApplyModifiedPropertiesWithoutUndo();
                    Object.DestroyImmediate(old.gameObject);
                }
                Wallet(existing);
                for(int i=0;i<6;i++) PriceRow(existing.Require<BindingMap>("piece"+i),i);
                return;
            }
            var layer = Region(modal,"SeasonDirectory",0,0,1,1);
            var catalog = Component<BindingMap>(layer);
            Add(map,"seasonDirectory",catalog);
            var dismiss = Shortcut(Region(layer,"Dismiss",0,0,1,1),null);
            ConfigureDirectoryShade(dismiss);
            Add(catalog,"dismiss",dismiss);
            var surface = Box(layer,"Surface",0,0,1280,720);
            var scaler = new SerializedObject(Component<AuthoredHeightLayout>(layer));
            scaler.FindProperty("content").objectReferenceValue=surface;
            scaler.FindProperty("authoredHeight").floatValue=720;
            scaler.ApplyModifiedPropertiesWithoutUndo();
            var frame = Art(surface,"Frame",Textures+"Standalone/Commerce/CashFrame.png",0,10,930,633,true);
            frame.raycastTarget=true;
            var subdued = new Color32(181,183,184,255);
            var accent = new Color32(217,77,36,255);
            Add(catalog,"title",Label(surface,"Title",-254,282,320,44,26,Color.white));
            Art(surface,"Rule",Common+"Textures/Popup/Rule.png",0,253,858,11,true).color=new Color(1,1,1,.57f);
            var funds = Picture(Box(surface,"Currency",355,283,40,40),map.Require<Image>("art.conquest_point").sprite);
            Add(catalog,"currency",funds);
            Add(catalog,"balance",Label(surface,"Balance",396,282,44,34,22,Color.white,TextAlignmentOptions.MidlineRight));
            Add(catalog,"closeLabel",Label(surface,"CloseLabel",0,-333,300,42,17,new Color32(145,149,151,255),TextAlignmentOptions.Center));
            var viewport=Box(surface,"Equipment",0,-24,794,548);
            var hit=Picture(viewport,null);
            hit.color=Color.clear;
            hit.raycastTarget=true;
            Component<RectMask2D>(viewport);
            var scroll=Component<ScrollRect>(viewport);
            scroll.horizontal=false;
            scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity=48;
            scroll.viewport=viewport;
            var rows=Box(viewport,"Rows",0,0,0,6*194);
            rows.anchorMin=Vector2.up;
            rows.anchorMax=Vector2.one;
            rows.pivot=new Vector2(.5f,1);
            scroll.content=rows;
            Add(catalog,"equipment",scroll);
            var track=Box(viewport,"Track",388,0,12,524);
            var thumb=Region(track,"Thumb",0,0,1,1);
            var ink=Picture(thumb,Q.Load<Sprite>("Assets/Game/Modules/Home/Res/Help/UI/HelpScrollThumb.png"));
            ink.type=Image.Type.Sliced;
            ink.preserveAspect=false;
            ink.color=new Color32(52,65,87,102);
            ink.material=overlay;
            var bar=Component<Scrollbar>(track);
            bar.direction=Scrollbar.Direction.BottomToTop;
            bar.transition=Selectable.Transition.None;
            bar.interactable=false;
            bar.handleRect=thumb;
            bar.targetGraphic=ink;
            scroll.verticalScrollbar=bar;
            Wallet(catalog);

            var library=Box(surface,"SeasonArt",0,0,0,0);
            var sets=new[]{"SetImmunity","SetCounter","SetPenetration","SetInjury","SetDestruction","SetAttack",
                "IconSetSpeed","SetHit","IconSetCri","SetResistance","SetHealth"};
            var slots=new[]{"Weapon","Helm","Armor","Neck","Ring","Boot"};
            for(int i=0;i<sets.Length;i++)
            {
                var stock=Component<BindingMap>(Box(library,"Season"+i,0,0,0,0));
                Add(catalog,"season"+i,stock);
                var parent=(RectTransform)stock.transform;
                Add(stock,"set",Art(parent,"Set",Common+"Textures/Formation/Controls/"+sets[i]+".png",0,0,1,1));
                for(int j=0;j<slots.Length;j++)
                    Add(stock,"slot"+j,Art(parent,slots[j],Textures+"Arena/Season"+i+slots[j]+".png",0,0,1,1));
            }
            library.gameObject.SetActive(false);
            for(int i=0;i<6;i++)
            {
                var line=Box(rows,"Piece"+i,0,-94-194*i,770,194);
                line.anchorMin=line.anchorMax=new Vector2(.5f,1);
                var row=Component<BindingMap>(line);
                Add(catalog,"piece"+i,row);
                var inspect=Shortcut(Box(line,"Inspect",-124,0,510,165),null);
                Add(row,"inspect",inspect);
                Icon(line,row,-315,0,"icon","set");
                Add(row,"sale",Picture(Box(line,"Sale",-353,40,44,44),null));
                var divide=Art(line,"Divider",Textures+"Commerce/CashDivider.png",-227,0,110,4,true);
                divide.rectTransform.localEulerAngles=new Vector3(0,0,90);
                divide.color=new Color(1,1,1,.5f);
                Add(row,"kind",Label(line,"Kind",-36,37,332,32,18,accent));
                Add(row,"name",Label(line,"Name",-36,5,332,36,23,Color.white));
                Add(row,"season",Label(line,"Season",-36,-31,332,32,18,subdued));
                Add(row,"setName",Label(line,"SetName",287,30,180,34,19,Color.white,TextAlignmentOptions.Center));
                var action=ChildPrefab(line,"DetailButton",Common+"Prefab/Styles/Green/ConfirmButton.prefab").GetComponent<BindingMap>();
                var rect=(RectTransform)action.transform;
                rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
                rect.anchoredPosition=new Vector2(287,-25);
                rect.sizeDelta=new Vector2(190,60);
                var caption=action.Require<GameText>("label");
                caption.fontSize=19;
                Add(row,"action",action.Require<GameButton>("button"));
                Add(row,"actionLabel",caption);
                PriceRow(row,i);
            }

            layer.gameObject.SetActive(false);

            void Wallet(BindingMap owner)
            {
                // Only the backdrop uses the display transfer. Labels and item art retain their own ink.
                var background=owner.transform.Find("Surface/Frame").GetComponent<Image>();
                SourceOverlay.ApplyBackdrop(background);
                background.rectTransform.sizeDelta=new Vector2(930,630);
                background.rectTransform.anchoredPosition=new Vector2(0,9.5f);
                background.color=new Color32(237,239,236,255);
                owner.Require<Image>("currency").rectTransform.sizeDelta=new Vector2(55,55);
                var title=owner.Require<GameText>("title");
                title.fontSharedMaterial=outlined;
                title.rectTransform.anchoredPosition=new Vector2(-255.5f,282);
                title.fontSizeMax=26.5f;
                owner.Require<GameText>("balance").fontSharedMaterial=outlined;
                owner.Require<GameText>("closeLabel").fontSharedMaterial=captionInk;
                var bar=owner.Require<ScrollRect>("equipment").verticalScrollbar;
                bar.GetComponent<RectTransform>().anchoredPosition=new Vector2(389,0);
                bar.targetGraphic.color=new Color32(52,65,87,26);
            }

            // 09:22.4, converted to the directory's 720-high design surface.
            void PriceRow(BindingMap row,int index)
            {
                var line=(RectTransform)row.transform;
                var action=(RectTransform)row.Require<GameButton>("action").transform;
                line.anchoredPosition=new Vector2(0,-91-194*index);
                var tile=(RectTransform)line.Find("Tile");
                tile.sizeDelta=new Vector2(100,100);
                row.Require<Image>("icon").rectTransform.sizeDelta=new Vector2(70,70);
                var set=row.Require<Image>("set").rectTransform;
                set.anchoredPosition=new Vector2(-281,-28);
                set.sizeDelta=new Vector2(42,42);
                var level=Label(line,"Level",-337,31,35,21,15,new Color32(255,221,128,255));
                level.transform.SetSiblingIndex(row.Require<Image>("sale").transform.GetSiblingIndex());
                Add(row,"level",level);
                // Keep the source green button's 1:1 nine-slice corners rather than the large confirm style.
                var button=row.Require<GameButton>("action").image;
                button.type=Image.Type.Sliced;
                button.pixelsPerUnitMultiplier=1;
                action.anchoredPosition=new Vector2(288.5f,-27);
                action.sizeDelta=new Vector2(190,61);
                var caption=row.Require<GameText>("actionLabel");
                caption.margin=new Vector4(80,0,0,12);
                caption.fontSharedMaterial=captionInk;
                row.Require<GameText>("setName").gameObject.SetActive(false);
                var kind=row.Require<GameText>("kind");
                kind.color=new Color32(239,61,30,255);
                kind.rectTransform.sizeDelta=new Vector2(138,32);
                kind.rectTransform.anchoredPosition=new Vector2(-134.5f,36);
                kind.fontSharedMaterial=outlined;
                var limit=row.Require<GameText>("season");
                limit.fontSharedMaterial=outlined;
                limit.rectTransform.anchoredPosition=new Vector2(-36.5f,-32);
                limit.fontSizeMax=limit.fontSize=19;
                var name=row.Require<GameText>("name");
                name.fontSharedMaterial=outlined;
                name.fontSizeMax=name.fontSize=24;
                Plate(Box(line,"PricePlate",288,30,188,50),.31f);
                var currency=Picture(Box(line,"PriceIcon",221,30,50,50),map.Require<Image>("art.conquest_point").sprite);
                Add(row,"currency",currency);
                var price=Label(line,"Price",302,28,125,38,20,Color.white,TextAlignmentOptions.MidlineRight);
                price.fontSharedMaterial=outlined;
                Add(row,"price",price);
                Plate(Box(action,"QuotaPlate",-44,3,83,47),.57f);
                var stock=Label(action,"Stock",-43,3,70,36,19,new Color32(255,214,80,255),TextAlignmentOptions.Center);
                stock.fontSharedMaterial=outlined;
                Add(row,"stock",stock);

                void Plate(RectTransform rect,float opacity)
                {
                    var image=Picture(rect,priceSkin.sprite);
                    image.type=Image.Type.Sliced;
                    image.preserveAspect=false;
                    image.material=overlay;
                    image.pixelsPerUnitMultiplier=priceSkin.pixelsPerUnitMultiplier;
                    image.color=new Color(1,1,1,opacity);
                }
            }
            void Icon(RectTransform parent,BindingMap owner,float x,float y,string icon,string set)
            {
                Art(parent,"Tile",Inventory+"Equipment/ItembgEquip5.png",x,y,94,94);
                Add(owner,icon,Picture(Box(parent,"Icon",x,y,80,80),null));
                Add(owner,set,Picture(Box(parent,"Set",x+35,y-28,37,37),null));
            }
            T Component<T>(RectTransform rect) where T:UnityEngine.Component =>
                rect.GetComponent<T>()??rect.gameObject.AddComponent<T>();
            RectTransform Box(RectTransform parent,string name,float x,float y,float width,float height)
            {
                var node=parent.Find(name) as RectTransform??Q.Box(parent,name,Vector2.zero,Vector2.zero);
                node.anchoredPosition=new Vector2(x,y);
                node.sizeDelta=new Vector2(width,height);
                return node;
            }
            Image Art(RectTransform parent,string name,string path,float x,float y,float width,float height,bool sliced=false)
            {
                var image=Picture(Box(parent,name,x,y,width,height),Q.Load<Sprite>(path));
                image.type=sliced?Image.Type.Sliced:Image.Type.Simple;
                image.preserveAspect=!sliced;
                image.material=overlay;
                return image;
            }
            GameText Label(RectTransform parent,string name,float x,float y,float width,float height,float size,Color color,
                TextAlignmentOptions alignment=TextAlignmentOptions.MidlineLeft)
            {
                var label=parent.Find(name)?.GetComponent<GameText>()??
                    CommerceUiBuilder.Label(parent,name,Vector2.zero,Vector2.zero,size,color,alignment);
                label.rectTransform.anchoredPosition=new Vector2(x,y);
                label.rectTransform.sizeDelta=new Vector2(width,height);
                label.fontSharedMaterial=Q.Load<Material>(Common+"Materials/PopupCount.mat");
                label.enableAutoSizing=true;
                label.fontSizeMax=size;
                label.fontSizeMin=14;
                label.alignment=alignment;
                label.color=color;
                return label;
            }
        }

        // 将商品原画和共用物品图标登记到商店。map 为 BindingMap 预制绑定表。返回 void。
        static void ConfigureCatalog(BindingMap map)
        {
            ConfigureSeasonDirectory(map);
            ConfigureLook(map);
            var root=(RectTransform)map.transform;
            var header=root.Find("Header");
            header.GetComponent<Image>().color=new Color(0,0,0,.1f);
            var title=header.Find("Title/Label").GetComponent<GameText>();
            title.fontStyle|=FontStyles.Bold;
            title.fontSharedMaterial=Q.Load<Material>(Common+"Materials/PopupCount.mat");
            title.fontSize=38;
            title.rectTransform.anchoredPosition=new Vector2(4,0);
            var art=Region(root,"CatalogArt",0,0,0,0);
            Add(map,"catalogArt",art.gameObject);
            art.gameObject.SetActive(false);
            Picture(Region(art,"shop_product_ef500_b",0,0,1,1),KnowledgeBottleArt.Product);
            foreach(var (id,path) in new []{
                ("shop_product_est2f_b","Commerce/ShopProductEst2fB"),
                ("shop_product_est4f_b","Commerce/ShopProductEst4fB"),
                ("shop_icon_ma_m8021","Commerce/ShopIconMaM8021"),
                ("shop_ma_elemental_2","Commerce/ShopMaElemental2"),
                ("shop_product_name_change","Commerce/ShopProductNameChange"),
                ("shop_product_light_b","Commerce/ShopProductLightB"),
                ("shop_product_ticketrarebox_b","Commerce/ShopProductTicketrareboxB"),
                ("shop_product_gold_1","Commerce/ShopProductGold1"),
                ("shop_product_devotion1_b","Commerce/ShopProductDevotion1B"),
                ("shop_daily_reward_box","Commerce/ShopDailyRewardBox"),
                ("shop_goods_ticket_rare_b","Commerce/ShopGoodsTicketRareB"),
                ("shop_goods_ticket_moon_b","Commerce/ShopGoodsTicketMoonB"),
                ("sp_herobox_3_b","Commerce/SpHerobox3B"),
                ("pk_10rankup1_free","Commerce/Pk10rankup1Free"),
                ("pk_20rankup1_free","Commerce/Pk20rankup1Free"),
                ("pk_25rankup1_30","Commerce/Pk25rankup130"),
                ("pk_30rankup1_30","Commerce/Pk30rankup130"),
                ("pk_30rankup1_free","Commerce/Pk30rankup1Free"),
                ("pk_35rankup1_30","Commerce/Pk35rankup130"),
                ("pk_40rankup1_50","Commerce/Pk40rankup150"),
                ("pk_40rankup1_free","Commerce/Pk40rankup1Free"),
                ("pk_45rankup1_30","Commerce/Pk45rankup130"),
                ("pk_ticketrare_3","Commerce/PkTicketrare3"),
                ("pk_ticketrare_5","Commerce/PkTicketrare5"),
                ("pk_ticketrare_10","Commerce/PkTicketrare10"),
                ("pk_sp_herombox_3_free","Commerce/PkSpHerombox3Free"),
                ("pk_icon_ma_dv_d0005_50","Commerce/PkIconMaDvD000550"),
                ("pk_sp_tr_material_new_50","Commerce/PkSpTrMaterialNew50"),
                ("pk_token_ticket_moon_100","Commerce/PkTokenTicketMoon100"),
                ("pk_icon_eq_stone_equip_2_free","Commerce/PkIconEqStoneEquip2Free"),
                ("pk_token_ticket_special_100","Commerce/PkTokenTicketSpecial100"),
                ("shop_product_est2j_b","Arena/ShopProductEst2JB"),
                ("shop_product_est4j_b","Arena/ShopProductEst4JB"),
                ("shop_product_est4e_b","Arena/ShopProductEst4EB"),
                ("shop_product_muragora_b","Arena/ShopProductMuragoraB"),
            })
                Picture(Region(art,id,0,0,1,1),Q.Load<Sprite>(Textures+path+".png"));

            Picture(Region(art,"reward_bottle",0,0,1,1),KnowledgeBottleArt.Item);
            const string tokens=Common+"Textures/ItemIcon/";
            const string growth=Inventory+"Growth/";
            const string gear=Inventory+"EquipmentEnhancement/";
            const string rookie="Assets/Game/Modules/Home/Res/Textures/Rookie/Icons/";
            foreach(var (id,path) in new[]{
                ("ma_m8021",growth+"IconMaM8021"),("ma_elemental_1",growth+"MaElemental1"),
                ("energy",tokens+"ToStamina"),("gold",tokens+"TokenGold"),
                ("ma_gradejump_1",growth+"IconMaGradejump1"),("ma_awakenjump_1",growth+"IconMaAwakenjump1"),
                ("ma_est4e",gear+"IconEqStoneEquip2"),("ma_est4j",gear+"IconEqStoneAcce2"),
                ("ma_moragora1",tokens+"MaMoragora1"),("skystones",tokens+"TokenCrystal"),
                ("epicBookmarks",rookie+"TicketRare2"),("bookmarks",tokens+"TokenTicketRare"),
                ("galaxyBookmarks",tokens+"TokenTicketMoon"),("mysticMedals",tokens+"TokenTicketSpecial"),
                ("leif",tokens+"TokenLight"),("heroTicket45",tokens+"SpHerobox3"),
                ("heroTicket5",tokens+"SpHerobox3"),("artifactTicket5",tokens+"SpArtibox3"),
                ("rookie_hero_choice",rookie+"StarBox")
            })Picture(Region(art,"reward_"+id,0,0,1,1),Q.Load<Sprite>(path+".png"));
            for(int i=1;i<=5;i++)
                Add(map,"rewardGrade"+i,Picture(Region(art,"Grade"+i,0,0,1,1),Q.Load<Sprite>(ArenaUiBuilder.InventoryFramePath(i))));

            // Keep wallet and product roles distinct. Their source artwork differs.
            var currencies=map.Require<GameObject>("commerceCurrencies").transform as RectTransform;
            int order=0;
            foreach(var (key,path) in new[]{
                ("goldTransmitStones",Common+"Textures/ItemIcon/TokenHero2.png"),
                ("silverTransmitStones",Inventory+"Growth/TokenHero1.png"),
                ("powder","Assets/Game/Modules/Mail/Res/Textures/Rewards/Powder.png"),
                ("voucher",Common+"Textures/ItemIcon/Voucher.png")
            })
            {
                var token=ChildPrefab(currencies,key,Common+"Prefab/TopBarToken.prefab");
                token.transform.SetSiblingIndex(order++);
                var binding=token.GetComponent<BindingMap>();
                var image=binding.Require<Image>("icon");
                image.sprite=Q.Load<Sprite>(path);
                binding.Require<GameObject>("plus").SetActive(false);
                Add(map,"currency."+key,binding);Add(map,"art."+key,image);
            }
            Add(map,"art.free",Picture(Region(art,"Free",0,0,1,1),Q.Load<Sprite>(Textures+"Commerce/ShopIconFreeC.png")));
            var packages=(RectTransform)map.Require<GameButton>("packages").transform;
            var active=Picture(Region(packages,"SelectedCommerce",0,0,1,1),map.Require<GameObject>("selectedRail.normal").GetComponent<Image>().sprite);
            active.preserveAspect=false;
            var selected=active.rectTransform;
            selected.localScale=new Vector3(-1,1,1);
            selected.sizeDelta=new Vector2(packages.rect.width*.06f,0);
            selected.anchoredPosition=new Vector2(packages.rect.width*-.048f,0);
            selected.SetAsFirstSibling();selected.gameObject.SetActive(false);
            Add(map,"selectedRail.packs",selected.gameObject);
            Add(map,"railTitle.packs",packages.Find(NodeLabel.Path("Title")).GetComponent<GameText>());
            Add(map,"railIcon.packs",packages.Find(NodeLabel.Path("Icon")).GetComponent<Image>());
            Dot(map,packages,"packsDot",.1f,.73f);
            Dot(map,(RectTransform)map.Require<GameButton>("store").transform,"storeDot",.1f,.73f);
            foreach(string key in new[]{"skin","events"})
                map.Require<GameButton>(key).transform.Find(NodeLabel.Path("Title")).GetComponent<GameText>().fontSize=32;
            foreach(string id in new[]{"normal","packs","skystones","arena"})
            {
                var glow=(RectTransform)map.Require<GameObject>("selectedRail."+id).transform;
                glow.anchorMin=Vector2.zero;glow.anchorMax=Vector2.one;
                glow.sizeDelta=new Vector2(87,0);glow.anchoredPosition=new Vector2(-4,0);
                map.Require<GameText>("railTitle."+id).fontSize=32;
            }
            for(int i=0;i<4;i++)
            {
                var tab=(RectTransform)map.Require<GameButton>("catalogTab"+i).transform;
                var mark=Picture(Region(tab,"Selected",0,.19f,1,.81f),Q.Load<Sprite>(Textures+"Commerce/TabSelected.png"));
                mark.preserveAspect=false;
                mark.color=new Color(1,1,1,.87f);
                mark.rectTransform.SetAsFirstSibling();
                Add(map,"catalogSelected"+i,mark.gameObject);
                if(i==0)Dot(map,tab,"catalogDot",.126f,.88f);
            }
            var footer=map.Require<GameText>("inspectionLabel");
            footer.fontSize=25;
            var parent=(RectTransform)footer.transform.parent;
            var clock=parent.Find("UpdateClock") ? parent.Find("UpdateClock").GetComponent<GameText>() :
                CommerceUiBuilder.Label(parent,"UpdateClock",Vector2.zero,new Vector2(462,56),24,new Color32(241,241,241,224),TextAlignmentOptions.MidlineRight);
            clock.rectTransform.anchorMin=clock.rectTransform.anchorMax=new Vector2(1,0);
            clock.rectTransform.pivot=new Vector2(1,.5f);
            clock.rectTransform.anchoredPosition=new Vector2(-22,footer.rectTransform.anchoredPosition.y);
            Add(map,"updateClock",clock);
            clock.gameObject.SetActive(false);
            map.Validate();
        }

        static void ConfigureCatalogItem(BindingMap map)
        {
            map.Require<GameText>("name").fontSharedMaterial=Q.Load<Material>(Common+"Materials/PopupCount.mat");
            var icon=map.Require<Image>("icon").rectTransform;
            var face=(RectTransform)icon.parent;
            if(!face.GetComponent<CanvasGroup>())face.gameObject.AddComponent<CanvasGroup>();
            var frame=face.Find(NodeLabel.Path("Original product frame")).GetComponent<Image>();
            Add(map,"productFrame",frame);
            ConfigureStars(map);
            var pack=Region(face,"LevelPack",0,0,1,1);
            var bg=Picture(pack,Q.Load<Sprite>(Textures+"Commerce/RenewBoxShopLong.png"));
            bg.preserveAspect=false;pack.SetAsFirstSibling();
            SourceOverlay.ApplyBackdrop(bg);
            Add(map,"pack",pack.gameObject);
            var line=Picture(Region(pack,"Rule",.059f,.546f,.878f,.021f),Q.Load<Sprite>(Common+"Textures/Formation/Controls/Bar23.png"));
            line.rectTransform.localScale=Vector3.one;
            line.preserveAspect=false;
            line.type=Image.Type.Sliced;
            line.pixelsPerUnitMultiplier=.65f;
            line.color=new Color32(166,204,210,63);
            var clock=Picture(Region(pack,"Clock",.27f,.496f,.063f,.042f),Q.Load<Sprite>(Common+"Textures/Hud/CmIconEtctimeB.png"));
            clock.color=new Color32(187,219,235,255);
            Add(map,"clock",clock);
            for(int i=0;i<6;i++)
            {
                var plate=Region(pack,"Reward"+i,.125f+i%3*.25f,.572f+i/3*.143f,.245f,.135f);
                var quality=Picture(plate,Q.Load<Sprite>(Inventory+"EquipmentEnhancement/ItembgStuff1.png"));
                Add(map,"rewardFrame"+i,quality);
                Add(map,"rewardIcon"+i,Picture(Region(plate,"Icon",.0625f,.0625f,.875f,.875f),null));
                var count=plate.Find("Count")?plate.Find("Count").GetComponent<GameText>():
                    CommerceUiBuilder.Label(plate,"Count",Vector2.zero,Vector2.zero,23,Color.white);
                Region(plate,"Count",-.15f,.73f,1.30f,.32f);
                count.fontSize=26;
                count.fontStyle&=~FontStyles.Bold;
                Add(map,"rewardCount"+i,count);
            }
            pack.gameObject.SetActive(false);
            Dot(map,(RectTransform)map.Require<GameButton>("action").transform,"availableDot",.03f,.91f);
            ShopGlowAuthor.Configure(map);
        }

        // Both bundles and the crystal purchase share the native cash sheet.
        // Rank packs replace the two fixed crystal rows with a scrollable list.
        static void ConfigureCatalogPurchase(BindingMap map)
        {
            ConfigureRegularPurchase(map);
            ConfigureStars(map);
            var overlay = Q.Load<Material>(SourceOverlay.MaterialPath);
            var tile = Q.Load<Sprite>(Textures + "Commerce/RewardBase.png");
            var rowTint = new Color32(105, 183, 255, 25);
            var product = map.Require<Image>("cashProduct").rectTransform;
            var content = (RectTransform)product.parent;
            product.anchoredPosition = new Vector2(-255.5f, 130);
            product.sizeDelta = new Vector2(196, 173);
            var explanation = map.Require<GameText>("cashDescription");
            explanation.rectTransform.anchoredPosition = new Vector2(-253, -43);
            explanation.color = new Color32(108, 120, 134, 255);
            explanation.fontSharedMaterial = explanation.font.material;
            map.Require<Image>("cashInfoLeft").rectTransform.anchoredPosition = new Vector2(-333, 7);
            map.Require<Image>("cashInfoRight").rectTransform.anchoredPosition = new Vector2(-183, 8);
            var bar = map.Require<Image>("cashDivider");
            bar.pixelsPerUnitMultiplier = 3;
            bar.rectTransform.sizeDelta = new Vector2(360, 3);
            for (int i = 0; i < 2; i++)
            {
                var kind = map.Require<GameText>("cashKind" + i);
                var name = map.Require<GameText>("cashName" + i);
                var crystal = (RectTransform)kind.transform.parent;
                crystal.anchoredPosition = new Vector2(159.5f, i == 0 ? 191 : 86);
                // The two rows share the same footer baseline as the original cash card.
                var footer = map.Require<GameText>("cashCount" + i).GetComponentInParent<EquipmentCardLayout>(true);
                var art = (RectTransform)footer.transform;
                art.anchoredPosition = new Vector2(art.anchoredPosition.x, 2 + 71.5f * .71f - 52 - 1.5f);
                crystal.GetComponent<Image>().color = rowTint;
                kind.rectTransform.anchoredPosition = new Vector2(-70.5f, 35.5f);
                kind.fontSize = 16.5f;
                kind.fontSharedMaterial = kind.font.material;
                kind.color = new Color32(178, 204, 207, 255);
                name.rectTransform.anchoredPosition = new Vector2(-6, 11.5f);
                name.fontSize = 19.5f;
                name.fontSharedMaterial = Q.Load<Material>(Common + "Materials/RoundCaption.mat");
                if (i == 0)
                {
                    ((RectTransform)crystal.Find("BonusLeft")).anchoredPosition = new Vector2(-139, 1);
                    ((RectTransform)crystal.Find("BonusRight")).anchoredPosition = new Vector2(139, 1);
                    ((RectTransform)crystal.Find("BonusBadge")).anchoredPosition = new Vector2(-234, 33);
                }
            }

            var viewport = Scroll(content, "BundleList", new Vector2(159.5f, 65.5f), new Vector2(500, 336));
            Add(map, "packRewards", viewport);
            viewport.gameObject.SetActive(false);
            var row = Box((RectTransform)map.transform, "PackPrototype", Vector2.zero, new Vector2(500, 106));
            row.anchorMin = row.anchorMax = new Vector2(.5f, 1);
            var background = Picture(row, tile);
            background.preserveAspect = false;
            background.type = Image.Type.Sliced;
            background.material = overlay;
            background.color = new Color32(81, 160, 255, 38);
            var card = Box(row, "RewardTile", new Vector2(-201.5f, .25f), new Vector2(71, 92));
            var baseArt = Picture(card, Q.Load<Sprite>(Common + "Textures/ItemCard/CmItemSlot.png"));
            baseArt.type = Image.Type.Sliced;
            baseArt.preserveAspect = false;
            baseArt.material = overlay;
            baseArt.pixelsPerUnitMultiplier = 1.6f;
            var grade = Picture(Box(card, "Grade", new Vector2(-1, 12), Vector2.one * (96 * .71f)), null);
            var icon = Picture(Box(card, "Icon", new Vector2(-1, 12), new Vector2(58, 58)), null);
            var portrait = Picture(Box(card, "Portrait", new Vector2(-1, 12), new Vector2(61, 61)),
                Q.Load<Sprite>(Common + "Textures/HeroRoster/PortraitFrame.png"));
            portrait.gameObject.SetActive(false);
            var portraitBase = Picture(Box(card, "PortraitBase", new Vector2(-1, 12), Vector2.one * 67),
                Q.Load<Sprite>(Common + "Textures/HeroRoster/PortraitBackground.png"));
            portraitBase.rectTransform.SetAsFirstSibling();
            portraitBase.color = new Color32(65, 45, 37, 255);
            var rim = Picture(Box(portraitBase.rectTransform, "Rim", Vector2.zero, Vector2.one * 70), portrait.sprite);
            rim.color = new Color32(84, 108, 150, 189);
            portraitBase.gameObject.SetActive(false);
            var count = Label(card, "Amount", new Vector2(-1, -29.5f), new Vector2(88, 24), 16, Color.white);
            var kindLabel = Label(row, "Type", new Vector2(-1.5f, 36.5f), new Vector2(298, 26), 16.5f,
                new Color32(178, 204, 207, 255), TextAlignmentOptions.MidlineLeft);
            var nameLabel = Label(row, "RewardName", new Vector2(9.5f, 12), new Vector2(320, 43),
                19, Color.white, TextAlignmentOptions.MidlineLeft);
            var chance = Shortcut(Box(row, "Chance", new Vector2(201.5f, -1), new Vector2(73, 72)), null);
            var button = (Image)chance.targetGraphic;
            button.color = Color.white;
            button.sprite = Q.Load<Sprite>(Common + "Textures/Buttons/BtnSmallBlack.png");
            button.type = Image.Type.Sliced;
            button.material = overlay;
            var symbol = Picture(Region(button.rectTransform, "Symbol", .06f, .06f, .88f, .88f),
                Q.Load<Sprite>(Textures + "Commerce/IconMenuRecallpercent.png"));
            symbol.color = new Color32(171, 175, 180, 255);
            var prototype = row.GetComponent<BindingMap>();
            if (!prototype)
            {
                Q.Bind(row.gameObject, ("grade", grade), ("icon", icon), ("count", count), ("kind", kindLabel),
                    ("name", nameLabel), ("chance", chance));
                prototype = row.GetComponent<BindingMap>();
            }
            Add(prototype, "portrait", portrait);
            Add(prototype, "portraitBase", portraitBase);
            Add(prototype, "tile", baseArt);
            Add(map, "packPrototype", prototype);
            row.gameObject.SetActive(false);

            var controls = (RectTransform)map.Require<GameText>("title").transform.parent;
            var shadeRect = Region(controls, "TicketOdds", -.5f, -.5f, 2, 2);
            var dismiss = Shortcut(shadeRect, null);
            var shade = (Image)dismiss.targetGraphic;
            shade.color = new Color32(10, 10, 10, 204);
            shade.material = overlay;
            Add(map, "chanceClose", dismiss);
            var panel = Box(shadeRect, "ChancePanel", new Vector2(-.5f, .5f), new Vector2(430, 645));
            var panelArt = Picture(panel, Q.Load<Sprite>(Textures + "Standalone/Commerce/CashFrame.png"));
            panelArt.type = Image.Type.Sliced;
            panelArt.preserveAspect = false;
            panelArt.material = overlay;
            panelArt.color = new Color32(237, 237, 237, 248);
            var title = Label(panel, "Title", new Vector2(.5f, 279.5f), new Vector2(390, 46), 26.5f, new Color32(244, 245, 247, 255));
            title.fontSharedMaterial = Q.Load<Material>(Common + "Materials/SourMessaButtLab0350.mat");
            Add(map, "chanceTitle", title);
            var rule = panel.Find("TitleRule") as RectTransform;
            if (!rule) PopupUiBuilder.Rule(panel, new Vector2(0, 251), 360);
            else
            {
                rule.anchoredPosition = new Vector2(0, 251);
                rule.sizeDelta = new Vector2(360, 12);
            }
            var summary = Label(panel, "Summary", new Vector2(.5f, 219.5f), new Vector2(356, 36), 23, new Color32(244, 245, 247, 255));
            summary.fontSharedMaterial = title.fontSharedMaterial;
            Add(map, "chanceSummary", summary);
            var header = Picture(Box(panel, "Header", new Vector2(-.5f, 167.5f), new Vector2(354, 45)), tile);
            header.preserveAspect = false;
            header.type = Image.Type.Sliced;
            header.material = overlay;
            header.color = new Color32(137, 180, 224, 50);
            var columns = Scroll(panel, "ChanceList", new Vector2(-1, -84), new Vector2(347, 463));
            Add(map, "chances", columns);
            var line = Box(columns.content, "GradeDivider", new Vector2(0, -67.5f), new Vector2(347, 10));
            line.anchorMin = line.anchorMax = new Vector2(.5f, 1);
            var separator = Picture(line, Q.Load<Sprite>(Common + "Textures/Popup/TooltipDivider.png"));
            separator.type = Image.Type.Sliced;
            separator.preserveAspect = false;
            separator.color = new Color32(188, 205, 228, 122);
            separator.material = overlay;
            Add(map, "chanceSeparator", separator);
            foreach (bool right in new[] { false, true })
            {
                var align = right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                var key = right ? "Amounts" : "Names";
                var cap = Label(panel, key + "Header", new Vector2(-1, 169), new Vector2(317, 32), 18,
                    new Color32(101, 122, 130, 255), align);
                Add(map, "chance" + key + "Title", cap);
                var label = Label(columns.content, key, Vector2.zero, Vector2.zero, 18,
                    new Color32(101, 120, 133, 255), right ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft);
                label.enableWordWrapping = false;
                label.richText = true;
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = new Vector2(15, 0);
                label.rectTransform.offsetMax = new Vector2(-15, -9.5f);
                Add(map, "chance" + key, label);
            }
            shadeRect.gameObject.SetActive(false);

            RectTransform Box(RectTransform parent, string key, Vector2 position, Vector2 size)
            {
                var rect = parent.Find(key) as RectTransform;
                if (!rect) return Q.Box(parent, key, position, size);
                rect.anchoredPosition = position;
                rect.sizeDelta = size;
                return rect;
            }

            GameText Label(RectTransform parent, string key, Vector2 position, Vector2 size, float fontSize,
                Color color, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
            {
                var label = parent.Find(key)?.GetComponent<GameText>();
                if (!label) label = CommerceUiBuilder.Label(parent, key, position, size, fontSize, color, alignment);
                label.rectTransform.anchoredPosition = position;
                label.rectTransform.sizeDelta = size;
                label.fontSize = fontSize;
                label.fontSharedMaterial = label.font.material;
                label.color = color;
                label.alignment = alignment;
                return label;
            }

            ScrollRect Scroll(RectTransform parent, string key, Vector2 position, Vector2 size)
            {
                var area = Box(parent, key, position, size);
                var scroll = area.GetComponent<ScrollRect>();
                if (scroll) return scroll;
                var hit = Picture(area, null);
                hit.color = Color.clear;
                hit.raycastTarget = true;
                area.gameObject.AddComponent<RectMask2D>();
                scroll = area.gameObject.AddComponent<ScrollRect>();
                scroll.horizontal = false;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.viewport = area;
                scroll.scrollSensitivity = 42;
                var list = Q.Box(area, "Rows", Vector2.zero, Vector2.zero);
                list.anchorMin = Vector2.up;
                list.anchorMax = Vector2.one;
                list.pivot = new Vector2(.5f, 1);
                scroll.content = list;
                return scroll;
            }
        }

        static void ConfigureStars(BindingMap map)
        {
            var stars=Region(map.Require<Image>("icon").rectTransform,"Rarity",.15f,.80f,.7f,.19f);
            var star=Q.Load<Sprite>(Common+"Textures/HeroRoster/CmIconStar.png");
            for(int i=0;i<5;i++)
                Picture(Region(stars,"Star"+i,.19f*i,0,.24f,1),star);
            Add(map,"stars",stars);stars.gameObject.SetActive(false);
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

        internal static void Add(BindingMap map, string key, Object value)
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
