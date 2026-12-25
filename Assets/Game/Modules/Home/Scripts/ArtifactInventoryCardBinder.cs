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
        private readonly Color selectionInk;
        private readonly float nameSpacing, nameSize, rankSize;
        private readonly RectTransform rankPrefix;
        private readonly Vector2 prefixSize;
        private readonly Vector4 rankMargin;
        private float labelFit = 1f;
        private readonly int selectionOrder;
        private readonly OwnedBadgeLayout badgeLayout;

        internal void MarkForSale(GameObject template, bool marked)
        {
            if (marked && !saleMark)
                saleMark = Object.Instantiate(template, Root, false);
            if (saleMark) saleMark.SetActive(marked);
            view.Selection.color = marked ? new Color32(255,248,219,255) : selectionInk;
        }

        // instance 是神器卡预制体实例。构造绑定器并记录复用回缩略图时需要恢复的样式。
        internal ArtifactInventoryCardBinder(GameObject instance)
        {
            Root = (RectTransform)instance.transform;
            view = new ArtifactInventoryCard(instance);
            selectionInk = view.Selection.color;
            selectionOrder = view.Selection.transform.GetSiblingIndex();
            badgeLayout = view.Enhancement.GetComponent<OwnedBadgeLayout>();
            view.SkillLevel.textPreprocessor = ArtifactRankInk.Instance;
            rankSize = view.SkillLevel.fontSize;
            rankPrefix = view.SkillLevel.GetComponentInChildren<Image>(true).rectTransform;
            prefixSize = rankPrefix.sizeDelta;
            rankMargin = view.SkillLevel.margin;
            nameSize = view.Name.fontSize;
            nameSpacing = view.Name.characterSpacing;
            layout = instance.GetComponent<ArtifactCardLayout>();
            if (!layout) throw new System.InvalidOperationException("神器卡缺少原生布局。");
            layout.Arrange();
            enhancement = new NotificationBadgeBinder(view.Enhancement);
            rarity = new CenteredRarityStars(view.Stars, view.Emblem.rectTransform);
        }

        // fullBag 表示是否使用双列背包大卡。返回 void，切换选中框、强化角标和文字样式。
        internal void SetFullBag(bool fullBag)
        {
            // 卡片窄于 480 时，固定字号会超出卡片实际行高，名称会被省略成整行空白。
            float fit = fullBag ? Mathf.Clamp01(Root.rect.width / 480f) : 1f;
            if (layout.FullBag == fullBag && Mathf.Approximately(labelFit, fit)) return;
            labelFit = fit;
            layout.FullBag = fullBag;
            view.Selection.fillCenter = !fullBag;
            // Keep the inner border of the sliced selection behind the banner artwork.
            view.Selection.transform.SetSiblingIndex(fullBag ? 0 : selectionOrder);
            // 角标由原布局组件统一定位，避免刷新列表时把手动改过的偏移重置。
            badgeLayout.SetLayoutVertical();
            view.SkillLevel.fontSize = fullBag ? 34f * fit : rankSize;
            rankPrefix.sizeDelta = prefixSize * fit;
            var margin = rankMargin;
            margin.x *= fit;
            view.SkillLevel.margin = margin;
            view.Name.fontSize = nameSize * fit;
            view.Name.characterSpacing = fullBag ? -3f : nameSpacing;
            view.Banner.color = fullBag ? new Color32(236,236,236,255) : Color.white;
            view.Emblem.color = fullBag ? new Color32(247,247,247,255) : Color.white;
        }

        // item 为背包实例，entry 为神器配置与美术资源，roleIcon 为职业图标，skillLevel 为技能等级文本，
        // selected 指示选中状态，wearer 为可选佩戴者头像。返回 void，绘制卡片并按星级居中显示星星。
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
            view.SkillLevel.gameObject.SetActive(true);
            view.MaterialCount.enabled = view.MaterialExp.enabled = false;
            view.Wearer.sprite = wearer;
            view.Wearer.enabled = wearer;
            view.WearerFrame.SetActive(wearer);
            enhancement.Set(false, item.level, 15 + 3 * item.limitBreaks);
            layout.Arrange();
            // 双列卡每 384 个设计单位中相邻星心相隔 16，缩略图及换装恢复原始间距。
            if (layout.FullBag) rarity.ShowAtPitch(entry.template.Stars, 16f / 384f);
            else rarity.Show(entry.template.Stars);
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
            view.SkillLevel.gameObject.SetActive(false);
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

    // Preserve the localized label for accessibility. The prefix is an image and M is the bitmap MAX glyph.
    internal sealed class ArtifactRankInk : TMPro.ITextPreprocessor
    {
        internal static readonly ArtifactRankInk Instance = new ArtifactRankInk();
        public string PreprocessText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            int slash = text.IndexOf('/');
            if (slash < 0) return text;
            int end = slash;
            while (end > 0 && char.IsWhiteSpace(text[end - 1])) --end;
            int start = end;
            while (start > 0 && char.IsDigit(text[start - 1])) --start;
            string current = start == end ? "M" : text.Substring(start, end - start);
            // The atlas already contains the orange fill and outline. Dim only the slash and the cap.
            return current + "<color=#909090>/" + text.Substring(slash + 1).Trim() + "</color>";
        }
    }
}
