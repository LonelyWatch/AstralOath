using TMPro;
using UnityEngine;

namespace AstralOath.Client.Common
{
    public static class ConfirmationLayout
    {
        // prompt 是现有 SourceConfirmation 的绑定表，rewards 表示带奖励区的确认框。
        // 由热更层统一整理旧预制实例的锚点、按钮文字和题文层级，窗口大小变化时继续横向铺满。
        public static void Apply(BindingMap prompt, bool rewards = false)
        {
            var panel = (RectTransform)prompt.transform;
            panel.anchorMin = new Vector2(0, .5f);
            panel.anchorMax = new Vector2(1, .5f);
            panel.pivot = Vector2.one * .5f;
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(0, rewards ? 647 : 585);
            var section = rewards ? BannerTextLayout.Section.Rewards : BannerTextLayout.Section.Confirmation;
            prompt.GetComponent<BannerTextLayout>().Configure(prompt, section);
            var title = prompt.Require<GameText>("title");
            title.color = new Color32(244,244,244,255);
            title.fontSize = rewards ? 47 : 39;
            title.fontStyle = FontStyles.Bold;
            prompt.Require<GameText>("body").fontSize = 30;
            prompt.Require<GameText>("confirmLabel").margin = new Vector4(0,-4,0,4);
            prompt.Require<GameText>("cancelLabel").margin = new Vector4(0,-4,0,4);
        }
    }
}
