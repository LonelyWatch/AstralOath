using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class PopupBackdrop : UIBaseView
    {
        public override string PrefabPath => "common/popup-backdrop";
        public PopupBackdrop() { }
        public PopupBackdrop(BindingMap map) => BindTo(map.gameObject);
        public override void Validate()
        {
            Bindings.Require<Image>("surface");
            foreach (string key in new[] { "top", "frame", "bottom" }) Bindings.Require<LayoutElement>(key);
        }
    }
}
