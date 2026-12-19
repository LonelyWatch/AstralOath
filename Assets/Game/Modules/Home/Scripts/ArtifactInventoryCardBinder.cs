using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    internal sealed class ArtifactInventoryCardBinder
    {
        private readonly ArtifactInventoryCard view;
        private readonly ArtifactCardLayout layout;
        private readonly NotificationBadgeBinder enhancement;
        private readonly CenteredRarityStars rarity;
        internal RectTransform Root { get; }
        internal GameButton Button => view.Select;
        internal ArtifactInventoryItem Item { get; private set; }
        private GameObject saleMark;
        private Color selectionInk;

        internal void MarkForSale(GameObject template, bool marked)
        {
            if (marked && !saleMark)
                saleMark = Object.Instantiate(template, Root, false);
            if (saleMark) saleMark.SetActive(marked);
            view.Selection.color = marked ? new Color32(235,211,151,225) : selectionInk;
        }

        internal ArtifactInventoryCardBinder(GameObject instance)
        {
            Root = (RectTransform)instance.transform;
            view = new ArtifactInventoryCard(instance);
            selectionInk = view.Selection.color;
            layout = instance.GetComponent<ArtifactCardLayout>();
            if (!layout) throw new System.InvalidOperationException("神器卡缺少原生布局。");
            layout.Arrange();
            enhancement = new NotificationBadgeBinder(view.Enhancement);
            rarity = new CenteredRarityStars(view.Stars, view.Emblem.rectTransform);
        }

        internal void Display(ArtifactInventoryItem item, ArtifactArtCatalog.Entry entry, Sprite roleIcon,
            string skillLevel, bool selected, Sprite wearer = null)
        {
            Item = item;
            Root.name = global::AstralOath.Client.Core.NodeLabel.Format(item.instanceId);
            view.Emblem.sprite = entry.combatIcon;
            view.Emblem.enabled = entry.combatIcon;
            view.Banner.sprite = entry.portrait;
            view.Banner.enabled = entry.portrait;
            view.Role.sprite = roleIcon;
            view.Role.enabled = roleIcon;
            view.Name.text = entry.template.Name;
            view.SkillLevel.text = skillLevel;
            view.SkillLevel.enabled = true;
            view.MaterialCount.enabled = view.MaterialExp.enabled = false;
            view.Wearer.sprite = wearer;
            view.Wearer.enabled = wearer;
            view.WearerFrame.SetActive(wearer);
            enhancement.Set(false, item.level, 15 + 3 * item.limitBreaks);
            layout.Arrange();
            rarity.Show(entry.template.Stars);
            for (int i = 0; i < view.Breaks.Length; i++)
            {
                view.Breaks[i].enabled = i < item.limitBreaks;
                view.BreakSlots[i].enabled = true;
            }
            view.Lock.enabled = item.locked;
            view.Selection.enabled = selected;
            view.Show();
        }

        internal void BindWearer(string hero,System.Action<Image,string> bind)
        {
            view.WearerFrame.SetActive(!string.IsNullOrEmpty(hero));
            bind?.Invoke(view.Wearer,hero);
        }

        internal void DisplayMaterial(string key, Sprite emblem, Sprite banner, string title, string amount)
        {
            Item = null;
            Root.name = global::AstralOath.Client.Core.NodeLabel.Format(key);
            view.Emblem.sprite = emblem;
            view.Emblem.enabled = emblem;
            view.Banner.sprite = banner;
            view.Banner.enabled = banner;
            view.Name.text = title;
            view.SkillLevel.enabled = false;
            view.MaterialCount.text = amount;
            view.MaterialCount.enabled = true;
            view.MaterialExp.enabled = key != "bottle";
            view.Role.enabled = view.Lock.enabled = view.Selection.enabled = false;
            view.WearerFrame.SetActive(false);
            enhancement.Set(false);
            layout.Arrange();
            rarity.Show(0);
            for (int i = 0; i < view.Breaks.Length; i++)
                view.Breaks[i].enabled = view.BreakSlots[i].enabled = false;
            view.Show();
        }
    }
}
