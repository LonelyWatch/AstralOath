using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class PopupExchange : UIBaseView
    {
        public override string PrefabPath => "common/popup-exchange";
        public PopupExchange() { }
        public PopupExchange(BindingMap map) => BindTo(map.gameObject);
        public override void Validate() => Bindings.Require<Image>("image");
    }
}
