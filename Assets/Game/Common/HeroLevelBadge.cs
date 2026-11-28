using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class HeroLevelBadge : UIBaseView
    {
        public override string PrefabPath => "common/hero-level-badge";

        public override void Validate()
        {
            _ = Bindings.Require<Image>("frame");
            _ = Bindings.Require<Image>("element");
            _ = Bindings.Require<Image>("tens");
            _ = Bindings.Require<Image>("ones");
        }
    }
}
