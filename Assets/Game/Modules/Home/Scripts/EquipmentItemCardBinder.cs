using AstralOath.Client.Common;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class EquipmentItemCardBinder
    {
        private readonly EquipmentItemCard view;
        private readonly NotificationBadgeBinder badge;
        public GameButton Select => view.Select;

        public EquipmentItemCardBinder(BindingMap instance)
        {
            view = new EquipmentItemCard(instance);
            badge = new NotificationBadgeBinder(view.Badge);
        }

        internal void StyleManager(Image lockSource)
        {
            // The catalogue uses a black foot beneath the stat and a white padlock on owned, protected pieces.
            view.Select.image.color = Color.white;
            view.Select.image.pixelsPerUnitMultiplier = 1f / 1.5f;
            view.Stat.fontSize = 21f;
            ShowProtection(lockSource);
        }

        /// <summary>共用白锁标记。lockSource 为锁图样本，传空时隐藏。返回 void，原位复用已有标记。</summary>
        internal void ShowProtection(Image lockSource)
        {
            var existing = view.Select.transform.Find("Protection");
            if (existing) { existing.gameObject.SetActive(lockSource != null); return; }
            if (!lockSource) return;
            var marker = Object.Instantiate(lockSource,view.Select.transform,false);
            marker.name = "Protection";
            marker.raycastTarget = false;
            marker.preserveAspect = true;
            marker.color = Color.white;
            marker.rectTransform.anchorMin = marker.rectTransform.anchorMax = Vector2.up;
            marker.rectTransform.pivot = Vector2.one * .5f;
            marker.rectTransform.sizeDelta = new Vector2(31,35);
            marker.rectTransform.anchoredPosition = new Vector2(9,-9);
            marker.gameObject.SetActive(true);
        }

        /// <summary>设置背包卡片外观。caption 是容量文字样本，用于复用数字样式。返回 void，原地更新选框和图层。</summary>
        internal void StyleBag(GameText caption)
        {
            // 布局已为光边预留 6.6% 的空间，选框保持原比例，避免再次放大。
            const float cardScale = .9f;
            const float sourcePixels = 1.5f * cardScale;
            var outline = view.Highlight;
            outline.rectTransform.localScale = Vector3.one;
            outline.pixelsPerUnitMultiplier = 1f / sourcePixels;
            outline.rectTransform.SetAsFirstSibling();

            // Keep the translucent center behind the slot, clear of the artwork and the stat.
            var slot = view.Select.image;
            slot.pixelsPerUnitMultiplier = 1f / sourcePixels;
            view.SelectedPlate.sprite = slot.sprite;
            view.SelectedPlate.pixelsPerUnitMultiplier = slot.pixelsPerUnitMultiplier;
            view.SelectedPlate.color = Color.white;
            view.Icon.color = view.GradeFrame.color = new Color32(242, 240, 240, 255);

            var glyph = view.StatIcon.GetComponent<LayoutElement>();
            glyph.preferredWidth = glyph.preferredHeight = 34f;
            var footer = view.Stat.transform.parent.GetComponent<HorizontalLayoutGroup>();
            footer.padding.right = 7;
            view.Stat.font = caption.font;
            view.Stat.fontSharedMaterial = caption.fontSharedMaterial;
            view.Stat.fontStyle = TMPro.FontStyles.Normal;
            view.Stat.fontSize = 19.5f;
        }

        public void Set(Sprite icon, Sprite gradeFrame, Sprite setIcon, Sprite statIcon,
            Sprite wearerIcon, int level, int enhancement, string stat)
        {
            SetImage(view.Icon, icon);
            SetImage(view.GradeFrame, gradeFrame);
            SetImage(view.SetIcon, setIcon);
            SetImage(view.WearerIcon, wearerIcon);
            view.Wearer.gameObject.SetActive(wearerIcon != null);
            var layout = view.Stat.transform.parent.GetComponent<HorizontalLayoutGroup>();
            if (!layout.enabled) layout.enabled = true;
            SetFooter(view.StatIcon, view.Stat, statIcon, stat);
            view.Level.text = level > 0 ? level.ToString(CultureInfo.InvariantCulture) : string.Empty;
            badge.Set(false, enhancement);
        }

        internal void BindWearer(string hero,System.Action<Image,string> bind)
        {
            view.Wearer.gameObject.SetActive(!string.IsNullOrEmpty(hero));
            bind(view.WearerIcon,hero);
        }

        public static void SetQuantity(BindingMap card, long quantity)
        {
            var label = card.Require<GameText>("stat");
            var rect = label.rectTransform;
            rect.parent.GetComponent<HorizontalLayoutGroup>().enabled = false;
            // A stack has one centered caption. Its art and footer follow the grid cell as it resizes.
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            label.alignment = TMPro.TextAlignmentOptions.Center;
            SetFooter(card.Require<Image>("statIcon"), label, null, quantity.ToString("N0", CultureInfo.InvariantCulture));
        }

        private static void SetFooter(Image icon, GameText label, Sprite sprite, string value)
        {
            SetImage(icon, sprite);
            icon.gameObject.SetActive(sprite != null);
            label.text = value ?? string.Empty;
        }

        public void SetSelected(bool selected)
        {
            view.SelectedPlate.enabled = selected;
            view.Highlight.enabled = selected;
        }

        private static void SetImage(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite;
        }
    }
}
