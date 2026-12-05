using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class PopupRule : UIBaseView
    {
        public override string PrefabPath => "common/popup-rule";
        public PopupRule() { }
        public PopupRule(BindingMap map) => BindTo(map.gameObject);
        public override void Validate() => Bindings.Require<Image>("image");
    }
}
