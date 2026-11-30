using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class HeroSkillButton : UIBaseView
    {
        public override string PrefabPath => "HeroSkillButton";
        private NotificationBadgeBinder enhancement;

        public HeroSkillButton() { }
        public HeroSkillButton(BindingMap instance) => BindTo(instance.gameObject);

        public void SetRank(int rank) => enhancement.Set(false,rank,0);

        public override void Validate()
        {
            Bindings.Require<GameButton>("button");
            Bindings.Require<Image>("icon");
            Bindings.Require<Image>("soul");
            enhancement = new NotificationBadgeBinder(Bindings.Require<BindingMap>("enhancement"));
        }
    }
}
