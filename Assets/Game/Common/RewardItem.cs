using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class RewardItem : UIBaseView
    {
        public override string PrefabPath => "common/reward-item";

        // 检查物品格的品质底图、道具图标、数量与说明绑定。无参数，返回 void，缺少绑定时抛出异常。
        public override void Validate()
        {
            Bindings.Require<Image>("frame");
            Bindings.Require<Image>("icon");
            Bindings.Require<GameText>("quantity");
            Bindings.Require<GameText>("caption");
        }
    }
}
