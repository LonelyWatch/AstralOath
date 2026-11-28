using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class HeroAvatar : UIBaseView
    {
        public override string PrefabPath => "common/hero-avatar";

        public override void Validate()
        {
            _ = Bindings.Require<Image>("face");
            _ = Bindings.Require<Image>("role");
            _ = Bindings.Require<BindingMap>("level");
            _ = Bindings.Require<GameObject>("stars");
            for (int i = 0; i < 6; i++) _ = Bindings.Require<Image>("star" + i);
        }
    }
}
