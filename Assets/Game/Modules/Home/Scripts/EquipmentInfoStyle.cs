using System.Collections.Generic;
using AstralOath.Client.Core;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    // Bag and worn-item details share one leather panel. The popup has a separate
    // frame image, whereas the bag's frame is also the parent of the contents.
    internal static class EquipmentInfoStyle
    {
        // Reference 1200 high, canvas 1080 high. Includes the sprite's transparent edge.
        const float Unit = 1080f / 1200f;
        const float InsetX = 45, InsetY = 43, PopupInset = 3, FrameWidth = 446 * 1.5f, FrameHeight = 984;

        // Share a light SDF shadow for captions. Preserve the authored digit atlases and
        // limit the change to these views, including labels copied for the ninth stat.
        internal static void BindInk(BindingMap browser, BindingScope scope)
        {
            var single = browser.Require<BindingMap>("singleSlot");
            var face = single.Require<GameText>("title").fontSharedMaterial;
            var ink = new Material(face) { name = "EquipmentInk", hideFlags = HideFlags.DontSave };
            ink.EnableKeyword("UNDERLAY_ON");
            ink.SetColor("_UnderlayColor",new Color(0,0,0,.85f));
            ink.SetFloat("_UnderlayOffsetX",.08f);
            ink.SetFloat("_UnderlayOffsetY",-.48f);
            ink.SetFloat("_UnderlayDilate",.12f);
            ink.SetFloat("_UnderlaySoftness",.15f);
            var originals = new List<(GameText label, Material material)>();
            scope.Add(() =>
            {
                foreach (var (label,material) in originals)
                    if (label && label.fontSharedMaterial == ink) label.fontSharedMaterial = material;
                if (Application.isPlaying) Object.Destroy(ink);
                else Object.DestroyImmediate(ink);
            });
            Apply(single.transform);
            Apply(browser.Require<BindingMap>("bagPane").Require<Image>("plate").transform);
            Apply(browser.Require<RectTransform>("manageComposition"));
            Apply(browser.Require<GameObject>("managementQuote").transform);

            void Apply(Transform root)
            {
                foreach (var text in root.GetComponentsInChildren<GameText>(true))
                {
                    var original = text.fontSharedMaterial;
                    if (!original || original == ink || original.mainTexture != face.mainTexture) continue;
                    originals.Add((text,original));
                    text.fontSharedMaterial = ink;
                }
            }
        }

        internal static Color32 Grade(string grade) => grade switch
        {
            "good" => new Color32(121,203,104,255), "rare" => new Color32(116,181,243,255),
            "heroic" => new Color32(218,122,234,255), "epic" => new Color32(249,72,47,255),
            _ => new Color32(200,193,180,255)
        };

        internal static void PaintBag(BindingMap gear, BindingMap bag, string grade)
        {
            var single = gear.Require<BindingMap>("singleSlot");
            var plate = bag.Require<Image>("plate");
            plate.sprite = single.Require<Image>("popup_" + grade).sprite;
            // Authored leather already contains its own dark tones. The display curve on the
            // separate shop overlay must never bleed into a bag or equipped-item card.
            plate.material = null;
            var quality = bag.Require<GameText>("quality");
            Header(quality, bag.Require<GameText>("name"), InsetX, InsetY);
        }

        internal static void LayoutBag(BindingMap gear, BindingMap bag)
        {
            var panel = Frame(bag.Require<Image>("plate"));
            var size = ((RectTransform)panel.parent).rect.size;
            float scale = size.x > 0 ? Mathf.Clamp(size.x / 1920, .6f, 1) : 1;
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one;
            panel.localScale = new Vector3(scale, scale, 1);
            panel.anchoredPosition = new Vector2(-8.7f * scale, -164.7f);
            // Preserve the top artwork and the bottom actions on narrower screens.
            float extra = Mathf.Max(0, (size.y - 164.7f) * (1 / scale - 1)) / Unit;
            panel.sizeDelta = new Vector2(FrameWidth, FrameHeight + extra * Unit);
            var single = gear.Require<BindingMap>("singleSlot");
            Content(single, bag, gear, true, extra);
            Box(bag.Require<GameText>("wearer").rectTransform, 390 + InsetX, 767 + InsetY + extra, 215, 65);
            Tools(bag, InsetX, InsetY + extra, InsetY);
            Actions(bag, true, extra);
        }

        internal static void LayoutPopup(BindingMap single, BindingMap browser, bool readOnly, string effect, Sprite templateStat = null, bool comparison = false)
        {
            var surface = single.Require<Image>("popupPlate");
            if (!readOnly) surface.material = null;
            var panel = Frame(surface);
            var item = single.Require<BindingMap>("popupItem");
            var rect = (RectTransform)item.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var bag = browser.Require<BindingMap>("bagPane");
            item.Require<GameText>("name").fontSharedMaterial = bag.Require<GameText>("name").fontSharedMaterial;
            if (readOnly)
            {
                // The reward is inspected while the pointer stays on its original
                // tile. Show the same set rule as management in place of actions.
                int count = 0;
                for (int i = 0; i < 4; i++)
                    if (item.Require<BindingMap>("sub" + i).gameObject.activeSelf) ++count;
                float setTop = templateStat ? 478 + 54 * count + 118 : 392 + 37 * count + 76 + 16;
                // 对比只收起装备简介。沿用同一张详情卡和套装效果的实际行高。
                if (comparison && templateStat) setTop -= 56;
                Content(single, item, item, false, 0, setTop, templateStat, comparison);
                float bottom = setTop + (templateStat ? 78 : 63);
                var detail = item.Require<GameObject>("detail").transform;
                var existing = detail.Find("SetEffect");
                if (!string.IsNullOrEmpty(effect))
                {
                    var label = existing ? existing.GetComponent<GameText>()
                        : Object.Instantiate(browser.Require<GameText>("manageSetEffect"), detail, false);
                    label.name = "SetEffect";
                    label.gameObject.SetActive(true);
                    label.raycastTarget = false;
                    Text(label, templateStat ? 35 : 22, templateStat ? Muted : new Color32(200,194,192,255),
                        templateStat ? item.Require<GameText>("grade").fontSharedMaterial : single.Require<GameText>("title").fontSharedMaterial,
                        TextAlignmentOptions.TopLeft);
                    label.enableWordWrapping = true;
                    label.text = effect;
                    float height = Mathf.Ceil(label.GetPreferredValues(effect, 558 * Unit, Mathf.Infinity).y / Unit) + 5;
                    Box(label.rectTransform, PopupInset + 47, bottom + 18, 558, height);
                    bottom += 18 + height;
                }
                else if (existing) existing.gameObject.SetActive(false);
                var body = (RectTransform)panel.parent;
                float heightWithPadding = bottom + (comparison ? 96 : templateStat ? 72 : 36);
                body.sizeDelta = new Vector2(body.sizeDelta.x, heightWithPadding * Unit);
                Box(panel, PopupInset - InsetX, -InsetY, FrameWidth / Unit, heightWithPadding + 2 * InsetY);
                return;
            }
            Box(panel, PopupInset - InsetX, -InsetY, FrameWidth / Unit, FrameHeight / Unit);
            Content(single, item, item, false, 0);
            Tools(item, PopupInset, 0, 0, worn: true);
            Actions(single, false, 0);
        }

        // panel（BindingMap）为背包或装备详情列，item（EquipmentInventoryItem）为当前实例，preview（bool）表示只读预览。
        // 返回 void，长名称利用标题区换行，长说明保留原字号且仅在原说明框内纵向滚动。
        internal static void FitMailCopy(BindingMap panel, EquipmentInventoryItem item, bool preview = false)
        {
            if (item.IsMailGear && !string.IsNullOrWhiteSpace(item.displayName))
            {
                var title = panel.Require<GameText>("name");
                if (preview && title.GetPreferredValues(title.text,Mathf.Infinity,Mathf.Infinity).x > title.rectTransform.rect.width)
                {
                    Box(title.rectTransform, PopupInset + 249, 103, 365, 114);
                    title.enableWordWrapping = true;
                    title.enableAutoSizing = true;
                    title.fontSizeMax = 37;
                }
                title.fontSizeMin = 17;
            }
            var label = panel.Require<GameText>("description");
            var content = label.rectTransform;
            var scroll = content.parent.GetComponent<ScrollRect>();
            if (scroll && scroll.content != content) scroll = null;
            var area = scroll ? scroll.viewport : content;
            float width = area.rect.width, height = area.rect.height;
            float required = item.IsMailGear && !string.IsNullOrWhiteSpace(item.displayDescription) && width > 0
                ? Mathf.Ceil(label.GetPreferredValues(label.text, width, Mathf.Infinity).y) : 0;
            bool overflow = height > 0 && required > height;
            if (!scroll)
            {
                if (!overflow) return;
                area = (RectTransform)new GameObject("GearDescription", typeof(RectTransform), typeof(RectMask2D), typeof(ScrollRect)).transform;
                area.SetParent(content.parent, false);
                area.SetSiblingIndex(content.GetSiblingIndex());
                area.anchorMin = content.anchorMin;
                area.anchorMax = content.anchorMax;
                area.pivot = content.pivot;
                area.sizeDelta = content.sizeDelta;
                area.anchoredPosition = content.anchoredPosition;
                content.SetParent(area, false);
                content.anchorMin = Vector2.up;
                content.anchorMax = Vector2.one;
                content.pivot = new Vector2(.5f, 1);
                scroll = area.GetComponent<ScrollRect>();
                scroll.viewport = area;
                scroll.content = content;
                scroll.horizontal = false;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = 38;
            }
            scroll.StopMovement();
            scroll.enabled = overflow;
            area.GetComponent<RectMask2D>().enabled = overflow;
            label.raycastTarget = overflow;
            label.overflowMode = overflow ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            content.sizeDelta = new Vector2(0, overflow ? required + 2 : height);
            content.anchoredPosition = Vector2.zero;
        }

        static RectTransform Frame(Image image)
        {
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 2f / 3f;
            image.preserveAspect = false;
            image.color = Color.white;
            return image.rectTransform;
        }

        static readonly Color32 Muted = new Color32(152,149,148,255);

        // single、item、rows（BindingMap）分别提供通用样式、当前列和属性行，bag（bool）区分背包，
        // extra、setTop（float）是高度补偿和套装位置，templateStat（Sprite）为预览主属性图，comparison（bool）区分重铸对比。
        // 返回 void，排布标题、说明区域、数值与套装，长介绍以视口为边界。
        static void Content(BindingMap single, BindingMap item, BindingMap rows, bool bag, float extra, float setTop = 689, Sprite templateStat = null, bool comparison = false)
        {
            float x = bag ? InsetX : PopupInset, y = bag ? InsetY : 0;
            var detail = item.Require<GameObject>("detail").transform;
            var card = item.Require<BindingMap>(bag ? "thumbnail" : "card");
            card.Require<GameButton>("select").KeepBrightnessWhenDisabled = true;
            if (templateStat) Box((RectTransform)card.transform.parent.parent, x + 34, 36, 199, 199);
            else Box((RectTransform)card.transform.parent.parent, x + 40, y + 62, 143, 143);

            var grade = item.Require<GameText>(bag ? "quality" : "grade");
            var material = templateStat ? grade.fontSharedMaterial : single.Require<GameText>("title").fontSharedMaterial;
            var name = item.Require<GameText>("name");
            if (templateStat)
            {
                Text(grade, 36, grade.color, material);
                Text(name, 37, Color.white, material);
                Box(grade.rectTransform, x + 249, 54, 365, 54);
                Box(name.rectTransform, x + 249, 103, 365, 58);
            }
            else Header(grade, name, x, y);
            var description = item.Require<GameText>("description");
            if (!bag) description.gameObject.SetActive(!comparison);
            var scroll = description.transform.parent.GetComponent<ScrollRect>();
            var bounds = scroll && scroll.content == description.rectTransform ? scroll.viewport : description.rectTransform;
            Box(bounds, x + 46, templateStat ? 237 : y + 214, 558, templateStat ? 136 : 90);
            Text(description, templateStat ? 34 : 21, templateStat ? new Color32(143,117,116,255) : new Color32(155,133,132,255), material, TextAlignmentOptions.TopLeft);
            description.enableWordWrapping = true;

            float mainTop = templateStat ? (comparison ? 290 : 378) : y + 311 + extra * .25f;
            float mainHeight = templateStat ? 88 : 65;
            Band(detail, bag ? "MainStatHighlight" : "MainPropertyBand", x + (templateStat ? 36 : 31), mainTop, mainHeight, 10, templateStat ? 583 : 588);
            var main = rows.Require<BindingMap>(bag ? "bagMain" : "main");
            float rowLeft = x + (templateStat ? 50 : 47), rowWidth = templateStat ? 548 : 558.5f;
            Box((RectTransform)main.transform, rowLeft, mainTop, rowWidth, mainHeight);
            Row(main, material, Color.white, templateStat ? 41 : 29.5f, templateStat ? 44 : 30.5f, true);
            var glyph = detail.Find("TemplateMainIcon");
            if (templateStat)
            {
                var image = glyph ? glyph.GetComponent<Image>() : Object.Instantiate(item.Require<Image>("setIcon"), detail, false);
                image.name = "TemplateMainIcon";
                image.sprite = templateStat;
                image.enabled = true;
                image.gameObject.SetActive(true);
                image.preserveAspect = true;
                image.raycastTarget = false;
                Box(image.rectTransform, x + 51, mainTop + 21, 49, 49);
                main.Require<GameText>("label").margin = new Vector4(59 * Unit, 0, 0, 0);
            }
            else if (glyph)
            {
                glyph.gameObject.SetActive(false);
                main.Require<GameText>("label").margin = Vector4.zero;
            }

            float subTop = templateStat ? (comparison ? 426 : 482) : y + 392 + extra * .35f;
            for (int i = 0; i < 4; i++)
            {
                var sub = rows.Require<BindingMap>((bag ? "bagSub" : "sub") + i);
                if (i == 0) Box((RectTransform)sub.transform.parent, rowLeft, subTop, rowWidth, templateStat ? 324 : 245 + extra * .4f);
                Height(sub, templateStat ? 54 : 37.25f + extra * .075f);
                Row(sub, material, templateStat ? Muted : new Color32(200,194,192,255), templateStat ? 35 : 25.8f,
                    templateStat ? 39 : 30.5f, valueColor: templateStat ? Muted : new Color32(224,217,216,255));
            }
            var score = rows.Require<BindingMap>(bag ? "bagScore" : "score");
            Height(score, templateStat ? 103 : 76 + extra * .1f);
            Row(score, material, new Color32(255,226,103,255), templateStat ? 36 : 27.8f, templateStat ? 40 : 30);
            score.Require<GameText>("value").margin = new Vector4(0, 0, templateStat ? 0 : -1.8f, 0);

            if (!bag)
            {
                var rule = (RectTransform)detail.Find("ScoreRule");
                rule.gameObject.SetActive(templateStat);
                if (templateStat) Box(rule, x + 33, setTop - 38, 584, 14);
                detail.Find("SetBand").gameObject.SetActive(!templateStat);
            }
            if (!templateStat) Band(detail, "SetBand", x + 31, y + setTop + extra, 63, 5);
            var emblem = item.Require<Image>("setIcon");
            float emblemSize = templateStat ? 90 : 60;
            Box(emblem.rectTransform, x + (templateStat ? 32 : 42), y + setTop + (templateStat ? -1 : 2) + extra, emblemSize, emblemSize);
            emblem.preserveAspect = true;
            var set = item.Require<GameText>("set");
            Box(set.rectTransform, x + (templateStat ? 127 : emblemSize + 43.5f), y + setTop - (templateStat ? 7 : 3) + extra, 446, emblemSize + 8);
            Text(set, templateStat ? 36 : 25.5f, Color.white, material);
            set.richText = true;
        }

        static void Header(GameText quality, GameText name, float x, float y)
        {
            Text(quality, 25.4f, quality.color);
            const float qualityWidth = 149;
            bool twoLines = Width(quality) > qualityWidth * Unit;
            quality.enableWordWrapping = true;
            Box(quality.rectTransform, x + 194, y + 56, qualityWidth, 76);

            const float nameWidth = 405, minSize = 20, normalSize = 26;
            Text(name, normalSize, Color.white);
            bool wrapName = Width(name) * minSize / normalSize > nameWidth * Unit;
            Box(name.rectTransform, x + 194, y + (twoLines ? 126 : 110), nameWidth, wrapName ? 75 : 40);
            name.enableWordWrapping = wrapName;
            name.enableAutoSizing = true;
            name.fontSizeMin = minSize;
            name.fontSizeMax = normalSize;

            static float Width(GameText label) => string.IsNullOrEmpty(label.text) ? 0 :
                label.GetPreferredValues(label.text, Mathf.Infinity, Mathf.Infinity).x;
        }

        static void Row(BindingMap row, Material material, Color color, float labelSize, float valueSize,
            bool bold = false, Color? valueColor = null)
        {
            var label = row.Require<GameText>("label");
            var value = row.Require<GameText>("value");
            Text(label, labelSize, color, material);
            Text(value, valueSize, valueColor ?? color, material, TextAlignmentOptions.MidlineRight);
            if (bold) label.fontStyle = value.fontStyle = FontStyles.Bold;
        }

        static void Height(BindingMap row, float height)
        {
            var element = row.GetComponent<LayoutElement>();
            // Override both the shared stat prefab's sizer and the older per-page
            // preferred height. Equal priorities make Unity choose the larger one.
            element.layoutPriority = 2;
            element.minHeight = element.preferredHeight = height * Unit;
            element.flexibleHeight = 0;
        }

        static void Text(GameText text, float size, Color color, Material material = null,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            if (material && text.fontSharedMaterial != material) text.fontSharedMaterial = material;
            text.enableAutoSizing = false;
            text.fontSize = size;
            text.fontStyle = FontStyles.Normal;
            text.color = color;
            text.alignment = alignment;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
        }

        static void Actions(BindingMap map, bool bag, float extra)
        {
            float left = bag ? InsetX : PopupInset;
            float top = 860 + (bag ? InsetY : 0) + extra;
            Action(bag ? "remove" : "popupRemove", 44, 166);
            Action(bag ? "apply" : "change", 208, 168);
            Action(bag ? "enhance" : "popupEnhance", 382, 228, true);
            void Action(string key, float x, float width, bool primary = false)
            {
                var button = map.Require<GameButton>(key);
                Box((RectTransform)button.transform, left + x, top, width, 89);
                var text = button.GetComponentInChildren<GameText>(true);
                if (!primary) button.GetComponent<Image>().color = new Color32(157,157,157,255);
                text.fontStyle = primary ? FontStyles.Bold : FontStyles.Normal;
                text.margin = new Vector4(0, 0, 0, primary ? 10 : 7);
                text.fontSizeMax = text.fontSize = primary ? 26 : 27.5f;
                text.fontSizeMin = 18;
                text.enableAutoSizing = true;
            }
        }

        static void Tools(BindingMap item, float left, float lower, float upper, bool worn = false)
        {
            Icon("share", 467, upper + 79, 74, 56, 51.5f, 51.5f);
            Icon("lock", 562.5f, upper + 79, 74, 56, 40, 37);
            Icon("delete", 100.5f, lower + 806, 100, 78, 43, 48, worn);
            Icon("extract", 211, lower + 806, 100, 78, 66, 66, worn);
            Icon("keep", 320.5f, lower + 805, 100, 78, 69.4f, 69.4f, worn);
            Icon("setInfo", 586.5f, lower + 720.5f, 62, 62, 58, 58);

            void Icon(string key, float x, float y, float width, float height, float iw, float ih, bool dim = false)
            {
                var button = item.Require<GameButton>(key);
                bool info = key == "setInfo";
                float pad = info ? 0 : 5.5f;
                bool unavailable = dim && !button.interactable;
                Box((RectTransform)button.transform, left + x - width / 2 - pad, y - height / 2 - pad, width + 2 * pad, height + 2 * pad);
                if (info) button.GetComponent<Image>().color = Color.clear;
                else if (unavailable) button.GetComponent<Image>().color = new Color32(105,105,105,110);
                var icon = button.transform.Find("Icon").GetComponent<Image>();
                var rect = icon.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
                rect.sizeDelta = new Vector2(iw, ih) * Unit;
                rect.anchoredPosition = Vector2.zero;
                icon.preserveAspect = true;
                // 锁图和底板由 PaintEquipmentLock 成对更新，重新排版仅调整其位置和尺寸。
                if (key != "lock") icon.color = new Color(1, 1, 1, info ? .42f : unavailable ? .11f : 1);
            }
        }

        static void Band(Transform root, string key, float x, float y, float height, float alpha, float width = 588)
        {
            var image = root.Find(key).GetComponent<Image>();
            Box(image.rectTransform, x, y, width, height);
            // In linear mode a 5/255 white overlay quantizes to zero in the UI
            // vertex color. Use one alpha step with a softer tint instead.
            image.color = QualitySettings.activeColorSpace == ColorSpace.Linear
                ? (alpha < 10 ? new Color32(205,149,140,1) : new Color32(255,239,238,1))
                : new Color32(255,255,255,(byte)alpha);
        }

        static void Box(RectTransform rect, float left, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = Vector2.up;
            rect.sizeDelta = new Vector2(width, height) * Unit;
            rect.anchoredPosition = new Vector2(left + rect.pivot.x * width, -top - (1 - rect.pivot.y) * height) * Unit;
        }
    }
}
