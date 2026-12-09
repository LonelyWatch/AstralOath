using UnityEngine;

namespace AstralOath.Client.Common
{
    // A reusable pair of controls nested under an existing editable input.
    public sealed class NumberStepper : UIBaseView
    {
        public override string PrefabPath => "";
        public NumberStepper(BindingMap map) => BindTo(map.gameObject);
        internal GameButton Decrease => Bindings.Require<GameButton>("decrease");
        internal GameButton Increase => Bindings.Require<GameButton>("increase");
        public override void Validate() { _ = Decrease; _ = Increase; }
    }
}
