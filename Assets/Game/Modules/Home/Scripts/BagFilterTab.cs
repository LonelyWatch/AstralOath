using AstralOath.Client.Common;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class BagFilterTab : UIBaseView
    {
        public override string PrefabPath => "BagFilterTab";

        public override void Validate()
        {
            Bindings.Require<GameButton>("button");
            Bindings.Require<Image>("icon");
            Bindings.Require<Image>("selected");
            Bindings.Require<Image>("selectedIcon");
        }
    }
}
