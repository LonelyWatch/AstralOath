using System;
using System.Linq;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        // Reuse the authored page and its nested templates. Neither the banner
        // catalogue nor the character gallery needs to be regenerated here.
        public static void GenerateSummonUiOnly()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            foreach (string path in new[] { SummonPrefabPath, ArtifactInformationPath })
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    ConfigureOffer(root.GetComponent<BindingMap>(), path == ArtifactInformationPath);
                    if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new InvalidOperationException(path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        public static void GenerateSummonOffersOnly()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            var root = PrefabUtility.LoadPrefabContents(SummonPrefabPath);
            try
            {
                ConfigureOffer(root.GetComponent<BindingMap>(), false);
                if (!PrefabUtility.SaveAsPrefabAsset(root, SummonPrefabPath))
                    throw new InvalidOperationException(SummonPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void GenerateSummonShadesOnly()
        {
            var root = PrefabUtility.LoadPrefabContents(SummonPrefabPath);
            try
            {
                ApplySummonShades(root.GetComponent<BindingMap>());
                if (!PrefabUtility.SaveAsPrefabAsset(root, SummonPrefabPath))
                    throw new InvalidOperationException(SummonPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void ApplySummonShades(BindingMap map)
        {
            // White HUD glyphs outside each sheet, in display bytes. SourceOverlay
            // does the conversion once and leaves the sheet and preview untouched.
            void Shade(string key, byte transmission)
            {
                var image = map.Require<GameObject>(key).GetComponent<Image>();
                image.color = new Color32(0, 0, 0, (byte)(255 - transmission));
                SourceOverlay.Apply(image);
            }
            Shade("infoPanel", 26);
            Shade("storagePanel", 39);
            Shade("confirmPanel", 29);
        }

        private static void ConfigureOffer(BindingMap map, bool artifact)
        {
            if (!artifact)
            {
                ApplySummonShades(map);
                var timer = map.Require<GameText>("eventCountdown");
                timer.color = new Color32(185, 212, 225, 255);
                map.Require<GameObject>("eventTimerRow").GetComponentInChildren<Image>(true).color = timer.color;
                var pity = map.Require<GameText>("pity");
                // Keep the clock at its authored top right. Raise the second baseline
                // and leave a little space at the right, as in the 110 s pickup frame.
                Place(pity.rectTransform, 0f, .474f, .98f, .48f);
                foreach (var line in new[] { timer, pity })
                {
                    line.fontSharedMaterial = map.Require<GameText>("singleLabel").fontSharedMaterial;
                    line.fontSize = line.fontSizeMax = 26;
                    line.fontSizeMin = 20;
                    line.enableAutoSizing = true;
                    line.richText = true;
                }
                foreach (var key in new[] { "single", "ten" })
                {
                    var button = (RectTransform)map.Require<GameButton>(key).transform;
                    button.anchoredPosition = new Vector2(button.anchoredPosition.x, SummonDrawInset * SummonCanvasScale);
                    map.Require<GameText>(key + "Label").color = new Color32(247, 247, 247, 255);
                }
                var outline = map.Require<GameText>("wishHero0Name").fontSharedMaterial;
                // 06:34, light armour behind the names. In the mobile SDF shader the
                // difference sets the inner edge and the sum sets the outer edge.
                outline.SetFloat("_FaceDilate", .295f);
                outline.SetFloat("_OutlineWidth", .325f);
                outline.SetFloat("_OutlineSoftness", .065f);
                outline.SetColor("_OutlineColor", new Color(.008f, .029f, .039f, 1f));
                for (int i = 0; i < 7; i++)
                {
                    var name = map.Require<GameText>("wishHero" + i + "Name");
                    var owned = map.Require<GameText>("wishHero" + i + "Owned");
                    name.margin = new Vector4(0, 0, 0, 1.25f);
                    owned.fontSharedMaterial = outline;
                    owned.color = new Color32(202, 202, 202, 255);
                    owned.margin = new Vector4(0, 1, 0, -1);
                    var shade = owned.transform.parent.GetComponentInChildren<Image>(true);
                    shade.color = new Color32(30, 38, 51, 223);
                }
                var count = map.Require<GameText>("wishButtonLabel");
                var wish = map.Require<GameButton>("wish").image;
                wish.color = new Color32(255, 255, 255, 218);
                SourceOverlay.Apply(wish);
                count.fontSharedMaterial = outline;
                count.color = new Color32(232, 237, 241, 255);
                count.margin = new Vector4(16.5f, 1, 0, -1);
                count.characterSpacing = 1.65f;
                EditorUtility.SetDirty(outline);
                AssetDatabase.SaveAssetIfDirty(outline);
            }

            var serialized = new SerializedObject(map);
            var entries = serialized.FindProperty("entries");
            string rootKey = artifact ? "maxPanel" : "resultHint";
            bool Has(string key) => Enumerable.Range(0, entries.arraySize).Any(i =>
                entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key);
            void Add(string key, Object component)
            {
                int index = entries.arraySize;
                entries.arraySize = index + 1;
                var binding = entries.GetArrayElementAtIndex(index);
                binding.FindPropertyRelative("key").stringValue = key;
                binding.FindPropertyRelative("component").objectReferenceValue = component;
            }
            if (!Has(rootKey))
            {
                if (artifact) BuildMaximumPreview(map, Add);
                else BuildRepeatHint(map, Add);
            }
            if (!artifact && !Has("inspectFeatured"))
            {
                // Leave the tabs, footer and system bar outside the hero hit area.
                var stage = (RectTransform)map.Require<CanvasGroup>("featuredActorLayer").transform;
                var hit = Area(stage, "Inspect hero", 0, 0, 0, 0);
                hit.anchorMin = hit.anchorMax = hit.pivot = Vector2.one * .5f;
                hit.sizeDelta = new Vector2(938, 710);
                hit.anchoredPosition = new Vector2(-73, 26);
                var frame = (RectTransform)map.Require<GameObject>("artifactFrame").transform;
                var row = (RectTransform)map.Require<GameObject>("infoRowTemplate").transform;
                GameButton Inspect(RectTransform rect)
                {
                    var button = Button(rect, null, Color.clear);
                    button.transition = Selectable.Transition.None;
                    button.navigation = new Navigation { mode = Navigation.Mode.None };
                    return button;
                }
                Add("inspectFeatured", Inspect(hit));
                Add("inspectArtifact", Inspect(Area(frame, "Inspect artifact", 0, 0, 1, 1)));
                Inspect(row);
            }
            if (!artifact && !Has("infoPickup")) BuildPickupDetails(map, Add);
            if (!artifact && !Has("storageEmpty")) BuildStorageTabs(map, Add);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (!artifact)
            {
                if (!Has("storageBatch")) ConfigureLibrary(map, Add);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                ConfigureLibraryVisuals(map);
                ConfigureRateContrast(map);
            }
            map.Validate();
            if (artifact)
            {
                var side = map.Require<RectTransform>("maxPanel");
                foreach (string row in new[] { "MaxAttackRow", "MaxHealthRow" })
                    side.Find(row).GetComponent<Image>().color = new Color32(63, 63, 63, 10);
                for (int i = 0; i < 5; i++)
                    side.Find("Break" + i).GetComponent<Image>().preserveAspect = false;
            }
            else
            {
                var hint = (RectTransform)map.Require<GameObject>("resultHint").transform;
                hint.sizeDelta = new Vector2(340, 71) * SummonCanvasScale;
                hint.anchoredPosition = new Vector2(-362, 86) * SummonCanvasScale;
                Place((RectTransform)hint.Find("Pointer"), 67f / 340, 62f / 71, 24f / 340, 14f / 71);
                foreach (string key in new[] { "resultPickup", "resultGuarantee" })
                {
                    var text = map.Require<GameText>(key);
                    Place(text.rectTransform, .048f, key == "resultPickup" ? .15f : .46f, .91f, .345f);
                    text.fontStyle = FontStyles.Bold;
                }
            }
        }

        private static void BuildPickupDetails(BindingMap map, Action<string, Object> add)
        {
            var list = map.Require<RectTransform>("infoItems");
            var header = Area(list, "Pickup details", 0, 0, 1, 0);
            header.pivot = new Vector2(.5f, 1);
            header.sizeDelta = new Vector2(0, 155);
            header.anchoredPosition = Vector2.zero;
            add("infoPickup", header.gameObject);
            foreach (string kind in new[] { "Hero", "Artifact" })
            {
                bool hero = kind == "Hero";
                string key = "info" + kind;
                var tab = Area(header, kind, hero ? .018f : .547f, .01f, .453f, .92f);
                var hit = Button(tab, null, Color.clear);
                hit.transition = Selectable.Transition.None;
                add(key + "Inspect", hit);
                var icon = Area(tab, "Thumbnail", 0, .015f, .26f, .94f);
                if (hero) Picture(icon, "Background", CommonArt("_hero_s_bg_ally"), 0, 0, 1, 1, true);
                add(key + "Icon", Picture(icon, "Portrait", null, 0, 0, 1, 1, true));
                if (hero)
                {
                    Picture(icon, "Border", CommonArt("_hero_s_frame_enemy"), -.034f, -.034f, 1.068f, 1.068f, true);
                    add("infoRole", Picture(icon, "Class", null, -.06f, .015f, .34f, .34f, true));
                    add("infoElement", Picture(icon, "Element", null, .75f, .015f, .28f, .28f, true));
                }
                var label = Text(tab, "Name", null, 26, .29f, hero ? -.025f : .185f, .71f, .285f);
                label.enableAutoSizing = true;
                label.fontSizeMin = 18;
                label.fontSizeMax = 26;
                add(key + "Name", label);
                for (int i = 0; i < 6; i++)
                    add(key + "Star" + i, Picture(tab, "Grade " + i, DraftSprite("TeamBadges/cm_icon_star"),
                        .29f + .055f * i, hero ? .256f : .48f, .07f, .249f, true).gameObject);
                if (!hero) continue;
                var preview = Area(tab, "Preview", .29f, .586f, .466f, .405f);
                add("infoPreview", Button(preview, CommonArt("_btn_small_black"), Color.white));
                add("infoPreviewLabel", Text(preview, "Label", null, 25, .03f, 0, .94f, 1,
                    alignment: TextAlignmentOptions.Center));
            }
            header.gameObject.SetActive(false);
        }

        private static void BuildStorageTabs(BindingMap map, Action<string, Object> add)
        {
            var panel = (RectTransform)map.Require<GameText>("storageTitle").transform.parent;
            var face = panel.GetComponent<Image>();
            face.type = Image.Type.Sliced;
            face.pixelsPerUnitMultiplier = 1f / SummonCanvasScale;
            foreach (var kind in new[] { "Hero", "Artifact" })
            {
                string key = "storage" + kind;
                var rect = Area(panel, key, kind == "Hero" ? .525f : .747f, .023f, .218f, .104f);
                add(key, Button(rect, null, Color.clear));
                add(key + "Selected", Picture(rect, "Selected", DraftSprite("_tap_select_blue2"), 0, 0, 1, 1).gameObject);
                add(key + "Label", Text(rect, "Label", null, 30, 0, .12f, 1, .83f,
                    alignment: TextAlignmentOptions.Center));
            }
            var bar = Picture(panel, "Divider", SummonArt("_bar_23"), .022f, .116f, .956f, .022f);
            bar.type = Image.Type.Sliced;
            bar.color = new Color32(255, 255, 255, 127);
            var empty = Area(panel, "Empty storage", .15f, .5f, .7f, .12f);
            add("storageEmpty", empty.gameObject);
            var ink = new Color32(140, 154, 170, 200);
            Picture(empty, "Information", Art("cm_icon_etcinfor"), .47f, 0, .06f, .39f, true).color = ink;
            add("storageEmptyLabel", Text(empty, "Description", null, 24, 0, .42f, 1, .44f,
                ink, TextAlignmentOptions.Center));
            empty.gameObject.SetActive(false);
        }

        private static void ConfigureLibrary(BindingMap map, Action<string, Object> add)
        {
            var panel = (RectTransform)map.Require<GameText>("storageTitle").transform.parent;
            // 2348 x 1320 recording at 02:24 and 02:26. LayoutTail fits the whole
            // sheet on narrow screens rather than squeezing its right hand column.
            const float px = 1080f / 1320f;
            void Fit(RectTransform r, float x, float y, float w, float h)
            {
                r.anchorMin = r.anchorMax = Vector2.up;
                r.pivot = Vector2.one * .5f;
                r.sizeDelta = new Vector2(w, h) * px;
                r.anchoredPosition = new Vector2(x + w * .5f, -y - h * .5f) * px;
            }
            RectTransform Box(string name, float x, float y, float w, float h)
            {
                var r = Area(panel, name, 0, 0, 0, 0);
                Fit(r, x, y, w, h);
                return r;
            }
            var muted = new Color32(166, 204, 210, 255);
            GameText Label(RectTransform r, string key, int size, TextAlignmentOptions align, Color color)
            {
                var label = Text(r, "Label", null, size, 0, 0, 1, 1, color, align);
                add(key, label);
                return label;
            }
            void Rule(string name, float x, float y, float width)
            {
                var image = Paint(Box(name, x, y, width, 14), CommonArt("_bar_2"),
                    new Color32(255, 255, 255, 52), sliced: true);
                SourceOverlay.Apply(image);
            }
            GameButton Control(string key, string sprite, float x, float y, float w, float h, int size)
            {
                var r = Box(key, x, y, w, h);
                var b = Button(r, CommonArt(sprite), Color.white);
                PressSprites(b, CommonArt(sprite), CommonArt(sprite + "_p"));
                add(key, b);
                Label(r, key + "Label", size, TextAlignmentOptions.Center, Color.white);
                add(key + "Ink", r.gameObject.AddComponent<CanvasGroup>());
                return b;
            }
            var baseImage = panel.GetComponent<Image>();
            baseImage.raycastTarget = true;
            panel.sizeDelta = new Vector2(1746f, 1022f) * px;
            panel.anchoredPosition = new Vector2(-15, 7) * px;
            // Nothing on the sheet closes it implicitly. Only the surrounding
            // scrim and the close hint should return to the summon screen.
            var outside = map.Require<GameObject>("storagePanel");
            var back = outside.AddComponent<GameButton>();
            back.targetGraphic = outside.GetComponent<Image>();
            back.transition = Selectable.Transition.None;
            add("storageDismiss", back);
            var surface = panel.gameObject.AddComponent<GameButton>();
            surface.targetGraphic = baseImage;
            surface.transition = Selectable.Transition.None;
            add("storageSurface", surface);
            var close = map.Require<GameButton>("storageClose");
            var rect = (RectTransform)close.transform;
            rect.SetParent(outside.transform, false);
            close.image.sprite = null;
            close.image.color = Color.clear;
            close.transition = Selectable.Transition.None;
            var hint = rect.GetComponentInChildren<GameText>(true);
            hint.fontSize = 23;
            hint.color = new Color32(255, 255, 255, 155);
            hint.alignment = TextAlignmentOptions.MidlineLeft;
            add("storageDismissLabel", hint);
            var cross = Picture(rect, "Cross", Art("cm_icon_etcclose"), 0, 0, 1, 1, true);
            cross.color = hint.color;
            cross.rectTransform.anchorMin = cross.rectTransform.anchorMax = new Vector2(0, .5f);
            cross.rectTransform.anchoredPosition = new Vector2(54, 0);
            cross.rectTransform.sizeDelta = new Vector2(24, 24);

            var title = map.Require<GameText>("storageTitle");
            title.fontSize = 39;
            title.fontStyle = FontStyles.Bold;
            var line = panel.Find("Divider").GetComponent<Image>();
            Fit(line.rectTransform, 22, 111, 1042, 30);
            SourceOverlay.Apply(line);
            var empty = (RectTransform)map.Require<GameObject>("storageEmpty").transform;
            Fit(empty, 181, 542, 760, 111);
            foreach (var ink in empty.GetComponentsInChildren<Graphic>(true))
                ink.color = new Color32(141, 157, 169, 131);
            foreach (var kind in new[] { "Hero", "Artifact" })
            {
                string key = "storage" + kind;
                Fit((RectTransform)map.Require<GameButton>(key).transform, kind == "Hero" ? 605 : 817, 24, 212, 103);
                map.Require<GameText>(key + "Label").fontSize = 30;
                SourceOverlay.Apply(map.Require<GameObject>(key + "Selected").GetComponent<Image>());
            }
            Label(Box("StorageNotice", 51, 141, 663, 72), "storageHelp", 28, TextAlignmentOptions.MidlineLeft, muted);
            Rule("ListRule", 48, 221, 1003);
            Control("storageAll", "_btn_small_black", 767, 140, 184, 72, 28);
            var mode = Box("BatchMode", 962, 140, 84, 72);
            var modeButton = Button(mode, CommonArt("_btn_small_black"), Color.white);
            modeButton.transition = Selectable.Transition.None;
            add("storageBatch", modeButton);
            add("storageBatchOn", Picture(mode, "Active", CommonArt("_btn_small_white"), 0, 0, 1, 1).gameObject);
            add("storageBatchIcon", Picture(mode, "Check", CommonArt("cm_checkicon2"), 0, 0, 1, 1, true));
            var veil = Paint(Box("SummaryShade", 1084, 15, 648, 991), null, new Color32(0, 0, 0, 58));
            SourceOverlay.Apply(veil);
            Label(Box("FreeSlots", 1118, 34, 580, 80), "storageRoom", 31, TextAlignmentOptions.MidlineLeft, muted);
            Rule("RoomRule", 1115, 119, 596);
            Rule("ActionsRule", 1115, 797, 596);
            Label(Box("ChosenCount", 1115, 804, 596, 76), "storageCount", 31, TextAlignmentOptions.Center,
                new Color32(169, 180, 191, 255));
            Control("storageClear", "_btn_gold", 1117, 883, 287, 96, 31);
            Control("storageConfirm", "_btn_green", 1416, 883, 287, 96, 31);
            var picks = Box("ChosenSlots", 1116, 161, 588, 622);
            add("storageSlots", picks);
            for (int i = 0; i < 10; ++i)
            {
                var entry = Area(picks, "Slot" + i, 0, 0, 0, 0);
                Fit(entry, i % 5 * 118, i / 5 * 123, 110, 110);
                var button = Button(entry, CommonArt("_btn_small_black"), Color.white);
                button.transition = Selectable.Transition.None;
                Picture(entry, "Portrait", null, 0, 0, 1, 1, true);
                entry.gameObject.SetActive(false);
            }
        }

        private static void ConfigureLibraryVisuals(BindingMap map)
        {
            var panel = map.Require<GameText>("storageTitle").transform.parent;
            panel.GetComponent<Image>().color = new Color32(248, 247, 243, 255);
            panel.Find("SummaryShade").GetComponent<Image>().color = new Color32(0, 0, 0, 30);
            var titleRule = panel.Find("Divider").GetComponent<Image>();
            titleRule.pixelsPerUnitMultiplier = 1.8f;
            foreach (string key in new[] { "storageClear", "storageConfirm" })
                SourceOverlay.Apply(map.Require<GameButton>(key).image);

            // The single selector uses one circular check. The multi-select state
            // adds two trailing discs, keeping the check clear of the outlines.
            var face = map.Require<Image>("storageBatchIcon");
            var active = (RectTransform)map.Require<GameObject>("storageBatchOn").transform;
            var disk = SummonArt("Panels/GlowWhiteCircle2");
            face.sprite = disk;
            face.color = new Color32(113, 113, 113, 255);
            Place(face.rectTransform, .193f, .131f, .614f, .738f);
            if (face.transform.childCount == 0)
            {
                var mark = Load<Sprite>(Common + "Textures/HeroRoster/CmIconCheckB.png");
                Picture(face.rectTransform, "Tick", mark, .18f, .15f, .69f, .61f, true).color = Color.black;
                for (int i = 2; i >= 0; --i)
                {
                    float x = .052f + i * .148f;
                    Picture(active, "Ring" + i, disk, x - .027f, .086f, .659f, .828f, true);
                    Picture(active, "Disc" + i, disk, x, .128f, .605f, .744f, true).color = Color.black;
                }
                Picture(active, "Tick", mark, .17f, .244f, .415f, .45f, true);
            }
        }

        private static void ConfigureRateContrast(BindingMap map)
        {
            foreach (string kind in new[] { "Hero", "Artifact" })
            {
                var section = map.Require<GameText>("info" + kind + "Total").transform.parent;
                var heading = section.GetChild(1).GetComponent<Image>();
                // Honor the original display colour of the translucent heading band.
                // The standard linear blend read 57/71/91 over the blue sheet.
                heading.material = Load<Material>(SourceOverlay.MaterialPath);
                heading.color = new Color32(110, 156, 210, 76);
            }
            foreach (string key in new[] { "infoRatesTabSelected", "infoNotesTabSelected" })
                SourceOverlay.Apply(map.Require<GameObject>(key).GetComponent<Image>());
            var header = (RectTransform)map.Require<GameObject>("infoPickup").transform;
            header.sizeDelta = new Vector2(0, 169);
            var hero = (RectTransform)map.Require<GameButton>("infoHeroInspect").transform;
            var artifact = (RectTransform)map.Require<GameButton>("infoArtifactInspect").transform;
            Place(hero, .026f, .045f, .453f, .88f);
            Place(artifact, .555f, .03f, .453f, .89f);
            var preview = map.Require<GameButton>("infoPreview");
            SourceOverlay.Apply(preview.image);
            var previewRect = (RectTransform)preview.transform;
            if (!previewRect.Find("Magnifier"))
                Picture(previewRect, "Magnifier", SummonArt("Panels/MoonZoom"), .048f, .175f, .162f, .65f, true)
                    .color = new Color32(146, 146, 146, 255);
            var text = map.Require<GameText>("infoPreviewLabel");
            Place(text.rectTransform, .208f, 0, .72f, 1);
            text.color = new Color32(152, 154, 158, 255);
        }

        private static void BuildRepeatHint(BindingMap map, Action<string, Object> add)
        {
            // gacha_summary: pin the pointer to the cost plate, independent of aspect.
            var result = (RectTransform)map.Require<GameObject>("resultPanel").transform;
            var hint = Area(result, "Repeat hint", 0, 0, 0, 0);
            hint.anchorMin = hint.anchorMax = Vector2.right;
            hint.pivot = Vector2.zero;
            Paint(hint, SummonArt("cm_ballonsm"), Color.white, sliced: true).pixelsPerUnitMultiplier = 1f / SummonCanvasScale;
            Picture(hint, "Pointer", SummonArt("cm_ballonsm_arrow"), 0, 0, 0, 0);
            foreach (var key in new[] { "resultPickup", "resultGuarantee" })
            {
                var text = Text(hint, key, null, 28, 0, 0, 0, 0,
                    new Color32(79, 52, 35, 255));
                text.richText = true;
                text.fontSizeMin = 19;
                text.fontSizeMax = 28;
                text.enableAutoSizing = true;
                add(key, text);
            }
            hint.gameObject.SetActive(false);
            add("resultHint", hint.gameObject);
        }

        private static void BuildMaximumPreview(BindingMap map, Action<string, Object> add)
        {
            // artifact_tooltip: second card aligned with the top of the first.
            // Fixed offsets are local to this card, in 1080p canvas units.
            var side = Area((RectTransform)map.transform, "Max skill", 0, 0, 0, 0);
            side.anchorMin = side.anchorMax = side.pivot = Vector2.one * .5f;
            side.sizeDelta = new Vector2(465, 516);
            side.SetSiblingIndex(map.Require<GameObject>("painting").transform.GetSiblingIndex());
            add("maxPanel", side);
            RectTransform Slot(string name, float x, float y, float w, float h)
            {
                var rect = Area(side, name, 0, 0, 0, 0);
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
                rect.anchoredPosition = new Vector2(x, -y);
                rect.sizeDelta = new Vector2(w, h);
                return rect;
            }
            GameText Label(string key, float size, float x, float y, float w, float h, Color tint,
                TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
            {
                var text = Text(side, key, null, size, 0, 0, 0, 0, tint, align);
                var rect = text.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
                rect.anchoredPosition = new Vector2(x, -y);
                rect.sizeDelta = new Vector2(w, h);
                add(key, text);
                return text;
            }
            var border = Slot("Border", -48, -48, 561, 612);
            Paint(border, CommonArt("_box_black_white"), Color.white, true, true).pixelsPerUnitMultiplier = 1f / SummonCanvasScale;
            Label("maxTitle", 29, 12, 29, 441, 54, Mist, TextAlignmentOptions.Center);
            Paint(Slot("Divider", 16, 94, 433, 10), CommonArt("_bar_2"), new Color32(177, 177, 177, 120), sliced: true);
            Paint(Slot("Level prefix", 30, 115, 45, 35), InventoryArt("Catalog/hero_lv_artiskill"), Color.white).preserveAspect = true;
            var level = Label("maxLevel", 35, 75, 110, 268, 42, Color.white);
            level.font = Load<TMP_FontAsset>(Common + "Fonts/HeroLevelDigits.asset");
            level.fontSharedMaterial = level.font.material;
            level.richText = true;
            level.text = "M<color=#9B6B39>/11</color>";
            for (int i = 0; i < 5; i++)
                Paint(Slot("Break " + i, 28 + 45 * i, 158, 45, 13), BagArt("arti_gauge_bar"), Color.white);
            void Stat(string key, string icon, float y)
            {
                Paint(Slot(key + " row", 28, y, 317, 46), SummonArt("_btn_white"), Color.white);
                Paint(Slot(key + " icon", 39, y + 9, 28, 28), InventoryArt("Equipment/cm_icon_stat_" + icon), Color.white).preserveAspect = true;
                Label(key + "Label", 26, 76, y, 143, 46, new Color32(144, 144, 144, 255));
                Label(key, 33, 214, y, 118, 46, Color.white, TextAlignmentOptions.MidlineRight);
            }
            Stat("maxAttack", "att", 184);
            Stat("maxHealth", "max_hp", 234);
            var skill = Label("maxDescription", 25, 27, 300, 411, 194, Color.white, TextAlignmentOptions.TopLeft);
            skill.enableWordWrapping = skill.richText = true;
            skill.fontSizeMin = 18;
            skill.fontSizeMax = 25;
            skill.enableAutoSizing = true;
            side.gameObject.SetActive(false);
        }
    }
}
