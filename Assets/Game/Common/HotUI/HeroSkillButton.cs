using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class HeroSkillButton : UIBaseView
    {
        public override string PrefabPath => "HeroSkillButton";
        private NotificationBadgeBinder enhancement;
        private Image soul;
        private Image extraSoul;

        // 无参数，构造未绑定的技能按钮。由通用界面注册表绑定预制实例。
        public HeroSkillButton() { }

        // instance 为技能按钮预制的绑定表，构造时立即验证并缓存子控件。
        public HeroSkillButton(BindingMap instance) => BindTo(instance.gameObject);

        public int Rank { get; private set; }

        // rank 为当前实例已强化的档数，同时刷新数字角标和长按详情的数据。返回 void。
        public void SetRank(int rank)
        {
            Rank = rank;
            enhancement.Set(false,rank,0);
        }

        // burnCost 为技能目录中的本地化灵魂消耗文案，空值表示无法燃烧。
        // 返回 void，消耗 10 点显示一枚，20 点显示两枚，不改变技能强化等级。
        public void SetSoulCost(string burnCost)
        {
            int.TryParse(Regex.Match(burnCost ?? "", @"[0-9]+").Value,
                NumberStyles.None, CultureInfo.InvariantCulture, out int cost);
            soul.enabled = cost > 0;
            if (cost >= 20 && !extraSoul)
            {
                // 拉伸子图沿第一枚的左边缘镜像展开，跟随不同技能布局的尺寸和位置。
                extraSoul = Object.Instantiate(soul, soul.transform, false);
                extraSoul.name = "ExtraSoul";
                extraSoul.raycastTarget = false;
                var rect = extraSoul.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(0, .5f);
                rect.sizeDelta = rect.anchoredPosition = Vector2.zero;
                rect.localScale = new Vector3(-1, 1, 1);
            }
            if (extraSoul) extraSoul.enabled = cost >= 20;
        }

        // 无参数。返回 void，验证通用按钮绑定并复用已有的灵魂火和强化标记。
        public override void Validate()
        {
            Bindings.Require<GameButton>("button");
            Bindings.Require<Image>("icon");
            soul = Bindings.Require<Image>("soul");
            var existing = soul.transform.Find("ExtraSoul");
            extraSoul = existing ? existing.GetComponent<Image>() : null;
            enhancement = new NotificationBadgeBinder(Bindings.Require<BindingMap>("enhancement"));
        }
    }
}
