using AstralOath.Client.Common;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class PromotionOffering : UIBaseView
    {
        public override string PrefabPath => "PromotionOffering";

        public override void Validate()
        {
            Bindings.Require<Image>("item");
            Bindings.Require<RawImage>("light");
        }
    }
}
