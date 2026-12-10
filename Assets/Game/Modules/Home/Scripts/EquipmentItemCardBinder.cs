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
