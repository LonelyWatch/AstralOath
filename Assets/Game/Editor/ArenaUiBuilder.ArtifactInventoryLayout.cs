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
        private static readonly Color32 ArtifactRankInk = new Color32(255, 166, 48, 255);

        private static BindingMap ArtifactSalePrompt(RectTransform backdrop)
        {
            var panel = SourceConfirmation(backdrop, "ArtifactSaleConfirm", 0, .5f, 1, 0);
            ((RectTransform)panel.transform).sizeDelta = new Vector2(0, 585);
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel.transform);
            panel.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel.gameObject);
            return panel;
        }

        // Upgrade only the card's rank ink and the sale child of the existing blocking layer.
        // Unity also serializes unrelated nested prefab caches on save. Keep those original bytes.
        public static void UpdateArtifactBagActions()
        {
            string Id(Object value)
            {
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out _, out long id))
                    throw new InvalidDataException("Artifact inventory control has no persistent identity.");
                return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            void Upgrade(string path, Dictionary<string, string[]> fields, System.Action<BindingMap> apply, bool addsPanel)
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
                        // One prefab instance, its stripped RectTransform and the nested BindingMap.
                        if (added.Count != (addsPanel ? 3 : 0))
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

            var rank = Load<GameObject>(ArtifactInventoryCardPath).GetComponent<BindingMap>()
                .Require<GameText>("artifactCardLimit");
            var detail = Load<GameObject>(HeroInventoryPrefabPath).GetComponent<BindingMap>().Require<GameText>("artifactLevel");
            Color ink = detail.color;
            FontStyles style = detail.fontStyle;
            if (rank.color != ink || rank.fontStyle != style)
                Upgrade(ArtifactInventoryCardPath, new Dictionary<string, string[]>
                {
                    [Id(rank)] = new[] { "m_fontColor", "m_fontStyle" }
                }, map =>
                {
                    var label = map.Require<GameText>("artifactCardLimit");
                    label.color = ink;
                    label.fontStyle = style;
                }, false);

            var page = Load<GameObject>(HeroInventoryPrefabPath).GetComponent<BindingMap>();
            var host = page.Require<GameObject>("artifactConfirmation").transform;
            if (host.Find(global::AstralOath.Client.Core.NodeLabel.Path("ArtifactSaleConfirm")))
            {
                page.Require<BindingMap>("artifactSaleConfirm");
                return;
            }
            Upgrade(HeroInventoryPrefabPath, new Dictionary<string, string[]>
            {
                [Id(host)] = new[] { "m_Children" }, [Id(page)] = new[] { "entries" }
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
            }, true);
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
            var limit = Text(rect, "Artifact level", null, 31, .347f, .385f, .63f, .223f, ArtifactRankInk);
            limit.fontStyle = FontStyles.Bold;
            var name = Text(rect, "Artifact name", null, 30, .347f, .603f, .63f, .229f, Color.white);
            var exp = Picture(rect, "Experience material", InventoryArt("ArtifactEnhancement/game_eff_unit_expup"),
                .022f, -.004f, .267f, .238f, true);
            var amount = Text(rect, "Material count", null, 32, .011f, .723f, .297f, .221f, Color.white,
                TextAlignmentOptions.Midline, false);
            ApplySummonTextOutline(amount);
            exp.enabled = amount.enabled = false;
            ApplySummonTextOutline(limit);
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
