using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public static class EquipmentBagLayout
    {
        private static readonly string[] Slots = { "all", "weapon", "helmet", "armor", "necklace", "ring", "boots" };

        // Reference coordinates are measured from the right edge of a 1200px-high screen.
        // Keep cards at native size. Only compress the tools and leather panel on narrow windows.
        /// <summary>按窗口尺寸排列工具条。bag 为装备背包绑定，inventory 为共用页签行的英雄窗口，编辑器仅刷新装备时可省略。返回 void。</summary>
        public static void Apply(BindingMap bag, HeroInventory inventory = null)
        {
            var root = (RectTransform)bag.transform;
            float width = root.rect.width > 0 ? root.rect.width : 1920;
            float scale = Mathf.Clamp(width / 1920, .6f, 1);
            float unit = .9f * scale;
            var sort = (RectTransform)bag.Require<GameButton>("sort").transform;
            var count = (RectTransform)bag.Require<GameText>("capacity").transform.parent;
            var manage = bag.Require<GameButton>("review");
            var cleanup = (RectTransform)bag.Require<GameButton>("cleanup").transform;
            void Plate(RectTransform rect, float distance, float centerY, float w, float h)
            {
                Position(rect, Vector2.one, -distance * unit, -centerY * .9f, w * unit, h * unit);
                var image = rect.GetComponent<Image>();
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 2f / (3 * scale);
                image.color = new Color32(122, 122, 122, 255);
            }
            Plate(sort, 607, 181, 232, 77);
            Plate(count, 374, 181, 230, 77);
            Plate((RectTransform)manage.transform, 151, 181, 212, 77);
            Plate(cleanup, 820, 201, 155, 74);
            void Glyph(Transform node, float x, float y, float w, float h, byte alpha)
            {
                Position((RectTransform)node, Vector2.one * .5f, x * unit, y * .9f, w * unit, h * unit);
                node.GetComponent<Image>().color = new Color32(255, 255, 255, alpha);
            }
            Glyph(sort.Find("SortIcon"), -75, 4, 39, 34, 255);
            Glyph(count.Find(NodeLabel.Path("Equipment capacity icon")), -77, 2, 64, 59, 55);
            Glyph(cleanup.Find("Icon"), -3, 3, 64, 64, 55);
            void Caption(GameText text, float x, float y, float w, float size, byte tone)
            {
                Position(text.rectTransform, Vector2.one * .5f, x * unit, y * .9f, w * unit, 63 * unit);
                text.alignment = TextAlignmentOptions.Center;
                text.fontStyle = FontStyles.Normal;
                text.color = new Color32(tone, tone, tone, 255);
                text.enableWordWrapping = false;
                text.enableAutoSizing = true;
                text.fontSizeMin = 16 * scale;
                text.fontSize = text.fontSizeMax = size * scale;
            }
            Caption(bag.Require<GameText>("sortLabel"), 9, 2, 150, 26, 191);
            Caption(bag.Require<GameText>("capacity"), 36, 3, 150, 29, 191);
            Caption(manage.GetComponent<BindingMap>().Require<GameText>("label"), -2, 4, 178, 28, 255);

            // 与 HeroBagLayout 的通用页签采用同一组 1.5 倍设计坐标，窄屏才为右侧按钮压缩。
            const float start = 145.5f * 1.5f;
            float step = Mathf.Min(75f * 1.5f, (width - 905 * unit - start) / Slots.Length);
            for (int i = 0; i < Slots.Length; i++)
            {
                var rect = (RectTransform)bag.Require<GameButton>("filter_" + Slots[i]).transform;
                float center = start + (i + .5f) * step;
                Position(rect, Vector2.up, center, -168, step, 87);
                if (inventory != null)
                    Position((RectTransform)inventory.ClassFilter(HeroInventory.ClassNames[i]).transform, Vector2.up, center, -168, step, 87);
                bag.Require<Image>("active_" + Slots[i]).color = new Color32(255,255,255,135);
            }
            var scroll = bag.Require<ScrollRect>("items");
            var list = (RectTransform)scroll.transform;
            list.anchorMin = Vector2.zero;
            list.anchorMax = Vector2.one;
            // Include the selection glow in the viewport without moving the first cell.
            list.offsetMin = new Vector2(216, 0);
            list.offsetMax = new Vector2(-695 * scale, -213);
            scroll.content.GetComponent<GridLayoutGroup>().padding = new RectOffset(18, 17, 20, 18);
            var rule = (RectTransform)root.Find("FilterRule");
            rule.anchorMin = Vector2.up;
            rule.anchorMax = Vector2.one;
            rule.offsetMin = new Vector2(199.5f, -219);
            rule.offsetMax = new Vector2(-667 * scale, -204);

            var rootTools = root.Find(NodeLabel.Format("BagSaleTools"));
            if (!rootTools || !rootTools.gameObject.activeSelf) return;
            var tools = rootTools.GetComponent<BindingMap>();
            manage.image.color = Color.white;
            manage.GetComponent<BindingMap>().Require<GameText>("label").color = new Color32(23, 26, 34, 255);
            var bar = tools.Require<RectTransform>("bar");
            float available = width - 213 - 746 * unit;
            float factor = Mathf.Min(.9f, available / 1110f);
            float span = available / factor;
            bar.localScale = new Vector3(factor, factor, 1);
            bar.anchorMin = bar.anchorMax = Vector2.up;
            bar.sizeDelta = new Vector2(span,84);
            bar.pivot = Vector2.one * .5f;
            bar.anchoredPosition = new Vector2(213 + available * .5f, -159);
            Position((RectTransform)tools.Require<GameButton>("auto").transform, new Vector2(0,.5f), 114, 0, 228, 84);
            Position((RectTransform)tools.Require<GameButton>("settings").transform, new Vector2(0,.5f), 280, 0, 84, 84);
            var line = (RectTransform)bar.Find(NodeLabel.Path("Rule"));
            if (line) Position(line, new Vector2(0,.5f), 338, 0, 2, 62);
            Position((RectTransform)tools.Require<GameButton>("sell").transform, new Vector2(0,.5f), 473, 0, 240, 84);
            Position((RectTransform)bar.Find(NodeLabel.Format("BagExtract")), new Vector2(0,.5f), 723, 0, 240, 84);
            Position(tools.Require<GameText>("count").rectTransform, new Vector2(1,.5f), -148, 0, 116, 74);
            Position((RectTransform)tools.Require<GameButton>("reset").transform, new Vector2(1,.5f), -41, 0, 82, 78);
            var rules = tools.Require<RectTransform>("rules");
            rules.localScale = new Vector3(scale, scale, 1);
            rules.pivot = Vector2.up;
            Position(rules, Vector2.up, 225 + rules.rect.width * .5f, -207 - rules.rect.height * .5f, rules.rect.width, rules.rect.height);
            var empty = (RectTransform)rootTools.Find(NodeLabel.Format("BagSaleEmpty"));
            empty.localScale = Vector3.one;
            Position(empty, Vector2.one, -343 * scale, -214 - (root.rect.height - 214) * .5f, 623 * scale, root.rect.height - 214);
        }

        /// <summary>只扩展装备页实例。tools（BindingMap）为整理工具条，template（TMP_InputField）为通用搜索框，
        /// locale（ILocaleService）提供标签。返回等级上下限、分数上限、清空按钮和区间标题，供 Binder 绑定。</summary>
        internal static (TMP_InputField min, TMP_InputField max, TMP_InputField score, GameButton clear, GameText title)
            AddSaleLimits(BindingMap tools, TMP_InputField template, ILocaleService locale)
        {
            var rules = tools.Require<RectTransform>("rules");
            float left = rules.rect.width;
            // 原有两列按比例锚定。保留原始父级尺寸，让九宫格和点击范围单独向右延展。
            var columns = (RectTransform)new GameObject("SaleColumns", typeof(RectTransform)).transform;
            columns.SetParent(rules, false);
            Position(columns, Vector2.up, left * .5f, -rules.rect.height * .5f, left, rules.rect.height);
            var divider = (RectTransform)rules.Find("Divider");
            while (rules.GetChild(1) != columns) rules.GetChild(1).SetParent(columns, false);
            rules.sizeDelta += new Vector2(390, 0);
            var separator = Object.Instantiate(divider, rules, false);
            separator.name = "LimitDivider";
            Position(separator, Vector2.up, left, -rules.rect.height * .5f, divider.rect.width, divider.rect.height);

            // name（string）为节点名，key（string）为文案后缀，x、y、width（float）为栏内中心和宽度。返回 GameText。
            GameText Caption(string name, string key, float x, float y, float width)
            {
                var label = Object.Instantiate(tools.Require<GameText>("band0Text"), rules, false);
                label.name = name;
                Position(label.rectTransform, Vector2.up, left + x, -y, width, 60);
                label.alignment = TextAlignmentOptions.Center;
                label.color = Color.white;
                label.raycastTarget = false;
                label.enableWordWrapping = false;
                label.enableAutoSizing = true;
                label.fontSizeMin = 20;
                label.fontSizeMax = 30;
                label.text = locale.Resolve(EquipmentInventoryBinder.Prefix + key);
                return label;
            }

            // name（string）为节点名，x、y、width（float）为栏内中心和宽度。返回独立的 TMP_InputField，不沿用搜索词。
            TMP_InputField Input(string name, float x, float y, float width)
            {
                var field = Object.Instantiate(template, rules, false);
                field.name = name;
                Position((RectTransform)field.transform, Vector2.up, left + x, -y, width, 64);
                field.textViewport.anchorMin = Vector2.zero;
                field.textViewport.anchorMax = Vector2.one;
                field.textViewport.offsetMin = new Vector2(9, 3);
                field.textViewport.offsetMax = new Vector2(-9, -3);
                var hint = (TMP_Text)field.placeholder;
                hint.text = locale.Resolve(EquipmentInventoryBinder.Prefix + "saleUnlimited");
                hint.alignment = field.textComponent.alignment = TextAlignmentOptions.Center;
                hint.fontSize = 26;
                field.textComponent.fontSize = 32;
                field.SetTextWithoutNotify(string.Empty);
                return field;
            }

            var title = Caption("LevelTitle", "sortItemLevel", 195, 64, 330);
            var min = Input("LevelMin", 99, 140, 138);
            Caption("LevelTo", "saleTo", 195, 140, 54);
            var max = Input("LevelMax", 291, 140, 138);
            Caption("ScoreTitle", "saleScoreMax", 195, 217, 330);
            var score = Input("ScoreMax", 195, 294, 330);
            var clear = Object.Instantiate(tools.Require<GameButton>("reset"), rules, false);
            clear.name = "ClearLimits";
            Position((RectTransform)clear.transform, Vector2.up, left + 195, -370, 330, 64);
            Position((RectTransform)clear.transform.GetChild(0), Vector2.one * .5f, -76, 0, 36, 36);
            var caption = Caption("ClearCaption", "saleClear", 195, 370, 180);
            caption.transform.SetParent(clear.transform, false);
            Position(caption.rectTransform, Vector2.one * .5f, 21, 0, 180, 60);
            return (min, max, score, clear, title);
        }

        /// <summary>设置多选遮罩。rect 是装备格内的蒙层，返回 void，复用勾号并让卡片的触摸穿透。</summary>
        internal static void FitCheck(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var tint = rect.GetComponent<Image>();
            tint.color = new Color(0,0,0,.90f);
            tint.raycastTarget = false;
            var check = (RectTransform)rect.GetChild(0);
            Position(check, Vector2.one * .5f, 0, 0, 51, 51);
            check.GetComponent<Image>().raycastTarget = false;
        }

        /// <summary>rect 为控件，anchor 为对齐点，x、y 为中心坐标，width 和 height 为宽高。返回 void，保持预制原有轴心。</summary>
        static void Position(RectTransform rect, Vector2 anchor, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y) + Vector2.Scale(rect.pivot - Vector2.one * .5f, rect.sizeDelta);
        }
    }
}
