using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class RoundActionButton : UIBaseView
    {
        public override string PrefabPath => "RoundActionButton";

        public override void Validate()
        {
            Bindings.Require<GameButton>("button");
            Bindings.Require<Image>("icon");
            Bindings.Require<GameText>("caption");
        }
    }
}
