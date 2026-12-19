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
        private readonly Color selectionInk, levelInk;
        private readonly float nameSpacing;
        private readonly bool richLevel;
        private readonly int selectionOrder;
        private readonly Vector2 badgeSize, badgePosition;

        internal void MarkForSale(GameObject template, bool marked)
        {
            if (marked && !saleMark)
                saleMark = Object.Instantiate(template, Root, false);
            if (saleMark) saleMark.SetActive(marked);
            view.Selection.color = marked ? new Color32(255,248,219,255) : selectionInk;
        }

        internal ArtifactInventoryCardBinder(GameObject instance)
        {
            Root = (RectTransform)instance.transform;
            view = new ArtifactInventoryCard(instance);
            selectionInk = view.Selection.color;
            selectionOrder = view.Selection.transform.GetSiblingIndex();
            var badge = (RectTransform)view.Enhancement.transform;
            badgePosition = badge.anchoredPosition;
            badgeSize = badge.sizeDelta;
            levelInk = view.SkillLevel.color;
            richLevel = view.SkillLevel.richText;
            nameSpacing = view.Name.characterSpacing;
            layout = instance.GetComponent<ArtifactCardLayout>();
            if (!layout) throw new System.InvalidOperationException("神器卡缺少原生布局。");
            layout.Arrange();
            enhancement = new NotificationBadgeBinder(view.Enhancement);
            rarity = new CenteredRarityStars(view.Stars, view.Emblem.rectTransform);
        }

        internal void SetFullBag(bool fullBag)
        {
            if (layout.FullBag == fullBag) return;
            layout.FullBag = fullBag;
            view.Selection.fillCenter = !fullBag;
            // Keep the inner border of the sliced selection behind the banner artwork.
            view.Selection.transform.SetSiblingIndex(fullBag ? 0 : selectionOrder);
            var badge = (RectTransform)view.Enhancement.transform;
            badge.anchoredPosition = badgePosition + (fullBag ? new Vector2(7,-10) : Vector2.zero);
            badge.sizeDelta = badgeSize + (fullBag ? new Vector2(10,8) : Vector2.zero);
            view.Name.characterSpacing = fullBag ? -9f : nameSpacing;
            view.Name.color = fullBag ? new Color32(232,232,232,255) : Color.white;
            view.SkillLevel.richText = fullBag || richLevel;
            view.SkillLevel.color = fullBag ? ArtifactRankInk.Current : levelInk;
            view.SkillLevel.textPreprocessor = fullBag ? ArtifactRankInk.Instance : null;
            view.Banner.color = fullBag ? new Color32(236,236,236,255) : Color.white;
            view.Emblem.color = fullBag ? new Color32(247,247,247,255) : Color.white;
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
            SetFullBag(false);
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

    // Keep localized text intact for screen readers. The right side shows the maximum, not the current rank.
    internal sealed class ArtifactRankInk : TMPro.ITextPreprocessor
    {
        internal static readonly ArtifactRankInk Instance = new ArtifactRankInk();
        internal static readonly Color32 Current = new Color32(251,130,12,255);
        public string PreprocessText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            int slash = text.IndexOf(" / ", System.StringComparison.Ordinal);
            return slash < 0 ? text : text.Substring(0,slash) + "<color=#8D5011>/" + text.Substring(slash+3) + "</color>";
        }
    }
}
