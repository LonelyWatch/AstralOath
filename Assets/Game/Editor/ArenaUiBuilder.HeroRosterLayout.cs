using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.Collections.Generic;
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
        private static readonly Color32 RosterMuted = new Color32(171, 179, 191, 255);
        private static readonly Color32 RosterLevelColor = new Color32(255, 150, 40, 255);

        private static Sprite RosterArt(string stem) => Load<Sprite>(InventoryTextures + "Roster/" + stem + ".png");

        private static Sprite HeroCardElementArt(string element) =>
            element == "fire" || element == "ice" || element == "wind"
                ? RosterArt("cm_icon_pro" + element)
                : HudSprite("cm_icon_prom" + element);

        private static Sprite HeroZodiacArt(string zodiac)
        {
            string stem = zodiac switch
            {
                "aries" => "ram",
                "taurus" => "bull",
                "gemini" => "twins",
                "cancer" => "crab",
                "leo" => "lion",
                "virgo" => "maiden",
                "libra" => "scales",
                "scorpio" => "scorpion",
                "sagittarius" => "archer",
                "capricorn" => "goat",
                "aquarius" => "waterbearer",
                "pisces" => "fish",
                _ => null
            };
            return stem == null ? null : RosterArt("cm_icon_zodiac_" + stem);
        }

        private static List<(string Key, Object Target)> BuildHeroRosterLayout(RectTransform roster, out RectTransform composition)
        {
            var starField = Picture(roster, "Hero detail star field", RosterArt("base_unit_blue"), 0, 0, 1, 1);
            SourceOverlay.ApplyBackdrop(starField);
            starField.color = new Color32(234, 214, 199, 255);
            var backdropAspect = starField.gameObject.AddComponent<AspectRatioFitter>();
            backdropAspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            backdropAspect.aspectRatio = starField.sprite.rect.width / starField.sprite.rect.height;
            var shading = Area(roster, "Hero detail shading", 0, 0, 1, 1);
            composition = Area(roster, "Hero composition", 0, 0, 1, 1);
            var header = Area(roster, "Hero header composition", 0, 0, 1, 1);
            Paint(Area(header, "Hero header shade", 0, 0, 1, .092f), null, Black(.18f));
            PlaceAccountHeader(header, AstralOath.Client.Home.AccountHeaderPage.Hero);

            var detail = Area(composition, "Selected hero detail", 0, 0, 1, 1);
            var detailIllustration = Paint(Area(detail, "Selected hero illustration", .24f, .14f, .54f, .80f),
                null, Color.white);
            detailIllustration.preserveAspect = true;

            var portraitFrame = Area(detail, "Portrait frame", 0, 0, 1, 1);
            var portraitRoot = Area(portraitFrame, "Native hero portrait", 0, 0, 1, 1);
            var detailPortrait = portraitRoot.gameObject.AddComponent<RawImage>();
            detailPortrait.raycastTarget = false;
            detailPortrait.enabled = false;

            // hero_detail_base.csb puts this raw gradient in front of the portrait,
            // while both tabs' controls remain above it. Source scale is (90,-1.67).
            var footer = Picture(detail, "Hero footer fade", Art("_grow_s"), 0, 0, 0, 0);
            var footerRect = footer.rectTransform;
            footerRect.anchorMin = footerRect.anchorMax = new Vector2(.5f, 0);
            footerRect.pivot = new Vector2(.5f, .5f);
            footerRect.sizeDelta = new Vector2(20f * 90f, 113f * 1.67f) * HomeDesignScale;
            footerRect.anchoredPosition = new Vector2(0, 113f * 1.67f * .5f) * HomeDesignScale;
            footerRect.localScale = new Vector3(1, -1, 1);
            footer.color = new Color32(255, 255, 255, 204);
            SourceOverlay.Apply(footer);

            BuildHeroDetailRail(detail);
            var bindings = BuildHeroEquipmentSlots(detail);

            var traits=Area(detail,"Hero attributes",.0705f,.110f,.33f,.054f);
            var traitLayout=traits.gameObject.AddComponent<HorizontalLayoutGroup>();
            traitLayout.childControlWidth=true;
            traitLayout.childControlHeight=true;
            traitLayout.childForceExpandWidth=false;
            traitLayout.childForceExpandHeight=false;
            traitLayout.childAlignment=TextAnchor.MiddleLeft;
            traitLayout.spacing=4f;
            Image TraitIcon(string name)
            {
                var image=Picture(traits,name,null,0,0,0,0,true);
                var layout=image.gameObject.AddComponent<LayoutElement>();
                layout.preferredWidth=36;
                layout.preferredHeight=39;
                return image;
            }
            GameText TraitName(string name)=>Text(traits,name,null,27,0,0,1,1,new Color32(170,170,170,255));
            var detailElement=TraitIcon("Element");
            var elementName=TraitName("Element name");
            var detailRole=TraitIcon("Class");
            var roleName=TraitName("Class name");
            var zodiacIcon=TraitIcon("Zodiac");
            var zodiacName=TraitName("Zodiac name");

            var nameLine = Area(detail, "Name and rarity", .072f, .155f, .338f, .062f);
            var nameLayout = nameLine.gameObject.AddComponent<HorizontalLayoutGroup>();
            nameLayout.childControlWidth = true;
            nameLayout.childControlHeight = true;
            nameLayout.childForceExpandWidth = false;
            nameLayout.childForceExpandHeight = true;
            nameLayout.childAlignment = TextAnchor.MiddleLeft;
            nameLayout.spacing = 10f;
            var heroName = Text(nameLine, "Hero name", null, 49, 0, 0, 1, 1);
            heroName.fontStyle = FontStyles.Bold;
            heroName.richText = false;
            var stars = Area(nameLine, "Rarity icons", 0, 0, 0, 1);
            stars.gameObject.AddComponent<LayoutElement>().preferredWidth = 165;
            var heroStars = Text(detail, "Rarity text", null, 1, 0, 0, 0, 0, Color.clear);
            heroStars.gameObject.SetActive(false);

            Paint(Area(detail, "Name divider", .068f, .231f, .180f, .013f), Art("_bar_23"),
                new Color32(255, 255, 255, 65), sliced: true);
            var heroLevel = Text(detail, "Hero level", null, 43, .073f, .261f, .18f, .056f, RosterLevelColor);
            heroLevel.fontStyle = FontStyles.Bold;

            bindings.AddRange(new (string Key, Object Target)[]
            {
                ("rosterComposition", composition), ("rosterHeaderComposition", header),
                ("rosterShading", shading),
                ("rosterDetail", detail), ("detailName", heroName), ("detailLevel", heroLevel),
                ("detailStars", heroStars), ("detailIllustration", detailIllustration),
                ("detailPortrait", detailPortrait), ("detailElement", detailElement), ("detailRole", detailRole),
                ("detailElementName", elementName), ("detailRoleName", roleName),
                ("detailZodiac", zodiacIcon), ("detailZodiacName", zodiacName)
            });
            for (int index = 0; index < 6; index++)
            {
                var star = Paint(Area(stars, "Star " + (index + 1), .139f * index, .11f, .226f, .74f),
                    null, Color.white);
                star.preserveAspect = true;
                bindings.Add(("detailStar" + index, star));
            }
            BuildHeroDetailStats(detail, bindings);

            var rightShadow = Picture(detail, "Roster list vignette", Art("_grow"), .741f, -.178f, .48f, 1.38f);
            rightShadow.color = Black(.93f);
            BuildTransferPage(composition, bindings);
            BuildHeroRosterList(composition, header, bindings);
            return bindings;
        }

        private static void BuildHeroDetailRail(RectTransform detail)
        {
            var rail = Area(detail, "Hero detail sections", 0, .092f, .058f, .908f);
            Paint(rail, RosterArt("_box_gray"), new Color32(132, 142, 196, 255));
            var selected = Picture(detail, "Equipment tab highlight", InventoryArt("_tap_select_blue"),
                0, .197f, .078f, .087f);
            selected.color = Color.white;

            string[] tabs = { "icon_menu_hero", "icon_menu_equip", "icon_menu_profile", "icon_menu_story" };
            for (int index = 0; index < tabs.Length; index++)
            {
                var art = index == 1 ? InventoryArt(tabs[index]) : RosterArt(tabs[index]);
                Picture(detail, tabs[index], art, .010f, .102f + index * .104f, .038f, .066f, true);
            }
        }

        private static List<(string Key, Object Target)> BuildHeroEquipmentSlots(RectTransform detail)
        {
            BuildRoundActionButton();
            var bindings = new List<(string Key, Object Target)>();
            var equipment = Area(detail, "Hero equipment slots", 0, 0, 1, 1);
            var rightColumn = BuildGearColumn(equipment);
            string[] equipmentTypes = { "weapon", "helm", "armor", "neck", "ring", "boots" };
            for (int index = 0; index < equipmentTypes.Length; index++)
            {
                bool left = index < 3;
                string type = equipmentTypes[index];
                var slot = InstantiateEquipmentSlot(left ? equipment : rightColumn, "Empty " + type + " slot",
                    RosterArt("cm_item_slot_0"), RosterArt("cm_icon_par" + type), !left);
                float x = left ? (index == 0 ? 449f : 450f) : 909f;
                float y = index % 3 == 0 ? 397f : index % 3 == 1 ? 292f : 188f;
                if (left) PlaceHeroControl(slot, x / 1280f, y / 720f, 98, 99);
                else PlaceGearColumnItem(slot, x, y, 98, 99);
                bindings.Add(("equipmentSlot_" + type, slot.GetComponent<BindingMap>()));
            }

            var artifact = InstantiateEquipmentSlot(rightColumn, "Empty artifact slot",
                RosterArt("cm_item_slot_arti_0"), RosterArt("cm_icon_pararti"), true, artifact: true);
            PlaceGearColumnItem(artifact, 929, 539, 123, 137);

            var actions = new[]
            {
                ("icon_menu_equip", "roster_manage_equipment"),
                ("icon_menu_equip_auto", "roster_auto_equip"),
                ("icon_menu_unequip_auto", "roster_remove_all")
            };
            for (int index = 0; index < actions.Length; index++)
            {
                float x = .424f + index * .071f;
                var action = Prefab(detail, "RoundActionButton", x, .811f, .065f, .134f);
                action.name = global::AstralOath.Client.Core.NodeLabel.Format(actions[index].Item2);
                PlaceHeroControl(action, x + .0325f, 89f / 720f, 95, 97);
                var map = action.GetComponent<BindingMap>();
                var button = map.Require<GameButton>("button");
                button.transition = Selectable.Transition.None;
                var plate = (Image)button.targetGraphic;
                plate.sprite = RosterArt("_btn_blue_r");
                var icon = map.Require<Image>("icon");
                icon.sprite = index == 0 ? InventoryArt(actions[index].Item1) : RosterArt(actions[index].Item1);
                icon.enabled = true;
                Place(icon.rectTransform, 14.5f / 95f, 13.5f / 97f, 65f / 95f, 65f / 97f);
                var caption = map.Require<GameText>("caption");
                caption.text = labels[InventoryPrefix + actions[index].Item2];
                foreach (var component in new Object[] { action.gameObject, button, plate, icon, icon.rectTransform, caption })
                    PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            }
            var inspect = Picture(detail, "Inspect equipment", CommonArt("_btn_small_black"), .651f, .831f, .043f, .077f, true);
            PlaceHeroControl(inspect.rectTransform, .6725f, 91f / 720f, 60, 60);
            Picture(inspect.rectTransform, "Inspect icon", RosterArt("icon_menu_zoom"), .185f, .185f, .63f, .63f, true)
                .color = new Color32(255, 255, 255, 127);
            return bindings;
        }

        private static void PlaceHeroControl(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(x, y);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(width, height) * HomeDesignScale;
            if (global::AstralOath.Editor.NamePrefabs.IsPartOfPrefabInstance(rect))
                global::AstralOath.Editor.NamePrefabs.RecordPrefabInstancePropertyModifications(rect);
        }

        private static RectTransform BuildGearColumn(RectTransform equipment)
        {
            var layout = equipment.Find(global::AstralOath.Client.Core.NodeLabel.Path("Gear column layout")) as RectTransform;
            if (!layout) layout = Area(equipment, "Gear column layout", 0, 0, 1, 1);
            var row = layout.GetComponent<HorizontalLayoutGroup>() ?? layout.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset();
            row.spacing = 0;
            row.childAlignment = TextAnchor.LowerLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = true;
            row.childScaleWidth = row.childScaleHeight = false;

            RectTransform Part(string name, float minimum, float preferred, float flexible)
            {
                var rect = layout.Find(global::AstralOath.Client.Core.NodeLabel.Path(name)) as RectTransform;
                if (!rect) rect = Area(layout, name, 0, 0, 1, 1);
                var item = rect.GetComponent<LayoutElement>() ?? rect.gameObject.AddComponent<LayoutElement>();
                item.minWidth = minimum;
                item.preferredWidth = preferred;
                item.flexibleWidth = flexible;
                return rect;
            }

            // Preserve the 1920-wide design and the original narrow roster gap.
            // Above 1920, reflect the left slot around the actual bottom action
            // center, retaining the original 5.7 UI-unit midpoint offset:
            // R = 2*(.5275W) - (.35078125W) + 11.4.
            // Below 1920 only the leading space shrinks; the trailing 556.5
            // minimum keeps the existing roster clearance. Layout owns the
            // zero-width column marker; each visible slot keeps a fixed rect.
            Part("Column leading space", 0, 909 * HomeDesignScale, .70421875f);
            var column = Part("Gear column", 0, 0, 0);
            Part("Column trailing space", 371 * HomeDesignScale, 371 * HomeDesignScale, .29578125f);
            return column;
        }

        private static void PlaceGearColumnItem(RectTransform control, float nativeX, float nativeY, float width, float height)
        {
            control.anchorMin = control.anchorMax = new Vector2(.5f, 0);
            control.pivot = new Vector2(.5f, .5f);
            control.anchoredPosition = new Vector2(nativeX - 909, nativeY) * HomeDesignScale;
            control.sizeDelta = new Vector2(width, height) * HomeDesignScale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(control);
        }

        [MenuItem("Tools/游戏主页/更新英雄装备列布局")]
        public static void GenerateHeroGearLayout()
        {
            // Migrate the four existing nested instances only. Preserve player
            // bindings, source prefab GUIDs and all unrelated inventory content.
            var root = PrefabUtility.LoadPrefabContents(HeroInventoryPrefabPath);
            try
            {
                var page = root.GetComponent<BindingMap>();
                var detail = page.Require<RectTransform>("rosterDetail");
                var equipment = (RectTransform)detail.Find(global::AstralOath.Client.Core.NodeLabel.Path("Hero equipment slots"));
                var column = BuildGearColumn(equipment);
                string[] keys = { "neck", "ring", "boots" };
                float[] heights = { 397, 292, 188 };
                for (int i = 0; i < keys.Length; i++)
                {
                    var slot = (RectTransform)page.Require<BindingMap>("equipmentSlot_" + keys[i]).transform;
                    slot.SetParent(column, false);
                    PlaceGearColumnItem(slot, 909, heights[i], 98, 99);
                }
                var artifact = (RectTransform)page.Require<BindingMap>("artifactEquipmentSlot").transform;
                artifact.SetParent(column, false);
                PlaceGearColumnItem(artifact, 929, 539, 123, 137);
                page.Validate();
                if (!PrefabUtility.SaveAsPrefabAsset(root, HeroInventoryPrefabPath))
                    throw new System.IO.IOException("无法保存英雄装备列布局。");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            UIViewRegistry.ValidatePrefab<global::AstralOath.Client.Home.HeroInventory>(Load<GameObject>(HeroInventoryPrefabPath));
        }

        private static void BuildHeroDetailStats(RectTransform detail, List<(string Key, Object Target)> bindings)
        {
            string[] stats = { "attack", "defense", "health", "speed", "critChance", "critDamage", "effectiveness", "resistance" };
            for (int index = 0; index < stats.Length; index++)
            {
                string key = stats[index];
                float y = .568f + index * .0315f;
                var label = Text(detail, "Stat " + key, InventoryPrefix + "stat." + key, 23, .072f, y, .10f, .036f, RosterMuted);
                var value = Text(detail, "Stat value " + key, null, 23, .170f, y, .047f, .036f, RosterMuted,
                    TextAlignmentOptions.MidlineRight);
                bindings.Add(("detailStat_" + key, value));
                bindings.Add(("detailStatLabel_" + key, label));
                var bonusColor = new Color32(255, 120, 0, 255);
                var arrow = Picture(detail, "Total bonus arrow " + key, RosterArt("cm_icon_etccompu"), 0, 0, 0, 0, true);
                PlaceHeroControl(arrow.rectTransform, .224f, 1f - y - .018f, 13f * .7f, 9f * .7f);
                arrow.color = bonusColor;
                arrow.gameObject.SetActive(false);
                var bonus = Text(detail, "Total bonus " + key, null, 23, .231f, y, .072f, .036f,
                    bonusColor, TextAlignmentOptions.MidlineLeft);
                bonus.fontSharedMaterial = Resources.Load<Material>(global::AstralOath.Client.Common.SourceAssetKey.LabelFor("AstralOathPlayerNameShadow"));
                bonus.gameObject.SetActive(false);
                bindings.Add(("detailBonus_" + key, bonus));
                bindings.Add(("detailBonusArrow_" + key, arrow));
            }
        }

        private static void BuildHeroRosterList(RectTransform roster, RectTransform header, List<(string Key, Object Target)> bindings)
        {
            var controls = Area(header, "Roster controls", 0, .093f, 1, .071f);
            var expand = Button(Area(controls, "Expand roster", .706f, .102f, .029f, .76f), null, Color.clear);
            var expandPlate = Picture((RectTransform)expand.transform, "Folded button", CommonArt("_btn_small_black"), 0, 0, 1, 1);
            var collapsePlate = Picture((RectTransform)expand.transform, "Unfolded button", Art("_btn_small_white"), 0, 0, 1, 1);
            Picture(expandPlate.rectTransform, "Folded arrow", RosterArt("icon_menu_arrow2"), .15f, .14f, .70f, .72f, true)
                .rectTransform.localScale = new Vector3(-1, 1, 1);
            var collapseArrow = Picture(collapsePlate.rectTransform, "Unfolded arrow", RosterArt("icon_menu_arrow2"),
                .15f, .14f, .70f, .72f, true);
            collapseArrow.color = new Color32(12, 18, 25, 255);
            collapsePlate.gameObject.SetActive(false);
            var expandLabel = Text(controls, "Expand roster label", null, 1, 0, 0, 0, 0, Color.clear);
            expandLabel.gameObject.SetActive(false);

            Picture(controls, "Capacity plus", RosterArt("_plus"), .919f, .19f, .017f, .58f, true).color = RosterMuted;
            var capacity = Text(controls, "Roster capacity", null, 25, .935f, .09f, .061f, .78f, RosterMuted);

            var expandedHint = Area(controls, "Expanded roster hint", .035f, .21f, .46f, .82f);
            Picture(expandedHint, "Info", Art("cm_icon_etcinfor"), 0, .16f, .035f, .55f, true).color = RosterMuted;
            Text(expandedHint, "Expanded roster caption", InventoryPrefix + "roster_tip", 23,
                .053f, .03f, .90f, .77f, RosterMuted);
            expandedHint.gameObject.SetActive(false);

            var sidebar = Area(roster, "Roster sidebar", .780f, .16f, .22f, .711f);
            var scroll = InventoryScroll(sidebar, "Roster hero rows", 0, 0, 1, 1);
            scroll.gameObject.AddComponent<FocusedRosterScroll>().enabled = false;
            var footer = Area(roster, "Roster footer", .805f, .861f, .19f, .119f);
            Paint(Area(footer, "Footer divider", 0, .015f, 1, .095f), Art("_bar_23"),
                new Color32(255, 255, 255, 72), sliced: true);
            var reset = Paint(Area(footer, "Reset equipment", 0, .22f, .20f, .63f),
                CommonArt("_btn_small_black"), Color.white, sliced: true);
            Picture(reset.rectTransform, "Reset icon", RosterArt("icon_menu_equip_undo"), .08f, .08f, .84f, .84f, true)
                .color = RosterMuted;
            var openTransfer = Button(Area(footer, "Transfer hero", .234f, .22f, .71f, .63f),
                CommonArt("_btn_small_black"), Color.white);
            var transfer = openTransfer.image;
            transfer.type = Image.Type.Sliced;
            bindings.Add(("openTransfer",openTransfer));
            Picture(transfer.rectTransform, "Transfer icon", RosterArt("icon_quick_transfer"), .05f, .16f, .18f, .68f, true)
                .color = RosterMuted;
            Text(transfer.rectTransform, "Transfer caption", InventoryPrefix + "roster_transfer", 23,
                .25f, .07f, .69f, .86f, RosterMuted, TextAlignmentOptions.Center);

            bindings.AddRange(new (string Key, Object Target)[]
            {
                ("rosterSidebar", sidebar),
                ("expand", expand), ("expandLabel", expandLabel), ("rosterExpandIcon", expandPlate.gameObject),
                ("rosterCollapseIcon", collapsePlate.gameObject), ("rosterCollapsedFooter", footer),
                ("rosterExpandedHint", expandedHint.gameObject), ("rosterCapacity", capacity),
                ("rosterScroll", scroll), ("rosterRow", NestedHeroRosterCard(roster))
            });
        }

        private static TMP_InputField BuildRosterSearch(RectTransform parent, out GameText hint)
        {
            var rect = Area(parent, "Search heroes", .738f, .102f, .084f, .76f);
            var plate = Paint(rect, CommonArt("_btn_small_black"), Color.white, true, true);
            Picture(rect, "Search icon", Art("cm_icon_etczoomer"), .06f, .135f, .235f, .73f, true).color = RosterMuted;
            var field = rect.gameObject.AddComponent<TMP_InputField>();
            var viewport = Area(rect, "Text viewport", .28f, .02f, .68f, .96f);
            viewport.gameObject.AddComponent<RectMask2D>();
            field.targetGraphic = plate;
            field.textViewport = viewport;
            field.textComponent = Text(viewport, "Search text", null, 24, 0, 0, 1, 1);
            hint = Text(viewport, "Placeholder", InventoryPrefix + "roster_search", 24, 0, 0, 1, 1,
                RosterMuted, TextAlignmentOptions.Center);
            field.placeholder = hint;
            field.characterLimit = 24;
            field.richText = false;
            return field;
        }

    }
}
