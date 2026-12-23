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

        internal void StyleBag(GameText caption)
        {
            // inventory_card uses a 112 x 142 outline at 90% around the 86 x 111 cell.
            // EquipmentCardLayout owns the responsive rect. Scale its existing inset once per axis.
            const float cardScale = .9f;
            const float sourcePixels = 1.5f * cardScale;
            const float outlineScale = 112f * cardScale / (86f * 1.066f);
            var outline = view.Highlight;
            outline.rectTransform.localScale = new Vector3(outlineScale, outlineScale, 1f);
            outline.pixelsPerUnitMultiplier = outlineScale / sourcePixels;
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
