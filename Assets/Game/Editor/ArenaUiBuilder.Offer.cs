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

        private static void ConfigureOffer(BindingMap map, bool artifact)
        {
            if (!artifact)
            {
                var timer = map.Require<GameText>("eventCountdown");
                timer.color = new Color32(185, 212, 225, 255);
                map.Require<GameObject>("eventTimerRow").GetComponentInChildren<Image>(true).color = timer.color;
                foreach (var line in new[] { timer, map.Require<GameText>("pity") })
                {
                    line.fontSize = line.fontSizeMax = 30;
                    line.fontSizeMin = 20;
                    line.enableAutoSizing = true;
                    line.richText = true;
                }
                var outline = map.Require<GameText>("wishHero0Name").fontSharedMaterial;
                outline.SetFloat("_FaceDilate", .18f);
                outline.SetFloat("_OutlineWidth", .27f);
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
            serialized.ApplyModifiedPropertiesWithoutUndo();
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
