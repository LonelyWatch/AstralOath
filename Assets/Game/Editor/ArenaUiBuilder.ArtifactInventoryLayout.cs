using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using File = global::AstralOath.Editor.NameFiles;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string ArtifactInventoryPrefix = "home.artifacts.";
        private const string ArtifactInventoryCardPath = Home + "Res/Prefab/ArtifactInventoryCard.prefab";

        private static BindingMap ArtifactSalePrompt(RectTransform backdrop)
        {
            var panel = SourceConfirmation(backdrop, "ArtifactSaleConfirm", 0, .5f, 1, 0);
            ((RectTransform)panel.transform).sizeDelta = new Vector2(0, 585);
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel.transform);
            panel.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel.gameObject);
            return panel;
        }

        private static string ArtifactControlId(Object value)
        {
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out _, out long id))
                throw new InvalidDataException("Artifact inventory control has no persistent identity.");
            return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static void UpgradeArtifactBindings(string path, Dictionary<string, string[]> fields, System.Action<BindingMap> apply, int expectedRecords)
        {
            var before = File.ReadAllBytes(path);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var map = root.GetComponent<BindingMap>();
                apply(map);
                map.Validate();
                if (!before.SequenceEqual(File.ReadAllBytes(path)))
                    throw new IOException("Artifact inventory changed while authoring.");
                try
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                    if (!saved) throw new IOException("Cannot save artifact inventory controls.");
                    byte[] candidate = File.ReadAllBytes(path);
                    var added = BagTabSaveGuard.RecordIds(candidate);
                    added.ExceptWith(BagTabSaveGuard.RecordIds(before));
                    if (added.Count != expectedRecords)
                        throw new InvalidDataException("Unexpected artifact inventory document count: " + added.Count);
                    File.WriteAllBytes(path, BagTabSaveGuard.Merge(before, candidate, fields, added));
                }
                catch
                {
                    File.WriteAllBytes(path, before);
                    throw;
                }
                finally { AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // artifact_bar and artifact_detail_sub use an illustrated prefix and the same bitmap numerals.
        private static void ConfigureArtifactRank(GameText label, bool detail)
        {
            BitmapNumeralLabel(label, Load<TMP_FontAsset>(Common + "Fonts/HeroLevelDigits.asset"));
            label.fontSize = detail ? 30 : 31;
            label.alignment = detail ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;
            label.richText = true;
            label.color = Color.white;
            var tag = InventoryArt("Catalog/hero_lv_artiskill");
            float width = label.fontSize * tag.rect.width / tag.rect.height;
            label.margin = new Vector4(width, 0, 0, 0);
            var prefix = Picture(label.rectTransform, "Level prefix", tag, 0, detail ? 0 : .5f, 0, 0, true);
            prefix.rectTransform.pivot = new Vector2(0, detail ? 1 : .5f);
            prefix.rectTransform.sizeDelta = new Vector2(width, label.fontSize);
        }

        // Keep all unrelated nested inventory overrides byte-for-byte during the migration.
        public static void UpdateArtifactRankArt()
        {
            void Upgrade(string path, string key, bool detail)
            {
                var label = Load<GameObject>(path).GetComponent<BindingMap>().Require<GameText>(key);
                if (label.GetComponentInChildren<Image>(true))
                {
                    if (label.font.name == "HeroLevelDigits" && label.GetComponentInChildren<Image>(true).sprite ==
                        InventoryArt("Catalog/hero_lv_artiskill")) return;
                    throw new InvalidDataException("Unexpected artifact rank child on " + path);
                }
                UpgradeArtifactBindings(path, new Dictionary<string, string[]>
                {
                    [ArtifactControlId(label.rectTransform)] = new[] { "m_Children" },
                    [ArtifactControlId(label)] = new[] { "m_fontAsset", "m_sharedMaterial", "m_fontColor", "m_fontColor32",
                        "m_fontSize", "m_fontSizeBase", "m_fontStyle", "m_HorizontalAlignment", "m_VerticalAlignment",
                        "m_enableAutoSizing", "m_enableWordWrapping", "m_overflowMode", "m_isRichText", "m_margin" }
                }, map => ConfigureArtifactRank(map.Require<GameText>(key), detail), 4);
            }
            Upgrade(ArtifactInventoryCardPath, "artifactCardLimit", false);
            Upgrade(HeroInventoryPrefabPath, "artifactLevel", true);
        }

        public static void UpdateArtifactBagActions()
        {
            UpdateArtifactRankArt();
            var page = Load<GameObject>(HeroInventoryPrefabPath).GetComponent<BindingMap>();
            var host = page.Require<GameObject>("artifactConfirmation").transform;
            if (host.Find(global::AstralOath.Client.Core.NodeLabel.Path("ArtifactSaleConfirm")))
            {
                page.Require<BindingMap>("artifactSaleConfirm");
                return;
            }
            UpgradeArtifactBindings(HeroInventoryPrefabPath, new Dictionary<string, string[]>
            {
                [ArtifactControlId(host)] = new[] { "m_Children" }, [ArtifactControlId(page)] = new[] { "entries" }
            }, map =>
            {
                var prompt = ArtifactSalePrompt((RectTransform)map.Require<GameObject>("artifactConfirmation").transform);
                var serialized = new SerializedObject(map);
                var entries = serialized.FindProperty("entries");
                int index = entries.arraySize++;
                var entry = entries.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("key").stringValue = "artifactSaleConfirm";
                entry.FindPropertyRelative("component").objectReferenceValue = prompt;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                map.Require<BindingMap>("artifactSaleConfirm");
            }, 3);
        }

        // Patch only the two overlay parents and root bindings. In particular, preserve other
        // inventory workflows and nested prefab overrides authored since this window was built.
        public static void UpdateArtifactSaleTools()
        {
            string Id(Object value)
            {
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out _, out long id))
                    throw new InvalidDataException("Missing inventory control identity.");
                return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            var path = HeroInventoryPrefabPath;
            var page = Load<GameObject>(path).GetComponent<BindingMap>();
            var browser = page.Require<RectTransform>("artifactBrowser");
            bool existing = browser.Find(global::AstralOath.Client.Core.NodeLabel.Path("ArtifactSaleTools"));
            var fields = new Dictionary<string, string[]>();
            if (existing)
            {
                var tools = page.Require<BindingMap>("artifactSaleTools");
                tools.Validate();
                page.Require<BindingMap>("artifactSaleRewards").Validate();
                var rules = tools.Require<RectTransform>("rules");
                var panel = rules.GetChild(0).GetComponent<Image>();
                var divider = rules.GetChild(1).GetComponent<Image>();
                if (panel.sprite == ArtifactRuleFrame() && divider.transform.childCount == 2) return;
                if (divider.transform.childCount != 0) throw new InvalidDataException("Unexpected artifact sale divider children.");
                fields[Id(rules.GetComponent<Image>())] = new[] { "m_Sprite", "m_Color", "m_Type" };
                fields[Id(panel)] = new[] { "m_Sprite", "m_Color", "m_Type", "m_PixelsPerUnitMultiplier", "m_RaycastTarget" };
                fields[Id(panel.rectTransform)] = new[] { "m_AnchorMin", "m_AnchorMax", "m_AnchoredPosition", "m_SizeDelta" };
                fields[Id(divider)] = new[] { "m_Color" };
                fields[Id(divider.rectTransform)] = new[] { "m_AnchorMin", "m_AnchorMax", "m_Children" };
            }
            else
            {
                fields[Id(page)] = new[] { "entries" };
                fields[Id(browser)] = new[] { "m_Children" };
                fields[Id(page.Require<GameObject>("artifactConfirmation").transform)] = new[] { "m_Children" };
                fields[Id(page.Require<GameObject>("artifactDetail").transform)] = new[] { "m_Children" };
            }
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            labels = JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows
                .ToDictionary(row => row.key, row => row.text);
            var before = File.ReadAllBytes(path);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var map = root.GetComponent<BindingMap>();
                var keys = new List<(string Key, Object Target)>();
                if (existing) ConfigureArtifactRuleFrame(map.Require<BindingMap>("artifactSaleTools").Require<RectTransform>("rules"));
                else BuildArtifactSaleTools(map.Require<RectTransform>("artifactBrowser"),
                    (RectTransform)map.Require<GameObject>("artifactConfirmation").transform,
                    (RectTransform)map.Require<GameObject>("artifactDetail").transform, keys);
                var serialized = new SerializedObject(map);
                var entries = serialized.FindProperty("entries");
                foreach (var key in keys)
                {
                    int index = entries.arraySize++;
                    var entry = entries.GetArrayElementAtIndex(index);
                    entry.FindPropertyRelative("key").stringValue = key.Key;
                    entry.FindPropertyRelative("component").objectReferenceValue = key.Target;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                map.Validate();
                if (!before.SequenceEqual(File.ReadAllBytes(path))) throw new IOException("Artifact inventory changed while authoring.");
                try
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                    if (!saved) throw new IOException("Cannot save artifact sale tools.");
                    byte[] candidate = File.ReadAllBytes(path);
                    var added = BagTabSaveGuard.RecordIds(candidate);
                    added.ExceptWith(BagTabSaveGuard.RecordIds(before));
                    if (existing && added.Count != 8) throw new InvalidDataException("Expected just two artifact sale divider ornaments.");
                    File.WriteAllBytes(path, BagTabSaveGuard.Merge(before, candidate, fields, added));
                }
                catch { File.WriteAllBytes(path, before); throw; }
                finally { AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static Sprite ArtifactRuleFrame() => Load<Sprite>(Common + "Textures/Formation/Controls/BoxBlackGold.png");

        private static void ConfigureArtifactRuleFrame(RectTransform rules)
        {
            // Keep the hit area at the opaque bounds. The nine-slice has 32/36 pixels of outer shadow.
            var hit = rules.GetComponent<Image>();
            hit.sprite = null;
            hit.type = Image.Type.Simple;
            hit.color = Color.clear;
            var panel = rules.GetChild(0).GetComponent<Image>();
            panel.sprite = ArtifactRuleFrame();
            panel.type = Image.Type.Sliced;
            panel.pixelsPerUnitMultiplier = 1f / BagDesignScale;
            panel.color = Color.white;
            panel.raycastTarget = false;
            panel.rectTransform.anchorMin = Vector2.zero;
            panel.rectTransform.anchorMax = Vector2.one;
            panel.rectTransform.offsetMin = new Vector2(-32, -36) * BagDesignScale;
            panel.rectTransform.offsetMax = new Vector2(35, 31) * BagDesignScale;

            var divider = rules.GetChild(1).GetComponent<Image>();
            var line = divider.rectTransform;
            line.anchorMin = new Vector2(.547f, .095f);
            line.anchorMax = new Vector2(.55f, .905f);
            divider.color = new Color32(88,64,36,255);
            var art = Load<Sprite>(Common + "Textures/Formation/Controls/Bar4.png");
            // The source strip ends in a diamond. Mirror only its triangular end at each pole.
            for (int i = 0; i < 2; i++)
            {
                int direction = i == 0 ? 1 : -1;
                var cap = Picture(line, i == 0 ? "Top ornament" : "Bottom ornament", art, 0, 0, 1, 1);
                cap.raycastTarget = false;
                cap.color = new Color32(110,78,43,255);
                cap.type = Image.Type.Filled;
                cap.fillMethod = Image.FillMethod.Horizontal;
                cap.fillOrigin = (int)Image.OriginHorizontal.Left;
                cap.fillAmount = .12f;
                var rect = cap.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1-i);
                rect.pivot = new Vector2(0,.5f);
                rect.sizeDelta = art.rect.size * BagDesignScale;
                rect.anchoredPosition = new Vector2(0, direction * 9 * BagDesignScale);
                rect.localRotation = Quaternion.Euler(0,0,-90 * direction);
            }
        }

        private static void BuildArtifactSaleTools(RectTransform browser, RectTransform confirm, RectTransform detail,
            List<(string Key, Object Target)> bindings)
        {
            var tools = Area(browser, "ArtifactSaleTools", 0, 0, 1, 1);
            var keys = new List<(string, Object)>();
            var gold = InventoryButtonArt("token_gold");
            var powder = Load<Sprite>("Assets/Game/Modules/Mail/Res/Textures/Rewards/Powder.png");
            var white = SummonArt("_btn_white");
            var black = BagArt("_btn_small_black");
            var check = CommonArt("cm_checkicon2");
            var star = DraftSprite("TeamBadges/cm_icon_star");
            var manage = BagRightArea(tools, "Manage", 27, 86, 125, 46);
            keys.Add(("manage", Button(manage, black, Color.white)));
            keys.Add(("manageText", Text(manage, "Caption", InventoryPrefix + "organize", 29, 0, -.04f, 1, 1,
                Color.white, TextAlignmentOptions.Center)));
            var bar = BagArea(tools, "Batch sale", 140, 80, 696, 52);
            bar.pivot = new Vector2(0,.5f);
            bar.anchoredPosition = new Vector2(140,-106)*BagDesignScale;
            keys.Add(("bar", bar));
            keys.Add(("auto", Action(bar, "Auto", "home.heroAction.auto", 29, 0, 0, .20f, 1,
                out var autoText, CommonArt("_btn_gold"), Color.white)));
            keys.Add(("autoText", autoText));
            var settings = Area(bar, "Criteria", .205f, 0, .073f, 1);
            keys.Add(("settings", Button(settings, black, Color.white)));
            keys.Add(("gear", Picture(settings, "Gear", Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/LobbyControls/IconQuickSetting.png"),
                .065f, .065f, .87f, .87f, true)));
            Paint(Area(bar,"Rule",.289f,.14f,.002f,.72f), null, new Color32(222,216,201,205));
            keys.Add(("sell", Action(bar, "Sell", ArtifactInventoryPrefix + "sell", 29, .302f, 0, .21f, 1,
                out var sellText, SummonArt("_btn_blue"), Color.white)));
            keys.Add(("sellText", sellText));
            var proceeds = Area(bar, "Proceeds", .61f, 0, .26f, 1);
            keys.Add(("proceeds", proceeds.gameObject));
            Picture(proceeds, "Powder", powder, 0,.19f,.17f,.62f,true);
            keys.Add(("powder", Text(proceeds, "Powder proceeds", null, 28,.17f,0,.24f,1)));
            Picture(proceeds, "Gold", gold,.408f,.16f,.16f,.68f,true);
            keys.Add(("gold", Text(proceeds, "Gold proceeds", null, 28,.57f,0,.43f,1)));
            keys.Add(("count", Text(bar, "Count", null, 29,.862f,0,.065f,1, new Color32(255,219,134,255), TextAlignmentOptions.Center)));
            var reset = Area(bar, "Reset", .928f, 0, .072f, 1);
            keys.Add(("reset", Button(reset, black, Color.white)));
            keys.Add(("arrows", Picture(reset, "Arrows", Load<Sprite>(Arena + "Res/Textures/LobbyIcons/CmIconEtcrepeat.png"),
                .22f,.22f,.56f,.56f,true)));
            var menu = Area(tools, "Auto selection", 0, 0, 1, 1);
            keys.Add(("menu", menu.gameObject));
            keys.Add(("dismiss", Button(Area(menu, "Close", 0, 0, 1, 1), null, Color.clear)));
            var panel = BagArea(menu, "Rules", 276, 141, 368, 292);
            keys.Add(("rules", panel));
            Paint(panel, null, Color.clear, true);
            Paint(Area(panel, "Panel", 0,0,1,1), null, Color.white);
            Paint(Area(panel, "Divider", 0,0,1,1), null, Color.white);
            ConfigureArtifactRuleFrame(panel);
            for (int i = 0; i < 9; ++i)
            {
                bool rarity = i < 5;
                string key = rarity ? "star" + (5-i) : "band" + (8-i);
                var line = Area(panel, key, rarity ? .05f : .595f, .07f + (i%5)*.175f, rarity ? .45f : .355f, .157f);
                keys.Add((key, Button(line, white, Color.clear)));
                Picture(line,"Box", CommonArt("cm_checkbg"), .045f, .17f, rarity ? .182f : .23f, .66f, true);
                keys.Add((key + "On", Picture(line,"Checked", check, .045f, .17f, rarity ? .182f : .23f, .66f, true)));
                if (rarity)
                {
                    for (int j = 0; j < 5-i; ++j)
                        Picture(line, "Star " + j, star, .30f+j*.115f, .18f, .17f, .64f, true);
                }
                else
                {
                    var band = Text(line, "Range", null, 30, .35f, 0, .64f, 1);
                    band.text = new[] { "+21-30", "+11-20", "+1-10", "+0" }[i-5];
                    keys.Add((key + "Text", band));
                }
            }
            var mark = Area(tools, "Marked artifact", .01f, .068f, .98f, .865f);
            Paint(mark, white, Black(.62f), false, true);
            Picture(mark, "Check", check, .45f, .35f, .1f, .30f, true);
            keys.Add(("mark", mark.gameObject));
            mark.gameObject.SetActive(false);
            menu.gameObject.SetActive(false);
            bar.gameObject.SetActive(false);
            var visual = Area(tools, "Filter artwork", 0, 0, 1, 1);
            foreach (var item in new[] {"FilterMainBg", "FilterToggle", "FilterToggleOn", "FilterToggleOff",
                "CmBtnSortingDown", "CmBtnSortingUp"})
                keys.Add((item, Picture(visual, item, Load<Sprite>(Common + "Textures/Formation/Controls/"+item+".png"),0,0,1,1)));
            visual.gameObject.SetActive(false);
            Bind(tools, keys.ToArray());
            bindings.Add(("artifactSaleTools", tools.GetComponent<BindingMap>()));
            tools.gameObject.SetActive(false);

            var wash = Picture(detail, "Artifact detail painting", null,.018f,.019f,.964f,.978f);
            wash.color = new Color32(147,157,163,69);
            bindings.Add(("artifactDetailPainting", wash));

            var rewards = Area(confirm, "ArtifactSaleRewards", 0, 0, 1, 1);
            keys.Clear();
            var separator = Picture(rewards, "Heading divider", SummonArt("_bar_23"), .247f,.321f,.506f,.018f);
            separator.preserveAspect = false;
            separator.type = Image.Type.Sliced;
            separator.pixelsPerUnitMultiplier = 1f / HomeDesignScale;
            separator.color = new Color(1,1,1,.56f);
            var tiles = Area(rewards, "Proceeds", .5f,.54f,0,0);
            tiles.sizeDelta = new Vector2(304,140);
            for (int i = 0; i < 2; ++i)
            {
                string key = i == 0 ? "gold" : "powder";
                var tile = Area(tiles, key, i == 0 ? 0 : .54348f, 0, .45652f, 1);
                var button = Button(tile, InventoryArt("EquipmentEnhancement/ItembgStuff" + (i == 0 ? "1":"3")),Color.white);
                button.transition = Selectable.Transition.None;
                keys.Add((key, button));
                keys.Add((key+"Icon", Picture(tile, "Currency", i == 0 ? gold : powder,.09f,.09f,.82f,.82f,true)));
                var amount = Text(tile,"Quantity", null, 32,-.125f,.742f,1.25f,.4f,Color.white,TextAlignmentOptions.Center);
                amount.fontStyle = FontStyles.Normal;
                keys.Add((key+"Amount", amount));
            }
            var tooltip = NestItemTooltip(rewards);
            tooltip.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(tooltip.gameObject);
            keys.Add(("tooltip", tooltip));
            Bind(rewards, keys.ToArray());
            bindings.Add(("artifactSaleRewards", rewards.GetComponent<BindingMap>()));
            rewards.gameObject.SetActive(false);
        }

        private static void BuildNativeArtifactManagement(RectTransform root, RectTransform bag, RectTransform roster,
            List<(string Key, Object Target)> bindings)
        {
            var chrome = (RectTransform)bag.Find(global::AstralOath.Client.Core.NodeLabel.Path("Empty Artifact native screen"));
            const float stripLeft = 145.5f, stripTop = 83f;
            var strip = BagArea(chrome,"Artifact class controls",stripLeft,stripTop,600,58);
            strip.pivot = new Vector2(0,.5f);
            strip.anchoredPosition = new Vector2(stripLeft,-(stripTop+29f))*BagDesignScale;
            bindings.Add(("artifactClassStrip",strip));
            for (int index = 0; index < 8; ++index)
            {
                var tab = chrome.Find(global::AstralOath.Client.Core.NodeLabel.Path("Category " + index)).GetComponent<BindingMap>();
                var rect = (RectTransform)tab.transform;
                rect.SetParent(strip,false);
                rect.anchoredPosition -= new Vector2(stripLeft,-stripTop)*BagDesignScale;
                PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
                var button = tab.Require<GameButton>("button");
                button.enabled = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(button);
                bindings.Add(("artifactFilter" + index,button));
                bindings.Add(("artifactFilterActive" + index,tab.Require<Image>("selected")));
                if (index > 0)
                    bindings.Add(("artifactClassIcon" + index,tab.Require<Image>("icon")));
            }

            var sortLabel = (GameText)bindings.Find(item => item.Key == "bagArtifactSortLabel").Target;
            var sort = sortLabel.transform.parent.parent.gameObject.AddComponent<GameButton>();
            var sortImage = (Image)sortLabel.transform.parent.GetComponent<Graphic>();
            sortImage.raycastTarget = true;
            sort.targetGraphic = sortImage;
            sort.transition = Selectable.Transition.None;
            bindings.Add(("artifactSort", sort));
            bindings.Add(("artifactSortLabel", sortLabel));
            bindings.Add(("artifactEmptyIcon", chrome.Find(global::AstralOath.Client.Core.NodeLabel.Path("Empty category detail/Empty information icon")).gameObject));
            bindings.Add(("artifactEmptyMessage", chrome.Find(global::AstralOath.Client.Core.NodeLabel.Path("Empty category detail/Empty inventory information")).gameObject));
            bindings.Add(("artifactEmptyPlate", chrome.Find(global::AstralOath.Client.Core.NodeLabel.Path("Empty category detail")).GetComponent<Image>()));
            var capacity = Text((RectTransform)chrome.Find(global::AstralOath.Client.Core.NodeLabel.Path("Empty capacity")), "Owned artifact count", null, 22,
                .30f, 0, .67f, 1, Mist, TextAlignmentOptions.Center);
            bindings.Add(("artifactCapacity", capacity));
            bindings.Add(("artifactCapacityClick", Button(Area((RectTransform)capacity.transform.parent,
                "Inspect capacity", 0, 0, 1, 1), null, Color.clear)));

            var nativeSlot = (RectTransform)roster.Find(global::AstralOath.Client.Core.NodeLabel.Path("Selected hero detail/Hero equipment slots/Gear column layout/Gear column/Empty artifact slot"));
            var equipmentSlot = nativeSlot.GetComponent<BindingMap>();
            var slot = nativeSlot.gameObject.AddComponent<GameButton>();
            slot.targetGraphic = equipmentSlot.Require<Image>("frame");
            slot.targetGraphic.raycastTarget = true;
            global::AstralOath.Editor.NamePrefabs.RecordPrefabInstancePropertyModifications(slot.targetGraphic);
            slot.transition = Selectable.Transition.None;
            bindings.Add(("artifactSlot", slot));
            bindings.Add(("artifactEquipmentSlot", equipmentSlot));
            bindings.Add(("artifactSlotImage", equipmentSlot.Require<Image>("item")));

            var pickerShade = Button(Area(root, "Equip artifact backdrop", 0, 0, 1, 1), null, Black(.72f));
            pickerShade.FeedbackSound = GameUiFeedback.Sound.Back;
            pickerShade.gameObject.SetActive(false);
            bindings.Add(("artifactPickerShade", pickerShade));

            BuildArtifactBrowser(root, bindings);
            BuildArtifactHeroEquipment(root, nativeSlot, bindings);
            BuildArtifactEnhancement(root, bindings);

            var confirmation = Button(Area(root, "Artifact action backdrop", 0, 0, 1, 1), null, Black(.75f));
            confirmation.FeedbackSound = GameUiFeedback.Sound.Back;
            bindings.Add(("artifactConfirmShade", confirmation));
            var dialog = Area((RectTransform)confirmation.transform, "Artifact confirmation panel", .23f, .22f, .54f, .56f);
            Paint(dialog, BagArt("_box_equip_none"), new Color32(20, 37, 61, 255), true, true);
            bindings.Add(("artifactConfirmation", confirmation.gameObject));
            bindings.Add(("artifactConfirmTitle", Text(dialog, "Action title", null, 33, .06f, .041f, .88f, .13f, Color.white, TextAlignmentOptions.Center)));
            bindings.Add(("artifactConfirmText", Text(dialog, "Action summary", null, 25, .06f, .18f, .88f, .25f, Mist,
                TextAlignmentOptions.Center, wrap: true)));
            var materials = Area(dialog, "Enhancement choices", .042f, .414f, .914f, .299f);
            bindings.Add(("artifactMaterials", materials.gameObject));
            foreach (var entry in new[] { ("lesserCharm", 0f), ("greaterCharm", .25f), ("epicCharm", .50f), ("bottle", .75f) })
                AddArtifactButton(bindings, materials, entry.Item1, entry.Item2, .00f, .234f, BagArt("_btn_small_black"));
            AddArtifactButton(bindings, materials, "chooseCopy", .25f, .55f, .50f, BagArt("_btn_small_black"));
            AddArtifactButton(bindings, dialog, "cancel", .12f, .773f, .356f, CommonArt("_btn_gold"));
            AddArtifactButton(bindings, dialog, "confirm", .52f, .773f, .356f, SummonArt("_btn_blue"));
            bindings.Add(("artifactSaleConfirm", ArtifactSalePrompt((RectTransform)confirmation.transform)));
            BuildArtifactSaleTools((RectTransform)bindings.Find(x => x.Key == "artifactBrowser").Target,
                (RectTransform)confirmation.transform,
                (RectTransform)((GameObject)bindings.Find(x => x.Key == "artifactDetail").Target).transform, bindings);
            confirmation.gameObject.SetActive(false);
            BuildArtifactListOptions(root, bindings);
        }

        private static void BuildArtifactBrowser(RectTransform root, List<(string Key, Object Target)> bindings)
        {
            BuildArtifactInventoryCard();
            var frame = Area(root, "Artifact inventory browser", .102f, .197f, .878f, .79f);
            var panel = Paint(frame, Art("_box_blue2"), new Color32(217, 228, 248, 255), false, true);
            panel.enabled = false;
            bindings.Add(("artifactBrowser", frame));
            bindings.Add(("artifactBrowserPlate", panel));
            var heading = ArtifactLabel(frame, "Artifact picker title", "picker_title", 31, .033f, .015f, .85f, .100f);
            bindings.Add(("artifactPickerTitle", heading));
            var close = Button(Area(frame, "Close artifact picker", .946f, .022f, .036f, .08f), Art("cm_icon_etcclose"), Color.white);
            close.FeedbackSound = GameUiFeedback.Sound.Back;
            bindings.Add(("artifactPickerClose", close));

            var scroll = InventoryScroll(frame, "Owned artifact cards", .018f, .005f, .646f, .986f);
            bindings.Add(("artifactItems", scroll));
            bindings.Add(("artifactCard", NativeArtifactInventoryCard(frame)));

            var status = Text(frame, "Artifact status", null, 27, .02f, .40f, .63f, .095f, Mist, TextAlignmentOptions.Center);
            bindings.Add(("artifactStatus", status));
            var retry = Action(frame, "Retry artifact inventory", InventoryPrefix + "retry", 25, .24f, .51f, .19f, .084f,
                out var retryLabel, CommonArt("_btn_green"));
            bindings.Add(("artifactRetry", retry));
            bindings.Add(("artifactRetryLabel", retryLabel));

            var detail = Area(frame, "Artifact detail", .678f, .005f, .305f, .975f);
            bindings.Add(("artifactDetail", detail.gameObject));
            BuildArtifactBagDetail(detail, bindings);

            frame.gameObject.SetActive(false);
        }

        private static GameObject NativeArtifactInventoryCard(RectTransform parent)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(ArtifactInventoryCardPath), parent);
            instance.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            return instance;
        }

        private static void BuildArtifactInventoryCard()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ArtifactInventoryCardPath))
            {
                ArtifactCardAuthor.Generate();
                return;
            }
            // artifact_bar.csb uses a 358 x 135 card, a 260 x 92 strip and a separate 116 x 128 emblem.
            var rect = Root("ArtifactInventoryCard");
            PlaceHeroControl(rect, .5f, .5f, 358, 135);
            var card = Button(rect, null, Color.clear);
            var banner = Picture(rect, "Artifact banner", null, 88f/358, 24f/135, 260f/358, 92f/135, true);
            Picture(rect, "Artifact banner rim", SummonArt("arti_frame_small"), 88f/358, 14f/135, 272f/358, 114f/135, true);
            var portrait = Picture(rect, "Artifact thumbnail", null, 0, .012f, 116f/358, 128f/135, true);
            var role = Picture(rect, "Artifact class", null, .351f, .163f, .077f, .206f, true);
            var badge = ((GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(BadgePrefabPath), rect)).GetComponent<BindingMap>();
            Place((RectTransform)badge.transform, .220f, .033f, .117f, .176f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(badge.transform);
            var wearer = ((GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(CommonUiPrefabs.AvatarPath), rect)).GetComponent<BindingMap>();
            Place((RectTransform)wearer.transform, -.016f, .534f, .130f, .348f);
            wearer.Require<Image>("frame").sprite = CommonArt("_hero_s_frame_ally");
            wearer.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(wearer.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(wearer.gameObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(wearer.Require<Image>("frame"));
            var limit = Text(rect, "Artifact level", null, 31, .347f, .385f, .63f, .223f, Color.white);
            ConfigureArtifactRank(limit, false);
            var name = Text(rect, "Artifact name", null, 30, .347f, .603f, .63f, .229f, Color.white);
            var exp = Picture(rect, "Experience material", InventoryArt("ArtifactEnhancement/game_eff_unit_expup"),
                .022f, -.004f, .267f, .238f, true);
            var amount = Text(rect, "Material count", null, 32, .011f, .723f, .297f, .221f, Color.white,
                TextAlignmentOptions.Midline, false);
            ApplySummonTextOutline(amount);
            exp.enabled = amount.enabled = false;
            ApplySummonTextOutline(name);
            var locked = Picture(rect, "Locked", Art("cm_icon_etclock"), .005f, .062f, .083f, .22f, true);
            var selection = Picture(rect, "Selected artifact frame", Art("_select"), -.018f, -.01f, 1.044f, 1.018f);
            selection.type = Image.Type.Sliced;
            selection.pixelsPerUnitMultiplier = 1f / BagDesignScale;
            selection.enabled = false;
            var keys = new List<(string Key, Object Target)> { ("artifactCardButton", card), ("artifactCardPortrait", portrait),
                ("artifactCardBanner", banner), ("artifactCardRole", role), ("artifactCardLevel", badge.Require<GameText>("label")),
                ("artifactCardLimit", limit), ("artifactCardBadge", badge), ("artifactCardWearer", wearer),
                ("artifactCardName", name), ("artifactCardLock", locked), ("artifactCardSelection", selection),
                ("materialExp", exp), ("materialCount", amount) };
            var star = DraftSprite("TeamBadges/cm_icon_star");
            for (int i = 0; i < 5; i++)
            {
                keys.Add(("star" + i, Picture(rect, "Rarity star " + i, star, .014f + i * .059f, .787f, .071f, .185f, true)));
                float x = .35f + i * .084f;
                keys.Add(("breakSlot" + i, Picture(rect, "Breakthrough slot " + i, SummonArt("arti_gauge_bg"), x, .825f, .088f, .075f, true)));
                keys.Add(("break" + i, Picture(rect, "Breakthrough " + i, BagArt("arti_gauge_bar"), x, .825f, .088f, .075f, true)));
            }
            Bind(rect, keys.ToArray());
            ArtifactCardAuthor.ConfigureNew(rect.GetComponent<BindingMap>());
            SkillAnchorAuthor.ConfigureCard(rect.GetComponent<BindingMap>());
            PrefabUtility.RecordPrefabInstancePropertyModifications(wearer.transform);
            Save(rect.gameObject, ArtifactInventoryCardPath);
            UIViewRegistry.ValidatePrefab<ArtifactInventoryCard>(Load<GameObject>(ArtifactInventoryCardPath));
        }

        private static GameText ArtifactLabel(RectTransform parent, string name, string key, float size,
            float x, float y, float width, float height) =>
            Text(parent, name, ArtifactInventoryPrefix + key, size, x, y, width, height, Color.white);

        private static void AddArtifactButton(List<(string Key, Object Target)> bindings, RectTransform parent,
            string key, float x, float y, float width, Sprite sprite)
        {
            float height = parent.name == global::AstralOath.Client.Core.NodeLabel.Format("Enhancement choices") ? .45f : parent.name == global::AstralOath.Client.Core.NodeLabel.Format("Artifact detail") ? .09f : .15f;
            var button = Action(parent, key, ArtifactInventoryPrefix + key, 22, x, y, width, height,
                out var label, sprite ? sprite : BagArt("_btn_small_black"));
            bindings.Add(("artifactAction_" + key, button));
            bindings.Add(("artifactActionLabel_" + key, label));
        }
    }
}
