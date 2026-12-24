using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class HeroSkillButton : UIBaseView
    {
        public override string PrefabPath => "HeroSkillButton";
        private NotificationBadgeBinder enhancement;

        public HeroSkillButton() { }
        public HeroSkillButton(BindingMap instance) => BindTo(instance.gameObject);

        public int Rank { get; private set; }

        // rank 为当前实例已强化的档数，同时刷新数字角标和长按详情的数据。返回 void。
        public void SetRank(int rank)
        {
            Rank = rank;
            enhancement.Set(false,rank,0);
        }

        public override void Validate()
        {
            Bindings.Require<GameButton>("button");
            Bindings.Require<Image>("icon");
            Bindings.Require<Image>("soul");
            enhancement = new NotificationBadgeBinder(Bindings.Require<BindingMap>("enhancement"));
        }
    }
}
