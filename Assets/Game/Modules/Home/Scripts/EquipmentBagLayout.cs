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
        public static void Apply(BindingMap bag)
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

            const float start = 215;
            float step = Mathf.Min(118, (width - 905 * unit - start) / Slots.Length);
            for (int i = 0; i < Slots.Length; i++)
            {
                var rect = (RectTransform)bag.Require<GameButton>("filter_" + Slots[i]).transform;
                Position(rect, Vector2.up, start + (i + .5f) * step, -168, step, 87);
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
        }

        static void Position(RectTransform rect, Vector2 anchor, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y) + Vector2.Scale(rect.pivot - Vector2.one * .5f, rect.sizeDelta);
        }
    }
}
