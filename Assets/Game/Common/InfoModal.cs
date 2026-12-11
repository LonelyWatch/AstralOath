using UnityEngine;
namespace AstralOath.Client.Common
{
    public sealed class InfoModal:UIBaseView
    {
        public override string PrefabPath=>"common/info-modal";
        public override void Validate(){Bindings.Require<GameButton>("close");Bindings.Require<GameText>("title");Bindings.Require<RectTransform>("content");}
    }
}
