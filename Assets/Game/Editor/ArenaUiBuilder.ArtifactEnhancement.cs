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
        internal static void ConfigureArtifactForge(BindingMap map)
        {
            var entries = new SerializedObject(map).FindProperty("entries");
            var fields = new List<(string Key, Object Target)>();
            for (int i = 0; i < entries.arraySize; i++)
            {
                var row = entries.GetArrayElementAtIndex(i);
                fields.Add((row.FindPropertyRelative("key").stringValue, row.FindPropertyRelative("component").objectReferenceValue));
            }
            var root = (RectTransform)map.transform;
            GameText Label(string key) => map.Require<GameText>(key);
            var portrait = map.Require<Image>("portrait").rectTransform;
            var left = (RectTransform)Label("name").transform.parent;
            var dial = map.Require<RectTransform>("stone").parent;
            var gold = new Color32(214, 173, 110, 255);
            var orange = new Color32(255, 130, 11, 255);
            var chrome = new Color32(146, 109, 62, 176);
            void Type(GameText label, float size)
            {
                label.fontSize = size;
                label.fontStyle |= FontStyles.Bold;
            }
            Type(Label("name"), 42);
            Type(Label("rank"), 35);
            Type(Label("nextRank"), 35);
            Type(Label("balance"), 30);
            void Fit(GameText label, float min, float max)
            {
                label.fontSizeMin = min;
                label.fontSizeMax = max;
                label.enableAutoSizing = true;
            }
            Fit(Label("skill"), 21, 28);
            Fit(Label("nextSkill"), 21, 28);
            Fit(Label("name"), 26, 42);
            Fit(Label("balance"), 24, 30);
            Type(Label("capacity"), 28);
            Type(Label("sortLabel"), 26);
            Label("name").margin = new Vector4(0, 0, 71, 0);
            Label("capacity").margin = new Vector4(33, 0, 0, 0);
            Label("sortLabel").margin = new Vector4(31, 0, 0, 0);
            // The two original text transforms remain the layout slots for the common badges.
            Label("level").enabled = Label("gain").enabled = false;
            foreach (string key in new[] { "attack", "health", "cap" })
            {
                Type(Label(key), 42);
                Type(Label(key + "Gain"), 40);
                Label(key + "Gain").margin = new Vector4(24, 0, 0, 0);
                Fit(Label(key + "Gain"), 26, 40);
                Fit(Label(key), 28, 42);
            }
            foreach (var label in left.GetComponentsInChildren<GameText>(true))
                if (label.name.EndsWith("Label", System.StringComparison.Ordinal)) Type(label, 34);
            left.Find("SkillIcon").GetComponent<Image>().color = gold;
            Type(Label("balance").transform.parent.Find("Title").GetComponent<GameText>(), 35);
            dial.localScale = new Vector3(1.07f, 1.07f, 1);
            map.Require<RectTransform>("upgrade_bg").GetComponentInChildren<Image>(true).color = new Color32(255, 255, 255, 91);
            var additive = Load<Material>(Home + "Res/Materials/ForgeGlow.mat");
            map.Require<Image>("success").material = map.Require<Image>("glow").material = additive;

            void Add(string key, Object value) => fields.Add((key, value));
            RectTransform Pin(RectTransform parent, string name, float x, float y, float w, float h, float dx = 0, float dy = 0)
            {
                var rect = Area(parent, name, x, 1 - y, 0, 0);
                rect.sizeDelta = new Vector2(w, h);
                rect.anchoredPosition = new Vector2(dx, dy);
                return rect;
            }
            Image Icon(RectTransform parent, string name, Sprite sprite, float x, float y, float w, float h,
                float dx = 0, float dy = 0)
            {
                var image = Paint(Pin(parent, name, x, y, w, h, dx, dy), sprite, Color.white);
                image.preserveAspect = true;
                return image;
            }
            void Badge(GameText parent, string key)
            {
                var rect = Prefab(parent.rectTransform, "NotificationBadge", 0, 0, 1, 1);
                if (key == "nameBadge")
                {
                    rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
                    rect.pivot = new Vector2(0, .5f);
                    rect.sizeDelta = new Vector2(61, 40);
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
                Add(key, rect.GetComponent<BindingMap>());
            }
            void Feedback()
            {
                Image Effect(string key) => (Image)fields.Find(pair => pair.Key == key).Target;
                Effect("targetFlash").material = additive;
                var value = (GameText)fields.Find(pair => pair.Key == "experienceGain").Target;
                value.fontSize = 32;
                value.fontStyle = FontStyles.Normal;
                for (int i = 0; i < 20; i++) Effect("materialFlash" + i).material = additive;
                if (fields.Exists(pair => pair.Key == "surgeRing")) return;
                var pulse = Paint(Pin(portrait, "SurgeRing", .5f, .5f, 490, 490),
                    InventoryArt("EquipmentEnhancement/LightningCore05"), Color.clear);
                pulse.material = additive;
                Add("surgeRing", pulse);
                var artwork = (RectTransform)map.Require<Image>("epicCharm").transform.parent;
                Add("gainStamp", Picture(artwork, "ExperienceStamp", InventoryArt("ArtifactEnhancement/game_eff_unit_expup"), 0, 0, 1, 1));
                Bind(root, fields.ToArray());
            }
            if (fields.Exists(pair => pair.Key == "targetLock"))
            {
                Feedback();
                return;
            }
            Badge(Label("name"), "nameBadge");
            Badge(Label("level"), "levelBadge");
            Badge(Label("gain"), "gainBadge");
            Add("targetLock", Icon(portrait, "TargetLock", Art("cm_icon_etclock"), .5f, .5f, 36, 39, -69, 55));
            var star = DraftSprite("TeamBadges/cm_icon_star");
            for (int i = 0; i < 5; i++)
                Add("star" + i, Icon(portrait, "Star" + i, star, .5f, .5f, 38, 38, (i - 2) * 29, -75));
            foreach (string key in new[] { "attack", "health", "cap" })
            {
                var arrow = Icon(Label(key + "Gain").rectTransform, "Increase", RosterArt("cm_icon_etccompu"), 0, .5f, 20, 14, 11);
                arrow.color = orange;
                Add(key + "Arrow", arrow);
            }
            var next = Label("nextRank").rectTransform;
            var rule = Area(next, "NextSkillRule", 0, 0, 1, 0);
            rule.sizeDelta = new Vector2(0, 11);
            rule.anchoredPosition = new Vector2(0, 44);
            Add("nextRule", Paint(rule, BagArt("_bar_2"), chrome, sliced: true));
            var down = Icon(next, "NextSkillArrow", Load<Sprite>(Common + "Textures/FeatureNotice/cm_icon_etcarrow.png"), .5f, 1, 27, 18, 0, 9);
            down.color = orange;
            Add("nextArrow", down);
            var rail = (RectTransform)map.Require<RectTransform>("fill").parent.Find("ExperienceRail");
            var preview = Area(rail, "ExperiencePreview", 0, 0, 1, 1);
            preview.pivot = new Vector2(0, .5f);
            Add("previewFill", Paint(preview, ArtifactRestoreArt("_progress_bar"), Color.white));
            font = Label("exp").font;
            var gain = Text(rail, "ExperienceGain", null, 32, 0, 0, 1, 0, orange, TextAlignmentOptions.Center);
            gain.rectTransform.sizeDelta = new Vector2(0, 53);
            Add("experienceGain", gain);

            var sort = (RectTransform)map.Require<GameButton>("sort").transform;
            var gray = new Color32(176, 178, 184, 255);
            Icon(sort, "SortGlyph", BagArt("_sorting2"), 0, .5f, 34, 32, 34).color = gray;
            var capacity = Area(sort, "CapacityPlate", 0, 0, 1, 1);
            Paint(capacity, BagArt("_btn_small_black"), Color.white, sliced: true);
            Icon(capacity, "CapacityGlyph", RosterArt("cm_icon_pararti"), 0, .5f, 35, 39, 36).color = gray;
            var border = Area(sort, "CandidateRule", 0, 1, 1, 0);
            Paint(border, BagArt("_bar_2"), chrome, sliced: true);
            var tray = (RectTransform)map.Require<ScrollRect>("tray").transform;
            var edge = Area(tray, "TrayRule", 0, 1, 1, 0);
            edge.sizeDelta = new Vector2(71, 13);
            Paint(edge, BagArt("_bar_2"), chrome, sliced: true);
            var flash = InventoryArt("ArtifactEnhancement/flash");
            for (int i = 0; i < 20; i++)
            {
                var tile = (RectTransform)map.Require<GameButton>("remove" + i).transform;
                Add("materialFlash" + i, Paint(Area(tile, "MaterialFlash", 0, 0, 1, 1), flash, Color.clear));
            }
            Add("targetFlash", Paint(Pin(portrait, "TargetFlash", .5f, .5f, 650, 650), flash, Color.clear));
            Feedback();
        }

        // 构建神器强化页。root 为 RectTransform 页面根节点，bindings 为 List<(string Key, Object Target)> 控件绑定表。返回 void。
        private static void BuildArtifactEnhancement(RectTransform root, List<(string Key, Object Target)> bindings)
        {
            var page = Area(root, "Artifact enhancement", 0, 0, 1, 1);
            var fields = new List<(string Key, Object Target)>();
            void Link(string key, Object target) => fields.Add((key, target));
            Sprite ArtFor(string key) => key == "token_gold" ? InventoryButtonArt(key) : InventoryArt("ArtifactEnhancement/" + key);
            var gold = new Color32(214, 173, 110, 255);
            var orange = new Color32(255, 135, 27, 255);
            GameText Label(string key, RectTransform parent, float x, float y, float w, float h, float size,
                Color color, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft, bool wrap = false)
            {
                var label = Text(parent, key, null, size, x, y, w, h, color, alignment, wrap);
                Link(key, label);
                return label;
            }

            Paint(page, InventoryArt("base_unit_hero"), new Color32(120, 120, 120, 255), true);
            var header = Area(page, "Enhancement top bar", 0, 0, 1, .09f);
            Paint(header, null, Black(.64f), true);
            Link("back", SharedHeaderBack(header));
            Text(header, "Title", ArtifactInventoryPrefix + "upgradeTitle", 33, .043f, 0, .25f, 1);
            DrawNativeTopBarIcons(page, dimmed: true);
            Picture(header, "Gold icon", ArtFor("token_gold"), .606f, .14f, .035f, .72f, true);
            Label("balance", header, .642f, .08f, .14f, .82f, 26, Color.white);

            var left = Area(page, "Artifact stats and skill", .09f, .121f, .229f, .84f);
            Label("grade", left, 0, .011f, 1, .064f, 27, gold);
            Label("name", left, 0, .068f, 1, .088f, 42, Color.white);
            for (int i = 0; i < 3; ++i)
            {
                float y = .151f + .062f * i;
                string key = i == 0 ? "attack" : i == 1 ? "health" : "cap";
                if (i < 2) Picture(left, key + " icon", InventoryArt("Equipment/cm_icon_stat_" + (i == 0 ? "att" : "max_hp")),
                    0, y, .068f, .06f, true);
                Text(left, key + " label", i < 2 ? InventoryPrefix + "stat." + key : ArtifactInventoryPrefix + "maxEnhance",
                    35, i < 2 ? .08f : 0, y, .46f, .06f);
                Label(key, left, .44f, y, .22f, .06f, 40, Color.white, TextAlignmentOptions.MidlineRight);
                Label(key + "Gain", left, .67f, y, .33f, .06f, 36, orange, TextAlignmentOptions.MidlineRight);
            }
            Paint(Area(left, "Skill rule", 0, .35f, 1, .015f),BagArt("_bar_2"),new Color32(146,109,62,178),sliced:true);
            Text(left, "Skill heading", ArtifactInventoryPrefix + "skill_heading", 30, .08f, .371f, .88f, .059f, gold);
            Picture(left, "Skill icon", RosterArt("cm_icon_pararti"), 0, .37f, .08f, .064f, true);
            Paint(Area(left, "Skill divider", 0, .444f, 1, .012f),BagArt("_bar_2"),new Color32(146,109,62,153),sliced:true);
            Label("rank", left, 0, .459f, 1, .06f, 34, orange);
            Label("skill", left, 0, .533f, 1, .18f, 29, Color.white, TextAlignmentOptions.TopLeft, true);
            Label("nextRank", left, 0, .76f, 1, .059f, 34, orange);
            Label("nextSkill", left, 0, .83f, 1, .167f, 29, Color.white, TextAlignmentOptions.TopLeft, true);
            NativeSeparator("Left separator",.335f);
            NativeSeparator("Right separator",.677f);
            void NativeSeparator(string name,float x)
            {
                var rail=Area(page,name,x,.118f,0,.846f);
                for(int i=0;i<2;i++)
                {
                    var half=Area(rail,i==0?"Upper ornament":"Lower ornament",.5f,i==0?.25f:.75f,0,0);
                    half.sizeDelta=new Vector2(306f,17f)*BagDesignScale;
                    half.localEulerAngles=new Vector3(0,0,i==0?-90:90);
                    Paint(half,ArtifactRestoreArt("_bar_4"),new Color32(146,109,62,178),sliced:true)
                        .pixelsPerUnitMultiplier=1f/BagDesignScale;
                }
            }

            var dial = Area(page, "Native rune dial", .49f, .349f, 0, 0);
            Image Rune(string key, float width, float height, float dx = 0f, float dy = 0f, byte alpha = 255)
            {
                var pivot = Area(dial, key + " pivot", .5f, .5f, 0, 0);
                var layer = Area(pivot, key, .5f, .5f, 0, 0);
                const float scale = .75f * BagDesignScale;
                layer.anchoredPosition = new Vector2(dx, dy) * scale;
                layer.sizeDelta = new Vector2(width, height) * scale;
                var sprite = key == "flash" ? ArtFor(key) : InventoryArt("EquipmentEnhancement/" + key);
                var image = Paint(layer, sprite, new Color32(255, 255, 255, alpha));
                Link(key, pivot);
                return image;
            }
            Rune("upgrade_bg", 799, 723, 0, 1.47f, 149);
            Rune("panta_bg", 538, 537, 0, 0, 154);
            Rune("star_01", 387, 96, 16.21f, 229.89f, 138);
            Rune("star_02", 195, 272, -123.25f, 78.53f, 138);
            Rune("star_03", 133, 211, 146.66f, 71.44f, 138);
            Rune("stone_b", 221, 221);
            Rune("panta_in", 236, 216, 0, 0, 111);
            Rune("stone", 319, 317);
            Link("glow", Rune("stone_glow", 333, 321, 1.27f, 4.89f, 0));
            Link("portrait", Picture(page, "Enhanced artifact", null, .441f, .258f, .098f, .183f, true));
            Label("level", page, .494f, .259f, .052f, .04f, 24, orange, TextAlignmentOptions.Center);
            Link("success", Rune("flash", 400, 400, 0, 0, 0));

            var center = Area(page, "Enhancement materials", .376f, .55f, .228f, .419f);
            Text(center, "Limit break", ArtifactInventoryPrefix + "breaksTitle", 21, 0, 0, 1, .092f, Mist, TextAlignmentOptions.Center);
            for (int i = 0; i < 5; i++)
            {
                float x = .255f + i * .09f;
                Picture(center, "Limit slot " + i, SummonArt("arti_gauge_bg"), x, .087f, .101f, .045f, true);
                Link("break" + i, Picture(center, "Limit " + i, BagArt("arti_gauge_bar"), x, .087f, .101f, .045f, true));
            }
            Paint(Area(center, "Experience rail", .06f, .19f, .88f, .033f), ArtifactRestoreArt("_progress_bg"), Color.white, sliced:true);
            var fill = Area(center, "Experience", .06f, .19f, .88f, .033f);
            fill.pivot = new Vector2(0, .5f);
            Paint(fill, ArtifactRestoreArt("_progress_bar"), new Color32(146,109,62,255));
            Link("fill", fill);
            Label("exp", center, 0, .145f, 1, .117f, 22, Color.white, TextAlignmentOptions.Center);
            Label("gain", center, .80f, .145f, .20f, .115f, 23, orange, TextAlignmentOptions.Center);
            var tray = InventoryScroll(center, "Selected materials", 0, .287f, 1, .457f);
            Link("tray", tray);
            for (int i = 0; i < 20; i++)
            {
                var tile = Area(tray.content, "Material " + i, i % 5 * .201f, (i / 5) * .25f, .194f, .243f);
                Link("remove" + i, Button(tile, BagArt("cm_item_slot_arti"), Color.white));
                Link("material" + i, Picture(tile, "Material icon", null, 0, 0, 1, 1, true));
            }
            var submitButton = InventoryAction(center, "Enhance", ArtifactInventoryPrefix + "enhance", 29,
                0, .776f, 1, .217f, out _, "GreenCost");
            Link("submit", submitButton);
            Link("cost", submitButton.GetComponent<BindingMap>().Require<GameText>("cost"));
            Label("status", page, .32f, .81f, .36f, .06f, 23, gold, TextAlignmentOptions.Center);
            var sort = Area(page, "Material sort", .72f, .118f, .095f, .062f);
            Link("sort", Button(sort, BagArt("_btn_small_black"), Color.white));
            Label("sortLabel", sort, 0, 0, 1, 1, 23, Mist, TextAlignmentOptions.Center);
            Label("capacity", page, .82f, .118f, .105f, .062f, 24, Mist, TextAlignmentOptions.Center);
            Link("candidates", InventoryScroll(page, "Materials", .689f, .19f, .248f, .808f));
            var materialArt = Area(page, "Material artwork", 0, 0, 0, 0);
            foreach (var pair in new[] { ("epicCharm", 3), ("greaterCharm", 2), ("lesserCharm", 1) })
            {
                Link(pair.Item1, Picture(materialArt, pair.Item1, ArtFor("icon_stone_art" + pair.Item2), 0, 0, 1, 1));
                Link(pair.Item1 + "Banner", Picture(materialArt, pair.Item1 + " banner",
                    Load<Sprite>(InventoryTextures + "ArtifactEnhancement/stone_art" + pair.Item2 + "_l.jpg"), 0, 0, 1, 1));
            }
            Link("bottle", Picture(materialArt, "Bottle", KnowledgeBottleArt.Item, 0, 0, 1, 1));
            materialArt.gameObject.SetActive(false);
            Bind(page, fields.ToArray());
            ArtifactUpAuthor.ConfigureNew(page.GetComponent<BindingMap>());
            bindings.Add(("artifactEnhancement", page.GetComponent<BindingMap>()));
            page.gameObject.SetActive(false);
        }
    }
}
