using UnityEngine;
using AstralOath.Client.Common;

namespace AstralOath.Client.Mail
{
    public sealed class ItemTooltip : UIBaseView
    {
        public override string PrefabPath => "ItemTooltip";
        public override void Validate()
        {
            Bindings.Require<RectTransform>("tooltipPanel");
            Bindings.Require<GameButton>("tooltipClose");
            Bindings.Require<GameText>("tooltipBody");
        }
    }
}
